using System;
using Godot;

namespace ParkourMovement;

// A burst on the ground or in the air. On the ground it is a hard push off the run already under way, easing back into it.
// Held on, it becomes a lunge.
public partial class ParkourMotor
{
    [ExportGroup("Dash")]
    [Export] public float DashSpeed { get; set; } = 14f;                // in the air
    [Export] public float DashBaseDuration { get; set; } = 0.18f;
    [Export] public float GroundDashSpeed { get; set; } = 8f;           // the push from standing
    [Export] public float GroundDashGain { get; set; } = 4f;            // what it adds to a run
    [Export] public float GroundDashMaxSpeed { get; set; } = 11f;
    [Export] public float GroundDashDuration { get; set; } = 0.32f;
    [Export] public float DashExitSpeed { get; set; } = 3.5f;           // the least it leaves; a faster run carries on as it was

    public event Action Dashed;

    public bool IsDashing => _dashTimer > 0f;

    private int _airDashesUsed;
    private float _dashCooldown;
    private float _dashTimer;
    private Vector3 _dashDir;
    private float _dashLength, _dashEnd, _dashKeep; // seconds, the speed it eases down to, and the speed there was before it

    // Returns true if the dash failed and the character went down.
    private bool StepDash(float dt, bool onFloor, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        // Start a dash
        if (row.Has(Maneuver.Dash) && !IsWallJumping && _dashCooldown <= 0f && Input.IsActionJustPressed(DashAction)
            && (onFloor || _airDashesUsed < row.AirDashes))
        {
            Vector3 dir = new Vector3(wishDir.X, 0f, wishDir.Z);
            if (dir.LengthSquared() < 0.01f) dir = -Body.GlobalBasis.Z;
            _dashDir = dir.Normalized();
            float along = Mathf.Max(Flat(result.Velocity).Dot(_dashDir), 0f);
            _dashKeep = Flat(result.Velocity).Length();
            _dashTimer = _dashLength = BurstDuration(onFloor ? GroundDashDuration : DashBaseDuration);   // a burst, not cadence: same length, same distance
            _dashPace = onFloor ? Mathf.Max(along + 1.5f, Mathf.Min(Mathf.Max(GroundDashSpeed * row.MoveSpeed, along + GroundDashGain), GroundDashMaxSpeed)) : DashSpeed;
            _dashEnd = Mathf.Max(along, onFloor ? DashExitSpeed : 6f);
            _dashCooldown = row.DashCooldown;
            if (!onFloor) _airDashesUsed++;
            _easedStep = false;
            _magicDash = !onFloor && _airDashesUsed > RealAirDashes;
            Dashed?.Invoke();
            if (_magicDash) Burst(_dashDir);
            if (Beyond(Maneuver.Dash)) { _dashTimer *= 0.6f; Fail(Maneuver.Dash, FarBeyond(Maneuver.Dash) && !onFloor, result.Velocity, Vector3.Up.Cross(_dashDir) * 3f, ref result); }
            if (IsRagdolling || IsFallen) return true;
        }

        // Dash is a short timed impulse; afterwards the host's own speed applies again
        if (_dashTimer > 0f)
        {
            _dashTimer -= dt;
            float left = Mathf.Clamp(_dashTimer / Mathf.Max(_dashLength, 0.01f), 0f, 1f);
            // Of the average: from 2.2 times down to 0.4, looked at half way through the frame
            float mid = Mathf.Clamp(left + dt * 0.5f / Mathf.Max(_dashLength, 0.01f), 0f, 1f);
            float speed = _easedStep ? _dashPace * (0.4f + 1.8f * mid * mid) : onFloor || left <= 0f ? Mathf.Lerp(_dashEnd, _dashPace, left * left) : _dashPace; // a body in the air has nothing to slow it
            if (onFloor && _dashEnd < _dashPace && left < 0.85f && CrashInto(_dashDir * speed, ScaleGroundSpeed(CrashSpeed), 0.9f, ref result)) return true;
            result.Velocity.X = _dashDir.X * speed;
            result.Velocity.Z = _dashDir.Z * speed;
            if (_magicDash) result.Velocity.Y = Mathf.Max(result.Velocity.Y, 0f); // only magic holds the body up
            if (_dashTimer <= 0f && onFloor)
            {
                TryStartLunge();
                if (!IsLunging) StumbleIfDue(result.Velocity);
            }
        }
        return false;
    }
}
