using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

public enum BodyZone { Head, Torso, LeftArm, RightArm, LeftLeg, RightLeg }

// How harsh it all is, for everyone. As it stands these are Iron Sparrow's numbers; for most, 1 is the usual and 0 is none of it
public sealed class WoundRules
{
    public float HeadDamage { get; set; } = 2f;         // of the overall health a hit there costs. The torso is 1
    public float LimbDamage { get; set; } = 0.6f;
    public float Toughness { get; set; } = 1f;          // how much each part takes before it is crippled
    public float BleedChance { get; set; } = 1f;
    public float BloodLoss { get; set; } = 1f;
    public float BreakChance { get; set; } = 1f;
    public float Handicap { get; set; } = 1f;           // how much hurt arms, legs and heads hold their owner back
    public float Healing { get; set; } = 1f;

    public bool LimpLimbs { get; set; } = true;         // a broken arm or leg hangs loose, whatever its owner is doing
    public float Floppiness { get; set; } = 1f;         // how loosely
    public bool Crawl { get; set; } = true;             // no one stands on two broken legs
    public int CrawlLegs { get; set; } = 2;             // how many broken it takes
    public float CrawlSpeed { get; set; } = 1f;
    public bool PlayerToo { get; set; }                 // the last few are for the player as well
    public float LockTime { get; set; } = 1f;           // how long a joint lock or a choke takes
}

// What one hit did to one part. Bled is a new bleed, 1 light, 2 heavy
public readonly record struct Injury(BodyZone Zone, float Damage, bool Cut, int Bled, bool Broke);

// The state of each part of a body: its own health, whether it bleeds, whether it is broken. Overall health stays with the
// Combatant. No nodes involved. The rules are Iron Sparrow's (src/game/wounds.js); what differs is noted.
public sealed class Wounds
{
    public static bool Enabled { get; set; } = true;            // false is one health bar for the whole body, for everyone
    public static WoundRules Rules { get; set; } = new();
    public static Func<float> Roll { get; set; } = GD.Randf;    // 0 to 1

    public const int Count = 6;
    public static readonly BodyZone[] All = Enum.GetValues<BodyZone>(), Arms = [BodyZone.LeftArm, BodyZone.RightArm], Legs = [BodyZone.LeftLeg, BodyZone.RightLeg];
    private static readonly string[] Names = ["head", "torso", "left arm", "right arm", "left leg", "right leg"];
    private static readonly float[] Most = [40f, 100f, 50f, 50f, 60f, 60f];
    private static readonly float[] Odds = [0.09f, 0.45f, 0.1f, 0.1f, 0.13f, 0.13f];    // where an attack that isn't aimed lands
    private static readonly float[] Shares = [0.05f, 0.35f, 0.1f, 0.1f, 0.2f, 0.2f];    // of a hit that covers the body

    // Health lost per second. With nothing to dress a wound with, a heavy bleed eases to a light one and that one clots
    private static readonly float[] BleedCosts = [0f, 0.6f, 2.4f];
    public const float HeavyTime = 10f, ClotTime = 20f, MendRate = 3f;

    private readonly float[] _health = (float[])Most.Clone();
    private readonly int[] _bleed = new int[Count];
    private readonly float[] _clot = new float[Count], _hitAgo = [9f, 9f, 9f, 9f, 9f, 9f];
    private readonly bool[] _broken = new bool[Count];

    public event Action<string> Worsened;       // "Broken left leg"
    public event Action<Injury> Hurt;

    public static string Name(BodyZone zone) => Names[(int)zone];
    public static bool IsLimb(BodyZone zone) => zone >= BodyZone.LeftArm;
    public float Health(BodyZone zone) => _health[(int)zone] / Most[(int)zone];     // 0 to 1
    public int Bleed(BodyZone zone) => _bleed[(int)zone];                           // 0, 1 light, 2 heavy
    public bool Broken(BodyZone zone) => _broken[(int)zone];
    public bool JustHit(BodyZone zone) => _hitAgo[(int)zone] < 0.4f;
    public bool Crippled(BodyZone zone) => _health[(int)zone] <= 0f;
    public bool Bleeding => Array.Exists(_bleed, b => b > 0);

