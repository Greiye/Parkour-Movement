using System;
using System.Collections.Generic;

namespace ParkourWeapons;

public enum WeaponFamily { Handguns, Blades, Unarmed }

// How fast familiarity is gained, for testing. Off freezes it. Max treats every weapon as mastered without touching what was earned.
public enum GainRate { Off, Normal, X10, X100, Max }

// How used one character is to each weapon, from 0 to 1. Halfway, every multiplier is 1.
// Any attack teaches at first. After PracticeLimit only hits do. A change of weight takes some of it away until the hands adjust.
// XP kept per weapon on the character is adapted from Weapon Mastery by Sk (MIT, see WeaponMastery-LICENSE.txt).
public sealed class WeaponFamiliarity
{
    public const string Pistol = "pistol", Knife = "knife", Daggers = "daggers", Unarmed = "unarmed";

    public const float MaxXp = 3000f, Curve = 0.6f;
    public const float CarryOver = 0.5f;                                // of the best weapon in the same family
    public const float PracticeLimit = 0.25f, PracticeShare = 0.5f;     // attacks that hit nothing
    public const float WeightLoss = 0.5f, MostWeightLoss = 0.15f;       // familiarity lost per 100% change of weight, and at most
    public const float WeightXp = 100f;                                 // XP that closes about two thirds of a gap in weight

    // Which weapons are alike. Add your own.
    public static readonly Dictionary<string, WeaponFamily> Families = new()
    {
        [Pistol] = WeaponFamily.Handguns, [Knife] = WeaponFamily.Blades, [Daggers] = WeaponFamily.Blades, [Unarmed] = WeaponFamily.Unarmed,
    };

    public GainRate Rate { get; set; } = GainRate.Normal;
    public Dictionary<WeaponFamily, float> LearnSpeed { get; } = new();     // 1 where nothing is set. A class sets its own

    // For the host to save and load. UsedToWeight is the weight the hands expect, kg.
    public Dictionary<string, float> Xp { get; } = new();
    public Dictionary<string, float> UsedToWeight { get; } = new();

    private readonly Dictionary<string, float> _weight = new();

    private float Speed => Rate switch { GainRate.Normal => 1f, GainRate.X10 => 10f, GainRate.X100 => 100f, _ => 0f };

    public static float XpFor(float level) => MaxXp * MathF.Pow(Math.Clamp(level, 0f, 1f), 1f / Curve);

    // From XP alone, whatever the weight or the rate
    public float Learned(string weapon) => weapon == null ? 0f : MathF.Pow(Math.Clamp(Xp.GetValueOrDefault(weapon) / MaxXp, 0f, 1f), Curve);

    // Familiarity lost to a weight the hands don't expect
    public float LostToWeight(string weapon)
    {
        if (!_weight.TryGetValue(weapon, out float real) || !UsedToWeight.TryGetValue(weapon, out float used) || used <= 0f) return 0f;
        return MathF.Min(MostWeightLoss, WeightLoss * MathF.Abs(real - used) / used);
    }

    public float Level(string weapon) => Rate == GainRate.Max ? 1f : MathF.Max(0f, Learned(weapon) - LostToWeight(weapon));

    public string LevelName(string weapon) => Level(weapon) switch
    {
        >= 0.995f => "Mastered",
        >= 0.75f => "Practised",
        >= 0.5f => "Comfortable",
        >= 0.25f => "Learning",
        _ => "Unfamiliar",
    };

    // Call when a weapon is taken in hand: what was learned with its family helps with it
    public void Drawn(string weapon)
    {
        if (weapon == null || !Families.TryGetValue(weapon, out var family)) return;
        float best = 0f;
        foreach (var (other, kind) in Families) if (kind == family && other != weapon) best = MathF.Max(best, Learned(other));
        float start = XpFor(best * CarryOver);
        if (start > Xp.GetValueOrDefault(weapon)) Xp[weapon] = start;
    }

    // Call once per attack, whether or not it dealt damage
    public void Earn(string weapon, float xp, bool hit)
    {
        if (weapon == null || Speed <= 0f || xp <= 0f) return;
        xp *= Speed;
        if (_weight.TryGetValue(weapon, out float real) && UsedToWeight.TryGetValue(weapon, out float used))
            UsedToWeight[weapon] = real + (used - real) * MathF.Exp(-xp / WeightXp);

        float learn = Families.TryGetValue(weapon, out var family) ? LearnSpeed.GetValueOrDefault(family, 1f) : 1f;
        float had = Xp.GetValueOrDefault(weapon), limit = hit ? MaxXp : XpFor(PracticeLimit);
        if (had < limit) Xp[weapon] = MathF.Min(limit, had + xp * learn * (hit ? 1f : PracticeShare));
    }

    // Call when the weapon is made, and again when a mod changes its weight. Only the ratio matters, so any unit will do
    public void SetWeight(string weapon, float kg)
    {
        _weight[weapon] = kg;
        UsedToWeight.TryAdd(weapon, kg);
    }

    public float WeightOf(string weapon) => _weight.GetValueOrDefault(weapon);

    public void SetLevel(string weapon, float level)
    {
        Xp[weapon] = XpFor(level);
        if (_weight.TryGetValue(weapon, out float kg)) UsedToWeight[weapon] = kg;
    }

    public void Reset()
    {
        Xp.Clear();
        UsedToWeight.Clear();
        foreach (var (weapon, kg) in _weight) UsedToWeight[weapon] = kg;
    }

    // Multipliers. A bullet is as deadly whoever fires it, so handguns gain no damage.
    public float Sway(string weapon) => Scale(0.5f, weapon);
    public float Time(string weapon) => Scale(0.8f, weapon);
    public float Arc(string weapon) => Scale(1.15f, weapon);
    public float Damage(string weapon) => Families.GetValueOrDefault(weapon, WeaponFamily.Unarmed) == WeaponFamily.Handguns ? 1f : Scale(1.15f, weapon);

    private float Scale(float mastered, string weapon) => weapon == null ? 1f : MathF.Pow(mastered, MathF.Round(2f * Level(weapon) - 1f, 4)); // rounded so that halfway is exactly 1
}
