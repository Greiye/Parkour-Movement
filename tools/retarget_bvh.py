#!/usr/bin/env python3
"""Bake fighting moves from the CMU motion capture library onto the soldier's and KORI's rig.

Usage: retarget_bvh.py BVH_DIR model.glb [model.glb ...]

BVH_DIR holds the files named in CLIPS, from https://github.com/una-dinosauria/cmu-mocap (data/013/13_17.bvh and so on).
The models are changed in place: their other clips stay. Run it on both, and again after either is rebuilt.

A strike runs from a third of its length before it lands to two thirds after, stretched to one second, so it lands a third
of the way in: Strike.WindUp should be about half of Strike.Recover. A stance plays there and back, so it loops.
Needs numpy, and retarget.py beside it.
"""
import json, os, struct, sys
import numpy as np
from retarget import ALIGN, Rig, between, inv, load, mul, rot

# name: file, second it lands, seconds before that, degrees the fighter is turned in the capture, mirrored
STRIKES = {
    "box_jab": ("15_13", 46.92, 0.20, -4, True),
    "box_cross": ("13_17", 2.01, 0.24, 4, False),
    "box_hook": ("14_01", 19.90, 0.22, -20, False),
    "box_uppercut": ("17_10", 18.07, 0.27, 15, False),
    "karate_lunge_punch": ("135_06", 5.60, 0.24, -102, False),
    "karate_reverse_punch": ("135_02", 21.07, 0.22, 105, False),
    "karate_front_kick": ("135_04", 3.13, 0.27, -3, False),
    "karate_round_kick": ("135_07", 0.97, 0.30, 2, False),
    "karate_side_kick": ("135_11", 5.07, 0.30, 11, False),
    "karate_block": ("135_10", 3.80, 0.20, 15, True),
}
# name: file, from, to, degrees, mirrored
STANCES = {
    "box_stance": ("15_13", 29.8, 30.55, 15, True),
    "karate_front_stance": ("135_04", 1.2, 2.5, -3, False),
    "karate_back_stance": ("135_10", 15.2, 16.4, -15, False),
}
FPS = 30
KEEP_PATH = 0.3     # of how far the hips travel: ParkourMotor moves the body
BONES = {"Hips": "Hips", "Spine": "LowerBack", "Spine1": "Spine", "Spine2": "Spine1", "Neck": "Neck", "Head": "Head"}
for S in ("Left", "Right"):
    BONES.update({S + b: S + b for b in ("Shoulder", "Arm", "ForeArm", "UpLeg", "Leg", "Foot", "ToeBase")})
    BONES[S + "Hand"] = S + "ForeArm"      # the wrists were barely marked, and a straight one hits better


def axis(k, degrees):
    a = np.radians(np.asarray(degrees, float)) / 2; q = np.zeros(a.shape + (4,)); q[..., k] = np.sin(a); q[..., 3] = np.cos(a)
    return q


class Capture:
    def __init__(self, path):
        lines = open(path).read().split("\n"); self.names, self.parent, self.offset, self.channels, stack = [], [], [], [], []
        for at, line in enumerate(lines):
            w = line.split()
            if not w: continue
            if w[0] in ("ROOT", "JOINT"):
                self.parent.append(stack[-1] if stack else -1); stack.append(len(self.names)); self.names.append(w[1]); self.offset.append(None); self.channels.append([])
            elif w[0] == "End": stack.append(None)
            elif w[0] == "OFFSET" and stack[-1] is not None: self.offset[stack[-1]] = np.array(w[1:4], float)
            elif w[0] == "CHANNELS": self.channels[stack[-1]] = w[2:]
            elif w[0] == "}": stack.pop()
            elif w[0] == "MOTION": break
        self.step = float(lines[at + 2].split()[2])
        self.data = np.array([l.split() for l in lines[at + 3:] if l.strip()], float)
        self.id = {n: i for i, n in enumerate(self.names)}
        self.rest = []
        for i, p in enumerate(self.parent): self.rest.append(self.offset[i] + (self.rest[p] if p >= 0 else 0))

    def pose(self, times):
        at = np.asarray(times) / self.step; lo = np.clip(at.astype(int), 0, len(self.data) - 2); f = (at - lo).clip(0, 1)[:, None]
        a, b = self.data[lo], self.data[lo + 1]; gap = b - a
        d = a + f * np.where(np.abs(gap) > 180, gap - 360 * np.sign(gap), gap)
        R, P, c = [], [], 0
        for i, p in enumerate(self.parent):
            q = np.tile([0., 0, 0, 1], (len(d), 1)); t = np.tile(self.offset[i], (len(d), 1))
            for ch in self.channels[i]:
                k = "XYZ".index(ch[0])
                if ch.endswith("position"): t[:, k] = d[:, c]
                else: q = mul(q, axis(k, d[:, c]))
                c += 1
            R.append(q if p < 0 else mul(R[p], q)); P.append(t if p < 0 else P[p] + rot(R[p], t))
        return R, P