    // Limbs out of action, 0 to 2
    private int Out(BodyZone[] pair) { int n = 0; foreach (var z in pair) if (Crippled(z) || Broken(z)) n++; return Enabled && Rules.Handicap > 0f ? n : 0; }
    public int ArmsHurt => Out(Arms);
    public int LegsHurt => Out(Legs);
    public bool Dazed => Enabled && Rules.Handicap > 0f && Crippled(BodyZone.Head);

    public float Pace => 1f - Rules.Handicap * (LegsHurt switch { 0 => 0f, 1 => 0.3f, _ => 0.5f });
    public float Force => 1f - 0.2f * Rules.Handicap * ArmsHurt;                                                // of blows struck with the hands
    public float Unsteady => 1f + Rules.Handicap * ((ArmsHurt switch { 0 => 0f, 1 => 0.8f, _ => 1.5f }) + (Dazed ? 0.6f : 0f));  // times the spread of a shot
    public float Fumble => 1f + 0.3f * Rules.Handicap * ArmsHurt;                                               // times how long a reload takes

    // What a hit there costs in overall health, for each point of damage
    public float Costs(BodyZone zone) => (zone == BodyZone.Head ? Rules.HeadDamage : IsLimb(zone) ? Rules.LimbDamage : 1f) * (zone == BodyZone.Head && Dazed ? 1.5f : 1f);

    public static BodyZone Any()
    {
        float r = Roll();
        foreach (var z in All) if ((r -= Odds[(int)z]) <= 0f) return z;
        return BodyZone.Torso;
    }

    // The part at a point on a body 1.8 m tall that stands upright facing -Z, feet at the origin
    public static BodyZone At(Vector3 p) => p.Y > 1.47f ? BodyZone.Head
        : p.Y < 0.85f ? (p.X >= 0f ? BodyZone.RightLeg : BodyZone.LeftLeg)
        : Mathf.Abs(p.X) > 0.19f ? (p.X >= 0f ? BodyZone.RightArm : BodyZone.LeftArm) : BodyZone.Torso;

    // The other way round
    public static Vector3 Middle(BodyZone zone) => zone switch
    {
        BodyZone.Head => new(0f, 1.62f, 0f), BodyZone.Torso => new(0f, 1.2f, 0f),
        BodyZone.LeftArm => new(-0.28f, 1.15f, 0f), BodyZone.RightArm => new(0.28f, 1.15f, 0f),
        BodyZone.LeftLeg => new(-0.12f, 0.5f, 0f), _ => new(0.12f, 0.5f, 0f),
    };

    // Shares damage out over these parts. Cuts can bleed; blows and falls only break. A fall breaks limbs more easily.
    public void Take(float damage, BodyZone[] on, bool cuts, bool fall)
    {
        float whole = 0f;
        foreach (var z in on) whole += Shares[(int)z];
        foreach (var z in on)
        {
            int i = (int)z;
            float share = damage * Shares[i] / whole;
            if (share <= 0f) continue;
            bool was = Crippled(z), whole_ = !_broken[i];
            int bled = _bleed[i];
            _health[i] = Mathf.Max(0f, _health[i] - share / Rules.Toughness);
            _hitAgo[i] = 0f;
            if (cuts) Cut(z, share);
            if (IsLimb(z) && !_broken[i])
            {
                float odds = Rules.BreakChance <= 0f ? 0f : Crippled(z) ? 1f : Rules.BreakChance * (fall ? (share >= 5f ? Mathf.Min(0.8f, share / 30f) : 0f) : share >= 20f ? Mathf.Min(0.35f, 0.08f + (share - 20f) / 50f) : 0f);
                if (odds >= 1f || (odds > 0f && Roll() < odds)) { _broken[i] = true; Worsened?.Invoke($"Broken {Name(z)}"); }
            }
            else if (!was && Crippled(z)) Worsened?.Invoke($"Crippled {Name(z)}");
            Hurt?.Invoke(new Injury(z, share, cuts, _bleed[i] > bled ? _bleed[i] : 0, whole_ && _broken[i]));
        }
    }

