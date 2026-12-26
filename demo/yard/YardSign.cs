using System.Collections.Generic;
using Godot;

// Shared procedural primitives and signage for the stat test yard. Everything is a scaled unit mesh
// with a cached material, so the whole yard is a handful of draw calls and no imported assets.
// Numbers are carved on signs here on purpose: the yard is a ruler (locked decision 6); the dungeon
// gets tier marks only.
public static class YardSign
{
    // Palette: weathered wood, stone, painted marks. Kept muted so the colored pass/fail marks read.
    public static readonly Color Wood = new(0.42f, 0.30f, 0.19f);
    public static readonly Color WoodDark = new(0.30f, 0.21f, 0.13f);
    public static readonly Color Stone = new(0.45f, 0.45f, 0.47f);
    public static readonly Color StoneDark = new(0.33f, 0.33f, 0.35f);
    public static readonly Color Ground = new(0.36f, 0.34f, 0.30f);
    public static readonly Color Paint = new(0.85f, 0.80f, 0.62f);       // chalk/paint marks
    public static readonly Color Pass = new(0.45f, 0.85f, 0.45f);
    public static readonly Color Fail = new(0.90f, 0.40f, 0.35f);
    public static readonly Color Brass = new(0.72f, 0.58f, 0.28f);

    private static readonly Dictionary<Color, StandardMaterial3D> Materials = new();
    private static BoxMesh _unitBox;
    private static SphereMesh _unitSphere;
    private static CylinderMesh _unitCylinder;

    public static StandardMaterial3D Mat(Color color)
    {
        if (!Materials.TryGetValue(color, out var mat))
            Materials[color] = mat = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.9f };
        return mat;
    }

    private static BoxMesh UnitBox => _unitBox ??= new BoxMesh { Size = Vector3.One };
    private static SphereMesh UnitSphere => _unitSphere ??= new SphereMesh { Radius = 0.5f, Height = 1f, RadialSegments = 16, Rings = 10 };
    private static CylinderMesh UnitCylinder => _unitCylinder ??= new CylinderMesh { TopRadius = 0.5f, BottomRadius = 0.5f, Height = 1f, RadialSegments = 14 };

    // A box centered at pos. Collide adds a matching static body so pedestals and posts are solid.
    public static MeshInstance3D Box(Node3D parent, Vector3 pos, Vector3 size, Color color, bool collide = false)
    {
        var mesh = new MeshInstance3D { Mesh = UnitBox, Position = pos, Scale = size, MaterialOverride = Mat(color) };
        parent.AddChild(mesh);
        if (collide) Collide(parent, pos, new BoxShape3D { Size = size });
        return mesh;
    }

    // A sphere of the given radius centered at pos. Scripted props (boulders) never collide: the yard
    // moves them itself and physics must not argue.
    public static MeshInstance3D Sphere(Node3D parent, Vector3 pos, float radius, Color color)
    {
        var mesh = new MeshInstance3D
        {
            Mesh = UnitSphere, Position = pos, Scale = Vector3.One * (radius * 2f), MaterialOverride = Mat(color),
        };
        parent.AddChild(mesh);
        return mesh;
    }

    // A cylinder along Y by default; pass a rotation (e.g. Z by Pi/2) for the hang bar.
    public static MeshInstance3D Cylinder(Node3D parent, Vector3 pos, float radius, float height, Color color,
        bool collide = false, Vector3 rotation = default)
    {
        var mesh = new MeshInstance3D
        {
            Mesh = UnitCylinder, Position = pos, Rotation = rotation,
            Scale = new Vector3(radius * 2f, height, radius * 2f), MaterialOverride = Mat(color),
        };
        parent.AddChild(mesh);
        if (collide) Collide(parent, pos, new CylinderShape3D { Radius = radius, Height = height }, rotation);
        return mesh;
    }

    private static void Collide(Node3D parent, Vector3 pos, Shape3D shape, Vector3 rotation = default)
    {
        var body = new StaticBody3D { Position = pos, Rotation = rotation };
        body.AddChild(new CollisionShape3D { Shape = shape });
        parent.AddChild(body);
    }

    // A wooden post from the ground up to height, centered at (pos.X, pos.Z).
    public static void Post(Node3D parent, Vector3 pos, float height, Color color = default)
    {
        if (color == default) color = WoodDark;
        Box(parent, new Vector3(pos.X, height * 0.5f, pos.Z), new Vector3(0.14f, height, 0.14f), color, collide: true);
    }

    // A billboarded carved sign. Returns the label so stations can rewrite it when stats change.
    public static Label3D Sign(Node3D parent, Vector3 pos, string text, int fontSize = 44, Color color = default)
    {
        if (color == default) color = Colors.White;
        var label = new Label3D
        {
            Text = text,
            Position = pos,
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            PixelSize = 0.004f,
            FontSize = fontSize,
            OutlineSize = 10,
            Modulate = color,
            HorizontalAlignment = HorizontalAlignment.Center,
        };
        parent.AddChild(label);
        return label;
    }

    // A pedestal: stone column with a wooden cap, top at height. The thing on it sits at pos + up*height.
    public static void Pedestal(Node3D parent, Vector3 pos, float height = 1f)
    {
        Box(parent, new Vector3(pos.X, height * 0.5f, pos.Z), new Vector3(0.55f, height, 0.55f), Stone, collide: true);
        Box(parent, new Vector3(pos.X, height + 0.04f, pos.Z), new Vector3(0.75f, 0.08f, 0.75f), Wood, collide: true);
    }

    // A flat painted disc on the ground marking where to stand.
    public static void StandMark(Node3D parent, Vector3 pos, Color color = default)
    {
        if (color == default) color = Paint;
        Cylinder(parent, new Vector3(pos.X, 0.015f, pos.Z), 0.55f, 0.03f, color);
    }
}
