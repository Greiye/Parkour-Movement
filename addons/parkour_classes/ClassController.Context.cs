using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Where someone is, or what has just happened, that opens up a move of its own
public enum Situation { SideAerial, Bar, Line, Ledge, Wall, Sliding, Parried, Dodged, Downed, Behind, AtWall }

// What the context button does just now. With a Foe it is an end to them, and holding the button spares them instead
public sealed record ContextMove(string Name, Action Do) { public Combatant Foe { get; init; } }

// LB, while there is something particular to do with it. Each class says what in ClassKit.ContextFor; finishing someone who has lost their
// balance and kicking furniture are everyone's. When there is nothing, the button is the class's own.
public partial class ClassController
{
    public const PadSlot ContextSlot = PadSlot.LB;
    [Export] public float HoldToSpare { get; set; } = 0.35f;        // seconds

    public ContextMove Context { get; private set; }                // for the player it is always up to date, for others only as they press
    public bool ContextTakes { get; private set; }                  // the press was the context's, and the class doesn't hear of it until it is let go
    public Combatant Broken => Context?.Foe;                        // who could be finished
    public event Action<Combatant> Finished, Spared;

    private const float AfterParry = 0.9f, AfterDodge = 0.8f, Patience = 0.6f, TimedGuard = 0.25f;
    private float _parried, _dodged, _guardFor, _waited, _holding;
    private Combatant _parriedFrom, _doomed;
    private ContextMove _wanted;
    private readonly List<(Situation Now, Combatant Foe)> _now = new();

    private void ReadyContext()
    {
        Self.Parried += hit => JustParried(hit.Source);
        // A guard that only just came up in time counts too
        Self.Struck += (hit, result, _) => { if (result == HitResult.Blocked && !hit.Ranged && _guardFor < TimedGuard) JustParried(hit.Source); };
        Sword.Met += (kind, mine, _) => { if (!mine && kind == BladeMeeting.Parry) JustParried(IsInstanceValid(Target) ? Target : Nearest(3f)); };
    }

    private void JustParried(Combatant from) { if (from != null) (_parried, _parriedFrom) = (AfterParry, from); }
    internal void JustDodged() => _dodged = AfterDodge;

    // Before the class hears its buttons
    private void TickContext(float dt)
    {
        (_parried, _dodged, _guardFor) = (Mathf.Max(0f, _parried - dt), Mathf.Max(0f, _dodged - dt), Self.Guarding ? _guardFor + dt : 0f);
        TickSmash();
        string button = PadLayout.ActionOf(ContextSlot);
        bool pressed = Pad == null ? Input.IsActionJustPressed(button) : Pad.IsPressed(ContextSlot), held = Pad == null ? Input.IsActionPressed(button) : Pad.IsHeld(ContextSlot);
        if (!held && !pressed) ContextTakes = false;
        Context = null;
        if (!InCombat || !Able || Limp || Kit.Performing || Kit.TakesOver(ContextSlot)) { (_doomed, _wanted) = (null, null); return; }
        if (_doomed != null) { Decide(dt, held); return; }
        if (_wanted != null)
        {
            if (CanAct || CanActMoving) { var move = _wanted; _wanted = null; move.Do(); return; }
            if ((_waited += dt) > Patience) _wanted = null;
        }
        // Nothing takes back a blow on its way
        if ((Pad != null && !pressed) || Striker is { IsBusy: true, HasLanded: false } || Sword.State is SwordState.WindUp or SwordState.Swing) return;
        Context = Offer();
        if (!pressed || Context == null) return;
        ContextTakes = true;
        Kit.Forget(ContextSlot);
        StayInCombat();
        if (Context.Foe != null) (_doomed, _holding) = (Context.Foe, 0f);
        else (_wanted, _waited) = (Context, 0f);
    }

    private ContextMove Offer()
    {
        if (KitHasButtons && OffBalance() is { } broken) return new($"{Ending(broken).Name}. Hold: spare", null) { Foe = broken };
        Look();
        foreach (var (now, foe) in _now) if (Kit.ContextFor(now, foe) is { } move) return move;
        if (KitHasButtons && Target != null && !Kit.UsesProps && FurnitureAhead() is { } prop) return new($"Kick {prop.Kind.Name}", () => KickFurniture(prop));
        return null;
    }

