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
}

// The arithmetic of a hit, with no nodes involved.
public static class CombatRules
{
    public const float Flinch = 0.2f, ShrugOff = 0.3f;     // seconds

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

    public static float Damage(HitInfo hit, bool behind, bool blocked, bool sourceBuffed, bool targetMarked)
        => Mathf.Round(hit.Damage * (behind ? hit.BackstabMult : 1f) * (targetMarked ? MarkedMult : 1f) * (sourceBuffed ? BuffedMult : 1f) * (blocked ? BlockedDamage : 1f));
}
