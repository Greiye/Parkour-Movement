using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Poses the arms for strikes, guarding and holding, over whatever the body is doing. Stands in for attack animations.
// Add it to the tree after ParkourWeapons: both write to the same HandIK, and this one should have the last word.
public partial class StrikeArms : Node
{
    public ClassController Classes { get; set; }
    public HandIK Ik { get; set; }
    public Skeleton3D Skeleton { get; set; }
    public SlipBody Slip { get; set; }          // optional: the shoulders have moved with it

    private readonly int[] _shoulder = new int[2];
    private float _arm, _guard, _hold, _high;

    public override void _Ready() => ProcessPriority = 1;

    // The skeleton's size is only settled once the host has run
    private void Attach()
    {
        int Bone(string ending) { for (int i = 0; i < Skeleton.GetBoneCount(); i++) if (Skeleton.GetBoneName(i).EndsWith(ending)) return i; return 0; }
        (_shoulder[0], _shoulder[1]) = (Bone("LeftArm"), Bone("RightArm"));
        Vector3 At(string bone) => Skeleton.GetBoneGlobalRest(Bone(bone)).Origin;
        void Measure() => _arm = (At("RightArm").DistanceTo(At("RightForeArm")) + At("RightForeArm").DistanceTo(At("RightHand"))) * Skeleton.GlobalBasis.Scale.X;
        Measure();
        Skeleton.RestUpdated += Measure;        // another body has arms of its own length
    }

