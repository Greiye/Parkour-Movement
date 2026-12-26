using System;
using System.Linq;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Never still: sways from side to side, and the leg that is back is the one that kicks. A kick at the end of a sway is on the beat: quicker, harder,
// and it keeps the rhythm going. High blows pass over whoever is low or upside down, and kicks run into each other, on the feet or on the hands.
// Each move below stands alone: its label, what it costs, its strike and what it does. They share the ginga, Kick and staying low, nothing else.
public class CapoeiristaKit : MonkKit
{
    // One thing a button does
    public sealed record Move(string Label, float Cost, Action Do);

    public CapoeiristaKit()
    {
        Crescent = new("Crescent kick", 5f, () => Kick(Crescent, CrescentStrike));
        Push = new("Push kick", 5f, () => Kick(Push, PushStrike));
        Compass = new("Compass kick", 10f, () => Kick(Compass, CompassStrike, true));
        Sweeping = new("Low sweep", 7f, LowSweep);
        Scissors = new("Scissor takedown", 12f, ScissorTakedown);
        Cartwheel = new("Cartwheel", 8f, OverTheHands);
        CartwheelKick = new("Cartwheel kick", 4f, KickOutOfIt);
        Handstand = new("Handstand", 3f, () => { if (!Motor.TryHandstand()) Host.Say(NoHands); });
        HeelDrop = new("Heel drop", 6f, () => Kick(HeelDrop, HeelStrike));
        LegSpin = new("Leg spin", 9f, () => Kick(LegSpin, SpinStrike));
        DownToSweep = new("Down into a sweep", 0f, () => { if (Motor.LeaveHandstand(false)) (_next, _nextLeft) = (Sweeping, 1f); });
        ComeDown = new("Come down", 0f, () => Motor.LeaveHandstand(false));
    }

    public override ClassDefinition Definition { get; } = Body("Capoeirista", 15, new(0.62f, 1f, 0.12f));
    protected static Ginga.Settings Rules => Ginga.Rules;

    public Ginga Ginga { get; } = new();
    private bool StickStill => _wish.LengthSquared() <= 0.01f;     // the stick is left alone
    private bool _low, _wheeling;   // the kick it is throwing goes under blows; it was in a cartwheel
    private Move _last;             // the kick it is throwing
    private Vector3 _wish;

    public override PadSlot? LeapSlot => null;
    public override KitAction[] Actions { get; } = [.. new MonkKit().Actions, new("monk_low", PadSlot.A)];

    private ParkourMotor Motor => Host.Motor;
    private string NoHands => Motor.HurtLegs > 1 ? "Not on those legs" : Motor.HurtArms > 0 ? "Not on that arm" : "No room";
    protected override bool Armoured => false;
    protected override bool HasStances => false;
    protected override void WasHurt() => Ginga.Lose();

    // ---- On the feet

    // The long leg up from behind, across at head height
    public Move Crescent { get; }
    private static readonly Strike CrescentStrike = new(1.9f, 2.4f, 10f, 0.16f, 0.24f) { Poise = 8f, Weapon = Fists, Clip = "crescent_kick" };

    // Straight out, to make room
    public Move Push { get; }
    private static readonly Strike PushStrike = new(1.9f, 1.2f, 10f, 0.16f, 0.24f) { Poise = 9f, Knockback = 8f, Weapon = Fists, Clip = "front_kick" };

    // Round over both hands, the heel at head height and the body under whatever comes
    public Move Compass { get; }
    private static readonly Strike CompassStrike = new(2.3f, 3.4f, 17f, 0.26f, 0.36f) { Poise = 18f, Knockback = 3f, Weapon = Fists, Clip = "compass_kick", On = [BodyZone.Head] };

    // Trips on the beat, after a duck or a cartwheel, or whoever is in the middle of a blow of their own. Otherwise only the unsteady
    public Move Sweeping { get; }
    private static readonly Strike SweepStrike = new(2f, 2.8f, 7f, 0.18f, 0.25f) { Poise = 10f, Stun = 0.5f, Weapon = Fists, Clip = "low_sweep", On = Wounds.Legs };
    private void LowSweep()
    {
        bool sure = Ginga.OnBeat || Opening || Rules.AlwaysTrips;
        Kick(Sweeping, SweepStrike with { OnHit = foe => { if (sure || foe.BlowIn > 0f) Knock(foe, Rules.Trip); else Trip(foe); } }, true);
    }

    // In at their legs feet first, and both of them down. This one gets up first
    public Move Scissors { get; }
    private static readonly Strike ScissorStrike = new(1.7f, 7f, 12f, 0.2f, 0.3f) { Poise = 16f, Weapon = Fists, Clip = "scissor_takedown", On = Wounds.Legs, Moving = true };
    private void ScissorTakedown()
    {
        var foe = Ahead(3.8f, 60f);
        float time = Mathf.Max(FlyAt(foe, 9f, 2.6f), 0.18f);
        Kick(Scissors, ScissorStrike with { WindUp = time, Recover = Mathf.Max(time * 1.5f, 0.45f), Only = foe, OnHit = victim => Knock(victim, Rules.Trip + 0.4f) }, true, true);
    }

