using Godot;

namespace ParkourClasses;

// Real punches from a boxer in motion capture, out of a boxer's stance. The Monk with no kicks: slips, counters and one loaded punch. Long Guard reaches further, Peek-a-boo blocks and slips quicker.
public class BoxerKit : MonkKit
{
    public override ClassDefinition Definition { get; } = Body("Boxer", 10, new(0.95f, 0.85f, 0.1f));

    private static readonly Strike
        Jab = new(1.35f, 1.3f, 6f, 0.09f, 0.17f) { Poise = 5f, Left = true, Weapon = Fists, Clip = "box_jab", Lands = Third, Fist = true },
        Cross = new(1.4f, 1.3f, 12f, 0.13f, 0.25f) { Poise = 11f, Weapon = Fists, Clip = "box_cross", Lands = Third, Fist = true },
        Hook = new(1.2f, 2f, 14f, 0.16f, 0.28f) { Poise = 16f, Left = true, Knockback = 2.5f, Weapon = Fists, Clip = "box_hook", Lands = Third, Fist = true },
        Uppercut = new(1.15f, 1.3f, 15f, 0.18f, 0.32f) { Poise = 20f, Knockback = 2f, Weapon = Fists, Clip = "box_uppercut", Lands = Third, Fist = true };

    private const float CounterTime = 0.35f, LoadTime = 0.35f, Third = 1f / 3f;

    public bool PeekABoo { get; private set; }
    private float _counter;
    private bool _wall;

    protected override string Combo => PeekABoo ? "XYB" : "XXY";
    protected override bool Armoured => _loadedOnSlip && Striker.IsBusy;
    private bool _loadedOnSlip;

    public override string Stance => "box_stance";
    public override KitPose Pose => PeekABoo && Held("monk_parry") ? new(KitPoseKind.Guard) : base.Pose;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => _counter > 0f ? "Counter jab" : "Jab",
        PadSlot.Y => _counter > 0f ? "Counter cross" : Power && Staggered() != null ? "Finisher" : "Cross",
        PadSlot.B => InMotion ? "Flying punch" : _counter > 0f ? "Counter hook" : "Hook",
        PadSlot.LT => PeekABoo ? "Guard (hold)" : "Parry",
        PadSlot.RT => InMotion ? "Flying punch" : "Loaded (hold)",
        PadSlot.LB => PeekABoo ? "Long guard" : "Peek-a-boo",
        _ => base.Label(slot),
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Jab"), (PadSlot.Y, "Cross"), (PadSlot.B, "Hook. Forward: uppercut"), (PadSlot.RB, "Slip toward the stick, weave without it"),
            (PadSlot.LT, "Parry. In peek-a-boo: guard (hold)"), (PadSlot.RT, "Loaded (hold): the next punch. In a parkour move: flying punch"), (PadSlot.LB, "Peek-a-boo or long guard")),
        PadLayer.Of("!", "after a slip", (PadSlot.X, "Counter jab"), (PadSlot.Y, "Counter cross"), (PadSlot.B, "Counter hook")),
    ];
    public override string SheetNote => "With a wall close behind, slips are free and counters hit hardest.";
    public override string Status => $"{(PeekABoo ? "Peek-a-boo" : "Long guard")}{(Power && !InMotion ? "   LOADED" : "")}{(_wall ? "   ON THE ROPES" : "")}{(_counter > 0f ? "   COUNTER" : "")}";

    protected override void Swap() => PeekABoo = !PeekABoo;
    protected override void Open() => _counter = CounterTime;
    protected override float SlipCost => _wall ? 0f : 5f;
    protected override (float, float, float, float) SlipStep(Vector3 wishDir) => PeekABoo ? (1.4f, 0.1f, 0.2f, 0.28f) : (2f, 0.26f, 0.24f, 0.45f);

    protected override void Always(float dt)
    {
        _counter = Mathf.Max(0f, _counter - dt);
        _wall = Area.Ray(Self, Host.Chest, Host.Chest - Self.Facing, out _, out _, out _);
        if (!Striker.IsBusy) _loadedOnSlip = false;
    }

    protected override bool Defend()
    {
        Self.Guarding = PeekABoo && Held("monk_parry") && Host.CanAct;
        return !PeekABoo && base.Defend();
    }

    protected override void Fight(Vector3 wishDir)
    {
        bool x = Pressed("monk_left"), y = !x && Pressed("monk_right"), b = !x && !y && Pressed("monk_kick");
        if (!x && !y && !b) return;
        Self.Guarding = false;
        if (y && Power && Staggered() is { } victim) { Finish(victim); return; }
        var strike = x ? Jab : y ? Cross : wishDir.Dot(Self.Facing) > 0.5f ? Uppercut : Hook;
        if (!PeekABoo && x) strike = strike with { Range = 1.75f };
        if (_counter > 0f) strike = strike with { Damage = strike.Damage * (_wall ? 1.75f : 1.5f), Poise = strike.Poise * 1.5f };
        Throw(Stringed(strike, x ? 'X' : y ? 'Y' : 'B'), x ? 3f : 6f, Power);
    }

    protected override bool Throw(Strike strike, float stamina, bool power)
    {
        if (!Self.Spend(stamina * (power ? 3f : 1f))) return false;
        _loadedOnSlip = power && _counter > 0f;     // loaded out of a slip, nothing light stops it
        _counter = 0f;
        Striker.Begin(power ? strike with { Damage = strike.Damage * 2.2f, Poise = strike.Poise * 2f, Knockback = 5f, WindUp = LoadTime } : strike);
        return true;
    }

    protected override Strike FlyingStrike => new(1.9f, 1.6f, 12f, 0.2f, 0.25f) { Poise = 18f, Moving = true, Weapon = Fists };
}
