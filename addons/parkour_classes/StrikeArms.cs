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
    private float _arm, _guard, _hold;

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
        if (Classes.Kit == null || Classes.Weapons is { IsRaised: true }) return;
        if (_arm == 0f) Attach();
        float dt = (float)delta;
        var self = Classes.Self;
        bool holding = false;
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group)) holding |= node is Combatant c && c.HeldBy == self;
        _guard = Mathf.MoveToward(_guard, self.Guarding ? 1f : 0f, dt * 10f);
        _hold = Mathf.MoveToward(_hold, holding ? 1f : 0f, dt * 10f);
        if (!Classes.KitHasButtons || Classes.Motor.IsRolling) return;

        Vector3 ahead = self.Facing, right = ahead.Cross(Vector3.Up);
        for (int side = 0; side < 2; side++)
        {
            Vector3 outward = right * (side == 0 ? -1f : 1f), from = Shoulder(side);
            if (_hold > 0f) Set(side, from + ahead * _arm * 0.75f - Vector3.Up * 0.05f, _hold);
            else if (_guard > 0f) Set(side, from + ahead * _arm * 0.5f - outward * 0.1f + Vector3.Up * 0.02f, _guard);
        }
        if (Classes.Striker.Current is not { } strike) return;

        // Drawn back, out to full reach as it lands, then home again
        float time = Classes.Striker.Progress * (strike.WindUp + strike.Recover);
        float swing = strike.WindUp > 0f ? Mathf.Clamp(time / strike.WindUp, 0f, 1f) : 1f, back = Mathf.Clamp((time - strike.WindUp) / Mathf.Max(strike.Recover, 0.01f), 0f, 1f);
        float weight = Mathf.SmoothStep(0f, 0.35f, swing) * (1f - Mathf.SmoothStep(0.45f, 1f, back));
        if (strike.Arc >= 6.2f)
        {
            for (int side = 0; side < 2; side++) Set(side, Shoulder(side) + (right * (side == 0 ? -1f : 1f) + ahead * 0.35f).Normalized() * _arm * 0.95f, weight);
            return;
        }
        int hand = strike.Left ? 0 : 1;
        float s = swing * swing;
        // A slow wind-up comes down from overhead, a quick one straight across
        Vector3 start = strike.WindUp >= 0.2f ? Vector3.Up * 0.8f - ahead * 0.1f : (right * (hand == 0 ? -1f : 1f)) * 0.5f + ahead * 0.2f;
        Vector3 way = start.Lerp(ahead * 0.93f - Vector3.Up * 0.12f, s);
        Set(hand, Shoulder(hand) + way * _arm, weight);
    }

    private void Set(int side, Vector3 target, float weight)
    {
        var pose = new HandIK.Hand { Target = target, Weight = weight };
        if (side == 0) Ik.Left = pose; else Ik.Right = pose;
    }
}
