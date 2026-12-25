using System;
using Godot;

namespace ParkourClasses;

// Called shots. With a target locked, a small push of the right stick, or a small movement of the mouse, goes from the part aimed at
// to the next one that way: up from the torso is the head, aside an arm, down a leg. It stays there until moved again, so the thumb is
// free for the buttons. A full push aside still changes target. With no lock, where you look decides.
public partial class ClassController
{
    [Export] public bool CalledShots { get; set; } = true;
    [Export] public float CallPixels { get; set; } = 40f;       // of mouse movement for one step

    private const float CallPush = 0.12f, CallRest = 0.05f, CallDwell = 0.07f;     // of the stick, past its dead zone; seconds
    public event Action<BodyZone> PartCalled;

    private BodyZone? _called, _calledBefore;       // before the push now going on
    private Combatant _calledOn;
    private Vector2 _nudge;
    private float _pushing;
    private bool _pushed;

    // The look belongs to the part aimed at, not the camera
    public bool Calling => CalledShots && FacesTarget && KitHasButtons && !Steering && Pad == null && !Kit.ClaimsFlick;
    // Shooting on in a slide, a dive or a wall run, the lock and the part last too, while the look is the camera's again
    private bool Locked => FacesTarget || (!KitHasButtons && TriggersLive && Kit is { TriggersInMotion: true } && IsInstanceValid(Target) && Target.HeldBy != Self);
    public BodyZone? Called => CalledShots && Locked && Target == _calledOn ? _called : null;      // null until one is picked

    // Which part an attack goes for just now. A right hand reaches their left side
    public BodyZone ZoneFor(bool shot, bool left = false)
    {
        if (Called is { } zone) return zone;
        if (shot) return IsInstanceValid(Target) ? BodyZone.Torso : UnderCrosshair() is { } foe ? InView(foe, out _) : BodyZone.Torso;
        if (Calling) return BodyZone.Torso;     // the view is held on them, so its tilt says nothing
        return GrapplerKit.PartAt(AimPitch) switch
        {
            BodyPart.Head => BodyZone.Head,
            BodyPart.Wrists => left ? BodyZone.RightArm : BodyZone.LeftArm,
            BodyPart.Ankles => left ? BodyZone.RightLeg : BodyZone.LeftLeg,
            _ => BodyZone.Torso,
        };
    }

    // The same for a grab. Where the camera looks decides, when nothing is picked
    public BodyPart AimedPart => Called switch
    {
        null => GrapplerKit.PartAt(AimPitch), BodyZone.Head => BodyPart.Head, BodyZone.Torso => BodyPart.Torso, BodyZone.LeftArm or BodyZone.RightArm => BodyPart.Wrists, _ => BodyPart.Ankles,
    };

    // Who and where the next attack would go for, or null with nobody there. What PartGlow lights
    public (Combatant Foe, BodyZone Zone)? AimedAt
    {
        get
        {
            if (!CalledShots || Kit == null || !(FacesView || Locked) || Steering || (IsInstanceValid(Target) && !Locked)) return null;
            var foe = IsInstanceValid(Target) ? Target : Kit.Aims ? UnderCrosshair() : Near(1.6f);
            return foe is { IsAlive: true } ? (foe, ZoneFor(Kit.Aims, Striker.Current?.Left ?? false)) : null;
        }
    }

    // The part of them nearest the crosshair
    private BodyZone InView(Combatant foe, out float off)
    {
        var (eye, look) = View;
        (BodyZone best, off) = (BodyZone.Torso, float.MaxValue);
        foreach (var zone in Wounds.All) if (look.AngleTo(foe.PointOn(zone) - eye) is var angle && angle < off) (best, off) = (zone, angle);
        return best;
    }

    // Mouse movement, for the host to send here while Calling instead of turning the camera
    public void CallBy(Vector2 pixels)
    {
        _nudge += new Vector2(pixels.X, -pixels.Y);
        if (_nudge.Length() < CallPixels) return;
        Call(_nudge);
        _nudge = Vector2.Zero;
    }

    private void TickCalls(float dt)
    {
        Sword.Called = Called is { } part ? (CutFor(part), part) : null;
        _nudge *= Mathf.Exp(-5f * dt);
        if (Target != _calledOn) (_calledOn, _called, _nudge, _pushed) = (Target, null, Vector2.Zero, true);     // the push that changed target picks nothing
        if (!Calling || !InputMap.HasAction(LookUpAction) || !InputMap.HasAction(LookLeftAction)) { _pushed = true; return; }
        Vector2 stick = Input.GetVector(LookLeftAction, LookRightAction, LookDownAction, LookUpAction);
        if (stick.Length() < CallRest) (_pushed, _pushing, _calledBefore) = (false, 0f, _called);
        if (_pushed || stick.Length() < CallPush || (_pushing += dt) < CallDwell) return;
        _pushed = true;
        Call(stick);
    }