    // High blows pass overhead for as long as it is held, and one that does leaves them open
    public bool Ducking { get; private set; }
    private bool _duckRight;
    private void Duck()
    {
        bool was = Ducking;
        Ducking = Host.KitHasButtons && !InMotion && !Striker.IsBusy && Held("monk_parry") && Self.Stunned <= 0f;
        if (Ducking && !was) _duckRight = Ginga.RightBack;
    }

    // Low turn: round on the hands and out of the way
    public override string StepClip => "low_turn";
    protected override float SlipCost => 4f;
    protected override (float, float, float, float) SlipStep(Vector3 wishDir) => (DodgeRules.Step.Distance, DodgeRules.Step.Time, 0.24f, DodgeRules.Cooldown);
    public override bool Plants => false;              // nor does it ever stand still

    // ---- Over the hands

    // Toward the stick, under high blows. Whatever is kicked out of the end of it is quicker and harder
    public Move Cartwheel { get; }
    private void OverTheHands()
    {
        if (!Motor.TryCartwheel(StickStill ? Self.Facing : _wish)) { Host.Say(NoHands); return; }
        Host.Sound("swing", Host.Chest, -14f, 1.3f);
    }

    // The same cartwheel, one heel whipped over and down
    public new Move CartwheelKick { get; }
    private void KickOutOfIt()
    {
        if (!Motor.TryKickFromCartwheel()) return;
        var (timed, beat) = Ginga.Time(CartwheelBlow());
        var blow = CartwheelBlow();
        Begin(CartwheelKick, timed with { WindUp = blow.WindUp, Recover = blow.Recover }, beat, true);
    }

    // The hands walk under the stick
    public Move Handstand { get; }
    public Move ComeDown { get; }

    // One heel straight down on whoever is in front, and back up
    public Move HeelDrop { get; }
    private static readonly Strike HeelStrike = new(1.9f, 1.6f, 14f, 0.24f, 0.34f) { Poise = 18f, Stun = 0.3f, Weapon = Fists, Clip = "handstand_heel", On = [BodyZone.Head], Moving = true, Whole = true };

    // Legs split and swung right round
    public Move LegSpin { get; }
    private static readonly Strike SpinStrike = new(2f, 7f, 11f, 0.24f, 0.46f) { Poise = 14f, Knockback = 4f, Weapon = Fists, Clip = "handstand_spin", On = [BodyZone.Head], Moving = true, Whole = true };

    // Out of the handstand, and a sweep as the feet touch
    public Move DownToSweep { get; }
    private Move _next;
    private float _nextLeft;

    // ---- What they share

    // Every kick comes through here: timed by the sway, thrown with the leg that is back, better out of a duck or a cartwheel
    private void Kick(Move move, Strike strike, bool low = false, bool flying = false)
    {
        var (timed, beat) = Ginga.Time(strike);
        if (flying) timed = timed with { WindUp = strike.WindUp, Recover = strike.Recover };     // it takes as long as the flight does
        else if (Opening) timed = timed with { WindUp = timed.WindUp * 0.75f, Damage = timed.Damage * 1.3f, Poise = timed.Poise * 1.3f };
        bool right = Ginga.NextIsRight();
        if (timed.Clip != "front_kick") timed = timed with { Clip = timed.Clip + (right ? "_right" : "_left") };
        Begin(move, timed, beat, low);
    }

    private void Begin(Move move, Strike strike, bool beat, bool low)
    {
        (_last, _low) = (move, low);
        Striker.Begin(strike);
        if (beat) CombatFx.Ring(Self.Body.GetParent(), Self.Body.GlobalPosition + Vector3.Up * 0.05f, 0.9f, Definition.Shirt, 0.2f);
    }

    // Which move a button is just now. Null where it is the Monk's own, or nothing
    private Move MoveOn(string action)
    {
        if (Motor.IsHandstanding) return action switch { "monk_left" => HeelDrop, "monk_right" => LegSpin, "monk_low" or "monk_kick" => DownToSweep, "monk_stance" => ComeDown, _ => null };
        if (InMotion && !Motor.IsCartwheel) return null;
        return action switch
        {
            "monk_left" => Motor.CanKickFromCartwheel ? CartwheelKick : _wish.Dot(Self.Facing) > 0.5f ? Push : Crescent,
            "monk_right" => Compass,
            "monk_low" => Sweeping,
            "monk_kick" => Push,
            "monk_power" => Scissors,
            "monk_stance" => Host.Pad != null || !StickStill ? Cartwheel : Handstand,     // the enemies have no use for a handstand
            _ => null,
        };
    }

