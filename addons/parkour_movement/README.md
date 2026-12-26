# parkour_movement — module contract

Reusable Godot 4 C# parkour: one agility rating (1–20, 8 = normal) sets
speed, air control, maneuver duration, grip, and which maneuvers unlock.
See the root README for the maneuver/agility tables and install steps.
Graph rules: [../../MODULES.md](../../MODULES.md).

## Entry points (host-facing)

- `ParkourMotor` (Node, partial class across `movement/`, `climbing/`,
  `parkour/`, `freerunning/`, `magic/`): add as a child of your
  `CharacterBody3D`, set `Body`/`Collider`, call
  `Step(delta, velocity, wishDir)` before `MoveAndSlide()`.
  `CancelAll()` after teleport/respawn.
- `ParkourAgility` (Resource, `Rating`) and `AgilityTable` — the single
  source of truth for per-rating numbers. Tune there, nowhere else.
- `MoveSet` layers + `Motor.AlsoAllow` / `Motor.NeverAllow` per maneuver;
  switches `AllowMagic`, `AttemptBeyondSkill`, `LimitedGrip`,
  `ClumsyMovement`, `UseStamina`.
- Events on the motor (`Dashed`, `MantleStarted`, `Rolled`, `Landed`,
  `Hurt`, …) are the animation/sound/camera interface. Host owns the
  controller and animation; the motor never reaches into them.
- Support nodes, all optional: `ParkourCamera`, `ParkourRagdoll`,
  `MoveSounds`, `SlowMotion`, `ZipLine`, `ButtonMap`/`PadButtons`,
  `MoveList` (menu data).

## Dependencies

- May reference: **no other addon.** Godot + BCL only.
- Forbidden: `ParkourWeapons`, `ParkourClasses`, `WeaponCrafting`,
  `BuildingModule`, `CaptureTool`, `AgentAi`, and any `demo/` type.
  Weapons/classes build on this module, never the reverse. If combat
  needs a movement hook, add an event or a `Step` result field here.

## Test

```sh
godot --headless --fixed-fps 60 --path . res://tests/smoke_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/gymnastics_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/wall_grab_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/feel_test.tscn
godot --headless --fixed-fps 60 --path . res://tests/button_map_test.tscn
```

## Changing this module

Interface-first: new maneuvers start as a `Maneuver` enum value +
`AgilityTable` row + motor event, then the partial-class implementation
in its layer folder. Layers compile together — switch them off with
`MoveSet`, never delete a layer folder to slim a build. List old -> new
for every agility-table number you touch.
