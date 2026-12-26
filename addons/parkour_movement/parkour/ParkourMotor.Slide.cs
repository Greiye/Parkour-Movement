using System;
using Godot;

namespace ParkourMovement;

// Sliding, and slide-hops that keep its speed. It takes a real run to start one, and it ends lying on the back, feet still first.
public partial class ParkourMotor
{
    [ExportGroup("Slide")]
    [Export] public CollisionShape3D Collider { get; set; }     // capsule to lower while sliding; optional
    [Export] public float SlideMinSpeed { get; set; } = 4.3f;   // speed needed to start, before agility
    [Export] public float SlideRunUp { get; set; } = 0.2f;      // seconds at that speed first
    [Export] public float SlideGain { get; set; } = 1.15f;      // dropping into it adds this much to the run
    [Export] public bool SlideEndsProne { get; set; } = true;
    [Export] public float SlidePlantSpeed { get; set; } = 3f;    // into a wall this fast, the feet take it
    [Export] public float SlidePlantTime { get; set; } = 0.35f;
    [Export] public float SlideHeight { get; set; } = 0.9f;
    [Export] public float SlideHopGain { get; set; } = 1.06f;       // speed gained by each slide chained onto a hop
    [Export] public float SlideHopMaxSpeed { get; set; } = 11.5f;

    public event Action SlideHopped;
    private float _hopSpeed, _hopGround, _slideBuffer;

    public event Action SlideStarted;
    public event Action SlideEnded;

    public event Action SlidePlanted;       // feet first against a wall
    public bool IsSliding { get; private set; }
    public bool IsPlanted => _planted > 0f;
    private float _planted;

    private float _slideTimer, _runUp;
    private Vector3 _slideDir;
    private float _slideStartSpeed;

    private bool TryStartSlide(AgilityRow row, ref StepResult result)
    {
        if (!row.Has(Maneuver.Slide) || !(SlidePressed || (_hopSpeed > 0f && _slideBuffer > 0f))) return false;
        Vector3 flat = new Vector3(result.Velocity.X, 0f, result.Velocity.Z);
        if (_hopSpeed <= 0f && (_runUp < SlideRunUp || flat.Length() < ScaleGroundSpeed(SlideMinSpeed))) return false;

        IsSliding = true;
        _dashTimer = 0f;
        _slideTimer = 0f;
        _slideDir = flat.Normalized();
        float gained = _hopSpeed > 0f ? _hopSpeed * SlideHopGain : flat.Length() * SlideGain;
        _slideStartSpeed = Mathf.Max(flat.Length(), Mathf.Min(gained, SlideHopMaxSpeed));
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
        bool jump = JumpPressed;
        if (_planted > 0f)
        {
            // The feet are on the wall and the knees give. Then up, or into a crouch where there is no room to stand
            result.Velocity = new Vector3(0f, result.Velocity.Y, 0f);
            result.JumpConsumed = true;
            if ((_planted -= dt) > 0f && onFloor) return true;
            EndSlide();
            if (!canStand && onFloor) { StartCrouch(false, ref result); return true; }
            return false;
        }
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
            if (SlideEndsProne && !jump && onFloor) { StartCrouch(true, ref result, true); return true; }
            return false; // the host handles the jump
        }

        // Slow to half speed over the slide; under a low ceiling, keep that speed until there is headroom
        float t = Mathf.Clamp(_slideTimer / Mathf.Max(row.SlideTime, 0.01f), 0f, 1f);
        float speed = Mathf.Lerp(_slideStartSpeed, _slideStartSpeed * 0.5f, t * t);

        // Blocked by a wall: turn back rather than being stuck under a low ceiling
        if (Body.IsOnWall() && _slideDir.Dot(Body.GetWallNormal()) < -0.7f)
        {
            if (onFloor && speed >= SlidePlantSpeed)
            {
                _planted = SlidePlantTime;
                SlidePlanted?.Invoke();
                result.Velocity = new Vector3(0f, result.Velocity.Y, 0f);
                result.JumpConsumed = true;
                return true;
            }
            if (canStand)
            {
                EndSlide();
                if (!SlideEndsProne || !onFloor) return false;
                StartCrouch(true, ref result, true);
                return true;
            }
            _slideDir = -_slideDir;
        }

        result.Velocity = new Vector3(_slideDir.X * speed, result.Velocity.Y, _slideDir.Z * speed);
        result.JumpConsumed = jump;
        return true;
    }

    // Seconds at a proper run; a jump doesn't interrupt it
    private void TrackRunUp(float dt, bool onFloor, Vector3 velocity)
    {
        if (onFloor) _runUp = Flat(velocity).Length() >= ScaleGroundSpeed(SlideMinSpeed) ? _runUp + dt : 0f;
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
        _planted = 0f;
        RestoreCollider();
        SlideEnded?.Invoke();
    }
}
