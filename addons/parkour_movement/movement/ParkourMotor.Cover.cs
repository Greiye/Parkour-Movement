using System;
using Godot;

namespace ParkourMovement;

// Taking cover by itself: with a weapon that shoots or is thrown in hand, standing still at a wall leans on it, and at low
// cover crouches behind it. Aiming stands up from low cover to look over it. Walking away ends it; crouch, jump or dash by
// hand switches it off until the next wall. The host says when it applies, as the motor knows nothing about weapons.
public partial class ParkourMotor
{
    [ExportGroup("Cover")]
    [Export] public bool AutoCover { get; set; } = true;
    [Export] public float CoverReach { get; set; } = 0.62f;         // body to wall
    [Export] public float CoverDelay { get; set; } = 0.2f;          // seconds nearly still at it
    [Export] public float LowCoverMin { get; set; } = 0.5f;
    [Export] public float LowCoverMax { get; set; } = 1.25f;

    public event Action CoverTaken;
    public event Action CoverLeft;

    public bool CoverReady { get; set; }                            // set by the host: something to shoot or throw is in hand
    public bool CoverAiming { get; set; }                           // set by the host: rises over low cover

    public bool IsTakingCover { get; private set; }
    public bool IsLowCover { get; private set; }                    // else a wall, to lean on
    public Vector3 CoverNormal { get; private set; }
    public Vector3 CoverPoint { get; private set; }

    private bool _coverOff, _coverCrouch;
    private float _coverTime, _coverLost;

    private void UpdateCover(float dt, bool onFloor, Vector3 wishDir, Vector3 velocity)
    {
        Vector3 wish = Flat(wishDir);
        bool ready = AutoCover && CoverReady && onFloor && !IsProne && !IsRising && !IsSliding && !IsDashing && !IsRolling && !IsFlipping && !IsBalancing && !IsBracing && !IsStumbling;
        if (IsTakingCover)
        {
            bool jump = JumpPressed, byHand = jump || Input.IsActionJustPressed(SlideAction) || Input.IsActionJustPressed(DashAction) || PronePressed();
            bool there = FindCover(-CoverNormal, CoverReach + 0.25f, out Vector3 point, out Vector3 normal, out bool low) && low == IsLowCover;
            if (there) (CoverPoint, CoverNormal) = (point, normal);
            _coverLost = there ? 0f : _coverLost + dt;
            bool leaving = wish.Length() > 0.3f && wish.Normalized().Dot(CoverNormal) > 0.4f;
            if (byHand || !ready || leaving || _coverLost > 0.15f || (!IsLowCover && Flat(velocity).Length() > 1.5f))
            {
                _coverOff = byHand;
                EndCover(!byHand || jump); // the crouch key itself does the standing up
                return;
            }
            if (!IsLowCover) return;
            if (CoverAiming && _coverCrouch && Fits(Body.GlobalPosition)) { EndCrouch(); _coverCrouch = false; }
            else if (!CoverAiming && !IsCrouching) HideBehind();
            return;
        }
        if (!ready || IsCrouching || Flat(velocity).Length() > 1.2f || !LookForCover(wish, out Vector3 at, out Vector3 face, out bool isLow))
        {
            _coverTime = 0f;
            if (!CoverReady || Flat(velocity).Length() > 1.2f) _coverOff = false;
            return;
        }
        if (_coverOff || (_coverTime += dt) < CoverDelay || (isLow && CoverAiming)) return;
        (IsTakingCover, IsLowCover, CoverPoint, CoverNormal, _coverLost, _coverTime) = (true, isLow, at, face, 0f, 0f);
        if (isLow) HideBehind();
        CoverTaken?.Invoke();
    }

    private void HideBehind()
    {
        var unused = new StepResult();
        StartCrouch(false, ref unused);
        _proneHold = -1f;
        _coverCrouch = true;
    }

    private void EndCover(bool stand)
    {
        if (!IsTakingCover) return;
        IsTakingCover = false;
        if (stand && _coverCrouch && IsCrouching && !IsProne && Fits(Body.GlobalPosition)) EndCrouch();
        _coverCrouch = false;
        CoverLeft?.Invoke();
    }

    // The way they push first, then ahead, behind and to the sides
    private bool LookForCover(Vector3 wish, out Vector3 point, out Vector3 normal, out bool low)
    {
        if (wish.LengthSquared() > 0.05f && FindCover(wish.Normalized(), CoverReach, out point, out normal, out low)) return true;
        Vector3 ahead = Flat(-Body.GlobalBasis.Z).Normalized(), side = Vector3.Up.Cross(ahead);
        return FindCover(ahead, CoverReach, out point, out normal, out low) || FindCover(-ahead, CoverReach, out point, out normal, out low)
            || FindCover(side, CoverReach, out point, out normal, out low) || FindCover(-side, CoverReach, out point, out normal, out low);
    }

    // A wall to lean on, or something between knee and chest height, as wide as the body
    private bool FindCover(Vector3 dir, float reach, out Vector3 point, out Vector3 normal, out bool low)
    {
        low = false;
        Vector3 feet = Body.GlobalPosition, across = Vector3.Up.Cross(dir) * 0.22f, knee = feet + Vector3.Up * 0.4f;
        if (!Cast(knee, knee + dir * reach, out point, out normal, out _) || Mathf.Abs(normal.Y) > 0.2f) return false;
        if (dir.Dot(normal) > -0.6f || !Hit(knee + across, dir, reach + 0.2f, out _) || !Hit(knee - across, dir, reach + 0.2f, out _)) return false;
        normal = Flat(normal).Normalized();
        if (TallWall(dir, reach + 0.1f, out _, out _)) return true;
        Vector3 over = point - normal * 0.08f;
        low = Cast(over with { Y = feet.Y + LowCoverMax + 0.05f }, over with { Y = feet.Y + LowCoverMin }, out _, out Vector3 up, out _) && up.Y > 0.7f
            && !Hit(feet + Vector3.Up * (LowCoverMax + 0.1f), dir, reach + 0.3f, out _);
        return low;
    }
}
