using System;
using Godot;

namespace ParkourClasses;

// What the buttons do with someone in hand: by the torso, head, wrists or ankles, or under you on the floor.
public partial class GrapplerKit
{
    public event Action<string, float> Performed;       // an animation to play, and for how many seconds

    private string _takedown;       // the button that began the one under way
    private float _blow, _blowIn;   // until the next one on the ground, and until this one lands
    private bool _heavy, _leftHand;

    // Where the camera looks picks the part: level is the torso
    public static BodyPart PartAt(float pitch) => Mathf.RadToDeg(pitch) switch { > 8f => BodyPart.Head, > -12f => BodyPart.Torso, > -30f => BodyPart.Wrists, _ => BodyPart.Ankles };
    public BodyPart AimedPart => Host.Called switch
    {
        null => PartAt(Host.AimPitch), BodyZone.Head => BodyPart.Head, BodyZone.Torso => BodyPart.Torso, BodyZone.LeftArm or BodyZone.RightArm => BodyPart.Wrists, _ => BodyPart.Ankles,
    };

    private bool Liftable => Hold.Victim.Weight <= Self.Stats.LiftLimit;

    private string HoldingLabel(PadSlot slot)
    {
        if (Hold.Move == HoldMove.Swing) return slot == PadSlot.X ? "Let go" : "";
        if (Hold.IsBusy) return "";
        if (Hold.Move == HoldMove.Overhead) return slot switch { PadSlot.X => "Hurl", PadSlot.Y => "Slam down", PadSlot.B => "Drop", PadSlot.RB => "Powerbomb", _ => "" };
        if (Hold.Ground != GroundPosition.None) return slot switch
        {
            PadSlot.X => "Punch", PadSlot.Y => "Elbow", PadSlot.B => "Stand up", PadSlot.LB => "Pull them up", PadSlot.LT => "Hold down (hold)",
            PadSlot.RB when Hold.CanAdvance => Hold.Ground == GroundPosition.HalfGuard ? "Side control" : "Full mount",
            PadSlot.RT when Hold.CanTakeBack => "Take the back",
            _ => "",
        };
        if (Hold.Part == BodyPart.Torso && LeaningLabel(slot) is { } leaning) return leaning;
        return (Hold.Part, slot) switch
        {
            (_, PadSlot.B) => "Drop",
            (BodyPart.Torso, PadSlot.X) => "Throw",
            (BodyPart.Torso, PadSlot.Y) => "Slam",
            (BodyPart.Torso, PadSlot.RB) => Hold.Behind ? "Belly-to-back throw" : "Suplex",
            (BodyPart.Torso, PadSlot.LB) => Hold.Behind ? "" : "Spinebuster",
            (BodyPart.Torso, PadSlot.RT) => Liftable ? "Lift overhead" : "Too heavy to lift",
            (BodyPart.Head, PadSlot.X) => "Headbutt",
            (BodyPart.Head, PadSlot.Y) => "Snapdown",
            (BodyPart.Head, PadSlot.RB) => "Headlock takeover",
            (BodyPart.Head, PadSlot.RT) => "Ram",
            (BodyPart.Head, PadSlot.LB) => Hold.CanSmash ? "Face smash" : "",
            (BodyPart.Wrists, PadSlot.LT) => "Human shield (hold)",
            (BodyPart.Wrists, PadSlot.X) => "Whip",
            (BodyPart.Wrists, PadSlot.Y) => "Arm drag",
            (BodyPart.Wrists, PadSlot.LB) => Hold.Victim.Armed ? "Take the weapon" : "",
            (BodyPart.Ankles, PadSlot.X) => Liftable ? "Giant swing" : "Too heavy to swing",
            _ => "",
        };
    }

    // What a wise wrestler feels coming, a moment before it does
    private string Warning
    {
        get
        {
            if (Holding && Hold.SeesEscape) return Hold.Ground is GroundPosition.None or GroundPosition.HalfGuard ? "GETTING LOOSE!   " : "BUCKING!   ";
            foreach (var foe in Host.Foes(2.2f)) if (foe.BlowIn > 0f && foe.BlowIn < Self.Stats.Warning) return "BLOW COMING!   ";
            return "";
        }
    }

