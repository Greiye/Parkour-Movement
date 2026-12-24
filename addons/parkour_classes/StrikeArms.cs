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

    private readonly int[] _shoulder = new int[2];
    private float _arm, _guard, _hold, _high;

    public override void _Ready() => ProcessPriority = 1;

    // The skeleton's size is only settled once the host has run
    private void Attach()
    {
        int Bone(string ending) { for (int i = 0; i < Skeleton.GetBoneCount(); i++) if (Skeleton.GetBoneName(i).EndsWith(ending)) return i; return 0; }
        (_shoulder[0], _shoulder[1]) = (Bone("LeftArm"), Bone("RightArm"));
        Vector3 At(string bone) => Skeleton.GetBoneGlobalRest(Bone(bone)).Origin;
        _arm = (At("RightArm").DistanceTo(At("RightForeArm")) + At("RightForeArm").DistanceTo(At("RightHand"))) * Skeleton.GlobalBasis.Scale.X;
    }

    private Vector3 Shoulder(int side) => Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_shoulder[side]).Origin;

    public override void _Process(double delta)
    {
        if (Classes.Weapons is { IsRaised: true }) return;
        if (_arm == 0f) Attach();
        float dt = (float)delta;
        var self = Classes.Self;
        if (Classes.Shover is { IsShoving: true } shover) { Shoving(shover); return; }
        if (Classes.Kit == null) return;
        Combatant victim = null;
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group)) if (node is Combatant c && c.HeldBy == self) victim = c;
        bool high = Classes.Kit is GrapplerKit { Hold.Move: HoldMove.Overhead };
        _guard = Mathf.MoveToward(_guard, self.Guarding ? 1f : 0f, dt * 10f);
        _hold = Mathf.MoveToward(_hold, victim != null ? 1f : 0f, dt * 10f);
        _high = Mathf.MoveToward(_high, high ? 1f : 0f, dt * 3f);
        var hold = (Classes.Kit as GrapplerKit)?.Hold;
        if (!Classes.KitHasButtons || Classes.Motor.IsRolling || hold is { Ground: not GroundPosition.None } || (hold != null && hold.ClipOf(hold.Move) != null) || hold?.Move is HoldMove.Suplex or HoldMove.BellyToBack) return;

        Vector3 ahead = hold?.Faces ?? self.Facing, right = ahead.Cross(Vector3.Up);
        for (int side = 0; side < 2; side++)
        {
            Vector3 outward = right * (side == 0 ? -1f : 1f), from = Shoulder(side);
            if (_hold > 0f)
            {
                Vector3 round = from + ahead * _arm * 0.75f - Vector3.Up * 0.05f, up = from + (Vector3.Up * 0.93f + outward * 0.2f + ahead * 0.05f) * _arm;
                if (hold is { Victim: not null, Part: not BodyPart.Torso })
                {
                    Vector3 body = self.Body.GlobalPosition;
                    round = hold.Part switch
                    {
                        BodyPart.Head => body + ahead * 0.42f + outward * 0.1f + Vector3.Up * 1.05f,
                        BodyPart.Wrists => body + ahead * 0.5f + outward * 0.2f + Vector3.Up * 1.1f,
                        _ => body + ahead * 0.52f + outward * 0.13f + Vector3.Up * 0.85f,
                    };
                }
                Set(side, round.Lerp(up, Mathf.SmoothStep(0f, 1f, _high)), _hold);
            }
            else if (_guard > 0f) Set(side, from + ahead * _arm * 0.5f - outward * 0.1f + Vector3.Up * 0.02f, _guard);
        }
        if (Classes.Striker.Current is not { Whole: false } strike) return;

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
        Vector3 start = strike.WindUp / strike.Pace > 0.19f ? Vector3.Up * 0.8f - ahead * 0.1f : right * across * 0.5f + ahead * 0.2f;
        Vector3 way = start.Lerp(ahead * 0.93f - Vector3.Up * 0.12f, s);
        if (strike.Blade)
        {
            // A cut carries on across the body once it has landed
            way = (way - right * across * 0.7f * Mathf.SmoothStep(0f, 0.6f, back)).LimitLength(0.95f);
            Vector3 edge = (ahead + right * across * Mathf.Lerp(0.9f, -0.6f, Mathf.Max(s * 0.5f, back))).Normalized();
            Set(hand, new HandIK.Hand { Target = Shoulder(hand) + way * _arm, Weight = weight, Aim = edge, Up = Vector3.Up, AimWeight = weight });
            return;
        }
        Set(hand, Shoulder(hand) + way * _arm, weight);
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

    private void Set(int side, Vector3 target, float weight) => Set(side, new HandIK.Hand { Target = target, Weight = weight });

    private void Set(int side, HandIK.Hand pose) { if (side == 0) Ik.Left = pose; else Ik.Right = pose; }
}
