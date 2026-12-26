using Godot;

namespace ParkourClasses;

// How far the upper body is out of its upright stance: radians of lean to its right and forward and of turn to its right, and metres the hips sink.
public readonly record struct BodyLean(float Side, float Fore, float Turn, float Sink)
{
    private const float Spine = 0.62f;      // metres, hips to brow

    // Where that leaves the head, away from where it was. The kit's answer, not the skeleton's, so it is the same with no model to show
    public Vector3 Head(Vector3 facing) => facing.Cross(Vector3.Up) * Mathf.Sin(Side) * Spine + facing * Mathf.Sin(Fore) * Spine
        + Vector3.Down * (Sink + Spine * (1f - Mathf.Cos(Side) * Mathf.Cos(Fore)));

    public static BodyLean operator *(BodyLean a, float by) => new(a.Side * by, a.Fore * by, a.Turn * by, a.Sink * by);
    public static BodyLean operator +(BodyLean a, BodyLean b) => new(a.Side + b.Side, a.Fore + b.Fore, a.Turn + b.Turn, a.Sink + b.Sink);
    public BodyLean Toward(BodyLean b, float t) => new(Mathf.Lerp(Side, b.Side, t), Mathf.Lerp(Fore, b.Fore, t), Mathf.Lerp(Turn, b.Turn, t), Mathf.Lerp(Sink, b.Sink, t));

    // Out quickly, a moment there, and back. right and ahead are the way it goes, 0..1 each.
    public static BodyLean Slip(float right, float ahead, float t)
    {
        float out_ = Mathf.SmoothStep(0f, 0.24f, t) * (1f - Mathf.SmoothStep(0.5f, 1f, t)), low = Mathf.Max(ahead, 0f);
        // Aside, the far shoulder comes round and loads the hand on that side. Ahead is a duck, back a pull away from the waist
        return new BodyLean(0.66f * right, 0.26f * Mathf.Abs(right) + (ahead > 0f ? 0.4f : 0.5f) * ahead, 0.6f * right, 0.12f * Mathf.Abs(right) + 0.2f * low + 0.04f) * out_;
    }

    // Down one side, under, and up the other
    public static BodyLean Weave(float toward, float t)
    {
        float all = Mathf.SmoothStep(0f, 0.18f, t) * (1f - Mathf.SmoothStep(0.72f, 1f, t)), under = Mathf.Sin(Mathf.Pi * Mathf.Clamp((t - 0.05f) / 0.8f, 0f, 1f));
        float side = -Mathf.Cos(Mathf.Pi * Mathf.SmoothStep(0.15f, 0.72f, t)) * toward;
        return new BodyLean(0.6f * side, 0.2f + 0.42f * under, 0.45f * side, 0.08f + 0.24f * under) * all;
    }
}

// Bends the back, neck and head by the class's lean, over whatever clip is playing. The eyes stay on the opponent.
// Add it to the Skeleton3D after the animation and Reel, and before any HandIK.
public partial class SlipBody : SkeletonModifier3D
{
    public ClassController Classes { get; set; }
    [Export] public float Quickness { get; set; } = 30f;

    public float HipDrop => _lean.Sink;                         // lower the model by this; leg IK then bends the knees
    public Vector3 Shoulder(int side) => _shoulders[side];      // how far each has been moved, for hands placed from them. 0 is the left

    private BodyLean _lean;
    private readonly Vector3[] _shoulders = new Vector3[2];
    private readonly int[] _spine = new int[3], _arms = new int[2];
    private int _hips, _neck, _head;

    public override void _Ready()
    {
        var sk = GetSkeleton();
        int Bone(string ending) { for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(ending)) return i; return -1; }
        (_hips, _spine[0], _spine[1], _spine[2], _neck, _head) = (Bone("Hips"), Bone("Spine"), Bone("Spine1"), Bone("Spine2"), Bone("Neck"), Bone("Head"));
        (_arms[0], _arms[1]) = (Bone("LeftArm"), Bone("RightArm"));
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        var want = (Classes is { Kit: not null, KitHasButtons: true } ? Classes.Lean : default) + (Classes?.LedgeLean ?? default);
        _lean = _lean.Toward(want, 1f - Mathf.Exp(-Quickness * (float)delta));
        _shoulders[0] = _shoulders[1] = Vector3.Zero;
        if (Mathf.Abs(_lean.Side) + Mathf.Abs(_lean.Fore) + Mathf.Abs(_lean.Turn) < 0.004f || _hips < 0 || _head < 0) return;

        var sk = GetSkeleton();
        Quaternion world = sk.GlobalBasis.GetRotationQuaternion();
        Vector3 ahead = Classes.Self.Facing, right = ahead.Cross(Vector3.Up);
        void Bend(int bone, float side, float fore, float turn)
        {
            if (bone < 0) return;
            Quaternion by = new Quaternion(Vector3.Up, -turn) * new Quaternion(ahead, side) * new Quaternion(right, -fore);
            Transform3D pose = sk.GetBoneGlobalPose(bone);
            pose.Basis = new Basis(world.Inverse() * by * world) * pose.Basis;
            sk.SetBoneGlobalPose(bone, pose);
        }
        Vector3 At(int bone) => sk.GlobalTransform * sk.GetBoneGlobalPose(bone).Origin;
        var (left, other) = (At(_arms[0]), At(_arms[1]));
        Bend(_hips, _lean.Side * 0.18f, _lean.Fore * 0.3f, _lean.Turn * 0.2f);
        Bend(_spine[0], _lean.Side * 0.34f, _lean.Fore * 0.3f, _lean.Turn * 0.25f);
        Bend(_spine[1], _lean.Side * 0.3f, _lean.Fore * 0.25f, _lean.Turn * 0.3f);
        Bend(_spine[2], _lean.Side * 0.22f, _lean.Fore * 0.15f, _lean.Turn * 0.25f);
        Bend(_neck, _lean.Side * 0.1f, _lean.Fore * -0.3f, _lean.Turn * -0.45f);
        Bend(_head, _lean.Side * -0.5f, _lean.Fore * -0.45f, _lean.Turn * -0.5f);
        (_shoulders[0], _shoulders[1]) = (At(_arms[0]) - left, At(_arms[1]) - other);
    }
}