def bake(model, clips):
    j, b = load(model); rig = Rig(j, "mixamorig:"); tr, tp = rig.fk(1); id = rig.id
    j["animations"] = [a for a in j["animations"] if a["name"] not in clips]

    def add(arr, typ):
        while len(b) % 4: b.append(0)
        arr = np.asarray(arr, "<f4")
        j["bufferViews"].append({"buffer": 0, "byteOffset": len(b), "byteLength": arr.nbytes}); b.extend(arr.tobytes())
        a = {"bufferView": len(j["bufferViews"]) - 1, "componentType": 5126, "count": len(arr), "type": typ}
        if typ == "SCALAR": a.update(min=[float(arr.min())], max=[float(arr.max())])
        j["accessors"].append(a); return len(j["accessors"]) - 1

    for name, (cap, source, keys, yaw, mirror, loop) in clips.items():
        F = len(source); R, P = cap.pose(source); face = axis(1, -float(yaw)); flip = [1, -1, -1, 1]
        world, height = {}, cap.rest[cap.id["Hips"]][1] - cap.rest[cap.id["LeftToeBase"]][1]
        for bone, sb in BONES.items():
            q = tr[id[bone]][0]
            if mirror: sb = {"L": "Right" + sb[4:], "R": "Left" + sb[5:]}[sb[0]] if sb.startswith(("Left", "Right")) else sb
            if bone in ALIGN:
                ch = BONES[ALIGN[bone]] if not ALIGN[bone].endswith("Hand") else ALIGN[bone]
                if mirror: ch = {"L": "Right" + ch[4:], "R": "Left" + ch[5:]}[ch[0]]
                way = cap.rest[cap.id[ch]] - cap.rest[cap.id[sb]]
                if mirror: way = way * [-1, 1, 1]
                q = mul(between(tp[id[ALIGN[bone]]][0] - tp[id[bone]][0], way), q)
            elif bone.endswith("Hand"):     # straight on from the forearm
                q = mul(between(tp[id[bone]][0] - tp[id[bone[:-4] + "ForeArm"]][0], (cap.rest[cap.id[bone]] - cap.rest[cap.id[bone[:-4] + "ForeArm"]])), q)
            turn = mul(np.tile(face, (F, 1)), R[cap.id[sb]])
            if mirror: turn = turn * flip
            world[id[bone]] = mul(turn, np.tile(q, (F, 1)))
        # The hips over the body, with a little of their travel, and as high as the lower foot asks for
        scale = tp[id["Hips"]][0][1] / height
        hips = rot(np.tile(face, (F, 1)), P[cap.id["Hips"]]) * scale
        if mirror: hips = hips * [-1, 1, 1]
        away = hips - (hips.mean(0) if loop else hips[0]); hips = np.stack([away[:, 0] * KEEP_PATH, hips[:, 1], away[:, 2] * KEEP_PATH], 1)
        hips[:, [0, 2]] += tp[id["Hips"]][0][[0, 2]]
        local, cur = {}, {}
        for i in rig.order:
            p = rig.parent.get(i); pr = cur[p] if p is not None else np.tile([0., 0, 0, 1], (F, 1))
            if i in world:
                local[i] = mul(inv(pr), world[i]); cur[i] = world[i]
                for f in range(1, F):
                    if local[i][f] @ local[i][f - 1] < 0: local[i][f] *= -1
            else: cur[i] = mul(pr, np.tile(rig.n[i].get("rotation", [0, 0, 0, 1]), (F, 1)))
        _, at = rig.fk(F, local, {id["Hips"]: hips - (tp[id["Hips"]][0] - np.array(rig.n[id["Hips"]]["translation"]))})
        drop = np.min([at[id[s + n]][:, 1] - tp[id[s + n]][0][1] for s in ("Left", "Right") for n in ("Foot", "ToeBase")], 0)
        hips[:, 1] -= np.median(drop)
        hips -= tp[id["Hips"]][0] - np.array(rig.n[id["Hips"]]["translation"])

        tin, samplers, channels = add(keys, "SCALAR"), [], []
        for node, path, arr, typ in [(i, "rotation", q, "VEC4") for i, q in local.items()] + [(id["Hips"], "translation", hips, "VEC3")]:
            samplers.append({"input": tin, "output": add(arr, typ), "interpolation": "LINEAR"})
            channels.append({"sampler": len(samplers) - 1, "target": {"node": node, "path": path}})
        j["animations"].append({"name": name, "samplers": samplers, "channels": channels})
    compact(j, b, model)


