using System;
using Godot;

namespace ParkourMovement;

// Crouching: the slide action at walking pace (or before slides are unlocked) toggles it.
// Under something too low to crouch beneath, the character drops to a crawl, and gets back up after it.
public partial class ParkourMotor
{
    [ExportGroup("Crouch")]
    [Export] public float CrouchHeight { get; set; } = 1.05f;
    [Export] public float CrouchSpeed { get; set; } = 1.8f;
    [Export] public float CrawlHeight { get; set; } = 0.7f;     // can't be less than twice the capsule's radius
    [Export] public float CrawlSpeed { get; set; } = 1f;

    public event Action CrouchStarted;
    public event Action CrouchEnded;

    public bool IsCrouching { get; private set; }               // also true while crawling
    public bool IsCrawling { get; private set; }

    private float _crouchAir;

    private bool TryStartCrouch(ref StepResult result)
    {
        if (!Input.IsActionJustPressed(SlideAction)) return false;
        IsCrouching = true;
        _crouchAir = 0f;
        LowerCollider(CrouchHeight);
        CrouchStarted?.Invoke();
        result.JumpConsumed = true;
        return true;
    }

    private void StepCrouch(float dt, bool onFloor, Vector3 wishDir, ref StepResult result)
    {
        result.JumpConsumed = true;
        _crouchAir = onFloor ? 0f : _crouchAir + dt;
        bool rise = Input.IsActionJustPressed(SlideAction) || Input.IsActionJustPressed(JumpAction) || _crouchAir > 0.15f;
        Vector3 feet = Body.GlobalPosition;
        if (rise && Fits(feet)) { EndCrouch(); return; }

        Vector3 ahead = feet + Flat(wishDir).LimitLength(1f) * 0.45f;
        bool crouchFits = Fits(feet, CrouchHeight) && Fits(ahead, CrouchHeight);
        if (!IsCrawling && !crouchFits && Fits(ahead, CrawlHeight)) SetCrawl(true);
        else if (IsCrawling && crouchFits) SetCrawl(false);

        Vector3 v = Flat(result.Velocity).LimitLength(ScaleGroundSpeed(IsCrawling ? CrawlSpeed : CrouchSpeed));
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
        IsCrouching = IsCrawling = false;
        RestoreCollider();
        CrouchEnded?.Invoke();
    }
}
