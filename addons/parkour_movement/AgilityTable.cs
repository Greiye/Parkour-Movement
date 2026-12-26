using System;
using System.Collections.Generic;

namespace ParkourMovement;

// Universal agility table. Rating 1..20, 8 = normal movement at a deliberate, Soul Reaver-like
// cadence (maneuvers take 1.18x their base time, ground pace is 0.92x). The speed curve is
// nonlinear on purpose: the low-to-mid range is compressed and slow, and speed lives at high
// agility, which stays very fast. Speed is a playstyle, not a mandate: rating 8 must be fully
// viable on its own. See docs/timing-cadence.md.
public enum Maneuver
{
    Vault,
    Mantle,
    Roll,
    WallKick,
    Dash,
    Slide,
    WallRun,
    LedgeGrab,
    LedgeJump,
    Backflip,
    SideAerial,
    RoundOff,
    FrontFlip,
    WallSpin,
    WallClimb,
    PrecisionJump,
    BarSwing,
    PoleClimb,
    ZipLine,
    CatLeap,
    TicTac,
    CornerSwing,
    Cartwheel,
    OneHandCartwheel,
    Handstand,
    KipUp,
    Handspring,
    Webster,
    GiantSwing,
    Flyaway,
    Layout,
    KongSpring,
    ReleaseMove,
    Twist,
}

public sealed record AgilityRow(
    int Rating,
    string Label,
    float MoveSpeed,        // multiplier on ground speeds
    float SprintSpeed,      // extra multiplier on ground speed while sprinting
    float AirControl,       // multiplier on air steering
    float ManeuverTime,     // multiplier on maneuver durations (below 1 = faster)
    float VaultHeight,      // tallest obstacle that can be vaulted, metres
    float StepUpHeight,     // tallest block stepped onto without a jump, metres
    float MantleMaxHeight,  // reach: ledge height above the feet at the moment of the grab; 0 = cannot mantle
    float WallClimbHeight,  // metres gained by running up a wall
    float BalanceSpeed,     // fastest pace along a beam, m/s
    float RollMomentum,     // fraction of landing speed kept as forward boost when rolling
    float DashCooldown,     // seconds between dashes
    int WallKicks,          // wall jumps allowed per airtime (each on a different wall)
    int AirDashes,          // dashes allowed per airtime
    float SlideTime,        // seconds a slide lasts
    float WallRunTime,      // seconds one wall-run lasts
    int WallRuns,           // wall-runs allowed per airtime (each on a different wall)
    float LedgeJumpReach,   // metres a ledge-to-ledge jump covers
    float GripTime,         // seconds of hanging before the hands give out
    float Clumsiness,       // 1 = falls over its own feet, 0 = steady
    IReadOnlySet<Maneuver> Unlocked
)
{
    public bool Has(Maneuver m) => Unlocked.Contains(m);
}

public static class AgilityTable
{
    public const int Min = 1;
    public const int Max = 20;
    public const int Normal = 8;

    private static readonly AgilityRow[] _rows = Build();

    public static AgilityRow Get(int rating) => _rows[Math.Clamp(rating, Min, Max) - 1];

    // Lowest rating that does the move reliably
    public static int UnlockRating(Maneuver m)
    {
        foreach (var row in _rows) if (row.Has(m)) return row.Rating;
        return Max;
    }

    public static AgilityRow Default => Get(Normal);

