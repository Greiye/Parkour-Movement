using Godot;

namespace ParkourMovement;

// Input forgiveness: a jump pressed just after running off an edge still counts, and one pressed (or a slide) just before
// landing happens on landing. It covers every move that starts with that button on the ground, not only the plain jump.
public partial class ParkourMotor
{
    [ExportGroup("Input forgiveness")]
    [Export] public float LateJumpTime { get; set; } = 0.12f;       // seconds after leaving an edge; 0 = off
    [Export] public float EarlyPressTime { get; set; } = 0.15f;     // seconds before landing; 0 = off

    private float _airAge = 1f, _jumpAge = 1f, _slideAge = 1f;
    private bool _lateJump, _heldJump, _heldSlide;

    // The press itself, or an early one that is only now of use
    private bool JumpPressed => _peeking || _heldJump || Input.IsActionJustPressed(JumpAction);
    private bool SlidePressed => _heldSlide || Input.IsActionJustPressed(SlideAction);

    private bool InMove => IsRagdolling || IsFallen || IsStumbling || IsHolding || IsLimbClimbing || IsOnLedge || IsMantling || IsVaulting || IsSteppingUp || IsSliding || IsRolling || IsFlipping || IsHandstanding
        || IsWallRunning || IsWallClimbing || IsWallJumping || IsCrouching || IsCatLeaping || IsTicTac || IsCornerSwinging || IsSqueezing || IsPrecisionJumping || IsPrecisionLanding || IsLunging;

    private bool ReadPresses(float dt, Vector3 velocity)
    {
        bool onFloor = Body.IsOnFloor(), busy = InMove, jump = Input.IsActionJustPressed(JumpAction);
        _airAge = onFloor ? 0f : _airAge + dt;
        _jumpAge += dt;
        _slideAge += dt;
        // Leaving the ground upward was a jump, and that isn't given twice
        _lateJump = jump && !onFloor && !busy && _airAge <= LateJumpTime && velocity.Y < 0.5f;
        bool landed = onFloor && !_wasOnFloor && !busy;
        _heldJump = landed && _jumpAge <= EarlyPressTime;
        _heldSlide = landed && _slideAge <= EarlyPressTime;
        if (landed) _jumpAge = _slideAge = 1f;
        return busy;
    }

    // A press that did something in the air is spent
    private void KeepPresses(bool wasBusy, ref StepResult result)
    {
        bool free = !Body.IsOnFloor() && !_lateJump && !wasBusy && !InMove && !result.JumpConsumed && !result.TookOver;
        if (Input.IsActionJustPressed(JumpAction)) _jumpAge = free ? 0f : 1f;
        if (Input.IsActionJustPressed(SlideAction)) _slideAge = free ? 0f : 1f;
        result.Jump = JumpPressed && !result.JumpConsumed && !result.TookOver && (Body.IsOnFloor() || _lateJump);
        if (result.Jump || result.JumpConsumed) _airAge = 1f;
        _heldJump = _heldSlide = _lateJump = false;
    }
}
