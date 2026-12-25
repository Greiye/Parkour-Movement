using Godot;

namespace ParkourClasses;

// What a class carries, in the right hand while the stance lasts: a bow, a hatchet, a staff, an instrument, a fan of cards. A shield goes in the left. Sticks come in pairs, one in each.
public partial class KitProps : Node
{
    public ClassController Classes { get; init; }
    public Skeleton3D Skeleton { get; init; }

    private KitProp _shown;
    private Node3D _held, _left;
    private ParkourWeapons.AimCircle _circle;

    public override void _Ready()
    {
        var layer = new CanvasLayer();
        AddChild(layer);
        layer.AddChild(_circle = new ParkourWeapons.AimCircle { Visible = false });
    }

    public override void _Process(double delta)
    {
        _circle.Visible = Classes.Pad == null && Classes.InCombat && Classes.Kit is { Aims: true } && GetViewport().GetCamera3D() is { } camera && !camera.IsPositionBehind(Classes.AimPoint(Classes.Chest));
        if (_circle.Visible) _circle.Set(GetViewport().GetCamera3D().UnprojectPosition(Classes.AimPoint(Classes.Chest)), 0f);
        var want = (Classes.InCombat || Classes.KeepsWeaponOut) && Classes.Kit != null && Classes.Self.IsAlive && !Classes.Sword.Drawn && Classes.Disarmed <= 0f ? Classes.Kit.Prop : KitProp.None;
        if (want == _shown) return;
        _shown = want;
        _held?.GetParent().QueueFree();
        _left?.GetParent().QueueFree();
        _held = want == KitProp.None ? null : want == KitProp.Shield ? ParkourWeapons.WeaponModels.InHand(Skeleton, new ShieldOnArm { Classes = Classes }, "Left")
            : ParkourWeapons.WeaponModels.InHand(Skeleton, Make(want));
        _left = want == KitProp.Sticks ? ParkourWeapons.WeaponModels.InHand(Skeleton, Make(want), "Left") : null;
    }

