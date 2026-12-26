using Godot;

namespace ParkourClasses;

// The Monk with nothing but kicks, thrown high, middle or low, best at the end of their reach. RT holds a leg chambered: the kick out of it is
// faster, but there is no slipping or parrying on one foot and any blow puts them on the floor. The big ones come out of a full turn.
public class TaekwondoKit : MonkKit
{
    public override ClassDefinition Definition { get; } = Body("Taekwondo", 13, new(0.93f, 0.93f, 0.93f));

    private static readonly Strike
        Quick = new(1.9f, 1.2f, 8f, 0.1f, 0.18f) { Poise = 6f, Weapon = Fists, Clip = "front_kick" },
        Round = new(2.1f, 1.9f, 13f, 0.18f, 0.28f) { Poise = 12f, Knockback = 3f, Weapon = Fists, Clip = "round_kick" },
        Back = new(2.3f, 1.1f, 20f, 0.32f, 0.38f) { Poise = 20f, Knockback = 8f, Weapon = Fists, Clip = "spin_back_kick", Whole = true },
        HookKick = new(2.1f, 1.7f, 20f, 0.36f, 0.44f) { Poise = 22f, Knockback = 2f, Stun = 0.7f, Low = 1.3f, On = [BodyZone.Head], Weapon = Fists, Clip = "spin_hook_kick", Whole = true },
        Tornado = new(2.1f, 1.9f, 17f, 0.43f, 0.37f) { Poise = 18f, Knockback = 4f, Weapon = Fists, Clip = "tornado_kick", Whole = true, Moving = true },
        Turning540 = new(2.2f, 2.4f, 26f, 0.56f, 0.44f) { Poise = 30f, Knockback = 6f, Floor = 1.2f, On = [BodyZone.Head], Weapon = Fists, Clip = "kick_540", Whole = true, Moving = true };
    private const float TornadoRange = 4f, RunRange = 5f;

    private static readonly string[] Heights = ["High", "Middle", "Low"];
    private int _height = 1;
    private bool Chambered => Host.KitHasButtons && Held("monk_power") && !InMotion;

    protected override string Combo => "XXY";
    protected override bool Armoured => false;
    protected override bool CanDefend => !Chambered;
    protected override void WasHurt() { if (Chambered) Knock(Self, 1f); }
    protected override void Swap() => _height = (_height + 1) % 3;
    protected override void Open() { base.Open(); }

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => "Quick kick",
        PadSlot.Y => Power && Staggered() != null ? "Finisher" : CanLeap ? "Tornado kick" : Toward < -0.5f ? "Spinning hook kick" : "Round kick",
        PadSlot.B => InMotion ? "Flying kick" : Host.Running ? "540 kick" : "Spinning back kick",
        PadSlot.RB => "Step",
        PadSlot.RT => Host.Motor.IsWallRunning ? "540 kick" : InMotion ? base.Label(slot) : "Chamber (hold)",
        PadSlot.LB => $"Kick {Heights[(_height + 1) % 3].ToLower()}",
        _ => base.Label(slot),
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Quick kick"), (PadSlot.Y, "Round kick. Forward: tornado kick. Back: spinning hook kick"), (PadSlot.B, "Spinning back kick. At a run: 540 kick"), (PadSlot.RB, "Step in or out"), (PadSlot.LT, "Parry"),
            (PadSlot.RT, "Chamber (hold): faster kicks. In a parkour move: kick. In a wall run: 540 kick"), (PadSlot.LB, "Kick low, high or middle")),
        PadLayer.Of("Now", "when it comes up", (PadSlot.LB, "In a wall run: spinning heel. Just stepped: back kick")),
    ];
    public override Strike FinishingBlow => HookKick with { Low = 0f };
    public override ContextMove ContextFor(Situation now, Combatant foe) => now switch
    {
        Situation.Wall => new("Spinning heel", () => FlyWith(HookKick with { Low = 0f, Poise = 28f, Floor = 1.1f }, 14f, 10f, 6f)),
        Situation.Dodged when foe != null => new("Back kick", () => Throw(Back with { WindUp = 0.16f }, 9f, false)),
        _ => null,
    };

    public override string SheetNote => "High kicks hit hardest and pass over the crouched, low ones slow, middle ones break balance.";
    public override string Status => $"{Heights[_height]} kicks{(Chambered ? "   CHAMBERED" : "")}{(Opening ? "   OPENING" : "")}";

    protected override (float, float, float, float) SlipStep(Vector3 wishDir) => (DodgeRules.Step.Distance, DodgeRules.Step.Time, 0.2f, DodgeRules.Cooldown);

    private bool CanLeap => Toward > 0.5f && Ahead(Round.Range * 0.75f, 80f) == null;  // with room for it

    // Round in the air on the way to someone, or as far as it goes
    private void Leap(Strike kick, float range, float stamina)
    {
        var foe = Ahead(range, 60f);
        float apart = foe == null ? range : ((foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f }).Length();
        if (Throw(Stringed(kick, 'Y'), stamina, Chambered)) FlyAt(foe, Mathf.Clamp((apart - 1f) / Striker.Current.WindUp, 2f, 12f), range);
    }

    protected override void Fly(float range) { if (Host.Motor.IsWallRunning) Leap(Turning540, range, 15f); else base.Fly(range); }

    protected override void Fight(Vector3 wishDir)
    {
        bool x = Pressed("monk_left"), y = !x && Pressed("monk_right"), b = !x && !y && Pressed("monk_kick");
        if (!x && !y && !b) return;
        if (y && Power && Staggered() is { } victim) { Finish(victim); return; }
        if (b && Host.Running) { Leap(Turning540, RunRange, 15f); return; }
        if (y && CanLeap) { Leap(Tornado, TornadoRange, 12f); return; }
        bool hook = y && Toward < -0.5f;
        var kick = x ? Quick : hook ? HookKick : y ? Round : Back;
        // Best at the last of its reach, poor up close
        var foe = Ahead(kick.Range, 80f);
        float apart = foe == null ? 0f : ((foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f }).Length();
        float reach = foe == null ? 1f : apart > kick.Range * 0.75f ? 1.3f : apart < 1f ? 0.6f : 1f;
        if (!hook) kick = _height switch
        {
            0 => kick with { Low = 1.3f, On = [BodyZone.Head], Damage = kick.Damage * 1.25f, Clip = x ? "front_kick" : y ? "round_kick" : kick.Clip },
            2 => kick with { Slow = 1.5f, Damage = kick.Damage * 0.85f, Clip = "leg_sweep", On = Wounds.Legs, Whole = false },
            _ => kick with { Poise = kick.Poise * 1.5f },
        };
        Throw(Stringed(kick with { Damage = kick.Damage * reach }, x ? 'X' : y ? 'Y' : 'B'), x ? 5f : 9f, Chambered);
    }

    protected override bool Throw(Strike strike, float stamina, bool chambered)
    {
        if (!Self.Spend(stamina)) return false;
        float quick = (chambered ? 0.5f : 1f) * (Opening ? 0.6f : 1f);
        if (strike.Whole) { quick = Mathf.Max(quick, 0.7f); strike = strike with { Recover = strike.Recover * quick }; }    // a turn takes its time
        Striker.Begin(strike with { WindUp = strike.WindUp * quick, Damage = strike.Damage * (Opening ? 1.3f : 1f) });
        return true;
    }
}