    public override string Label(PadSlot slot) => MoveOn(ActionOn(slot))?.Label ?? slot switch
    {
        PadSlot.LT or PadSlot.RT or PadSlot.RB when Motor.IsHandstanding || Motor.IsCartwheel => "",
        PadSlot.RB => "Low turn",
        PadSlot.LT => InMotion ? "Parry" : "Duck (hold)",
        PadSlot.B or PadSlot.RT => base.Label(slot),
        _ => "",
    };
    protected override string WhyNot(string action) => action switch
    {
        "monk_parry" or "monk_power" or "monk_slip" when Motor.IsHandstanding => "Not on your hands",
        "monk_slip" => Wait("Low turn", "slip"),
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Crescent kick. Forward: push kick"), (PadSlot.Y, "Compass kick, hands on the floor"), (PadSlot.A, "Low sweep"), (PadSlot.B, "Push kick"), (PadSlot.RB, "Low turn toward the stick"),
            (PadSlot.LT, "Duck (hold)"), (PadSlot.RT, "Scissor takedown. In a parkour move: kick"), (PadSlot.LB, "Cartwheel toward the stick. Without it: handstand")),
        PadLayer.Of("!", "in a cartwheel", (PadSlot.X, "Cartwheel kick")),
        PadLayer.Of("!!", "in a handstand", (PadSlot.X, "Heel drop"), (PadSlot.Y, "Leg spin, all round"), (PadSlot.A, "Down into a sweep"), (PadSlot.B, "Down into a sweep"), (PadSlot.LB, "Come down")),
    ];
    public override string SheetNote => "Kick at the end of a sway to stay on the beat: harder, quicker, and a sweep always trips. Kicks run into each other.";
    public override string Status => $"Rhythm {Ginga.Rhythm} of {Ginga.MostRhythm}{(Ducking ? "   DUCKING" : "")}{(Opening ? "   OPENING" : "")}";

    public override KitPose Pose => InMotion && !KeepsButtons ? base.Pose : default;
    public override float MoveScale => Ducking ? 0.4f : 1f;
    public override bool KeepsButtons => Motor.IsCartwheel || Motor.IsHandstanding;
    internal protected override bool TakesOver(PadSlot slot) => Motor.IsCartwheel ? slot is PadSlot.X : Motor.IsHandstanding && slot is PadSlot.X or PadSlot.Y or PadSlot.A or PadSlot.B or PadSlot.LB;
    protected override float Memory => Motor.IsCartwheel || Striker.IsBusy ? 0.4f : base.Memory;    // a press in one move is for the next
    public override KitStance? StandsIn => Ducking ? new($"capoeira_duck_{(_duckRight ? "right" : "left")}", 0f, 0.6f, true) : Ginga.StandsIn;

    public override void Equip() { base.Equip(); Self.Struck += Under; }
    public override void Unequip() { base.Unequip(); Self.Struck -= Under; StandUp(); }
    public override void Exit() { base.Exit(); StandUp(); }
    private void StandUp() { Ducking = _low = _wheeling = Self.Ducking = false; _next = null; Ginga.Tick(0f, false); Ginga.Lose(); }

    // Something went overhead
    private void Under(HitInfo hit, HitResult result, float damage)
    {
        if (result != HitResult.Evaded || !Self.Ducking || Slipped) return;
        Host.Say("Under it");
        Open();
    }

    public override void Tick(float dt, Vector3 wishDir)
    {
        _wish = wishDir;
        if (Ginga.Tick(dt, Host.KitHasButtons || KeepsButtons) && Rules.Drum && Host.Pad == null) Host.Sound("slam", Host.Chest, -22f, Ginga.RightBack ? 1.5f : 1.9f);
        // Out of the end of one kick into another. The same one again has to wait its turn.
        if (Rules.Flows && Striker is { IsBusy: true, HasLanded: true } && Actions.Any(a => JustPressed(a.Name) && MoveOn(a.Name) is { } next && next != _last)) Striker.Cancel();

        if (_wheeling && !Motor.IsCartwheel) Open();
        _wheeling = Motor.IsCartwheel;
        if (_next != null && ((_nextLeft -= dt) <= 0f || !Motor.IsHandstanding && Motor.TryStand() && Host.CanAct)) { if (_nextLeft > 0f) Use(_next); _next = null; }
        if (_wheeling) { if (Motor.CanKickFromCartwheel && Pressed("monk_left")) Use(CartwheelKick); }
        else if (Motor.IsHandstanding) { if (!Striker.IsBusy && Mathf.IsEqualApprox(Motor.GymTurn, Mathf.Pi)) Fight(wishDir); }
        else base.Tick(dt, wishDir);

        _low &= Striker.IsBusy;
        Duck();
        Self.Ducking = Rules.Ducks && (Ducking || _low || _wheeling);
        if (Ducking || _low && !_wheeling) Self.Height = Mathf.Min(Self.Height, 1f);
    }

    // On foot the duck is held, not pressed
    protected override bool Defend()
    {
        if (InMotion) return base.Defend();
        Pressed("monk_parry");
        return false;
    }

    protected override void Fight(Vector3 wishDir)
    {
        foreach (var action in Actions) if (MoveOn(action.Name) is { } move && Pressed(action.Name)) { Use(move); return; }
    }

    private void Use(Move move) { if (Self.Spend(move.Cost)) move.Do(); }
}
