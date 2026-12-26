# Backlog

Planned, not started. Nothing here is built until Mike says so.

## Sports addon

Asked for 2026-12-25: basketball (with catching) and throwing. Checked against `main` at 1afdba9.

Suggested shape: one `addons/parkour_sports` on top of `parkour_movement` and `parkour_classes`, so a game that only wants movement can leave it out. Build in this order, since each part needs the one before.

### 1. Throwing

| Need | Reuse | Work left |
|---|---|---|
| Pick up, aim, wind up, let go | `PropHands` (Take, Throw, Fling), arms by `HandIK` | A charge for distance: today speed follows from the prop's mass and the thrower's strength |
| Arc onto a target | `PropHands.Lob` | It takes the flat arc. Add the high one (the other root) for shots and long passes |
| Ball in flight | `Prop`: rigid body, continuous collision, contact events | A ball shape and `PropKind`. Bounce is fixed at 0.15, so it must become a value per kind. No breaking, and no damage from a pass |
| Whole-body throw | `knife_throw` is on both models; no code plays it by name | Time it to the release |
| Strength | `CharacterStats.ThrowPower` | None |

### 2. Catching

| Need | Reuse | Work left |
|---|---|---|
| Hands to the ball | `HandIK`, both hands, as `PropHands.Carry` does for a box | Aim at where the ball will be, not where it is |
| Ball comes to the hand | `ThrownShield` flies home and calls `Caught` within 0.8 m | Pattern only: it homes in, a ball should not |
| Taking it in flight | `PropHands.Take` | `Find` skips anything over 3 m/s on purpose. Needs its own search, a timing window and a fumble |
| Who to pass to | Target pick in `PropHands.Aimed` | It looks for foes. Look for teammates |
| Missed or hard catch | `flinch_body`, `hit_chest`, the stumbles | Choose by ball speed |

### 3. Basketball

| Need | Reuse | Work left |
|---|---|---|
| Running, cuts, stops | The motor, skids and turns, `strafe_*`, `walk_back`, `dodge_*` | None for a first version |
| Defensive stance | `guard`, `box_stance` with strafing | Arms wider and higher, by `HandIK` |
| Jump shot, lay-up, dunk | `jump_hop`, `jump_stride`, `jump_up`; ledge and bar hang for the rim | Arms from the captures below |
| Chest pass | `two_hand_shove` | Let go of the ball at full stretch |
| Box out, screen | Shoulder rush and shove, with no damage | Foul rules |
| Steal, block | Strike timing (`Strike`, `Striker`) aimed at the ball instead of the body | A ball that can be knocked loose |
| Dribble | Nothing | New: ball tied to the hand's rhythm |
| Hoop, score, court | Nothing | New: rim collision, a trigger under it, rules |

Not worth reusing: punches, kicks, grappling throws and submissions. They are timed to land on a body and carry damage, stun and falls.

### Motion capture to fill the gaps

CMU Graphics Lab, the source of the boxing and karate clips (credits in `demo/models/CREDITS.md`), baked with `tools/retarget_bvh.py` onto both models. Trial names are from the database's index; the clips themselves have not been watched yet.

| For | Captures |
|---|---|
| Dribble: forward, back, sideways, turns, crossover | 06_02 to 06_13 |
| Dribble into a shot | 06_14, 06_15 |
| Shot, free throw, jump shot, lay-up | 124_03, 124_04, 124_05, 124_06 |
| Lay-up, pass, throw | 15_12 |
| Spins, feints, drives, defence, pivot | 102_01 to 102_33 |
| Catch | 23_23, 141_11, 143_20, 143_22; football 33_01, 34_01 |
| Throw | 124_01 (baseball pitch), 111_33, 113_24, 79_91 (football), 79_92 (frisbee) |

The ball was not captured, only the player, so its path has to come from the game. `retarget_bvh.py` handles one-second strikes and stance loops; travelling dribble loops need a small extension.

### Mike's to decide

- Basketball as a full game with teams and score, or a ball and a hoop to play with in the yard?
- Throwing as a sport of its own (distance, targets), or only the mechanic that basketball and fights share?
- Jumping: the 2026-12-25 fix notes keep it to locomotion modes. A jump shot would need basketball to count as one, or the shot button to do the jump.
