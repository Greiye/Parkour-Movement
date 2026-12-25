using System;
using System.Collections.Generic;
using System.Linq;

namespace ParkourClasses;

// A kind of enemy that takes a plan: one of the classes, with a body and habits that make one approach hopeless and another easy.
public sealed record EnemyType(string Name, string Class)
{
    public string Strong { get; init; } = "";       // what doesn't work, and what does
    public string Weak { get; init; } = "";
    public bool Tough { get; init; }                // only finished off balance. EnemyTuning.Tough turns it off
    public float Health { get; init; } = 1f;        // times the class's
    public float Weight { get; init; } = 1f;
    public float Bulk { get; init; }                // lighter blows than this don't stop it
    public float High { get; init; } = 1f;          // damage and shaking taken anywhere but the legs
    public float Low { get; init; } = 1f;           // and there
    public float LowPoise { get; init; } = 1f;
    public float? Stops { get; init; }              // the chance it blocks or dodges a blow, in place of EnemyTuning's
    public float? StopsNew { get; init; }           // the same for one unlike the last
    public float Rebuffs { get; init; }             // what a blow at its guard costs the one who threw it
    public bool KickOpens { get; init; }
    public bool FallsForFeints { get; init; }
    public float Close { get; init; }               // metres: any nearer and it neither blocks nor gets away, and every blow hurts more

    public static readonly EnemyType[] All =
    [
        new("Shieldbearer", "Shieldbearer") { Strong = "blows from the front", Weak = "a kick at the shield, or the flank", Tough = true, Stops = 0.95f, Rebuffs = 18f, KickOpens = true },
        new("Swordsman", "Duelist") { Strong = "the same cut again", Weak = "a feint, or another angle each time", Tough = true, Stops = 0.9f, StopsNew = 0.2f, Rebuffs = 18f, FallsForFeints = true },
        new("Heavy", "Brawler") { Strong = "blows to the body", Weak = "the legs, then a finisher", Tough = true, Health = 1.3f, Weight = 1.4f, Bulk = 16f, High = 0.35f, Low = 1.2f, LowPoise = 3f, Stops = 0.1f },
        new("Archer", "Ranger") { Strong = "anyone in the open", Weak = "cover, height and closing in", Close = 2.4f },
    ];

    public static EnemyType For(string kind) => Array.Find(All, t => t.Name == kind);

    public void Shape(Combatant body)
    {
        (body.Weight, body.Bulk, body.Rebuffs, body.KickOpens, body.FallsForFeints) = (body.Weight * Weight, Bulk, Rebuffs, KickOpens, FallsForFeints);
        if (High != 1f || Low != 1f || LowPoise != 1f)
            body.Build = (hit, on) => on.All(z => z is BodyZone.LeftLeg or BodyZone.RightLeg) ? (Low, LowPoise) : (High, High);
        if (Close > 0f)
            body.Build = (hit, _) => !hit.Ranged && hit.Source is { } by && by.GlobalPosition.DistanceTo(body.GlobalPosition) < Close ? (1.4f, 1.4f) : (1f, 1f);
    }
}

// Which blow somebody keeps coming back to, as one enemy sees it
public sealed class Repeats
{
    public const float Within = 6f, Each = 0.35f, Most = 0.9f;     // seconds; what the third in a row and each after it adds to the chance to stop it
    private readonly Dictionary<ulong, (string Blow, int Times, double At)> _seen = new();

    // Seen again. True if it is the same as the last one
    public bool See(Combatant foe, string blow, double now)
    {
        var last = _seen.GetValueOrDefault(foe.GetInstanceId());
        bool same = last.Blow == blow && now - last.At < Within;
        _seen[foe.GetInstanceId()] = (blow, same ? last.Times + 1 : 1, now);
        return same;
    }

    public float Extra(Combatant foe, double now) => _seen.GetValueOrDefault(foe.GetInstanceId()) is { Times: >= 3 } s && now - s.At < Within ? Each * (s.Times - 2) : 0f;
}
