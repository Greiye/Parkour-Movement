using Godot;

namespace ParkourClasses;

// A line with one end fast and the other in the Ranger's hand: the line itself, a ring just where it would be tied, and how it would
// run from there. Green when it would hold, red with the reason when it wouldn't.
public partial class LineInHand : Node3D
{
    private static readonly Color Good = new(0.35f, 1f, 0.4f, 0.85f), Bad = new(1f, 0.25f, 0.2f, 0.7f);
    private readonly StandardMaterial3D _paint = CombatFx.Glow(Good);
    private MeshInstance3D _held, _planned, _ring;
    private Label3D _why;

    public Vector3 RingAt => _ring.GlobalPosition;

    public override void _EnterTree()
    {
        if (_ring != null) return;
        MeshInstance3D Rope(float thick, Material paint) => CombatFx.Shape(new CylinderMesh { TopRadius = thick, BottomRadius = thick, Height = 1f, RadialSegments = 5, Rings = 1 }, paint);
        AddChild(_held = Rope(0.012f, CombatFx.Matt(new Color(0.55f, 0.75f, 0.4f))));
        AddChild(_planned = Rope(0.018f, _paint));
        AddChild(_ring = CombatFx.Shape(new TorusMesh { InnerRadius = 0.13f, OuterRadius = 0.17f, Rings = 24, RingSegments = 6 }, _paint));
        AddChild(_why = new Label3D { Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, PixelSize = 0.003f, FontSize = 36, OutlineSize = 10 });
    }

    public void Show(Vector3 hand, Vector3 far, Vector3 at, string why)
    {
        _paint.AlbedoColor = why == "" ? Good : Bad;
        Stretch(_held, hand, far);
        Stretch(_planned, at, far);
        _planned.Visible = why == "";
        _ring.GlobalPosition = at;
        _why.GlobalPosition = at + Vector3.Up * 0.25f;
        _why.Text = why;
    }

    private static void Stretch(Node3D rope, Vector3 from, Vector3 to)
    {
        Vector3 way = to - from;
        if (way.LengthSquared() < 0.001f) return;
        rope.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, way.Normalized())) * Basis.FromScale(new Vector3(1f, way.Length(), 1f)), from + way * 0.5f);
    }
}
