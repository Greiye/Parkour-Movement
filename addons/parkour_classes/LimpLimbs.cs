using System;
using Godot;

namespace ParkourClasses;

// Lets go of a broken arm or leg: it hangs from the shoulder or the hip as two loose weights, dragged along and lying on
// whatever floor there is, while the rest of the body goes on with its animation. It stiffens again once the break has mended.
// Add it under the Skeleton3D of a Mixamo-style humanoid after everything else that poses the limbs.
public partial class LimpLimbs : SkeletonModifier3D
{
    public Combatant Whose { get; init; }
    public bool Any { get; private set; }

    private const float Gravity = 9.8f, Damping = 2.2f, Thickness = 0.05f, Fastest = 9f, HipBend = 1.2f, JointBend = 2.2f;
    private static readonly (BodyZone Zone, string Upper, string Lower, string End)[] Parts =
    [
        (BodyZone.LeftArm, "LeftArm", "LeftForeArm", "LeftHand"), (BodyZone.RightArm, "RightArm", "RightForeArm", "RightHand"),
        (BodyZone.LeftLeg, "LeftUpLeg", "LeftLeg", "LeftFoot"), (BodyZone.RightLeg, "RightUpLeg", "RightLeg", "RightFoot"),
    ];

    private sealed class Limb
    {
        public BodyZone Zone;
        public int Upper, Lower, End;
        public float Weight;
        public Vector3 Root, Joint, Tip, JointSpeed, TipSpeed;      // world space
    }

    private readonly Limb[] _limbs = new Limb[4];
    private int _hips, _neck, _spine;
    private float _lurch;
    private PhysicsRayQueryParameters3D _ray;

    public static LimpLimbs On(Combatant owner, Skeleton3D skeleton)
    {
        var limp = new LimpLimbs { Whose = owner };
        skeleton.AddChild(limp);
        return limp;
    }