    // Where a cut at that part starts: over the head, low for a leg, straight in for the torso, and from an arm's own side
    private Vector2 CutFor(BodyZone part)
    {
        if (part is BodyZone.Head) return Vector2.Down;     // (0, 1), which is up for a blade
        if (part is BodyZone.Torso) return Vector2.Zero;
        float side = (Target.PointOn(part) - Target.Body.GlobalPosition).Dot(Aim.Cross(Vector3.Up)) >= 0f ? 1f : -1f;
        return part is BodyZone.LeftArm or BodyZone.RightArm ? new(side, 0f) : new(side * 0.4f, -0.9f);
    }

    // One step that way, as they are seen: right is the player's right, whichever way they face
    public void Call(Vector2 way)
    {
        if (!Calling || way == Vector2.Zero) return;
        BodyZone from = ZoneFor(Kit.Aims), next = from;
        Vector3 right = Aim.Cross(Vector3.Up);
        bool turned = (Target.PointOn(BodyZone.LeftArm) - Target.PointOn(BodyZone.RightArm)).Dot(right) > 0f;       // their left is on our right
        BodyZone Arm(float side) => side > 0f == turned ? BodyZone.LeftArm : BodyZone.RightArm;
        BodyZone Leg(float side) => side > 0f == turned ? BodyZone.LeftLeg : BodyZone.RightLeg;
        bool isArm = from is BodyZone.LeftArm or BodyZone.RightArm, isLeg = from is BodyZone.LeftLeg or BodyZone.RightLeg;
        if (Mathf.Abs(way.Y) > Mathf.Abs(way.X) * 0.8f)
        {
            if (way.Y > 0f) next = isLeg ? BodyZone.Torso : BodyZone.Head;
            else if (from == BodyZone.Head) next = BodyZone.Torso;
            else if (isArm) next = from == BodyZone.LeftArm ? BodyZone.LeftLeg : BodyZone.RightLeg;
            else if (!isLeg) next = Leg(way.X >= 0f ? 1f : -1f);
        }
        else if (isLeg) next = Leg(way.X);
        else next = isArm && from != Arm(way.X) ? BodyZone.Torso : Arm(way.X);
        (_calledOn, _called) = (Target, next);
        if (next != from) PartCalled?.Invoke(next);
    }

    // How the upper body leans: the class's own, in behind a called blow, and down after one that goes for the legs
    public BodyLean Lean
    {
        get
        {
            var own = (Kit?.Lean ?? default) + AvoidLean;
            if (Striker.Current is not { Whole: false, Both: false, On: null } strike || strike is not ({ Clip: null } or { Aimed: true, Lands: > 0f })) return own;
            bool low = ZoneFor(false, strike.Left) is BodyZone.LeftLeg or BodyZone.RightLeg;
            if (!low && (Called == null || BlowPoint(strike) == null)) return own;
            float time = Striker.Progress * (strike.WindUp + strike.Recover);
            return own + (low ? new BodyLean(0f, 0.6f, 0f, 0.24f) : new BodyLean(0f, 0.32f, strike.Left ? 0.35f : -0.35f, 0.03f)) * (Mathf.SmoothStep(0f, Mathf.Max(strike.WindUp, 0.05f), time) * (1f - Mathf.SmoothStep(strike.WindUp + strike.Recover * 0.3f, strike.WindUp + strike.Recover, time)));
        }
    }

    // Where a blow with that hand is going, or null with nobody near enough
    public Vector3? BlowPoint(Strike strike)
    {
        var foe = IsInstanceValid(Target) ? Target : Near(strike.Range + 0.5f);
        if (foe == null || foe.HeldBy == Self || foe.Body.GlobalPosition.DistanceTo(Self.Body.GlobalPosition) > strike.Range + 1.2f) return null;
        return foe.PointOn(ZoneFor(false, strike.Left));
    }

    private Combatant Near(float range)
    {
        foreach (var foe in Foes(range)) if (Self.Facing.Dot((foe.Body.GlobalPosition - Self.Body.GlobalPosition).Normalized()) > 0.5f) return foe;
        return null;
    }
}
