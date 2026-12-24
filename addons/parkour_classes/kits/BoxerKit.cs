using Godot;

namespace ParkourClasses;

// The Monk with no kicks: slips, counters and one loaded punch. Long Guard reaches further, Peek-a-boo blocks and slips quicker.
public class BoxerKit : MonkKit
{
    public override ClassDefinition Definition { get; } = Body("Boxer", 10, new(0.95f, 0.85f, 0.1f));

    private static readonly Strike
        Jab = new(1.35f, 1.3f, 5f, 0.05f, 0.12f) { Poise = 4f, Left = true, Weapon = Fists },
        Cross = new(1.4f, 1.3f, 10f, 0.09f, 0.2f) { Poise = 9f, Weapon = Fists },
        Hook = new(1.2f, 2f, 12f, 0.13f, 0.24f) { Poise = 14f, Left = true, Knockback = 2.5f, Weapon = Fists },
        Uppercut = new(1.15f, 1.3f, 13f, 0.14f, 0.28f) { Poise = 18f, Knockback = 2f, Weapon = Fists };

    private const float CounterTime = 0.35f, LoadTime = 0.35f;

    public bool PeekABoo { get; private set; }
    private float _counter;
    private bool _wall;

    protected override string Combo => PeekABoo ? "XYB" : "XXY";
    protected override bool Armoured => _loadedOnSlip && Striker.IsBusy;
    private bool _loadedOnSlip;

    public override KitPose Pose => _leaning < 0.9f || (PeekABoo && Held("monk_parry")) ? new(KitPoseKind.Guard) : base.Pose;

    // The head goes first and furthest, the feet follow. In peek-a-boo less far, quicker, and with the hands up
    private const float LeanTime = 0.52f, WeaveTime = 0.62f, Tight = 0.68f;
    private float _leaning = 1f, _right, _ahead, _weave = 1f;
    private bool _weaving, _tight;

    public override BodyLean Lean => _leaning >= 1f ? default : (_weaving ? BodyLean.Weave(_weave, _leaning) : BodyLean.Slip(_right, _ahead, _leaning)) * (_tight ? Tight : 1f);

    protected override void Slipping(Vector3 wishDir)
    {
        (_leaning, _tight, _weaving) = (0f, PeekABoo, wishDir.LengthSquared() < 0.01f);
        if (_weaving) { _weave = -_weave; return; }     // the other way each time
        _right = wishDir.Dot(Self.Facing.Cross(Vector3.Up));
        _ahead = wishDir.Dot(Self.Facing);
    }

    public override void Exit() { base.Exit(); _leaning = 1f; }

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
        _leaning = Mathf.Min(1f, _leaning + dt / ((_weaving ? WeaveTime : LeanTime) * (_tight ? 0.75f : 1f)));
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
