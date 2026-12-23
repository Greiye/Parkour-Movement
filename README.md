# Parkour Movement

A reusable Godot 4 (C#) parkour module for high-agility characters. One **agility rating (1–20)** sets movement speed, air control, how fast maneuvers run, and which maneuvers a character can use.

Rating 8 is normal movement. Rating 1 is a ponderous character: unfit and in heavy, ill-fitting armor. Rating 20 is the agility peak.

## Maneuvers
| Maneuver | Unlocks at | Scales with rating |
|---|---|---|
| Vault | 1 | Obstacles 0.4 m up to 0.80–1.37 m high and 1.2 m thick, with no loss of speed |
| Ledge grab, hang, shimmy, climb up, drop | 5 | Shimmy and climb speed. Below 8, grip runs out after 3.4–5.1 s |
| Beam balance | 1 | Walking speed 0.7–5 m/s. Below 8 you tip over unless you steer against the lean |
| Crouch, crawl | 1 | – |
| Mantle (ledge pull-up) | 6 | Reach 0.9–1.6 m above the feet at the grab (a standing jump adds about 1.3 m), duration |
| Slide | 7 | Lasts 0.70–1.09 s, faster at higher ratings; lowers the collider and stays low until there is headroom |
| Pole climb | 7 | Climbing speed |
| Precision jump | 8 | Reach |
| Bar swing | 8 | – |
| Sprint | 1 | ×1.33–1.52 on top of move speed |
| Roll (landing) | 9 | Momentum kept from a fall. Always travels, in one fixed direction: landing momentum, else held direction, else forward |
| Run up a wall | 9 | Gains 1.5–2.2 m |
| Wall kick | 10 | 1 kick at 10, 2 at 14, 3 at 18, each on a different wall. Direction and view are forced for 0.41–0.23 s |
| Ledge jump (up or sideways) | 10 | Reach 1.6–2.4 m |
| Wall run | 11 | Lasts 0.8–1.7 s; 1 run per airtime at 11, 2 at 15, 3 at 19, each on a different wall |
| Dash / air dash | 12 | Cooldown 1.5–0.7 s, air dashes 1 at 12, 2 at 16, 3 at 20 |
| Round-off | 12 | Distance |
| Wallspin (free-running) | 12 | Distance |
| Backflip, also off a wall; chained backflips | 13 | Distance |
| Front flip, vault flip (free-running) | 13 | Distance |
| Side aerial, also off a wall or wall-run | 14 | Distance |

## Agility table
| Rating | Label | Move speed | Sprint | Air control | Maneuver time | Mantle height | Roll momentum | Dash cooldown | Wall kicks | Air dashes | Slide | Wall run | Wall runs | Ledge jump | Clumsiness | Unlocked |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Ponderous | ×0.79 | ×1.33 | ×0.58 | ×1.28 | – | – | – | 0 | 0 | – | – | 0 | – | 100% | Vault |
| 2 | Ponderous | ×0.82 | ×1.34 | ×0.64 | ×1.24 | – | – | – | 0 | 0 | – | – | 0 | – | 86% | Vault |
| 3 | Ponderous | ×0.85 | ×1.35 | ×0.70 | ×1.20 | – | – | – | 0 | 0 | – | – | 0 | – | 71% | Vault |
| 4 | Sluggish | ×0.88 | ×1.36 | ×0.76 | ×1.16 | – | – | – | 0 | 0 | – | – | 0 | – | 57% | Vault |
| 5 | Sluggish | ×0.91 | ×1.37 | ×0.82 | ×1.12 | – | – | – | 0 | 0 | – | – | 0 | – | 43% | Vault, Ledge grab |
| 6 | Sluggish | ×0.94 | ×1.38 | ×0.88 | ×1.08 | 0.90 m | – | – | 0 | 0 | – | – | 0 | – | 29% | Vault, Ledge grab, Mantle |
| 7 | Normal | ×0.97 | ×1.39 | ×0.94 | ×1.04 | 0.95 m | – | – | 0 | 0 | 0.70 s | – | 0 | – | 14% | Vault, Ledge grab, Mantle, Slide, Pole climb |
| 8 | Normal | ×1.00 | ×1.40 | ×1.00 | ×1.00 | 1.00 m | – | – | 0 | 0 | 0.73 s | – | 0 | – | 0% | Vault, Ledge grab, Mantle, Slide, Pole climb, Precision jump, Bar swing |
| 9 | Normal | ×1.03 | ×1.41 | ×1.06 | ×0.96 | 1.05 m | 0.02 | – | 0 | 0 | 0.76 s | – | 0 | – | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Pole climb, Precision jump, Bar swing |
| 10 | Agile | ×1.06 | ×1.42 | ×1.12 | ×0.92 | 1.10 m | 0.04 | – | 1 | 0 | 0.79 s | – | 0 | 1.6 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Pole climb, Precision jump, Bar swing |
| 11 | Agile | ×1.09 | ×1.43 | ×1.18 | ×0.88 | 1.15 m | 0.06 | – | 1 | 0 | 0.82 s | 0.8 s | 1 | 1.7 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Pole climb, Precision jump, Bar swing |
| 12 | Agile | ×1.12 | ×1.44 | ×1.24 | ×0.84 | 1.20 m | 0.08 | 1.50 s | 1 | 1 | 0.85 s | 0.9 s | 1 | 1.8 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Pole climb, Precision jump, Bar swing |
| 13 | Agile | ×1.15 | ×1.45 | ×1.30 | ×0.80 | 1.25 m | 0.10 | 1.40 s | 1 | 1 | 0.88 s | 1.0 s | 1 | 1.8 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Pole climb, Precision jump, Bar swing |
| 14 | Acrobatic | ×1.18 | ×1.46 | ×1.36 | ×0.76 | 1.30 m | 0.12 | 1.30 s | 2 | 1 | 0.91 s | 1.1 s | 1 | 1.9 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing |
| 15 | Acrobatic | ×1.21 | ×1.47 | ×1.42 | ×0.72 | 1.35 m | 0.14 | 1.20 s | 2 | 1 | 0.94 s | 1.2 s | 2 | 2.0 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing |
| 16 | Acrobatic | ×1.24 | ×1.48 | ×1.48 | ×0.68 | 1.40 m | 0.16 | 1.10 s | 2 | 2 | 0.97 s | 1.3 s | 2 | 2.1 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing |
| 17 | Acrobatic | ×1.27 | ×1.49 | ×1.54 | ×0.64 | 1.45 m | 0.18 | 1.00 s | 2 | 2 | 1.00 s | 1.4 s | 2 | 2.2 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing |
| 18 | Phantom | ×1.30 | ×1.50 | ×1.60 | ×0.60 | 1.50 m | 0.20 | 0.90 s | 3 | 2 | 1.03 s | 1.5 s | 2 | 2.2 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing |
| 19 | Phantom | ×1.33 | ×1.51 | ×1.66 | ×0.56 | 1.55 m | 0.22 | 0.80 s | 3 | 2 | 1.06 s | 1.6 s | 3 | 2.3 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing |
| 20 | Phantom | ×1.36 | ×1.52 | ×1.72 | ×0.52 | 1.60 m | 0.24 | 0.70 s | 3 | 3 | 1.09 s | 1.7 s | 3 | 2.4 m | 0% | Vault, Ledge grab, Mantle, Slide, Roll, Wall climb, Wall kick, Ledge jump, Wall run, Dash, Round-off, Wallspin, Front flip, Backflip, Side aerial, Pole climb, Precision jump, Bar swing |

Source of truth: `addons/parkour_movement/AgilityTable.cs`.

## Try the demo
Open this folder in Godot 4.8 **.NET** (with the .NET 10 SDK) and press Play (F5). `demo/parkour_test.tscn` loads with a third-person soldier and a test course:

Press **N** (gamepad LB) to go to the next of 29 test stations. Each has a sign, sets the agility rating it needs, and shows what to try: running, mantling, vaulting, ledges, running up a wall, weak grip, long ledge jump, wall kicks, wall-runs, sliding, landing roll, air dash, flips, round-off and backflip chain, free-running, wall backflip, wall-run side aerial, precision jumps, beams, crouching and crawling, bars, a pole, the ragdoll, clumsy running and clumsy landing. R returns to the current station.

| Action | Keyboard and mouse | Gamepad (Xbox names) |
|---|---|---|
| Move | WASD (Alt to walk) | Left stick: tilt sets slow walk, walk or run |
| Look | Mouse | Right stick |
| Sprint | Hold Shift | Click left stick, until you slow down |
| Jump, wall kick, wall-run leap | Space | A |
| Slide (while running), crouch (when slow), drop from a ledge, bar or pole | C or Ctrl | B |
| Dash | E | X |
| Backflip; round-off while running; side aerial while holding left or right, or during a wall-run | F | RB |
| Free-running mode (hold) | Q | LT |
| Let go: ragdoll | G | RT |
| Next test station | N | LB |
| Camera: third person, over the shoulder, first person | T | Y |
| Agility down / up | `[` / `]` | D-pad left / right |
| Photo / start or stop recording | P / V | D-pad up / down |
| Reset | R | Back |
| Hide on-screen text / free mouse | H / Esc | – |

Wall runs start on their own: jump alongside a wall while holding forward, then Space to leap off. The on-screen readout shows the current rating, unlocked maneuvers and the last maneuver fired.

The soldier is animated with CC0 clips from Mesh2Motion (see `demo/models/CREDITS.md`). `demo/SoldierAnimator.cs` shows how to drive clips from the motor's events. `tools/retarget.py` bakes more clips onto any Mixamo-rigged GLB.

## Ledges
Jump at a ledge while holding toward it to grab it. Then left or right shimmies, jump climbs up (or jumps to the ledge above if there's no room on top), jump with left or right leaps to the next ledge, jump while holding away leaps off, and slide drops.

Ledges are found from the level's geometry, so nothing needs marking up. To allow only some, set `ClimbableGroup` and put those colliders in that group. `HandIK` (a `SkeletonModifier3D`) and `LedgeHands` plant the hands; `demo/SoldierAnimator.cs` shows the setup. `HandIK` can also reach for pickups or doors.

## Vaulting and running up walls
Jump while running at a low, thin obstacle to vault it. Jump while running straight at a tall wall to take a few steps up it, then grab the top, or press jump again to kick off.

## Precision jumps and beams
Jump toward a small top (posts, rails, beam ends) and the jump is aimed to land on it and stick. On anything up to 0.45 m wide the character balances. From rating 8 they right themselves; below that they tip over unless you steer against the lean. Hold sideways to step off. Events: `PrecisionJumped`, `PrecisionLanded`, `BalanceStarted`, `BalanceEnded`, `BalanceLost`. State: `IsBalancing`, `Lean`.

## Crouching and crawling
The slide action crouches when standing or moving slowly, and again to stand. A crouched character goes down to a crawl by themselves under gaps lower than 1.05 m, down to 0.7 m, and stays low until there is headroom.

## Bars and poles
Jump at a thin horizontal bar to swing on it. Hold forward to build the swing, jump to let go, slide to drop. On a thin upright pole, forward and back climb, left and right go round it, slide slides down and jump leaps off. Both are recognized from thin cylinder, capsule or box collision shapes. State: `IsOnBar`, `SwingAngle`, `IsOnPole`.

## Momentum
Chaining moves builds `Momentum` (0–1), worth up to 12% more speed. Stopping or falling loses it. `ScaleGroundSpeed` already includes it; set `MomentumBonus` to 0 to turn it off.

## Controllable ragdoll
When a fall goes beyond saving, physics takes over and you steer the body until it lands. It starts when falling faster than about 12.5 m/s (an 8 m drop) at rating 8, a little later at higher ratings and sooner at lower ones; when you hit the ground upside down in a flip; or when you let go with the `ragdoll` action.

| Hold | Body |
|---|---|
| Slide | Tuck: arms and legs pulled in. Smaller, spins faster, and braced for the hit |
| Jump | Spread out: spins slower |
| Left / right | Reach out with that arm and leg |
| Forward / back | Legs out in front / arms overhead |
| Slide + direction | Stay tucked and put out only that limb |

The muscles only push limbs against each other, so the change in spin comes from the physics. You can shape a spin but not create one. A hard hit makes the body go limp for a moment. Once it lies still, the character gets up from the way they are lying.

Add a `ParkourRagdoll` under the `Skeleton3D` of a Mixamo-style humanoid that faces +Z and set its `Motor`, as in `demo/SoldierAnimator.cs`. Without one, falls work as before. `StartRagdoll(spin)` starts it from code, for example when hit by a car. Its `Impact` event gives the body part and the speed lost, for sound or damage. Tune with `RagdollFallSpeed` and `RagdollFallSpeedPerRating` on the motor.

## Round-off and backflip chain
Flip while running does a round-off that lands facing backwards. Press flip again as you land and it turns into a backflip, and each backflip you time right leads to the next.

- A press counts from 0.2 s before touchdown to 0.1 s after. The early part shrinks along the chain, down to 0.1 s.
- Pressing too early stumbles. Not pressing just lands.
- The hint is a thin ring on the ground that closes in and brightens, plus a light tap on the gamepad. It comes from the `FlipCue` node: leave the node out for no hint, or build your own from `LandingCue`, `IsLandingWindow` and `LandingPoint`.

Change the timing with `LandingWindow` and `LandingGrace`.

## Free-running mode
Hold the `freerun` action and movement becomes about style. Let go to return to normal parkour.

| Where | Normal jump | Free-running jump |
|---|---|---|
| Standing | Jump | Backflip |
| Moving forward | Jump | Front flip, chained like backflips |
| Moving sideways | Jump | Side aerial |
| Low obstacle | Vault | Flip over it |
| Beside a wall on the ground | Jump | Wallspin |
| Facing a wall | Climb or wall kick | Wall backflip |
| Wall-run | Leap | Side aerial (flip button: wallspin) |
| Leaping off a ledge | Leap | Backflip |

Flips stay within what people can do: about 0.95 m of rise and 4.5 m/s of run-up speed (times agility). Raise `FlipUp`, `WallFlipUp` or `FlipMaxSpeed` for bigger ones.

A stunt that isn't unlocked yet falls back to the normal move.

## Wall flips
- **Facing a wall**, standing or in the air, flip does a backflip off it.
- **During a wall-run**, flip does a side aerial away from the wall and carries up to 4.5 m/s of the run's speed along it. If another wall is within reach, holding forward lands you running on it (if you have a wall-run left).
- **In the air beside a wall**, flip does a side aerial straight away from it.

In the air, the first and last count as wall kicks: they share that limit and need a different wall each time. Tune them with `WallFlipUp` and `WallFlipOut`.

## Clumsiness
From rating 7 down to 1, a character drifts off course, stumbles, falls over, makes weak jumps, fumbles mantles and loses its grip. Landing hard knocks them down: from about 2 m at rating 1. Set `ClumsyMovement` to false to turn it off. In your controller, pass the input direction through `Stagger()` and multiply jump speed by `JumpScale()`. Call `FallOver()` yourself for hits and explosions.

## Magic
Moves no human could do are treated as magic and show it: every dash, the third wall kick in one airtime, a wall-run past 1 second or a second one in a row, and ledge jumps over 1.9 m. Add a `MagicVfx` node for the built-in sparks, ring and light (colors are exported), or use the `MagicBurst` event and `IsMagicActive` for your own. The limits are under Magic on the motor.

## Wall kicks
A kick bounces the view direction off the wall, up to `WallKickMaxAngle` (50°) from straight out. For `WallKickLockTime` the body moves only that way and turns to face it, and dashing is off. The same wall can't be kicked twice in one airtime, and each further kick is lower (`WallKickFade`). Kicks still count shortly after leaving the wall (`WallContactGrace`).

While `IsWallJumping` is true, ignore look input in your controller, as `demo/DemoPlayer.cs` does. Set `TurnBodyOnWallKick` to false if your body's yaw isn't the view.

## Camera
`ParkourCamera` goes on a pivot node under the body, with a `SpringArm3D` child holding the `Camera3D`. Set `View` or call `Cycle()` to morph between views. It drops low during slides and rolls, pulls in beside walls, and hides the body (not its shadow) in first person. Your controller yaws the body and passes pitch to `AddPitch()`.

## Screenshots and clips
`addons/capture_tool/` is a separate, reusable addon adapted from the Photo and Record buttons in [Module-Language-Learning](https://github.com/Greiye/Module-Language-Learning). Add a `CaptureTool` node to any scene.

- **P** saves a full-size PNG. **V** starts and stops a clip (30 fps, up to 1280 px wide and 2 minutes; change these on the node).
- Files go to `Pictures/<project name>/`, named by game state, such as `parkour-agility15-wall-run-2026-12-22-19-45-10-123.png`. Set `CaptureTool.Tag` to describe your own game's state.
- Clips are `.avi`, or `.mp4` if [ffmpeg](https://ffmpeg.org) is installed. They have no sound.
- **H** hides the on-screen text and buttons for clean footage. The window title still shows REC.

## Automated test
```
godot --headless --fixed-fps 60 --path . res://tests/smoke_test.tscn
```
Drives the demo player through mantle, dash, slide, wall run, wall kick, ledges, flips, backflip chains, vaults, free-running, wallspin, wall climb, precision jumps, balance, crouch and crawl, bars, poles, momentum, the ragdoll, clumsiness, magic, test stations, roll, sprint, gamepad input, camera views and speed at several ratings, checks that the matching animations play, and prints PASS/FAIL. It exits with code 1 on any failure.

## Install
Copy `addons/parkour_movement/` into your Godot C# project, or add this repo as a git submodule at that path. The `.csproj` in this repo exists only to build-check the module.

Add input actions `jump`, `dash`, `slide` and `flip`, and optionally `freerun` and `ragdoll`. The names can be changed on the motor.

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
    if (!step.JumpConsumed && Input.IsActionJustPressed("jump") && IsOnFloor())
        velocity.Y = jumpVelocity * _parkour.JumpScale();

    Velocity = velocity;
    MoveAndSlide();
}
```

Call `CancelAll()` after teleporting or respawning the body.

Hook animation, sound or camera shake to the events `Dashed`, `WallKicked`, `MantleStarted`, `MantleEnded`, `SlideStarted`, `SlideEnded`, `WallRunStarted`, `WallRunEnded`, `Rolled`, `RollEnded`, `LedgeGrabbed`, `LedgeJumped`, `LedgeClimbStarted`, `LedgeClimbEnded`, `LedgeReleased`, `LedgeSlipped`, `FlipStarted`, `FlipEnded`, `FlipTimed`, `FlipBotched`, `VaultStarted`, `VaultEnded`, `WallClimbStarted`, `WallClimbEnded`, `Stumbled`, `Fell`, `GettingUp`, `GotUp`, `JumpBotched`, `CrouchStarted`, `CrouchEnded`, `BarGrabbed`, `BarReleased`, `PoleGrabbed`, `PoleReleased`, `RagdollStarted`, `RagdollEnded` and `MagicBurst`. `IsSliding`, `IsRolling`, `IsWallJumping`, `IsWallRunning`, `WallNormal`, `IsFlipping`, `Flip` and `IsWallFlip` give the current state.

Assumptions: the body's origin is at its feet, and `WorldMask` covers the climbable geometry.

## Status
The headless smoke test passes in Godot 4.8 with .NET 10. It needs Godot 4.4 or later. The feel has not been tuned by hand yet.
