#!/usr/bin/env python3
"""Bake Mesh2Motion human clips onto a Mixamo-rigged GLB.

Usage: retarget.py soldier.glb out.glb CLIP_DIR name=clip.glb[:LIFT][@[START-]END][^|!][~] [...]

LIFT raises the clip by that many metres, @START-END cuts it to that many seconds, ^ takes out the
path ParkourMotor moves the body along in a climb, ! takes out a jump's arc, and ~ mirrors it left to right.
With --keep as the first argument, the model's own clips stay and only the named ones are added or replaced.

Clips must be uncompressed (no EXT_meshopt_compression, float samplers). Root motion is
dropped, because ParkourMotor moves the body.
Needs numpy.
"""
import json, os, struct, sys
import numpy as np

FPS = 30
MAP = {"Hips": "pelvis", "Spine": "spine_01", "Spine1": "spine_02", "Spine2": "spine_03", "Neck": "neck_01", "Head": "head"}
for S, s in (("Left", "l"), ("Right", "r")):
    MAP.update({f"{S}Shoulder": f"clavicle_{s}", f"{S}Arm": f"upperarm_{s}", f"{S}ForeArm": f"lowerarm_{s}", f"{S}Hand": f"hand_{s}",
                f"{S}UpLeg": f"thigh_{s}", f"{S}Leg": f"calf_{s}", f"{S}Foot": f"foot_{s}", f"{S}ToeBase": f"ball_{s}"})
# Limbs whose rest direction differs between rigs (T-pose vs A-pose): bone -> child giving its direction
ALIGN = {}
for S in ("Left", "Right"):
    ALIGN.update({f"{S}Arm": f"{S}ForeArm", f"{S}ForeArm": f"{S}Hand", f"{S}UpLeg": f"{S}Leg", f"{S}Leg": f"{S}Foot"})


def load(path):
    d = open(path, "rb").read()
    n = struct.unpack("<I", d[12:16])[0]
    return json.loads(d[20:20 + n]), bytearray(d[28 + n:])


def accessor(j, b, i):
    a = j["accessors"][i]; v = j["bufferViews"][a["bufferView"]]
    k = {"SCALAR": 1, "VEC3": 3, "VEC4": 4}[a["type"]]
    assert a["componentType"] == 5126, "float accessors only"
    off = v.get("byteOffset", 0) + a.get("byteOffset", 0); stride = v.get("byteStride", k * 4)
    raw = np.ndarray((a["count"], k), "<f4", bytes(b), off, (stride, 4))
    return raw.astype(float)


def mul(a, b):
    ax, ay, az, aw = np.moveaxis(np.asarray(a), -1, 0); bx, by, bz, bw = np.moveaxis(np.asarray(b), -1, 0)
    return np.stack([aw*bx+ax*bw+ay*bz-az*by, aw*by-ax*bz+ay*bw+az*bx, aw*bz+ax*by-ay*bx+az*bw, aw*bw-ax*bx-ay*by-az*bz], -1)


def inv(q): return np.asarray(q) * [-1, -1, -1, 1]


def rot(q, v):
    q = np.asarray(q); u, w = q[..., :3], q[..., 3:]
    t = 2 * np.cross(u, v)
    return v + w * t + np.cross(u, t)


def between(a, b):
    a = a / np.linalg.norm(a); b = b / np.linalg.norm(b)
    q = np.append(np.cross(a, b), 1 + a @ b)
    return q / np.linalg.norm(q)


def sample(t, v, times, quat, step):
    i = np.clip(np.searchsorted(t, times, "right") - 1, 0, len(t) - 1); k = np.minimum(i + 1, len(t) - 1)
    f = np.where(k > i, (times - t[i]) / np.where(k > i, t[k] - t[i], 1), 0).clip(0, 1)[:, None]
    if step: f = f * 0
    a, b = v[i], v[k]
    if quat: b = np.where((a * b).sum(1, keepdims=True) < 0, -b, b)
    r = a * (1 - f) + b * f
    return r / np.linalg.norm(r, axis=1, keepdims=True) if quat else r


class Rig:
    def __init__(self, j, prefix=""):
        self.n = j["nodes"]; self.parent = {}
        for i, n in enumerate(self.n):
            for c in n.get("children", []): self.parent[c] = i
        self.id = {n["name"][len(prefix):]: i for i, n in enumerate(self.n) if n.get("name", "").startswith(prefix)}
        self.order = []
        def walk(i):
            self.order.append(i)
            for c in self.n[i].get("children", []): walk(c)
        for r in j["scenes"][0]["nodes"]: walk(r)

    def fk(self, frames, R=None, T=None):
        R, T = R or {}, T or {}; gr, gp = {}, {}
        for i in self.order:
            r = R.get(i, np.tile(self.n[i].get("rotation", [0, 0, 0, 1]), (frames, 1)))
            t = T.get(i, np.tile(self.n[i].get("translation", [0, 0, 0]), (frames, 1)))
            p = self.parent.get(i)
            gr[i], gp[i] = (r, t) if p is None else (mul(gr[p], r), gp[p] + rot(gr[p], t))
        return gr, gp


