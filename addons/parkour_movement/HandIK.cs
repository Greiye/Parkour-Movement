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
        public float Reach;     // how far the shoulder may give, in metres, to get a target the arm is too short for
        public Vector3 Shift;   // moves the animated pose by this much, world space, on top of any target
        public Vector3 Joint;   // the way the elbow or knee points, world space. Zero keeps the animation's
        public Quaternion? Tilt;    // turns the hand or foot by this, world space, e.g. onto a slope
    }

    public Hand Left, Right;

    // For legs: the joint in the middle only ever points to the front of the thigh, and folds no further than a knee does
    public bool Knees { get; set; }
    public float MaxFold { get; set; } = 135f;      // degrees from straight

    // For legs: an animated ankle is kept at least this high above the model's own floor, metres. 0 leaves it alone
    public float Floor { get; set; }

    // Bone name endings, matching Mixamo rigs by default: upper arm, forearm, hand
    public string[] LeftBones = { "LeftArm", "LeftForeArm", "LeftHand" };
    public string[] RightBones = { "RightArm", "RightForeArm", "RightHand" };

    // Where the hands or feet were before being moved, in the skeleton's own space, when it was last worked out
    public Vector3 LeftWas { get; private set; }
    public Vector3 RightWas { get; private set; }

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
        if (_left[2] >= 0) LeftWas = GetSkeleton().GetBoneGlobalPose(_left[2]).Origin;
        if (_right[2] >= 0) RightWas = GetSkeleton().GetBoneGlobalPose(_right[2]).Origin;
        Solve(_left, Left);
        Solve(_right, Right);
    }

    private void Solve(int[] bones, Hand hand)
    {
        if (Array.IndexOf(bones, -1) >= 0) return;
        var sk = GetSkeleton();
        float sunk = Floor > 0f && sk.GlobalBasis.Y.Normalized().Y > 0.97f ? Floor / sk.GlobalBasis.Scale.Y - sk.GetBoneGlobalPose(bones[2]).Origin.Y : 0f;
        if (sunk > 0f) hand.Shift += sk.GlobalBasis.Y * sunk * (1f - Mathf.Min(hand.Weight, 1f));
        if (hand.Weight <= 0.001f && hand.Shift == Vector3.Zero && hand.Tilt == null) return;
        Transform3D upper = sk.GetBoneGlobalPose(bones[0]), lower = sk.GetBoneGlobalPose(bones[1]), wrist = sk.GetBoneGlobalPose(bones[2]);
        Vector3 a = upper.Origin, b = lower.Origin, c = wrist.Origin;
        Vector3 target = c.Lerp(sk.GlobalTransform.AffineInverse() * hand.Target, Mathf.Min(hand.Weight, 1f)) + sk.GlobalTransform.AffineInverse().Basis * hand.Shift;

        float ab = a.DistanceTo(b), bc = b.DistanceTo(c);
        Vector3 to = target - a;
        if (to.LengthSquared() < 1e-6f) return;
        float over = to.Length() - (ab + bc) * 0.98f;
        if (over > 0f && hand.Reach > 0f)
        {
            Vector3 give = to.Normalized() * Mathf.Min(over, hand.Reach / sk.GlobalBasis.Scale.X) * Mathf.Min(hand.Weight, 1f);
            (a, b, c, to) = (a + give, b + give, c + give, to - give);
            upper.Origin = a;
        }
        float least = Knees ? Mathf.Sqrt(ab * ab + bc * bc + 2f * ab * bc * Mathf.Cos(Mathf.DegToRad(MaxFold))) : Mathf.Abs(ab - bc) * 1.01f;
        float dist = Mathf.Clamp(to.Length(), least, (ab + bc) * 0.999f);
        Vector3 dir = to.Normalized();
        Vector3 bend = (b - a) - dir * (b - a).Dot(dir);
        if (bend.LengthSquared() < 1e-8f) bend = dir.Cross(Vector3.Right).Cross(dir);
        bend = bend.Normalized();
        if (hand.Joint != Vector3.Zero)
        {
            Vector3 way = sk.GlobalTransform.AffineInverse().Basis * hand.Joint;
            way -= dir * way.Dot(dir);
            if (way.LengthSquared() > 1e-4f) bend = bend.Lerp(way.Normalized(), Mathf.Min(hand.Weight, 1f)).Normalized();
        }
        else if (Knees)
        {
            // A nearly straight leg may lean either way by a hair, which the solver would turn into a knee bent backward
            // The thigh's own front, not the body's: lying down or rolling over, those are different ways
            Vector3 front = Square(upper.Basis.Orthonormalized() * sk.GetBoneGlobalRest(bones[0]).Basis.Orthonormalized().Inverse() * Vector3.Back, dir);
            float ahead = bend.Dot(front);
            if (ahead < 0.35f) bend = (bend + front * (0.7f - ahead)).Normalized();
        }

        float along = (ab * ab - bc * bc + dist * dist) / (2f * dist);
        Vector3 elbow = a + dir * along + bend * Mathf.Sqrt(Mathf.Max(ab * ab - along * along, 0f));
        Vector3 end = a + dir * dist;
        Quaternion swing = Arc(b - a, elbow - a);
        if (Knees)
        {
            // A knee is a hinge: to point somewhere else the whole thigh turns, and the shin with it
            Vector3 front = upper.Basis.Orthonormalized() * sk.GetBoneGlobalRest(bones[0]).Basis.Orthonormalized().Inverse() * Vector3.Back;
            float turn = HingeTurn(swing * front, elbow - a, end - elbow) - HingeTurn(front, b - a, c - b);
            swing = new Quaternion((elbow - a).Normalized(), Mathf.Wrap(turn, -Mathf.Pi, Mathf.Pi)) * swing;
            lower.Basis = new Basis(swing) * lower.Basis;
            c = b + swing * (c - b);
        }
        upper.Basis = new Basis(swing) * upper.Basis;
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
        if (hand.Tilt is { } tilt)
        {
            Quaternion world = sk.GlobalBasis.GetRotationQuaternion();
            wrist.Basis = new Basis(world.Inverse() * tilt * world) * wrist.Basis;
        }
        sk.SetBoneGlobalPose(bones[0], upper);
        sk.SetBoneGlobalPose(bones[1], lower);
        sk.SetBoneGlobalPose(bones[2], wrist);
    }

    // How far the thigh is from facing the way its knee bends, less so the straighter the leg, where there is no telling
    private static float HingeTurn(Vector3 front, Vector3 thigh, Vector3 shin)
    {
        Vector3 along = thigh.Normalized(), way = -(shin - along * shin.Dot(along));
        front -= along * front.Dot(along);
        if (way.LengthSquared() < 1e-8f || front.LengthSquared() < 1e-6f) return 0f;
        return front.SignedAngleTo(way, along) * Mathf.SmoothStep(0.03f, 0.25f, thigh.AngleTo(shin));
    }

    // A hand laid flat: fingers this way, the palm facing that way
    public static Hand Palm(Vector3 at, float weight, Vector3 fingers, Vector3 facing, bool right)
        => new() { Target = at, Weight = weight, Aim = fingers, Up = right ? fingers.Cross(facing) : facing.Cross(fingers), AimWeight = weight };

    // The thumb side of a hand lying along this direction in the rest pose, for a rig facing +Z with its arms down
    public static Vector3 Thumb(Vector3 along) => Square(Vector3.Back, along);

    private static Vector3 Square(Vector3 v, Vector3 to)
    {
        v -= to * v.Dot(to);
        return v.LengthSquared() > 1e-4f ? v.Normalized() : to.Cross(Vector3.Right).Normalized();
    }

    private static Quaternion Arc(Vector3 from, Vector3 to) => new(from.Normalized(), to.Normalized());
}
