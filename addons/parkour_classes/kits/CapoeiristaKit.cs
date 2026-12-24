using System;
using System.Linq;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Never still: sways from side to side, and the leg that is back is the one that kicks. A kick at the end of a sway is on the beat: quicker, harder,
// and it keeps the rhythm going. High blows pass over a duck, a low sweep, the compass kick and the scissors.
// Each move below stands alone: its strike, what it costs, its label and what it does. They share the ginga and staying low, nothing else.
public class CapoeiristaKit : MonkKit
{
    public override ClassDefinition Definition { get; } = Body("Capoeirista", 15, new(0.62f, 1f, 0.12f));
    protected static Ginga.Settings Rules => Ginga.Rules;

    public Ginga Ginga { get; } = new();
    private bool _low;              // for as long as the kick it is throwing
    private Action _last;           // the kick it is throwing

    protected override bool Armoured => false;
    protected override void Swap() { }
    protected override void WasHurt() => Ginga.Lose();

    // Crescent kick: the long leg up from behind, across at head height
    private static readonly Strike Crescent = new(1.9f, 2.4f, 10f, 0.16f, 0.24f) { Poise = 8f, Weapon = Fists, Clip = "crescent_kick" };
    private void CrescentKick() { if (Self.Spend(5f)) Kick(CrescentKick, Crescent); }

    // Push kick: straight out, to make room
    private static readonly Strike Push = new(1.9f, 1.2f, 10f, 0.16f, 0.24f) { Poise = 9f, Knockback = 8f, Weapon = Fists, Clip = "front_kick" };
    private void PushOff() { if (Self.Spend(5f)) Kick(PushOff, Push); }

    // Compass kick: round over both hands, the heel at head height and the body under whatever comes
    private static readonly Strike Compass = new(2.3f, 3.4f, 17f, 0.26f, 0.36f) { Poise = 18f, Knockback = 3f, Weapon = Fists, Clip = "compass_kick", On = [BodyZone.Head] };
    private void CompassKick() { if (Self.Spend(10f)) Kick(CompassKick, Compass, true); }

    // Low sweep: trips on the beat, after a duck, or whoever is in the middle of a blow of their own. Otherwise only the unsteady
    private static readonly Strike Sweeping = new(2f, 2.8f, 7f, 0.18f, 0.25f) { Poise = 10f, Stun = 0.5f, Weapon = Fists, Clip = "low_sweep", On = Wounds.Legs };
    private void LowSweep()
    {
        if (!Self.Spend(7f)) return;
        bool sure = Ginga.OnBeat || Opening || Rules.AlwaysTrips;
        Kick(LowSweep, Sweeping with { OnHit = foe => { if (sure || foe.BlowIn > 0f) Knock(foe, Rules.Trip); else Trip(foe); } }, true);
    }

    // Scissor takedown: in at their legs feet first, and both of them down. This one gets up first
    private static readonly Strike Scissors = new(1.7f, 7f, 12f, 0.2f, 0.3f) { Poise = 16f, Weapon = Fists, Clip = "scissor_takedown", On = Wounds.Legs, Moving = true };
    private void ScissorTakedown()
    {
        if (!Self.Spend(12f)) return;
        var foe = Ahead(3.8f, 60f);
        float time = Mathf.Max(FlyAt(foe, 9f, 2.6f), 0.18f);
        Kick(ScissorTakedown, Scissors with { WindUp = time, Recover = Mathf.Max(time * 1.5f, 0.45f), Only = foe, OnHit = victim => Knock(victim, Rules.Trip + 0.4f) }, true, true);
    }

    // Duck: high blows pass overhead for as long as it is held, and one that does leaves them open
    public bool Ducking { get; private set; }
    private void Duck() => Ducking = Host.KitHasButtons && !InMotion && !Striker.IsBusy && Held("monk_parry") && Self.Stunned <= 0f;

    // Low turn: round on the hands and out of the way
    public override string StepClip => "low_turn";
    protected override float SlipCost => 4f;
    protected override (float, float, float, float) SlipStep(Vector3 wishDir) => (2.4f, 0.22f, 0.24f, 0.35f);

