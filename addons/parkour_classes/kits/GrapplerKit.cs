using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Takes hold of people and decides where they land. The buttons mean something else while someone is held.
public class GrapplerKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Grappler", 8, 0.95f, MoveSet.Climbing, [Maneuver.Vault, Maneuver.Slide], 120f, 1.5f);

    public override KitAction[] Actions { get; } =
    [
        new("grap_grab", PadSlot.B), new("grap_command_grab", PadSlot.RT), new("grap_palm", PadSlot.X), new("grap_charge", PadSlot.Y), new("grap_guard_pin", PadSlot.LT),
        new("grap_dodge", PadSlot.RB), new("grap_throw", PadSlot.X), new("grap_slam", PadSlot.Y), new("grap_drop", PadSlot.B),
    ];

    public Hold Hold { get; } = new();

    private static readonly Strike
        Grab = new(1.15f, 1.3f, 2f, 0.12f, 0.45f) { Knockback = 0f, Unblockable = true, Left = true },
        CommandGrab = new(1.45f, 1.1f, 4f, 0.35f, 0.6f) { Knockback = 0f, Unblockable = true },
        Palm = new(1.3f, 1.4f, 7f, 0.08f, 0.2f),
        Charge = new(1.4f, 1.6f, 10f, 0.16f, 0.35f) { Knockback = 8f };

    private float _slamIn;      // counts down to the slam of a command grab
    private bool Holding => Hold.Victim != null;

    public override float MoveScale => !Holding ? 1f : Hold.Pinning ? 0f : 0.55f;
    public override bool BlocksJump => Holding;

    public override string Label(PadSlot slot) => (slot, Holding) switch
    {
        (PadSlot.X, true) => "Throw",
        (PadSlot.Y, true) => "Slam",
        (PadSlot.B, true) => "Drop",
        (PadSlot.LT, true) => "Pin (hold)",
        (_, true) => "",
        (PadSlot.X, _) => "Palm strike",
        (PadSlot.Y, _) => "Shoulder charge",
        (PadSlot.B, _) => "Grab",
        (PadSlot.RT, _) => "Command grab",
        (PadSlot.LT, _) => "Guard (hold)",
        (PadSlot.RB, _) => "Dodge roll",
        _ => "",
    };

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

        if (Pressed("grap_grab")) Striker.Begin(Grab with { OnHit = v => Seize(v) });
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
        Hold.Pinning = Held("grap_guard_pin");
        if (Pressed("grap_throw"))
        {
            Hold.Throw(wishDir.LengthSquared() > 0.01f ? wishDir : Self.Facing);
            Host.Recover(0.35f);
        }
        else if (Pressed("grap_slam")) Slam(16f, 0.6f);
        else if (Hold.HeldFor > 0.2f && Pressed("grap_drop")) Hold.Release();
    }

    private void Slam(float damage, float stun)
    {
        var victim = Hold.Victim;
        Hold.Release();
        victim.Take(new HitInfo { Source = Self, Direction = Self.Facing, Damage = damage, Stun = stun, Unblockable = true });
        Host.Recover(0.45f);
    }
}