    // A lock forced past what the joint can take. This breaks it even with body parts switched off
    public bool Break(BodyZone zone)
    {
        int i = (int)zone;
        if (!IsLimb(zone) || _broken[i]) return false;
        float left = _health[i];
        (_health[i], _hitAgo[i], _broken[i]) = (0f, 0f, true);
        Worsened?.Invoke($"Broken {Name(zone)}");
        Hurt?.Invoke(new Injury(zone, left, false, 0, true));
        return true;
    }

    public int BrokenOf(BodyZone[] zones) { int n = 0; foreach (var z in zones) if (Broken(z)) n++; return n; }

    private void Cut(BodyZone zone, float damage)
    {
        float heavy = damage >= 15f ? Mathf.Min(0.45f, 0.1f + (damage - 15f) / 60f) * Rules.BleedChance : 0f, light = damage >= 5f ? Mathf.Min(0.45f, damage / 45f) * Rules.BleedChance : 0f, r = Roll();
        int bleed = r < heavy ? 2 : r < heavy + light ? 1 : 0, i = (int)zone;
        if (bleed <= _bleed[i]) return;
        (_bleed[i], _clot[i]) = (bleed, 0f);
        Worsened?.Invoke($"{(bleed == 2 ? "Heavy" : "Light")} bleed: {Name(zone)}");
    }

    // The overall health lost to bleeding in this time
    public float Tick(float dt)
    {
        float lost = 0f;
        for (int i = 0; i < Count; i++)
        {
            _hitAgo[i] += dt;
            if (_bleed[i] == 0) continue;
            lost += BleedCosts[_bleed[i]] * Rules.BloodLoss * dt;
            if ((_clot[i] += dt) >= (_bleed[i] == 2 ? HeavyTime : ClotTime)) { _bleed[i]--; _clot[i] = 0f; }
        }
        return lost;
    }

    // Grows back, though not while anything bleeds. Unlike Iron Sparrow's, a crippled part does too, and a break is mended once it is whole.
    public void Mend(float dt)
    {
        if (Bleeding) return;
        for (int i = 0; i < Count; i++)
            if ((_health[i] = Mathf.Min(Most[i], _health[i] + MendRate * Rules.Healing * dt)) >= Most[i]) _broken[i] = false;
    }

    // Bandaged: nothing bleeds any more. Splinted too, the breaks hold
    public void Dress(bool splint)
    {
        for (int i = 0; i < Count; i++)
        {
            (_bleed[i], _clot[i]) = (0, 0f);
            if (splint) _broken[i] = false;
        }
    }

    public void Reset()
    {
        for (int i = 0; i < Count; i++) (_health[i], _bleed[i], _clot[i], _broken[i], _hitAgo[i]) = (Most[i], 0, 0f, false, 9f);
    }

    // The worst first: "Heavy bleed: left leg, broken right arm". Empty when nothing is wrong
    public string Summary()
    {
        var bits = new List<string>();
        foreach (var z in All) if (Bleed(z) == 2) bits.Add($"heavy bleed: {Name(z)}");
        foreach (var z in All) if (Broken(z)) bits.Add($"broken {Name(z)}"); else if (Crippled(z)) bits.Add($"crippled {Name(z)}");
        foreach (var z in All) if (Bleed(z) == 1) bits.Add($"light bleed: {Name(z)}");
        string all = string.Join(", ", bits);
        return all == "" ? "" : char.ToUpper(all[0]) + all[1..];
    }
}
