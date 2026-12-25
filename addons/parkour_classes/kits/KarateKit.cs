using Godot;

namespace ParkourClasses;

// The Monk who throws few blows, each with the whole body behind it. A block opens one reverse punch that ends most fights. The moves are a
// real karateka's, from motion capture. Front stance reaches and hits hardest, back stance blocks and kicks sooner.
public class KarateKit : MonkKit
{
    public override ClassDefinition Definition { get; } = Body("Karate", 11, new(0.5f, 0.85f, 0.5f));

    private const float Third = 1f / 3f;
    private static readonly Strike
        Lunge = new(1.5f, 1.2f, 10f, 0.17f, 0.3f) { Poise = 10f, Left = true, Weapon = Fists, Clip = "karate_lunge_punch", Lands = Third, Aimed = true, Moving = true, Timed = false },
        Reverse = new(1.5f, 1.2f, 14f, 0.15f, 0.3f) { Poise = 14f, Weapon = Fists, Clip = "karate_reverse_punch", Lands = Third, Aimed = true },
        Front = new(1.9f, 1.2f, 13f, 0.19f, 0.32f) { Poise = 12f, Knockback = 3f, Weapon = Fists, Clip = "karate_front_kick", Lands = Third },
        Side = new(2.1f, 1.1f, 14f, 0.22f, 0.36f) { Poise = 16f, Knockback = 8f, Weapon = Fists, Clip = "karate_side_kick", Lands = Third },
        Round = new(2f, 1.9f, 16f, 0.24f, 0.38f) { Poise = 16f, Knockback = 3f, Weapon = Fists, Clip = "karate_round_kick", Lands = Third };

    // Seconds; the step is metres
    private const float CounterTime = 0.7f, FocusTime = 0.5f, BlockTime = 0.45f, StepIn = 1.1f, ArmsLength = 1.1f, Drive = 0.6f;

    public bool BackStance { get; private set; }
    public bool Countering => _counter > 0f;
    public bool Focused => _focus >= FocusTime;
    private float _counter, _focus;

    public override KitStance? StandsIn => new(BackStance ? "karate_back_stance" : "karate_front_stance", 0f, 1f);
    public override float? ReadyHands => BackStance ? 0.75f : 0.35f;
    public override KitPose Pose => Power && !InMotion ? new(KitPoseKind.Guard, 0.6f) : default;     // fists up as it gathers. The block has a clip of its own
    public override PadSlot? Counter => Countering ? PadSlot.Y : null;
    public override float MoveScale => Power ? 0.25f : 1f;

    protected override string Combo => "XYB";
    protected override bool Armoured => false;
    protected override float ParryTime => BackStance ? 0.26f : 0.2f;
    protected override void Swap() => BackStance = !BackStance;
    protected override void Open() => _counter = CounterTime;
    protected override (float, float, float, float) SlipStep(Vector3 wishDir) => (DodgeRules.Step.Distance, DodgeRules.Step.Time, 0.18f, DodgeRules.Cooldown);

    public override void Exit() { base.Exit(); (_counter, _focus) = (0f, 0f); }

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => "Lunge punch",
        PadSlot.Y => Countering ? "Counter punch" : Power && Staggered() != null ? "Finisher" : "Reverse punch",
        PadSlot.B => InMotion ? "Flying kick" : "Front kick",
        PadSlot.RB => "Step",
        PadSlot.LT => "Block",
        PadSlot.RT => InMotion ? base.Label(slot) : "Focus (hold)",
        PadSlot.LB => BackStance ? "Front stance" : "Back stance",
        _ => base.Label(slot),
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Lunge punch: steps in"), (PadSlot.Y, "Reverse punch"), (PadSlot.B, "Front kick. Forward: side kick. Back: roundhouse"), (PadSlot.RB, "Step toward the stick, weave without it"),
            (PadSlot.LT, "Block"), (PadSlot.RT, "Focus (hold): the next blow. In a parkour move: kick"), (PadSlot.LB, "Back stance or front stance")),
        PadLayer.Of("!", "after a block", (PadSlot.Y, "Counter punch: the hardest there is")),
    ];
    public override string SheetNote => "Front stance reaches further and hits harder. Back stance blocks longer and kicks sooner.";
    public override string Status => $"{(BackStance ? "Back" : "Front")} stance{(Focused ? "   FOCUSED" : _focus > 0f ? "   Focusing" : "")}{(Countering ? "   COUNTER" : "")}";

    protected override void Always(float dt)
    {
        _counter = Mathf.Max(0f, _counter - dt);
        if (!Striker.IsBusy) _focus = Power && !InMotion ? _focus + dt : 0f;
    }

    protected override bool Defend()
    {
        if (!base.Defend()) return false;
        Host.Perform("karate_block", BlockTime);
        return true;
    }

    protected override void Fight(Vector3 wishDir)
    {
        bool x = Pressed("monk_left"), y = !x && Pressed("monk_right"), b = !x && !y && Pressed("monk_kick");
        if (!x && !y && !b) return;
        if (y && Power && !Countering && Staggered() is { } victim) { Finish(victim); return; }
        float lean = wishDir.Dot(Self.Facing);
        var strike = x ? Lunge : y ? Reverse : lean > 0.5f ? Side : lean < -0.5f ? Round : Front;
        if (!BackStance) strike = strike with { Range = strike.Range + 0.15f, Damage = strike.Damage * 1.15f };
        else if (b) strike = strike with { WindUp = strike.WindUp * 0.75f };
        if (y && Countering)
        {
            _counter = 0f;
            strike = strike with { Damage = strike.Damage * 2.5f, Poise = strike.Poise * 3f, WindUp = strike.WindUp * 0.7f, Knockback = 5f };
            CombatFx.Burst(Self.Body.GetParent(), Host.Chest + Self.Facing * 0.5f, CombatFx.Gold, 16);
        }
        Throw(Stringed(strike, x ? 'X' : y ? 'Y' : 'B'), b ? 10f : 7f, Focused);
    }

    protected override bool Throw(Strike strike, float stamina, bool focused)
    {
        if (!Self.Spend(stamina)) return false;
        _focus = 0f;
        if (strike.Left) StepToward(CombatTempo.Apply(strike, Self).WindUp);     // before the punch, whose clip then has the last word
        Striker.Begin(focused ? strike with { Damage = strike.Damage * 2f, Poise = strike.Poise * 2f, Knockback = strike.Knockback + 3f } : strike);
        return true;
    }

    // To arm's length of whoever is ahead, or a full step at nobody
    private void StepToward(float seconds)
    {
        Vector3 to = Ahead(StepIn + ArmsLength + 0.6f, 50f) is { } foe ? (foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f } : Self.Facing * (StepIn + ArmsLength);
        float far = Mathf.Min(to.Length() - ArmsLength, StepIn);
        if (far > 0.15f) Host.Motor.TryDodgeStep(to.Normalized(), far * Drive, seconds);     // the feet carry the rest
    }
}
