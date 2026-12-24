using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// A round shield and nothing else. It stops blows outright where it is held, bashes, charges, slams, and flies from foe to foe and home again.
// Every move is on its own: a method, its cooldown and its reason for not working. All they share is where the shield is.
public class ShieldbearerKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Shieldbearer", 8, 1f, MoveSet.All, [], 125f, 1.35f)
    {
        Shirt = new(0.62f, 0.95f, 0.78f),
        Learns = new() { [ParkourWeapons.WeaponFamily.Unarmed] = 1.25f },
    };

    public override KitAction[] Actions { get; } =
    [
        new("shield_bash", PadSlot.X), new("shield_rim", PadSlot.Y), new("shield_charge", PadSlot.B), new("shield_throw", PadSlot.RT),
        new("shield_raise", PadSlot.LT), new("shield_roll", PadSlot.RB), new("shield_slam", PadSlot.LB),
    ];

    public const float ChargeTime = 0.36f, ChargeDistance = 4.6f, ChargeCooldown = 4f, SlamRadius = 2.6f, SlamCooldown = 5f;
    private const float ChainTime = 0.75f, Rearm = 0.3f, ChargeCost = 15f, RimCost = 15f, SlamCost = 15f;
    private const string Fists = ParkourWeapons.WeaponFamiliarity.Unarmed;

    private static readonly Strike
        Boss = new(1.45f, 1.5f, 7f, 0.08f, 0.17f) { Left = true, Poise = 10f, Knockback = 2f, Weapon = Fists },
        Backhand = new(1.55f, 2.4f, 8f, 0.09f, 0.2f) { Left = true, Across = true, Poise = 10f, Knockback = 2.5f, Weapon = Fists },
        Shove = new(1.6f, 1.7f, 10f, 0.13f, 0.32f) { Left = true, Poise = 25f, Knockback = 9f, Stun = 0.35f, Weapon = Fists, Xp = 15f },
        RimBlow = new(1.6f, 1.3f, 20f, 0.3f, 0.36f) { Left = true, Across = true, Poise = 45f, Knockback = 3f, Stun = 0.4f, Weapon = Fists, Xp = 25f },
        Jab = new(1.25f, 1.2f, 6f, 0.07f, 0.16f) { Poise = 5f, Weapon = Fists },
        // These reach nobody themselves: they are the arm behind a slam and a throw
        SlamArm = new(-1f, 1f, 0f, 0.24f, 0.38f) { Left = true },
        ThrowArm = new(-1f, 1f, 0f, 0f, 0.26f) { Left = true, Across = true, Moving = true };

    // ---- Shared by every move: is the shield on the arm, or out there?

    private ThrownShield _thrown;
    public ThrownShield Thrown => GodotObject.IsInstanceValid(_thrown) && !_thrown.IsQueuedForDeletion() ? _thrown : null;
    public bool HasShield => Thrown == null && Host.Disarmed <= 0f;
    private const string Out = "The shield is out. Call it back first";

    public override void Equip() => Self.Parried += OnPerfect;

    public override void Unequip()
    {
        Self.Parried -= OnPerfect;
        Thrown?.QueueFree();
        (_thrown, _charging, IsRaised) = (null, 0f, false);
        Uncover();
    }

    public override void Exit() => (_chain, _charging, IsRaised) = (0, 0f, false);

    public override bool TriggersInMotion => true;
    public override KitProp Prop => HasShield ? KitProp.Shield : KitProp.None;
    public override KitPose Pose => IsRaised || IsCharging ? new(KitPoseKind.Shield, IsLow && !IsCharging ? 0f : 1f) : default;
    public override bool Aims => IsRaised;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => !HasShield ? "Punch" : _chain == 2 ? "Shove" : "Shield bash",
        PadSlot.RB => "Dodge roll",
        PadSlot.RT => HasShield ? "Throw shield" : "Call it back",
        _ when !HasShield => "",
        PadSlot.Y => "Rim strike",
        PadSlot.B => "Shield charge",
        PadSlot.LB => "Shield slam",
        PadSlot.LT => "Raise shield (hold)",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Shield bash, 3-hit chain"), (PadSlot.Y, "Rim strike"), (PadSlot.B, "Shield charge, a dive in the air"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "Shield slam"), (PadSlot.LT, "Raise shield (hold)"), (PadSlot.RT, "Throw shield")),
        PadLayer.Of("Out", "while the shield is out", (PadSlot.X, "Punch"), (PadSlot.RT, "Call it back")),
    ];

    public override string SheetNote => $"Look down to guard the legs. {PadLayout.Name(PadSlot.LT, true)} and {PadLayout.Name(PadSlot.RT, true)} work in every parkour move";

    public override string Status => (Thrown switch { null => IsRaised ? IsWhole ? "Shield up" : IsLow ? "Shield low" : "Shield high" : $"Chain {_chain + 1}/3", { IsDown: true } => "Shield on the ground", _ => "Shield out" })
        + $"   {Cooling("charge", "slam")}";

    protected override string WhyNot(string action) => action switch
    {
        "shield_throw" => Thrown is { IsReturning: true } ? "The shield is on its way back" : "",
        "shield_bash" => "",
        _ when !HasShield => Out,
        "shield_charge" => Wait("Charge", "charge"),
        "shield_slam" => !Ready("slam") ? Wait("Slam", "slam") : !Self.Body.IsOnFloor() ? "Needs the ground to slam" : "",
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        if (_chainLeft > 0f && (_chainLeft -= dt) <= 0f) _chain = 0;
        if (Dodge("shield_roll", wishDir, d => Host.Motor.TryDodgeRoll(d, 3.5f), 0.24f)) { _charging = 0f; IsRaised = false; return; }
        Charging(dt);
        Raise(dt);
        if (Thrown is { IsReturning: false } && Pressed("shield_throw")) Recall();
        else if (HasShield && CanActAnywhere && Pressed("shield_throw")) Throw();
        if (!Host.CanAct || IsCharging) return;

        if (Pressed("shield_bash")) Bash();
        else if (HasShield && Pressed("shield_rim")) RimStrike();
        else if (HasShield && Ready("charge") && Pressed("shield_charge")) Charge();
        else if (HasShield && Ready("slam") && Self.Body.IsOnFloor() && Pressed("shield_slam")) Slam();
    }

    // ---- Raise shield: stops what it is held in front of. Raised just in time, it turns the blow aside, or sends a shot back

    public bool IsRaised { get; private set; }
    public bool IsLow => Host.Called is { } part ? part is BodyZone.LeftLeg or BodyZone.RightLeg : GrapplerKit.PartAt(Host.AimPitch) is BodyPart.Wrists or BodyPart.Ankles;
    public bool IsWhole => IsCharging || Self.Height < 1.5f || !ShieldRules.Aimed || !Wounds.Enabled;     // small enough behind it, or nothing to choose
    private float _lowered = 1f;      // seconds since the button was last held

    private void Raise(float dt)
    {
        bool held = Held("shield_raise"), able = HasShield && Self.Stunned <= 0f && Self.HeldBy == null && !Host.Motor.IsRolling;
        // It stays up through a bash, but not while it is swung by the rim
        IsRaised = held && able && (Striker.Current is null or { Left: true, Across: false, WindUp: <= 0.19f });
        if (IsRaised) Pressed("shield_raise");
        if (IsRaised && _lowered > Rearm) Self.Parrying = Mathf.Max(Self.Parrying, ShieldRules.PerfectWindow);
        _lowered = held ? 0f : _lowered + dt;
        Self.Guarding = IsRaised || IsCharging;
        Uncover();
        if (!Self.Guarding) return;
        Self.Struck += OnBlock;
        (Self.Covers, Self.Leak, Self.BlockCost) = (IsBehindIt, ShieldRules.Through, ShieldRules.Cost);
        Host.StayInCombat();
    }

    // Another way to guard, when moves are mixed, is not a shield
    private void Uncover()
    {
        Self.Struck -= OnBlock;
        (Self.Covers, Self.Leak, Self.BlockCost) = (null, CombatRules.BlockedDamage, 1f);
    }

    // High it covers the head, body and arms, low the body, arms and legs
    private bool IsBehindIt(HitInfo hit)
    {
        if (IsWhole) return true;
        BodyZone[] zones = hit.At is { } at ? [Self.ZoneAt(at) ?? BodyZone.Torso] : hit.On ?? [BodyZone.Torso];
        return Array.Exists(zones, z => IsLow ? z != BodyZone.Head : z is not (BodyZone.LeftLeg or BodyZone.RightLeg));
    }

    private Vector3 Face => Host.Chest + Self.Facing * 0.5f - Vector3.Up * (IsLow && !IsWhole ? 0.45f : 0f);

    private void OnBlock(HitInfo hit, HitResult result, float damage)
    {
        if (result != HitResult.Blocked) return;
        CombatFx.Burst(Self.Body.GetParent(), Face, CombatFx.Steel, 14, 3f, 0.08f);
        Host.Sound("clang", Face, -2f, 0.8f);
    }

    private void OnPerfect(HitInfo hit)
    {
        CombatFx.Ring(Self.Body.GetParent(), Face, 0.8f, CombatFx.Wind, 0.3f, Self.Facing);
        Host.Sound("ring", Face, 0f, 1.1f);
        Host.Say(hit.Ranged ? "Sent back" : "Perfect block");
        if (hit is { Ranged: true, Returns: false }) SendBack(hit);
    }

    private void SendBack(HitInfo hit)
    {
        Vector3 way = GodotObject.IsInstanceValid(hit.Source) ? (Area.Middle(hit.Source) - Face).Normalized() : -hit.Direction;
        Projectile.Fire(new Projectile
        {
            Source = Self, Velocity = way * 26f, Trail = CombatFx.Steel, Hit = new() { Damage = hit.Damage, Poise = hit.Poise, Knockback = hit.Knockback, Stun = hit.Stun },
            Struck = (shot, foe, result) => { CombatFx.Burst(shot.GetParent(), Area.Middle(foe), CombatFx.Steel); Host.Sound(result == HitResult.Hit ? "punch" : "clang", Area.Middle(foe), -2f, 1.2f); },
            Landed = (shot, at, normal, _) => CombatFx.Burst(shot.GetParent(), at, CombatFx.Steel, 12, 3f, 0.08f, normal),
        }, Face, CombatFx.Ball(CombatFx.Steel, 0.07f));
    }

    // ---- Shield bash: boss, backhand, shove. Fists while the shield is out

    private int _chain;
    private float _chainLeft;

    private void Bash()
    {
        Striker.Begin(!HasShield ? Jab with { Left = _chain == 1 } : _chain switch { 0 => Boss, 1 => Backhand, _ => Shove });
        (_chain, _chainLeft) = ((_chain + 1) % 3, ChainTime);
    }

    // ---- Rim strike: slow, from overhead, and it takes the balance out of them

    private void RimStrike() { if (Self.Spend(RimCost)) Striker.Begin(RimBlow); }

    // ---- Shield charge: a run behind the shield that knocks down whoever is in the way. Out of a jump, a dive at them

    public bool IsCharging => _charging > 0f;
    private float _charging;
    private readonly HashSet<Combatant> _bowled = new();

    private void Charge()
    {
        if (!Self.CanSpend(ChargeCost)) { Self.Spend(ChargeCost); return; }
        var foe = Ahead(ChargeDistance + 1f, 35f);
        if (!Self.Body.IsOnFloor()) _charging = FlyAt(foe, 11f, ChargeDistance) + 0.1f;
        else if (Host.Motor.TryDodgeStep(foe != null ? foe.Body.GlobalPosition - Self.Body.GlobalPosition : Self.Facing, ChargeDistance, ChargeTime)) _charging = ChargeTime;
        else { Host.Say("No room to charge"); return; }
        Self.Spend(ChargeCost);
        Cool("charge", ChargeCooldown);
        _bowled.Clear();
        Host.StayInCombat();
        Host.Sound("swing", Host.Chest, 0f, 0.6f);
    }

    private void Charging(float dt)
    {
        if (!IsCharging) return;
        if (Self.Stunned > 0f || Self.HeldBy != null) { _charging = 0f; return; }
        foreach (var foe in Area.Within(Self, Host.Chest + Self.Facing * 0.5f, 0.55f))
        {
            if (!_bowled.Add(foe)) continue;
            var result = foe.Take(new HitInfo { Source = Self, Direction = Self.Facing, Damage = 12f, Knockback = 7f, Poise = 50f, Floor = 1.2f, Recover = 0.2f, On = [BodyZone.Torso] });
            CombatFx.Burst(Self.Body.GetParent(), Area.Middle(foe), CombatFx.Steel, 20);
            Host.Sound(result == HitResult.Hit ? "slam" : "clang", Area.Middle(foe), -2f, 1.1f);
        }
        if ((_charging -= dt) <= 0f) Host.Recover(0.15f);
    }

    // ---- Shield slam: into the ground, and everyone near is knocked back and off balance

    private void Slam()
    {
        if (!Self.Spend(SlamCost)) return;
        Cool("slam", SlamCooldown);
        Striker.Begin(SlamArm with { OnSwing = () => Blast(Self.Body.GlobalPosition + Self.Facing * 0.6f + Vector3.Up * 0.1f, SlamRadius, new() { Damage = 10f, Poise = 35f, Knockback = 6f, Stun = 0.6f }, CombatFx.Stone) });
    }

    // ---- Throw shield: it glances on from foe to foe and off walls, and comes back to the hand by itself. RT again brings it back early

    private void Throw()
    {
        Vector3 chest = Host.Chest, from = chest + Self.Facing * 0.5f;
        if (Area.Ray(Self, chest, from, out var wall, out _, out _)) from = chest.Lerp(wall, 0.5f);
        Vector3 way = (Host.AimPoint(from, ThrownShield.Speed) - from).Normalized();
        IsRaised = Self.Guarding = false;
        _thrown = ThrownShield.Throw(new ThrownShield
        {
            Thrower = Self, Hand = () => Host.Chest, Sound = Host.Sound, Hit = new() { Damage = 14f, Poise = 22f, Knockback = 3f, Stun = 0.3f },
            Caught = () => { if (Self.IsAlive) Host.Sound("clang", Host.Chest, -12f, 1.2f); },
        }, from, way);
        Host.StayInCombat();
        Striker.Begin(ThrowArm);
    }

    private void Recall()
    {
        Thrown.Call();
        Host.StayInCombat();
        Host.Sound("ring", Host.Chest, -10f, 1.6f);
    }
}
