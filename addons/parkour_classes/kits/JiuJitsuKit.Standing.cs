using Godot;

namespace ParkourClasses;

// On the feet: getting hold of them, and getting them down. Each of these needs nothing but the Hold.
public partial class JiuJitsuKit
{
    private const string Fists = ParkourWeapons.WeaponFamiliarity.Unarmed;
    private static readonly Strike
        Kick = new(1.9f, 1.2f, 9f, 0.15f, 0.3f) { Poise = 10f, Knockback = 7f, Clip = "front_kick", Weapon = Fists },
        Sweep = new(1.7f, 2.4f, 7f, 0.16f, 0.35f) { Poise = 12f, Floor = 1.4f, Clip = "leg_sweep", On = Wounds.Legs, Weapon = Fists },
        Grip = new(1.25f, 1.3f, 2f, 0.12f, 0.4f) { Knockback = 0f, Unblockable = true, Left = true },
        Shot = new(1.7f, 1.2f, 2f, 0.12f, 0.5f) { Knockback = 0f, Unblockable = true, Whole = true },
        Leap = new(1.7f, 1.2f, 3f, 0.2f, 0.6f) { Knockback = 0f, Unblockable = true, Whole = true };

    private void PushKick() { if (Self.Spend(5f)) Striker.Begin(Kick); }

    private void LegSweep() { if (Self.Spend(9f)) Striker.Begin(Sweep); }

    // Low at the legs, and up on top of them
    private void DoubleLeg()
    {
        if (!Self.Spend(14f)) return;
        Host.Motor.TryDodgeStep(Host.Aim, 1.4f, 0.16f);
        Do(Shot with { OnHit = v => { if (Seize(v)) Take(HoldMove.Tackle, 0f); } }, "tackle");
    }

    // By whatever is looked at. Someone on the floor is got on top of instead
    private void Grab()
    {
        var part = AimedPart;
        if (Downed() is { } down)
        {
            if (part == BodyPart.Ankles) Seize(down, part);
            else if (Hold.Mount(down)) Carry();
            return;
        }
        Striker.Begin(Grip with { OnHit = v => { if (Seize(v, part) && part == BodyPart.Ankles) Hold.Begin(HoldMove.AnklePick); } });
    }

    // Up round an arm, and down with it between the legs
    private void FlyingArmBar()
    {
        if (!Self.Spend(20f)) return;
        Cool("flying arm bar", 5f);
        Host.Motor.TryDodgeStep(Host.Aim, 1.4f, 0.2f);
        Do(Leap with { OnHit = v =>
        {
            if (!Seize(v)) return;
            Hold.PullDown(GroundPosition.SideControl);
            if (Hold.Lock(Submission.ArmBar)) _squeezing = "bjj_flying";
        } }, "tackle");
    }

    private void HipThrow() => Take(HoldMove.Takeover, 14f);

    // From behind, or by the head: onto their front, and onto their back
    private void DragDown() => Take(HoldMove.Snapdown, 12f);
    private string WhyNotDown() => Hold.Ground != GroundPosition.None ? Hold.CanTakeBack ? "" : "Get past the legs first" : Hold.Part switch { BodyPart.Torso when !Hold.Behind => "Get behind them first", _ => "" };

    private void ToTheirBack() => Take(HoldMove.ArmDrag, 8f);
    private string WhyNotBehind() => Hold.Ground != GroundPosition.None ? Hold.CanAdvance ? "" : "No better position than this" : Hold.Behind ? "Behind them already" : "";

    private void IntoGuard() { if (Self.Spend(8f)) Hold.PullDown(GroundPosition.HalfGuard); }

    // Always goes down with them
    private void Take(HoldMove move, float stamina)
    {
        if (Self.Spend(stamina)) Hold.Begin(move);
    }

    private void Do(Strike strike, string clip)
    {
        Striker.Begin(strike);
        Performed?.Invoke(clip, Striker.Current.WindUp + Striker.Current.Recover);
    }

    // Someone on the floor within a step, ahead: knocked down, or crawling
    private Combatant Downed()
    {
        foreach (var foe in Host.Foes(2.4f))
        {
            bool crawls = foe.Crawling && foe.Height < 1f;
            if ((foe.Floored <= 0.15f && !crawls) || foe.HeldBy != null) continue;
            Vector3 middle = foe.Body.GlobalPosition + (foe.Floored <= 0f ? Vector3.Zero : foe.FaceDown ? foe.Facing : -foe.Facing) * 0.75f;
            if (CombatRules.InReach(Self.Body.GlobalPosition, Self.Facing, 1.6f, 2.6f, middle, foe.Radius)) return foe;
        }
        return null;
    }

    public (Combatant Foe, BodyPart Part)? Grabbable
    {
        get
        {
            if (Holding || !Host.CanAct || Self.Guarding) return null;
            if (Downed() is { } down) return (down, AimedPart == BodyPart.Ankles ? BodyPart.Ankles : BodyPart.Torso);
            foreach (var foe in Striker.Reached(Grip)) if (foe.Invulnerable <= Grip.WindUp && Hold.CanTake(foe)) return (foe, AimedPart);
            return null;
        }
    }
}