    private static AgilityRow[] Build()
    {
        var rows = new AgilityRow[Max];
        for (int r = Min; r <= Max; r++)
        {
            int d = r - Normal; // -7 .. +12

            var unlocked = new HashSet<Maneuver> { Maneuver.Vault };
            if (r >= 4) unlocked.Add(Maneuver.ZipLine);
            if (r >= 5) unlocked.Add(Maneuver.LedgeGrab);
            if (r >= 6) unlocked.Add(Maneuver.Mantle);
            if (r >= 7) unlocked.Add(Maneuver.Slide);
            if (r >= 7) unlocked.Add(Maneuver.PoleClimb);
            if (r >= 8) unlocked.Add(Maneuver.PrecisionJump);
            if (r >= 8) unlocked.Add(Maneuver.BarSwing);
            if (r >= 9) unlocked.Add(Maneuver.Roll);
            if (r >= 10) unlocked.Add(Maneuver.WallKick);
            if (r >= 10) unlocked.Add(Maneuver.LedgeJump);
            if (r >= 10) unlocked.Add(Maneuver.CatLeap);
            if (r >= 10) unlocked.Add(Maneuver.TicTac);
            if (r >= 11) unlocked.Add(Maneuver.CornerSwing);
            if (r >= 11) unlocked.Add(Maneuver.WallRun);
            if (r >= 12) unlocked.Add(Maneuver.Dash);
            if (r >= 9) unlocked.Add(Maneuver.WallClimb);
            if (r >= 12) unlocked.Add(Maneuver.RoundOff);
            if (r >= 12) unlocked.Add(Maneuver.WallSpin);
            if (r >= 13) unlocked.Add(Maneuver.FrontFlip);
            if (r >= 13) unlocked.Add(Maneuver.Backflip);
            if (r >= 14) unlocked.Add(Maneuver.SideAerial);
            if (r >= 6) unlocked.Add(Maneuver.Cartwheel);
            if (r >= 9) unlocked.Add(Maneuver.Handstand);
            if (r >= 10) unlocked.Add(Maneuver.OneHandCartwheel);
            if (r >= 10) unlocked.Add(Maneuver.KipUp);
            if (r >= 11) unlocked.Add(Maneuver.Handspring);
            if (r >= 13) unlocked.Add(Maneuver.Flyaway);
            if (r >= 13) unlocked.Add(Maneuver.Layout);
            if (r >= 14) unlocked.Add(Maneuver.KongSpring);
            if (r >= 15) unlocked.Add(Maneuver.ReleaseMove);
            if (r >= 16) unlocked.Add(Maneuver.Twist);
            if (r >= 14) unlocked.Add(Maneuver.GiantSwing);
            if (r >= 15) unlocked.Add(Maneuver.Webster);

            rows[r - 1] = new AgilityRow(
                Rating: r,
                Label: LabelFor(r),
                // Nonlinear speed curve, anchored: shallow below 12, steep above it, top end kept.
                // Run on the demo's 5.5 m/s base: 3.96 at 1, 5.06 at 8, 5.78 at 12, 7.48 at 20.
                MoveSpeed: Curve(r, (1, 0.72f), (8, 0.92f), (12, 1.05f), (16, 1.20f), (20, 1.36f)),
                // Sprint multiplier peaks mid-range and eases off, so total sprint (5.5 base) is
                // 5.46 at 1, 7.19 at 8, 7.97 at 12, 9.50 at 20: the top end stays human.
                SprintSpeed: Curve(r, (1, 1.38f), (8, 1.42f), (12, 1.38f), (16, 1.32f), (20, 1.27f)),
                AirControl: 1f + 0.06f * d,                             // 0.58 .. 1.72
                // Maneuver durations: 1.45 at 1, 1.18 at 8 (the cadence anchor), 0.95 at 12, 0.52 at 20.
                ManeuverTime: Curve(r, (1, 1.45f), (4, 1.32f), (8, 1.18f), (12, 0.95f), (16, 0.70f), (20, 0.52f)),
                VaultHeight: 0.8f + 0.03f * (r - 1),                    // 0.80 .. 1.37 m
                StepUpHeight: 0.3f + 0.03f * (r - 1),                   // 0.30 .. 0.87 m; 0.51 at 8, so the BuildingModule's 0.5 m steps are walked up
                MantleMaxHeight: r >= 6 ? 0.9f + 0.05f * (r - 6) : 0f,  // 0.90 .. 1.60 m
                WallClimbHeight: r >= 9 ? 2.1f + 0.05f * (r - 9) : 0f,  // 2.10 .. 2.65 m
                BalanceSpeed: r <= 8 ? 0.7f + 0.1f * (r - 1) : 1.4f + 0.3f * (r - 8), // 0.7 .. 5.0 m/s
                RollMomentum: r >= 9 ? 0.02f * (r - 8) : 0f,            // 0.02 .. 0.24
                DashCooldown: r >= 12 ? 1.5f - 0.1f * (r - 12) : 0f,    // 1.5 .. 0.7 s
                WallKicks: r >= 18 ? 3 : r >= 14 ? 2 : r >= 10 ? 1 : 0,
                AirDashes: r >= 20 ? 3 : r >= 16 ? 2 : r >= 12 ? 1 : 0,
                SlideTime: r >= 7 ? 0.7f + 0.03f * (r - 7) : 0f,        // 0.70 .. 1.09 s
                WallRunTime: r >= 11 ? 0.55f + 0.05f * (r - 11) : 0f,     // 0.55 .. 1.0 s
                WallRuns: r >= 19 ? 3 : r >= 15 ? 2 : r >= 11 ? 1 : 0,
                LedgeJumpReach: r >= 10 ? 1.6f + 0.08f * (r - 10) : 0f, // 1.6 .. 2.4 m
                GripTime: 2f * MathF.Pow(1.25f, r - 1),                 // 2 s at 1, 10 s at 8, 139 s at 20
                Clumsiness: Math.Max(0f, (Normal - r) / 7f),            // 1.0 .. 0 at rating 8
                Unlocked: unlocked
            );
        }
        return rows;
    }

    // Piecewise-linear through anchor ratings, so the shape of the curve is read off the anchors.
    private static float Curve(int r, params (int Rating, float Value)[] anchors)
    {
        for (int i = 1; i < anchors.Length; i++)
        {
            var (r1, v1) = anchors[i];
            if (r > r1) continue;
            var (r0, v0) = anchors[i - 1];
            return v0 + (v1 - v0) * (r - r0) / (r1 - r0);
        }
        return anchors[^1].Value;
    }

    private static string LabelFor(int r) => r switch
    {
        <= 3 => "Ponderous",
        <= 6 => "Sluggish",
        <= 9 => "Normal",
        <= 13 => "Agile",
        <= 17 => "Acrobatic",
        _ => "Phantom",
    };
}
