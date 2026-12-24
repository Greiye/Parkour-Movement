using System;
using System.Linq;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Two short sticks. X and Y never stop, and three strings of them end in something nastier. B takes the weapon out of a hand.
// Each move keeps its own numbers, cooldown, label and reason for not working, so that any of them can be lifted out alone.
// All they share is the sticks and Tempo: every blow thrown soon after the last makes the next one faster.
public class StickFighterKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Stick Fighter", 12, 1.05f, MoveSet.All, [], 95f, 0.9f)
    {
        Shirt = new(0.8f, 0.72f, 0.96f), LearnsKind = new() { [Sticks] = 1.5f },
    };

    public override KitAction[] Actions { get; } =
    [
        new("stick_left", PadSlot.X), new("stick_right", PadSlot.Y), new("stick_disarm", PadSlot.B), new("stick_block", PadSlot.LT),
        new("stick_drum", PadSlot.RT), new("stick_step", PadSlot.RB), new("stick_whirl", PadSlot.LB),
    ];

    private const string Sticks = WeaponFamiliarity.Sticks;

    public override bool TriggersInMotion => true;
    public override string WeaponInHand => Sticks;
    public override KitProp Prop => KitProp.Sticks;
    private bool InMotion => !Host.Motor.FreeToAct || !Self.Body.IsOnFloor();

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => StringLabel('X', "Left stick"),
        PadSlot.Y => StringLabel('Y', "Right stick"),
        PadSlot.B => DisarmLabel,
        PadSlot.LT => "Cross block (hold)",
        PadSlot.RT => InMotion ? FlyingLabel : "Drumroll (hold)",
        PadSlot.RB => "Side step",
        PadSlot.LB => "Whirl",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Left stick"), (PadSlot.Y, "Right stick"), (PadSlot.B, "Disarm. Nothing to take: wrist crack"), (PadSlot.RB, "Side step"),
            (PadSlot.LT, "Cross block (hold), parry as it goes up"), (PadSlot.RT, "Drumroll (hold). In a parkour move: flying double"), (PadSlot.LB, "Whirl, all round")),
        PadLayer.Of("!", "after a parry", (PadSlot.B, "Disarm at once, and they reel")),
    ];
    public override string SheetNote => $"{Spelt("XXY")} temple shot, {Spelt("XYXY")} four count, {Spelt("YYX")} knee breaker.";
    private static string Spelt(string buttons) => string.Join(" ", buttons.Select(b => PadLayout.Name(b == 'X' ? PadSlot.X : PadSlot.Y, true)));

    public override string Status => $"Tempo {Tempo}/{MostTempo}   {(_string == "" ? "" : string.Join(" ", _string.ToCharArray()))}{(_bound > 0f ? "   OPENING: disarm" : "")}{(Whirling is var w && w != "" ? "   " + w : "")}";
    private string Whirling => Ready("whirl") ? "" : Wait("Whirl", "whirl");

    public override void Equip() => Self.Parried += Bind;
    public override void Unequip() { Self.Parried -= Bind; Self.Guarding = false; }
    public override void Exit() { (Tempo, _string, _bound, _beat, _raised) = (0, "", 0f, 0, false); Self.Guarding = false; }

    protected override string WhyNot(string action) => action switch
    {
        "stick_whirl" => Wait("Whirl", "whirl"),
        "stick_left" or "stick_right" or "stick_disarm" when Self.Guarding => "Lower the sticks first",
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        KeepTempo(dt);
        _bound = Mathf.Max(0f, _bound - dt);
        if (_stringLeft > 0f && (_stringLeft -= dt) <= 0f) _string = "";

        if (Dodge("stick_step", wishDir.LengthSquared() > 0.01f ? wishDir : Self.Body.GlobalBasis.X * (_aside = -_aside), d => Host.Motor.TryDodgeStep(d, 2.8f, 0.17f), 0.2f)) { _beat = 0; return; }
        Block();
        if (Drumming()) return;
        if (CanActAnywhere && InMotion && Pressed("stick_drum")) { Flying(); return; }
        if (!Host.CanAct) return;
        if (Pressed("stick_drum")) Drum();
        else if (Self.Guarding) return;
        else if (Pressed("stick_left")) Tap('X', LeftStick);
        else if (Pressed("stick_right")) Tap('Y', RightStick);
        else if (Pressed("stick_disarm")) Disarm();
        else if (Ready("whirl") && Pressed("stick_whirl")) Whirl();
    }
    private float _aside = 1f;

    // ---- Shared: the sticks and their tempo

    public const int MostTempo = 5;
    private const float TempoTime = 0.8f, TempoGain = 0.06f;
    public int Tempo { get; private set; }
    private float _tempoLeft;

    private void KeepTempo(float dt) { if (!Striker.IsBusy && _tempoLeft > 0f && (_tempoLeft -= dt) <= 0f) Tempo = 0; }

    private void Hit(Strike strike)
    {
        float pace = 1f - TempoGain * Tempo;
        var then = strike.OnHit;
        Striker.Begin(strike with
        {
            WindUp = strike.WindUp * pace, Recover = strike.Recover * pace, Weapon = Sticks,
            OnHit = foe => { Host.Sound("stick_wood", Area.Middle(foe), -5f, (strike.Left ? 1.35f : 1.2f) + 0.04f * Tempo); then?.Invoke(foe); },
        });
        (Tempo, _tempoLeft) = (Mathf.Min(Tempo + 1, MostTempo), TempoTime);
    }

    private void Chips(Combatant foe, Color color, int count = 16) => CombatFx.Burst(Self.Body.GetParent(), Area.Middle(foe) + Vector3.Up * 0.3f, color, count, 3.5f, 0.07f);

    // ---- X and Y: one stick each, and the strings they make

    private static readonly Strike
        LeftStick = new(1.55f, 1.5f, 6f, 0.07f, 0.12f) { Poise = 4f, Left = true },
        RightStick = new(1.6f, 1.5f, 8f, 0.09f, 0.15f) { Poise = 6f };

    private static readonly (string Buttons, string Name, Func<Strike, Strike> Last)[] Strings =
    [
        ("XYXY", "Four count", s => s with { Damage = s.Damage * 1.8f, WindUp = 0.13f, Recover = 0.26f, Poise = 30f, Knockback = 5f, Whole = true }),     // both sticks
        ("XXY", "Temple shot", s => s with { Damage = s.Damage * 1.4f, WindUp = 0.12f, Recover = 0.22f, Poise = 14f, Stun = 0.5f, On = [BodyZone.Head] }),
        ("YYX", "Knee breaker", s => s with { Damage = s.Damage * 1.5f, WindUp = 0.11f, Recover = 0.2f, Poise = 14f, Slow = 2.5f, On = Wounds.Legs }),
    ];
    private const float StringTime = 0.8f;
    private string _string = "";
    private float _stringLeft;

    // What this button would finish, by the longest string that fits
    private (string Buttons, string Name, Func<Strike, Strike> Last)? Finishes(char button)
    {
        foreach (var s in Strings) if ((_string + button).EndsWith(s.Buttons)) return s;
        return null;
    }

    private string StringLabel(char button, string plain) => Finishes(button)?.Name ?? plain;

    private void Tap(char button, Strike strike)
    {
        if (!Self.Spend(3f)) return;
        if (Finishes(button) is { } end)
        {
            _string = "";
            Hit(end.Last(strike) with { OnHit = foe => Chips(foe, CombatFx.Gold) });
            Host.Say(end.Name);
            return;
        }
        _string = (_string + button)[^Mathf.Min(_string.Length + 1, 3)..];
        _stringLeft = StringTime;
        Hit(strike);
    }

    // ---- B: take what they hold, or numb the hand that would hold it

    private static readonly Strike
        Strip = new(1.6f, 1.8f, 4f, 0.16f, 0.3f) { Poise = 15f, Stun = 0.6f, Knockback = 2f, Unblockable = true, Whole = true, On = Wounds.Arms },
        WristCrack = new(1.55f, 1.4f, 7f, 0.1f, 0.22f) { Poise = 16f, Stun = 0.3f, On = Wounds.Arms };
    private const float BoundTime = 0.8f;
    private float _bound;       // seconds left in which a parried weapon is there for the taking

    private string DisarmLabel => ArmedFoe() != null ? "Disarm" : "Wrist crack";

    private Combatant ArmedFoe()
    {
        foreach (var foe in Host.Foes(2.2f))
            if (ClassController.HasWeapon(foe) && CombatRules.InReach(Self.Body.GlobalPosition, Self.Facing, Strip.Range, Strip.Arc, foe.Body.GlobalPosition, foe.Radius)) return foe;
        return null;
    }

    private void Bind(HitInfo hit)
    {
        _bound = BoundTime;
        CombatFx.Burst(Self.Body.GetParent(), Host.Chest + Self.Facing * 0.5f, CombatFx.Gold, 14, 3f, 0.07f);
        Host.Sound("stick_wood", Host.Chest, 0f, 1.1f);
    }

    private void Disarm()
    {
        if (!Self.Spend(8f)) return;
        if (ArmedFoe() is not { } foe) { Hit(WristCrack); return; }
        bool bound = _bound > 0f;
        _bound = 0f;
        Hit((bound ? Strip with { WindUp = 0.07f, Stun = 1.2f, Poise = 35f } : Strip) with
        {
            Only = foe,
            OnHit = them =>
            {
                if (Host.Disarm(them) is not { } what) return;
                Host.Say($"Disarmed: {what}");
                Host.Sound("ring", Area.Middle(them), -3f, 1.2f);
                Chips(them, CombatFx.Steel, 22);
            },
        });
    }

    // ---- LT: sticks crossed in front. The first moment turns a blow aside, after that they only stop it

    private const float ParryWindow = 0.16f;
    private bool _raised;

    private void Block()
    {
        bool want = Held("stick_block") && _beat == 0;
        if (want && !_raised && CanActAnywhere)
        {
            (_raised, Self.Parrying) = (true, ParryWindow);
            Host.StayInCombat();
            Host.Sound("stick_wood", Host.Chest, -16f, 1.6f);
        }
        if (!want) _raised = false;
        if (Pressed("stick_block")) { }     // taken up, whatever came of it
        Self.Guarding = _raised && Host.CanAct;
    }

    // ---- RT: beats for as long as it is held, both sticks at once to finish

    private static readonly Strike
        DrumBeat = new(1.55f, 1.6f, 4f, 0.06f, 0.05f) { Poise = 4f, Knockback = 0.6f },
        DrumEnd = new(1.7f, 1.8f, 12f, 0.14f, 0.32f) { Poise = 22f, Knockback = 7f, Whole = true };
    private const int MostBeats = 8;
    private int _beat;

    private void Drum()
    {
        if (!Self.Spend(4f)) return;
        Self.Guarding = false;
        _beat = 1;
        Hit(DrumBeat);
    }

    // True while it has the sticks
    private bool Drumming()
    {
        if (_beat == 0) return false;
        if (Self.Stunned > 0f || Self.HeldBy != null || !Host.KitHasButtons) { _beat = 0; return false; }
        if (Striker.IsBusy) return true;
        if (!Host.CanAct) { _beat = 0; return false; }
        if (Held("stick_drum") && _beat < MostBeats && Self.Spend(3f)) { Hit(DrumBeat with { Left = _beat++ % 2 == 1 }); return true; }
        _beat = 0;
        Hit(DrumEnd with { OnHit = foe => Chips(foe, CombatFx.Gold) });
        return true;
    }

    // ---- RT in a parkour move: both sticks down on someone. Out of a slide, across the shins; from a ledge, at the ankles above

    private string FlyingLabel => Host.Motor.IsSliding ? "Shin rap" : Host.Motor.IsOnLedge ? "Ankle rap" : "Flying double";

    private void Flying()
    {
        if (!Self.Spend(12f)) return;
        var motor = Host.Motor;
        float force = Mathf.Clamp(Speed / 8f, 0.75f, 1.5f);
        if (motor.IsSliding) Hit(new Strike(1.8f, 3f, 8f * force, 0.09f, 0.25f) { Poise = 14f, Slow = 2f, Knockback = 1f, Moving = true, On = Wounds.Legs });
        else if (motor.IsOnLedge)
        {
            Host.Recover(0.45f);
            Host.StayInCombat();
            Host.Sound("swing", Host.Chest, -6f, 1.2f);
            Vector3 edge = motor.LedgePoint - motor.LedgeNormal * 0.6f + Vector3.Up * 0.6f;
            CombatFx.Ring(Self.Body.GetParent(), motor.LedgePoint + Vector3.Up * 0.1f, 1.2f, CombatFx.Stone, 0.25f);
            Area.Hit(Self, edge, 1.5f, new HitInfo { Damage = 7f, Poise = 14f, Stun = 0.5f, Slow = 2f, Knockback = 2f, Direction = motor.LedgeNormal, On = Wounds.Legs }, each: foe => Host.Sound("stick_wood", Area.Middle(foe), -2f, 1.2f));
        }
        else
        {
            var foe = Ahead(5f, 60f);
            float time = FlyAt(foe, Mathf.Max(Speed, 11f), 4.5f);
            Hit(new Strike(1.9f, foe != null ? 7f : 1.8f, 15f * force, time, 0.25f) { Poise = 25f, Knockback = 6f, Moving = true, Whole = true, Only = foe, OnHit = them => Chips(them, CombatFx.Gold, 22) });
        }
    }

    // ---- LB: a full turn with both sticks out, for when they are all round

    private static readonly Strike Round = new(1.85f, 7f, 10f, 0.16f, 0.3f) { Poise = 18f, Knockback = 6f, Whole = true };
    private const float WhirlWait = 3f;

    private void Whirl()
    {
        if (!Self.Spend(15f)) return;
        Cool("whirl", WhirlWait);
        CombatFx.Ring(Self.Body.GetParent(), Self.Body.GlobalPosition + Vector3.Up, Round.Range, CombatFx.Stone, 0.3f);
        Hit(Round);
    }
}
