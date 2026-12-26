using System;
using System.Collections.Generic;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

public enum StrikeHeight { High, Middle, Low }

// One melee attack: it lands once, at the end of the wind-up.
public sealed record Strike(float Range, float Arc, float Damage, float WindUp, float Recover)
{
    public float Knockback { get; init; } = 1.5f;
    public float Stun { get; init; }
    public float BackstabMult { get; init; } = 1f;
    public bool Unblockable { get; init; }
    public bool Left { get; init; }                     // which hand swings
    public bool Across { get; init; }                   // swung round from the side, rim or edge first, rather than straight
    public bool Both { get; init; }                     // both hands together
    public bool Whole { get; init; }                    // done with the whole body, so the arms are left to its animation
    public bool Cry { get; init; }                      // shouted, so nothing is swung
    public bool Blade { get; init; }                    // a cut or a stab rather than a blow
    public string Weapon { get; init; }                 // what it is done with, for familiarity. Null teaches nothing
    public float Xp { get; init; } = 10f;               // taught by a hit
    public float Pace { get; init; } = 1f;              // set by the Striker: how much slower than written, for the unpractised
    public float Written { get; init; } = -1f;          // likewise: the wind-up before any of that
    public float Drag { get; init; } = 1f;              // likewise: how many times longer than written it takes
    private readonly bool? _timed;
    public bool Timed { get => _timed ?? Moving; init => _timed = value; }      // lasts as long as a flight or a step does, so its weight doesn't slow it
    private readonly StrikeHeight? _height;
    public bool Round => Across || Blade || Arc >= 1.9f;        // comes from the side, so leaning aside doesn't get out of its way

    // Where it comes in, for whoever ducks it. Aimed is the part it goes for, if any
    public StrikeHeight Height(BodyZone? aimed) => (On?[0] ?? aimed) switch
    {
        BodyZone.LeftLeg or BodyZone.RightLeg => StrikeHeight.Low,
        BodyZone.Head => StrikeHeight.High,
        _ => Clip is "leg_sweep" or "low_sweep" ? StrikeHeight.Low : Round ? StrikeHeight.High : StrikeHeight.Middle,
    };
    public float Poise { get; init; }
    public bool NeverKills { get; init; }
    public float Slow { get; init; }                    // seconds, as in HitInfo
    public float Root { get; init; }
    public float Burn { get; init; }
    public float Floor { get; init; }
    public string Clip { get; init; }                   // an animation of its own, for what isn't done with the hands
    public float Lands { get; init; }                   // how far into that clip the blow lands, 0..1. 0 plays it evenly
    public bool Aimed { get; init; }                    // a clip of its own, and yet done with the hands: it can be aimed at a part
    public bool Moving { get; init; }                   // thrown out of a parkour move, which doesn't cut it short
    public float Drain { get; init; }                   // as in HitInfo
    public float Low { get; init; }                     // passes over anyone who stands lower than this
    public BodyZone[] On { get; init; }                 // always lands there, whatever is aimed at
    public Action OnSwing { get; init; }                // as it would land, whether or not anyone is there
    public Combatant Only { get; init; }                // hits nobody else
    public Action<Combatant> OnHit { get; init; }       // not called when blocked or evaded
}

[GlobalClass]
public partial class Striker : Node
{
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask { get; set; } = 1;
    [Export] public float HeightReach { get; set; } = 1.2f;     // how far above or below still counts

    public Combatant Fighter { get; set; }
    public WeaponFamiliarity Familiarity { get; set; }      // optional
    public Func<Strike, BodyZone> Aim { get; set; }         // the part a blow with the hands goes for. Null is always the torso
    public Strike Current { get; private set; }
    public bool IsBusy => Current != null;
    public bool HasLanded { get; private set; }
    public float Progress => Current == null ? 0f : Mathf.Clamp(_time / Mathf.Max(Current.WindUp + Current.Recover, 0.001f), 0f, 1f);

    public event Action<Strike> Started;
    public event Action<Strike> Thrown;                         // at full stretch, whether or not anyone is there
    public event Action<Strike, Combatant, HitResult> Landed;   // once for each one reached

    public Func<bool> StepsIn { get; set; }                     // whether the body may go into a blow just now. Null is never

    // Written seconds that go by in dt: a string of slow blows is as easy to keep up as one of quick ones
    public float InTempo(float dt) => Current == null ? dt : dt / Current.Drag;

    // How fast it can still turn, radians a second
    public float TurnRate => Current is { Timed: false } && !HasLanded && CombatTempo.Weight > 0f && _time > Current.WindUp * CombatTempo.Committed ? CombatTempo.TurnRate : float.MaxValue;

    private float _time, _missed;

    public void Begin(Strike strike)
    {
        strike = LowBlow.Able(Fighter, strike);
        if (strike.Blade && Fighter.Sword is { Drawn: true } sword) strike = strike with { Weapon = sword.Item.Id };
        strike = CombatTempo.Apply(strike, Fighter);
        if (strike.Weapon != null && Familiarity != null) strike = Practised(strike);
        Current = strike;
        _time = _missed = 0f;
        Fighter.Coming = (strike.Height(AimOf(strike)), strike.Round);
        HasLanded = false;
        Started?.Invoke(strike);
    }

    // A full circle stays one, however clumsy
    private Strike Practised(Strike strike)
    {
        Familiarity.Drawn(strike.Weapon);
        float pace = Familiarity.Time(strike.Weapon);
        return strike with
        {
            WindUp = strike.WindUp * pace, Recover = strike.Recover * pace, Pace = pace, Damage = strike.Damage * Familiarity.Damage(strike.Weapon),
            Arc = strike.Arc >= 6.2f ? strike.Arc : strike.Arc * Familiarity.Arc(strike.Weapon),
        };
    }

