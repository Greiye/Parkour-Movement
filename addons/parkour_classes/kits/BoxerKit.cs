using System;
using Godot;

namespace ParkourClasses;

// Real punches from a boxer in motion capture, out of a boxer's stance. The Monk with no kicks: slips, counters and one loaded punch. Long Guard reaches further, Peek-a-boo blocks and slips quicker.
// Body shots take the breath out of people, feints draw a guard up over nothing, and a clinch gets the Boxer's own breath back.
public class BoxerKit : MonkKit
{
    public override ClassDefinition Definition { get; } = Body("Boxer", 10, new(0.95f, 0.85f, 0.1f));

    private static readonly Strike
        Jab = new(1.35f, 1.3f, 6f, 0.09f, 0.17f) { Poise = 5f, Left = true, Weapon = Fists, Clip = "box_jab", Lands = Third, Aimed = true },
        Cross = new(1.4f, 1.3f, 12f, 0.13f, 0.25f) { Poise = 11f, Weapon = Fists, Clip = "box_cross", Lands = Third, Aimed = true },
        Hook = new(1.2f, 2f, 14f, 0.16f, 0.28f) { Poise = 16f, Left = true, Knockback = 2.5f, Weapon = Fists, Clip = "box_hook", Lands = Third, Aimed = true },
        Uppercut = new(1.15f, 1.3f, 15f, 0.18f, 0.32f) { Poise = 20f, Knockback = 2f, Weapon = Fists, Clip = "box_uppercut", Lands = Third, Aimed = true },
        BodyJab = new(1.35f, 1.3f, 4f, 0.11f, 0.2f) { Drain = 14f, Knockback = 0.5f, Poise = 4f, Left = true, Weapon = Fists, Clip = "body_straight_left" },
        BodyCross = new(1.4f, 1.3f, 8f, 0.14f, 0.26f) { Drain = 22f, Knockback = 0.5f, Poise = 8f, Weapon = Fists, Clip = "body_straight_right" },
        BodyHook = new(1.2f, 1.8f, 10f, 0.17f, 0.31f) { Drain = 30f, Knockback = 0.5f, Poise = 12f, Left = true, Weapon = Fists, Clip = "body_hook" },
        Rising = new(1.3f, 1.8f, 15f, 0.14f, 0.26f) { Poise = 20f, Knockback = 3f, Weapon = Fists },
        TieUp = new(1.25f, 1.5f, 0f, 0.14f, 0.3f) { Knockback = 0f, Unblockable = true, Clip = "reach_in" };

    private const float CounterTime = 0.35f, LoadTime = 0.35f, HoldTime = 0.2f, RollAfter = 0.12f, FeintTime = 0.24f, Third = 1f / 3f;

    public static float RollTime { get; set; } = 0.55f;     // under and up the other side
    public static float BodyDrain { get; set; } = 1f;       // of the stamina a body shot takes
    public static float FooledFor { get; set; } = 0.7f;     // how long a feint holds a guard up

    public override Hold Hold { get; } = new();
    private bool Clinched => Hold.Victim != null;
    public override bool HandsFull => Clinched;
    public override bool BlocksJump => Clinched;
    public override float MoveScale => Clinched ? 0.45f : _leaning < 1f || Rolling ? 0f : 1f;     // through a slip or a roll the feet stay under it

    private static readonly string[] Punches = ["monk_left", "monk_right", "monk_kick"];
    private float _roll, _slipHeld = -1f, _stance = -1f, _acting, _sinceParry = 9f;
    private int _side = 1, _next = -1;              // which side the roll goes to, and the punch asked for out of it
    private bool _loaded;
    public bool Rolling => _roll > 0f;

    public bool PeekABoo { get; private set; }
    private float _counter;
    private bool _wall;

    protected override string Combo => PeekABoo ? "XYB" : "XXY";
    protected override bool Armoured => _loadedOnSlip && Striker.IsBusy;
    private bool _loadedOnSlip;

    public override KitStance? StandsIn => _acting > 0f || Clinched ? null : new("box_stance", 0f, 1f);
    public override float? ReadyHands => _acting > 0f || Clinched ? null : 1f;
    public override KitPose Pose => _acting > 0f || Clinched ? default : _leaning < 0.9f || (PeekABoo && Held("monk_parry")) ? new(KitPoseKind.Guard) : base.Pose;