    // Out of the hand and across the floor, for this long
    public static void Fling(ClassKit kit, ClassController from, float seconds)
    {
        var self = from.Self;
        var prop = kit.Prop;
        if (prop == KitProp.None && kit is not IStaffUser) return;
        for (int i = prop == KitProp.Sticks ? 0 : 1; i < 2; i++)
        {
            float side = i == 0 ? -1f : 1f;
            Vector3 aside = self.Body.GlobalBasis.X * side;
            var loose = new RigidBody3D { CollisionLayer = 0, CollisionMask = 1, Mass = 0.6f, AngularVelocity = aside * 9f + Vector3.Up * 5f * side, LinearVelocity = aside * 2.2f + Vector3.Up * 3.5f - self.Facing };
            loose.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(0.06f, 0.06f, 0.5f) } });
            loose.AddChild(prop == KitProp.Shield ? ShieldOnArm.Make() : prop == KitProp.None ? StaffArms.Model() : Make(prop));
            self.Body.GetParent().AddChild(loose);
            loose.GlobalPosition = from.Chest + aside * 0.45f;
            loose.CreateTween().TweenCallback(Callable.From(loose.QueueFree)).SetDelay(seconds);
        }
    }

    // Held at the origin, pointing along -Z, thumb up
    private static Node3D Make(KitProp prop)
    {
        var root = new Node3D();
        Material wood = CombatFx.Matt(new(0.36f, 0.2f, 0.1f)), pale = CombatFx.Matt(new(0.72f, 0.52f, 0.3f)), iron = CombatFx.Matt(new(0.6f, 0.62f, 0.66f), 0.8f);
        void Add(Mesh mesh, Material paint, Vector3 at, Vector3 turn = default) => root.AddChild(CombatFx.Shape(mesh, paint, at, turn));
        void Box(Vector3 size, Material paint, Vector3 at, Vector3 turn = default) => Add(new BoxMesh { Size = size }, paint, at, turn);
        switch (prop)
        {
            case KitProp.Bow:
                Box(new(0.035f, 0.2f, 0.045f), wood, Vector3.Zero);
                foreach (float up in new[] { -1f, 1f })
                {
                    Box(new(0.03f, 0.32f, 0.035f), pale, new(0f, up * 0.25f, 0.03f), new(up * 14f, 0f, 0f));
                    Box(new(0.025f, 0.3f, 0.025f), pale, new(0f, up * 0.52f, 0.15f), new(up * 34f, 0f, 0f));
                }
                Box(new(0.006f, 1.24f, 0.006f), CombatFx.Glow(new(0.95f, 0.95f, 0.9f)), new(0f, 0f, 0.235f));
                break;
            case KitProp.Hatchet:
                Box(new(0.03f, 0.035f, 0.5f), wood, new(0f, 0f, -0.15f));
                Box(new(0.025f, 0.17f, 0.12f), iron, new(0f, -0.07f, -0.36f));
                break;
            case KitProp.Staff:
                Box(new(0.035f, 0.035f, 1.5f), wood, new(0f, 0f, -0.2f));
                Add(new SphereMesh { Radius = 0.07f, Height = 0.14f, RadialSegments = 10, Rings = 5 }, CombatFx.Glow(CombatFx.Arcane), new(0f, 0f, -1f));
                break;
            case KitProp.Sticks:
                // Up out of the fist, as StrikeArms turns the wrist for
                Vector3 way = new Vector3(0f, 0f, -1f).Rotated(Vector3.Right, Mathf.DegToRad(StrikeArms.StickTilt));
                Add(new CylinderMesh { TopRadius = 0.016f, BottomRadius = 0.018f, Height = 0.68f, RadialSegments = 8, Rings = 1 }, pale, way * 0.24f, new(StrikeArms.StickTilt - 90f, 0f, 0f));
                Add(new CylinderMesh { TopRadius = 0.021f, BottomRadius = 0.021f, Height = 0.15f, RadialSegments = 8, Rings = 1 }, wood, way * -0.02f, new(StrikeArms.StickTilt - 90f, 0f, 0f));
                break;
            case KitProp.Lute:
                Add(new SphereMesh { Radius = 0.17f, Height = 0.22f, RadialSegments = 12, Rings = 6 }, pale, new(0f, 0.02f, 0.12f), new(0f, 0f, 90f));
                Box(new(0.035f, 0.05f, 0.5f), wood, new(0f, 0.02f, -0.24f));
                Box(new(0.03f, 0.09f, 0.1f), wood, new(0f, 0.05f, -0.52f), new(-40f, 0f, 0f));
                break;
            case KitProp.Pistol:
                root.AddChild(ParkourWeapons.WeaponModels.Pistol());
                break;
            case KitProp.Flute:
                Box(new(0.03f, 0.03f, 0.62f), pale, new(0f, 0.02f, -0.16f));
                Box(new(0.045f, 0.035f, 0.06f), wood, new(0f, 0.02f, 0.12f));
                for (int i = 0; i < 6; i++) Box(new(0.012f, 0.006f, 0.012f), wood, new(0f, 0.037f, -0.42f + i * 0.055f));
                break;
            case KitProp.Violin:
                foreach (var (at, wide) in new[] { (0.2f, 0.1f), (0.02f, 0.08f) }) Add(new CylinderMesh { TopRadius = wide, BottomRadius = wide, Height = 0.045f, RadialSegments = 14, Rings = 1 }, CombatFx.Matt(new(0.5f, 0.2f, 0.07f)), new(0f, 0.02f, at));
                Box(new(0.11f, 0.045f, 0.12f), CombatFx.Matt(new(0.5f, 0.2f, 0.07f)), new(0f, 0.02f, 0.11f));
                Box(new(0.026f, 0.03f, 0.42f), wood, new(0f, 0.05f, -0.2f));
                Box(new(0.012f, 0.012f, 0.62f), pale, new(0.02f, 0.085f, 0.06f), new(0f, 75f, 0f));
                break;
            case KitProp.Harp:
                Box(new(0.035f, 0.62f, 0.05f), pale, new(0f, 0.3f, -0.28f));
                Box(new(0.06f, 0.68f, 0.09f), wood, new(0f, 0.24f, 0.05f), new(-28f, 0f, 0f));
                Box(new(0.035f, 0.05f, 0.5f), pale, new(0f, 0.57f, -0.05f), new(-8f, 0f, 0f));
                for (int i = 0; i < 7; i++) Box(new(0.004f, 0.52f - i * 0.06f, 0.004f), CombatFx.Matt(new(0.95f, 0.93f, 0.85f)), new(0f, 0.3f + i * 0.028f, -0.23f + i * 0.055f));
                break;
            case KitProp.Drum:
                Add(new CylinderMesh { TopRadius = 0.17f, BottomRadius = 0.14f, Height = 0.16f, RadialSegments = 16, Rings = 1 }, wood, new(0f, 0.02f, -0.05f));
                Add(new CylinderMesh { TopRadius = 0.172f, BottomRadius = 0.172f, Height = 0.012f, RadialSegments = 16, Rings = 1 }, CombatFx.Matt(new(0.93f, 0.88f, 0.76f)), new(0f, 0.105f, -0.05f));
                break;
            case KitProp.Cards:
                for (int i = -2; i <= 2; i++) Box(new(0.07f, 0.11f, 0.004f), CombatFx.Matt(i % 2 == 0 ? new(0.95f, 0.93f, 0.88f) : new(0.75f, 0.12f, 0.15f)), new(i * 0.025f, 0.07f, -0.04f + i * 0.004f), new(0f, 0f, i * -14f));
                break;
        }
        return root;
    }
}
