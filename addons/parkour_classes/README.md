# Parkour classes

Fighter, Rogue and Grappler, on top of `ParkourMotor`. Each plays differently on the same pad.

## Two stances

**Traversal** is plain parkour. **R3** locks on to the nearest opponent and draws weapons: that is **combat**, and the class takes over
X, Y, B, RB, LB, LT and RT. Being hit draws weapons too. R3 again puts them away, and so do four quiet seconds with no target.
While hanging, vaulting, wall-running or climbing, the buttons are always parkour's, so B still drops from a ledge.

## Gamepad layout

The same in every class: left stick moves, **A** jumps, vaults and climbs, **R3** locks on, **flicking the right stick** changes target.

| Button | Traversal | Fighter | Fighter, RT held | Rogue | Rogue, LT held | Grappler | Grappler, holding someone |
|---|---|---|---|---|---|---|---|
| X | Dash | Light attack, 3-hit chain | Spin | Off hand | | Palm strike | Throw (toward the stick) |
| Y | Free-running | Heavy attack | Leap | Main hand | | Shoulder charge | Slam |
| B | Slide, crouch, drop | Shove | Bash | Takedown from behind, else shove | | Grab | Drop |
| RB | Flip | Dodge roll | Dodge roll | Sidestep | Sidestep | Dodge roll | |
| LB | Ragdoll | War cry | War cry | | | | |
| LT | | Guard | | Aim knives | | Guard | Pin |
| RT | | Skills (hold) | | | Throw knife | Command grab | |
| L3 | Sprint | Sprint | Sprint | Stealth | Stealth | Sprint | Sprint |

On a keyboard: X left mouse, Y `F`, B `E`, RB `C`, LB `G`, LT right mouse, RT `Q`, L3 `Z`, R3 `Tab`.
To move a button for every class, change `PadLayout.For`. A press up to 0.18 s early still counts.

## The classes

| | Agility | Health | On foot | In a fight |
|---|---|---|---|---|
| Fighter | 9 | 130 | Climbs, vaults, rolls, runs up walls | Guards, three skills with cooldowns |
| Rogue | 12 | 85 | Wall-runs, cat leaps, air dash | Alternate X and Y for up to +40%; double damage from behind; knives stick in walls and can be climbed |
| Grappler | 8 | 120 | Climbs, vaults, slides, no wall tricks | Grabs go through guard; walls and other people do the damage |

## Weight

One number per class, the last in its `Definition`. 1 changes nothing.

| | Weight | Up to speed | Slides on after letting go | Hit by a heavy blow, moves | Any hit | 4 m drop |
|---|---|---|---|---|---|---|
| Rogue | 0.7 | 0.10 s | 0.2 m | 1.4 m | Flinches 0.2 s, losing a wind-up | No pause |
| Weight 1 | 1 | 0.20 s | 0.4 m | 0.95 m | | No pause |
| Fighter | 1.2 | 0.28 s | 0.6 m | 0.8 m | Ignores short stuns | Lands in a roll |
| Grappler | 1.5 | 0.45 s | 0.9 m | 0.6 m | Ignores short stuns | Rooted 0.3 s |

Knockback is multiplied by the attacker's weight and divided by the target's. Stuns are divided by weight. The rules are in `CombatRules.StunOn`,
`Combatant.Take`, and `Grip` and `FeelLanding` in `ClassController`. Weight doesn't change top speed, jumps or air control.

## Using it in your own controller

Give the player a `Combatant` and a `Striker` (its `Fighter` is that combatant), then a `ClassController` with `Motor`, `Self`, `Striker` and
`Weapons` set. Each physics frame call `Classes.Tick(dt, wishDir)` just before `Motor.Step`, multiply your walking speed by `MoveScale`
and your ground acceleration by `Grip`, add `Self.Push` to the velocity, and don't jump while `BlocksJump`. Put the player on `Combatant.FighterLayer`, and opponents on that layer only,
because the motor climbs whatever is on layer 1. `demo/DemoPlayer.cs` is a full example. `Classes.Use(new RogueKit())` picks a class; `Use(null)` is plain parkour.

A new class is one file that extends `ClassKit`: its `Definition`, its `Actions`, a `Label` for each button, and `Tick`. `FighterKit` is the simplest to copy.
