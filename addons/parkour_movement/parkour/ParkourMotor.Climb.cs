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

    private float _climbTime, _climbDuration = 1f;

    private bool TryStartWallClimb(AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!row.Has(Maneuver.WallClimb) || !Input.IsActionJustPressed(JumpAction)) return false;
        Vector3 flat = Flat(result.Velocity);
        if (flat.Length() < WallClimbMinSpeed || wishDir.Dot(flat) <= 0f) return false;
        Vector3 dir = flat.Normalized(), feet = Body.GlobalPosition;
        float reach = 0.5f + flat.Length() * 0.12f;
        if (!Hit(feet + Vector3.Up * 1.5f, dir, reach, out Vector3 normal) || !Hit(feet + Vector3.Up * ChestHeight, dir, reach, out _)) return false;
        normal = Flat(normal).Normalized();
        if (dir.Dot(normal) > -0.8f) return false; // at a slant it is a wall-run or a kick

        IsWallClimbing = true;
        WallNormal = normal;
        _climbTime = 0f;
        _climbDuration = 2f * row.WallClimbHeight / WallClimbSpeed;
        _dashTimer = 0f;
        result.Velocity = -normal * 3f + Vector3.Up * WallClimbSpeed;
        result.JumpConsumed = true;
        WallClimbStarted?.Invoke();
        return true;
    }

    // Returns true while the climb still controls the velocity.
    private bool StepWallClimb(float dt, Vector3 wishDir, ref StepResult result)
    {
        _climbTime += dt;
        float t = _climbTime / _climbDuration;
        bool top = !Hit(Body.GlobalPosition + Vector3.Up * 1.5f, -WallNormal, 1.2f, out _); // the edge is in reach
        bool pressed = Input.IsActionJustPressed(JumpAction) || Input.IsActionJustPressed(FlipAction);
        if (t >= 1f || top || pressed || wishDir.Dot(-WallNormal) < 0.3f || Body.IsOnCeiling())
        {
            EndWallClimb();
            if (Beyond(Maneuver.WallClimb) && t >= 1f && !top)
            {
                Fail(Maneuver.WallClimb, FarBeyond(Maneuver.WallClimb), WallNormal * 1.5f, Vector3.Up.Cross(WallNormal) * 2f, ref result);
                return IsRagdolling || IsFallen;
            }
            if (top) result.Velocity.Y = Mathf.Min(result.Velocity.Y, 1f);
            return false; // a press goes on to kick or flip off the wall
        }
        result.Velocity = -WallNormal * 3f + Vector3.Up * WallClimbSpeed * (1f - t);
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
