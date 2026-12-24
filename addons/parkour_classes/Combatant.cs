using System;
using Godot;

namespace ParkourClasses;

// Someone who can fight and be hit. A child of the body, at its feet. The host calls Tick every physics frame.
[GlobalClass]
public partial class Combatant : Node3D
{
    public const string Group = "combatants";
    public const uint FighterLayer = 4;     // physics layer 3. Not layer 1: the motor climbs and vaults whatever is on that

    [Export] public CharacterBody3D Body { get; set; }      // defaults to the parent
    [Export] public int Team { get; set; }
    [Export] public float MaxHealth { get; set; } = 100f;
    [Export] public float Radius { get; set; } = 0.35f;
    [Export] public float Weight { get; set; } = 1f;               // heavy ones are hard to push and stagger, and push harder
    [Export] public float StaminaRegrowth { get; set; } = 24f;      // per second
    [Export] public float GuardRegrowth { get; set; } = 8f;
    [Export] public float GuardBreakStun { get; set; } = 0.9f;
    [Export] public CharacterStats Stats { get; set; } = new();     // strength, endurance, wisdom, charisma

    public float Health { get; set; } = 100f;
    public float Stamina { get; set; } = 100f;
    public bool Guarding { get; set; }
    public Sword Sword { get; set; }                // with one drawn, only its blade stops a blow
    public bool Resting { get; set; } = true;       // false stops stamina growing back

    // Seconds left of each
    public float Stunned { get; set; }
    public float Invulnerable { get; set; }
    public float Marked { get; set; }               // takes more damage
    public float Buffed { get; set; }               // deals more damage

    public float Exposed { get; set; }              // off balance after a shove: blows hurt far more
    public float Floored { get; set; }              // on their back after a throw. For the body's owner to show and to get up from
    public bool FaceDown { get; set; }              // on their front instead
    public float Yielded { get; set; }              // has given up for now
    public bool Armed { get; set; }                 // has a blade that can be taken away
    public ParkourWeapons.WeaponItem Holding { get; set; }     // which one. Null is a knife of no note
    public float BlowIn { get; set; }               // seconds until the attack it is winding up lands. 0 when it isn't

    // Little enough left that this one could talk them out of fighting
    public bool Cows(Combatant other) => other.Health < other.MaxHealth * Stats.YieldBelow;

    // Balance. Heavy blows wear it down, and at nothing they stagger: open to a finisher until it is back
    public float Poise { get; set; } = CombatRules.PoisePool;
    public float MostPoise => CombatRules.PoisePool * Mathf.Sqrt(Weight);
    public float Breathless { get; set; }           // seconds until stamina grows back again
    public float Fooled { get; private set; }       // seconds left of guarding against a blow that isn't coming
    private float _wary;
    public const float WindedStun = 0.9f, Wary = 2.5f;

    // Falls for a feint, but not twice running
    public bool Fool(float seconds)
    {
        if (!IsAlive || Stunned > 0f || HeldBy != null || _wary > 0f) return false;
        (Fooled, _wary) = (seconds, seconds + Wary);
        return true;
    }

    // Loses this much breath. The last of it leaves them bent over
    public void Wind(float stamina)
    {
        Breathless = Mathf.Max(Breathless, 1.5f);
        if (Stamina <= 0f || (Stamina = Mathf.Max(0f, Stamina - stamina)) > 0f) return;
        Stunned = Mathf.Max(Stunned, WindedStun);
        Guarding = false;
    }

    public float Armour { get; set; }               // blows with less poise than this don't interrupt or unbalance
    public float Staggered { get; private set; }

    // Seconds left of each, as above
    public float Parrying { get; set; }             // turns aside one attack from the front
    public float Slowed { get; set; }
    public float Rooted { get; set; }
    public float Hasted { get; set; }
    public float Burning { get; set; }
    public float Lured { get; set; }                // drawn to a noise. Players needn't mind it
    public Vector3 LuredTo { get; set; }

    public float Shield { get; set; }               // taken before health
    public float Height { get; set; } = 1.8f;       // how tall it stands just now, for what passes over the low
    public float Pace => Rooted > 0f ? 0f : (Slowed > 0f ? CombatRules.SlowPace : 1f) * (Hasted > 0f ? CombatRules.HastePace : 1f);
    private float _burn;