    public void Cancel() { Current = null; Fighter.BlowIn = 0f; Fighter.Lunge = Vector3.Zero; }

    private BodyZone? AimOf(Strike strike) => strike is { On: null, Whole: false } and ({ Clip: null } or { Aimed: true }) ? Aim?.Invoke(strike) : null;

    // The weight goes in with it: from standing, up to full speed and back within the wind-up. Not into someone already at arm's length
    private Vector3 StepIn()
    {
        if (HasLanded || Current is not { Timed: false, Damage: > 0f, Knockback: > 0f, WindUp: > 0f } || CombatTempo.Weight <= 0f || StepsIn?.Invoke() != true) return Vector3.Zero;
        Vector3 here = Fighter.Body.GlobalPosition, way = Fighter.Facing;
        foreach (var other in Combatant.All)
            if (other != Fighter && other.IsAlive && (other.Body.GlobalPosition - here) is var to && Mathf.Abs(to.Y) < 1.5f && (to with { Y = 0f }).Length() < 0.6f + other.Radius && way.Dot(to) > 0f) return Vector3.Zero;
        float t = Mathf.Clamp(_time / Current.WindUp, 0f, 1f), far = Current.Written > 0.19f ? CombatTempo.StepHeavy : CombatTempo.StepLight;
        return way * far * 6f * t * (1f - t) / Current.WindUp;
    }

    public void Tick(float dt)
    {
        if (Current == null) return;
        if (!Fighter.IsAlive || (!HasLanded && (Fighter.Stunned > 0f || Fighter.HeldBy != null))) { Cancel(); return; }
        _time += dt;
        Fighter.BlowIn = Mathf.Max(0f, HasLanded ? 0f : Current.WindUp - _time);
        Fighter.Lunge = StepIn();
        if (!HasLanded && _time >= Current.WindUp) { HasLanded = true; Thrown?.Invoke(Current); Land(Current); }
        // Landing may itself have begun something new, or cancelled this one
        if (Current != null && HasLanded && _time >= Current.WindUp + Current.Recover + _missed) Cancel();
    }

    private void Land(Strike strike)
    {
        bool hurt = false, hands = strike is { On: null, Whole: false } and ({ Clip: null } or { Aimed: true });
        strike.OnSwing?.Invoke();
        var (height, round) = Fighter.Coming;
        int reached = 0;
        foreach (var target in Reached(strike))
        {
            reached++;
            Vector3 way = target.Body.GlobalPosition - Fighter.Body.GlobalPosition;
            float health = target.Health;
            var result = target.Take(new HitInfo
            {
                Source = Fighter, Direction = new Vector3(way.X, 0f, way.Z).Normalized(), Damage = strike.Damage * (hands ? Fighter.Wounds.Force : 1f), Knockback = strike.Knockback,
                Stun = strike.Stun, BackstabMult = strike.BackstabMult, Unblockable = strike.Unblockable,
                Poise = strike.Poise, NeverKills = strike.NeverKills, Slow = strike.Slow, Root = strike.Root, Burn = strike.Burn, Floor = strike.Floor, Drain = strike.Drain, Recover = strike.Recover, Kick = strike.Clip?.Contains("kick") == true, Height = height, Round = round,
                On = strike.On, At = hands && Aim != null ? target.PointOn(Aim(strike)) : null, Cuts = strike.Blade,
                Along = strike.Blade ? Fighter.Body.GlobalBasis.X * (strike.Left ? 1f : -1f) + Vector3.Down * 0.6f : null,
            });
            hurt |= target.Health < health;
            Landed?.Invoke(strike, target, result);
            if (result == HitResult.Hit) strike.OnHit?.Invoke(target);
        }
        if (reached == 0 && strike is { Timed: false, Damage: > 0f, Range: > 0f } && CombatTempo.Weight > 0f) _missed = strike.Recover * (CombatTempo.Miss - 1f);
        Prop.Swept(Fighter, strike);
        Familiarity?.Earn(strike.Weapon, strike.Xp, hurt);
    }

    // Who it would land on from here, nearest first
    public List<Combatant> Reached(Strike strike)
    {
        var found = new List<Combatant>();
        Vector3 from = Fighter.Body.GlobalPosition;
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
        {
            if (node is not Combatant other || other == Fighter || other.Team == Fighter.Team || !other.IsAlive) continue;
            if (strike.Only != null && other != strike.Only) continue;
            if (other.Height < strike.Low) continue;
            Vector3 at = other.Body.GlobalPosition;
            if (Mathf.Abs(at.Y - from.Y) > HeightReach || !CombatRules.InReach(from, Fighter.Facing, strike.Range, strike.Arc, at, other.Radius)) continue;
            if (CanSee(other)) found.Add(other);
        }
        found.Sort((a, b) => from.DistanceSquaredTo(a.Body.GlobalPosition).CompareTo(from.DistanceSquaredTo(b.Body.GlobalPosition)));
        return found;
    }

    // Nothing solid between the two chests
    public bool CanSee(Combatant other)
    {
        Vector3 chest = Vector3.Up * 1.1f;
        var own = Fighter.Own;
        own.Add(other.Body.GetRid());
        using var query = PhysicsRayQueryParameters3D.Create(Fighter.Body.GlobalPosition + chest, other.Body.GlobalPosition + chest, WorldMask, own);
        using var hit = Fighter.Body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0;
    }
}