    // Every situation it is in, the most particular first
    private void Look()
    {
        _now.Clear();
        if (!Motor.FreeToAct && !Motor.IsDashing && !Motor.IsRolling)
        {
            if (Motor.IsFlipping && Motor.Flip is ParkourMovement.FlipKind.SideLeft or ParkourMovement.FlipKind.SideRight) _now.Add((Situation.SideAerial, null));
            else if (Motor.IsOnBar) _now.Add((Situation.Bar, null));
            else if (Motor.IsOnZip) _now.Add((Situation.Line, null));
            else if (Motor.IsOnLedge) _now.Add((Situation.Ledge, null));
            else if (Motor.IsWallRunning || Motor.IsWallClimbing) _now.Add((Situation.Wall, null));
            else if (Motor.IsSliding) _now.Add((Situation.Sliding, null));
            return;
        }
        if (_parried > 0f && IsInstanceValid(_parriedFrom) && _parriedFrom.IsAlive && Distance(_parriedFrom) < 2.6f) _now.Add((Situation.Parried, _parriedFrom));
        if (_dodged > 0f) _now.Add((Situation.Dodged, Closest(3f, 80f)));
        if (!Self.Body.IsOnFloor()) return;
        foreach (var foe in Foes(2.6f)) if (foe.Floored > 0.15f && foe.HeldBy == null && NearestOf(foe) is var part && Flat(part).Length() < 1.6f && (Turned(part) < 80f || Turned(Middle(foe)) < 80f)) { _now.Add((Situation.Downed, foe)); break; }
        foreach (var foe in Foes(1.7f)) if (foe.Floored <= 0f && foe.HeldBy == null && Turned(foe.Body.GlobalPosition) > 120f) { _now.Add((Situation.Behind, foe)); break; }
        if (Closest(1.9f, 50f) is { Floored: <= 0f } near && WallBehind(near, out _)) _now.Add((Situation.AtWall, near));
    }

    private Vector3 Flat(Vector3 place) => (place - Self.Body.GlobalPosition) with { Y = 0f };
    private float Turned(Vector3 place) => Flat(place) is var to && to.LengthSquared() > 0.0001f ? Mathf.RadToDeg(Self.Facing.AngleTo(to)) : 0f;
    private static Vector3 Middle(Combatant foe) => foe.Body.GlobalPosition + (foe.Floored <= 0f ? Vector3.Zero : foe.FaceDown ? foe.Facing : -foe.Facing) * 0.75f;       // of someone lying down

    private Vector3 NearestOf(Combatant foe)      // from the feet to the head of someone lying down
    {
        Vector3 feet = foe.Body.GlobalPosition, along = (Middle(foe) - feet) * 2f;
        return along == Vector3.Zero ? feet : feet + along * Mathf.Clamp((Self.Body.GlobalPosition - feet).Dot(along) / along.LengthSquared(), 0f, 1f);
    }

    private Combatant Closest(float range, float degrees)
    {
        Combatant best = null;
        foreach (var foe in Foes(range)) if (foe.HeldBy == null && Turned(foe.Body.GlobalPosition) < degrees && (best == null || Distance(foe) < Distance(best))) best = foe;
        return best;
    }

    // --- what is behind them, seen from here

    private bool WallBehind(Combatant foe, out Vector3 at)
    {
        Vector3 from = foe.Body.GlobalPosition + Vector3.Up * 1.35f, way = Flat(foe.Body.GlobalPosition).Normalized();
        return Area.Ray(Self, from, from + way * (1f + foe.Radius), out at, out var normal, out var what) && Mathf.Abs(normal.Y) < 0.5f && what is not (CharacterBody3D or Prop);
    }

    private bool DropBehind(Combatant foe)
    {
        const float deep = 2.2f;
        Vector3 way = Flat(foe.Body.GlobalPosition).Normalized(), high = foe.Body.GlobalPosition + Vector3.Up * 0.4f;
        if (Area.Ray(Self, high, high + way * 1.3f, out _, out _, out _)) return false;     // something to stop them
        for (float s = 0.5f; s < 1.35f; s += 0.2f) if (!Area.Ray(Self, high + way * s, high + way * s + Vector3.Down * (0.4f + deep), out _, out _, out _)) return true;
        return false;
    }

    // --- the end of someone who has lost their balance

    private Combatant OffBalance()
    {
        Combatant best = null;
        if (!Self.Body.IsOnFloor()) return null;
        foreach (var foe in Foes(2.4f))
            if (foe is { Staggered: > 0f, Yielded: <= 0f, HeldBy: null, Carried: false, IsPlayer: false } && (foe == Target || Turned(Middle(foe)) < 70f) && (best == null || foe == Target || (best != Target && Distance(foe) < Distance(best)))) best = foe;
        return best;
    }

    private void Decide(float dt, bool held)
    {
        var foe = _doomed;
        if (!IsInstanceValid(foe) || !foe.IsAlive || foe.HeldBy != null || Distance(foe) > 3f || !(CanAct || Striker.IsBusy)) { _doomed = null; return; }
        foe.StayStaggered(0.1f);       // it is up to them now
        Context = new("Hold: spare", null) { Foe = foe };
        if (held) { if ((_holding += dt) >= HoldToSpare) { _doomed = null; Spare(foe); } return; }
        _doomed = null;
        Striker.Cancel();       // it had landed
        Finish(foe);
    }

    // They give up, and are out of it
    public void Spare(Combatant foe)
    {
        (foe.Yielded, foe.Guarding) = (Combatant.Surrender, false);
        Recover(0.3f);
        Say("They give up");
        if (Target == foe) Target = Nearest(NextTargetRange);
        Spared?.Invoke(foe);
    }

    private (string Name, Strike Blow, float Push, Prop With) Ending(Combatant foe)
    {
        if (foe.Floored > 0f) return ("Finish them on the floor", Stomp, 0f, null);
        if (WallBehind(foe, out _)) return ("Head slam", HeadSlam, 7f, null);
        if (DropBehind(foe)) return ("Push off", PushOff, 11f, null);
        if (Smashable() is { } prop) return ($"Smash the {prop.Kind.Name}", Smash, 2f, prop);
        return ("Finish", Kit.FinishingBlow, 4f, null);
    }

