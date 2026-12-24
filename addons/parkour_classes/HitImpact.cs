using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// How much of each there is. 1 is the usual, 0 is none of it
public sealed class ImpactRules
{
    public float Freeze { get; set; } = 1f;
    public float Shake { get; set; } = 1f;
    public float Rumble { get; set; } = 1f;
    public float Reaction { get; set; } = 1f;       // how far whoever is hit is thrown off balance, and shivers in the freeze
    public float Sparks { get; set; } = 1f;
    public float Thump { get; set; } = 1f;
}

// Makes blows land: the game freezes for an instant, whoever was hit shivers in place and is then thrown, the camera and the
// controller shake, sparks fly where it touched, and the heavy ones thump. All of it grows with the blow, and none of it changes
// what the blow does. It is for the blows the player deals and takes. Watch everyone who can be hit.
public partial class HitImpact : Node
{
    public static bool Enabled { get; set; } = true;
    public static bool WhenHit { get; set; } = true;            // for the blows the player takes too
    public static ImpactRules Rules { get; set; } = new();

    [Export] public Combatant Self { get; set; }
    [Export] public SlowMotion Time { get; set; }               // each of these is optional
    [Export] public ImpactFx Impacts { get; set; }
    public HitSounds Sounds { get; set; }

    public const float LightFreeze = 0.03f, HeavyFreeze = 0.12f, KillMult = 1.5f, Heavy = 0.55f;   // seconds, real ones
    private const float Near = 4f, Far = 16f, RestTime = 0.3f;

    public event Action<float> Landed;                          // how hard, 0 to 1
    public float LastFreeze { get; private set; }

    private sealed class Shiver { public Vector3 Way; public float Size, Left, Whole; }
    private readonly Dictionary<Combatant, Shiver> _shivers = [];
    private float _rested = RestTime, _clock;

    public void Watch(Combatant who)
    {
        who.Struck += (hit, result, damage) => { if (result is HitResult.Hit or HitResult.Blocked && Counts(who, hit)) Land(who, hit, result == HitResult.Blocked, damage); };
        who.Parried += hit => { if (Counts(who, hit)) Parry(Touched(who, hit)); };
        who.TreeExiting += () => _shivers.Remove(who);
    }

    // A blow with no known owner is a knife or a bullet of the player's own, unless it is the player it hits
    private bool Counts(Combatant who, HitInfo hit) => Enabled && (who == Self ? WhenHit : hit.Source == null || hit.Source == Self);

    // 0 to 1. A jab is about 0.25, a hammer or a slam 0.7 and over
    public static float Strength(HitInfo hit, float damage, bool blocked)
        => Mathf.Clamp(((blocked ? hit.Damage : damage) / 40f + hit.Knockback / 40f + (hit.Floor > 0f ? 0.2f : 0f)) * (blocked ? 0.45f : 1f), 0.1f, 1f);

    private void Land(Combatant who, HitInfo hit, bool blocked, float damage)
    {
        if (!blocked && damage < 3f && hit.Knockback < 5f) return;      // the ticks of a spell on the ground
        float hard = Strength(hit, damage, blocked);
        bool kill = !who.IsAlive;
        Vector3 at = Touched(who, hit);
        float seconds = Feel(at, hard, (kill ? KillMult : 1f) * (hit.Ranged ? 0.5f : 1f));
        if (who != Self && !blocked && Rules.Reaction > 0f)
            _shivers[who] = new Shiver { Way = hit.Direction.Normalized(), Size = (0.02f + 0.045f * hard) * Mathf.Sqrt(Rules.Reaction), Left = seconds + 0.03f, Whole = seconds + 0.03f };

        bool steel = blocked && (who.Armed || hit.Cuts);
        // Swords, arrows and spells have sparks of their own
        if (Rules.Sparks > 0f && !hit.Swept && !hit.Ranged && who.Body.GetParent() is { } world)
        {
            Color color = steel ? CombatFx.Steel : hit.Cuts && !blocked ? CombatFx.Blood : new Color(1f, 0.93f, 0.78f);
            CombatFx.Burst(world, at, color, Mathf.Max(1, (int)((6f + 22f * hard) * Rules.Sparks)), 2f + 3.5f * hard, 0.06f + 0.07f * hard);
            if (hard >= Heavy && !blocked) CombatFx.Ring(world, at, (0.2f + 0.3f * hard) * Mathf.Sqrt(Rules.Sparks), new Color(color, 0.6f), 0.22f, hit.Direction.LengthSquared() > 0.01f ? hit.Direction : null);
        }
        if (Rules.Thump > 0f && !blocked && (kill || hard >= Heavy)) Sounds?.Play("hammer_body", at, -3f + 6f * hard + Mathf.LinearToDb(Rules.Thump), 0.7f);
    }

