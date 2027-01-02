using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Closes the hands of a body that has fingers (one bone pair for all four, and one for the thumb). Without them it does nothing. Add it to the Skeleton3D.
public partial class Fists : SkeletonModifier3D
{
    public Func<float> Closed { get; init; } = () => 1f;

    // Degrees that the fingers fold at the knuckles and again in the middle, and where the thumb's two bones point: along the hand, out of the palm, across it
    private const float Knuckle = 85f, Middle = 90f;
    private static readonly Vector3 Thumb = new(0.9f, 0.6f, 0.2f), Tip = new(0.4f, -0.2f, 1f);

    private readonly System.Collections.Generic.List<(int Bone, Quaternion Open, Quaternion Shut)> _joints = new();

    public override void _Ready()
    {
        Read();
        GetSkeleton().RestUpdated += Read;      // another body has hands of its own
    }

    private void Read()
    {
        var sk = GetSkeleton();
        if (sk == null) return;
        _joints.Clear();
        int Bone(string ending) { for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(ending)) return i; return -1; }
        Quaternion Rest(int bone) => sk.GetBoneGlobalRest(bone).Basis.GetRotationQuaternion();
        foreach (string side in new[] { "Left", "Right" })
        {
            int hand = Bone(side + "Hand"), fingers = Bone(side + "HandMiddle1"), tips = Bone(side + "HandMiddle2"), thumb = Bone(side + "HandThumb1"), end = Bone(side + "HandThumb2");
            if (hand < 0 || fingers < 0 || tips < 0) continue;
            Vector3 along = (sk.GetBoneGlobalRest(fingers).Origin - sk.GetBoneGlobalRest(hand).Origin).Normalized(), up = HandIK.Thumb(along);
            Vector3 palm = side == "Right" ? up.Cross(along) : along.Cross(up), hinge = along.Cross(palm);
            void Turn(int bone, Quaternion parent, Quaternion turn) => _joints.Add((bone, sk.GetBoneRest(bone).Basis.GetRotationQuaternion(), (parent * Rest(sk.GetBoneParent(bone))).Inverse() * turn * Rest(bone)));
            Quaternion first = new(hinge, Mathf.DegToRad(Knuckle)), second = new(hinge, Mathf.DegToRad(Knuckle + Middle));
            Turn(fingers, Quaternion.Identity, first);
            Turn(tips, first, second);
            if (thumb < 0 || end < 0) continue;
            Vector3 was = (sk.GetBoneGlobalRest(end).Origin - sk.GetBoneGlobalRest(thumb).Origin).Normalized();
            Quaternion To(Vector3 way) => new(was, (along * way.X + palm * way.Y - up * way.Z).Normalized());
            Turn(thumb, Quaternion.Identity, To(Thumb));
            Turn(end, To(Thumb), To(Tip));
        }
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        float closed = Closed();
        if (closed <= 0.001f) return;
        foreach (var (bone, open, shut) in _joints) GetSkeleton().SetBonePoseRotation(bone, open.Slerp(shut, closed));
    }
}