    private Vector3 Shoulder(int side) => Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_shoulder[side]).Origin + (Slip?.Shoulder(side) ?? Vector3.Zero);

    public override void _Process(double delta)
    {
        if (Classes.Weapons is { IsRaised: true }) return;
        if (_arm == 0f) Attach();
        float dt = (float)delta;
        var self = Classes.Self;
        if (Classes.Shover is { IsShoving: true } shover) { Shoving(shover); return; }
        if (Classes.Kit == null) return;
        Combatant victim = null;
        for (int i = 0; i < Combatant.All.Count; i++) if (Combatant.All[i].HeldBy == self) victim = Combatant.All[i];
        bool high = Classes.Kit is { Hold.Move: HoldMove.Overhead };
        _guard = Mathf.MoveToward(_guard, self.Guarding ? 1f : 0f, dt * 10f);
        _hold = Mathf.MoveToward(_hold, victim != null ? 1f : 0f, dt * 10f);
        _high = Mathf.MoveToward(_high, high ? 1f : 0f, dt * 3f);
        var hold = Classes.Kit?.Hold;
        if (Classes.Striker.Current is { Boxing: true } punch) { BoxingArm(punch); return; }   // clip does the body, IK makes the arm read
        if (Classes.Striker.Current is { Clip: not null } own) { Guide(own); return; }      // a kick, or anything else with its own animation
        if (Classes.HostCoil.Progress > 0f) { CoilArm(); return; }                          // hook/uppercut tell while the roll is drawn
        if (Classes.Kit.As<GrapplerKit>()?.Pair is { } pair) { OnHeads(0, pair.Left); OnHeads(1, pair.Right); return; }
        bool posed = PoseArms(dt);
        if (PoseSticks(dt)) return;
        if (!Classes.KitHasButtons || Classes.Motor.IsRolling || hold is { Ground: not GroundPosition.None } or { Locked: not null } || (hold != null && hold.ClipOf(hold.Move) != null) || hold?.Move is HoldMove.Suplex or HoldMove.BellyToBack) return;

        Vector3 ahead = hold?.Toward ?? self.Facing, right = ahead.Cross(Vector3.Up);
        for (int side = 0; side < 2; side++)
        {
            Vector3 outward = right * (side == 0 ? -1f : 1f), from = Shoulder(side);
            if (_hold > 0f)
            {
                if (side == 1 && hold is { FreeHand: > 0f }) continue;      // busy punching
                Vector3 round = from + ahead * _arm * 0.75f - Vector3.Up * 0.05f, up = from + (Vector3.Up * 0.93f + outward * 0.2f + ahead * 0.05f) * _arm;
                if (hold is { Victim: not null, Part: not BodyPart.Torso })
                {
                    Vector3 body = self.Body.GlobalPosition;
                    round = hold.Clinching ? body + ahead * 0.44f + outward * 0.15f + Vector3.Up * 1.4f : hold.Part switch
                    {
                        BodyPart.Head => body + ahead * 0.42f + outward * 0.1f + Vector3.Up * 1.05f,
                        BodyPart.Wrists => body + ahead * 0.5f + outward * 0.2f + Vector3.Up * 1.1f,
                        _ => body + ahead * 0.52f + outward * 0.13f + Vector3.Up * 0.85f,
                    };
                }
                // A boxer's clinch: chest to chest, with an arm round each side of their back
                if (hold is { Clinching: true, Part: BodyPart.Torso, Victim: { } tied }) round = tied.Body.GlobalPosition + ahead * 0.08f + outward * 0.2f + Vector3.Up * 1.32f;
                if (hold is { Move: HoldMove.Front, Victim: { } held }) round += ahead * hold.Stretch + held.Lean * 0.3f;     // after them as they swing
                if (hold?.Grip is { } collar) round = collar + outward * 0.1f;
                Set(side, round.Lerp(up, Mathf.SmoothStep(0f, 1f, _high)), _hold);
            }
            else if (_guard > 0f && Classes.Kit.Prop != KitProp.Shield) Set(side, GuardHand(side, from, ahead, right), _guard);
        }
        if (posed || Classes.Striker.Current is not { Whole: false } strike) return;

        // Drawn back, out to full reach as it lands, then home again
        float time = Classes.Striker.Progress * (strike.WindUp + strike.Recover);
        float swing = strike.WindUp > 0f ? Mathf.Clamp(time / strike.WindUp, 0f, 1f) : 1f, back = Mathf.Clamp((time - strike.WindUp) / Mathf.Max(strike.Recover, 0.01f), 0f, 1f);
        float weight = Mathf.SmoothStep(0f, 0.35f, swing) * (1f - Mathf.SmoothStep(0.45f, 1f, back));
        if (strike.Arc >= 6.2f)
        {
            for (int side = 0; side < 2; side++) Set(side, Shoulder(side) + (right * (side == 0 ? -1f : 1f) + ahead * 0.35f).Normalized() * _arm * 0.95f, weight);
            return;
        }
        float s = swing * swing;
        if (strike.Both)
        {
            // Palms together at the chest, then straight out through whoever is there
            for (int side = 0; side < 2; side++) Push(side, Shoulder(side) + (ahead * Mathf.Lerp(0.3f, 0.95f, s) - Vector3.Up * 0.15f) * _arm - right * (side == 0 ? -0.05f : 0.05f), ahead, weight);
            return;
        }
        int hand = strike.Left ? 0 : 1;
        float across = hand == 0 ? -1f : 1f;
        // A slow wind-up comes down from overhead, a quick one straight across
        Vector3 start = strike.Written > 0.19f ? Vector3.Up * 0.8f - ahead * 0.1f : right * across * 0.5f + ahead * 0.2f;
        Vector3 end = ahead * 0.93f - Vector3.Up * 0.12f;
        if (Classes.BlowPoint(strike) is { } mark) end = ((mark - Shoulder(hand)) / _arm).LimitLength(0.95f);       // at the part it is meant for
        Vector3 way = start.Lerp(end, s);
        if (strike.Blade || strike.Across)
        {
            // A cut carries on across the body once it has landed
            way = (way - right * across * 0.7f * Mathf.SmoothStep(0f, 0.6f, back)).LimitLength(0.95f);
            Vector3 edge = (ahead + right * across * Mathf.Lerp(0.9f, -0.6f, Mathf.Max(s * 0.5f, back))).Normalized();
            Set(hand, new HandIK.Hand { Target = Shoulder(hand) + way * _arm, Weight = weight, Aim = edge, Up = Vector3.Up, AimWeight = weight });
            return;
        }
        Set(hand, Shoulder(hand) + way * _arm, weight);
    }

    // Guard hands at the guarded height; lead hand a touch forward and
    // low, rear hand at the chin — mirrored in southpaw.
    private Vector3 GuardHand(int side, Vector3 from, Vector3 ahead, Vector3 right)
    {
        float up = Classes.HostGuard switch { GuardHeight.High => 0.30f, GuardHeight.Low => -0.38f, _ => 0.05f };
        bool lead = (side == 0) != Classes.HostSouthpaw;
        Vector3 outward = right * (side == 0 ? -1f : 1f);
        return from + (ahead * (lead ? 0.55f : 0.42f) + Vector3.Up * (up + (lead ? -0.06f : 0.08f))) * _arm - outward * 0.08f;
    }

    private (Vector3 Ahead, Vector3 Right) Frame()
    {
        Vector3 ahead = Classes.Self.Facing;
        return (ahead, ahead.Cross(Vector3.Up).Normalized());
    }

    // The punching arm, IK-driven over the clip: coiled start, full
    // extension as it lands, home through recovery. Hooks arc across,
    // uppercuts dip then rise, straights go straight. The other hand
    // stays home guarding the chin.
    private void BoxingArm(Strike strike)
    {
        var (ahead, right) = Frame();
        int hand = strike.Left ? 0 : 1;
        float time = Classes.Striker.Progress * (strike.WindUp + strike.Recover);
        float swing = strike.WindUp > 0f ? Mathf.Clamp(time / strike.WindUp, 0f, 1f) : 1f;
        float back = Mathf.Clamp((time - strike.WindUp) / Mathf.Max(strike.Recover, 0.01f), 0f, 1f);
        float extend = Mathf.SmoothStep(0f, 1f, swing) * (1f - Mathf.SmoothStep(0.25f, 1f, back));
        bool hook = strike.Clip?.Contains("hook") == true, upper = strike.Clip?.Contains("uppercut") == true;
        var (coilBack, coilDown, coilOut, _) = CoilRules.Offset(
            hook ? PunchKind.Hook : upper ? PunchKind.Uppercut : PunchKind.Jab, 1f);
        Vector3 outward = right * (hand == 0 ? -1f : 1f);
        Vector3 home = GuardHand(hand, Shoulder(hand), ahead, right);
        Vector3 coiled = home + (-ahead * coilBack - Vector3.Up * coilDown + outward * coilOut) * _arm;
        float height = strike.BodyShot ? -0.28f : 0.10f;
        Vector3 landed = Shoulder(hand) + (ahead * 0.95f + Vector3.Up * height) * _arm;
        if (Classes.BlowPoint(strike) is { } mark && Classes.Target != null)
            landed = Shoulder(hand) + (mark - Shoulder(hand)).LimitLength(_arm * 0.97f);
        Vector3 at = coiled.Lerp(landed, extend);
        if (hook) at += outward * Mathf.Sin(extend * Mathf.Pi) * 0.22f * _arm;                    // round the guard
        if (upper) at += Vector3.Up * Mathf.Sin(extend * Mathf.Pi * 0.5f) * 0.18f * _arm;        // rises through it
        Set(hand, at, 1f);
        Set(1 - hand, GuardHand(1 - hand, Shoulder(1 - hand), ahead, right), 0.9f);
    }

    // The tell: while the hook/uppercut roll is drawn, the punching arm
    // coils back/down/out with roll progress; other hand guards.
    private void CoilArm()
    {
        var (kind, left, progress) = Classes.HostCoil;
        var (ahead, right) = Frame();
        int hand = left ? 0 : 1;
        var (back, down, outwardShare, _) = CoilRules.Offset(kind, progress);
        Vector3 outward = right * (hand == 0 ? -1f : 1f);
        Vector3 home = GuardHand(hand, Shoulder(hand), ahead, right);
        Set(hand, home + (-ahead * back - Vector3.Up * down + outward * outwardShare) * _arm, 1f);
        Set(1 - hand, GuardHand(1 - hand, Shoulder(1 - hand), ahead, right), 0.9f);
    }

    // A captured punch goes where it was filmed. For one called at a part, the hand is led there as it lands
    private void Guide(Strike strike)
    {
        if (strike is not { Aimed: true, Lands: > 0f } || Classes.Called == null || Classes.BlowPoint(strike) is not { } mark) return;
        float time = Classes.Striker.Progress * (strike.WindUp + strike.Recover);
        int hand = strike.Left ? 0 : 1;
        Vector3 from = Shoulder(hand);
        Set(hand, from + (mark - from).LimitLength(_arm * 0.95f), Mathf.SmoothStep(strike.WindUp * 0.4f, strike.WindUp * 0.95f, time) * (1f - Mathf.SmoothStep(strike.WindUp + strike.Recover * 0.15f, strike.WindUp + strike.Recover * 0.7f, time)));
    }

    private float _posing;
    private KitPose _pose;

    // Drawing a bow, casting, playing. In a parkour move only the right arm, since the left may be holding on. True while it has the arms.
    private bool PoseArms(float dt)
    {
        bool able = Classes.TriggersLive || Classes.KitHasButtons;
        KitPose want = able ? Classes.Kit.Pose : default;
        if (want.Kind == KitPoseKind.None && Classes.FacesView && Classes.Kit.ReadyHands is { } hands && !Classes.Self.Guarding && Classes.Self.Body.IsOnFloor() && (Classes.Self.Body.Velocity with { Y = 0f }).Length() > 0.3f)
            want = new(KitPoseKind.Guard, hands);
        if (want.Kind != KitPoseKind.None) _pose = want;
        _posing = Mathf.MoveToward(_posing, want.Kind != KitPoseKind.None && Classes.Striker.Current == null ? 1f : 0f, dt * 9f);
        if (_posing <= 0f) return false;

        Vector3 look = Classes.AimPoint(Classes.Chest) - Classes.Chest, ahead = look.LengthSquared() > 0.1f ? look.Normalized() : Classes.Self.Facing;
        if (Classes.Motor.IsWallRunning || Classes.Motor.IsOnLedge || Classes.Motor.IsHolding) ahead = ahead.Lerp(Classes.Self.Facing, 0.2f).Normalized();
        Vector3 right = ahead.Cross(Vector3.Up).Normalized();
        bool both = Classes.KitHasButtons || Classes.Motor.IsSliding || Classes.Motor.IsWallRunning;
        float a = _pose.Amount;
        switch (_pose.Kind)
        {
            case KitPoseKind.Bow:
                // The bow is in the right hand here, as every weapon is, and the left draws
                Set(1, Shoulder(1) + (ahead * 0.96f - right * 0.12f) * _arm, _posing);
                if (both) Set(0, (Shoulder(1) + ahead * 0.8f * _arm).Lerp(Shoulder(0) + (ahead * 0.12f + Vector3.Up * 0.12f - right * 0.2f) * _arm, a), _posing);
                break;
            case KitPoseKind.CastBoth when both:
                for (int side = 0; side < 2; side++) Push(side, Shoulder(side) + (ahead * Mathf.Lerp(0.35f, 0.9f, a) + Vector3.Up * 0.05f) * _arm, ahead, _posing);
                break;
            case KitPoseKind.Guard:
                for (int side = both ? 0 : 1; side < 2; side++)
                    Set(side, Classes.Kit is BoxerKit
                        ? GuardHand(side, Shoulder(side), ahead, right)
                        : Shoulder(side) + (ahead * 0.5f + Vector3.Up * Mathf.Lerp(-0.45f, 0.28f, a) - right * (side == 0 ? -0.25f : 0.25f)) * _arm, _posing);
                break;
            case KitPoseKind.Shield:
                // In front of the chest, or of the knees when the amount is 0
                Set(0, Shoulder(0) + (Classes.Self.Facing * 0.66f + Vector3.Up * Mathf.Lerp(-0.62f, 0.04f, a) + right * 0.3f) * _arm, _posing);
                return false;       // a bash goes out from there
            case KitPoseKind.Play:
                float strum = Mathf.Sin(Time.GetTicksMsec() * 0.018f) * 0.1f * a;
                Set(1, Shoulder(1) + (ahead * 0.42f - Vector3.Up * (0.45f + strum) - right * 0.35f) * _arm, _posing);
                if (both) Set(0, Shoulder(0) + (ahead * 0.55f - Vector3.Up * 0.1f - right * 0.45f) * _arm, _posing);
                break;
            default:
                Set(1, Shoulder(1) + (ahead * Mathf.Lerp(0.4f, 0.95f, a) + Vector3.Up * 0.05f) * _arm, _posing);
                break;
        }
        return true;
    }

    // Both palms on the chest of whoever is run into
    private void Shoving(Shover shover)
    {
        if (!IsInstanceValid(shover.Target)) return;
        float t = shover.Progress, weight = Mathf.SmoothStep(0f, 0.15f, t) * (1f - Mathf.SmoothStep(0.65f, 1f, t)), out_ = Mathf.SmoothStep(0.15f, 0.4f, t);
        Vector3 ahead = ((shover.Target.Body.GlobalPosition - Classes.Self.Body.GlobalPosition) with { Y = 0f }).Normalized(), right = ahead.Cross(Vector3.Up);
        for (int side = 0; side < 2; side++) Push(side, Shoulder(side) + (ahead * Mathf.Lerp(0.4f, 0.96f, out_) - Vector3.Up * 0.12f) * _arm - right * (side == 0 ? -0.04f : 0.04f), ahead, weight);
    }

    private void Push(int side, Vector3 at, Vector3 ahead, float weight)
    {
        var palm = HandIK.Palm(at, weight, (Vector3.Up - ahead * 0.2f).Normalized(), ahead, side == 1);
        palm.Joint = Vector3.Down + ahead.Cross(Vector3.Up) * (side == 0 ? -0.6f : 0.6f);
        Set(side, palm);
    }

    // A hand on top of someone's head, wherever their own animation has it. The fingers go over the crown, away from the holder
    private readonly (Combatant Who, Skeleton3D Rig, int Bone)[] _heads = new (Combatant, Skeleton3D, int)[2];
    private void OnHeads(int side, Combatant who)
    {
        if (_heads[side].Who != who)
        {
            _heads[side] = (who, null, -1);
            foreach (var node in who.Body.FindChildren("*", "Skeleton3D", true, false))
                if (node is Skeleton3D rig && rig.IsVisibleInTree())
                    for (int i = 0; i < rig.GetBoneCount(); i++) if (rig.GetBoneName(i).EndsWith("Head")) _heads[side] = (who, rig, i);
        }
        if (_heads[side] is not { Rig: { } body, Bone: >= 0 and var bone }) return;
        Transform3D head = body.GlobalTransform * body.GetBoneGlobalPose(bone);
        Vector3 crown = head.Origin + head.Basis.Y.Normalized() * HeadTop * who.Size, over = ((crown - Shoulder(side)) with { Y = 0f }).Normalized();
        Set(side, HandIK.Palm(crown - over * 0.09f + Vector3.Up * 0.04f, _hold, over, Vector3.Down, side == 1) with { Reach = 0.12f });
    }
    private const float HeadTop = 0.16f;       // metres from the neck's end of the skull to where the palm goes

    private void Set(int side, Vector3 target, float weight) => Set(side, new HandIK.Hand { Target = target, Weight = weight });

    private void Set(int side, HandIK.Hand pose) { if (side == 0) Ik.Left = pose; else Ik.Right = pose; }
}
