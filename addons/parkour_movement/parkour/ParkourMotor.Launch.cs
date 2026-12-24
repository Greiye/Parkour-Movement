using System;
using Godot;

namespace ParkourMovement;

// Leaving a move halfway for something the motor knows nothing of, such as a kick thrown out of a wall run.
public partial class ParkourMotor
{
    private Vector3? _launch;
    private float _launchHold;

    // Lets go of whatever the body is doing, at the next step, and leaves with this velocity. The direction is held that many seconds.
    // False where there is no room to get up from a slide.
    public bool Launch(Vector3 velocity, float hold = 0f)
    {
        if (IsRagdolling || IsFallen || (IsSliding && !CanStand())) return false;
        (_launch, _launchHold) = (velocity, hold);
        return true;
    }

    // Throws the body flat through the air, on its front or its back, to come down lying. A gun can be aimed all the way.
    public bool Dive(Vector3 velocity, bool onBack = false)
    {
        if (!Launch(velocity)) return false;
        (_dive, _diveOnBack) = (true, onBack);
        return true;
    }

    public event Action Dived;
    public event Action DiveLanded;
    public bool IsDiving => _diving && IsCrouching;

    [Export] public float LongestDive { get; set; } = 1.4f;     // seconds in the air before giving up on lying flat

    private bool _dive, _diveOnBack, _diving;
    private float _diveTime;

    private void StartDive(ref StepResult result)
    {
        _dive = false;
        StartCrouch(true, ref result);
        (_diving, _diveTime, IsSupine) = (true, 0f, _diveOnBack);
        Dived?.Invoke();
    }

    // Returns true while still in the air
    private bool StepDive(float dt, bool onFloor, ref StepResult result)
    {
        _diveTime += dt;
        if (onFloor && _diveTime > 0.1f)
        {
            _diving = false;
            _crouchLimit = Flat(result.Velocity).Length();     // skids to a stop
            DiveLanded?.Invoke();
            return false;
        }
        if (_diveTime > LongestDive) { _diving = false; EndCrouch(); return true; }
        if (!Body.IsOnWall()) result.Velocity = new Vector3(_jumpVelocity.X, result.Velocity.Y, _jumpVelocity.Z);
        return true;
    }

    private bool StepLaunch(ref StepResult result)
    {
        if (_launch is not { } velocity) return false;
        _launch = null;
        EndSlide();
        EndWallRun();
        EndWallClimb();
        EndVault();
        ReleaseLedge();
        ReleaseZip();
        ReleasePipe();
        ReleaseBar();
        ReleasePole();
        _lastFallSpeed = 0f;
        _jumpVelocity = Flat(velocity);
        _jumpLock = _launchHold;
        result.Velocity = velocity;
        result.JumpConsumed = true;
        if (_dive) StartDive(ref result);
        return true;
    }
}