    // Every kick starts here: timed by the sway, thrown with the leg that is back, better out of a duck
    private void Kick(Action move, Strike strike, bool low = false, bool flying = false)
    {
        var (timed, beat) = Ginga.Time(strike);
        if (flying) timed = timed with { WindUp = strike.WindUp, Recover = strike.Recover };     // it takes as long as the flight does
        else if (Opening) timed = timed with { WindUp = timed.WindUp * 0.75f, Damage = timed.Damage * 1.3f, Poise = timed.Poise * 1.3f };
        bool right = Ginga.NextIsRight();
        if (timed.Clip != "front_kick") timed = timed with { Clip = timed.Clip + (right ? "_right" : "_left") };
        (_last, _low) = (move, low);
        Striker.Begin(timed);
        if (beat) CombatFx.Ring(Self.Body.GetParent(), Self.Body.GlobalPosition + Vector3.Up * 0.05f, 0.9f, Definition.Shirt, 0.2f);
    }

    // Which move a button is just now. Null for one that isn't a kick
    private Action MoveOn(string action, Vector3 wishDir) => action switch
    {
        "monk_left" => wishDir.Dot(Self.Facing) > 0.5f ? PushOff : CrescentKick,
        "monk_right" => CompassKick,
        "monk_kick" => LowSweep,
        "monk_power" => ScissorTakedown,
        _ => null,
    };

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => "Crescent kick",
        PadSlot.Y => "Compass kick",
        PadSlot.B => InMotion ? "Flying kick" : "Low sweep",
        PadSlot.RB => "Low turn",
        PadSlot.LT => InMotion ? "Parry" : "Duck (hold)",
        PadSlot.RT => InMotion ? base.Label(slot) : "Scissor takedown",
        _ => "",
    };
    protected override string WhyNot(string action) => action == "monk_slip" ? Wait("Low turn", "slip") : "";

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Crescent kick. Forward: push kick"), (PadSlot.Y, "Compass kick, hands on the floor"), (PadSlot.B, "Low sweep"), (PadSlot.RB, "Low turn toward the stick"),
            (PadSlot.LT, "Duck (hold)"), (PadSlot.RT, "Scissor takedown. In a parkour move: kick")),
    ];
    public override string SheetNote => "Kick at the end of a sway to stay on the beat: harder, quicker, and a sweep always trips. Kicks run into each other.";
    public override string Status => $"Rhythm {Ginga.Rhythm} of {Ginga.MostRhythm}{(Ducking ? "   DUCKING" : "")}{(Opening ? "   OPENING" : "")}";

    public override KitPose Pose => InMotion ? base.Pose : default;
    public override float MoveScale => Ducking ? 0.4f : 1f;
    public override KitStance? Stance => Ducking ? new($"capoeira_duck_{(Ginga.RightBack ? "right" : "left")}", 0f, 0.6f, true) : Ginga.Stance;

    public override void Equip() { base.Equip(); Self.Struck += Under; }
    public override void Unequip() { base.Unequip(); Self.Struck -= Under; StandUp(); }
    public override void Exit() { base.Exit(); StandUp(); }
    private void StandUp() { Ducking = _low = Self.Ducking = false; Ginga.Tick(0f, false); Ginga.Lose(); }

    // Something went overhead
    private void Under(HitInfo hit, HitResult result, float damage)
    {
        if (result != HitResult.Evaded || !Self.Ducking || Slipped) return;
        Host.Say("Under it");
        Open();
    }

    public override void Tick(float dt, Vector3 wishDir)
    {
        if (Ginga.Tick(dt, Host.KitHasButtons) && Rules.Drum && Host.Pad == null) Host.Sound("slam", Host.Chest, -22f, Ginga.RightBack ? 1.5f : 1.9f);
        // Out of the end of one kick into another. The same one again has to wait its turn.
        if (Rules.Flows && Striker is { IsBusy: true, HasLanded: true } && Actions.Any(a => Host.IsJustPressed(a.Name) && MoveOn(a.Name, wishDir) is { } next && next != _last)) Striker.Cancel();
        base.Tick(dt, wishDir);
        _low &= Striker.IsBusy;
        Duck();
        Self.Ducking = Rules.Ducks && (Ducking || _low);
        if (Ducking || _low) Self.Height = Mathf.Min(Self.Height, 1f);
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
        foreach (var action in Actions) if (MoveOn(action.Name, wishDir) is { } move && Pressed(action.Name)) { move(); return; }
    }
}
