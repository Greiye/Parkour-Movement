"""
Makes demo/models/soldier_woman.glb from the woman.glb that character-designer builds (assets-src/character):
  python3 tools/soldier_woman/build.py <woman.glb> demo/models/soldier_woman.glb
One mesh called KORI with a surface a picture, as tall as Kori, without sizes to slide: so it goes wherever Kori's own
meshes go (Outfits.cs). woman.face.json next to it is copied too, for demo/Expressions.cs. Needs numpy.
"""
import json, struct, sys
from pathlib import Path
import numpy as np

TALL = 2.79  # Kori, and DemoPlayer.ModelHeight
source, target = map(Path, sys.argv[1:3])
raw = source.read_bytes()
size = struct.unpack('<I', raw[12:16])[0]
g, data = json.loads(raw[20:20 + size]), raw[28 + size:]
KIND = {5121: 'u1', 5123: '<u2', 5125: '<u4', 5126: '<f4'}
WIDE = {'SCALAR': 1, 'VEC2': 2, 'VEC3': 3, 'VEC4': 4, 'MAT4': 16}


def read(i):
    a = g['accessors'][i]
    at = g['bufferViews'][a['bufferView']].get('byteOffset', 0) + a.get('byteOffset', 0)
    return np.frombuffer(data, KIND[a['componentType']], a['count'] * WIDE[a['type']], at).reshape(a['count'], -1)


chunks, views, accessors, at = [], [], [], 0


def push(b, goal=None):
    global at
    views.append({'buffer': 0, 'byteOffset': at, 'byteLength': len(b), **({'target': goal} if goal else {})})
    b += b'\0' * (-len(b) % 4)
    chunks.append(b)
    at += len(b)
    return len(views) - 1


def write(a, like, goal=None, bounds=False):
    accessors.append({'bufferView': push(a.tobytes(), goal), 'componentType': like['componentType'], 'count': len(a), 'type': like['type'],
                      **({'min': a.min(0).tolist(), 'max': a.max(0).tolist()} if bounds else {})})
    return len(accessors) - 1


drawn = [(n, p) for n in g['nodes'] if 'mesh' in n for p in g['meshes'][n['mesh']]['primitives']]
scale = float(TALL / max(read(p['attributes']['POSITION'])[:, 1].max() for _, p in drawn))
prims = []
for m in range(len(g['materials'])):
    of = [p for _, p in drawn if p['material'] == m]
    if not of:
        continue
    attributes = {}
    for key in ('POSITION', 'NORMAL', 'TEXCOORD_0', 'JOINTS_0', 'WEIGHTS_0'):
        a = np.vstack([read(p['attributes'][key]) for p in of])
        if key == 'POSITION':
            a = (a * scale).astype('<f4')
        attributes[key] = write(a, g['accessors'][of[0]['attributes'][key]], 34962, key == 'POSITION')
    start = np.cumsum([0] + [len(read(p['attributes']['POSITION'])) for p in of])
    index = np.vstack([read(p['indices']).astype(int) + s for p, s in zip(of, start)])
    prims.append({'attributes': attributes, 'indices': write(index.astype('<u2'), {'componentType': 5123, 'type': 'SCALAR'}, 34963), 'material': m})
skin = g['skins'][0]
binds = read(skin['inverseBindMatrices']).copy()
binds[:, 12:15] *= scale
skin['inverseBindMatrices'] = write(binds, {'componentType': 5126, 'type': 'MAT4'})
for image in g['images']:
    v = g['bufferViews'][image['bufferView']]
    image['bufferView'] = push(data[v.get('byteOffset', 0):][:v['byteLength']])
keep = [i for i, n in enumerate(g['nodes']) if 'mesh' not in n]
assert keep == list(range(len(keep)))  # the parts come last
nodes = g['nodes'][:len(keep)]
for n in nodes:
    if 'translation' in n:
        n['translation'] = [v * scale for v in n['translation']]
    if 'children' in n:
        n['children'] = [c for c in n['children'] if c < len(keep)]
nodes[g['nodes'].index(next(n for n in nodes if n['name'] == 'Armature'))].setdefault('children', []).append(len(nodes))
nodes.append({'name': 'KORI', 'mesh': 0, 'skin': 0})
g.update(nodes=nodes, meshes=[{'name': 'KORI', 'primitives': prims}], accessors=accessors, bufferViews=views, buffers=[{'byteLength': at}])
text = json.dumps(g, separators=(',', ':')).encode()
text += b' ' * (-len(text) % 4)
body = b''.join(chunks)
target.write_bytes(struct.pack('<4sII', b'glTF', 2, 28 + len(text) + len(body)) + struct.pack('<I4s', len(text), b'JSON') + text + struct.pack('<I4s', len(body), b'BIN\0') + body)
sheet = json.loads(source.with_suffix('.face.json').read_text())
target.with_suffix('.face.json').write_text(json.dumps(sheet, separators=(',', ':')) + '\n')
print(f'{sum(accessors[p["indices"]]["count"] for p in prims) // 3} triangles, {len(prims)} surfaces, scale {scale:.4f}, {target.stat().st_size / 1e6:.2f} MB')