# Written without what replaced clips left behind
def compact(j, b, out):
    used = sorted({i for a in j["animations"] for s in a["samplers"] for i in (s["input"], s["output"])}
        | {i for m in j["meshes"] for p in m["primitives"] for i in (*p["attributes"].values(), *([p["indices"]] if "indices" in p else []), *(i for t in p.get("targets", []) for i in t.values()))}
        | {s["inverseBindMatrices"] for s in j.get("skins", []) if "inverseBindMatrices" in s})
    new = {old: i for i, old in enumerate(used)}; j["accessors"] = [j["accessors"][i] for i in used]
    for a in j["animations"]:
        for s in a["samplers"]: s["input"], s["output"] = new[s["input"]], new[s["output"]]
    for m in j["meshes"]:
        for p in m["primitives"]:
            p["attributes"] = {k: new[i] for k, i in p["attributes"].items()}
            if "indices" in p: p["indices"] = new[p["indices"]]
            if "targets" in p: p["targets"] = [{k: new[i] for k, i in t.items()} for t in p["targets"]]
    for s in j.get("skins", []):
        if "inverseBindMatrices" in s: s["inverseBindMatrices"] = new[s["inverseBindMatrices"]]
    views = sorted({a["bufferView"] for a in j["accessors"]} | {i["bufferView"] for i in j.get("images", []) if "bufferView" in i})
    data, kept = bytearray(), []
    for v in (j["bufferViews"][i] for i in views):
        while len(data) % 4: data.append(0)
        at = v.get("byteOffset", 0); kept.append({**v, "byteOffset": len(data)}); data.extend(b[at:at + v["byteLength"]])
    move = {old: i for i, old in enumerate(views)}
    for x in j["accessors"] + [i for i in j.get("images", []) if "bufferView" in i]: x["bufferView"] = move[x["bufferView"]]
    while len(data) % 4: data.append(0)
    j["bufferViews"] = kept; j["buffers"] = [{"byteLength": len(data)}]
    js = json.dumps(j, separators=(",", ":")).encode(); js += b" " * (-len(js) % 4)
    with open(out, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(js) + len(data)) + struct.pack("<I4s", len(js), b"JSON") + js + struct.pack("<I4s", len(data), b"BIN\0") + data)


if __name__ == "__main__":
    folder, *models = sys.argv[1:]; caps, clips = {}, {}
    def cap(name): return caps.setdefault(name, None) or caps.__setitem__(name, Capture(os.path.join(folder, name + ".bvh"))) or caps[name]
    keys = np.linspace(0, 1, FPS + 1)
    for name, (file, lands, before, yaw, mirror) in STRIKES.items(): clips[name] = (cap(file), lands - before + keys * before * 3, keys, yaw, mirror, False)
    for name, (file, start, end, yaw, mirror) in STANCES.items():
        n = round((end - start) * FPS); ease = (1 - np.cos(np.linspace(0, 2 * np.pi, 2 * n + 1))) / 2
        clips[name] = (cap(file), start + ease * (end - start), np.arange(2 * n + 1) / FPS, yaw, mirror, True)
    for model in models: bake(model, clips); print(model, os.path.getsize(model))