    public override void _Ready()
    {
        var sk = GetSkeleton();
        int Bone(string ending) { for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(ending)) return i; return -1; }
        (_hips, _neck, _spine) = (Bone("Hips"), Bone("Neck"), Bone("Spine"));
        for (int i = 0; i < 4; i++) _limbs[i] = new Limb { Zone = Parts[i].Zone, Upper = Bone(Parts[i].Upper), Lower = Bone(Parts[i].Lower), End = Bone(Parts[i].End) };
    }

    // Where the end of a limb is, for whatever holds on to it
    public Vector3 Tip(BodyZone zone) => Array.Find(_limbs, l => l.Zone == zone).Tip;

    public override void _ProcessModificationWithDelta(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        Any = false;
        if (dt <= 0f) return;
        var sk = GetSkeleton();
        Transform3D world = sk.GlobalTransform, local = world.AffineInverse();
        Lurch(sk, dt);
        foreach (var limb in _limbs)
        {
            if (limb.End < 0) continue;
            bool limp = Whose.Limp(limb.Zone);
            Vector3 root = world * sk.GetBoneGlobalPose(limb.Upper).Origin, joint = world * sk.GetBoneGlobalPose(limb.Lower).Origin, tip = world * sk.GetBoneGlobalPose(limb.End).Origin;
            if ((!limp && limb.Weight <= 0f) || root.DistanceTo(limb.Root) > 1f)    // the last is a respawn
            {
                (limb.Root, limb.Joint, limb.Tip, limb.JointSpeed, limb.TipSpeed) = (root, joint, tip, Vector3.Zero, Vector3.Zero);
                if (!limp) continue;
            }
            limb.Weight = Mathf.MoveToward(limb.Weight, limp ? 1f : 0f, dt * (limp ? 8f : 2f));
            Any = true;
            Fall(limb, root, joint, tip, world, sk, dt);
            Pose(sk, limb, local * joint.Lerp(limb.Joint, limb.Weight), local * tip.Lerp(limb.Tip, limb.Weight));
        }
    }

    // On one good leg: each time the bad one takes the weight, the trunk drops over to that side and gets off it again
    private void Lurch(Skeleton3D sk, float dt)
    {
        float goal = 0f;
        if (Whose.Limping && _spine >= 0)
        {
            bool left = Whose.Wounds.Broken(BodyZone.LeftLeg);
            Limb bad = _limbs[left ? 2 : 3], good = _limbs[left ? 3 : 2];
            Vector3 at = sk.GetBoneGlobalPose(bad.End).Origin, other = sk.GetBoneGlobalPose(good.End).Origin;
            float size = Mathf.Max(sk.GetBoneGlobalPose(_hips).Origin.Y, 0.001f);
            goal = Mathf.Clamp((other.Y - at.Y) / size * 5f, -0.3f, 1f) * 0.24f * (left ? 1f : -1f);
        }
        _lurch = Mathf.Lerp(_lurch, goal, 1f - Mathf.Exp(-14f * dt));
        if (Mathf.Abs(_lurch) < 0.002f) return;
        Transform3D spine = sk.GetBoneGlobalPose(_spine);
        Vector3 ahead = (sk.GetBoneGlobalPose(_limbs[2].Upper).Origin - sk.GetBoneGlobalPose(_limbs[3].Upper).Origin).Cross(Vector3.Up).Normalized();
        spine.Basis = new Basis(ahead, -_lurch) * spine.Basis;
        sk.SetBoneGlobalPose(_spine, spine);
    }

    private void Fall(Limb limb, Vector3 root, Vector3 joint, Vector3 tip, Transform3D world, Skeleton3D sk, float dt)
    {
        float upper = root.DistanceTo(joint), lower = joint.DistanceTo(tip), floor = FloorUnder(root), loose = Mathf.Max(Wounds.Rules.Floppiness, 0.05f);
        bool arm = limb.Zone is BodyZone.LeftArm or BodyZone.RightArm;
        // The trunk, for an arm to lie against rather than in
        Vector3 hips = world * sk.GetBoneGlobalPose(_hips).Origin, spine = world * sk.GetBoneGlobalPose(_neck).Origin - hips;
        int steps = Mathf.CeilToInt(dt * 120f);
        float h = dt / steps, damping = Damping / loose;
        for (int i = 1; i <= steps; i++)
        {
            Vector3 top = limb.Root.Lerp(root, (float)i / steps), wasJoint = limb.Joint, wasTip = limb.Tip;
            limb.JointSpeed += (Vector3.Down * Gravity - limb.JointSpeed * damping) * h;
            limb.TipSpeed += (Vector3.Down * Gravity - limb.TipSpeed * damping) * h;
            limb.Joint += limb.JointSpeed * h;
            limb.Tip += limb.TipSpeed * h;
            for (int pass = 0; pass < 3; pass++)
            {
                limb.Joint = top + Along(limb.Joint - top, joint - root) * upper;
                if (arm) { limb.Joint = Outside(limb.Joint, hips, spine, 0.17f); limb.Tip = Outside(limb.Tip, hips, spine, 0.19f); }
                else limb.Joint = top + Within(limb.Joint - top, -spine, HipBend);      // a leg trails, and doesn't fold up under the belly
                // The two ends of the lower half share the difference, so that a dragged shin pulls on the knee
                Vector3 between = limb.Tip - limb.Joint;
                float off = between.Length() - lower;
                Vector3 way = Along(between, tip - joint);
                limb.Joint += way * off * 0.35f;
                limb.Tip -= way * off * 0.65f;
                limb.Joint.Y = Mathf.Max(limb.Joint.Y, floor + Thickness);
                limb.Tip.Y = Mathf.Max(limb.Tip.Y, floor + Thickness);
            }
            limb.Joint = top + Along(limb.Joint - top, joint - root) * upper;
            limb.Tip = limb.Joint + Within(Along(limb.Tip - limb.Joint, tip - joint) * lower, limb.Joint - top, JointBend);
            limb.JointSpeed = ((limb.Joint - wasJoint) / h).LimitLength(Fastest);
            limb.TipSpeed = ((limb.Tip - wasTip) / h).LimitLength(Fastest);
            // Rubbing on the floor
            float grip = Mathf.Exp(-10f * h);
            if (limb.Joint.Y < floor + Thickness + 0.01f) limb.JointSpeed *= new Vector3(grip, 1f, grip);
            if (limb.Tip.Y < floor + Thickness + 0.01f) limb.TipSpeed *= new Vector3(grip, 1f, grip);
        }
        limb.Root = root;
    }

    private static Vector3 Along(Vector3 v, Vector3 otherwise) => v.LengthSquared() > 1e-8f ? v.Normalized() : otherwise.Normalized();

    // No further than this many radians from the axis
    private static Vector3 Within(Vector3 v, Vector3 axis, float most)
    {
        float angle = axis.AngleTo(v);
        Vector3 about = axis.Cross(v);
        return angle <= most || about.LengthSquared() < 1e-8f ? v : axis.Normalized().Rotated(about.Normalized(), most) * v.Length();
    }

    private static Vector3 Outside(Vector3 at, Vector3 from, Vector3 spine, float radius)
    {
        float t = Mathf.Clamp((at - from).Dot(spine) / Mathf.Max(spine.LengthSquared(), 0.001f), 0f, 1f);
        Vector3 out_ = at - (from + spine * t);
        float far = out_.Length();
        return far >= radius || far < 0.001f ? at : at + out_ / far * (radius - far);
    }

    private float FloorUnder(Vector3 at)
    {
        _ray ??= new PhysicsRayQueryParameters3D { CollisionMask = 1, Exclude = [Whose.Body.GetRid()] };
        (_ray.From, _ray.To) = (at + Vector3.Up * 0.3f, at + Vector3.Down * 2.5f);
        using var hit = Whose.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        return hit.Count == 0 ? float.MinValue / 4f : hit["position"].AsVector3().Y;
    }

    private static void Pose(Skeleton3D sk, Limb limb, Vector3 joint, Vector3 tip)
    {
        Transform3D upper = sk.GetBoneGlobalPose(limb.Upper), lower = sk.GetBoneGlobalPose(limb.Lower);
        Vector3 end = sk.GetBoneGlobalPose(limb.End).Origin, root = upper.Origin;
        Basis Turned(Vector3 from, Vector3 to) => new(new Quaternion(from.Normalized(), to.Normalized()));
        float length = root.DistanceTo(lower.Origin);
        upper.Basis = Turned(lower.Origin - root, joint - root) * upper.Basis;
        lower.Basis = Turned(end - lower.Origin, tip - joint) * lower.Basis;
        lower.Origin = root + (joint - root).Normalized() * length;
        sk.SetBoneGlobalPose(limb.Upper, upper);
        sk.SetBoneGlobalPose(limb.Lower, lower);
    }
}
