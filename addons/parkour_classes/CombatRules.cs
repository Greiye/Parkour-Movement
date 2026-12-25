using Godot;

namespace ParkourClasses;

public enum HitResult { None, Evaded, Blocked, Hit }

public sealed record HitInfo
{
    public Combatant Source { get; init; }          // null for a knife or bullet with no known owner
    public Vector3 Direction { get; init; }         // horizontal, attacker to target
    public float Damage { get; init; }
    public float Knockback { get; init; } = 1.5f;   // m/s, fading
    public float Stun { get; init; }
    public float BackstabMult { get; init; } = 1f;
    public bool Unblockable { get; init; }

    public float Poise { get; init; }               // how much balance it knocks out of them. Out of balance, they stagger
    public bool Ranged { get; init; }               // an arrow or a bolt: parrying it does nothing to whoever sent it
    public bool Returns { get; init; }              // flies home by itself, so it can't be sent back
    public bool NeverKills { get; init; }           // leaves at least 1 health
    public float Recover { get; init; }             // seconds the attacker needs afterward, longer when parried
    public bool Swept { get; init; }                // a steered sword's: it has already got past any blade in its way
    public bool OnBlade { get; init; }              // and this one didn't: a steered blade stopped it

    public StrikeHeight? Height { get; init; }      // where it comes in, for whoever ducks. Null is nothing to be ducked, such as a blast
    public bool Round { get; init; }                // from the side
    public bool Kick { get; init; }                 // with a foot, which some guards don't stand up to

    public float Drain { get; init; }               // breath knocked out of them, half as much through a guard. Goes under one that a feint drew

    // Where on the body. A point that was touched counts for more or less by the part it is on; parts named by the move share its
    // damage as written. With neither it is the torso.
    public Vector3? At { get; init; }
    public BodyZone[] On { get; init; }
    public bool Cuts { get; init; }                 // can leave them bleeding
    public Vector3? Along { get; init; }            // the way the edge went through them, for the mark it leaves. None: a point

    // Seconds of each, when it isn't blocked
    public float Slow { get; init; }
    public float Root { get; init; }
    public float Burn { get; init; }
    public float Floor { get; init; }               // knocked onto the back
}

// The arithmetic of a hit, with no nodes involved.
public static class CombatRules
{
    public const float Flinch = 0.2f, ShrugOff = 0.3f;     // seconds
    public const float PoisePool = 100f, PoiseRegrowth = 5f, StaggerTime = 1.4f, EnemyStaggerTime = 2.5f, ParryPoise = 40f, ParryStun = 0.35f;
    public const float BlockedPoise = 0.6f, RestAfter = 2f, RestedRegrowth = 12f;      // of a blocked blow's; seconds unhurt, and a second after that
    public const float PushPasses = 2.5f, PushFells = 5f, PushPoise = 35f, PushStun = 0.6f;    // m/s, m/s: one person knocked into another
    public const float FeintCost = 8f;      // all that takes back a blow already begun
    public const float SlowPace = 0.5f, HastePace = 1.25f, BurnDamage = 2f, BurnEvery = 0.5f;

    // The light flinch at any hit that hurts. The heavy are stunned for less, and not at all by a small stun.
    public static float StunOn(float weight, float stun, float damage)
    {
        stun /= weight;
        if (weight < 1f && damage > 0f) return Mathf.Max(stun, Flinch);
        return weight > 1f && stun < ShrugOff ? 0f : stun;
    }

    public const float BlockedDamage = 0.2f, BlockStamina = 0.9f, MarkedMult = 1.15f, BuffedMult = 1.25f, ExposedMult = 1.5f;

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    private static float Side(Vector3 attacker, Vector3 target, Vector3 targetFacing)
        => Flat(attacker - target).Normalized().Dot(Flat(targetFacing).Normalized());

    public static bool IsBehind(Vector3 attacker, Vector3 target, Vector3 targetFacing) => Side(attacker, target, targetFacing) < -0.35f;

    public static bool GuardCovers(Vector3 attacker, Vector3 target, Vector3 targetFacing) => Side(attacker, target, targetFacing) > 0.1f;

    // Range is measured to the target's edge, and the arc (full width, radians) is widened by its size.
    public static bool InReach(Vector3 from, Vector3 facing, float range, float arc, Vector3 target, float targetRadius)
    {
        Vector3 to = Flat(target - from);
        float distance = to.Length();
        if (distance > range + targetRadius) return false;
        if (arc >= 6.2f || distance < 0.01f) return true;
        return Flat(facing).AngleTo(to) <= arc * 0.5f + Mathf.Atan2(targetRadius, distance);
    }

    public static float Damage(HitInfo hit, bool behind, bool blocked, bool sourceBuffed, bool targetMarked, float leak = BlockedDamage)
        => Mathf.Round(hit.Damage * (behind ? hit.BackstabMult : 1f) * (targetMarked ? MarkedMult : 1f) * (sourceBuffed ? BuffedMult : 1f) * (blocked ? leak : 1f));
}
