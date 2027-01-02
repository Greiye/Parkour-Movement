using System;
using Godot;

namespace ParkourMovement;

// The climb up from a hang, and down into one. The clip knows nothing of the wall: its knees go into it, and its chest lies on its
// thighs. Here the chest stays up over the hands, the legs hang outside until the hips are over the edge, and one foot then the
// other is put on top. The motor takes the body along the same path at every ledge, so one set of keys does for all.
// Add it after what moves the legs, before the arms are put on the edge: the arms then reach from where the chest is.
public partial class ClimbPose : SkeletonModifier3D
{
    public ParkourMotor Motor { get; set; }
    public HandIK Legs { get; private set; }

    // Progress, then metres. Feet: the ankle out from the wall and up from the top, and how far the knee turns to the side.
    // Body: degrees the chest is raised, how far the hips are
    private static readonly (float T, Vector3 At)[] RightFoot =
    {
        (0.22f, new(0.39f, -1.04f, 0f)), (0.29f, new(0.39f, -0.88f, 0.2f)), (0.35f, new(0.38f, -0.80f, 0.4f)), (0.41f, new(0.36f, -0.68f, 0.6f)), (0.48f, new(0.33f, -0.38f, 0.9f)),
        (0.52f, new(0.30f, -0.10f, 1f)), (0.565f, new(0.22f, 0.15f, 0.9f)), (0.61f, new(0.03f, 0.25f, 0.7f)), (0.66f, new(-0.14f, 0.12f, 0.5f)), (0.70f, new(-0.16f, 0.11f, 0.3f)), (0.80f, new(-0.18f, 0.12f, 0.1f)), (0.92f, new(-0.26f, 0.16f, 0f)),
    };
    private static readonly (float T, Vector3 At)[] LeftFoot =
    {
        (0.22f, new(0.40f, -1.11f, 0f)), (0.35f, new(0.39f, -1.02f, 0.1f)), (0.48f, new(0.38f, -0.72f, 0.3f)), (0.54f, new(0.38f, -0.50f, 0.5f)), (0.60f, new(0.35f, -0.26f, 0.8f)),
        (0.64f, new(0.31f, -0.04f, 0.8f)), (0.68f, new(0.21f, 0.18f, 0.7f)), (0.73f, new(-0.02f, 0.29f, 0.5f)), (0.78f, new(-0.23f, 0.19f, 0.3f)), (0.83f, new(-0.29f, 0.18f, 0.1f)), (0.92f, new(-0.32f, 0.17f, 0f)),
    };
    private static readonly (float T, Vector3 At)[] Body =
    {
        (0.22f, new(0f, 0f, 0f)), (0.29f, new(8f, 0f, 0.01f)), (0.35f, new(24f, 0f, 0.02f)), (0.41f, new(33f, 0f, 0.02f)), (0.48f, new(31f, 0f, 0.03f)), (0.54f, new(24f, 0f, 0.04f)),
        (0.61f, new(15f, 0f, 0.08f)), (0.67f, new(8f, 0f, 0.13f)), (0.73f, new(2f, 0f, 0.12f)), (0.80f, new(0f, 0f, 0.04f)), (0.88f, new(0f, 0f, 0f)),
    };

    private readonly int[] _bones = new int[5];
    private static readonly string[] Names = { "Hips", "LeftUpLeg", "RightUpLeg", "LeftFoot", "RightFoot" };

    public static ClimbPose Add(Skeleton3D skeleton, ParkourMotor motor)
    {
        var pose = new ClimbPose { Motor = motor, Legs = StepFeet.LegIk() };
        skeleton.AddChild(pose);
        skeleton.AddChild(pose.Legs);
        return pose;
    }

    public override void _Ready()
    {
        var sk = GetSkeleton();
        for (int n = 0; n < Names.Length; n++) _bones[n] = Find(sk, Names[n]);
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        (Legs.Left, Legs.Right) = (default, default);
        if (!(Motor.IsLedgeClimbing || Motor.IsLowering) || Array.IndexOf(_bones, -1) >= 0) return;
        float t = Motor.IsLowering ? 1f - Motor.LedgeProgress : Motor.LedgeProgress;
        if (t <= Body[0].T || t >= RightFoot[^1].T) return;

        float weight = Mathf.SmoothStep(0.22f, 0.32f, t) * (1f - Mathf.SmoothStep(0.82f, 0.92f, t));

        var sk = GetSkeleton();
        Transform3D world = sk.GlobalTransform, hips = sk.GetBoneGlobalPose(_bones[0]);
        Basis inside = world.Basis.Inverse();
        Vector3 right = Vector3.Up.Cross(Motor.LedgeNormal).Normalized(), body = Sample(Body, t);
        // Going down, a raised chest would put the edge out of the arms' reach: it stays, a little lower
        if (Motor.IsLowering) body = new(0f, 0f, -0.03f * weight);
        Basis left = sk.GetBoneGlobalPose(_bones[1]).Basis, other = sk.GetBoneGlobalPose(_bones[2]).Basis;
        hips.Basis = new Basis((inside * right).Normalized(), Mathf.DegToRad(body.X)) * hips.Basis;
        hips.Origin += inside * Vector3.Up * body.Z;
        sk.SetBoneGlobalPose(_bones[0], hips);
        // The chest alone: the legs point where they did
        sk.SetBoneGlobalPose(_bones[1], new Transform3D(left, sk.GetBoneGlobalPose(_bones[1]).Origin));
        sk.SetBoneGlobalPose(_bones[2], new Transform3D(other, sk.GetBoneGlobalPose(_bones[2]).Origin));

        // The feet are keyed for an ankle this high over the sole. In boots it is higher
        float sole = Mathf.Max(0f, sk.GetBoneGlobalRest(_bones[3]).Origin.Y * sk.GlobalBasis.Scale.Y - 0.112f);

        HandIK.Hand Foot((float, Vector3)[] keys, int bone, float side)
        {
            Vector3 at = Sample(keys, t), ankle = world * sk.GetBoneGlobalPose(_bones[bone]).Origin - Motor.LedgePoint;
            return new HandIK.Hand
            {
                Target = Motor.LedgePoint + right * ankle.Dot(right) + Motor.LedgeNormal * at.X + Vector3.Up * (at.Y + sole), Weight = weight,
                Joint = -Motor.LedgeNormal + right * side * at.Z,
            };
        }
        (Legs.Left, Legs.Right) = (Foot(LeftFoot, 3, -1f), Foot(RightFoot, 4, 1f));
    }

    private static int Find(Skeleton3D sk, string name)
    {
        for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(name)) return i;
        return -1;
    }

    private static Vector3 Sample((float T, Vector3 At)[] keys, float t)
    {
        int i = 1;
        while (i < keys.Length - 1 && keys[i].T < t) i++;
        var (a, b, before, after) = (keys[i - 1], keys[i], keys[Math.Max(i - 2, 0)], keys[Math.Min(i + 1, keys.Length - 1)]);
        float span = b.T - a.T;
        return a.At.CubicInterpolateInTime(b.At, before.At, after.At, Mathf.Clamp((t - a.T) / span, 0f, 1f), span, Mathf.Min(before.T - a.T, -0.001f), Mathf.Max(after.T - a.T, span + 0.001f));
    }
}
