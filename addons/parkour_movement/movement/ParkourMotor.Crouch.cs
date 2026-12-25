using System;
using Godot;

namespace ParkourMovement;

// Crouching: the slide action at walking pace (or before slides are unlocked) toggles it.
// Prone: the prone action, or keeping slide held after crouching.
// Under something too low to crouch beneath, the character drops to a crawl, and gets back up after it.
public partial class ParkourMotor
{
    [ExportGroup("Crouch")]
    [Export] public float CrouchHeight { get; set; } = 1.05f;
    [Export] public float CrouchSpeed { get; set; } = 1.8f;
    [Export] public float CrawlHeight { get; set; } = 0.7f;     // can't be less than twice the capsule's radius
    [Export] public float CrawlSpeed { get; set; } = 1f;

    [Export] public StringName ProneAction { get; set; } = "prone";     // optional
    [Export] public float ProneHoldTime { get; set; } = 0.4f;           // seconds slide is held to go prone

    public event Action CrouchStarted;
    public event Action CrouchEnded;
    public event Action ProneStarted;

    public bool IsCrouching { get; private set; }               // also true while crawling
    public bool IsCrawling { get; private set; }

    public bool IsProne { get; private set; }                   // lying down by choice; IsCrawling is true too

    public event Action RolledOver;                             // onto the back, or onto the front again

    public bool IsSupine { get; private set; }                  // prone, but lying on the back; dash turns over
    [Export] public float SupineSpeed { get; set; } = 0.45f;    // pushing along on the back, as a share of crawling

    // Turns over between front and back, for a host with its own button for it
    public bool TryTurnOver()
    {
        if (!IsProne) return false;
        IsSupine = !IsSupine;
        RolledOver?.Invoke();
        return true;
    }

    [Export] public float RiseTime { get; set; } = 0.95f;        // seconds from lying down to standing, before agility

    public event Action<bool> Rising;                           // pushing up with the hands: true = off the front, false = off the back

    public bool IsRising => _riseTimer > 0f;
    public float RiseProgress => IsRising ? Mathf.Clamp(1f - _riseTimer / ScaleDuration(RiseTime), 0f, 1f) : 0f;

    public bool MustCrawl { get; set; }                          // can't stand: goes prone and stays there

    private float _riseTimer;

    private void Rise()
    {
        bool front = !IsSupine;
        EndCrouch();
        _riseTimer = ScaleDuration(RiseTime);
        Rising?.Invoke(front);
    }

    // Returns true while getting to the feet. The last of it can be the first step of a run.
    private bool StepRise(float dt, bool onFloor, Vector3 wishDir, ref StepResult result)
    {
        _riseTimer -= dt;
        if (!onFloor || (RiseProgress > 0.8f && Flat(wishDir).LengthSquared() > 0.01f)) _riseTimer = 0f;
        if (!IsRising) return false;
        Vector3 v = Flat(result.Velocity).LimitLength(0.4f);
        result.Velocity = new Vector3(v.X, result.Velocity.Y, v.Z);
        result.JumpConsumed = true;
        return true;
    }

    private float _crouchAir;
    private float _proneHold;       // seconds slide has been held since crouching, below 0 once let go
    private float _crouchLimit;     // speed, easing down after dropping from a run

    private bool TryStartCrouch(ref StepResult result)
    {
        bool prone = PronePressed();
        if (!prone && !MustCrawl && !Input.IsActionJustPressed(SlideAction)) return false;
        prone |= MustCrawl;
        StartCrouch(prone, ref result);
        return true;
    }

    // Keeps the speed it is entered with for a moment, sliding to a stop
    private void StartCrouch(bool prone, ref StepResult result, bool onBack = false)
    {
        EndBalance();
        _proneHold = 0f;
        _crouchLimit = Flat(result.Velocity).Length();
        IsCrouching = true;
        _crouchAir = 0f;
        LowerCollider(CrouchHeight);
        CrouchStarted?.Invoke();
        if (prone) GoProne(onBack);
        result.JumpConsumed = true;
    }

    private bool PronePressed() => InputMap.HasAction(ProneAction) && Input.IsActionJustPressed(ProneAction);

    private void GoProne(bool onBack = false)
    {
        (IsProne, IsSupine) = (true, onBack);
        _proneHold = -1f;
        if (!IsCrawling) SetCrawl(true);
        ProneStarted?.Invoke();
    }

    private void StepCrouch(float dt, bool onFloor, Vector3 wishDir, ref StepResult result)
    {
        result.JumpConsumed = true;
        if (IsDiving && StepDive(dt, onFloor, ref result)) return;
        _crouchAir = onFloor ? 0f : _crouchAir + dt;
        bool slide = Input.IsActionJustPressed(SlideAction), prone = PronePressed();
        bool stand = !MustCrawl && (JumpPressed || _crouchAir > 0.15f || (IsProne ? prone : slide));
        Vector3 feet = Body.GlobalPosition;
        if (stand && !slide && CanKipUp) { StartKipUp(ref result); return; }
        if (!IsProne && onFloor && Input.IsActionJustPressed(FlipAction) && AttemptRow().Has(Maneuver.Handstand) && StartHandstand(Flat(-Body.GlobalBasis.Z).Normalized(), ref result)) return;
        if (stand && Fits(feet)) { if (IsProne && onFloor) Rise(); else EndCrouch(); return; }
        if (IsProne && Input.IsActionJustPressed(DashAction)) TryTurnOver();
        if (IsProne) IsProne = MustCrawl || (!stand && !slide); // rises as far as there is room for
        else if (prone || MustCrawl) GoProne();
        else if (_proneHold >= 0f)
        {
            _proneHold = Input.IsActionPressed(SlideAction) ? _proneHold + dt : -1f;
            if (_proneHold >= ProneHoldTime) GoProne();
        }

        if (!IsProne) IsSupine = false;

        Vector3 ahead = feet + Flat(wishDir).LimitLength(1f) * 0.45f;
        bool crouchFits = Fits(feet, CrouchHeight) && Fits(ahead, CrouchHeight);
        if (!IsCrawling && !crouchFits && Fits(ahead, CrawlHeight)) SetCrawl(true);
        else if (IsCrawling && !IsProne && crouchFits) SetCrawl(false);

        float pace = ScaleGroundSpeed(IsSupine ? CrawlSpeed * SupineSpeed : IsCrawling ? CrawlSpeed : CrouchSpeed);
        _crouchLimit = _crouchLimit > pace ? Mathf.MoveToward(_crouchLimit, pace, 12f * dt) : pace;
        Vector3 v = Flat(result.Velocity).LimitLength(_crouchLimit);
        result.Velocity = new Vector3(v.X, result.Velocity.Y, v.Z);
    }

    private void SetCrawl(bool crawl)
    {
        IsCrawling = crawl;
        LowerCollider(crawl ? CrawlHeight : CrouchHeight);
    }

    private void EndCrouch()
    {
        if (!IsCrouching) return;
        IsCrouching = IsCrawling = IsProne = IsSupine = false;
        RestoreCollider();
        CrouchEnded?.Invoke();
    }
}
