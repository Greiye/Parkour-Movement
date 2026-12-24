/* Builds the campaign's tavern with the BuildingModule (https://github.com/Greiye/BuildingModule):
     node tools/tavern.mjs path/to/BuildingModule [output folder]
   The file also opens in its sandbox. Markers say where the campaign puts doors, lights, enemies and loose props. */
import fs from 'node:fs';
import path from 'node:path';
import { pathToFileURL } from 'node:url';

const home = path.resolve(process.argv[2] ?? '../BuildingModule'), load = f => import(pathToFileURL(path.join(home, f)));
const { BuildWorld } = await load('core/BuildWorld.js');
const { toBuildingFile } = await load('core/BuildingFile.js');
const { ThreeBuildAdapter } = await load('adapters/three/ThreeBuildAdapter.js');

const w = new BuildWorld(), markers = [], missed = [];
const lay = (cells, m) => { const r = w.place(cells, m); if (!r.valid) missed.push(`${m} at ${cells[0]}: ${r.reason}`); };
const block = (x0, y0, z0, x1, y1, z1, m) => {     // from, up to but not including
  const cells = [];
  for (let y = y0; y < y1; y++) for (let x = x0; x < x1; x++) for (let z = z0; z < z1; z++) cells.push([x, y, z]);
  lay(cells, m);
};
// A wall from a to b with openings [from, to, y0, y1], its lowest metre in another material
const wall = (axis, at, a, b, high, open = [], low = 'stone', up = 'plaster') => {
  const top = Math.max(2, ...open.map(o => o[3])), rows = [[low], [up], ['core'], [up]];     // a beam over the openings, before what it carries
  for (let i = a; i < b; i++) for (let y = 1; y <= high; y++) {
    if (open.some(([f, t, y0, y1]) => i >= f && i < t && y >= y0 && y <= y1)) continue;
    const beam = open.some(([f, t]) => i >= f - 1 && i <= t) && y === top + 1;
    rows[y <= 2 ? 0 : beam ? 2 : y <= top ? 1 : 3].push(axis === 0 ? [i, y, at, 0] : [at, y, i, 1]);
  }
  for (const [m, ...edges] of rows) if (edges.length) lay(edges, m);
};
const decor = (type, hit, r = 0) => { const d = w.placeDecor(w.decorPreview(type, hit, r)); if (!d) missed.push(`${type} at ${hit.cell}: ${w.decorPreview(type, hit, r).reason}`); return d; };
const stand = (type, x, z, r = 0, y = 0) => decor(type, { cell: [x, y, z], normal: [0, 1, 0], point: { x: x / 2, y: (y + 1) / 2, z: z / 2 } }, r);
const on = (type, d, dx = 0, dz = 0) => d && decor(type, { cell: [0, 0, 0], normal: [0, 1, 0], decorId: d.id, point: { x: d.pos.x + dx, y: 0, z: d.pos.z + dz } });
const hang = (type, x, y, z, axis, side) => decor(type, { cell: [x, y, z], edge: [x, y, z, axis], normal: axis === 0 ? [0, 0, side] : [side, 0, 0], point: { x: x / 2, y: y / 2, z: z / 2 } });
const under = (type, x, y, z) => decor(type, { cell: [x, y, z], normal: [0, -1, 0], point: { x: x / 2, y: y / 2, z: z / 2 } });
const mark = (kind, x, z, more = {}) => markers.push({ kind, x, y: 0.5, z, ...more });      // metres

const H = 9;                                                        // cells to the ceiling: 4.5 m
const door = [-2, 2, 1, 5];                                         // 2 m wide, 2.5 m high

// Floors: the street, the tavern, the back room with a den on each side, the cellar master's hall
block(-24, 0, -24, 24, 1, 0, 'stone');
const ring = (x0, z0, x1, z1, m) => { block(x0, 0, z0, x1, 1, z0 + 1, 'stone'); block(x0, 0, z1 - 1, x1, 1, z1, 'stone'); for (const x of [x0, x1 - 1]) block(x, 0, z0 + 1, x + 1, 1, z1 - 1, 'stone'); block(x0 + 1, 0, z0 + 1, x1 - 1, 1, z1 - 1, m); };
ring(-16, 0, 16, 36, 'wood');   // walls need a stone footing
block(-20, 0, 36, 20, 1, 76, 'stone');
for (const x of [-28, 20]) block(x, 0, 50, x + 8, 1, 62, 'stone');
ring(-18, 76, 18, 112, 'core');
block(-5, 0, 112, 5, 1, 120, 'stone');

