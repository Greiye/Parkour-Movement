using System;
using Godot;

namespace ParkourMovement;

// Moves a humanoid's hands to world positions on top of whatever animation is playing.
// Add it as a child of the Skeleton3D (after creation, set targets and weights each frame).
// Elbows keep the bend direction of the animation, so no pole targets are needed.
public partial class HandIK : SkeletonModifier3D
{
    public struct Hand
    {
        public Vector3 Target;  // wrist position, world space
        public float Weight;    // 0 = animation only, 1 = fully on target
        public Vector3 Aim;     // where the hand points, world space, and which way its thumb is up
        public Vector3 Up;
        public float AimWeight; // 0 = the hand just follows the forearm
    }

    public Hand Left, Right;

    // Bone name endings, matching Mixamo rigs by default: upper arm, forearm, hand
    public string[] LeftBones = { "LeftArm", "LeftForeArm", "LeftHand" };
    public string[] RightBones = { "RightArm", "RightForeArm", "RightHand" };

    private int[] _left, _right;

    public override void _Ready()
    {
        _left = Find(LeftBones);
        _right = Find(RightBones);
    }

    private int[] Find(string[] names)
    {
        var skeleton = GetSkeleton();
        return Array.ConvertAll(names, name =>
        {
            for (int i = 0; i < skeleton.GetBoneCount(); i++)
                if (skeleton.GetBoneName(i).EndsWith(name)) return i;
            GD.PushWarning($"HandIK: no bone ending in {name}");
            return -1;
        });
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        Solve(_left, Left);
        Solve(_right, Right);
    }

    private void Solve(int[] bones, Hand hand)
    {
        if (hand.Weight <= 0.001f || Array.IndexOf(bones, -1) >= 0) return;
        var sk = GetSkeleton();
        Transform3D upper = sk.GetBoneGlobalPose(bones[0]), lower = sk.GetBoneGlobalPose(bones[1]), wrist = sk.GetBoneGlobalPose(bones[2]);
        Vector3 a = upper.Origin, b = lower.Origin, c = wrist.Origin;
        Vector3 target = c.Lerp(sk.GlobalTransform.AffineInverse() * hand.Target, Mathf.Min(hand.Weight, 1f));

        float ab = a.DistanceTo(b), bc = b.DistanceTo(c);
        Vector3 to = target - a;
        if (to.LengthSquared() < 1e-6f) return;
        float dist = Mathf.Clamp(to.Length(), Mathf.Abs(ab - bc) * 1.01f, (ab + bc) * 0.999f);
        Vector3 dir = to.Normalized();
        Vector3 bend = (b - a) - dir * (b - a).Dot(dir);
        if (bend.LengthSquared() < 1e-8f) bend = dir.Cross(Vector3.Right).Cross(dir);
        bend = bend.Normalized();

        float along = (ab * ab - bc * bc + dist * dist) / (2f * dist);
        Vector3 elbow = a + dir * along + bend * Mathf.Sqrt(Mathf.Max(ab * ab - along * along, 0f));
        Vector3 end = a + dir * dist;
        upper.Basis = new Basis(Arc(b - a, elbow - a)) * upper.Basis;
        lower = new Transform3D(new Basis(Arc(c - b, end - elbow)) * lower.Basis, elbow);
        wrist.Origin = end;
        if (hand.AimWeight > 0f)
        {
            Transform3D rest = sk.GetBoneGlobalRest(bones[2]);
            Vector3 axis = (rest.Origin - sk.GetBoneGlobalRest(bones[1]).Origin).Normalized();
            Basis world = sk.GlobalBasis.Orthonormalized().Transposed();
            Vector3 aim = (world * hand.Aim).Normalized(), up = Square(world * hand.Up, aim);
            Basis turn = new Basis(aim.Cross(up), up, -aim) * new Basis(axis.Cross(Thumb(axis)), Thumb(axis), -axis).Transposed();
            Quaternion wanted = (turn * rest.Basis.Orthonormalized()).GetRotationQuaternion();
            wrist.Basis = new Basis(wrist.Basis.GetRotationQuaternion().Slerp(wanted, Mathf.Min(hand.AimWeight, 1f)));
        }
        sk.SetBoneGlobalPose(bones[0], upper);
        sk.SetBoneGlobalPose(bones[1], lower);
        sk.SetBoneGlobalPose(bones[2], wrist);
    }

    // The thumb side of a hand lying along this direction in the rest pose, for a rig facing +Z with its arms down
    public static Vector3 Thumb(Vector3 along) => Square(Vector3.Back, along);

    private static Vector3 Square(Vector3 v, Vector3 to)
    {
        v -= to * v.Dot(to);
        return v.LengthSquared() > 1e-4f ? v.Normalized() : to.Cross(Vector3.Right).Normalized();
    }

    private static Quaternion Arc(Vector3 from, Vector3 to) => new(from.Normalized(), to.Normalized());
}
