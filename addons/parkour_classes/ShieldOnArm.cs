using Godot;

namespace ParkourClasses;

// A round shield in the left hand: flat along the outside of the forearm, or turned to face ahead for a block or a bash. Put it in the hand.
public partial class ShieldOnArm : Node3D
{
    public const float Radius = 0.37f;

    public ClassController Classes { get; init; }

    private Node3D _disc;
    private float _ahead;

    public override void _Ready() => AddChild(_disc = Make());

    public override void _Process(double delta)
    {
        bool ahead = Classes.Self.Guarding || Classes.Striker.Current is { Left: true, Across: false, Written: <= 0.19f };
        _ahead = Mathf.MoveToward(_ahead, ahead ? 1f : 0f, (float)delta * 9f);
        Transform3D grip = GlobalTransform.Orthonormalized();
        var flat = grip * new Transform3D(new Basis(Vector3.Up, Mathf.Pi * 0.5f), new(-0.07f, 0f, 0.08f));
        Vector3 way = Classes.Self.Facing;
        var up = new Transform3D(Basis.LookingAt(way), grip.Origin + way * 0.07f);
        _disc.GlobalTransform = flat.InterpolateWith(up, Mathf.SmoothStep(0f, 1f, _ahead));
    }

    // Its face toward -Z
    public static Node3D Make()
    {
        var root = new Node3D();
        Material steel = CombatFx.Matt(new(0.7f, 0.73f, 0.76f), 0.7f), mint = CombatFx.Matt(new(0.45f, 0.86f, 0.66f)), pale = CombatFx.Matt(new(0.9f, 0.95f, 0.9f)), wood = CombatFx.Matt(new(0.36f, 0.22f, 0.12f));
        void Plate(float radius, float thick, float z, Material paint) => root.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = radius, BottomRadius = radius, Height = thick, RadialSegments = 20, Rings = 1 }, paint, new(0f, 0f, z), new(90f, 0f, 0f)));
        Plate(Radius, 0.03f, 0f, steel);
        Plate(Radius - 0.035f, 0.012f, -0.017f, mint);
        Plate(0.2f, 0.012f, -0.022f, pale);
        Plate(0.15f, 0.012f, -0.027f, mint);
        Plate(Radius - 0.03f, 0.01f, 0.018f, wood);
        root.AddChild(CombatFx.Shape(new SphereMesh { Radius = 0.085f, Height = 0.12f, RadialSegments = 12, Rings = 6 }, steel, new(0f, 0f, -0.03f), new(90f, 0f, 0f)));
        root.AddChild(CombatFx.Shape(new BoxMesh { Size = new(0.03f, 0.2f, 0.03f) }, wood, new(0f, 0f, 0.05f)));
        return root;
    }
}
