using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Takes hold of people and decides where they land. The buttons mean something else while someone is held.
public partial class GrapplerKit : ClassKit, IHolds
{
    public override ClassDefinition Definition { get; } = new("Grappler", 8, 0.95f, MoveSet.Climbing, [Maneuver.Vault, Maneuver.Slide], 120f, 1.5f) { Shirt = new(0.36f, 0.02f, 0.17f), Learns = new() { [ParkourWeapons.WeaponFamily.Unarmed] = 1.5f } };

    public override KitAction[] Actions { get; } =
    [
        new("grap_grab", PadSlot.B), new("grap_command_grab", PadSlot.RT), new("grap_palm", PadSlot.X), new("grap_charge", PadSlot.Y), new("grap_guard_pin", PadSlot.LT),
        new("grap_dodge", PadSlot.RB), new("grap_throw", PadSlot.X), new("grap_slam", PadSlot.Y), new("grap_drop", PadSlot.B),
        new("grap_suplex", PadSlot.RB), new("grap_lift", PadSlot.RT), new("grap_disarm", PadSlot.LB), new("grap_taunt", PadSlot.LB), new("grap_shoulder", PadSlot.LB),
    ];

    public override Hold Hold { get; } = new();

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
    public override bool HandsFull => Holding;

    public override float MoveScale => !Holding ? 1f : Hold.Pinning || Hold.Pressed != Against.None || Hold.IsBusy || Hold.Ground != GroundPosition.None ? 0f : Hold.Move == HoldMove.Overhead ? 0.4f : 0.55f * Mathf.Clamp(Mathf.Sqrt(Hold.Haul), 0.65f, 1.25f);
    public override bool BlocksJump => Holding;

    public override string Label(PadSlot slot) => (slot, Holding) switch
    {
        (_, true) => HoldingLabel(slot),
        (PadSlot.X, _) => Host.Running ? "Clothesline" : "Palm strike",
        (PadSlot.Y, _) => High ? "Flying elbow" : Host.Running ? "Dropkick" : "Shoulder charge",
        (PadSlot.B, _) => _dodged > 0f ? "Rock Bottom" : Host.Running ? "Running tackle" : Downed() != null && AimedPart != BodyPart.Ankles ? "Mount" : $"Grab: {AimedPart.ToString().ToLower()}",
        (PadSlot.RT, _) => "Command grab",
        (PadSlot.LT, _) => "Guard (hold)",
        (PadSlot.RB, _) => "Dodge roll",
        (PadSlot.LB, _) => Blade() != null ? "Disarm" : "Taunt",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Palm strike"), (PadSlot.Y, "Shoulder charge"), (PadSlot.B, "Grab: torso. Look up for the head, down for the wrists, further for the ankles"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "Taunt. Disarm, if they are armed"), (PadSlot.LT, "Guard (hold)"), (PadSlot.RT, "Command grab")),
        PadLayer.Of("Running", "at a sprint, or as named", (PadSlot.X, "Clothesline"), (PadSlot.Y, "Dropkick. Off a height: flying elbow"), (PadSlot.B, "Running tackle. Off a dodge: Rock Bottom. At someone down: mount")),
        PadLayer.Of("Holding", "someone in your arms", (PadSlot.X, "Throw"), (PadSlot.Y, "Slam"), (PadSlot.B, "Drop"), (PadSlot.RB, "Suplex. From behind: belly-to-back throw"), (PadSlot.LB, "Spinebuster"), (PadSlot.LT, "Pin (hold): against a wall, or over an edge. From behind: human shield"), (PadSlot.RT, "Lift overhead. With the pin: shake them until they give up or lose their weapon")).With(PadPart.RightStick, "Flick: yank them that way, into a wall or a person. Slowly: look around"),
        PadLayer.Of("Head", "a headlock", (PadSlot.X, "Headbutt"), (PadSlot.Y, "Snapdown"), (PadSlot.B, "Drop"), (PadSlot.RB, "Headlock takeover"), (PadSlot.LT, "Clinch (hold): get your breath back, and lean on theirs"), (PadSlot.RT, "Ram ahead, into a wall"), (PadSlot.LB, "Face smash, at a table, rail, car or wall")).With(PadPart.RightStick, "Flick: yank them that way, into a wall or a person. Slowly: look around"),
        PadLayer.Of("Wrists", "both wrists", (PadSlot.X, "Whip"), (PadSlot.Y, "Arm drag, to their back"), (PadSlot.B, "Drop"), (PadSlot.LB, "Take the weapon"), (PadSlot.LT, "Turn them into a human shield (hold)")).With(PadPart.RightStick, "Flick: yank them that way, into a wall or a person. Slowly: look around"),
        PadLayer.Of("Ankles", "dragged along the floor", (PadSlot.X, "Giant swing. Again: let go"), (PadSlot.B, "Drop")).With(PadPart.RightStick, "Flick: yank them that way, into a wall or a person. Slowly: look around"),
        PadLayer.Of("Ground", "on top of someone", (PadSlot.X, "Punch"), (PadSlot.Y, "Elbow"), (PadSlot.B, "Stand up"), (PadSlot.RB, "Next position, up to full mount"), (PadSlot.LB, "Pull them up"), (PadSlot.LT, "Hold down (hold)"), (PadSlot.RT, "Take the back")),
        PadLayer.Of("Pinned", "to a wall, or over an edge", (PadSlot.X, "Wall: punch the body. Edge: let go"), (PadSlot.Y, "Slam")),
        PadLayer.Of("Overhead", "someone lifted", (PadSlot.X, "Hurl"), (PadSlot.Y, "Slam down"), (PadSlot.B, "Drop"), (PadSlot.RB, "Powerbomb")),
        PadLayer.Of("Now", "when it comes up", (PadSlot.LB, "Someone behind you: standing switch, to their back. Someone down: take the back")),
    ];
    public override Strike FinishingBlow => Clothesline with { Clip = "clothesline" };
    public override ContextMove ContextFor(Situation now, Combatant foe) => now switch
    {
        Situation.Behind => new("Standing switch", () => { if (Self.Spend(10f) && Seize(foe)) Hold.Begin(HoldMove.ArmDrag); }),
        Situation.Downed => new("Take the back", () => { if (Self.Spend(8f) && Hold.Mount(foe, true)) Carry(); }),
        _ => null,
    };

