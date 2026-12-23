using System;
using Godot;

namespace ParkourMovement;

// Sliding, and slide-hops that keep its speed.
public partial class ParkourMotor
{
    [ExportGroup("Slide")]
    [Export] public CollisionShape3D Collider { get; set; }     // capsule to lower while sliding; optional
    [Export] public float SlideSpeed { get; set; } = 9f;
    [Export] public float SlideMinSpeed { get; set; } = 3f;     // speed needed to start
    [Export] public float SlideHeight { get; set; } = 0.9f;
    [Export] public float SlideHopGain { get; set; } = 1.06f;       // speed gained by each slide chained onto a hop
    [Export] public float SlideHopMaxSpeed { get; set; } = 11.5f;

    public event Action SlideHopped;
    private float _hopSpeed, _hopGround, _slideBuffer;

    public event Action SlideStarted;
    public event Action SlideEnded;

    public bool IsSliding { get; private set; }

    private float _slideTimer;
    private Vector3 _slideDir;
    private float _slideStartSpeed;

    private bool TryStartSlide(AgilityRow row, ref StepResult result)
    {
        if (!row.Has(Maneuver.Slide) || !(Input.IsActionJustPressed(SlideAction) || (_hopSpeed > 0f && _slideBuffer > 0f))) return false;
        Vector3 flat = new Vector3(result.Velocity.X, 0f, result.Velocity.Z);
        if (flat.Length() < SlideMinSpeed) return false;

        IsSliding = true;
        _dashTimer = 0f;
        _slideTimer = 0f;
        _slideDir = flat.Normalized();
        _slideStartSpeed = Mathf.Max(flat.Length(), SlideSpeed * row.MoveSpeed);
        if (_hopSpeed > 0f) _slideStartSpeed = Mathf.Max(_slideStartSpeed, Mathf.Min(_hopSpeed * SlideHopGain, SlideHopMaxSpeed));
        _hopSpeed = _slideBuffer = 0f;
        LowerCollider(SlideHeight);
        SlideStarted?.Invoke();
        result.Velocity = new Vector3(_slideDir.X * _slideStartSpeed, result.Velocity.Y, _slideDir.Z * _slideStartSpeed);
        return true;
    }

    // Returns true while the slide still controls the velocity.
    private bool StepSlide(float dt, bool onFloor, AgilityRow row, ref StepResult result)
    {
        _slideTimer += dt;
        bool canStand = CanStand();
        bool jump = Input.IsActionJustPressed(JumpAction);
        if (canStand && jump && onFloor && !Beyond(Maneuver.Slide))
        {
            // Slide-hop: the jump keeps the speed, and sliding again as you land builds on it
            float now = Mathf.Lerp(_slideStartSpeed, _slideStartSpeed * 0.5f, Mathf.Pow(Mathf.Clamp(_slideTimer / Mathf.Max(row.SlideTime, 0.01f), 0f, 1f), 2f));
            EndSlide();
            _hopSpeed = now;
            result.Velocity = _slideDir * now + Vector3.Up * result.Velocity.Y;
            SlideHopped?.Invoke();
            return false;
        }
        if (canStand && (jump || !onFloor || _slideTimer >= row.SlideTime))
        {
            EndSlide();
            if (Beyond(Maneuver.Slide) && !jump && onFloor)
            {
                Fail(Maneuver.Slide, FarBeyond(Maneuver.Slide), result.Velocity, Vector3.Up.Cross(_slideDir) * 2f, ref result);
                StumbleIfDue(result.Velocity);
                return IsRagdolling || IsFallen;
            }
            return false; // the host handles the jump
        }

        // Slow to half speed over the slide; under a low ceiling, keep that speed until there is headroom
        float t = Mathf.Clamp(_slideTimer / Mathf.Max(row.SlideTime, 0.01f), 0f, 1f);
        float speed = Mathf.Lerp(_slideStartSpeed, _slideStartSpeed * 0.5f, t * t);

        // Blocked by a wall: turn back rather than being stuck under a low ceiling
        if (Body.IsOnWall() && _slideDir.Dot(Body.GetWallNormal()) < -0.7f)
        {
            if (canStand) { EndSlide(); return false; }
            _slideDir = -_slideDir;
        }

        result.Velocity = new Vector3(_slideDir.X * speed, result.Velocity.Y, _slideDir.Z * speed);
        result.JumpConsumed = jump;
        return true;
    }

    // After a slide-hop the air steers but doesn't slow; the speed is lost soon after touching down.
    private void KeepHop(float dt, bool onFloor, ref StepResult result)
    {
        if (_slideBuffer > 0f) _slideBuffer -= dt;
        if (_hopSpeed <= 0f) return;
        if (Input.IsActionJustPressed(SlideAction)) _slideBuffer = 0.2f;
        _hopGround = onFloor ? _hopGround + dt : 0f;
        if (_hopGround > 0.15f || IsWallRunning || IsWallJumping || IsFlipping || IsDashing) { _hopSpeed = 0f; return; }
        Vector3 flat = Flat(result.Velocity);
        if (flat.Length() < 1f || Body.IsOnWall()) { _hopSpeed = 0f; return; }
        flat = flat.Normalized() * _hopSpeed;
        result.Velocity = new Vector3(flat.X, result.Velocity.Y, flat.Z);
    }

    private void EndSlide()
    {
        if (!IsSliding) return;
        IsSliding = false;
        RestoreCollider();
        SlideEnded?.Invoke();
    }
}
