# Keeps KORI's thighs inside the coat. As built, the back of the coat stays with the hips while a thigh swings
# back or out through it. This gives the coat's tail the thigh's weights and pulls the trousers under it inward.
# Run once on a fresh kori.glb from Iron Sparrow (it stops if the file is already fitted). Needs numpy.
# Run: python3 -I tools/fit-kori-coat.py demo/models/kori.glb
import json, struct, sys, numpy as np

path = sys.argv[1]
raw = bytearray(open(path, 'rb').read())
size = struct.unpack('<I', raw[12:16])[0]
gltf, start = json.loads(raw[20:20 + size]), 28 + size

def view(index):  # a writable window on an accessor
    a = gltf['accessors'][index]; b = gltf['bufferViews'][a['bufferView']]
    kind = np.dtype({5121: 'u1', 5123: '<u2', 5126: '<f4'}[a['componentType']])
    n = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}[a['type']]
    return np.ndarray((a['count'], n), kind, raw, start + b.get('byteOffset', 0) + a.get('byteOffset', 0),
                      (b.get('byteStride', n * kind.itemsize), kind.itemsize))

def smooth(a, b, x): t = np.clip((x - a) / (b - a), 0, 1); return t * t * (3 - 2 * t)

mesh = gltf['meshes'][0]['primitives'][0]
pos, uv, joints, weights = (view(mesh['attributes'][k]) for k in ('POSITION', 'TEXCOORD_0', 'JOINTS_0', 'WEIGHTS_0'))
tris = view(mesh['indices']).reshape(-1, 3)
skin = gltf['skins'][0]
bones = [gltf['nodes'][i]['name'].split(':')[-1] for i in skin['joints']]
rest = np.linalg.inv(view(skin['inverseBindMatrices']).reshape(-1, 4, 4).transpose(0, 2, 1).astype(float))
HIPS, LEFT, RIGHT = (bones.index(n) for n in ('Hips', 'LeftUpLeg', 'RightUpLeg'))
hip, knee = rest[LEFT][:3, 3], rest[bones.index('LeftLeg')][:3, 3]

def garment(x, y, w, h):  # the vertices drawn from one cell of the texture
    c = uv[tris] * 1024
    return np.unique(tris[((c >= [x - .6, y - .6]) & (c <= [x + w + .6, y + h + .6])).all((1, 2))])
coat, trousers = garment(0, 0, 576, 512), garment(256, 512, 256, 512)

full = np.zeros((len(pos), len(bones)))
np.add.at(full, (np.arange(len(pos))[:, None], joints.astype(int)), weights / 65535)
hem = [k for k in coat if pos[k][1] < 1.02]
if full[hem][:, HIPS].max() < .01: sys.exit('already fitted')

for k in coat:  # the coat below the belt: hips at the top, all thigh from the crotch down
    x, y, _ = pos[k]
    if y > 1.56: continue
    h, l, r = full[k][[HIPS, LEFT, RIGHT]]; total = h + l + r
    left = l / (l + r) if l + r > .05 else smooth(-.06, .06, x)
    leg = max(1 - smooth(1.27, 1.5, y), 1 - h / total)
    w = np.zeros(len(bones)); w[[HIPS, LEFT, RIGHT]] = 1 - leg, leg * left, leg * (1 - left)
    top = np.argsort(-w)[:4]
    weights[k] = np.round(w[top] * 65535); joints[k] = np.where(weights[k] > 0, top, 0)

for k in trousers:
    x, y, z = old = pos[k].astype(float); new = old.copy()
    if .83 < y < 1.6:  # thinner thighs, except in front, where the coat is open
        bone = (hip + (knee - hip) * np.clip((hip[1] - y) / (hip[1] - knee[1]), 0, 1)) * [np.sign(x) or 1, 1, 1]
        d = (old - bone) * [1, 0, 1]
        if abs(x) < abs(bone[0]): d[0] *= .3
        new -= d * .25 * smooth(.83, .95, y) * (1 - smooth(1.48, 1.6, y)) * (1 - .65 * smooth(0, .08, z - bone[2]))
    if y < 1.6 and full[k][HIPS] > .03 or 1.2 < y < 1.45:  # a flatter seat
        s = .5 * (1 - smooth(1.5, 1.62, y))
        new[2] -= (min(new[2], -.05) + .05) * s; new[0] *= 1 - .3 * s
    pos[k] = new

open(path, 'wb').write(raw)
print('fitted', path)
