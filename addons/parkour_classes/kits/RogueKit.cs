using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Position over power. Alternate X and Y for flow, get behind for B, crouch with L3, hold LT to throw real knives.
public class RogueKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Rogue", 12, 1f, MoveSet.All, [], 85f, 0.7f) { Shirt = new(0.03f, 0.03f, 0.035f), Learns = new() { [WeaponFamily.Blades] = 1.5f } };

    public override KitAction[] Actions { get; } =
    [
        new("rogue_offhand", PadSlot.X), new("rogue_mainhand", PadSlot.Y), new("rogue_takedown", PadSlot.B), new("rogue_aim", PadSlot.LT),
        new("rogue_fire", PadSlot.RT), new("rogue_dash", PadSlot.RB), new("rogue_stealth", PadSlot.L3),
    ];

    public override bool ClaimsSprintToggle => true;
    internal protected override bool TakesOver(PadSlot slot) => (_aiming && slot == PadSlot.RT) || base.TakesOver(slot);
    public override float MoveScale => _aiming ? 0.6f : 1f;

    private const string Daggers = WeaponFamiliarity.Daggers;
    public override string WeaponInHand => _aiming ? Weapons.IdOf(Weapon.Knife) : Daggers;

    private static readonly Strike
        OffHand = new(1.25f, 1.4f, 7f, 0.05f, 0.13f) { Poise = 4f, BackstabMult = 2f, Left = true, Blade = true, Weapon = Daggers },
        MainHand = new(1.25f, 1.4f, 9f, 0.07f, 0.16f) { Poise = 5f, BackstabMult = 2f, Blade = true, Weapon = Daggers },
        Takedown = new(1.6f, 7f, 30f, 0.05f, 0.4f) { Stun = 0.6f, Unblockable = true, Blade = true, Weapon = Daggers, Xp = 25f },
        Shove = new(1.1f, 1.2f, 3f, 0.06f, 0.25f) { Poise = 15f, Knockback = 6f, Both = true };

    private const float FlowTime = 1.2f, TakedownRange = 1.5f, StealthMult = 1.3f;
    private const int MostFlow = 5;

    public int Flow { get; private set; }
    public bool Stealthed => Host.Motor.IsCrouching && !_seen;

    private ParkourWeapons.ParkourWeapons Weapons => Host.Weapons;
    private float _flowLeft;
    private string _lastHand = "";
    private bool _aiming, _seen;
    private (int Carried, float Damage) _was;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X or PadSlot.Y or PadSlot.B when _aiming => "",
        PadSlot.X => _lastHand == "rogue_mainhand" ? "Off hand (+flow)" : "Off hand",
        PadSlot.Y => _lastHand == "rogue_offhand" ? "Main hand (+flow)" : "Main hand",
        PadSlot.B => Unaware() != null ? "Takedown" : "Shove",
        PadSlot.RB => "Sidestep",
        PadSlot.LT => "Aim knives (hold)",
        PadSlot.RT => "Throw knife",
        PadSlot.L3 => Host.Motor.IsCrouching ? "Stand up" : "Stealth",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Off hand"), (PadSlot.Y, "Main hand"), (PadSlot.B, "Shove. From behind: takedown"), (PadSlot.RB, "Sidestep"),
            (PadSlot.LT, "Aim knives (hold)"), (PadSlot.RT, "Throw knife"), (PadSlot.L3, "Stealth, stand up")),
        PadLayer.Of("+LT", "while LT is held", (PadSlot.RT, "Throw knife")),
        PadLayer.Of("Now", "when it comes up", (PadSlot.LB, "Someone behind you: reverse stab. On a ledge: pull them down")),
    ];
    public override Strike FinishingBlow => Takedown;
    private static readonly Strike BackStab = new(1.7f, 7f, 20f, 0.09f, 0.28f) { Poise = 16f, Stun = 0.4f, Knockback = 1f, Blade = true, Clip = "reverse_stab", Weapon = Daggers, Xp = 20f };
    public override ContextMove ContextFor(Situation now, Combatant foe) => now switch
    {
        Situation.Behind => new("Reverse stab", () => { if (!Self.Spend(6f)) return; Reveal(); Striker.Begin(BackStab with { Only = foe }); }),
        Situation.Ledge => new("Pull them down", PullOff),
        _ => null,
    };

    public override string SheetNote => $"Alternate {PadLayout.Name(PadSlot.X, true)} and {PadLayout.Name(PadSlot.Y, true)} to build flow.";

    public override string Status => $"Flow {Flow}/{MostFlow}   Knives {Weapons?.Knives ?? 0}{(Stealthed ? "   STEALTH" : "")}";

    public override void Equip()
    {
        Self.Struck += OnStruck;
        if (Weapons == null) return;
        _was = (Weapons.KnivesCarried, Weapons.ThrowDamage);
        (Weapons.KnivesCarried, Weapons.ThrowDamage) = (5, 9f);
        Weapons.Restock();
    }

    public override void Unequip()
    {
        Self.Struck -= OnStruck;
        Host.Motor.TryStand();
        Self.Hidden = false;
        if (Weapons == null) return;
        (Weapons.KnivesCarried, Weapons.ThrowDamage) = _was;
        Weapons.Restock();
    }

    public override void Exit()
    {
        PutKnifeAway();
        if (Weapons != null) { Weapons.Draw(Weapon.None); Weapons.AimOverride = null; }
        Flow = 0;
        _lastHand = "";
    }

    private void OnStruck(HitInfo hit, HitResult result, float damage) { if (damage > 0f) Reveal(); }

    // Under something too low to stand, the Rogue stays down but is no longer hidden
    private void Reveal()
    {
        if (!Host.Motor.IsCrouching) return;
        _seen = !Host.Motor.TryStand();
    }

    public override void Tick(float dt, Vector3 wishDir)
    {
        if (!Host.Motor.IsCrouching) _seen = false;
        Self.Hidden = Stealthed;
        if (_flowLeft > 0f && (_flowLeft -= InTempo(dt)) <= 0f) { Flow = 0; _lastHand = ""; }
        if (Dodge("rogue_dash", wishDir, DodgeRules.Dash, 0.22f)) { PutKnifeAway(); return; }

        Aim();
        if (!Host.CanAct) return;
        if (Pressed("rogue_stealth"))
        {
            if (Host.Motor.IsCrouching) Host.Motor.TryStand(); else Host.Motor.TryCrouch();
            Self.Hidden = Stealthed;
        }
        if (_aiming) return;
        if (Pressed("rogue_offhand")) Blade("rogue_offhand", OffHand);
        else if (Pressed("rogue_mainhand")) Blade("rogue_mainhand", MainHand);
        else if (Pressed("rogue_fire")) Flick();
        else if (Pressed("rogue_takedown"))
        {
            var target = Unaware();
            float damage = Takedown.Damage * (Stealthed ? StealthMult : 1f);
            Reveal();
            Striker.Begin(target != null ? Takedown with { Damage = damage, Only = target } : Shove);
        }
    }

    private bool HasKnife => Weapons.Items.Exists(i => i.Slot == Weapon.Knife && i.Count > 0);

    // A knife from the hip, without aiming first
    private void Flick()
    {
        if (Weapons == null) return;
        if (!HasKnife) { Host.Say("No knives left"); return; }
        Weapons.Draw(Weapon.Knife);
        Weapons.AimOverride = Host.Target != null ? Host.Target.Body.GlobalPosition + Vector3.Up * 1.2f : null;
        if (!Weapons.TryThrow()) return;
        Reveal();
        Host.StayInCombat();
        Host.Recover(0.5f);
    }

    private void Blade(string hand, Strike strike)
    {
        Flow = _lastHand != "" && _lastHand != hand ? Mathf.Min(Flow + 1, MostFlow) : 0;
        _lastHand = hand;
        _flowLeft = FlowTime;
        Reveal();
        Striker.Begin(strike with { Damage = strike.Damage * (1f + 0.08f * Flow) });
    }

    // Someone close enough whose back is turned
    private Combatant Unaware()
    {
        Vector3 here = Self.Body.GlobalPosition;
        foreach (var foe in Host.Foes(TakedownRange))
            if (CombatRules.IsBehind(here, foe.Body.GlobalPosition, foe.Facing)) return foe;
        return null;
    }

    // Holding LT hands the triggers to the module's own knives, so they stick in walls and can be climbed
    private void Aim()
    {
        if (Weapons == null) return;
        if (!HasKnife && Held("rogue_aim")) Host.Say("No knives left");
        bool aim = Held("rogue_aim") && HasKnife && Self.Stunned <= 0f && !Striker.IsBusy && (_aiming || Host.CanAct);
        if (aim)
        {
            if (!_aiming) Weapons.Draw(Weapon.Knife);
            _aiming = true;
            Host.StayInCombat();
            Weapons.AimAction = InputOf("rogue_aim");
            Weapons.AttackAction = InputOf("rogue_fire");
            Weapons.AimOverride = Host.Target != null ? Host.Target.Body.GlobalPosition + Vector3.Up * 1.2f : null;
            if (JustPressed("rogue_fire")) Reveal();
        }
        else if (_aiming) PutKnifeAway();
        // A throw already begun is allowed to finish
        else if (Leads && Weapons.Current != Weapon.None && !Weapons.IsRaised) { Weapons.Draw(Weapon.None); Weapons.AimOverride = null; }
    }

    private void PutKnifeAway()
    {
        if (Weapons == null) return;
        _aiming = false;
        Weapons.AimAction = Weapons.AttackAction = ClassController.Unused;
    }
}
