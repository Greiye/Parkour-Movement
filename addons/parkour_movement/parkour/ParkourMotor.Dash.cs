using System;
using Godot;

namespace ParkourMovement;

// A short burst on the ground or in the air. Held on, it becomes a lunge.
public partial class ParkourMotor
{
    [ExportGroup("Dash")]
    [Export] public float DashSpeed { get; set; } = 14f;
    [Export] public float DashBaseDuration { get; set; } = 0.18f;

    public event Action Dashed;

    public bool IsDashing => _dashTimer > 0f;

    private int _airDashesUsed;
    private float _dashCooldown;
    private float _dashTimer;
    private Vector3 _dashDir;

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
            _dashTimer = ScaleDuration(DashBaseDuration);
            _dashPace = DashSpeed;
            _dashCooldown = row.DashCooldown;
            if (!onFloor) _airDashesUsed++;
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
            result.Velocity.X = _dashDir.X * _dashPace;
            result.Velocity.Z = _dashDir.Z * _dashPace;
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
