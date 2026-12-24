using Godot;

namespace ParkourClasses;

// With someone in hand: the locks and chokes, and the way from one position to a better one. A lock is on for as long as its button is held.
public partial class JiuJitsuKit
{
    private string _squeezing;      // the button that keeps the lock on
    private float _blowIn, _blow;   // until a punch on the ground lands, and until the next
    private bool _leftHand;

    // One lock for each place to be, whichever of them fits
    private static readonly Submission[] Locks = [Submission.KneeBar, Submission.ShoulderLock, Submission.ArmBar, Submission.RearChoke, Submission.StandingChoke, Submission.Guillotine, Submission.ArmTwist, Submission.HeelHook];
    private static readonly Submission[] Twists = [Submission.NeckTwist, Submission.StandingNeckTwist];

    private Submission Fitting(Submission[] among)
    {
        foreach (var one in among) if (one.Fits(Hold)) return one;
        return null;
    }

    private string WhyNoSubmission() => Hold.IsBusy ? "" : Fitting(Locks) is { } lockOn ? Hold.WhyNoLock(lockOn) : "Get behind them first";
    private string WhyNoNeckTwist() => Hold.IsBusy ? "" : Fitting(Twists) != null ? "" : Hold.Ground != GroundPosition.None ? "Full mount or back control first" : "Take them by the head first";

    private bool Submit(string action, Submission[] among)
    {
        if (Fitting(among) is not { } one || Hold.WhyNoLock(one) != "" || !Pressed(action)) return false;
        if (Hold.Lock(one)) _squeezing = action;
        return true;
    }

    private string Offer(Submission[] among) => Fitting(among) is { } one && Hold.WhyNoLock(one) == "" ? $"{one.Name} (hold)" : "";

    private string HoldingLabel(PadSlot slot)
    {
        if (Hold.Locked is { } on) return slot == SlotOf(_squeezing ?? "") ? $"{on.Name}: keep it on" : "";
        if (Hold.IsBusy) return "";
        bool ground = Hold.Ground != GroundPosition.None;
        return slot switch
        {
            PadSlot.RT => Offer(Locks),
            PadSlot.LB => Offer(Twists),
            PadSlot.B => ground ? "Stand up" : "Let go",
            PadSlot.LT => ground ? "Hold down (hold)" : "",
            PadSlot.RB when ground => Hold.CanAdvance ? Hold.Ground == GroundPosition.HalfGuard ? "Side control" : "Full mount" : "",
            PadSlot.RB => Hold.Behind || Hold.Part is BodyPart.Head or BodyPart.Ankles ? "" : "To their back",
            PadSlot.Y when ground => Hold.CanTakeBack ? "Take the back" : "",
            PadSlot.Y => Hold.Part == BodyPart.Head ? "Snapdown" : Hold.Part == BodyPart.Torso && Hold.Behind ? "Drag down" : "",
            PadSlot.X when ground => "Punch",
            PadSlot.X => Hold.Part switch { BodyPart.Torso when !Hold.Behind => "Hip throw", BodyPart.Head => "Headlock takeover", BodyPart.Ankles => "Half guard", _ => "" },
            _ => "",
        };
    }

    private void WhileHolding(float dt)
    {
        Host.StayInCombat();
        Self.Guarding = false;
        if (!Host.KitHasButtons) { Hold.Release(); return; } // knocked over, or off a ledge into some move
        if (Hold.Locked != null)
        {
            if (_squeezing == null || !Held(_squeezing)) Hold.Unlock();
            return;
        }
        if (Hold.IsBusy)
        {
            Hold.Follow = true;
            Host.Recover(0.3f);
            return;
        }
        if (Hold.Ground != GroundPosition.None) { OnTop(dt); return; }
        if (Hold.HeldFor <= 0.2f) return;
        if (Submit("bjj_submit", Locks) || Submit("bjj_neck", Twists)) return;
        if (Pressed("bjj_drop")) { Hold.Release(); return; }
        bool torso = Hold.Part == BodyPart.Torso, head = Hold.Part == BodyPart.Head;
        if ((head || (torso && !Hold.Behind)) && Pressed("bjj_throw")) HipThrow();
        else if (Hold.Part == BodyPart.Ankles && Pressed("bjj_throw")) IntoGuard();
        else if ((head || (torso && Hold.Behind)) && Pressed("bjj_down")) DragDown();
        else if (!Hold.Behind && (torso || Hold.Part == BodyPart.Wrists) && Pressed("bjj_back")) ToTheirBack();
    }

    private void OnTop(float dt)
    {
        _blow = Mathf.Max(0f, _blow - dt);
        Hold.Pinning = Held("bjj_guard") && Self.Stamina > 5f;
        if (_blowIn > 0f) { if ((_blowIn -= dt) <= 0f) Punched(); return; }
        if (!Hold.Settled || _blow > 0f) return;
        if (Submit("bjj_submit", Locks) || Submit("bjj_neck", Twists)) return;
        if (Pressed("bjj_drop")) { Hold.StandUp(); Host.Recover(0.3f); }
        else if (Hold.CanAdvance && Pressed("bjj_back")) { if (Self.Spend(8f)) Hold.Advance(); }
        else if (Hold.CanTakeBack && Pressed("bjj_down")) { if (Self.Spend(12f)) Hold.TakeBack(); }
        else if (Pressed("bjj_throw")) Punch();
    }

    private void Punch()
    {
        if (!Self.Spend(4f)) return;
        (_blowIn, _blow, _leftHand) = (0.14f, 0.36f, !_leftHand);
        Performed?.Invoke(_leftHand ? "ground_punch_left" : "ground_punch_right", _blow);
    }

    private void Punched()
    {
        var victim = Hold.Victim;
        float damage = Hold.Ground switch { GroundPosition.FullMount => 9f, GroundPosition.BackControl => 7f, _ => 5f };
        Hold.Jolt(0.15f);
        var result = victim.Take(new HitInfo { Source = Self, Direction = Self.Facing, Damage = Mathf.Round(damage * Self.Stats.ThrowPower), Unblockable = true, On = [BodyZone.Head] });
        Struck?.Invoke(victim, damage);
        Striker.Familiarity?.Earn(Fists, 6f, result == HitResult.Hit);
    }
}
