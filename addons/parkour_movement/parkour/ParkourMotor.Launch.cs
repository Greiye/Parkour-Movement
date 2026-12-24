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
        return true;
    }
}
