# weapon_crafting — module contract

Make a weapon by hand: pull/whittle a handle, knap a flint blade, bind
them, string a bow. Length decides the weapon form; familiarity and wear
follow it into fights. Graph rules: [../../MODULES.md](../../MODULES.md).

## Layout (the pattern other modules copy)

- `core/` — **pure C#, zero Godot types**: `Part`, `Solid`, `Tools`,
  `Forms`, `Bow`/`BowMesh`, `Weapon`, `WeaponFile`, `Catalog`. Geometry,
  mass, sharpness, save/replay of strokes. Keep it engine-agnostic; it is
  the first candidate if a Rust core is ever built.
- `godot/` — the adapter: `WeaponBench` (Node3D), `BenchPanel`,
  `BenchPad`, `BowRange`, `ArrowFlock`, `Meshes`, `StatBars`.
- `practice/` — `Practice : IPractice`, plugging crafted-weapon practice
  into familiarity. Hosts may substitute their own `IPractice`.

## Entry points (host-facing)

- `WeaponBench` node + `Station` enum (Bench/Mat/Bind/Stump/Bow/Range).
- `WeaponFile` save/load (`.weapon.json` / `.bow.json`, stroke replay).
- `Forms`/`Form`/`Move` for what a finished weapon does in a fight;
  hand the result to parkour_weapons as a `MadeWeapon`.

## Dependencies

- May reference: **parkour_weapons, `WeaponFamiliarity` only**
  (from `practice/Practice.cs`).
- Forbidden: `ParkourMovement`, `ParkourClasses`, `BuildingModule`,
  `CaptureTool`, `AgentAi`, any `demo/` type — and Godot types anywhere
  under `core/`.

## Test

```sh
godot --headless --fixed-fps 60 --path . res://tests/crafting_core_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/crafting_bench_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/stretch_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/stretch_bench_test.tscn
```

## Changing this module

Core first, adapter second: a crafting rule changes in `core/` with a
core test, then the bench UI follows. Wear-per-blow and damage scale are
tuned by feel in `Weapon.Strike` / `Weapon.Measure` — list old -> new.