    public override string SheetNote => "No jumping while holding someone. Keep the button of a takedown held to go down with them. With a mouse, hold the middle button and flick to yank whoever you hold. What lights up is what the grab will take.";

    public override string Status => Warning + (Holding
        ? $"{(Hold.Shaking ? $"SHAKING {100f * Hold.Fear:0}%" : Hold.Shielding ? "SHIELDED" : Hold.Pinning ? "PINNING" : Hold.Clinching ? "CLINCH" : Hold.Ground != GroundPosition.None ? Hold.NameOf(Hold.Ground) : $"Holding {Hold.HeldFor:0.0}/{Hold.LongestHold:0} s")}   They escape: {(Hold.EscapeTime == EscapeTime.Never ? "never" : $"{100f * Hold.Escape / Hold.EscapeAt:0}%")}"
        : Cooling("command grab", "taunt"));

    public static void BindJerk() => PadLayout.Register(Jerking, key: Key.Ctrl, mouse: MouseButton.Middle);

    public override void Equip()
    {
        base.Equip();
        Hold.Cracked += Crack;
        BindJerk();
    }

    public override void Unequip()
    {
        Hold.Cracked -= Crack;
        base.Unequip();
    }

    public override void Discard() => Hold.Free();
    public override void Exit() { _slamIn = _dodged = 0f; _elbow = false; Hold.Release(); }

    protected override void OnReleased() { _slamIn = _gutIn = 0f; base.OnReleased(); }

    public override void Tick(float dt, Vector3 wishDir)
    {
        Hold.EscapeTime = Host.EscapeTime;
        if (Holding) { WhileHolding(dt, wishDir); return; }
        if (_elbow) { Dropping(dt); return; }
        if (Dodge("grap_dodge", wishDir, DodgeRules.Roll, 0.24f)) { _dodged = OffDodge; return; }
        if (Host.CanAct) _dodged = Mathf.Max(0f, _dodged - dt);
        Self.Guarding = Held("grap_guard_pin") && Host.CanAct;
        if (!Host.CanAct || Self.Guarding) return;

        if (Blade() is { } armed && Pressed("grap_disarm"))
        {
            if (!Self.Spend(12f)) return;
            Self.Invulnerable = Mathf.Max(Self.Invulnerable, 0.3f); // inside the swing
            Striker.Begin(Disarm with { Only = armed, OnHit = v => { Host.TakeWeapon(v); Disarmed?.Invoke(v); } });
        }
        else if (Special()) { }
        else if (Pressed("grap_grab")) { var part = AimedPart; Striker.Begin(Grab with { OnHit = v => { if (Seize(v, part) && part == BodyPart.Ankles) Hold.Begin(HoldMove.AnklePick); } }); }
        else if (Pressed("grap_command_grab"))
        {
            if (!Ready("command grab")) { Host.Say(Wait("Command grab", "command grab")); return; }
            if (!Self.Spend(20f)) return;
            Cool("command grab", 4f);
            Striker.Begin(CommandGrab with { OnHit = v => { if (Seize(v)) _slamIn = 0.08f; } });
        }
        else if (Pressed("grap_palm")) Striker.Begin(Palm);
        else if (Self.Body.IsOnFloor() && Pressed("grap_charge") && Self.Spend(15f))
        {
            Go(DodgeRules.Charge, Host.Aim);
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

    private void Slam(float damage, float stun)
    {
        var victim = Hold.Victim;
        Hold.Release();
        damage = Mathf.Round(damage * Self.Stats.ThrowPower);
        victim.Take(new HitInfo { Source = Self, Direction = Self.Facing, Damage = damage, Stun = stun, Unblockable = true, On = Wounds.All });
        victim.Floored = 1.6f;
        Slammed?.Invoke(victim);
        Host.Recover(0.45f);
    }
}
