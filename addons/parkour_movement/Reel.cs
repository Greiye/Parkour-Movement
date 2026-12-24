using Godot;

namespace ParkourMovement;

// Knocks a humanoid off balance without taking it off its feet: the upper body is thrown one way on a spring, the head and
// arms follow late, the knees give, and it all settles again while the legs go on stepping. For stumbles and for being hit.
// Add it to the Skeleton3D after the animation and before any HandIK, then call Hit. No physics bodies are involved.
//
// The leaning spine follows LeanModifier in Godot Active Ragdoll by Danil Khmyrov (MIT, see THIRD_PARTY.md).
public partial class Reel : SkeletonModifier3D
{
    [Export] public float Stiffness { get; set; } = 55f;
    [Export] public float Damping { get; set; } = 6.5f;       // well under critical, so it sways past upright once
    [Export] public float MaxLean { get; set; } = 0.75f;    // radians
    [Export] public float Give { get; set; } = 0.16f;       // how far the hips sink at the worst of it, metres

    public float HipDrop { get; private set; }              // lower the model by this; leg IK then bends the knees
    public float Amount { get; private set; }               // 0..1: how far off balance

    private Vector3 _lean, _leanSpeed, _late, _lateSpeed;   // horizontal, world space: which way the head goes, radians
    private float _time, _sink, _sinkSpeed;
    private readonly int[] _spine = new int[3], _arms = new int[2], _fore = new int[2];
    private int _neck, _head, _hips;

    public override void _Ready()
    {
        var sk = GetSkeleton();
        int Bone(string ending)
        {
            for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(ending)) return i;
            GD.PushWarning($"Reel: no bone ending in {ending}");
            return -1;
        }
        (_hips, _spine[0], _spine[1], _spine[2], _neck, _head) = (Bone("Hips"), Bone("Spine"), Bone("Spine1"), Bone("Spine2"), Bone("Neck"), Bone("Head"));
        (_arms[0], _arms[1], _fore[0], _fore[1]) = (Bone("LeftArm"), Bone("RightArm"), Bone("LeftForeArm"), Bone("RightForeArm"));
    }

    // way: where the upper body is thrown, world space. strength 1 is a good stumble, 0.4 a slap.
    public void Hit(Vector3 way, float strength) => Hit(way, strength, strength);

    // Each on its own: how far they lean, how far the knees give, and how the head is snapped ahead of the rest
    public void Hit(Vector3 way, float lean, float sink, float whip = 0f)
    {
        way.Y = 0f;
        if (way.LengthSquared() < 0.0001f) return;
        _leanSpeed += way.Normalized() * 9f * lean;
        _lateSpeed += way.Normalized() * 16f * whip;
        _sinkSpeed += 5f * sink;
        _time = 0f;
    }

    public void Stop() => (_lean, _leanSpeed, _late, _lateSpeed, _sink, _sinkSpeed) = (default, default, default, default, 0f, 0f);

    public override void _ProcessModificationWithDelta(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        _time += dt;
        int steps = Mathf.Max(1, Mathf.CeilToInt(dt * 120f));
        float h = dt / steps;
        for (int i = 0; i < steps; i++)
        {
            _leanSpeed += (-_lean * Stiffness - _leanSpeed * Damping) * h;
            _lean = (_lean + _leanSpeed * h).LimitLength(MaxLean);
            _lateSpeed += ((_lean - _late) * 130f - _lateSpeed * 10f) * h;
            _late = (_late + _lateSpeed * h).LimitLength(MaxLean);
            _sinkSpeed += (-_sink * 110f - _sinkSpeed * 15f) * h;
            _sink = Mathf.Clamp(_sink + _sinkSpeed * h, 0f, 1f);
        }
        HipDrop = _sink * Give * 2.5f;
        Amount = Mathf.Clamp((_lean.Length() + _late.Length()) / 0.7f, 0f, 1f);
        if (Amount < 0.004f || _spine[0] < 0 || _head < 0) return;

        var sk = GetSkeleton();
        Quaternion world = sk.GlobalBasis.GetRotationQuaternion();
        void Turn(int bone, Vector3 axis, float angle)
        {
            if (bone < 0 || Mathf.Abs(angle) < 0.0005f) return;
            Transform3D pose = sk.GetBoneGlobalPose(bone);
            pose.Basis = new Basis(new Quaternion((world.Inverse() * axis).Normalized(), angle)) * pose.Basis;
            sk.SetBoneGlobalPose(bone, pose);
        }
        void Tip(int bone, Vector3 lean) { if (lean.Length() > 0.0005f) Turn(bone, Vector3.Up.Cross(lean).Normalized(), lean.Length()); }

        // The hips swing out under the chest, the spine folds over them, and the head lags behind
        Tip(_hips, _lean * -0.12f);
        Tip(_spine[0], _lean * 0.42f);
        Tip(_spine[1], _lean * 0.4f);
        Tip(_spine[2], _lean * 0.3f);
        Tip(_neck, (_late - _lean) * 0.5f);
        Tip(_head, (_late - _lean) * 0.7f - _lean * 0.3f);

        // Arms come up and out to the sides to catch the balance, paddling
        Vector3 ahead = world * Vector3.Back, side = world * Vector3.Right; // the model faces +Z, its left is +X
        for (int i = 0; i < 2; i++)
        {
            float sign = i == 0 ? 1f : -1f, paddle = Mathf.Sin(_time * 11f + i * Mathf.Pi);
            Turn(_arms[i], ahead, sign * (0.85f + 0.25f * paddle) * Amount);
            Turn(_arms[i], side, (-0.35f + 0.55f * paddle) * Amount);
            Tip(_arms[i], _late * -0.5f);
            Turn(_fore[i], side, -0.5f * Amount);
        }
    }
}
