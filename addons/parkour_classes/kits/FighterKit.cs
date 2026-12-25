using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Strong, simple melee with a knife in hand. Tap X to chain, hold RT for skills, one of which throws the knife; hold LT to guard.
public class FighterKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Fighter", 9, 1f, MoveSet.Climbing | MoveSet.Parkour, [], 130f, 1.2f)
    {
        Shirt = new(0.1f, 0.32f, 0.8f),
        Learns = new() { [ParkourWeapons.WeaponFamily.Blades] = 1.25f, [ParkourWeapons.WeaponFamily.Unarmed] = 1.25f },
        LearnsKind = new() { [ParkourWeapons.WeaponFamiliarity.Sword] = 1.6f },
    };

    public override KitAction[] Actions { get; } =
    [
        new("fighter_light", PadSlot.X), new("fighter_heavy", PadSlot.Y), new("fighter_grab", PadSlot.B), new("fighter_palette1", PadSlot.RT),
        new("fighter_palette2", PadSlot.LT), new("fighter_dodge", PadSlot.RB), new("fighter_shout", PadSlot.LB), new("fighter_throw", PadSlot.LB),
    ];

    private const string Knife = ParkourWeapons.WeaponFamiliarity.Knife, Fists = ParkourWeapons.WeaponFamiliarity.Unarmed;

    private static readonly Strike
        Light = new(1.45f, 1.6f, 8f, 0.07f, 0.16f) { Poise = 6f, Blade = true, Weapon = Knife },
        LastLight = new(1.45f, 1.6f, 12f, 0.07f, 0.3f) { Poise = 12f, Knockback = 5.5f, Blade = true, Weapon = Knife, Xp = 15f },
        Heavy = new(1.65f, 1.8f, 20f, 0.26f, 0.34f) { Poise = 20f, Knockback = 8.25f, Weapon = Fists, Xp = 25f },
        Shove = new(1.05f, 1.2f, 10f, 0.1f, 0.35f) { Poise = 18f, Knockback = 13f, Stun = 0.4f, Unblockable = true, Both = true },
        Spin = new(2f, 7f, 14f, 0.12f, 0.35f) { Poise = 15f, Knockback = 7f, Weapon = Fists, Xp = 15f },
        Leap = new(1.55f, 1.8f, 20f, 0.2f, 0.3f) { Poise = 15f, Knockback = 5f, Stun = 0.35f, Weapon = Fists, Xp = 25f },
        Bash = new(1.25f, 1.4f, 8f, 0.1f, 0.3f) { Poise = 18f, Knockback = 8f, Stun = 0.9f, Unblockable = true, Both = true },
        WarCry = new(3f, 7f, 0f, 0f, 0.1f) { Knockback = 9.5f, Stun = 0.25f, Cry = true };

    private const float ChainTime = 0.7f;
    private int _chain;
    private float _chainLeft;

    private bool Palette => Held("fighter_palette1");

    public override string Label(PadSlot slot) => (slot, Palette) switch
    {
        (PadSlot.X, true) => "Spin",
        (PadSlot.Y, true) => "Leap",
        (PadSlot.B, true) => "Bash",
        (PadSlot.LB, true) => Weapons is { Knives: > 0 } ? "Throw knife" : "",
        (PadSlot.LT, true) => "",
        (PadSlot.X, _) => _chain == 2 ? "Finisher" : "Light attack",
        (PadSlot.Y, _) => "Heavy attack",
        (PadSlot.B, _) => "Shove",
        (PadSlot.RB, _) => "Dodge roll",
        (PadSlot.LB, _) => "War cry",
        (PadSlot.LT, _) => "Guard (hold)",
        (PadSlot.RT, _) => "Skills (hold)",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Light attack, 3-hit chain"), (PadSlot.Y, "Heavy attack"), (PadSlot.B, "Shove, both hands"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "War cry"), (PadSlot.LT, "Guard (hold)"), (PadSlot.RT, "Skills (hold)")),
        PadLayer.Of("+RT", "while RT is held", (PadSlot.X, "Spin"), (PadSlot.Y, "Leap"), (PadSlot.B, "Bash"), (PadSlot.LB, "Throw knife")),
        PadLayer.Of("Now", "when it comes up", (PadSlot.LB, "Just stopped a blow: riposte. Someone down: stomp")),
    ];

    public override Strike FinishingBlow => Heavy;
    private static readonly Strike Answer = new(1.9f, 7f, 18f, 0.04f, 0.3f) { Poise = 22f, Knockback = 3f, Blade = true, Weapon = Knife, Xp = 20f };
    public override ContextMove ContextFor(Situation now, Combatant foe) => now switch
    {
        Situation.Parried => new("Riposte", () => { if (Self.Spend(8f)) Striker.Begin(Answer with { Only = foe, Weapon = WeaponInHand, Blade = WeaponInHand != Fists }); }),
        Situation.Downed => new("Stomp", () => { if (Self.Spend(8f)) Striker.Begin(ClassController.Stomp with { Only = foe, Weapon = Fists }); }),
        _ => null,
    };

    public override string Status => $"Chain {_chain + 1}/3   {Cooling("spin", "leap", "bash", "cry")}{(Weapons == null ? "" : $"   Knives {Weapons.Knives}")}";

    private ParkourWeapons.ParkourWeapons Weapons => Host.Weapons;
    private (int Carried, float Damage) _was;

    public override void Equip()
    {
        if (Weapons == null) return;
        _was = (Weapons.KnivesCarried, Weapons.ThrowDamage);
        (Weapons.KnivesCarried, Weapons.ThrowDamage) = (2, 14f);
        Weapons.Restock();
    }

    public override void Unequip()
    {
        if (Weapons == null) return;
        (Weapons.KnivesCarried, Weapons.ThrowDamage) = _was;
        Weapons.Restock();
    }

    // Both knives may be thrown away
    internal protected override bool TakesOver(PadSlot slot) => (Palette && slot is (PadSlot.X or PadSlot.Y or PadSlot.B or PadSlot.LB)) || base.TakesOver(slot);
    public override string WeaponInHand => Weapons is { Knives: 0 } ? Fists : Weapons?.IdOf(ParkourWeapons.Weapon.Knife) ?? Knife;

    public override void Enter() { _chain = 0; Weapons?.Draw(ParkourWeapons.Weapon.Knife); }

    public override void Exit()
    {
        if (Weapons == null) return;
        Weapons.Draw(ParkourWeapons.Weapon.None);
        Weapons.AimOverride = null;
    }

    public override void Tick(float dt, Vector3 wishDir)
    {
        if (_chainLeft > 0f && (_chainLeft -= InTempo(dt)) <= 0f) _chain = 0;
        if (Dodge("fighter_dodge", wishDir, DodgeRules.Roll, 0.24f)) return;
        Self.Guarding = Held("fighter_palette2") && !Palette && Host.CanAct;
        if (Weapons != null && Leads)
        {
            Weapons.AimOverride = Host.Target != null ? Host.Target.Body.GlobalPosition + Vector3.Up * 1.2f : null;
            if (!Weapons.IsRaised && !Host.SwordOut && Host.Disarmed <= 0f) Weapons.Draw(ParkourWeapons.Weapon.Knife); // a fresh one, or one picked up
        }
        if (!Host.CanAct) return;

        if (Palette)
        {
            if (Weapons is { IsRaised: false } && Pressed("fighter_throw")) { if (Weapons.TryThrow()) { Host.StayInCombat(); Host.Recover(0.5f); } else if (Weapons.Knives == 0) Host.Say("No knives left"); }
            else if (Pressed("fighter_light")) Skill("spin", 3f, 20f, Spin);
            else if (Self.Body.IsOnFloor() && Pressed("fighter_heavy")) { if (Skill("leap", 4f, 20f, Leap)) Host.Motor.TryDodgeStep(Host.Aim, 4.25f, 0.2f); }
            else if (Pressed("fighter_grab")) Skill("bash", 5f, 0f, Bash);
        }
        else if (!Self.Guarding)
        {
            if (Pressed("fighter_light"))
            {
                var strike = _chain == 2 ? LastLight : _chain == 1 ? Light with { Left = true, Blade = false } : Light;
                Striker.Begin(strike.Blade ? strike with { Weapon = WeaponInHand } : strike with { Weapon = Fists });
                _chain = (_chain + 1) % 3;
                _chainLeft = ChainTime;
            }
            else if (Pressed("fighter_heavy")) { if (Self.Spend(15f)) Striker.Begin(Heavy); }
            else if (Pressed("fighter_grab")) Striker.Begin(Shove);
        }
        if (!Palette && Host.CanAct && Pressed("fighter_shout") && Skill("cry", 8f, 0f, WarCry)) Self.Buffed = 3f;
    }

    private bool Skill(string key, float cooldown, float stamina, Strike strike)
    {
        if (!Ready(key)) { Host.Say(Wait(char.ToUpper(key[0]) + key[1..], key)); return false; }
        if (!Self.Spend(stamina)) return false;
        Cool(key, cooldown);
        Self.Guarding = false;
        Striker.Begin(strike);
        return true;
    }
}
