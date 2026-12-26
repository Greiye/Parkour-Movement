# Modules

**Modules separate, repos few.** One repo per game, many modules inside it.
A module gets its own repo only when all three hold: (1) a second game
actually consumes it, (2) its interface is stable (a file format or small
API, not daily-changing code), (3) a different runtime or release cadence.
BuildingModule and Module-Language-Learning meet that bar and live in their
own repos; everything in `addons/` here does not — yet. Extract on second
use, not first: build it in-repo, split it out when another game pulls it
in anger.

Why: cross-module features land as one atomic PR with one test run, an LLM
(or human) can grep every caller before changing an interface, and there is
no version skew or copy-sync between repos.

## Dependency graph

Arrows point from a module to what it may reference. Anything not listed is
forbidden. `demo/` may reference every addon; addons must never reference
`demo/`.

| Module | Namespace | May reference | Owns |
|---|---|---|---|
| `addons/agent_ai` | `AgentAi` | — (plain C#, no Godot) | game-agnostic AI minds |
| `addons/building_module` | `BuildingModule` | — | BuildingModule `.building.json` reader |
| `addons/capture_tool` | `CaptureTool` | — | photo / clip capture |
| `addons/parkour_movement` | `ParkourMovement` | — | agility-rated parkour motor |
| `addons/parkour_weapons` | `ParkourWeapons` | parkour_movement | carried weapons, familiarity |
| `addons/weapon_crafting` | `WeaponCrafting` | parkour_weapons (`WeaponFamiliarity` only) | crafting bench + pure core |
| `addons/parkour_classes` | `ParkourClasses` | parkour_movement, parkour_weapons, agent_ai | classes, combat, enemies/allies |

Enforced by `tools/check_boundaries.py` (stdlib Python, scans
`addons/**/*.cs` for cross-module namespace and demo references):

```sh
python3 tools/check_boundaries.py   # exit 1 + file:line list on violation
```

Run it before pushing any PR that touches more than one addon. Wiring it
into CI is part of the CI PR; until then it is a manual gate.

Each module's contract — purpose, entry points, allowed/forbidden
dependencies, test commands — is in its folder's `README.md`. Read the
contract before changing a module; it is written for LLM builders first.

## Adding a module

1. Write `addons/<name>/README.md` (the contract) before the code:
   purpose, entry points, allowed dependencies, test commands.
2. One namespace per module, matching the folder's PascalCase name.
3. Add the module to the graph table above and to `NAMESPACES`/`ALLOWED`
   in `tools/check_boundaries.py` in the same PR.
4. Depend only downward in the graph. If you need something from a module
   above you, move the shared type down or invert with an event/interface
   owned by the lower module — do not add an upward reference.
5. Ship a headless test scene under `tests/` and name it in the contract.

## Changing across modules

Interface-first, in one PR, reviewable in order:

1. Shared types, enums, and events in the lower module.
2. Implementations in each module that consumes them.
3. Demo wiring last.

Never skip or disable a test to land a cross-module change; if a test
encodes the old interface, update its assertions to the new one and say so
in the PR. List old -> new values for any tuning numbers changed.
