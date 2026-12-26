# Parkour Movement

A reusable Godot 4 (C#) parkour module for high-agility characters. One **agility rating (1–20)** sets movement speed, air control, how fast maneuvers run, and which maneuvers a character can use.

Rating 8 is normal movement. Rating 1 is a ponderous character: unfit and in heavy, ill-fitting armor. Rating 20 is the agility peak.

Modules and their dependency rules: [MODULES.md](MODULES.md) — read it (and the module's own README contract) before changing an addon.

## Maneuvers
| Maneuver | Unlocks at | Scales with rating |
|---|---|---|
| Vault (speed, step, kong, lazy, window dive) | 1 | Obstacles 0.4 m up to 0.80–1.37 m high and 1.2 m thick, with no loss of speed |
| Ledge grab, hang, shimmy, climb up, drop | 5 | Shimmy and climb speed. Hands give out after 2 s at 1, 10 s at 8, 139 s at 20 |
| Step up, stairs | 1 | Blocks up to 0.30–0.87 m (0.51 m at 8), automatic and without slowing |
| Beam balance | 1 | Walking speed 0.7–5 m/s. Lean grows by itself at every rating, faster below 8: steer against it |
| Crouch, crawl, prone | 1 | – |
| Zip line | 4 | – |
| Mantle (ledge pull-up) | 6 | Reach 0.9–1.6 m above the feet at the grab (a standing jump adds about 1.3 m), duration |
| Slide | 7 | Needs a run first, and ends lying face up, feet first, unless you jump out of it. Lasts 0.70–1.09 s, faster at higher ratings; lowers the collider and stays low until there is headroom |
| Pole climb | 7 | Climbing speed |
| Precision jump | 8 | Reach |
| Bar swing, pipe hang | 8 | Speed along a pipe |
| Sprint | 1 | ×1.27–1.42 on top of move speed |
| Roll (landing) | 9 | Momentum kept from a fall. Goes the way the body is falling: forward, back or sideways |
| Run up a wall | 9 | Gains 2.1–2.65 m, then the hands catch a top up to 1.9 m higher |
| Wall kick | 10 | 1 kick at 10, 2 at 14, 3 at 18, each on a different wall. Direction and view are forced for 0.41–0.23 s |
| Cat leap | 10 | Carries as far as you run fast |
| Tic-tac | 10 | Distance |
| Corner swing | 11 | – |
| Ledge jump (up or sideways) | 10 | Reach 1.6–2.4 m |
| Wall run | 11 | Lasts 0.8–1.7 s; 1 run per airtime at 11, 2 at 15, 3 at 19, each on a different wall |
| Dash / air dash | 12 | Cooldown 1.5–0.7 s, air dashes 1 at 12, 2 at 16, 3 at 20 |
| Round-off | 12 | Distance |
| Wallspin (free-running) | 12 | Distance |
| Cartwheel | 6 | Speed from standing |
| Handstand, walking on the hands | 9 | Walking speed |
| One-handed cartwheel; kip-up | 10 | Speed; time to get up |
| Front handspring | 11 | Distance |
| Backflip, also off a wall; chained backflips | 13 | Distance |
| Front flip, vault flip (free-running) | 13 | Distance |
| Flyaway off a bar; layout | 13 | – |
| Side aerial, also off a wall or wall-run | 14 | Distance |
| Giant swing; handspring off a kong vault | 14 | – |
| Webster; release move from bar to bar | 15 | Distance |
| Twist | 16 | – |

**Every move can be attempted below its rating, but it goes wrong.** Up to 3 ratings short, it works weakly or briefly and usually ends in a stumble. Further short, or in any flip or precision jump, it ends in a ragdoll. See [Attempts and grip](#attempts-and-grip).

## Agility table
| Rating | Label | Move speed | Sprint | Air control | Maneuver time | Mantle height | Roll momentum | Dash cooldown | Wall kicks | Air dashes | Slide | Wall run | Wall runs | Ledge jump | Grip | Clumsiness | Unlocked |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Ponderous | ×0.72 | ×1.38 | ×0.58 | ×1.45 | – | – | – | 0 | 0 | – | – | 0 | – | 2 s | 100% | Vault |
| 2 | Ponderous | ×0.75 | ×1.39 | ×0.64 | ×1.41 | – | – | – | 0 | 0 | – | – | 0 | – | 2 s | 86% | Vault |
| 3 | Ponderous | ×0.78 | ×1.39 | ×0.70 | ×1.36 | – | – | – | 0 | 0 | – | – | 0 | – | 3 s | 71% | Vault |
| 4 | Sluggish | ×0.81 | ×1.40 | ×0.76 | ×1.32 | – | – | – | 0 | 0 | – | – | 0 | – | 4 s | 57% | Vault, Zip line |
| 5 | Sluggish | ×0.83 | ×1.40 | ×0.82 | ×1.29 | – | – | – | 0 | 0 | – | – | 0 | – | 5 s | 43% | Vault, Ledge grab, Zip line |
| 6 | Sluggish | ×0.86 | ×1.41 | ×0.88 | ×1.25 | 0.90 m | – | – | 0 | 0 | – | – | 0 | – | 6 s | 29% | Vault, Ledge grab, Mantle, Zip line, Cartwheel |
| 7 | Normal | ×0.89 | ×1.41 | ×0.94 | ×1.21 | 0.95 m | – | – | 0 | 0 | 0.70 s | – | 0 | – | 8 s | 14% | Vault, Ledge grab, Mantle, Slide, Pole climb, Zip line, Cartwheel |
| 8 | Normal | ×0.92 | ×1.42 | ×1.00 | ×1.18 | 1.00 m | – | – | 0 | 0 | 0.73 s | – | 0 | – | 10 s | 0% | Vault, Ledge grab, Mantle, Slide, Pole climb, Precision jump, Bar swing, Zip line, Cartwheel |
| 9 | Normal | ×0.95 | ×1.41 | ×1.06 | ×1.12 | 1.05 m | 0.02 | – | 0 | 0 | 0.76 s | – | 0 | – | 12 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Pole climb, Precision jump, Bar swing, Zip line, Cartwheel, Handstand |
| 10 | Agile | ×0.99 | ×1.40 | ×1.12 | ×1.06 | 1.10 m | 0.04 | – | 1 | 0 | 0.79 s | – | 0 | 1.6 m | 15 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Cartwheel, Handstand, One-handed cartwheel, Kip-up |
| 11 | Agile | ×1.02 | ×1.39 | ×1.18 | ×1.01 | 1.15 m | 0.06 | – | 1 | 0 | 0.55 s | 0.8 s | 1 | 1.7 m | 19 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring |
| 12 | Agile | ×1.05 | ×1.38 | ×1.24 | ×0.95 | 1.20 m | 0.08 | 1.50 s | 1 | 1 | 0.60 s | 0.9 s | 1 | 1.8 m | 23 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring |
| 13 | Agile | ×1.09 | ×1.36 | ×1.30 | ×0.89 | 1.25 m | 0.10 | 1.40 s | 1 | 1 | 0.65 s | 1.0 s | 1 | 1.8 m | 29 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring, Flyaway, Layout |
| 14 | Acrobatic | ×1.12 | ×1.35 | ×1.36 | ×0.82 | 1.30 m | 0.12 | 1.30 s | 2 | 1 | 0.70 s | 1.1 s | 1 | 1.9 m | 36 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring, Flyaway, Layout, Giant swing, Kong handspring |
| 15 | Acrobatic | ×1.16 | ×1.33 | ×1.42 | ×0.76 | 1.35 m | 0.14 | 1.20 s | 2 | 1 | 0.75 s | 1.2 s | 2 | 2.0 m | 45 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring, Flyaway, Layout, Giant swing, Kong handspring, Webster, Release move |
| 16 | Acrobatic | ×1.20 | ×1.32 | ×1.48 | ×0.70 | 1.40 m | 0.16 | 1.10 s | 2 | 2 | 0.80 s | 1.3 s | 2 | 2.1 m | 57 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring, Flyaway, Layout, Giant swing, Kong handspring, Webster, Release move, Twist |
| 17 | Acrobatic | ×1.24 | ×1.31 | ×1.54 | ×0.66 | 1.45 m | 0.18 | 1.00 s | 2 | 2 | 0.85 s | 1.4 s | 2 | 2.2 m | 71 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring, Flyaway, Layout, Giant swing, Kong handspring, Webster, Release move, Twist |
| 18 | Phantom | ×1.28 | ×1.29 | ×1.60 | ×0.61 | 1.50 m | 0.20 | 0.90 s | 3 | 2 | 0.90 s | 1.5 s | 2 | 2.2 m | 89 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring, Flyaway, Layout, Giant swing, Kong handspring, Webster, Release move, Twist |
| 19 | Phantom | ×1.32 | ×1.28 | ×1.66 | ×0.56 | 1.55 m | 0.22 | 0.80 s | 3 | 2 | 0.95 s | 1.6 s | 3 | 2.3 m | 111 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring, Flyaway, Layout, Giant swing, Kong handspring, Webster, Release move, Twist |
| 20 | Phantom | ×1.36 | ×1.27 | ×1.72 | ×0.52 | 1.60 m | 0.24 | 0.70 s | 3 | 3 | 1.00 s | 1.7 s | 3 | 2.4 m | 139 s | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing, Zip line, Cat leap, Tic-tac, Corner swing, Cartwheel, Handstand, One-handed cartwheel, Kip-up, Handspring, Flyaway, Layout, Giant swing, Kong handspring, Webster, Release move, Twist |

Source of truth: `addons/parkour_movement/AgilityTable.cs`.

## Timing cadence
The agility speed curve is nonlinear: the low-to-mid range is compressed and slow, in the mould of *Legacy of Kain: Soul Reaver*, and speed lives at high agility, which stays very fast. At agility 8 maneuvers take ×1.18 their base time (mantle 0.77 s, landing roll 0.71 s, ledge climb 1.30 s), the demo run is 5.06 m/s and sprint 7.19 m/s; at agility 20 the mantle is 0.23 s, run 7.48 m/s and sprint 9.50 m/s, as fast as before. The dash, slide time, wall-run time and input forgiveness are not stretched, so distances and stations keep their shape. Speed is a playstyle, not a mandate: rating 8 is fully viable on its own, and high agility is expression, never a requirement. `CadenceScale` and `PaceScale` on the motor (under **Timing**, both 1.0 by default) let a host game stretch durations or pace further. The reasoning, the old-vs-new numbers, and how the timing compares with other games are in [docs/timing-cadence.md](docs/timing-cadence.md).

## Starter: movement and climbing only
`examples/climbing_only/climbing_only.tscn` is a small yard with a character that walks, runs, sprints, jumps, crouches and climbs, and can't vault, dash, slide, wall-run or flip. `ClimbingOnlyPlayer.cs` is the whole controller, with no model, animations or weapons. Copy it and `addons/parkour_movement` into a game to start from, and run the scene with F6 to try it.

The layers are switched off, not removed: keep the whole addon folder.

## Move sets
Take only the layers a game needs. Set `Moves` on the motor in the inspector or in code:

| Layer | Moves |
|---|---|
| Movement (always on) | Walk, run, sprint, jump, step up, crouch, prone, falling and landing, ragdoll |
| `Climbing` | Mantle, ledges, ledge jump, drop to hang, poles, bars, pipes, zip lines |
| `Parkour` | Vaults, slide, slide-hop, roll, dash, lunge, wall kick, wall run, running up a wall, tic-tac, corner swing, cat leap, precision jump, balance, squeezing, momentum |
| `Freerunning` | Flips, wallspins and the free-running toggle |

```csharp
motor.Moves = MoveSet.Climbing;             // ordinary movement plus climbing
motor.AlsoAllow.Add(Maneuver.Vault);        // and this one move
motor.NeverAllow.Add(Maneuver.ZipLine);     // but not this one
```

A move that is left out can't be attempted at any rating, and its button does nothing. `MoveSet.Movement` leaves only ordinary movement. Magic (`AllowMagic`), failing attempts (`AttemptBeyondSkill`), tiring hands (`LimitedGrip`) and stumbling (`ClumsyMovement`) have their own switches. Weapons, slow motion, the camera and the capture tool are separate nodes: leave them out.

The motor's code is in one folder per layer (`movement`, `climbing`, `parkour`, `freerunning`, `magic`). They compile together, so switch layers off rather than deleting folders.

## Try the demo
Open this folder in Godot 4.8 **.NET** (with the .NET 10 SDK) and press Play (F5). It opens on a menu of modules. Most of them are places on the test map, `demo/parkour_test.tscn`, with a third-person character, KORI, and a test course:

The test map is a warehouse: `demo/Warehouse.cs` puts a floor, walls, roof, lamps and crates round any area (`Size`, `NorthDoor`, `OpenSouth`, `Crates`), and the random course and your own buildings get halls of their own. Its concrete and corrugated iron textures are from [Poly Haven](https://polyhaven.com) (CC0).

Pick one of 88 test stations in the pause menu (Esc or Start). Each has a sign, sets the agility rating it needs, and shows what to try: running, mantling, vaulting, ledges, running up a wall, stopping at a wall, weak grip, long ledge jump, wall kicks, wall-runs, sliding, landing roll, air dash, flips, cartwheels, handsprings, layouts and twists, handstands, a kip-up, giant swings, round-off and backflip chain, free-running, wall backflip, wall-run side aerial, precision jumps, beams, crouching and crawling, bars, a pole, prone, back and side rolls, the ragdoll, a lunge into a roll and prone, automatic vaulting, the pistol, moving targets, shooting from a ledge, the knife, climbing on knives, a cat leap, a tic-tac, a zip line, a pipe, a corner swing, a tight gap, a window, slide-hops, dropping to hang, steps and stairs, a log and a sloped block, a curved ledge, moves beyond your ability, clumsy running, clumsy landing and a yard of BuildingModule obstacles. R returns to the current station.

The demo names gamepad buttons as on an Xbox pad: A at the bottom, B on the right, X left, Y on top. The top one goes up (jump, climb) and the bottom one gets low (crouch, slide, duck). **Pad labels** in the pause menu switches to Nintendo names (`PadButtons.NintendoStyle` in your own game, off by default). The table goes by position.

**Buttons**, the last group in the pause menu, changes any of them, for the gamepad and for keys and mouse apart: pick a line, then press what it should be. An action that used that button at the same time gets the old one, so nothing clashes and nothing is left without one; a class move may still share a button with a parkour one, as they come. The class moves are eight lines for all classes at once. The help, the button panel and the gamepad sheet name the new ones. Esc and Start always open the menu and can't be given away. **Back to the usual buttons** undoes it all, and so does closing the game: nothing is saved. An action added in the project or with `PadLayout.Register` gets a line by itself. In your own game, `ButtonMap.Set`, `Reset` and `Name` (`addons/parkour_movement/ButtonMap.cs`) do the work without the page.

| Action | Keyboard and mouse | Gamepad (by position) |
|---|---|---|
| Move | WASD (Alt to walk) | Left stick: tilt sets slow walk, walk or run |
| Look | Mouse | Right stick |
| Sprint | Hold Shift | Click left stick, until you slow down |
| Jump, wall kick, wall-run leap | Space | Top |
| Slide (while running), crouch (when slow), drop from a ledge, bar or pole | C or Ctrl | Bottom |
| Dash; hold to lunge, keep holding to roll, hold slide to end prone | E | Left |
| Backflip; round-off while running; cartwheel or side aerial while holding left or right; side aerial during a wall-run | F | RB |
| Handstand, while crouched or hanging from a ledge | F | RB |
| Flyaway, or a release move to the next bar, on a bar | F | RB |
| Kip-up, while lying on the back | Space | Top |
| Next mode: default (vaults by itself), parkour (every vault is a press), free-running | Q | Right |
| With the pistol out: reload; hold to check the magazine | R | Right |
| Prone | Z, or hold C | Hold bottom |
| Turn face up or face down while prone | E | Left |
| Ragdoll while held, recover on release | G | LB |
| Move one limb while limp or limb climbing: left hand, right hand, left leg, right leg | Left mouse, right mouse, Q, E | LT, RT, left, right |
| Pistol / knife / hammer (again to put away) | 1 / 2 / 3 | D-pad right cycles, taken weapons too. Hold it for a wheel: the right stick picks, letting go draws |
| With a class: its own weapons or the sword | 4 | D-pad right |
| Attack / aim | Left / right mouse | RT / LT |
| Slow motion on and off | X | D-pad left |
| Pause menu and moves list | Esc | Start |
| Camera: third person, over the shoulder, first person | T | Back |
| Agility down / up | `[` / `]` | Slider in the pause menu |
| Use a health kit | J | D-pad up |
| Photo | P | **Take a photo** in the pause menu |
| Start or stop recording | V | D-pad down |
| Reset | Backspace | Hold Back |
| Hide on-screen text | H | – |

In a fight with a class, or while aiming, nobody jumps: the bottom button ducks, and at a run the top one is a leaping attack for the Monk, Karate, Taekwondo, Boxer, Brawler, Stick Fighter and Staff Fighter. Put the weapons away to climb.

Looking is slower while aiming (60%). On a gamepad the stick slows by another 40% within 2.5° of an enemy in sight and follows a quarter of their movement; it never snaps or fires. All of it is under Combat in the pause menu. Weapons not in hand are worn: pistol and knife on the hips, hammer on the back (`CarrySlots`).

Wall runs start on their own: jump alongside a wall while holding forward, then Space to leap off. The on-screen readout shows the current rating, unlocked maneuvers and the last maneuver fired.

KORI (`demo/models/kori.glb`) is animated with CC0 clips from Mesh2Motion (see `demo/models/CREDITS.md`). The enemies are `soldier.glb`, which has the same skeleton and clips: KORI is built on it. `demo/SoldierAnimator.cs` shows how to drive clips from the motor's events. `tools/retarget.py` bakes more clips onto any Mixamo-rigged GLB.

## Timed trials
**Timed trials** in the pause menu: four runs over the test course (`demo/Trial.cs`), each at its own agility, with checkpoints in order. The clock starts at the first step and runs on through falls; starting over goes back to the last checkpoint. Best times are kept in `user://trials.cfg`. A run does not count with a class, magic moves or another agility.

| Trial | Agility | Gold | Silver | Bronze |
|---|---|---|---|---|
| Rooftop line | 12 | 23 s | 30 s | 42 s |
| No-floor climb (the floor sends you back) | 14 | 17 s | 22 s | 32 s |
| Wall-run chain | 16 | 17 s | 23 s | 33 s |
| Full gauntlet | 18 | 56 s | 72 s | 105 s |

The times are first guesses, set in `Trial.All`. `tests/trial_test.tscn` has a bot finish all four (parts 1 to 4) and checks the rules (part 5).

## Random course
**New random course** in the pause menu puts every obstacle once, in random order, on one long track beside the map, at the agility you have. The same seed gives the same order (`RandomCourse.Go(seed)`). Backspace returns to its start.

## Start menu
`demo/StartMenu.cs` lists the modules: a tutorial of eight short lessons, tavern campaign, parkour course, climbing wall, weapons range, class arena (with the class picked beside it), sword yard, random course, building yard and weapon crafting. Mouse, arrow keys and Enter, or a gamepad. **Main menu** in the pause menu comes back to it, and Esc or Start does at the crafting bench. What your hands have learned about each weapon carries over from one module to the next.

`-- --module=<id>` skips it (`tutorial`, `campaign`, `parkour`, `climbing`, `weapons`, `arena`, `random`, `buildings`, `crafting`), and so does `-- --building=<path>`. To add a module, add a line to `StartMenu.Modules` and a picture named after its id to `demo/menu/`.

## Pause menu
The panel at the bottom right shows what each button does at that moment, with a class or without.

**Training map** shows the grounds from above with every station: pick one with the stick or the mouse to go there.

The options are in groups on the left: Movement, Combat, Body parts, Hit impact, Enemies, Allies, Props, Gunslinger, Stats, Camera and screen, Sound and Practice. The group you stand on shows on the right. Right or the bottom button goes into it, the right button goes back, and LB and RB (Page Up and Page Down) turn to the next group. To add an option, add a line to its group in `AddOptions` in `demo/PauseMenu.cs`: `Toggle(combat, "Parry", () => x.Parry, on => x.Parry = on);`, or `Slide` or `Choice` for a slider or a list.

On the station slider in Practice, the bottom button (or Enter) goes straight to that station.

On **Moves and buttons**, where the menu opens, LB and RB turn from the moves list to a picture of the gamepad with every button named: on foot, climbing and limp, and each class. [The same sheet to print](docs/gamepad-sheet.pdf) is made from the same lines (`demo/PadPages.cs` and each class's `Sheet`). After changing them, run `godot --headless --fixed-fps 60 --path . res://tests/pad_sheet_test.tscn -- --write` and print `docs/gamepad-sheet.html` to PDF. Without `--write` it tests the sheet against the real buttons.

Esc or Start lists every move with its button, the rating it needs and its current limits. Pick a test station and set the slow motion speed (10–90%) there too. Switches turn the climbing, parkour and free-running layers on and off, turn on infinite knives, magic moves and automatic vaulting (these last two are off by default), and turn off the slow motion button, attempts beyond your agility, motion smoothing, speed effects and first-person tilt. The list comes from `MoveList` in the addon, so your own menu can use it.

## Getting hurt
Mistakes cost health. A landing hurts by its speed and by the length of the drop: nothing below about 3 m, 14 of 100 from 5 m and 35 from 8 m at rating 8. A landing roll saves 70% of it. Crashes, falls, stumbles and a ragdoll's knocks hurt too. The motor has no health of its own: it raises `Hurt(amount, cause)` and the host takes it off, as `demo/DemoPlayer.cs` does. Tune it under **Getting hurt** on the motor; `FallDamage` turns it off.

With [health for each body part](addons/parkour_classes/README.md#health-for-each-body-part) on, a landing goes to the legs and a knock to the part it hit. `tests/body_part_test.tscn` covers it.

## Limb climbing
Off by default (`LimbClimbing`). Jump at a wall with holds or small ledges on it to take hold with hands and feet. Pushing moves whichever limb lags behind most; holding a limb's button moves that one alone, and letting go puts it down. Jump springs up, slide lets go. Bare wall can't be held. Anything that sticks out about 2 cm or more counts as a small ledge (`LedgeQuality`); for other holds, put `Node3D`s in the group `climb_hold`, with an optional `quality` metadata of 0–1. `demo/ClimbingWall.cs` builds a climbing wall this way, with three routes: big holds and ledges, thin ledges and a crack round a bare panel, and small poor holds with one good ledge to rest on. The hands tire faster the less the feet carry and the poorer the holds are.

## A hand on the wall
Standing or walking close to a wall, the near hand goes to it and walks along. `LedgeHands` does it: set its `Facing` and `HandsFree` every frame, as `demo/SoldierAnimator.cs` does. `TouchWalls` turns it off.

## Attempts and grip
- **Attempts:** `AttemptBeyondSkill` lets a character try moves that aren't unlocked. `NearlyThere` (3) is how many ratings short still only stumbles. `MoveFailed` says which move went wrong. Turned off, locked moves do nothing. A landing roll is never attempted, since it is automatic.
- **Grip:** hanging from a ledge, bar, pole or knife uses up `Grip` (1–0). At 0 the hands slip and the body goes limp. It returns over `GripRecovery` (3 s) on the ground, not between holds. Turn it off with `LimitedGrip`.
- **Visual aid:** `GripMeter` draws a ring beside the hands that empties from white through amber to a pulsing red. The hands and the gamepad tremble below 30%.

## Weapons
`addons/parkour_weapons/` is optional and needs `parkour_movement`. `demo/SoldierAnimator.cs` shows the setup. The right arm is posed over whatever the body is doing, so no weapon animations are needed.

- **Pistol:** 12 rounds, reloads itself. Works in every move, limp included: where a move needs a hand, the left one does it. From a ledge you hang by the left hand and turn out to aim, which tires you faster (`OneHandedDrain`, 1.6). Only lying knocked down stops it.
- **Knife:** attack slashes twice, then stabs. Aiming holds it by the blade beside the ear, and attack then throws it; you carry three, or any number with `InfiniteKnives` (the last `MostKnivesOut`, 20, stay in the world). A knife drops out of a target after 3 seconds.
- **Weapon and fight sounds:** `HitSounds` plays recordings (CC0, see `sounds/CREDITS.md`). Set `Weapons.Sounds` to one and shots, reloading, drawing, swings, thrown knives, the hammer and whatever they hit are heard by themselves. What is hit goes by metadata `surface` on it or its parents: `metal`, `wood`, `body` (someone), or else stone. Voices, scuffles, falls and what the classes make (`ClassController.Heard`) are for the host to play with `Play` and `Say`, as in `demo/DemoPlayer.cs`. `HitSounds.Names` lists them all.
- **Hammer:** slow and heavy, 45 damage. It cannot be thrown.
- **Knife as a handhold:** a knife stuck in a wall can be grabbed like a ledge. Jump again to reach the next knife or ledge, or to spring up. Attack beside it, or while hanging from it, pulls it out. Knives on the ground are picked up by walking over them.

Implement `IDamageable` on whatever can be hurt, as in `demo/Target.cs` (which can slide on a rail with `Travel`) and `demo/SpinnerTarget.cs` (two turning wheels of paddles that count hits). Physics layer 2 (`TargetLayers`) is for things that can be hit but not bumped into or climbed. For other handholds, call `AddHandhold(point, normal)` and `RemoveHandhold()` on the motor.

### Familiarity
`WeaponFamiliarity` is optional: set `Weapons.Familiarity`, and `Classes.Striker.Familiarity` for class attacks. Left null, every weapon stays as it was made. Each single weapon, not each kind, has a level from 0 to 100%. 50% changes nothing but the circle.

| | New, 0% | 50% | Mastered, 100% |
|---|---|---|---|
| Shot circle, middle to edge, standing still | 3° | 1.1° | 0.4° |
| Recoil | x2 | x1 | x0.5 |
| Reload, swing, wind-up and recovery time | x1.25 | x1 | x0.8 |
| Damage (not guns) and reach to the sides | x0.87 | x1 | x1.15 |

- **Learning:** a hit teaches 10 to 25 XP, once a swing however many it hits. Attacks that hurt nobody teach half, and only up to 25%. 3000 XP is mastery, and half of that is already 66%.
- **Shot circle:** shots and throws land anywhere in the circle on screen, which is drawn at its true size. Running or in the air makes it 2.5 times as wide, crouching x0.7, prone x0.5 (`MovingSpread`, `CrouchSpread`, `ProneSpread`). Prone and still at 75% or more it closes to a dot.
- **Items:** `Weapons.Items` holds what is carried. A `WeaponItem` has its own `Id`, and so its own level: `WeaponItem.New(Weapon.Knife)` is a knife unlike the character's own.
- **Taken from an enemy:** `Classes.TakeWeapon(foe)` disarms them and hands over `foe.Holding`. It starts at 0%, with nothing carried over. One of each sort can be carried besides one's own.
- **Skills:** `SkillSpeed` scales learning. `Classes.SkillSpeed` gives heavy weapons (`WeaponFamiliarity.Heavy`) to Strength and light ones to Agility: x0.6 at 1, x1 at 8, x1.8 at 20.
- **Family:** a weapon drawn for the first time starts at half the best level in its family (handguns, blades, hammers, unarmed). A class can learn a family faster (`ClassDefinition.Learns`).
- **Weight:** call `SetWeight` when a mod changes how heavy a weapon is. The level drops by half the change in percent, 15 points at most, and comes back with use.
- **Parts:** call `SetPart(weapon, slot, part)` for each slot, and again when a mod changes one. Each new part costs 5 points, on top of its weight, until use wears it in or the old part goes back.
- **Recoil** belongs to the camera: scale it by `Kick(weapon)`, as `demo/DemoPlayer.cs` does.
- **Testing:** the demo's pause menu has the rate of gain (Off, Normal, x10, x100, Max), a level, a weight and a number of changed parts for each weapon, and a reset. Nothing is saved on quitting.

Adapted from [Weapon Mastery](https://github.com/AhHanie/Weapon-Mastery) (MIT, notice beside the code).

## Props
Bottles, stools, chairs, boxes, crates and barrels to pick up, and tables and cabinets that are too big to lift. All of them break, into pieces cut from their own mesh round the spot that was hit. Some stand in the yard by the start.

With the hands free (weapons away), the one in reach glows:

| Button | Light: bottle, stool, chair | Heavy: box, crate, barrel |
|---|---|---|
| Attack (RT) | pick up, then swing | pick up, then throw |
| Aim (LT), hold | get ready to throw, attack throws | |
| Aim (LT), tap | put down | put down |

Punches, blades, bullets, blasts, falls and people thrown into them wear them down. A thrown one goes for the enemy nearest the middle of the view, hurts, and a heavy one knocks down. The Props group in the pause menu switches them, breaking and the glow on and off, and sets toughness, throwing speed, damage, pieces, how long pieces lie and when a new one comes.

From code, in `addons/parkour_classes/props/`:

```csharp
var chair = Prop.Spawn(level, PropKind.Chair, floorPoint, yaw);     // PropKind.All lists them
chair.Broke += _ => door.Open();
var spots = new PropSpots();                                        // puts a new one back after a while (Prop.Rules.Back)
level.AddChild(spots);
spots.Add(PropKind.Table, floorPoint);
spots.Scatter(new[] { PropKind.Bottle, PropKind.Stool }, 12, new Aabb(corner, size), seed);   // clear of walls and each other, after a physics step
player.PropHands.Take(chair); player.PropHands.Swing(); player.PropHands.Throw(point); player.PropHands.PutDown();
```

A new sort is one more line in `PropKind.cs`: a model (or a size and a form), its weight, its health and its blow. `res://tests/prop_test.tscn` tests them (parts 1 to 3).

## Tavern campaign
The first campaign, with any class: walk in from the street, through the taproom to the back room, where the door shuts and enemies come out of the two side dens in waves. Beat them all and the next door opens on the landlord, Big Bram, a third bigger than the rest, who calls for help at half health. Beat him to win. Down in a fight, the same wave or the boss starts over in that room.

Start it from the start menu, the pause menu (Campaign), its test station or `-- --module=campaign`. Its enemies come whether or not *Fighting enemies* is on.

Every room is laid with [props](#props) at random: tables with chairs, stools and bottles, bottles on the bar, crates, boxes and barrels. Another layout each time, or a fixed one by number. The Campaign group in the pause menu sets the waves, how many come first and how many more each time, health and damage of the enemies and the boss, his helpers, how much furniture there is and its layout. Nothing is saved.

Big Bram can only be finished once he is off balance. Anyone spared stays out of the fight and counts as beaten.

| File | What it does |
|---|---|
| `demo/campaign/TavernCampaign.cs` | the rooms' events, waves, boss, win, random props |
| `demo/campaign/CampaignRules.cs` | the numbers |
| `tools/tavern.mjs` | builds `demo/buildings/tavern.building.json` with the BuildingModule: `node tools/tavern.mjs <path to BuildingModule>`. Where things stand is in its markers |

`res://tests/campaign_test.tscn` tests it (parts 1 to 4).

## Weapon crafting
`addons/weapon_crafting/` needs only `WeaponFamiliarity.cs` from `parkour_weapons`: pull a handle to length, whittle it or a club head, knap a flint blade or groove a hammerstone, and bind them. Or pull and string a bow. The **Weapon crafting** module opens its workshop (`demo/Workshop.cs`). `WeaponBench.Heard` names the sound of each thing done at it.

| Place | Mouse and keys |
|---|---|
| 1 Bench | Drag an end, or - and =: pull a raw blank from 20 cm to 2 m. Enter: finish it without a head. Drag along the wood to shave, with the grain or it tears. Wheel: pressure. Q/E: roll. S: saw at the cursor |
| 2 Mat | Hold near a flint edge, let go at the green mark. Wheel: angle. T: hammerstone or antler. F: turn over. R: other edge. Hold on a cobble to tap a groove |
| 3 Bind | Hold to pull, let go before the red mark |
| 4 Stump | Click: strike. R: tighten. H: rework the head. X: take apart. F5: save. A weapon without a head goes through its moves, one a click |
| 5 Bow | Drag a limb tip, or - and =: 90 cm to 2 m. String and grip on the right |
| 6 Range | Hold to draw, let go to loose, tap for a quick shot. WASD: walk. C: crouch. T: broadhead or blunt. F: pick up. R: refill. Esc: back |

Z undoes and G shows the outline to aim for at 1 and 2 (`Sandbox`, off for a game). Whittling needs something sharp, so take a flint flake first. With a gamepad the left stick moves the cursor and the help line names the buttons (`BenchPad`).

**Length decides the weapon.** A handle is a club stick from 30 cm, a long club from 75 cm and a staff from 140 cm, each with its own moves and hands, and only steps back 3 to 10 cm below that, so it can't flicker. A longer one hits harder and reaches further, but is slower, heavier and easier to snap. Once carved it can only be sawn shorter. The bands and moves are in `core/Forms.cs`, a bow's numbers in `core/Bow.cs`.

**Familiarity** is the character's own (`practice/Practice.cs`, or plug in another `IPractice`). A new string, grip or saw cut costs about 5 points, more if the weight changes much, and use wins them back. Cutting a staff down to a club halves it.

Bows only shoot on the range here so far, and in fights a long weapon still swings like the hammer, in one hand. Arrows are rays with no physics bodies, 20 at most.

Finished weapons are kept in `user://weapons` as `.weapon.json` (bows as `.bow.json`), which holds the strokes and replays to the same shape. **Fight with it** takes the one in hand to the weapons range, and the last six are carried in every module (`demo/CraftedWeapons.cs`). There they use their own numbers: damage from the edge or the weight, reach from the length, the time a swing takes from the balance, and weight for familiarity. Blows dull edges, loosen bindings and crack handles, and a broken one has to go back to the bench.

To give another weapon its own shape and numbers, set `WeaponItem.Made`. `core/` has no Godot types. Wear per blow and the damage scale are tuned by feel, in `Weapon.Strike` and `Weapon.Measure`.

## Classes
`addons/parkour_classes/` is optional and needs `parkour_movement` and `parkour_weapons`. It adds twenty-four classes, from Fighter and Rogue to Bard and Shieldbearer, each with its own gamepad layout in combat, its own parkour moves and its own weight. Pick one in the demo's pause menu, then press R3 (Tab) to lock on. Any class can also draw a sword and steer the blade itself. See [its guide](addons/parkour_classes/README.md).

Enemies can have the same classes. Turn on *Fighting enemies* in the pause menu, or go to the station *Enemies that fight*: they wear the class's shirt over red pants, chase, take turns attacking, block and dodge. The menu sets their class, number, health, damage, speed, aggression and more. Four kinds need a plan: the Shieldbearer (kick the shield), the Swordsman (feint, or change the angle), the Heavy (go for the legs) and the Archer (close in fast). Nothing is kept after quitting.

Allies with classes can fight beside you. Turn on *Allies* in the pause menu, or go to the station *Allies beside you*. A green ring at the feet and a green arrow overhead mark them. They follow you, fight whoever you fight, keep out of your way and get up 8 seconds after they are beaten. You can't hurt each other. The menu sets their class, number, targets, how close they follow and how far off they fight, and has the enemies' sliders for them too.

**Fight music:** `FightMusic` plays war drums for as long as a fight lasts. Give it `Classes`, and tell it of each blow with `Stir(damage)`: the first brings in a low layer, and the full drums come on top as it gets hard or health runs low. Set `Threatened` while someone is after the player. Put your own two loops of equal length in `Low` and `High`.

## Buildings from the BuildingModule
`addons/building_module/` loads what the [BuildingModule](https://github.com/Greiye/BuildingModule) sandbox exports (`.building.json`, the same files Iron Sparrow uses) or a bare save from it. It stands alone and needs neither this module nor the other addons.

```csharp
AddChild(new Building { File = "res://buildings/gatehouse.building.json" });    // or Load(path) for a file on disk
```

- The node's origin is the middle of the footprint at ground level, door side toward -Z, as in Iron Sparrow. `Data` holds its size, solids and markers (entrance, loot, stations).
- Blocks and walls are merged into few solids and tagged with a `surface` for footsteps. Bars, beams and poles are bodies of their own, and ones placed end to end become one, so they can be swung on and climbed past the joints.
- Furniture is drawn and solid (`Furniture`). Shutter doors stand open, and lights stay as they were exported. Vines, terrain, wiring and block textures are left out.
- When exporting your game, add `*.json` to the export filter, or the files are left behind.

**Zip lines** are drawn but not ridden by the loader alone, since it does not know this module. `Building.Cables` gives both ends of each; `demo/BuildingYard.cs` hangs a `ZipLine` on every one.

**Building yard:** the last test stations are a yard of the BuildingModule's parkour obstacles (low and high walls, slots to climb, gates, a window, posts, bars, a pole, a log, a round tower), a generated house, and two plain houses with a drainpipe, handholds, a beam, a pipe and a zip line built in. **Drop your own exported file on the demo's window** to play through it, or start with `-- --building=<path>`.

**Sizes:** the BuildingModule works in 0.5 m steps. From agility 8 a 0.5 m block is stepped onto, stairs of them included, and a 1 m wall is vaulted.

## Slow motion
Add a `SlowMotion` node. Its action eases the game to 35% speed and back. Set `Allowed` to false to disable it. `Freeze(0.1f)` all but stops the game for that many real seconds, for a hit that lands.

## Ledges
Jump at a ledge while holding toward it to grab it. Then left or right shimmies, jump climbs up (or jumps to the ledge above if there's no room on top), jump with left or right leaps to the next ledge, jump while holding away leaps off, and slide drops.

Ledges are found from the level's geometry, so nothing needs marking up. To allow only some, set `ClimbableGroup` and put those colliders in that group. `HandIK` (a `SkeletonModifier3D`) and `LedgeHands` plant the hands; `demo/SoldierAnimator.cs` shows the setup. `HandIK` can also reach for pickups or doors.

**Drop to hang:** press slide just before running off an edge to turn round and climb down to a hang. Sprinting (`DropDownMaxSpeed`) goes over the edge instead.

**Cat leap:** jump while running at a gap whose far top is out of reach, and the hands catch its edge.

## Vaulting and running up walls
The vault suits the approach (`motor.Vault`): a foot on top at a walk, one hand at a run, both hands and a dive at a sprint over something big, sideways when coming in at an angle, and a dive through a window. In free-running mode it is a front flip, or a spin at an angle.

**Tic-tac:** jump while running at a wall at a slant. One step on it springs you up and away, onto a ledge if there is one that way.

**Corner swing:** run along a wall, steer into it and jump just before its corner. A hand hooks it and you come round at the same speed.

**Tight gaps:** walk into a gap 0.38–0.75 m wide to edge through sideways.

With `AutoVault` on (off by default), running at a low obstacle is enough to vault it from rating 12 (`AutoVaultRating`). Jump while running at a low, thin obstacle to vault it. Jump while running straight at a tall wall to take a few steps up it, then grab the top, or press jump again to kick off.

Round and sloped obstacles work too: logs, slanted blocks, and curved ledges you can shimmy around. Slopes under 45° are simply walked up.

## Skidding and turning on the spot
Letting go at a run skids to a halt, about a step from a run and two from a sprint, longer at low agility. Pulling straight back skids, swings round and runs the other way. Steering aside, jumping or any other move cuts it short, and it never slides over an edge. It stays off in first person and while aiming, where stopping exactly matters more. `SkidToStop`, `SkidMinSpeed`, `SkidBaseDuration` and `SkidPerSpeed` tune it; `IsSkidding`, `SkidProgress` and `SkidReversing` drive animation.

Standing still, the character keeps their feet planted while the camera goes round, and steps round after it past about 70° (`TurnInPlaceAngle` and `TurnInPlaceTime` on `demo/SoldierAnimator.cs`). `StepFeet.Turn` does the footwork on any rig that `HandIK` works with.

## Starts, landings and footing
- **Starts:** the back foot shoves off and speed builds over about 0.2 s, less with agility (`EaseStarts`, `StartBaseDuration`). Not in first person or while aiming.
- **Landings:** the knees give by how hard the landing was. Above 6.5 m/s without a roll, the next steps are slow too (`HeavyLandings`, `HeavyFallSpeed`). `Landed` gives the hardness, 0–1.
- **Footing:** `StepFeet` plants each foot on slopes, stairs and kerbs, tilts it to the ground and lowers the hips to reach. Lower the model by `HipDrop` and give the total back in `Dropped`, as `demo/SoldierAnimator.cs` does. `FitGround` turns it off.

- **Planted feet:** walks and runs play at the pace their feet were made for (`PoseClips.GaitSpeed` measures it from the clip), and `StepFeet` holds each foot where it came down until it lifts, so it doesn't slide. `LockFeet` turns it off.

## Move hints
A small diamond marks the ledge, wall or post that pressing jump would use: white when it is within the character's agility, amber when it is beyond them and may fail. It only shows; the move still takes the press. Nothing is marked for plain jumps or in free-running mode, where jump means a flip.

Add a `MoveHint` node and set its `Motor`, or call `motor.Peek()` for the move, the point and whether it is safe, and draw your own. Switch it off with **Move hints** in the pause menu, or `Enabled`.

## Vault, wall-climb and aerial poses
`PoseClips.AddTo(player, skeleton)` builds these animations in code for any Mixamo-style skeleton facing +Z: speed, lazy, kong and step vaults, running up a wall, side aerial, round-off and wallspin. Each lasts one second, so play it at 1 / duration. A clip of the same name already in the player is kept, so your own animations replace them one at a time.

## Stamina
Sprinting and hard moves use stamina; standing still brings it all back in 5 s, running in about 15. It is **forgiving**: no move is ever refused or fails because of it. Out of breath, a sprint drops to a fast run until a third has come back. A fresh sprint lasts about 9 s at agility 1, 20 s at 8 and 60 s at 20.

Turn it off with **Stamina** in the pause menu, or `UseStamina`. `StaminaUse`, `SprintSeconds` and `StaminaRecovery` tune it, `Tire(0.1f)` spends some from your own code, and `Stamina`, `IsWinded`, `Exertion`, `Winded` and `CaughtBreath` report it. `StaminaMeter` draws the bar, which hides when full.

## Looking, breathing, sound and impact
- **`UpperBody`** turns the head, neck and chest toward `ViewDirection`, glances up at a wall ahead, and breathes harder the more tired they are. Add it to the skeleton before any `HandIK`. Set `Attention` to 0 while aiming or in first person.
- **`MoveSounds`** plays footsteps when a foot really comes down, landings, slides, cloth, grabs, hands along ledges, bars and pipes, stumbles, crawling, zip lines, wind, effort and tired breathing. Set metadata `surface` on a collider or its parent to `stone`, `metal`, `wood`, `grass`, `gravel` or `wet`. `Played` gives each sound's name and place, e.g. for guards to hear. `Voice` and `Wind` turn those two off. The motor doesn't make the jump itself, so call `Play("jump")` when your controller does. `PlayFor(someone, "step_stone")` gives others footsteps too.
  - The recordings are in `addons/parkour_movement/sounds`, all CC0 (see its `CREDITS.md`). Each sound picks from numbered takes (`roll_01.wav`, `roll_02.wav`…), so add or delete takes freely. `MoveRecordings.cs` lists them with their levels.
  - Put a stream in `Replace` to override one sound. Clear `Recordings` or delete the folder to go back to simple synthesised sounds.
- **`ImpactFx`** adds dust, a small camera knock and controller rumble to landings, skids and crashes. `Dust` and `Shake` turn them off, and `Knock` shakes for something of your own. Blows have [impact of their own](addons/parkour_classes/README.md#hit-impact).

The pause menu has switches for sounds, grunts, menu clicks, the hall's ambience and the level of the fight music, and for shake and rumble.

## Input forgiveness
A jump pressed up to 0.12 s after running off an edge still counts (`LateJumpTime`), and a jump or slide pressed up to 0.15 s before landing happens on landing (`EarlyPressTime`). This covers every move that starts with the button on the ground. Your controller should do its plain jump when `Step()` returns `Jump`.

## Meeting a wall
Running straight into a wall, the character stops themselves with their hands (`BraceAtWalls`). Sprinting into one is a crash and a ragdoll (`CrashIntoWalls`, `CrashSpeed`), and so is a dash, lunge, roll, slide, flip or round-off without the room for it (`SlideCrashSpeed`, `FlipCrashSpeed`). Hitting it at a slant slides along it. To go up it instead, press jump at any point from the run-up to just after stopping, and keep holding forward.

## Taking cover
With a weapon that shoots or is thrown in hand, standing still at a wall leans on it: a shoulder on it, or the back when looking away from it. At something 0.5 to 1.25 m high the character crouches behind it, and stands up to aim over it. Walking away ends it. Crouch, jump, dash or prone by hand switches it off until you have moved on. The motor knows nothing of weapons: set `CoverReady` and `CoverAiming` every physics frame, as `demo/DemoPlayer.cs` does. `AutoCover` turns it off. Events: `CoverTaken`, `CoverLeft`. State: `IsTakingCover`, `IsLowCover`, `CoverNormal`, `CoverPoint`.

## Steps and stairs
Moving into a low block steps onto it, leading foot planted on top. It needs no jump and keeps your speed, stairs included. Height is `StepUpHeight` in the agility table; `AutoStepUp` turns it off. `StepFeet` places the foot.

## Lunge and rolls
Holding the dash past its end becomes a low lunge (`LungeSpeed`, `LungeBaseDuration`). Still held, it goes into a roll; with slide held, a lunge or any roll ends prone. Rolls follow the way the body falls. Set `FaceView` while your character faces the view (aiming, first person), so backing off an edge gives a back roll.

## Loose legs
`LooseLegs` lets the legs swing from ledges and bars: they carry on after a catch, trail a shimmy and bump the wall. `Stiffness` and `Damping` tune it. On a ledge they hang firm and only swing a little to balance the body (`LedgeStiffness`, `LedgeDamping`, `LedgeMaxBend`), until both feet go up against the wall, a moment after the catch, and step along it in turn as they shimmy (`FeetOnWall`). Where there is no wall under the ledge they stay loose. Add it under the skeleton after any leg IK.

## Motion smoothing
The motor moves the body exactly where each move needs it. Two things keep that from looking mechanical:

- **`MotionSmoother`** carries the old motion on for a moment where one move joins the next, and fills in the frames between physics ticks on fast screens. It only gives an `Offset` for the model and camera (at most about 0.35 m, gone within half a second); the collision body is untouched. Add it to `Visual`'s position as in `demo/SoldierAnimator.cs`, and set `Smoother` on `ParkourCamera`.
- **Contact placement** bends each clip to the obstacle: hands on the real edge in mantles, ledges and vaults, and the leading foot on the real block in steps.

Holding forward through a mantle or ledge climb comes out of it already moving (`ClimbExitSpeed`).

## Precision jumps and beams
Jump toward a small top (posts, rails, beam ends) and the jump is aimed to land on it and stick. On anything up to 0.45 m wide the character balances. Moving along it the lean grows by itself, faster at low ratings, and they come off unless you steer against it. Standing still they steady themselves. Hold sideways to step off. Events: `PrecisionJumped`, `PrecisionLanded`, `BalanceStarted`, `BalanceEnded`, `BalanceLost`. State: `IsBalancing`, `Lean`.

## Crouching, crawling and prone
The slide action crouches when standing or moving slowly, and again to stand. A crouched character goes down to a crawl by themselves under gaps lower than 1.05 m, down to 0.7 m, and stays low until there is headroom. The prone action, or holding slide, lies down; slide rises to a crouch and jump stands up, pushing up with the hands (`RiseTime`, `Rising`, `IsRising`). A slide ends prone, and so does a ragdoll.

Dash while prone rolls onto the back and over again (`IsSupine`, `RolledOver`). Feet toward the view, the character can aim, shoot, throw and push along from there.

## Bars and poles
Jump at a thin horizontal bar to swing on it. Hold forward to build the swing, jump to let go, slide to drop. On a thin upright pole, forward and back climb, left and right go round it, slide slides down and jump leaps off. Both are recognized from thin cylinder, capsule or box collision shapes. State: `IsOnBar`, `SwingAngle`, `IsOnPole`.

Jump at a pipe while moving along it to hang from it: forward and back move hand over hand, jump climbs on top (or leaps off while moving) and slide drops. On top you balance, and slide swings back under.

**Zip lines:** add a `ZipLine` node and set `End`. Jump at the cable to take hold of it, still. Push along it to climb hand over hand, up or down: 5 m up a 45° line takes a normal character's whole stamina (`LineClimb`), and out of breath they can only hang on or go down. Slide lets it run to the lower end, slide again lets go, and jump leaps off. `tests/lines_test.tscn` covers it.

## Momentum
**Slide-hop:** jumping out of a slide keeps its speed, and sliding again as you land adds 6% each time, up to `SlideHopMaxSpeed` (11.5 m/s). Each further wall-run in one airtime adds 8%, up to `WallRunMaxSpeed`; those are magic.

Chaining moves builds `Momentum` (0–1), worth up to 12% more speed. Stopping or falling loses it. `ScaleGroundSpeed` already includes it; set `MomentumBonus` to 0 to turn it off.

## Controllable ragdoll
When a fall goes beyond saving, physics takes over and you steer the body until it lands. It starts when falling faster than about 12.5 m/s (an 8 m drop) at rating 8, a little later at higher ratings and sooner at lower ones; when you hit the ground upside down in a flip; when you mistime a flip landing; when a move beyond your ability fails; when your grip gives out; or while you hold the `ragdoll` action. Letting go of the button recovers: in the air, on your feet, or by rolling out of a tumble. A fall that is already too fast can't be saved.

| Hold | Body |
|---|---|
| Slide | Tuck: arms and legs pulled in. Smaller, spins faster, and braced for the hit |
| Jump | Spread out: spins slower |
| Left / right | Reach out with that arm and leg |
| Forward / back | Legs out in front / arms overhead |
| Slide + direction | Stay tucked and put out only that limb |

The muscles only push limbs against each other, so the change in spin comes from the physics. You can shape a spin but not create one. A hard hit makes the body go limp for a moment. Joints stop where a person's do, so knees and elbows never bend backward. Once it lies still, a body on its back rolls onto its front, lies prone a moment (`ProneRest`) and gets up from there. Holding slide or prone stays down.

The limb buttons reach one hand or leg toward where the camera looks, and a hand closes on whatever it touches: a ledge, a pole, a person. Slide then pulls toward it. `LimbControl` and `CanGrab` turn these off; set `View` to the camera's basis each frame.

Add a `ParkourRagdoll` under the `Skeleton3D` of a Mixamo-style humanoid that faces +Z and set its `Motor`, as in `demo/SoldierAnimator.cs`. Without one, falls work as before. `StartRagdoll(spin)` starts it from code, for example when hit by a car. Its `Impact` event gives the body part and the speed lost, for sound or damage. Tune with `RagdollFallSpeed` and `RagdollFallSpeedPerRating` on the motor.

## Round-off and backflip chain
Flip while running does a round-off that lands facing backwards. Press flip again as you land and it turns into a backflip, and each backflip you time right leads to the next.

- A press counts from 0.2 s before touchdown to 0.1 s after. The early part shrinks along the chain, down to 0.1 s.
- Pressing too early ends in a ragdoll (`BotchedFlipRagdolls` off: a stumble). Not pressing just lands.
- The hint is a thin ring on the ground that closes in: red while a press would be too early, white when it counts, plus a light tap on the gamepad. It comes from the `FlipCue` node: leave the node out for no hint, or build your own from `LandingCue`, `IsLandingWindow` and `LandingPoint`.

Change the timing with `LandingWindow` and `LandingGrace`.

## Free-running mode
Press the `freerun` action and jumps become stunts; press it again to return to normal parkour. Set `FreerunToggle` to false to have it only while held.

| Where | Normal jump | Free-running jump |
|---|---|---|
| Standing | Jump | Backflip |
| Moving forward | Jump | Front flip, chained like backflips; a webster at a full sprint. Flip button: handspring |
| Moving sideways | Jump | Side aerial. Flip button: cartwheel |
| Low obstacle | Vault | Flip over it. Flip button: handspring over it |
| Beside a wall on the ground | Jump | Wallspin |
| Facing a wall | Climb or wall kick | Wall backflip |
| Wall-run | Leap | Side aerial (flip button: wallspin) |
| Leaping off a ledge | Leap | Backflip |

Flips stay within what people can do: about 0.95 m of rise and 4.5 m/s of run-up speed (times agility). Raise `FlipUp`, `WallFlipUp` or `FlipMaxSpeed` for bigger ones.

A stunt that isn't unlocked yet is attempted and fails, except vault flips, which stay plain vaults. With attempts off, all fall back to the normal move.

## Gymnastics
`ParkourMotor.Gymnastics.cs` and `.Tricks.cs` hold the moves that go over the hands, and the shapes a flip can take. The palms stay where they touch the ground, on slopes and steps too, and a run carries through.

- **Sideways:** `SideMove` picks what flip and left or right does. `Auto` takes the hardest one the agility is up to: cartwheel, one-handed cartwheel from 10, side aerial from 14. One-handed leaves the hand with the weapon free.
- **Handstand:** steer and the hands walk, on the ground or along a rail. It tires, and off an edge it goes over onto the feet.
- **Flip shapes:** holding flip goes straight (`IsLayout`), and a sideways push as it rises adds a full twist (`FlipTwist`).
- **Bars:** `GiantSwings` and `ReleaseMoves` switch those off. A release move only starts with a second bar level with this one, up to `ReleaseReach` away.
- **Injuries:** `HurtArms`, `HurtLegs` and `BadHand` say what is broken. One bad arm rules out everything on two hands, but a cartwheel on the good one still goes. One bad leg rules out the webster, and two any flip or cartwheel, but not a handstand.
- **From code:** `TryCartwheel`, `TryHandspring`, `TryKipUp`, `TryHandstand` and `TryFlip` start one, for a class or an enemy.

## Wall flips
- **Facing a wall**, standing or in the air, flip does a backflip off it.
- **During a wall-run**, flip does a side aerial away from the wall and carries up to 4.5 m/s of the run's speed along it. If another wall is within reach, holding forward lands you running on it (if you have a wall-run left).
- **In the air beside a wall**, flip does a side aerial straight away from it.

Side aerials go straight-legged or tucked. The pause menu sets which, and slide held as it starts does the other.

In the air, the first and last count as wall kicks: they share that limit and need a different wall each time. Tune them with `WallFlipUp` and `WallFlipOut`.

## Clumsiness
From rating 7 down to 1, a character drifts off course, stumbles, falls over, makes weak jumps and fumbles mantles. Landing hard knocks them down: from about 2 m at rating 1. Set `ClumsyMovement` to false to turn it off. In your controller, pass the input direction through `Stagger()` and multiply jump speed by `JumpScale()`. Call `FallOver()` yourself for hits and explosions.

## Magic
**Off by default.** Turn it on with **Magic moves** in the pause menu, or `AllowMagic`. While it is off, each move stops at the human limit, so the table's higher counts of wall kicks, air dashes and wall-runs only apply with it on.

Moves no human could do are treated as magic and show it: the second and third air dash in one airtime (the first dash is an ordinary burst), the third wall kick in one airtime, a wall-run past 1 second or a second one in a row, and ledge jumps over 1.9 m. Add a `MagicVfx` node for the built-in sparks, ring and light (colors are exported), or use the `MagicBurst` event and `IsMagicActive` for your own. The limits are under Magic on the motor. Set `AllowMagic` to false to keep every move to what a person could do.

## Wall kicks
A kick bounces the view direction off the wall, up to `WallKickMaxAngle` (50°) from straight out. For `WallKickLockTime` the body moves only that way and turns to face it, and dashing is off. The same wall can't be kicked twice in one airtime, and each further kick is lower (`WallKickFade`). Kicks still count shortly after leaving the wall (`WallContactGrace`).

While `IsWallJumping` is true, ignore look input in your controller, as `demo/DemoPlayer.cs` does. Set `TurnBodyOnWallKick` to false if your body's yaw isn't the view.

## Camera
`ParkourCamera` goes on a pivot node under the body, with a `SpringArm3D` child holding the `Camera3D`. Set `View` or call `Cycle()` to morph between views. It drops low during slides and rolls and pulls in beside walls. In first person `HeadBob` (0–1, default 0.25) sets how much of the body's bobbing reaches the eyes; set `Steady` while a weapon is up to take it out altogether, and pass `Inside` on to `ParkourWeapons.FirstPerson` so the weapon is held to the view. First person hides only the head and rides on the upper body, so you see your own body (`ShowBodyInFirstPerson`, `FirstPersonTilt`). Sprinting widens the view with a slight fisheye (`SpeedEffects`, `SprintFov`, `SprintLens`). While aiming, the view wanders a little (`AimSway`, `SwayDegrees`): about 1.3° at rating 1, 0.5° at 8 and 0.1° at 20, more when tired or moving, less when crouched or prone. Your controller yaws the body and passes pitch to `AddPitch()`.

## Screenshots and clips
`addons/capture_tool/` is a separate, reusable addon adapted from the Photo and Record buttons in [Module-Language-Learning](https://github.com/Greiye/Module-Language-Learning). Add a `CaptureTool` node to any scene.

- **P** saves a full-size PNG. **V** starts and stops a clip (30 fps, up to 1280 px wide and 2 minutes; change these on the node).
- Files go to `Pictures/<project name>/`, named by game state, such as `parkour-agility15-wall-run-2026-12-22-19-45-10-123.png`. Set `CaptureTool.Tag` to describe your own game's state.
- Clips are `.avi`, or `.mp4` if [ffmpeg](https://ffmpeg.org) is installed. They have no sound.
- The three are input actions made at the start (`capture_photo`, `capture_record`, `capture_hide`), so they can be rebound like any other.
- **H** hides the on-screen text and buttons for clean footage. The window title still shows REC.

## Debug mode and normal play
The demo starts in **debug mode**: every stat but agility at 20, health and stamina always full, and arrows, bullets, knives and health kits that never run out. DEBUG in the top right corner says so. Turn it off under Practice in the pause menu for the class's own stats and finite weapons: 12 rounds and three more magazines, twelve arrows of each sort, and what is thrown has to be picked up. Starting over refills them. `GameMode.Debug` is the switch; the tests start with it off.

The health and stamina bars are always there. `GameMode.InCity = true` hides them, for a place with no fighting; nothing sets it yet.

**Health kits** (`addons/parkour_classes/HealthKits.cs`): one to start with, three at most, more on the floor of the arena and the sword yard. A kit takes 2.5 s at half pace and heals 40 as it goes. Being hit, dodging, attacking or jumping stops it, and what is left of it is kept. Without one, health only comes back to a third. With `Delve` on, a kit only stops bleeding and splints. `res://tests/game_mode_test.tscn` covers all of it.

## Reading your body, and the stat yard
Stamina and grip are diegetic by default: breathing turns audible from 0.30 exertion and deepens as you tire, posture slumps while moving when worn out (hands on knees when still), and a failing grip shakes the hands from 0.6 grip, slips and re-grips below 0.25, creaks, and trembles the gamepad. The stamina bar, grip ring and move-name flashes are training/debug aids behind **Meters on screen** in Camera and screen (off by default). Host games keep the old behavior: `StaminaMeter.Enabled`/`GripMeter.Enabled` default on in the addon; the demo turns them off.

South of the hall is the **stat yard**: a stat dial (all seven stats, yard-only sandbox — leaving restores your character), Boulder Row (lift/carry/push/throw, weights 0.5–5, signs carved with the Strength each needs), the Library (graded books; Intellect decides how much of the page you can read, Wisdom whether you see what it means), and the Long Hold (hang bar plus a depth dial that caps stamina, as deeper dungeon floors will). Attack interacts, aim + attack is the second verb (dial down, put down/push, close book). Charisma/Willpower/Agility stations and the two-person boulder lift come later; the weight-4 boulder is sized for it.

## Automated test
```
godot --headless --fixed-fps 60 --path . res://tests/smoke_test.tscn
```
Drives the demo player through mantle, dash, slide, wall run, wall kick, ledges, flips, backflip chains, vaults, free-running, wallspin, wall climb at any timing, stopping at and crashing into walls, skids, turning on the spot, starts and landings, feet on slopes, late and early presses, steady aiming, stamina, looking round, footsteps, the climbing-only starter, precision jumps, balance, crouch and crawl, bars, poles, momentum, the ragdoll, clumsiness, magic, attempts, grip, weapons, steps, round and sloped obstacles, motion smoothing, rolls by direction of fall, lunges, loose legs, one-handed shooting, moving targets, cat leaps, tic-tacs, zip lines, pipes, corner swings, tight gaps, vault styles, dropping to hang, slide-hops, move sets, the random course, slow motion, the pause menu, test stations, roll, sprint, gamepad input, camera views and speed at several ratings, checks that the matching animations play, and prints PASS/FAIL. It exits with code 1 on any failure. Add `-- --part=1` to `6` to run one part; the six can run at the same time. `res://tests/class_test.tscn` tests the classes the same way, `res://tests/all_classes_test.tscn` tests the newer ones (`-- --class=Bard` for one), `res://tests/gymnastics_test.tscn` tests cartwheels, handsprings, handstands, giant swings and the shapes of flips (parts 1 to 3), `res://tests/music_test.tscn` tests the Bard's music and its tuning, `res://tests/sword_test.tscn` tests the sword, `res://tests/wall_grab_test.tscn` measures how long the hands take to catch a ledge (parts 1 to 3), `res://tests/no_enemy_test.tscn` presses every button of every class with nobody there and expects a move or a reason (`-- --class=` works there too), `res://tests/grappling_test.tscn` tests the Grappler's grabs, moves, ground positions, escape time, stats, yanks, walls, drops and shields (parts 1 to 6), `res://tests/jiu_jitsu_test.tscn` tests each lock and choke, limp limbs, crawling and their settings (parts 1 to 4), `res://tests/building_test.tscn` tests the building loader and drives the player through the building yard, `res://tests/enemy_test.tscn` tests the enemies that fight back (parts 1 to 5), `res://tests/agent_ai_test.tscn` tests that the enemy AI base matches its original, and `res://tests/feel_test.tscn` tests getting hurt, limb control, lying face up, limb climbing, pushing, wrestling and aim sway. `res://tests/familiarity_test.tscn` tests the rules of weapon familiarity and `res://tests/familiarity_play_test.tscn` tests them in play. `res://tests/diegetic_test.tscn` tests the meters-off defaults, breathing/grip channels and flash gating, `res://tests/test_yard_test.tscn` tests boulder/book/depth/dial rules, `res://tests/menu_test.tscn` starts every module from the menu and comes back, then binds a knife, fights with it and takes the worn knife back to the bench. `res://tests/crafting_core_test.tscn` and `res://tests/crafting_bench_test.tscn` test weapon crafting by itself, and `res://tests/stretch_test.tscn` and `res://tests/stretch_bench_test.tscn` test lengths, bows, arrows and old saves. The other tests run without it.

## Performance profile
```
godot --headless --fixed-fps 60 --path . res://tests/perf_test.tscn
```
Times where frame time goes: an empty scene, the idle player, a scripted parkour run, 8 fighting enemies, 4 allies with 4 enemies, a tavern campaign wave, the weapon-crafting core, and building parse/load. Each scenario warms up, then prints one `PERF` line with average/p95/max wall-clock ms per frame, managed allocation per frame, GC collections, and node/object counts. `-- --frames=1200` times more frames; `-- --only=enemies,crafting` runs a subset. Headless measures no rendering, and `--fixed-fps` makes delta artificial, so compare scenarios and branches on the same machine rather than trusting the absolute ms.

## CI, perf budgets, and the Windows build
`.github/workflows/ci.yml` runs on every pull request and push to `main`: `dotnet build`, the module boundary check (`tools/check_boundaries.py`, once present), every headless test suite as its own matrix job, and the perf harness checked against `tests/perf_budgets.json` by `tools/check_perf_budgets.py`. Budgets gate allocation and median ms (ratified from the 2026-12-25 profiling run, ~3x median headroom); avg/p95 are report-only because they swing wildly under CPU contention. Budgets are regression ceilings — ratchet them down after allocation work, never up to make CI pass. On pushes to `main` (and manual dispatch) CI also exports the Windows build and uploads it as the `ParkourMovement-windows` artifact.

To export by hand: install the Godot 4.8 mono export templates (Editor → Manage Export Templates), then
```
godot --headless --path . --export-release "Windows Desktop" build/windows/ParkourMovement.exe
```
The preset (`export_presets.cfg`) is x86_64 with the PCK embedded, so testers get one `.exe` (plus the .NET runtime files Godot puts beside it — zip the whole `build/windows` folder). `*.json` is in the include filter so `.building.json` files ship. The version shown in the start menu Credits comes from `application/config/version` in `project.godot`; bump it and the preset's file/product version together per release.

## Performance profile
```
godot --headless --fixed-fps 60 --path . res://tests/perf_test.tscn
```
Times where frame time goes: an empty scene, the idle player, a scripted parkour run, 8 fighting enemies, 4 allies with 4 enemies, a tavern campaign wave, the weapon-crafting core, and building parse/load. Each scenario warms up, then prints one `PERF` line with average/p95/max wall-clock ms per frame, managed allocation per frame, GC collections, and node/object counts. `-- --frames=1200` times more frames; `-- --only=enemies,crafting` runs a subset. Headless measures no rendering, and `--fixed-fps` makes delta artificial, so compare scenarios and branches on the same machine rather than trusting the absolute ms.

## Install
Copy `addons/parkour_movement/` (and `addons/parkour_weapons/` if wanted) into your Godot C# project, or add this repo as a git submodule at that path. The `.csproj` in this repo exists only to build-check the module.

Add input actions `jump`, `dash`, `slide` and `flip`, and optionally `limb_left_hand`, `limb_right_hand`, `limb_left_leg`, `limb_right_leg` (bound for you if missing), `freerun`, `ragdoll`, `prone`, `slowmo`, `attack`, `aim`, `pistol`, `knife`, `hammer` and `weapon_next`. The names can be changed on the motor.

## Use
1. Add a `ParkourMotor` node as a child of your `CharacterBody3D`. Set `Body` and `Collider` (the body's capsule, lowered while sliding), and assign a `ParkourAgility` resource with a `Rating`.
2. In your controller's `_PhysicsProcess`, after computing velocity and before `MoveAndSlide()`:

```csharp
using ParkourMovement;

[Export] ParkourMotor _parkour;
[Export] float _baseRunSpeed = 5.5f;

public override void _PhysicsProcess(double delta)
{
    float speed = Input.IsActionPressed("sprint")
        ? _parkour.ScaleSprintSpeed(_baseRunSpeed)
        : _parkour.ScaleGroundSpeed(_baseRunSpeed);
    Vector3 wishDir = _parkour.Stagger(/* your camera-relative input direction */);
    Vector3 velocity = /* your normal movement + gravity */;

    var step = _parkour.Step(delta, velocity, wishDir);
    if (step.TookOver)           // mantling, vaulting or on a ledge: the motor moves the body
        return;

    velocity = step.Velocity;
    if (step.Jump)
        velocity.Y = jumpVelocity * _parkour.JumpScale();

    Velocity = velocity;
    MoveAndSlide();
}
```

Call `CancelAll()` after teleporting or respawning the body.

Hook animation, sound or camera shake to the events `Dashed`, `Lunged`, `LungeEnded`, `WallKicked`, `MantleStarted`, `MantleEnded`, `SlideStarted`, `SlideEnded`, `WallRunStarted`, `WallRunEnded`, `Rolled`, `RollEnded`, `LedgeGrabbed`, `LedgeJumped`, `LedgeClimbStarted`, `LedgeClimbEnded`, `LedgeReleased`, `LedgeSlipped`, `FlipStarted`, `FlipEnded`, `FlipTimed`, `FlipBotched`, `VaultStarted`, `VaultEnded`, `WallClimbStarted`, `WallClimbEnded`, `Stumbled`, `Fell`, `GettingUp`, `GotUp`, `JumpBotched`, `CrouchStarted`, `CrouchEnded`, `BarGrabbed`, `BarReleased`, `PoleGrabbed`, `PoleReleased`, `RagdollStarted`, `RagdollEnded`, `RagdollRecovered`, `ProneStarted`, `MoveFailed`, `Winded`, `CaughtBreath`, `PushedOff`, `Landed`, `Skidded`, `Braced`, `Crashed`, `CatLeaped`, `TicTacked`, `CornerSwung`, `SqueezeStarted`, `SqueezeEnded`, `ZipStarted`, `ZipEnded`, `PipeGrabbed`, `PipeReleased`, `LedgeLowered`, `SlideHopped`, `SteppedUp`, `RolledOver`, `Hurt`, `LimbClimbStarted`, `LimbClimbEnded`, `LimbPlaced` and `MagicBurst`. `IsSliding`, `IsRolling`, `IsWallJumping`, `IsWallRunning`, `WallNormal`, `IsFlipping`, `Flip` and `IsWallFlip` give the current state.

Assumptions: the body's origin is at its feet, and `WorldMask` covers the climbable geometry.

## Status
The headless smoke test passes in Godot 4.8 with .NET 10. It needs Godot 4.4 or later. The feel has not been tuned by hand yet, and no physical gamepad has been tested.
