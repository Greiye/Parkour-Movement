using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Takes hold of people and decides where they land. The buttons mean something else while someone is held.
public class GrapplerKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Grappler", 8, 0.95f, MoveSet.Climbing, [Maneuver.Vault, Maneuver.Slide], 120f, 1.5f) { Learns = new() { [ParkourWeapons.WeaponFamily.Unarmed] = 1.5f } };

    public override KitAction[] Actions { get; } =
    [
        new("grap_grab", PadSlot.B), new("grap_command_grab", PadSlot.RT), new("grap_palm", PadSlot.X), new("grap_charge", PadSlot.Y), new("grap_guard_pin", PadSlot.LT),
        new("grap_dodge", PadSlot.RB), new("grap_throw", PadSlot.X), new("grap_slam", PadSlot.Y), new("grap_drop", PadSlot.B),
        new("grap_suplex", PadSlot.RB), new("grap_lift", PadSlot.RT), new("grap_disarm", PadSlot.LB),
    ];

    public Hold Hold { get; } = new();

    private static readonly Strike
        Grab = new(1.15f, 1.3f, 2f, 0.12f, 0.45f) { Knockback = 0f, Unblockable = true, Left = true },
        CommandGrab = new(1.45f, 1.1f, 4f, 0.35f, 0.6f) { Knockback = 0f, Unblockable = true },
        Disarm = new(1.5f, 1.6f, 0f, 0.12f, 0.4f) { Knockback = 2f, Stun = 0.9f, Unblockable = true, Both = true },
        Palm = new(1.3f, 1.4f, 7f, 0.08f, 0.2f) { Weapon = ParkourWeapons.WeaponFamiliarity.Unarmed },
        Charge = new(1.4f, 1.6f, 10f, 0.16f, 0.35f) { Knockback = 8f, Weapon = ParkourWeapons.WeaponFamiliarity.Unarmed, Xp = 20f };

    public event Action<Combatant> Slammed;
    public event Action<Combatant> Disarmed;    // their weapon is gone

    private float _slamIn;      // counts down to the slam of a command grab
    private bool Holding => Hold.Victim != null;

    public override float MoveScale => !Holding ? 1f : Hold.Pinning || Hold.Move == HoldMove.Suplex ? 0f : Hold.Move == HoldMove.Overhead ? 0.4f : 0.55f;
    public override bool BlocksJump => Holding;

    public override string Label(PadSlot slot) => (slot, Holding) switch
    {
        (_, true) when Hold.Move == HoldMove.Suplex => "",
        (PadSlot.X, true) => Hold.Move == HoldMove.Overhead ? "Hurl" : "Throw",
        (PadSlot.Y, true) => Hold.Move == HoldMove.Overhead ? "Slam down" : "Slam",
        (PadSlot.B, true) => "Drop",
        (PadSlot.LT, true) when Hold.Move == HoldMove.Front => "Pin (hold)",
        (PadSlot.RB, true) when Hold.Move == HoldMove.Front => "Suplex",
        (PadSlot.RT, true) when Hold.Move == HoldMove.Front => "Lift overhead",
        (_, true) => "",
        (PadSlot.X, _) => "Palm strike",
        (PadSlot.Y, _) => "Shoulder charge",
        (PadSlot.B, _) => "Grab",
        (PadSlot.RT, _) => "Command grab",
        (PadSlot.LT, _) => "Guard (hold)",
        (PadSlot.RB, _) => "Dodge roll",
        (PadSlot.LB, _) => Blade() != null ? "Disarm" : "",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Palm strike"), (PadSlot.Y, "Shoulder charge"), (PadSlot.B, "Grab"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "Disarm, if they are armed"), (PadSlot.LT, "Guard (hold)"), (PadSlot.RT, "Command grab")),
        PadLayer.Of("Holding", "someone in your arms", (PadSlot.X, "Throw"), (PadSlot.Y, "Slam"), (PadSlot.B, "Drop"), (PadSlot.RB, "Suplex"), (PadSlot.LT, "Pin (hold)"), (PadSlot.RT, "Lift overhead")),
        PadLayer.Of("Overhead", "someone lifted", (PadSlot.X, "Hurl"), (PadSlot.Y, "Slam down"), (PadSlot.B, "Drop")),
    ];
    public override string SheetNote => "No jumping while holding someone.";

    public override string Status => Holding
        ? $"{(Hold.Pinning ? "PINNING" : $"Holding {Hold.HeldFor:0.0}/{Hold.LongestHold:0} s")}   They escape: {100f * Hold.Escape / Hold.EscapeAt:0}%"
        : Cooling("command grab");

    public override void Equip()
    {
        Hold.Fighter = Self;
        Hold.Released += OnReleased;
        Host.AddChild(Hold);
    }

    public override void Unequip()
    {
        Hold.Released -= OnReleased;
        Hold.QueueFree();
        Host.RemoveChild(Hold);
    }

    public override void Exit() { _slamIn = 0f; Hold.Release(); }

    // Nobody vaults or climbs with a body in their arms
    private bool Seize(Combatant victim)
    {
        if (!Hold.Take(victim)) return false;
        Striker.Cancel();
        Host.Motor.TryStand();
        Host.Motor.Moves = MoveSet.Movement;
        Host.Motor.AlsoAllow = new Godot.Collections.Array<Maneuver>();
        return true;
    }

    private void OnReleased() { _slamIn = 0f; Host.ApplyMoves(); }

    public override void Tick(float dt, Vector3 wishDir)
    {
        if (Holding) { WhileHolding(dt, wishDir); return; }
        if (Dodge("grap_dodge", wishDir, d => Host.Motor.TryDodgeRoll(d, 3.5f), 0.24f)) return;
        Self.Guarding = Held("grap_guard_pin") && Host.CanAct;
        if (!Host.CanAct || Self.Guarding) return;

        if (Blade() is { } armed && Pressed("grap_disarm"))
        {
            if (!Self.Spend(12f)) return;
            Self.Invulnerable = Mathf.Max(Self.Invulnerable, 0.3f); // inside the swing
            Striker.Begin(Disarm with { Only = armed, OnHit = v => { Host.TakeWeapon(v); Disarmed?.Invoke(v); } });
        }
        else if (Pressed("grap_grab")) Striker.Begin(Grab with { OnHit = v => Seize(v) });
        else if (Pressed("grap_command_grab"))
        {
            if (!Ready("command grab") || !Self.Spend(20f)) return;
            Cool("command grab", 4f);
            Striker.Begin(CommandGrab with { OnHit = v => { if (Seize(v)) _slamIn = 0.08f; } });
        }
        else if (Pressed("grap_palm")) Striker.Begin(Palm);
        else if (Self.Body.IsOnFloor() && Pressed("grap_charge") && Self.Spend(15f))
        {
            Host.Motor.TryDodgeStep(Host.Aim, 3f, 0.16f);
            Striker.Begin(Charge);
        }
    }

    // Someone in reach, ahead, with a weapon to take
    private Combatant Blade()
    {
        foreach (var foe in Host.Foes(2.1f))
            if (foe.Armed && CombatRules.InReach(Self.Body.GlobalPosition, Self.Facing, Disarm.Range, Disarm.Arc, foe.Body.GlobalPosition, foe.Radius)) return foe;
        return null;
    }

    private void WhileHolding(float dt, Vector3 wishDir)
    {
        Host.StayInCombat();
        Self.Guarding = false;
        if (!Host.KitHasButtons) { Hold.Release(); return; } // knocked over, or off a ledge into some move
        if (_slamIn > 0f)
        {
            if ((_slamIn -= dt) <= 0f) Slam(22f, 0.9f);
            return;
        }
        if (Hold.Move == HoldMove.Suplex) { Host.Recover(0.95f); return; } // on the way over, then up off the floor
        bool high = Hold.Move == HoldMove.Overhead;
        if (high && !Hold.IsLifted) return;
        Hold.Pinning = !high && Held("grap_guard_pin");
        if (!high && Hold.HeldFor > 0.2f)
        {
            if (Pressed("grap_suplex")) { if (Self.Spend(25f)) Hold.Suplex(); return; }
            if (Pressed("grap_lift")) { if (Self.Spend(20f)) Hold.Lift(); return; }
        }
        if (Pressed("grap_throw"))
        {
            Hold.Throw(wishDir.LengthSquared() > 0.01f ? wishDir : Self.Facing);
            Host.Recover(0.35f);
        }
        else if (Pressed("grap_slam")) { if (high) Slam(26f, 1.1f); else Slam(16f, 0.6f); }
        else if (Hold.HeldFor > 0.2f && Pressed("grap_drop")) Hold.Release();
    }

    private void Slam(float damage, float stun)
    {
        var victim = Hold.Victim;
        Hold.Release();
        victim.Take(new HitInfo { Source = Self, Direction = Self.Facing, Damage = damage, Stun = stun, Unblockable = true });
        victim.Floored = 1.6f;
        Slammed?.Invoke(victim);
        Host.Recover(0.45f);
    }
}