// Walls
wall(0, 0, -16, 16, H, [door, [-12, -8, 3, 5], [8, 12, 3, 5]], 'stone');
for (const x of [-16, 16]) wall(1, x, 0, 36, H);
wall(0, 36, -20, 20, H, [door]);
for (const [x, out] of [[-20, -28], [20, 28]]) {
  wall(1, x, 36, 76, H, [[52, 60, 1, 6]], 'stone', 'brick');
  wall(1, out, 50, 62, 7, [], 'stone', 'brick');
  for (const z of [50, 62]) wall(0, z, Math.min(x, out), Math.max(x, out), 7, [], 'stone', 'brick');
}
wall(0, 76, -20, 20, H, [door], 'stone', 'brick');
for (const x of [-18, 18]) wall(1, x, 76, 112, H, [], 'stone', 'plaster');
wall(0, 112, -18, 18, H, [[-3, 3, 1, 6]], 'stone', 'plaster');
for (const x of [-5, 5]) wall(1, x, 112, 120, 7, [], 'stone', 'plaster');
wall(0, 120, -5, 5, 7, [], 'stone', 'plaster');

// Ceilings
block(-17, H + 1, -2, 17, H + 2, 36, 'core');
block(-20, H + 1, 36, 20, H + 2, 76, 'core');
for (const x of [-28, 20]) block(x, 8, 50, x + 8, 9, 62, 'core');
block(-18, H + 1, 76, 18, H + 2, 112, 'core');
block(-5, 8, 112, 5, 9, 120, 'core');

// --- the tavern: bar on the left, fire on the right, a clear way down the middle
block(-11, 1, 8, -10, 3, 26, 'core');
for (const z of [9, 13, 17, 21, 24]) stand('barrel', -16, z);
for (const z of [11, 15, 19]) stand('bookshelf', -16, z + 1, 1);
stand('hearth', 15, 18, 3);
stand('rug', 11, 18, 1);
stand('rug', 0, 6); stand('rug', 0, 28);
for (const [x, z] of [[14, 2], [-15, 2], [14, 33], [-15, 33]]) stand(z === 2 ? 'fern' : 'barrel', x, z);
for (const [x, z] of [[0, 9], [0, 24], [8, 16], [-7, 16]]) under('chandelier', x, H + 1, z);
for (const z of [4, 12, 24, 32]) hang('torch', 16, 5, z, 1, -1);
for (const z of [4, 30]) hang('torch', -16, 5, z, 1, 1);
for (const z of [8, 28]) hang('banner', 16, 7, z, 1, -1);
for (const x of [-10, 9]) { hang('painting', x, 5, 36, 0, -1); hang('banner', x + (x < 0 ? 4 : -4), 7, 36, 0, -1); }

// --- the back room: bare, posts to fight round
for (const [x, z] of [[-9, 46], [8, 46], [-9, 65], [8, 65]]) block(x, 1, z, x + 1, H + 1, z + 1, 'core');
for (const [x, z] of [[-19, 37], [-18, 37], [-19, 38], [18, 37], [17, 37], [18, 38], [-19, 74], [-18, 74], [18, 74], [18, 73]]) stand('barrel', x, z);
for (const [x, z] of [[-12, 38], [12, 38]]) stand('workbench', x, z);
for (const z of [42, 48, 64, 70]) for (const [x, s] of [[-20, 1], [20, -1]]) hang('torch', x, 5, z, 1, s);
for (const x of [-10, 9]) hang('banner', x, 7, 76, 0, -1);
for (const [x, z] of [[-10, 56], [10, 56], [0, 46], [0, 66]]) under('chandelier', x, H + 1, z);

// --- the boss's hall: a low stage at the end, a way in behind it
block(-10, 1, 102, 10, 2, 110, 'wood');
stand('rug', 0, 90); stand('rug', 0, 96);
for (const [x, z] of [[-17, 109], [-16, 109], [-17, 108], [16, 109], [15, 109], [16, 108]]) stand('barrel', x, z);
for (const [x, z, r] of [[-17, 92, 1], [17, 92, 3]]) stand('hearth', x, z, r);
for (const x of [-15, 14]) stand('chest', x, 78);
for (const z of [82, 100]) for (const [x, s] of [[-18, 1], [18, -1]]) hang('torch', x, 5, z, 1, s);
for (const x of [-13, -7, 6, 12]) hang('banner', x, 7, 112, 0, -1);
for (const z of [86, 98]) for (const x of [-7, 7]) under('chandelier', x, H + 1, z);

