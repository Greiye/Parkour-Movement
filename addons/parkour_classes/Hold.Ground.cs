using System;
using Godot;

namespace ParkourClasses;

// Who is where on the floor, from the worst place for the one on top to the best. Behind them comes from any of these
public enum GroundPosition { None, HalfGuard, SideControl, FullMount, BackControl }

// Fighting on top of someone who is down. They buck: from the good positions back to half guard, and from there out.
public partial class Hold
{
    public GroundPosition Ground { get; private set; }
    public bool Settled => _settle <= 0f;                   // in place, and able to hit
    public event Action<GroundPosition> Shifted;            // to a new position, by either of them

    private Vector3 _hips, _head, _faces;                   // where they lie
    private float _side = 1f, _rolled, _settle;

    public static string NameOf(GroundPosition place) => place switch { GroundPosition.HalfGuard => "Half guard", GroundPosition.SideControl => "Side control", GroundPosition.FullMount => "Full mount", GroundPosition.BackControl => "Back control", _ => "" };

    // Onto someone who is already on the floor. From the side it is side control, from the feet half guard
    public bool Mount(Combatant victim, bool back = false)
    {
        // Someone crawling is on their front, with their own position at the hips
        bool low = victim.Crawling && victim.Floored <= 0f && victim.Height < 1f, front = low || victim.FaceDown;
        Vector3 head = front ? victim.Facing : -victim.Facing, hips = victim.Body.GlobalPosition + head * (low ? 0f : FeetBehind);
        if (!Take(victim)) return false;
        Vector3 me = Fighter.Body.GlobalPosition - hips;
        bool feet = me.Dot(head) < 0f && Mathf.Abs(me.Dot(head.Cross(Vector3.Up))) < 0.6f;
        Settle(front ? GroundPosition.BackControl : feet ? GroundPosition.HalfGuard : GroundPosition.SideControl, hips, head);
        if (back && !front) Shift(GroundPosition.BackControl);      // and rolls them over
        return true;
    }

    private void Settle(GroundPosition place, Vector3 hips, Vector3 head)
    {
        (_hips, _head) = (hips with { Y = Fighter.Body.GlobalPosition.Y }, (head with { Y = 0f }).Normalized());
        (Move, Part, Behind, HeldFor, Follow) = (HoldMove.Front, BodyPart.Torso, false, 0f, false);
        _side = (Fighter.Body.GlobalPosition - _hips).Dot(_head.Cross(Vector3.Up)) < 0f ? -1f : 1f;
        _rolled = place == GroundPosition.BackControl ? 1f : 0f;
        Victim.HeldPose = Lying(_hips + Vector3.Up * LieHeight, _head, _rolled);
        Victim.HeldPoseWeight = 1f;
        Shift(place);
    }

    private void Shift(GroundPosition place)
    {
        (Ground, _settle, Locked) = (place, 0.45f, null);
        Shifted?.Invoke(place);
    }

    public bool CanAdvance => Ground is GroundPosition.HalfGuard or GroundPosition.SideControl;
    public bool CanTakeBack => Ground is GroundPosition.SideControl or GroundPosition.FullMount;

    // Past the legs to the side, and from there onto the chest
    public bool Advance()
    {
        if (!CanAdvance || !Settled) return false;
        Shift(Ground == GroundPosition.HalfGuard ? GroundPosition.SideControl : GroundPosition.FullMount);
        return true;
    }

    // Rolls them onto the front
    public bool TakeBack()
    {
        if (!CanTakeBack || !Settled) return false;
        Shift(GroundPosition.BackControl);
        return true;
    }

    // Up again, leaving them there
    public void StandUp()
    {
        var (victim, front) = (Victim, Ground == GroundPosition.BackControl);
        Release();
        (victim.Floored, victim.FaceDown) = (0.9f, front);
    }

    // Both up, still in the holder's arms: from behind if that is where they were
    public void PullUp()
    {
        Behind = Ground == GroundPosition.BackControl;
        (Ground, Part, HeldFor) = (GroundPosition.None, BodyPart.Torso, 0f);
    }

    // Bucked off a good position they only get half guard back. True when that used up the escape
    private bool Bucked()
    {
        if (Ground is GroundPosition.None or GroundPosition.HalfGuard) return false;
        Escape = EscapeAt * 0.35f;
        Shift(GroundPosition.HalfGuard);
        return true;
    }

    private void OnGround(float dt)
    {
        _settle = Mathf.Max(0f, _settle - dt);
        _rolled = Mathf.MoveToward(_rolled, Ground == GroundPosition.BackControl ? 1f : 0f, dt / 0.35f);
        Vector3 across = _head.Cross(Vector3.Up) * _side;
        (float along, float aside) = Ground switch { GroundPosition.HalfGuard => (-0.3f, 0f), GroundPosition.SideControl => (0.3f, 0.5f), _ => (0.1f, 0f) };
        if (Locked != null) (along, aside) = (Locked.Along, Locked.Aside);
        _faces = Locked?.Across ?? Ground == GroundPosition.SideControl ? -across : _head;
        Vector3 step = (_hips + _head * along + across * aside - Fighter.Body.GlobalPosition) with { Y = 0f };
        Fighter.Body.MoveAndCollide(step.LimitLength(4f * dt));

        // The harder they buck, the closer they are to getting out
        float buck = Mathf.Max(0f, Escape / EscapeAt - 0.4f) * Mathf.Abs(Mathf.Sin(HeldFor * 9f)) * 0.16f;
        Show(Lying(_hips + Vector3.Up * (LieHeight + buck), _head, _rolled), dt * 2f);
        Victim.Body.GlobalPosition = _hips - _head * FeetBehind + Vector3.Up * 0.02f;
        Victim.Body.Rotation = new Vector3(0f, Mathf.Atan2(_head.X, _head.Z) + (_rolled > 0.5f ? Mathf.Pi : 0f), 0f);
    }
}
