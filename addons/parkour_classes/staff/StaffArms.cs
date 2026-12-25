using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Draws a staff in both hands of whoever has a kit that uses one, and on the back while the hands are busy with something else.
// Add it after StrikeArms and SwordArms: all write to the same HandIK, and this one should have the last word while the staff is out.
public partial class StaffArms : Node
{
    public const float Length = 1.85f;

    public ClassController Classes { get; init; }
    public HandIK Ik { get; init; }
    public Skeleton3D Skeleton { get; init; }
    public Func<Vector3> Offset { get; init; } = () => Vector3.Zero;    // of the model from the body
    public bool Owns { get; init; }                                     // nobody else clears this HandIK

    public Node3D Mesh { get; private set; }

    // Where the right hand holds it and which way it points, seen from the body (x right, y up, -z ahead). Right and Left are how far along
    // the staff from its middle each hand is. Loose lets go with the left.
    private record struct Hold(Vector3 At, Vector3 Way, float Right, float Left, float Loose = 0f);
    private static readonly Hold Ready = new(new(0.2f, 1.02f, -0.34f), new(-0.3f, 0.62f, -0.72f), -0.12f, -0.58f),
        Across = new(new(0.3f, 1.12f, -0.46f), new(0.94f, 0.34f, 0f), 0.36f, -0.3f);

    private readonly int[] _shoulder = new int[2];
    private int _spine;
    private Hold _now = Ready;
    private float _up, _turned;

    public override void _Ready() => ProcessPriority = 3;

    private void Attach()
    {
        int Bone(string ending) { for (int i = 0; i < Skeleton.GetBoneCount(); i++) if (Skeleton.GetBoneName(i).EndsWith(ending)) return i; return 0; }
        (_shoulder[0], _shoulder[1], _spine) = (Bone("LeftArm"), Bone("RightArm"), Bone("Spine2"));
        AddChild(Mesh = Model());
        Mesh.TopLevel = true;
    }