    // The head goes first and furthest, the feet follow. In peek-a-boo less far, quicker, and with the hands up
    private const float LeanTime = 0.52f, WeaveTime = 0.62f, Tight = 0.68f;
    private float _leaning = 1f, _right, _ahead, _weave = 1f;
    private bool _weaving, _tight;

    public override BodyLean Lean => _leaning >= 1f || Rolling || Clinched ? default : (_weaving ? BodyLean.Weave(_weave, _leaning) : BodyLean.Slip(_right, _ahead, _leaning)) * (_tight ? Tight : 1f);

    protected override void Slipping(Vector3 wishDir)
    {
        (_leaning, _tight, _weaving) = (0f, PeekABoo, wishDir.LengthSquared() < 0.01f);
        if (_weaving) { _weave = -_weave; return; }     // the other way each time
        _right = wishDir.Dot(Self.Facing.Cross(Vector3.Up));
        _ahead = wishDir.Dot(Self.Facing);
    }

    public override string Label(PadSlot slot) => Clinched ? slot switch { PadSlot.X or PadSlot.Y or PadSlot.B => "Punch out of it", PadSlot.LB => "Clinch: let go to break", _ => "" } : slot switch
    {
        PadSlot.X or PadSlot.Y or PadSlot.B when Rolling => "Rising hook",
        PadSlot.X or PadSlot.Y or PadSlot.B when Feinting => "Feint",
        PadSlot.X when Toward < -0.5f => "Body jab",
        PadSlot.Y when Toward < -0.5f => "Body cross",
        PadSlot.B when Toward < -0.5f && !InMotion => "Body hook",
        PadSlot.X => _counter > 0f ? "Counter jab" : "Jab",
        PadSlot.Y => _counter > 0f ? "Counter cross" : Power && Staggered() != null ? "Finisher" : "Cross",
        PadSlot.B => InMotion ? "Flying punch" : _counter > 0f ? "Counter hook" : "Hook",
        PadSlot.LT => PeekABoo ? "Guard (hold)" : "Parry",
        PadSlot.RT => InMotion ? "Flying punch" : "Loaded (hold)",
        PadSlot.RB => "Slip. Hold: roll under",
        PadSlot.LB => PeekABoo ? "Long guard. Hold: clinch" : "Peek-a-boo. Hold: clinch",
        _ => base.Label(slot),
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Jab"), (PadSlot.Y, "Cross"), (PadSlot.B, "Hook. Forward: uppercut"), (PadSlot.RB, "Slip. Hold: roll under"),
            (PadSlot.LT, "Parry. In peek-a-boo: guard (hold)"), (PadSlot.RT, "Loaded (hold): the next punch. In a parkour move: flying punch"), (PadSlot.LB, "Peek-a-boo. Hold: clinch")),
        PadLayer.Of("Back", "stick held back", (PadSlot.X, "Body jab"), (PadSlot.Y, "Body cross"), (PadSlot.B, "Body hook")),
        PadLayer.Of("LT", "as you punch", (PadSlot.X, "Feint"), (PadSlot.Y, "Feint"), (PadSlot.B, "Feint")),
        PadLayer.Of("!", "after a slip", (PadSlot.X, "Counter jab"), (PadSlot.Y, "Counter cross"), (PadSlot.B, "Counter hook")),
        PadLayer.Of("Now", "when it comes up", (PadSlot.LB, "Just dodged: counter hook. Someone against a wall: body flurry")),
    ];
    public override string SheetNote => "With a wall close behind, slips are free and counters hit hardest. A punch out of a roll comes up as a rising hook. Let go of RT to feint a loaded punch.";
    public override string Status => $"{(PeekABoo ? "Peek-a-boo" : "Long guard")}{(Clinched ? "   CLINCH" : Rolling ? "   ROLLING" : "")}{(Power && !InMotion && !Clinched ? "   LOADED" : "")}{(_wall ? "   ON THE ROPES" : "")}{(_counter > 0f ? "   COUNTER" : "")}";

    public override Strike FinishingBlow => Uppercut;
    private int _flurry;
    private static readonly Strike[] Flurry = [BodyHook, BodyCross, BodyJab];
    public override ContextMove ContextFor(Situation now, Combatant foe) => now switch
    {
        Situation.Dodged when foe != null => new("Counter hook", () => Throw(Hook with { Damage = Hook.Damage * 1.5f, Poise = Hook.Poise * 1.5f, WindUp = 0.08f }, 6f, false)),
        Situation.AtWall => new("Body flurry", () => _flurry = Flurry.Length),
        _ => null,
    };

    private bool Fresh(string action) => Host.KitHasButtons && JustPressed(action);     // and leaves the press to whoever takes it
    protected override void Swap() => PeekABoo = !PeekABoo;
    protected override void Open() => _counter = CounterTime;
    protected override float SlipCost => _wall ? 0f : 5f;
    public override bool Plants => false;              // the slip already is one
    public override string StepClip => "";
    protected override (float, float, float, float) SlipStep(Vector3 wishDir) => PeekABoo ? (0.3f, 0.1f, 0.2f, 0.28f) : (0.45f, 0.2f, 0.24f, 0.45f);     // a small step: the head is what gets out of the way

    protected override void Always(float dt)
    {
        _counter = Mathf.Max(0f, _counter - dt);
        _leaning = Mathf.Min(1f, _leaning + dt / ((_weaving ? WeaveTime : LeanTime) * (_tight ? 0.75f : 1f)));
        _wall = Area.Ray(Self, Host.Chest, Host.Chest - Self.Facing, out _, out _, out _);
        if (!Striker.IsBusy) _loaded = _loadedOnSlip = false;
        if (Self.Stunned > 0f || !Host.KitHasButtons) _flurry = 0;
        if (_flurry > 0 && Host.CanAct) Throw(Flurry[--_flurry] with { Range = 1.8f }, 5f, false);
        _acting = Mathf.Max(0f, _acting - dt);
        _sinceParry = Fresh("monk_parry") ? 0f : _sinceParry + dt;
        if (Fresh("monk_slip")) _slipHeld = 0f;
        else if (_slipHeld >= 0f) _slipHeld = Held("monk_slip") ? _slipHeld + dt : -1f;
        if (Rolling && (_roll -= dt) <= 0f) _roll = 0f;
        if (_stance < 0f) return;
        // Let go early it was only a change of stance
        if (!Held("monk_stance")) { _stance = -1f; base.Stance(); }
        else if ((_stance += dt) > HoldTime && Host.CanAct)
        {
            _stance = -1f;
            Self.Guarding = false;
            Striker.Begin(TieUp with { OnHit = foe => { if (Held("monk_stance") && Seize(foe, BodyPart.Head)) Hold.Clinching = true; } });
        }
    }

    protected override void Stance() => _stance = 0f;
    public override void Exit() { base.Exit(); Hold.Release(); (_roll, _slipHeld, _stance, _next, _leaning, _flurry) = (0f, -1f, -1f, -1, 1f, 0); }

    public override void Tick(float dt, Vector3 wishDir)
    {
        _wish = wishDir;
        if (!Clinched) { base.Tick(dt, wishDir); return; }
        Host.StayInCombat();
        Self.Guarding = false;
        bool punch = Array.Exists(Punches, p => Pressed(p));
        if (Host.KitHasButtons && Held("monk_stance") && !punch) return;
        var foe = Hold.Victim;
        Hold.Release();
        foe.Shove(Self.Facing, 2.5f);
        if (punch) Rise(true); else Host.Recover(0.15f);
    }

    // Down under whatever is coming, toward the stick, or to the other side from last time
    private bool Roll()
    {
        if (_slipHeld < RollAfter || Rolling || Striker.IsBusy || !Host.KitHasButtons) return false;
        _slipHeld = -1f;
        if (!Self.Spend(_wall ? 0f : 6f)) return false;
        float aside = _wish.Dot(Self.Facing.Cross(Vector3.Up));
        _side = Mathf.Abs(aside) > 0.3f ? (aside > 0f ? 1 : -1) : -_side;
        (_roll, _next, _leaning) = (RollTime, -1, 1f);      // the roll takes over from the slip it began as
        Untouchable(RollTime);
        if (_wish.LengthSquared() > 0.01f) Host.Motor.TryDodgeStep(_wish, 0.4f, RollTime * 0.8f);
        Act(_side > 0 ? "roll_under_left" : "roll_under_right", RollTime);
        return true;
    }
    private Vector3 _wish;

    private void Act(string clip, float seconds) { _acting = seconds; Host.StayInCombat(); Host.Perform(clip, seconds); }

    // Up from under, behind the hand on the side it came up on
    private void Rise(bool right)
    {
        float mult = _counter > 0f ? _wall ? 1.75f : 1.5f : 1f;
        (_roll, _next, _acting) = (0f, -1, 0f);
        Throw(Rising with { Left = !right, Damage = Rising.Damage * mult, On = [BodyZone.Head], Clip = right ? "rising_hook_right" : "rising_hook_left" }, 6f, false);
    }

    private bool Feinting => Held("monk_parry") && (!PeekABoo || _sinceParry < 0.2f);

    // Half a punch. Whoever is near enough to mind it covers up, and wide open below
    private void Feint(bool left)
    {
        Self.Spend(CombatRules.FeintCost);
        Striker.Cancel();
        DropParry();
        Act(left ? "feint_left" : "feint_right", FeintTime);
        Host.Recover(FeintTime * 0.6f);
        foreach (var foe in Host.Foes(3f))
            if (CombatRules.InReach(Self.Body.GlobalPosition, Self.Facing, 3f, 1.8f, foe.Body.GlobalPosition, foe.Radius) && foe.Fool(FooledFor)) _counter = FooledFor;
    }

    protected override bool Defend()
    {
        if (Rolling)
        {
            Self.Guarding = false;
            int asked = Array.FindIndex(Punches, p => Pressed(p));
            if (asked >= 0) _next = asked;
            if (_next >= 0 && _roll < RollTime * 0.4f) Rise(_side > 0);
            return true;
        }
        if (Roll()) return true;
        if (Striker is { IsBusy: true, HasLanded: false } && (Pressed("monk_parry") || (_loaded && !Power))) { Feint(Striker.Current.Left); return true; }
        Self.Guarding = PeekABoo && Held("monk_parry") && Host.CanAct;
        return !PeekABoo && base.Defend();
    }

    protected override void Fight(Vector3 wishDir)
    {
        if (_stance >= 0f) return;
        bool x = Pressed("monk_left"), y = !x && Pressed("monk_right"), b = !x && !y && Pressed("monk_kick");
        if (!x && !y && !b) return;
        if (Feinting) { Feint(!y); return; }
        Self.Guarding = false;
        if (y && Power && Staggered() is { } victim) { Finish(victim); return; }
        bool low = Toward < -0.5f;
        var strike = low ? x ? BodyJab : y ? BodyCross : BodyHook : x ? Jab : y ? Cross : wishDir.Dot(Self.Facing) > 0.5f ? Uppercut : Hook;
        if (low) strike = strike with { Drain = strike.Drain * BodyDrain * (Power ? 1.5f : 1f) };
        else if (!PeekABoo && x) strike = strike with { Range = 1.75f };
        if (_counter > 0f) strike = strike with { Damage = strike.Damage * (_wall ? 1.75f : 1.5f), Poise = strike.Poise * 1.5f };
        Throw(Stringed(strike, x ? 'X' : y ? 'Y' : 'B'), x ? 3f : 6f, Power);
    }

    protected override bool Throw(Strike strike, float stamina, bool power)
    {
        if (!Self.Spend(stamina * (power ? 3f : 1f))) return false;
        _loaded = power;
        _loadedOnSlip = power && _counter > 0f;     // loaded out of a slip, nothing light stops it
        _counter = 0f;
        Striker.Begin(power ? strike with { Damage = strike.Damage * 2.2f, Poise = strike.Poise * 2f, Knockback = 5f, WindUp = LoadTime } : strike);
        return true;
    }

    protected override Strike FlyingStrike => new(1.9f, 1.6f, 12f, 0.2f, 0.25f) { Poise = 18f, Moving = true, Weapon = Fists };
}
