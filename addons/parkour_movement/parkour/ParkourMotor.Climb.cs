using System;
using Godot;

namespace ParkourMovement;

// Running up a wall: jump while running straight at one to take a few steps up it, then grab the top or kick off.
public partial class ParkourMotor
{
    [ExportGroup("Wall climb")]
    [Export] public float WallClimbMinSpeed { get; set; } = 3f;
    [Export] public float WallClimbSpeed { get; set; } = 5.5f;      // upward at the start, slowing to nothing

    public event Action WallClimbStarted;
    public event Action WallClimbEnded;

    public bool IsWallClimbing { get; private set; }

    private float _climbTime, _climbDuration = 1f, _climbRun;

    // Pressed anywhere from a stride before the wall to just after it has stopped the run, or pressed earlier still:
    // then the jump turns into a climb when it meets the wall, as long as that is too tall to grab the top of.
    private bool TryStartWallClimb(bool onFloor, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!row.Has(Maneuver.WallClimb)) return false;
        bool pressed = JumpPressed;
        Vector3 flat = Flat(result.Velocity), wish = Flat(wishDir), feet = Body.GlobalPosition;
        float speed = flat.Length(), gained = 0f, reach;
        if (wish.LengthSquared() < 0.01f) return false;
        if (onFloor)
        {
            if (!pressed) return false;
            if (_runAge < 0.6f && speed < _runSpeed) (flat, speed) = (_runDir * _runSpeed, _runSpeed);
            if (speed < WallClimbMinSpeed) return false;
            if (!_peeking) _runningJump = true;
            reach = 0.5f + speed * 0.12f;
        }
        else
        {
            if (pressed || !_runningJump || result.Velocity.Y < -1.5f) return false;
            (flat, speed) = (_runDir * _runSpeed, _runSpeed);
            reach = 0.6f;
            gained = Mathf.Max(0f, feet.Y - _takeoffY);
            if (row.WallClimbHeight - gained < 0.2f || !Hit(feet + Vector3.Up * (HangReach + 0.2f), flat / speed, reach + 0.1f, out _)) return false;
        }
        Vector3 dir = flat / speed;
        if (wish.Normalized().Dot(dir) < 0.5f) return false;
        if (!Hit(feet + Vector3.Up * 1.5f, dir, reach, out Vector3 normal) || !Hit(feet + Vector3.Up * ChestHeight, dir, reach, out _)) return false;
        normal = Flat(normal).Normalized();
        if (dir.Dot(normal) > -0.8f) return false; // at a slant it is a wall-run or a kick

        if (_peeking) return Peeked(Maneuver.WallClimb, HitPoint(feet + Vector3.Up * 1.5f, dir, reach, out Vector3 face, out _) ? face : feet);
        IsWallClimbing = true;
        _runningJump = false;
        WallNormal = normal;
        _climbTime = 0f;
        _climbDuration = 2f * (row.WallClimbHeight - gained) / WallClimbSpeed;
        _climbRun = Mathf.Max(speed, 3f);
        _dashTimer = 0f;
        result.Velocity = -normal * _climbRun + Vector3.Up * WallClimbSpeed;
        result.JumpConsumed = true;
        WallClimbStarted?.Invoke();
        return true;
    }

    // Returns true while the climb still controls the velocity.
    private bool StepWallClimb(float dt, Vector3 wishDir, ref StepResult result)
    {
        _climbTime += dt;
        if (Row.Has(Maneuver.LedgeGrab) && _ledgeCooldown <= 0f && TryGrabHandhold(-WallNormal))
        {
            EndWallClimb();
            result.Velocity = Vector3.Zero;
            result.JumpConsumed = result.TookOver = true;
            return true;
        }
        float t = _climbTime / _climbDuration;
        // Goes on until the top is low enough to pull up onto
        float pull = Row.Has(Maneuver.Mantle) ? Row.MantleMaxHeight - 0.1f : 1f;
        bool top = _climbTime > 0.1f && !Hit(Body.GlobalPosition + Vector3.Up * pull, -WallNormal, 2.4f, out _);
        bool pressed = JumpPressed || Input.IsActionJustPressed(FlipAction);
        if (t >= 1f || top || pressed || wishDir.Dot(-WallNormal) < 0.3f || Body.IsOnCeiling())
        {
            EndWallClimb();
            if (Beyond(Maneuver.WallClimb) && t >= 1f && !top)
            {
                Fail(Maneuver.WallClimb, FarBeyond(Maneuver.WallClimb), WallNormal * 1.5f, Vector3.Up.Cross(WallNormal) * 2f, ref result);
                return IsRagdolling || IsFallen;
            }
            if (top) result.Velocity.Y = Mathf.Min(result.Velocity.Y, 0.4f); // slow enough to mantle at once
            return false; // a press goes on to kick or flip off the wall
        }
        result.Velocity = -WallNormal * (Body.IsOnWall() ? 3f : _climbRun) + Vector3.Up * WallClimbSpeed * (1f - t);
        _lastFallSpeed = 0f;
        return true;
    }

    private void EndWallClimb()
    {
        if (!IsWallClimbing) return;
        IsWallClimbing = false;
        WallClimbEnded?.Invoke();
    }
}