    // Along Z, its middle at the origin
    public static Node3D Model()
    {
        var staff = new Node3D();
        Material wood = CombatFx.Matt(new(0.5f, 0.31f, 0.15f)), wrap = CombatFx.Matt(new(0.24f, 0.14f, 0.08f)), cap = CombatFx.Matt(new(0.62f, 0.55f, 0.4f), 0.5f);
        void Add(float radius, float length, Material paint, float along)
            => staff.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = length, RadialSegments = 8, Rings = 0 }, paint, new(0f, 0f, along), new(90f, 0f, 0f)));
        Add(0.021f, Length, wood, 0f);
        Add(0.024f, 0.34f, wrap, 0.14f);
        foreach (float end in new[] { -1f, 1f }) Add(0.026f, 0.09f, cap, end * (Length * 0.5f - 0.045f));
        return staff;
    }

    private Vector3 Shoulder(int side) => Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_shoulder[side]).Origin;

    public override void _Process(double delta)
    {
        if (Classes.Kit?.InHand is not IStaffUser { Staff: var staff } || Classes.Self is not { } self) { if (Mesh != null) Mesh.Visible = false; Release(); return; }
        if (Mesh == null) Attach();
        float dt = (float)delta;
        Mesh.Visible = Skeleton.IsVisibleInTree() && Classes.Disarmed <= 0f;
        var strike = Classes.Striker.Current;
        bool planted = staff.PlantedFor > 0f, twirling = staff.Twirling > 0f;
        bool kick = strike is { Clip: { } clip } && !clip.StartsWith("staff_");
        bool held = Classes.InCombat && self.IsAlive && self.HeldBy == null && self.Floored <= 0f && Classes.Disarmed <= 0f && !Classes.Sword.Drawn && Classes.Weapons is not { IsRaised: true } && !Classes.Motor.IsRolling
            && (Classes.KitHasButtons || planted || twirling);
        _up = Mathf.MoveToward(_up, held ? 1f : 0f, dt * (planted ? 14f : 7f));
        var body = self.Body;
        var space = new Transform3D(body.GlobalBasis.Orthonormalized(), body.GlobalPosition + Offset());
        float weight = Mathf.SmoothStep(0f, 1f, _up);

        Hold want = Ready;
        float quick = 14f;
        if (planted) (want, quick) = (Stood(space.AffineInverse() * staff.Planted, 1f - staff.PlantedFor / StaffState.PlantedTime), 40f);
        else if (strike != null && !kick) (want, quick) = (Swung(strike), 45f);
        else if (twirling)
        {
            _turned += dt * 24f;
            want = new Hold(new(0.12f, 1.2f, -0.5f), new(Mathf.Cos(_turned), Mathf.Sin(_turned), 0f), 0f, -0.3f, 1f);
            quick = 60f;
        }
        else if (kick) want = Across with { At = new(0.34f, 1f, -0.05f), Loose = 1f };
        else if (self.Guarding) want = Across;
        Follow(want, 1f - Mathf.Exp(-quick * dt));

        Vector3 way = (space.Basis * _now.Way).Normalized(), right = space * _now.At, middle = right - way * _now.Right;
        var (backAt, backWay) = OnBack();
        middle = backAt.Lerp(middle, weight);
        way = Turn(backWay, way, weight);
        Vector3 side = Mathf.Abs(way.Y) < 0.95f ? Vector3.Up : Vector3.Forward, across = side.Cross(-way).Normalized();
        Mesh.GlobalTransform = new Transform3D(new Basis(across, (-way).Cross(across), -way), middle);

        if (weight <= 0.01f) { Release(); return; }
        _set = true;
        Ik.Right = Grip(1, middle + way * _now.Right, way, weight, body.GlobalBasis.X);
        if (_now.Loose < 0.99f) Ik.Left = Grip(0, middle + way * _now.Left, way, weight * (1f - _now.Loose), -body.GlobalBasis.X);
    }

    private bool _set;
    private void Release() { if (_set && Owns) Ik.Left = Ik.Right = default; _set = false; }

    // The fingers close round it with the thumb toward the far end
    private HandIK.Hand Grip(int side, Vector3 at, Vector3 way, float weight, Vector3 outward)
    {
        Vector3 forearm = (at - Shoulder(side)).Normalized(), aim = forearm - way * forearm.Dot(way) * 0.85f;
        aim = aim.LengthSquared() > 0.02f ? aim.Normalized() : way.Cross(Vector3.Up).Normalized();
        return new HandIK.Hand { Target = at - aim * 0.08f, Weight = weight, Aim = aim, Up = way, AimWeight = weight, Reach = 0.17f, Joint = Vector3.Down + outward * 0.8f };
    }

    private (Vector3 At, Vector3 Way) OnBack()
    {
        Transform3D chest = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_spine);
        Basis turn = chest.Basis.Orthonormalized() * (Skeleton.GlobalBasis.Orthonormalized() * Skeleton.GetBoneGlobalRest(_spine).Basis.Orthonormalized()).Inverse() * Skeleton.GlobalBasis.Orthonormalized();
        return (chest.Origin + turn * new Vector3(0f, 0.02f, -0.2f), (turn * new Vector3(0.62f, 0.78f, 0f)).Normalized());
    }

    private void Follow(Hold want, float share)
    {
        _now = new Hold(_now.At.Lerp(want.At, share), Turn(_now.Way, want.Way.Normalized(), share), Mathf.Lerp(_now.Right, want.Right, share), Mathf.Lerp(_now.Left, want.Left, share), Mathf.Lerp(_now.Loose, want.Loose, share));
    }

    private static Vector3 Turn(Vector3 from, Vector3 to, float share)
    {
        (from, to) = (from.Normalized(), to.Normalized());
        if (from.Dot(to) < -0.995f) from = (from + new Vector3(0.05f, 0.08f, 0.03f)).Normalized();
        return from.IsEqualApprox(to) ? to : from.Slerp(to, share).Normalized();
    }

    // One end stays on the ground while the hands go up and over it, and then comes along
    private static Hold Stood(Vector3 foot, float along)
    {
        Vector3 hands = new Vector3(0.12f, Mathf.Lerp(1.55f, 0.95f, along), Mathf.Lerp(-0.42f, -0.36f, along));
        Vector3 up = (hands - foot).Normalized();
        float reach = Mathf.Min(hands.DistanceTo(foot), Length * 0.96f) - Length * 0.5f;
        return new Hold(hands, up, reach, reach - 0.38f);
    }

    // Straight through each blow by the strike's own clock, so that it arrives as the strike lands
    private Hold Swung(Strike strike)
    {
        float time = Classes.Striker.Progress * (strike.WindUp + strike.Recover);
        float swing = strike.WindUp > 0f ? Mathf.Clamp(time / strike.WindUp, 0f, 1f) : 1f, back = Mathf.Clamp((time - strike.WindUp) / Mathf.Max(strike.Recover, 0.01f), 0f, 1f);
        if (back > 0.62f && strike.Clip != "staff_whirl") return Ready;
        float draw = Mathf.Max(0.4f, 1f - 0.17f / Mathf.Max(strike.WindUp, 0.01f));     // drawn back until then
        float through = swing < 1f ? Mathf.Pow(Mathf.Clamp((swing - draw) / (1f - draw), 0f, 1f), 1.5f) * 0.55f : 0.55f + 0.45f * Mathf.SmoothStep(0f, 0.4f, back);
        switch (strike.Clip)
        {
            case "staff_sweep_right": return Level(Mathf.Lerp(100f, -88f, through), 4f, 1.14f);
            case "staff_sweep_left": return Level(Mathf.Lerp(-92f, 96f, through), 4f, 1.14f);
            case "staff_low": return Level(Mathf.Lerp(105f, -92f, through), -19f, 0.74f);
            case "staff_whirl": return Level(55f - PoseClips.WhirlTurn(Classes.Striker.Progress), 2f, 1.12f);
            default:
                float down = Mathf.SmoothStep(0f, 0.6f, through);
                return Swept(0f, Mathf.Lerp(125f, -14f, down), new(0.03f, Mathf.Lerp(1.5f, 1.12f, down), -0.12f));
        }
    }

    private static Hold Level(float yaw, float pitch, float height) => Swept(yaw, pitch, new(0f, height, -0.14f));

    // Held near one end, the hands a forearm apart, the long end this many degrees to the right and up
    private static Hold Swept(float yaw, float pitch, Vector3 pivot)
    {
        (float side, float ahead) = Mathf.SinCos(Mathf.DegToRad(yaw));
        (float up, float flat) = Mathf.SinCos(Mathf.DegToRad(pitch));
        var way = new Vector3(side * flat, up, -ahead * flat);
        return new Hold(pivot + way * 0.4f, way, -0.36f, -0.74f);
    }
}