    public bool Hidden { get; set; }                // opponents shouldn't notice it from a distance

    public Combatant HeldBy { get; set; }
    public bool Carried { get; set; }               // held or thrown: something else moves the body, so the host shouldn't

    // While someone else moves this body about: where its model should be (feet at the origin, facing +Z), and how far it is there
    public Transform3D HeldPose { get; set; }
    public float HeldPoseWeight { get; set; }
    public string HeldClip { get; set; } = "";      // what its limbs do in the meantime. Empty is up to the host

    public bool IsAlive => Health > 0f;
    public Vector3 Facing => new Vector3(-Body.GlobalBasis.Z.X, 0f, -Body.GlobalBasis.Z.Z).Normalized();
    public Vector3 Push { get; private set; }       // knockback, for the host to add to its own velocity

    public event Action<HitInfo, HitResult, float> Struck;      // the last is the damage taken
    public event Action<HitInfo> Parried;
    public event Action Died;

    public override void _EnterTree()
    {
        Body ??= GetParent() as CharacterBody3D;
        AddToGroup(Group);
    }

    public override void _Ready() => (Health, Poise) = (MaxHealth, MostPoise);

    public HitResult Take(HitInfo hit)
    {
        if (!IsAlive || (hit.Source != null && hit.Source != this && hit.Source.Team == Team)) return HitResult.None;
        if (Invulnerable > 0f) { Struck?.Invoke(hit, HitResult.Evaded, 0f); return HitResult.Evaded; }

        Vector3 here = Body.GlobalPosition, from = hit.Source?.Body.GlobalPosition ?? here - hit.Direction;
        var (blade, turned) = hit.Swept || hit.Unblockable || Sword is not { Drawn: true } ? default : Sword.Answer(hit);
        if ((Parrying > 0f && !hit.Unblockable && CombatRules.GuardCovers(from, here, Facing)) || turned)
        {
            Parrying = 0f;
            if (!hit.Ranged) hit.Source?.Unbalance(CombatRules.ParryPoise, hit.Recover + CombatRules.ParryStun);
            Parried?.Invoke(hit);
            Struck?.Invoke(hit, HitResult.Evaded, 0f);
            return HitResult.Evaded;
        }
        bool blocked = hit.OnBlade || blade || (Guarding && !hit.Unblockable && !(hit.Drain > 0f && Fooled > 0f) && CombatRules.GuardCovers(from, here, Facing));
        float damage = hit.OnBlade ? 0f : CombatRules.Damage(hit, CombatRules.IsBehind(from, here, Facing), blocked, hit.Source is { Buffed: > 0f }, Marked > 0f);
        if (Exposed > 0f) damage = Mathf.Round(damage * CombatRules.ExposedMult);
        float soaked = Mathf.Min(Shield, damage);
        (Shield, damage) = (Shield - soaked, damage - soaked);
        Health = Mathf.Max(hit.NeverKills ? 1f : 0f, Health - damage);
        Push = new Vector3(hit.Direction.X, 0f, hit.Direction.Z).Normalized() * hit.Knockback * (blocked ? 0.4f : 1f) * (hit.Source?.Weight ?? 1f) / Weight;
        if (blocked)
        {
            Stamina = Mathf.Max(0f, Stamina - hit.Damage * CombatRules.BlockStamina);
            if (Stamina <= 0f) { Guarding = false; Stunned = Mathf.Max(Stunned, GuardBreakStun); }
        }
        else
        {
            float stun = hit.Poise > 0f && hit.Poise < Armour ? 0f : CombatRules.StunOn(Weight, hit.Stun, damage);
            Stunned = Mathf.Max(Stunned, stun);
            if (hit.Poise >= Armour) Unbalance(hit.Poise, 0f);
            Slowed = Mathf.Max(Slowed, hit.Slow);
            Rooted = Mathf.Max(Rooted, hit.Root);
            Burning = Mathf.Max(Burning, hit.Burn);
            if (hit.Floor > 0f) (Floored, Stunned) = (Mathf.Max(Floored, hit.Floor), Mathf.Max(Stunned, hit.Floor));
            if (stun > 0f) Guarding = false;
        }
        if (hit.Drain > 0f) Wind(hit.Drain * (blocked ? 0.5f : 1f));
        var result = blocked ? HitResult.Blocked : HitResult.Hit;
        Struck?.Invoke(hit, result, damage);
        if (!IsAlive) { Guarding = false; Died?.Invoke(); }
        return result;
    }

