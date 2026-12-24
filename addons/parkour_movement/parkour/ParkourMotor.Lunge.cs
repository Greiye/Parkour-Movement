using System;
using Godot;

namespace ParkourMovement;

// Keeping the dash held turns it into a long, low lunge. Still held at the end, it goes into a roll.
// Holding slide ends the lunge, or any roll, lying prone.
public partial class ParkourMotor
{
    [ExportGroup("Lunge")]
    [Export] public float LungeSpeed { get; set; } = 8f;            // at the start; eases down to a run
    [Export] public float LungeBaseDuration { get; set; } = 0.45f;

    public event Action Lunged;
    public event Action LungeEnded;

    public bool IsLunging { get; private set; }
    public float LungeProgress => IsLunging ? Mathf.Clamp(1f - _lungeTimer / ScaleDuration(LungeBaseDuration), 0f, 1f) : 0f;

    private float _lungeTimer, _lungeSpeed;
    private Vector3 _lungeDir;

    private bool DashHeld => Input.IsActionPressed(DashAction);

    private void TryStartLunge()
    {
        if (!DashHeld || Beyond(Maneuver.Dash) || !Fits(Body.GlobalPosition)) return;
        IsLunging = true;
        _lungeDir = _dashDir;
        _lungeTimer = ScaleDuration(LungeBaseDuration);
        _lungeSpeed = Mathf.Clamp(Flat(Body.Velocity).Length(), 5.5f, LungeSpeed); // on from the dash
        Lunged?.Invoke();
    }

    // Returns true while the lunge, or what it turned into, controls the velocity.
    private bool StepLunge(float dt, bool onFloor, ref StepResult result)
    {
        _lungeTimer -= dt;
        bool blocked = Body.IsOnWall() && _lungeDir.Dot(Body.GetWallNormal()) < -0.7f;
        if (onFloor && blocked && CrashInto(_lungeDir * _lungeSpeed, ScaleGroundSpeed(CrashSpeed), 0.9f, ref result)) return true;
        if (!onFloor || blocked || JumpPressed) { EndLunge(); return false; }

        float speed = Mathf.Lerp(_lungeSpeed, 5.5f, LungeProgress) * Row.MoveSpeed;
        result.Velocity = new Vector3(_lungeDir.X * speed, result.Velocity.Y, _lungeDir.Z * speed);
        result.JumpConsumed = true;
        if (_lungeTimer > 0f) return true;

        EndLunge();
        if (Input.IsActionPressed(SlideAction)) StartCrouch(true, ref result);
        else if (DashHeld && Row.Has(Maneuver.Roll)) StartRoll(_lungeDir, FaceView ? Flat(-Body.GlobalBasis.Z).Normalized() : _lungeDir, speed, Row);
        else StumbleIfDue(result.Velocity);
        return true;
    }

    private void EndLunge()
    {
        if (!IsLunging) return;
        IsLunging = false;
        LungeEnded?.Invoke();
    }
}
