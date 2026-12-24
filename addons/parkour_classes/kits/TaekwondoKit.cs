using Godot;

namespace ParkourClasses;

// The Monk with nothing but kicks, thrown high, middle or low, best at the end of their reach. RT holds a leg chambered: the kick out of it is
// faster, but there is no slipping or parrying on one foot and any blow puts them on the floor.
public class TaekwondoKit : MonkKit
{
    public override ClassDefinition Definition { get; } = Body("Taekwondo", 13, new(0.93f, 0.93f, 0.93f));

    private static readonly Strike
        Quick = new(1.9f, 1.2f, 8f, 0.1f, 0.18f) { Poise = 6f, Weapon = Fists, Clip = "front_kick" },
        Round = new(2.1f, 1.9f, 13f, 0.18f, 0.28f) { Poise = 12f, Knockback = 3f, Weapon = Fists, Clip = "round_kick" },
        Back = new(2.3f, 1.1f, 18f, 0.28f, 0.36f) { Poise = 18f, Knockback = 7f, Weapon = Fists, Clip = "front_kick" };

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
        PadSlot.Y => Power && Staggered() != null ? "Finisher" : "Round kick",
        PadSlot.B => InMotion ? "Flying kick" : "Back kick",
        PadSlot.RB => "Step",
        PadSlot.RT => InMotion ? base.Label(slot) : "Chamber (hold)",
        PadSlot.LB => $"Kick {Heights[(_height + 1) % 3].ToLower()}",
        _ => base.Label(slot),
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Quick kick"), (PadSlot.Y, "Round kick"), (PadSlot.B, "Back kick"), (PadSlot.RB, "Step in or out"), (PadSlot.LT, "Parry"),
            (PadSlot.RT, "Chamber (hold): faster kicks. In a parkour move: kick"), (PadSlot.LB, "Kick low, high or middle")),
    ];
    public override string SheetNote => "High kicks hit hardest and pass over the crouched, low ones slow, middle ones break balance.";
    public override string Status => $"{Heights[_height]} kicks{(Chambered ? "   CHAMBERED" : "")}{(Opening ? "   OPENING" : "")}";

    protected override (float, float, float, float) SlipStep(Vector3 wishDir) => Mathf.Abs(wishDir.Dot(Self.Facing)) > 0.6f ? (3.75f, 0.24f, 0.2f, 0.5f) : (2f, 0.16f, 0.18f, 0.45f);

    protected override void Fight(Vector3 wishDir)
    {
        bool x = Pressed("monk_left"), y = !x && Pressed("monk_right"), b = !x && !y && Pressed("monk_kick");
        if (!x && !y && !b) return;
        if (y && Power && Staggered() is { } victim) { Finish(victim); return; }
        var kick = x ? Quick : y ? Round : Back;
        // Best at the last of its reach, poor up close
        var foe = Ahead(kick.Range, 80f);
        float apart = foe == null ? 0f : ((foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f }).Length();
        float reach = foe == null ? 1f : apart > kick.Range * 0.75f ? 1.3f : apart < 1f ? 0.6f : 1f;
        kick = _height switch
        {
            0 => kick with { Low = 1.3f, On = [BodyZone.Head], Damage = kick.Damage * 1.25f, Clip = x ? "front_kick" : "round_kick" },
            2 => kick with { Slow = 1.5f, Damage = kick.Damage * 0.85f, Clip = "leg_sweep", On = Wounds.Legs },
            _ => kick with { Poise = kick.Poise * 1.5f },
        };
        Throw(Stringed(kick with { Damage = kick.Damage * reach }, x ? 'X' : y ? 'Y' : 'B'), x ? 5f : 9f, Chambered);
    }

    protected override bool Throw(Strike strike, float stamina, bool chambered)
    {
        if (!Self.Spend(stamina)) return false;
        float quick = (chambered ? 0.5f : 1f) * (Opening ? 0.6f : 1f);
        Striker.Begin(strike with { WindUp = strike.WindUp * quick, Damage = strike.Damage * (Opening ? 1.3f : 1f) });
        return true;
    }
}
