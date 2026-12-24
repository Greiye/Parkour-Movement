using System;
using System.Collections.Generic;
using System.Linq;

namespace ParkourWeapons;

public enum WeaponFamily { Handguns, Blades, Unarmed, Bludgeons, Staffs, Bows }

// How fast familiarity is gained, for testing. Off freezes it. Max treats every weapon as mastered without touching what was earned.
public enum GainRate { Off, Normal, X10, X100, Max }

// How used one character is to each weapon, from 0 to 1. Halfway, every multiplier is 1.
// It belongs to the one weapon: "knife" is the character's own, "knife#3f2a" some other knife (see WeaponItem).
// Any attack teaches at first. After PracticeLimit only hits do. A changed part or weight takes some of it away until the hands adjust.
// XP kept per weapon on the character is adapted from Weapon Mastery by Sk (MIT, see WeaponMastery-LICENSE.txt).
public sealed class WeaponFamiliarity
{
    public const string Pistol = "pistol", Knife = "knife", Daggers = "daggers", Unarmed = "unarmed", Hammer = "hammer", Sword = "sword", Sticks = "sticks", Staff = "staff";

    public const float MaxXp = 3000f, Curve = 0.6f;
    public const float CarryOver = 0.5f;                                // of the best weapon in the same family
    public const float PracticeLimit = 0.25f, PracticeShare = 0.5f;     // attacks that hit nothing
    public const float WeightLoss = 0.5f, MostWeightLoss = 0.15f;       // familiarity lost per 100% change of weight, and at most
    public const float WeightXp = 100f;                                 // XP that closes about two thirds of a gap in weight, or of a changed part's
    public const float PartLoss = 0.05f;                                // for each part changed, on top of its weight
    public const float NewSpread = 3f, MasteredSpread = 0.4f;           // degrees from the middle of the aim to the edge of the shot circle
    public const float PinpointLevel = 0.75f;                           // lying still, the circle closes to a dot

    // Which kinds of weapon are alike, and which are heavy. Add your own.
    public static readonly Dictionary<string, WeaponFamily> Families = new()
    {
        [Pistol] = WeaponFamily.Handguns, [Knife] = WeaponFamily.Blades, [Daggers] = WeaponFamily.Blades, [Unarmed] = WeaponFamily.Unarmed,
        [Hammer] = WeaponFamily.Bludgeons, [Sword] = WeaponFamily.Blades, [Sticks] = WeaponFamily.Bludgeons, [Staff] = WeaponFamily.Staffs,
    };
    public static readonly HashSet<string> Heavy = [Hammer, Sword];

    public static string KindOf(string weapon) => weapon.Split('#')[0];
    public static WeaponFamily? FamilyOf(string weapon) => Families.TryGetValue(KindOf(weapon), out var family) ? family : null;
    public static bool IsHeavy(string weapon) => Heavy.Contains(KindOf(weapon));

    public GainRate Rate { get; set; } = GainRate.Normal;
    public Dictionary<WeaponFamily, float> LearnSpeed { get; } = new();     // 1 where nothing is set. A class sets its own
    public Dictionary<string, float> LearnKind { get; } = new();            // on top of that, for one kind of weapon in it
    public Func<string, float> SkillSpeed { get; set; }                     // set by the host: how fast the character's skills let them learn this weapon

    // For the host to save and load. UsedToWeight is the weight the hands expect, kg, UsedToParts the part they expect in each slot.
    public Dictionary<string, float> Xp { get; } = new();
    public Dictionary<string, float> UsedToWeight { get; } = new();

    public Dictionary<(string Weapon, string Slot), string> UsedToParts { get; } = new();
    public HashSet<string> Taken { get; } = new();      // from an enemy: nothing learned with other weapons helps with these

    private readonly Dictionary<string, float> _weight = new();
    private readonly Dictionary<(string Weapon, string Slot), (string Part, float New)> _parts = new();   // New goes from 1 to 0 as the hands adjust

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

    // And to parts they haven't got used to
    public float LostToParts(string weapon)
    {
        float lost = 0f;
        foreach (var (at, fitted) in _parts) if (at.Weapon == weapon) lost += PartLoss * fitted.New;
        return lost;
    }

