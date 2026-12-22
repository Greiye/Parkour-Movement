# Parkour Movement

A reusable Godot 4 (C#) parkour module for high-agility characters. One **agility rating (1–20)** sets movement speed, air control, how fast maneuvers run, and which maneuvers a character can use.

Rating 8 is normal movement. Rating 1 is a ponderous character: unfit and in heavy, ill-fitting armor. Rating 20 is the agility peak.

## Maneuvers
| Maneuver | Unlocks at | Scales with rating |
|---|---|---|
| Vault | 1 | Maneuver time (vaulting itself is left to your controller) |
| Mantle (ledge pull-up) | 6 | Reach 0.9–1.6 m above the feet at the grab (a standing jump adds about 1.3 m), duration |
| Slide | 7 | Lasts 0.70–1.09 s, faster at higher ratings; lowers the collider and stays low until there is headroom |
| Sprint | 1 | ×1.33–1.52 on top of move speed |
| Roll (landing) | 9 | Momentum kept from a fall. Always travels, in one fixed direction: landing momentum, else held direction, else forward |
| Wall kick | 10 | 1 kick at 10, 2 at 14, 3 at 18, each on a different wall. Direction and view are forced for 0.41–0.23 s |
| Wall run | 11 | Lasts 0.8–1.7 s; 1 run per airtime at 11, 2 at 15, 3 at 19, each on a different wall |
| Dash / air dash | 12 | Cooldown 1.5–0.7 s, air dashes 1 at 12, 2 at 16, 3 at 20 |

## Agility table
| Rating | Label | Move speed | Sprint | Air control | Maneuver time | Mantle height | Roll momentum | Dash cooldown | Wall kicks | Air dashes | Slide | Wall run | Wall runs | Unlocked |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 1 | Ponderous | ×0.79 | ×1.33 | ×0.58 | ×1.28 | – | – | – | 0 | 0 | – | – | 0 | Vault |
| 2 | Ponderous | ×0.82 | ×1.34 | ×0.64 | ×1.24 | – | – | – | 0 | 0 | – | – | 0 | Vault |
| 3 | Ponderous | ×0.85 | ×1.35 | ×0.70 | ×1.20 | – | – | – | 0 | 0 | – | – | 0 | Vault |
| 4 | Sluggish | ×0.88 | ×1.36 | ×0.76 | ×1.16 | – | – | – | 0 | 0 | – | – | 0 | Vault |
| 5 | Sluggish | ×0.91 | ×1.37 | ×0.82 | ×1.12 | – | – | – | 0 | 0 | – | – | 0 | Vault |
| 6 | Sluggish | ×0.94 | ×1.38 | ×0.88 | ×1.08 | 0.90 m | – | – | 0 | 0 | – | – | 0 | Vault, Mantle |
| 7 | Normal | ×0.97 | ×1.39 | ×0.94 | ×1.04 | 0.95 m | – | – | 0 | 0 | 0.70 s | – | 0 | Vault, Mantle, Slide |
| 8 | Normal | ×1.00 | ×1.40 | ×1.00 | ×1.00 | 1.00 m | – | – | 0 | 0 | 0.73 s | – | 0 | Vault, Mantle, Slide |
| 9 | Normal | ×1.03 | ×1.41 | ×1.06 | ×0.96 | 1.05 m | 0.02 | – | 0 | 0 | 0.76 s | – | 0 | Vault, Mantle, Slide, Roll |
| 10 | Agile | ×1.06 | ×1.42 | ×1.12 | ×0.92 | 1.10 m | 0.04 | – | 1 | 0 | 0.79 s | – | 0 | Vault, Mantle, Slide, Roll, Wall kick |
| 11 | Agile | ×1.09 | ×1.43 | ×1.18 | ×0.88 | 1.15 m | 0.06 | – | 1 | 0 | 0.82 s | 0.8 s | 1 | Vault, Mantle, Slide, Roll, Wall kick, Wall run |
| 12 | Agile | ×1.12 | ×1.44 | ×1.24 | ×0.84 | 1.20 m | 0.08 | 1.50 s | 1 | 1 | 0.85 s | 0.9 s | 1 | Vault, Mantle, Slide, Roll, Wall kick, Wall run, Dash |
| 13 | Agile | ×1.15 | ×1.45 | ×1.30 | ×0.80 | 1.25 m | 0.10 | 1.40 s | 1 | 1 | 0.88 s | 1.0 s | 1 | Vault, Mantle, Slide, Roll, Wall kick, Wall run, Dash |
| 14 | Acrobatic | ×1.18 | ×1.46 | ×1.36 | ×0.76 | 1.30 m | 0.12 | 1.30 s | 2 | 1 | 0.91 s | 1.1 s | 1 | Vault, Mantle, Slide, Roll, Wall kick, Wall run, Dash |
| 15 | Acrobatic | ×1.21 | ×1.47 | ×1.42 | ×0.72 | 1.35 m | 0.14 | 1.20 s | 2 | 1 | 0.94 s | 1.2 s | 2 | Vault, Mantle, Slide, Roll, Wall kick, Wall run, Dash |
| 16 | Acrobatic | ×1.24 | ×1.48 | ×1.48 | ×0.68 | 1.40 m | 0.16 | 1.10 s | 2 | 2 | 0.97 s | 1.3 s | 2 | Vault, Mantle, Slide, Roll, Wall kick, Wall run, Dash |
| 17 | Acrobatic | ×1.27 | ×1.49 | ×1.54 | ×0.64 | 1.45 m | 0.18 | 1.00 s | 2 | 2 | 1.00 s | 1.4 s | 2 | Vault, Mantle, Slide, Roll, Wall kick, Wall run, Dash |
| 18 | Phantom | ×1.30 | ×1.50 | ×1.60 | ×0.60 | 1.50 m | 0.20 | 0.90 s | 3 | 2 | 1.03 s | 1.5 s | 2 | Vault, Mantle, Slide, Roll, Wall kick, Wall run, Dash |
| 19 | Phantom | ×1.33 | ×1.51 | ×1.66 | ×0.56 | 1.55 m | 0.22 | 0.80 s | 3 | 2 | 1.06 s | 1.6 s | 3 | Vault, Mantle, Slide, Roll, Wall kick, Wall run, Dash |
| 20 | Phantom | ×1.36 | ×1.52 | ×1.72 | ×0.52 | 1.60 m | 0.24 | 0.70 s | 3 | 3 | 1.09 s | 1.7 s | 3 | Vault, Mantle, Slide, Roll, Wall kick, Wall run, Dash |

Source of truth: `addons/parkour_movement/AgilityTable.cs`.

## Try the demo
Open this folder in Godot 4.8 **.NET** (with the .NET 10 SDK) and press Play (F5). `demo/parkour_test.tscn` loads with a third-person soldier and a test course:

| Course piece | Tests |
|---|---|
| Orange boxes 1.0 / 1.5 / 2.0 / 2.5 / 3.0 m | Mantle reach per rating |
| Two tall grey walls | Wall kicks (jump while touching a wall in the air) |
| Orange steps up to the 4 m tower | Climbing, then a drop for the landing roll |
| Two raised platforms with a gap | Dash and air dash |
| Orange bar and tunnel, 1.1 m gap (far left) | Slide |
| Two long offset grey walls (far right) | Wall run, then leap from one to the other |

| Action | Keyboard and mouse | Gamepad (Xbox names) |
|---|---|---|
| Move | WASD (Alt to walk) | Left stick: tilt sets slow walk, walk or run |
| Look | Mouse | Right stick |
| Sprint | Hold Shift | Click left stick, until you slow down |
| Jump, wall kick, wall-run leap | Space | A |
| Slide (while running) | C or Ctrl | B |
| Dash | E | X |
| Camera: third person, over the shoulder, first person | T | Y |
| Agility down / up | `[` / `]` | D-pad left / right |
| Photo / start or stop recording | P / V | D-pad up / down |
| Reset | R | Back |
| Hide on-screen text / free mouse | H / Esc | – |

Wall runs start on their own: jump alongside a wall while holding forward, then Space to leap off. The on-screen readout shows the current rating, unlocked maneuvers and the last maneuver fired.

The soldier is animated with CC0 clips from Mesh2Motion (see `demo/models/CREDITS.md`). `demo/SoldierAnimator.cs` shows how to drive clips from the motor's events. `tools/retarget.py` bakes more clips onto any Mixamo-rigged GLB.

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
Drives the demo player through mantle, dash, slide, wall run, wall kick, roll, sprint, gamepad input, camera views and speed at several ratings, checks that the matching animations play, and prints PASS/FAIL. It exits with code 1 on any failure.

## Install
Copy `addons/parkour_movement/` into your Godot C# project, or add this repo as a git submodule at that path. The `.csproj` in this repo exists only to build-check the module.

Add input actions `jump`, `dash` and `slide`. The names can be changed on the motor.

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
    Vector3 wishDir = /* your camera-relative input direction */;
    Vector3 velocity = /* your normal movement + gravity */;

    var step = _parkour.Step(delta, velocity, wishDir);
    if (step.TookOver)           // mantling: the motor moves the body
        return;

    velocity = step.Velocity;
    if (!step.JumpConsumed && Input.IsActionJustPressed("jump") && IsOnFloor())
        velocity.Y = jumpVelocity;

    Velocity = velocity;
    MoveAndSlide();
}
```

Call `CancelAll()` after teleporting or respawning the body.

Hook animation, sound or camera shake to the events `Dashed`, `WallKicked`, `MantleStarted`, `MantleEnded`, `SlideStarted`, `SlideEnded`, `WallRunStarted`, `WallRunEnded`, `Rolled` and `RollEnded`. `IsSliding`, `IsRolling`, `IsWallJumping`, `IsWallRunning` and `WallNormal` give the current state.

Assumptions: the body's origin is at its feet, and `WorldMask` covers the climbable geometry.

## Status
The headless smoke test passes in Godot 4.8 with .NET 10. The module code also ran on Godot 4.3 with .NET 8. The feel has not been tuned by hand yet.
