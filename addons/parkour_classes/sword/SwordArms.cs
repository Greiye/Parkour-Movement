using System;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Puts a sword in the right hand, and both arms where the blade is steered, over whatever the body is doing.
// Add it after StrikeArms: both write to the same HandIK, and this one should have the last word while the blade is up.
public partial class SwordArms : Node
{
    public Sword Sword { get; init; }
    public HandIK Ik { get; init; }
    public Skeleton3D Skeleton { get; init; }
    public Func<Vector3> Offset { get; init; } = () => Vector3.Zero;    // of the model from the body
    public bool Owns { get; init; }                                     // nobody else sets this HandIK

    public Node3D Mesh { get; private set; }
    public Vector3 Tip => Mesh.GlobalTransform * (Vector3.Forward * BladePose.Tip);

    private readonly int[] _shoulder = new int[2];
    private Transform3D _inHand;
    private float _up;

    public override void _Ready()
    {
        ProcessPriority = 2;
        Sword.Disarmed += won => { if (!won) Fling(); };
    }

    // The skeleton's size is only settled once the host has run
    private void Attach()
    {
        int Bone(string ending) { for (int i = 0; i < Skeleton.GetBoneCount(); i++) if (Skeleton.GetBoneName(i).EndsWith(ending)) return i; return 0; }
        (_shoulder[0], _shoulder[1]) = (Bone("LeftArm"), Bone("RightArm"));
        Mesh = WeaponModels.InHand(Skeleton, WeaponModels.Sword());
        _inHand = Mesh.Transform;
    }

    private Vector3 Shoulder(int side) => Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_shoulder[side]).Origin;

    public override void _Process(double delta)
    {
        if (Mesh == null) Attach();
        Mesh.Visible = Sword.Drawn;
        _up = Mathf.MoveToward(_up, Sword.Drawn && Sword.Able && Sword.Fighter.HeldBy == null && Sword.Fighter.Floored <= 0f && Sword.Fighter.IsAlive ? 1f : 0f, (float)delta * 7f);
        if (_up <= 0f)
        {
            Mesh.Transform = _inHand;
            if (Owns) Ik.Left = Ik.Right = default;
            return;
        }
        var body = Sword.Fighter.Body;
        var blade = new Transform3D(body.GlobalBasis.Orthonormalized(), body.GlobalPosition + Offset())
            * Sword.WasPose.InterpolateWith(Sword.Pose, (float)Engine.GetPhysicsInterpolationFraction());
        float weight = Mathf.SmoothStep(0f, 1f, _up);

        // The wrist gives part of the way toward the blade, and the blade turns in the hand for the rest
        Vector3 way = -blade.Basis.Z, thumb = blade.Basis.Y, forearm = (blade.Origin - Shoulder(1)).Normalized();
        Vector3 aim = forearm.Slerp(way, forearm.Dot(way) < -0.98f ? 0f : 0.45f).Normalized();
        Vector3 up = thumb - aim * thumb.Dot(aim);
        up = up.LengthSquared() > 0.01f ? up.Normalized() : aim.Cross(blade.Basis.X).Normalized();
        var hand = new Basis(aim.Cross(up), up, -aim);
        Ik.Right = new HandIK.Hand { Target = blade.Origin - aim * 0.09f, Weight = weight, Aim = aim, Up = up, AimWeight = weight, Reach = 0.17f, Joint = Vector3.Down + body.GlobalBasis.X * 0.7f };
        Mesh.Transform = _inHand * new Transform3D(Basis.Identity.Slerp(hand.Transposed() * blade.Basis, weight), Vector3.Zero);

        // The left on the end of the grip, when it can get there
        Vector3 pommel = blade.Origin - way * 0.12f;
        float near = weight * (1f - Mathf.SmoothStep(0.52f, 0.66f, pommel.DistanceTo(Shoulder(0))));
        if (near > 0.01f || Owns) Ik.Left = new HandIK.Hand { Target = pommel - aim * 0.09f, Weight = near, Aim = aim, Up = up, AimWeight = near, Joint = Vector3.Down - body.GlobalBasis.X * 0.7f };
    }

    // Knocked out of the hand, it spins away
    private void Fling()
    {
        if (Mesh == null) return;
        var loose = WeaponModels.Sword();
        loose.TopLevel = true;
        var body = Sword.Fighter.Body;
        body.GetParent().AddChild(loose);
        loose.GlobalTransform = Mesh.GlobalTransform.Orthonormalized();
        Vector3 from = loose.GlobalPosition, to = body.GlobalPosition + body.GlobalBasis.X * 1.9f + body.GlobalBasis.Z * 0.6f + Vector3.Up * 0.03f;
        var tween = loose.CreateTween().SetParallel();
        tween.TweenMethod(Callable.From<float>(t => loose.GlobalPosition = from.Lerp(to, t) + Vector3.Up * 2.6f * t * (1f - t)), 0f, 1f, 0.7f);
        tween.TweenProperty(loose, "rotation", new Vector3(0f, loose.Rotation.Y + 9f, 0f), 0.7f);
        tween.Chain().TweenInterval(4f);
        tween.Chain().TweenCallback(Callable.From(loose.QueueFree));
    }
}