    private void WhileHolding(float dt, Vector3 wishDir)
    {
        Host.StayInCombat();
        Self.Guarding = false;
        if (!Host.KitHasButtons) { Hold.Release(); return; } // knocked over, or off a ledge into some move
        if (_slamIn > 0f)
        {
            if ((_slamIn -= dt) <= 0f) Slam(22f, 0.9f);
            return;
        }
        if (Hold.Ground != GroundPosition.None) { OnTop(dt); return; }
        Vector3 way = wishDir.LengthSquared() > 0.01f ? wishDir : Self.Facing;
        if (Hold.Move == HoldMove.Swing) { if (Pressed("grap_throw")) Hold.Throw(way); return; }
        if (Hold.IsBusy)
        {
            Hold.Follow = Hold.Move == HoldMove.Tackle || (_takedown != null && Held(_takedown));
            Host.Recover(Hold.Move is HoldMove.Suplex or HoldMove.BellyToBack ? 0.95f : Hold.Move is HoldMove.ArmDrag or HoldMove.Ram or HoldMove.AnklePick ? 0.2f : 0.45f); // up off the floor again
            return;
        }
        bool high = Hold.Move == HoldMove.Overhead;
        if (high && !Hold.IsLifted) return;
        Lean(high);
        bool settled = Hold.HeldFor > 0.2f;
        if (!high) Flicks(dt);
        if (settled && Pressed("grap_drop")) { Hold.Release(); return; }
        if (Hold.Pressed != Against.None) { Leant(dt, settled); return; }
        switch (high ? BodyPart.Torso : Hold.Part)
        {
            case BodyPart.Torso:
                if (!high && settled && Pressed("grap_suplex")) Start(Hold.Behind ? HoldMove.BellyToBack : HoldMove.Suplex, "grap_suplex", 25f);
                else if (high && Pressed("grap_suplex")) Start(HoldMove.Powerbomb, "grap_suplex", 22f);
                else if (!high && settled && !Hold.Pinning && Liftable && Pressed("grap_lift")) Start(HoldMove.Overhead, null, 20f);
                else if (!high && settled && !Hold.Behind && Pressed("grap_shoulder")) Start(HoldMove.Spinebuster, "grap_shoulder", 18f);
                else if (Pressed("grap_throw")) { Hold.Throw(way); Host.Recover(0.35f); }
                else if (Pressed("grap_slam")) { if (high) Slam(26f, 1.1f); else Slam(16f, 0.6f); }
                break;
            case BodyPart.Head when settled:
                if (Pressed("grap_throw")) Headbutt();
                else if (Pressed("grap_slam")) Start(HoldMove.Snapdown, "grap_slam", 14f);
                else if (Pressed("grap_suplex")) Start(HoldMove.Takeover, "grap_suplex", 18f);
                else if (Pressed("grap_lift") && Host.Motor.TryDodgeStep(Self.Facing, 3.5f, 0.4f)) Start(HoldMove.Ram, null, 15f);
                else if (Hold.CanSmash && Pressed("grap_shoulder") && Self.Spend(16f)) Hold.Smash();
                break;
            case BodyPart.Wrists:
                if (Pressed("grap_throw")) { Hold.Throw(way); Host.Recover(0.35f); }
                else if (settled && (Pressed("grap_slam") || Pressed("grap_guard_pin"))) Start(HoldMove.ArmDrag, null, 10f);      // guard held on goes on into the shield
                else if (settled && Hold.Victim.Armed && Pressed("grap_shoulder")) { TakeWeapon(Hold.Victim); Hold.Jolt(1f); }
                break;
            case BodyPart.Ankles when settled:
                if (Liftable && Pressed("grap_throw")) Start(HoldMove.Swing, null, 22f);
                break;
        }
    }

    private void Start(HoldMove move, string button, float stamina)
    {
        if (!Self.Spend(stamina)) return;
        _takedown = button;
        Hold.Begin(move);
    }

    private void Headbutt()
    {
        if (!Ready("headbutt") || !Self.Spend(8f)) return;
        Cool("headbutt", 0.55f);
        Performed?.Invoke("headbutt", 0.5f);
        Hold.Jolt(1f);
        Blow(9f, BodyZone.Head);
    }

    // They lose it, and it is the Grappler's
    private void TakeWeapon(Combatant foe) { Host.TakeWeapon(foe); Disarmed?.Invoke(foe); }

    private void Blow(float damage, BodyZone on = BodyZone.Torso)
    {
        var victim = Hold.Victim;
        var result = victim.Take(new HitInfo { Source = Self, Direction = Self.Facing, Damage = Mathf.Round(damage * Self.Stats.ThrowPower), Unblockable = true, On = [on] });
        Struck?.Invoke(victim, damage);
        Striker.Familiarity?.Earn(ParkourWeapons.WeaponFamiliarity.Unarmed, 6f, result == HitResult.Hit);
    }
    public event Action<Combatant, float> Struck;       // with someone held, so not by the Striker

    private void OnTop(float dt)
    {
        _blow = Mathf.Max(0f, _blow - dt);
        Hold.Pinning = Held("grap_guard_pin") && Self.Stamina > 5f;
        if (_blowIn > 0f)
        {
            if ((_blowIn -= dt) > 0f) return;
            float damage = Hold.Ground switch { GroundPosition.FullMount => 10f, GroundPosition.BackControl => 8f, GroundPosition.SideControl => 6f, _ => 5f };
            // A light one keeps them busy. A big one leaves a gap to buck through
            Hold.Jolt(_heavy ? -0.7f : 0.15f);
            Blow(_heavy ? damage * 2.2f : damage);
            return;
        }
        if (!Hold.Settled || _blow > 0f) return;
        if (Pressed("grap_drop")) { Hold.StandUp(); Host.Recover(0.3f); }
        else if (Pressed("grap_shoulder")) { if (Self.Spend(10f)) Hold.PullUp(); }
        else if (Hold.CanAdvance && Pressed("grap_suplex")) { if (Self.Spend(8f)) Hold.Advance(); }
        else if (Hold.CanTakeBack && Pressed("grap_lift")) { if (Self.Spend(12f)) Hold.TakeBack(); }
        else if (Pressed("grap_throw")) Swing(false);
        else if (Pressed("grap_slam")) Swing(true);
    }

    private void Swing(bool heavy)
    {
        if (!Self.Spend(heavy ? 12f : 4f)) return;
        (_heavy, _blowIn, _blow, _leftHand) = (heavy, heavy ? 0.35f : 0.14f, heavy ? 0.8f : 0.34f, !_leftHand);
        Performed?.Invoke(heavy ? "ground_elbow" : _leftHand ? "ground_punch_left" : "ground_punch_right", _blow);
    }
}