    public float Level(string weapon) => Rate == GainRate.Max ? 1f : weapon == null ? 0f : MathF.Max(0f, Learned(weapon) - LostToWeight(weapon) - LostToParts(weapon));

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
        if (weapon == null || Taken.Contains(weapon) || FamilyOf(weapon) is not { } family) return;
        float best = 0f;
        foreach (string other in Xp.Keys) if (other != weapon && FamilyOf(other) == family) best = MathF.Max(best, Learned(other));
        float start = XpFor(best * CarryOver);
        if (start > Xp.GetValueOrDefault(weapon)) Xp[weapon] = start;
    }

    // Call when a weapon is taken from an enemy: strange to the hands, even if it was theirs once
    public void TakenFromEnemy(string weapon)
    {
        Taken.Add(weapon);
        Xp[weapon] = 0f;
    }

    // Call once per attack, whether or not it dealt damage
    public void Earn(string weapon, float xp, bool hit)
    {
        if (weapon == null || Speed <= 0f || xp <= 0f) return;
        xp *= Speed;
        if (_weight.TryGetValue(weapon, out float real) && UsedToWeight.TryGetValue(weapon, out float used))
            UsedToWeight[weapon] = real + (used - real) * MathF.Exp(-xp / WeightXp);
        foreach (var (at, fitted) in _parts.ToArray()) // a copy, since entries change
        {
            if (at.Weapon != weapon || fitted.New <= 0f) continue;
            float left = fitted.New * MathF.Exp(-xp / WeightXp);
            if (left < 0.05f) (left, UsedToParts[at]) = (0f, fitted.Part);
            _parts[at] = fitted with { New = left };
        }

        float learn = (FamilyOf(weapon) is { } family ? LearnSpeed.GetValueOrDefault(family, 1f) : 1f) * LearnKind.GetValueOrDefault(KindOf(weapon), 1f) * (SkillSpeed?.Invoke(weapon) ?? 1f);
        float had = Xp.GetValueOrDefault(weapon), limit = hit ? MaxXp : XpFor(PracticeLimit);
        if (had < limit) Xp[weapon] = MathF.Min(limit, had + xp * learn * (hit ? 1f : PracticeShare));
    }

    // Call when the weapon is made, and again when a mod changes its weight. Only the ratio matters, so any unit will do
    public void SetWeight(string weapon, float kg)
    {
        _weight[weapon] = kg;
        UsedToWeight.TryAdd(weapon, kg);
    }

    // Call for each slot when the weapon is made (the first part in a slot costs nothing), and again when a mod changes the part.
    // Putting the old part back gives back what it cost.
    public void SetPart(string weapon, string slot, string part)
    {
        var at = (weapon, slot);
        UsedToParts.TryAdd(at, part);
        if (_parts.TryGetValue(at, out var was) && was.Part == part) return;
        _parts[at] = (part, UsedToParts[at] == part ? 0f : 1f);
    }

    public string PartOf(string weapon, string slot) => _parts.GetValueOrDefault((weapon, slot)).Part;

    public float WeightOf(string weapon) => _weight.GetValueOrDefault(weapon);

    public void SetLevel(string weapon, float level)
    {
        Xp[weapon] = XpFor(level);
        if (_weight.TryGetValue(weapon, out float kg)) UsedToWeight[weapon] = kg;
        foreach (var (at, fitted) in _parts.ToArray()) if (at.Weapon == weapon) GetUsedTo(at, fitted.Part);
    }

    private void GetUsedTo((string, string) at, string part) => (UsedToParts[at], _parts[at]) = (part, (part, 0f));

    public void Reset()
    {
        Xp.Clear();
        UsedToWeight.Clear();
        foreach (var (weapon, kg) in _weight) UsedToWeight[weapon] = kg;
        foreach (var (at, fitted) in _parts.ToArray()) GetUsedTo(at, fitted.Part);
    }

    // Multipliers. A bullet is as deadly whoever fires it, so handguns gain no damage.
    public float Kick(string weapon) => Scale(0.5f, weapon);
    public float Time(string weapon) => Scale(0.8f, weapon);
    public float Arc(string weapon) => Scale(1.15f, weapon);
    public float Damage(string weapon) => weapon != null && FamilyOf(weapon) == WeaponFamily.Handguns ? 1f : Scale(1.15f, weapon);

    // The shot circle standing still, degrees. The weapon widens it on the move and narrows it down low.
    public float Spread(string weapon) => NewSpread * MathF.Pow(MasteredSpread / NewSpread, Level(weapon));

    private float Scale(float mastered, string weapon) => weapon == null ? 1f : MathF.Pow(mastered, MathF.Round(2f * Level(weapon) - 1f, 4)); // rounded so that halfway is exactly 1
}