def main(model, out, clip_dir, specs, keep=False):
    j, b = load(model); tgt = Rig(j, "mixamorig:"); new = {s.split("=")[0] for s in specs}
    j["animations"] = [a for a in j.get("animations", []) if keep and a["name"] not in new]
    tr, tp = tgt.fk(1)

    def add(arr, typ):
        while len(b) % 4: b.append(0)
        arr = np.asarray(arr, "<f4")
        j["bufferViews"].append({"buffer": 0, "byteOffset": len(b), "byteLength": arr.nbytes}); b.extend(arr.tobytes())
        a = {"bufferView": len(j["bufferViews"]) - 1, "componentType": 5126, "count": len(arr), "type": typ}
        if typ == "SCALAR": a.update(min=[float(arr.min())], max=[float(arr.max())])
        j["accessors"].append(a); return len(j["accessors"]) - 1

    for spec in specs:
        name, clip = spec.split("="); mirror = clip.endswith("~"); clip = clip.rstrip("~"); climb, hop = clip.endswith("^"), clip.endswith("!")
        clip, _, cut = clip.rstrip("^!").partition("@"); clip, _, lift = clip.partition(":")
        cj, cb = load(os.path.join(clip_dir, clip)); src = Rig(cj); sr, sp = src.fk(1); an = cj["animations"][0]
        end = max(accessor(cj, cb, s["input"])[-1, 0] for s in an["samplers"]); start, _, stop = cut.rpartition("-"); start = float(start or 0); end = min(end, float(stop or end))
        times = np.linspace(start, end, max(2, round((end - start) * FPS) + 1)); F = len(times); R, T = {}, {}
        for c in an["channels"]:
            path = c["target"]["path"]; node = c["target"]["node"]; s = an["samplers"][c["sampler"]]
            if path == "scale" or (path == "translation" and src.n[node]["name"] == "root"): continue
            v = sample(accessor(cj, cb, s["input"])[:, 0], accessor(cj, cb, s["output"]), times, path == "rotation", s.get("interpolation") == "STEP")
            (R if path == "rotation" else T)[node] = v
        gr, gp = src.fk(F, R, T)
        goal = {}
        for bone, sb in MAP.items():
            ti, si = tgt.id[bone], src.id[sb]; q = tr[ti][0]
            if bone in ALIGN:
                ch = ALIGN[bone]
                q = mul(between(tp[tgt.id[ch]][0] - tp[ti][0], sp[src.id[MAP[ch]]][0] - sp[si][0]), q)
            if mirror: si = src.id[sb[:-1] + {"l": "r", "r": "l"}[sb[-1]] if sb[-2:] in ("_l", "_r") else sb]
            delta = mul(gr[si], inv(sr[si][0]))
            if mirror: delta = delta * [1, -1, -1, 1]
            goal[ti] = mul(delta, np.tile(q, (F, 1)))
        samplers, channels = [], []; tin = add(times - start, "SCALAR"); cur = {}
        def track(node, path, arr, typ):
            samplers.append({"input": tin, "output": add(arr, typ), "interpolation": "LINEAR"})
            channels.append({"sampler": len(samplers) - 1, "target": {"node": node, "path": path}})
        for i in tgt.order:
            p = tgt.parent.get(i); pr = cur[p] if p is not None else np.tile([0., 0, 0, 1], (F, 1))
            if i in goal:
                local = mul(inv(pr), goal[i])
                for f in range(1, F):
                    if local[f] @ local[f - 1] < 0: local[f] *= -1
                track(i, "rotation", local, "VEC4"); cur[i] = goal[i]
            else: cur[i] = mul(pr, np.tile(tgt.n[i].get("rotation", [0, 0, 0, 1]), (F, 1)))
        hips, pel = tgt.id["Hips"], src.id["pelvis"]
        scale = tp[hips][0][1] / sp[pel][0][1]
        move = gp[pel] - sp[pel] + [0, float(lift or 0), 0]
        if climb: # same curve as ParkourMotor.ClimbPath
            ease = lambda x: (lambda c: c * c * (3 - 2 * c))(np.clip(x, 0, 1))
            t = (times - start) / (end - start); path = np.stack([ease((t - .4) / .6), ease(t / .6), ease((t - .4) / .6)], 1)
            move = move - path * (move[-1] - move[0])
        if hop:
            t = (times - start) / (end - start); line = move[0] + t[:, None] * (move[-1] - move[0])
            move[:, 1] -= 4 * t * (1 - t) * (move - line)[:, 1].max()
        if mirror: move = move * [-1, 1, 1]
        track(hips, "translation", np.array(tgt.n[hips]["translation"]) + move * scale, "VEC3")
        j["animations"].append({"name": name, "samplers": samplers, "channels": channels})
        # Ground speed the feet imply, for a character 1.8 m tall (source rig is about 1.8 m)
        foot = gp[src.id["ball_l"]]; low = foot[:, 1] < foot[:, 1].min() + 0.04
        v = np.gradient(foot, times, axis=0)[low]
        print(f"{name:14} {end:5.2f}s  planted-foot speed {np.median(np.hypot(v[:, 0], v[:, 2])):.1f} m/s")
    while len(b) % 4: b.append(0)
    j["buffers"][0]["byteLength"] = len(b)
    js = json.dumps(j, separators=(",", ":")).encode(); js += b" " * (-len(js) % 4)
    with open(out, "wb") as f:
        f.write(struct.pack("<4sII", b"glTF", 2, 28 + len(js) + len(b)) + struct.pack("<I4s", len(js), b"JSON") + js + struct.pack("<I4s", len(b), b"BIN\0") + b)


if __name__ == "__main__":
    args = sys.argv[1:]; keep = args[0] == "--keep"; args = args[keep:]
    main(*args[:3], args[3:], keep)