    // Pushed back this fast, m/s, and nothing else
    public void Shove(Vector3 way, float speed) => Push = (way with { Y = 0f }).Normalized() * speed / Weight;

    // Takes this much balance away and stuns this long, damage or not
    public void Unbalance(float poise, float stun)
    {
        Stunned = Mathf.Max(Stunned, stun);
        if (stun > 0f) Guarding = false;
        if (Staggered > 0f || poise <= 0f || (Poise -= poise) > 0f) return;
        Staggered = CombatRules.StaggerTime;
        Stunned = Mathf.Max(Stunned, Staggered);
        Guarding = false;
    }

    public void Heal(float amount) { if (IsAlive) Health = Mathf.Min(MaxHealth, Health + amount); }

    // Harm that is no one's attack, such as a fall. Nothing blocks it.
    public void Suffer(float damage)
    {
        if (!IsAlive || damage <= 0f) return;
        Health = Mathf.Max(0f, Health - damage);
        if (!IsAlive) { Guarding = false; Died?.Invoke(); }
    }

    // The last move can cost more than is left, but not twice what is left.
    public bool Spend(float stamina)
    {
        stamina *= Stats.StaminaCost;
        if (Stamina < stamina * 0.5f) return false;
        Stamina = Mathf.Max(0f, Stamina - stamina);
        return true;
    }

    public void Tick(float dt)
    {
        Push *= Mathf.Exp(-8f * dt);
        if (Push.LengthSquared() < 0.01f) Push = Vector3.Zero;
        Stunned = Mathf.Max(0f, Stunned - dt);
        Invulnerable = Mathf.Max(0f, Invulnerable - dt);
        Marked = Mathf.Max(0f, Marked - dt);
        Buffed = Mathf.Max(0f, Buffed - dt);
        Exposed = Mathf.Max(0f, Exposed - dt);
        Floored = Mathf.Max(0f, Floored - dt);
        Parrying = Mathf.Max(0f, Parrying - dt);
        Slowed = Mathf.Max(0f, Slowed - dt);
        Rooted = Mathf.Max(0f, Rooted - dt);
        Hasted = Mathf.Max(0f, Hasted - dt);
        Lured = Mathf.Max(0f, Lured - dt);
        Breathless = Mathf.Max(0f, Breathless - dt);
        Fooled = Mathf.Max(0f, Fooled - dt);
        _wary = Mathf.Max(0f, _wary - dt);
        if (Staggered > 0f) { if ((Staggered = Mathf.Max(0f, Staggered - dt)) <= 0f) Poise = MostPoise; }
        else Poise = Mathf.Min(MostPoise, Poise + CombatRules.PoiseRegrowth * dt);
        if (Burning > 0f)
        {
            Burning = Mathf.Max(0f, Burning - dt);
            if ((_burn += dt) >= CombatRules.BurnEvery) { _burn = 0f; Suffer(CombatRules.BurnDamage); }
        }
        Yielded = Mathf.Max(0f, Yielded - dt);
        if (HeldBy == null) HeldPoseWeight = Mathf.MoveToward(HeldPoseWeight, 0f, dt * 3.5f);
        if (Resting && Breathless <= 0f && IsAlive) Stamina = Mathf.Min(100f, Stamina + (Guarding ? GuardRegrowth : StaminaRegrowth) * Stats.Regrowth * dt);
    }

    public void Restore()
    {
        Health = MaxHealth;
        Stamina = 100f;
        Guarding = false;
        Resting = true;
        Stunned = Invulnerable = Marked = Buffed = Exposed = Floored = Yielded = BlowIn = 0f;
        FaceDown = false;
        Parrying = Slowed = Rooted = Hasted = Lured = Burning = Staggered = Shield = 0f;
        Poise = MostPoise;
        HeldPoseWeight = 0f;
        Push = Vector3.Zero;
    }
}