// --- markers, in metres
mark('entrance', 0, 0, { side: 'n' });
mark('start', 0, -7);
mark('sign', 0, -1.05);
mark('door', 0, 18, { id: 'waves' }); mark('door', 0, 38, { id: 'boss' });
mark('checkpoint', 0, 20, { id: 'waves' }); mark('checkpoint', 0, 40, { id: 'boss' });
for (const [x, z, range] of [[0, 4.5, 11], [4, 11, 11], [-3.5, 11, 10], [-5, 24, 13], [5, 32, 13], [-3.5, 43, 12], [3.5, 49, 12]]) mark('light', x, z, { range });
for (const s of [-1, 1]) for (const [d, z] of [[12.6, 27], [12.6, 28.8], [11.4, 27.9], [11, 26.8]]) mark('foe', s * d, z);
for (const s of [-1, 1]) mark('mouth', s * 9, 28);        // of the dens
mark('boss', 0, 53);
for (const x of [-1.2, 1.2]) mark('help', x, 58);
for (const [x, z, yaw] of [[-7.1, 8, 90], [-4.6, 7.2, -90], [6.4, 13.2, 180]]) mark('patron', x, z, { yaw });
// Tables with stools round them, then loose things. "room" is where they are, and one is taken at random for each
for (const [x, z] of [[4, 4], [5.5, 14.5], [-2.8, 15]]) mark('table', x, z, { room: 'tavern' });
for (const [x, z] of [[-6, 21], [6, 21], [-6.5, 34], [6.5, 34]]) mark('table', x, z, { room: 'waves' });
for (const [x, z] of [[-6, 41.5], [6, 41.5], [-6, 48.5], [6, 48.5]]) mark('table', x, z, { room: 'boss' });
for (const z of [5, 7, 9, 11]) mark('bar', -5.25, z, { room: 'tavern', y: 1.5 });
for (const [x, z] of [[-3, 22], [3, 22], [-8.5, 24], [8.5, 24], [-2, 27], [2, 29], [-8.5, 31.5], [8.5, 31.5], [-3, 34], [3.5, 33], [-6.5, 28], [6.5, 28]]) mark('prop', x, z, { room: 'waves' });
for (const [x, z] of [[-3, 41], [3, 41], [-7.5, 44], [7.5, 44], [-4, 46.5], [4, 46.5], [-2, 49], [2.5, 49.5]]) mark('prop', x, z, { room: 'boss' });
w.markers = markers;

// The module draws its furniture with three.js. This is just enough of it to read off the shapes.
class Vec { constructor(x = 0, y = 0, z = 0) { this.set(x, y, z); } set(x, y, z) { Object.assign(this, { x, y, z }); return this; } }
class Group { constructor() { Object.assign(this, { children: [], position: new Vec(), rotation: new Vec(), userData: {} }); } add(o) { this.children.push(o); } }
class Mesh extends Group { constructor(geometry, material) { super(); Object.assign(this, { geometry, material }); } }
const shape = make => class { constructor(...a) { [this.kind, ...this.dims] = make(...a); } };
const THREE = {
  Group, Mesh, Color: class { constructor(hex) { this.hex = hex; } }, MeshStandardMaterial: class { constructor(o) { Object.assign(this, o); } },
  BoxGeometry: shape((a, b, c) => ['b', a, b, c]), CylinderGeometry: shape((a, b, c) => ['c', a, b, c]),
  ConeGeometry: shape((r, h) => ['c', 0, r, h]), TorusGeometry: shape((r, t) => ['t', r, t]),
};
const times = ([ax, ay, az, aw], [bx, by, bz, bw]) => [aw * bx + ax * bw + ay * bz - az * by, aw * by - ax * bz + ay * bw + az * bx, aw * bz + ax * by - ay * bx + az * bw, aw * bw - ax * bx - ay * by - az * bz];
const turn = (i, a) => { const q = [0, 0, 0, Math.cos(a / 2)]; q[i] = Math.sin(a / 2); return q; };
const round = (v, n) => Math.round(v * n) / n || 0;

function fittings(ids) {
  const colors = [], parts = [], adapter = { T: THREE, world: w, glowMul: 1 };
  const colour = hex => { if (!colors.includes(hex)) colors.push(hex); return colors.indexOf(hex); };
  for (const id of ids) {
    const d = w.decor.get(id), yaw = turn(1, d.yaw), [c, s] = [Math.cos(d.yaw), Math.sin(d.yaw)];
    for (const m of ThreeBuildAdapter.prototype.makeDecor.call(adapter, d.type).children) {
      const { x, y, z } = m.position, r = m.rotation, glow = m.material.emissive?.hex;
      const q = times(yaw, times(times(turn(0, r.x), turn(1, r.y)), turn(2, r.z)));
      parts.push([m.geometry.kind, colour(glow ?? m.material.color), glow ? 1 : 0, ...[d.pos.x + c * x + s * z, d.pos.y + y, d.pos.z - s * x + c * z].map(v => round(v, 1e3)), ...q.map(v => round(v, 1e4)), ...m.geometry.dims.map(v => round(v, 1e3))]);
    }
  }
  return { colors, parts };
}

if (missed.length) throw new Error('Could not place: ' + missed.join('; '));
const file = toBuildingFile(w, { name: 'Tavern', front: '-z', vines: 0, fittings });
const out = path.join(process.argv[3] ?? 'demo/buildings', 'tavern.building.json');
fs.writeFileSync(out, JSON.stringify(file));
console.log(`${out}: ${file.world.cells.length} blocks, ${file.world.walls.length} walls, ${file.world.decor.length} pieces of furniture, ${markers.length} markers`);