    private void Parry(Vector3 at)
    {
        Feel(at, 0.45f, 1.3f);
        if (Rules.Sparks > 0f && Self.Body.GetParent() is { } world) CombatFx.Burst(world, at, CombatFx.Steel, Mathf.Max(1, (int)(16f * Rules.Sparks)), 5f, 0.08f);
    }

    // The freeze, the camera and the controller for anything that lands there, hard being 0 to 1. The freeze's real seconds come back.
    // Less of it all far away, and shorter freezes when they come one on another so that a flurry still flows.
    public float Feel(Vector3 at, float hard, float longer = 1f)
    {
        if (!Enabled) return 0f;
        hard *= 1f - Mathf.Clamp((at.DistanceTo(Self.Body.GlobalPosition) - Near) / (Far - Near), 0f, 1f);
        if (hard <= 0f) return 0f;
        float seconds = Mathf.Lerp(LightFreeze, HeavyFreeze, hard) * longer * Rules.Freeze * Mathf.Lerp(0.35f, 1f, Mathf.Clamp(_rested / RestTime, 0f, 1f));
        if (seconds > 0.01f) { Time?.Freeze(seconds); _rested = 0f; }
        LastFreeze = seconds;
        float knock = 0.3f + 0.7f * hard;
        Impacts?.Knock(knock * Mathf.Sqrt(Rules.Shake), hard * Rules.Rumble);
        Landed?.Invoke(hard);
        return seconds;
    }

    // Where the blow met the skin: aimed ones say the middle of the part
    private static Vector3 Touched(Combatant who, HitInfo hit)
    {
        Vector3 at = hit.At ?? who.PointOn(hit.On is { Length: > 0 } on ? on[0] : BodyZone.Torso);
        return hit.Source == null || hit.Swept ? at : at - hit.Direction.Normalized() * who.Radius * 0.5f;
    }

    // Throws whoever was hit off balance, by the part it landed on: the head whips round, a leg gives way, an arm turns the body less
    public static void React(Reel reel, BodyZone? part, Vector3 way, float strength)
    {
        if (!Enabled) { reel.Hit(way, strength); return; }
        strength *= Rules.Reaction;
        var (lean, sink, whip) = part switch
        {
            BodyZone.Head => (1.2f, 0.7f, 1f), BodyZone.LeftLeg or BodyZone.RightLeg => (0.6f, 2.2f, 0f),
            BodyZone.LeftArm or BodyZone.RightArm => (0.9f, 0.6f, 0f), _ => (1.25f, 1.2f, 0f),
        };
        reel.Hit(way, strength * lean, strength * sink, strength * whip);
    }

    public override void _Process(double delta)
    {
        float real = Time?.Real ?? (float)delta;                // the shiver is in the freeze, so it can't go by the game's time
        _rested += real;
        _clock += real;
        foreach (var (who, s) in _shivers)
        {
            s.Left -= real;
            who.Shiver = s.Left > 0f ? s.Way * s.Size * (s.Left / s.Whole) * Mathf.Sin(_clock * 150f) : Vector3.Zero;
            if (s.Left <= 0f) _shivers.Remove(who);             // allowed while going through them
        }
    }
}