    private static readonly Strike
        HeadSlam = new(2.4f, 7f, 10f, 0.26f, 0.5f) { Clip = "reach_in", On = [BodyZone.Head] },
        PushOff = new(2.4f, 7f, 6f, 0.24f, 0.45f) { Clip = "front_kick" },
        Smash = new(2.4f, 7f, 12f, 0.34f, 0.5f) { Both = true, On = [BodyZone.Head] };
    internal static readonly Strike Stomp = new(2.6f, 7f, 14f, 0.24f, 0.45f) { Clip = "stomp", Knockback = 0f, Poise = 10f };

    private void Finish(Combatant foe)
    {
        var (name, blow, push, prop) = Ending(foe);
        Vector3 way = Flat(foe.Body.GlobalPosition).Normalized();
        if (prop != null) { prop.PickUp(Self); (_smash, _smashFrom, _smashOn) = (prop, prop.GlobalPosition, foe); }
        Striker.Begin(blow with
        {
            Only = foe, Arc = 7f, Range = Mathf.Max(blow.Range, 2.6f), Unblockable = true, NeverKills = true, Knockback = 0f, Floor = 0f,
            OnHit = _ =>
            {
                Vector3 at = Area.Middle(foe);
                if (WallBehind(foe, out var wall) && blow == HeadSlam) { CombatFx.Burst(Self.Body.GetParent(), wall, CombatFx.Stone, 18, 3f, 0.08f, -way); Sound("slam", wall, 0f, 1.1f); }
                if (_smash == prop && prop != null) { _smash = null; prop.Shatter(way * 3f, at + Vector3.Up * 0.5f); }
                if (push > 0f) foe.Shove(way, push);
                foe.PassOut(new HitInfo { Source = Self, Direction = way, Damage = blow.Damage, Knockback = push });
                Finished?.Invoke(foe);
            },
        });
        foe.StayStaggered(Striker.Current.WindUp + 0.1f);
        Say(name);
    }

    // --- something light to hand, lifted over their head and brought down

    private Prop _smash;
    private Vector3 _smashFrom;
    private Combatant _smashOn;

    private Prop Smashable()
    {
        Prop best = null;
        float least = 1.6f;
        foreach (var node in GetTree().GetNodesInGroup(Prop.Group))
            if (node is Prop { CanLift: true, Kind.Heavy: false } prop && Mathf.Abs(prop.GlobalPosition.Y - Self.Body.GlobalPosition.Y - 0.6f) < 1f && Flat(prop.GlobalPosition).Length() is var far && far < least) (best, least) = (prop, far);
        return best;
    }

    private void TickSmash()
    {
        if (_smash == null) return;
        if (!IsInstanceValid(_smash) || _smash.IsBroken) { _smash = null; return; }
        if (Striker.Current is not { } blow || Striker.HasLanded || !IsInstanceValid(_smashOn)) { _smash.Release(Vector3.Zero); _smash = null; return; }
        // Up beside the shoulder, then over and down
        float t = 1f - Self.BlowIn / Mathf.Max(blow.WindUp, 0.01f);
        Vector3 up = Self.Body.GlobalPosition + Vector3.Up * 2.1f + Self.Facing * 0.1f, head = Area.Middle(_smashOn) + Vector3.Up * 0.7f;
        _smash.GlobalPosition = t < 0.65f ? _smashFrom.Lerp(up, Mathf.SmoothStep(0f, 0.65f, t)) : up.Lerp(head, (t - 0.65f) / 0.35f);
    }

    // --- furniture

    private Prop FurnitureAhead()
    {
        Prop best = null;
        float least = 0.75f;
        foreach (var node in GetTree().GetNodesInGroup(Prop.Group))
        {
            if (node is not Prop { Carrier: null, IsBroken: false } prop || prop.Kind == PropKind.Bottle || prop.LinearVelocity.LengthSquared() > 1f) continue;
            Vector3 at = prop.GlobalPosition;
            float gap = Flat(at).Length() - prop.Radius - Self.Radius;
            if (gap < least && Mathf.Abs(at.Y - prop.Extent.Y - Self.Body.GlobalPosition.Y) < 0.3f && Turned(at) < 65f) (best, least) = (prop, gap);
        }
        return best;
    }

    private void KickFurniture(Prop prop)
    {
        Self.Spend(6f);
        Striker.Begin(new Strike(-1f, 1f, 0f, 0.28f, 0.35f)
        {
            Clip = "front_kick",
            OnSwing = () =>
            {
                if (!IsInstanceValid(prop) || prop.IsBroken) return;
                Vector3 way = (IsInstanceValid(Target) ? (Target.Body.GlobalPosition - prop.GlobalPosition) with { Y = 0f } : Self.Facing).Normalized();
                prop.Kick(way, Self);
                Sound("punch", prop.GlobalPosition, 0f, 0.7f);
            },
        });
    }
}
