using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Takes people down and takes them apart: joint locks that break the limb, and chokes. Every move is its own method with its own cost,
// cooldown and reason why not, so any of them can be handed to another class. What they share is the Hold.
public partial class JiuJitsuKit : ClassKit, IHolds
{
    public override ClassDefinition Definition { get; } = new("Jiu-Jitsu Fighter", 10, 1f, MoveSet.Climbing, [Maneuver.Vault, Maneuver.Slide], 105f, 1.1f) { Shirt = new(0.05f, 0.88f, 0.95f), Learns = new() { [ParkourWeapons.WeaponFamily.Unarmed] = 1.5f } };

    public override KitAction[] Actions { get; } =
    [
        new("bjj_kick", PadSlot.X), new("bjj_shoot", PadSlot.Y), new("bjj_grab", PadSlot.B), new("bjj_flying", PadSlot.RT), new("bjj_sweep", PadSlot.LB), new("bjj_guard", PadSlot.LT), new("bjj_dodge", PadSlot.RB),
        new("bjj_submit", PadSlot.RT), new("bjj_neck", PadSlot.LB), new("bjj_drop", PadSlot.B), new("bjj_throw", PadSlot.X), new("bjj_down", PadSlot.Y), new("bjj_back", PadSlot.RB),
    ];

    public override Hold Hold { get; } = new();
    public event Action<string, float> Performed;
    public event Action<Combatant, float> Struck;

    private bool Holding => Hold.Victim != null;
    public override bool HandsFull => Holding;
    public override bool BlocksJump => Holding;
    public override float MoveScale => !Holding ? 1f : Hold.IsBusy || Hold.Ground != GroundPosition.None ? 0f : Hold.Locked != null ? 0.2f : 0.55f * Mathf.Clamp(Mathf.Sqrt(Hold.Haul), 0.65f, 1.25f);

    public BodyPart AimedPart => GrapplerKit.PartAt(Host.AimPitch);

    public string NameOf(HoldMove move) => move switch { HoldMove.Tackle => "Double leg", HoldMove.Takeover => Hold.Part == BodyPart.Torso ? "Hip throw" : "Headlock takeover", HoldMove.Snapdown => Hold.Part == BodyPart.Torso ? "Dragged down" : "Snapdown", HoldMove.ArmDrag => "To their back", _ => Hold.NameOf(move) };

    public override string Label(PadSlot slot) => Holding ? HoldingLabel(slot) : slot switch
    {
        PadSlot.X => "Push kick",
        PadSlot.Y => "Double leg",
        PadSlot.B => Downed() != null && AimedPart != BodyPart.Ankles ? "Mount" : $"Grab: {AimedPart.ToString().ToLower()}",
        PadSlot.RT => "Flying arm bar (hold)",
        PadSlot.LB => "Leg sweep",
        PadSlot.LT => "Guard (hold)",
        PadSlot.RB => "Dodge roll",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Push kick"), (PadSlot.Y, "Double leg, into full mount"), (PadSlot.B, "Grab: torso. Look up for the head, down for the wrists, further for the ankles. At someone down or crawling: mount"),
            (PadSlot.RB, "Dodge roll"), (PadSlot.LB, "Leg sweep"), (PadSlot.LT, "Guard (hold)"), (PadSlot.RT, "Flying arm bar (hold)")),
        PadLayer.Of("Holding", "someone in your arms", (PadSlot.X, "Hip throw, into side control"), (PadSlot.Y, "From behind: drag them down, onto their back"), (PadSlot.RB, "Round to their back"), (PadSlot.RT, "From behind: choke (hold)"), (PadSlot.B, "Let go")),
        PadLayer.Of("Head", "a headlock", (PadSlot.X, "Headlock takeover, into side control"), (PadSlot.Y, "Snapdown, onto their back"), (PadSlot.RT, "Guillotine choke (hold)"), (PadSlot.LB, "Neck twist (hold)"), (PadSlot.B, "Let go")),
        PadLayer.Of("Wrists", "both wrists", (PadSlot.RT, "Arm twist, until it breaks (hold)"), (PadSlot.RB, "Round to their back"), (PadSlot.B, "Let go")),
        PadLayer.Of("Ankles", "both ankles", (PadSlot.RT, "Heel hook, until the leg breaks (hold)"), (PadSlot.X, "Down into half guard"), (PadSlot.B, "Let go")),
        PadLayer.Of("Ground", "on top of someone", (PadSlot.RT, "Half guard: knee bar. Side control: shoulder lock. Full mount: arm bar. Back control: choke (hold)"), (PadSlot.LB, "Full mount, back control: neck twist (hold)"), (PadSlot.X, "Punch"), (PadSlot.Y, "Take the back"),
            (PadSlot.RB, "Next position, up to full mount"), (PadSlot.LT, "Hold down (hold)"), (PadSlot.B, "Stand up")),
    ];
    public override string SheetNote => "Keep the button of a lock or choke held until it gives. Let go to go back to the hold. It takes the limb on your side first, then the other. Each second of it costs stamina.";

    public override string Status => !Holding ? Cooling("flying arm bar")
        : $"{(Hold.Locked is { } on ? $"{on.Name.ToUpper()} {100f * Hold.LockProgress:0}%" : Hold.Pinning ? "PINNING" : Hold.Ground != GroundPosition.None ? Hold.NameOf(Hold.Ground) : $"Holding {Hold.HeldFor:0.0}/{Hold.LongestHold:0} s")}   They escape: {(Hold.EscapeTime == EscapeTime.Never ? "never" : $"{100f * Hold.Escape / Hold.EscapeAt:0}%")}";

    protected override string WhyNot(string action) => action switch
    {
        "bjj_flying" when !Holding => Wait("Flying arm bar", "flying arm bar"),
        "bjj_submit" when Holding => WhyNoSubmission(),
        "bjj_neck" when Holding => WhyNoNeckTwist(),
        "bjj_down" when Holding => WhyNotDown(),
        "bjj_back" when Holding => WhyNotBehind(),
        _ => "",
    };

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

    public override void Exit() => Hold.Release();

    // Nobody vaults or climbs with a body in their arms
    private bool Seize(Combatant victim, BodyPart part = BodyPart.Torso) => Hold.Take(victim, part) && Carry();

    private bool Carry()
    {
        Striker.Cancel();
        Host.Motor.TryStand();
        Host.Motor.Moves = MoveSet.Movement;
        Host.Motor.AlsoAllow = new Godot.Collections.Array<Maneuver>();
        return true;
    }

    private void OnReleased() { (_blowIn, _squeezing) = (0f, null); Host.ApplyMoves(); }

    public override void Tick(float dt, Vector3 wishDir)
    {
        Hold.EscapeTime = Host.EscapeTime;
        if (Holding) { WhileHolding(dt); return; }
        if (Dodge("bjj_dodge", wishDir, d => Host.Motor.TryDodgeRoll(d, 3.5f), 0.24f)) return;
        Self.Guarding = Held("bjj_guard") && Host.CanAct;
        if (!Host.CanAct || Self.Guarding) return;
        if (Pressed("bjj_kick")) PushKick();
        else if (Pressed("bjj_shoot")) DoubleLeg();
        else if (Pressed("bjj_grab")) Grab();
        else if (Ready("flying arm bar") && Pressed("bjj_flying")) FlyingArmBar();
        else if (Pressed("bjj_sweep")) LegSweep();
    }
}
