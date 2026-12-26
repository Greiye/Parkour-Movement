# agent_ai

A game-agnostic AI base for enemies, robots and NPCs, in plain C#. It has no Godot code and knows nothing about this game: a small adapter joins it on. Here that is [`EnemyMind`](../parkour_classes/enemies/EnemyMind.cs).

It is a port of `agent-ai` in [Greiye/CultQuarry](https://github.com/Greiye/CultQuarry/tree/main/agent-ai), whose README explains each part. Config files and saves are the same in both. Keep game code out of it, and make a change to how it behaves in both.

```csharp
using AgentAi;

var group = new AgentGroup(config, seed);                       // a JsonObject. Mistakes in it throw, with a list of what is wrong
group.AddAgent("g1", null, new() { ["type"] = "guard" });

group.Senses.Report("g1", "player", new Dictionary<string, double> { ["sight"] = 0.6 }, place, group.Now);
group.Tick(dt);                                                 // simulation time, at any rate
foreach (var e in group.TakeEvents()) { /* BarkEvent, SenseEvent, AlertEvent, UnlockEvent */ }

group.Switches.Set("toying.wound", false);                      // for all of them
group.Switches.Set("senses", false, "g1");                      // or for one
string save = group.ToJson().ToJsonString();                    // and Restore(JsonNode.Parse(save))
```

| Part | What it does |
|---|---|
| `Senses`, `Alert`, `Conditions`, `Traits` | Doubt, then certainty. A shared alert level. Stun and blinding. Levels of sight, hearing and intelligence |
| `Habits`, `Memory`, `Unlocks` | Counters what someone keeps doing. Grudges and gratitude. Behavior that opens as play goes on |
| `Roles`, `Needs`, `Barks` | Who does what. Business of their own. Saying what they are really doing |
| `Toying` | Watches from afar, shoots close by, wounds without killing |
| `Human`, `Mimic` | Late, imperfect and distracted like a person. Moves as recorded people did (none are recorded yet) |
| `Switches`, `Blackboard`, `Tree`, `Rng` | On/off for each part. Values that expire. A small behavior tree. Seeded random numbers |

Each option is explained at the top of its file.

`res://tests/agent_ai_test.tscn` replays the calls in `conformance/` and compares every result with the original's, also with a save and reload after each step. `core.json` and `hunters.json` are the original's own. `random.json` and `mistakes.json` were recorded from it.

## Module contract

Graph rules: [../../MODULES.md](../../MODULES.md).

- **Purpose:** game-agnostic enemy/NPC minds — senses, memory, needs,
  traits, behaviour trees, barks — as plain C# with JSON config and
  saves. Port of `agent-ai` in Greiye/CultQuarry; behaviour changes are
  made in both copies, config/save formats stay identical.
- **Entry points:** `AgentGroup` (construct with config + seed,
  `AddAgent`, `Senses.Report`, `Tick(dt)`, `TakeEvents()`),
  `Switches.Set` (global or per-agent), `ToJson`/`Restore`. Events are
  `AiEvent` records (`BarkEvent`, `SenseEvent`, `AlertEvent`,
  `UnlockEvent`). The host adapter here is `EnemyMind` in
  parkour_classes — the only file allowed to know both sides.
- **May reference:** nothing. No Godot types, no other addon, no `demo/`.
  If it needs game state, the host reports it through `Senses`.
- **Test:**
  ```sh
  godot --headless --fixed-fps 60 --path . res://tests/agent_ai_test.tscn
  ```
  Conformance fixtures live in `conformance/*.json`; a behaviour change
  updates the fixture and the CultQuarry copy together.
