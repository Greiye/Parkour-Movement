using Godot;

namespace ParkourClasses;

// Light for combat, all of it made in code: rings, sparks, beams and glowing shapes. Each is a child of the given node and removes itself.
public static class CombatFx
{
    public static readonly Color Fire = new(1f, 0.45f, 0.12f), Frost = new(0.45f, 0.8f, 1f), Wind = new(0.75f, 1f, 0.85f), Stone = new(0.75f, 0.6f, 0.4f), Arcane = new(0.7f, 0.4f, 1f),
        Life = new(0.45f, 1f, 0.5f), Gold = new(1f, 0.82f, 0.35f), Blood = new(1f, 0.25f, 0.25f), Steel = new(0.85f, 0.9f, 1f);

    private static GradientTexture2D _dot;

    public static StandardMaterial3D Glow(Color color) => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, AlbedoColor = color,
        VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    public static StandardMaterial3D Matt(Color color, float metal = 0f) => new() { AlbedoColor = color, Roughness = 0.7f, Metallic = metal };

    public static MeshInstance3D Shape(Mesh mesh, Material paint, Vector3 at = default, Vector3 degrees = default)
        => new() { Mesh = mesh, MaterialOverride = paint, Position = at, RotationDegrees = degrees, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };

    public static Node3D Ball(Color color, float radius)
    {
        var ball = Shape(new SphereMesh { Radius = radius, Height = radius * 2f, RadialSegments = 12, Rings = 6 }, Glow(Colors.White.Lerp(color, 0.35f)));
        ball.AddChild(Shape(new SphereMesh { Radius = radius * 1.9f, Height = radius * 3.8f, RadialSegments = 12, Rings = 6 }, Glow(new Color(color, 0.35f))));
        return ball;
    }

    // A flat ring that grows to this radius and fades. Up is the way it faces.
    public static void Ring(Node host, Vector3 at, float radius, Color color, float seconds = 0.4f, Vector3? up = null)
    {
        if (!host.IsInsideTree()) return;
        var paint = Glow(color);
        var ring = Shape(new TorusMesh { InnerRadius = 0.92f, OuterRadius = 1f }, paint);
        ring.TopLevel = true;
        host.AddChild(ring);
        ring.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, (up ?? Vector3.Up).Normalized())).Scaled(Vector3.One * 0.1f), at);
        var tween = ring.CreateTween().SetParallel();
        tween.TweenProperty(ring, "scale", Vector3.One * radius, seconds).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(paint, "albedo_color", new Color(color, 0f), seconds).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.Chain().TweenCallback(Callable.From(ring.QueueFree));
    }

    public static void Burst(Node host, Vector3 at, Color color, int count = 24, float speed = 4f, float size = 0.12f, Vector3? way = null)
    {
        if (!host.IsInsideTree()) return;
        var sparks = Sparks(color, count, 0.45f, size);
        (sparks.OneShot, sparks.Explosiveness, sparks.TopLevel) = (true, 1f, true);
        (sparks.InitialVelocityMin, sparks.InitialVelocityMax) = (speed * 0.4f, speed);
        (sparks.Direction, sparks.Spread) = (way ?? Vector3.Up, way == null ? 180f : 30f);
        host.AddChild(sparks);
        sparks.GlobalPosition = at;
        sparks.Emitting = true;
        host.GetTree().CreateTimer(1.0, false).Timeout += () => { if (GodotObject.IsInstanceValid(sparks)) sparks.QueueFree(); };
    }

    // Sparks that keep coming while Emitting is on. They stay behind in the world.
    public static CpuParticles3D Sparks(Color color, int amount, float life, float size)
    {
        _dot ??= new GradientTexture2D
        {
            Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f), Width = 32, Height = 32,
            Gradient = new Gradient { Offsets = [0f, 0.35f, 1f], Colors = [Colors.White, new Color(1f, 1f, 1f, 0.5f), new Color(1f, 1f, 1f, 0f)] },
        };
        var paint = Glow(Colors.White);
        (paint.AlbedoTexture, paint.BillboardMode, paint.BillboardKeepScale) = (_dot, BaseMaterial3D.BillboardModeEnum.Particles, true);
        var fade = new Curve();
        fade.AddPoint(new Vector2(0f, 1f));
        fade.AddPoint(new Vector2(1f, 0f));
        return new CpuParticles3D
        {
            Emitting = false, Amount = amount, Lifetime = life, LocalCoords = false, Gravity = Vector3.Zero, DampingMin = 3f, DampingMax = 7f, Spread = 180f,
            InitialVelocityMin = 0.2f, InitialVelocityMax = 0.8f, Mesh = new QuadMesh { Size = Vector2.One * size, Material = paint }, ScaleAmountMin = 0.5f, ScaleAmountMax = 1.5f, ScaleAmountCurve = fade,
            ColorRamp = new Gradient { Offsets = [0f, 0.35f, 1f], Colors = [Colors.White, color, new Color(color, 0f)] },
        };
    }

    public static void Beam(Node host, Vector3 from, Vector3 to, Color color, float seconds = 0.25f, float width = 0.05f)
    {
        float length = from.DistanceTo(to);
        if (!host.IsInsideTree() || length < 0.05f) return;
        var paint = Glow(color);
        var beam = Shape(new CylinderMesh { TopRadius = width, BottomRadius = width, Height = length, RadialSegments = 6, Rings = 0 }, paint);
        beam.TopLevel = true;
        host.AddChild(beam);
        beam.GlobalTransform = Along(from, to);
        var tween = beam.CreateTween();
        tween.TweenProperty(paint, "albedo_color", new Color(color, 0f), seconds);
        tween.TweenCallback(Callable.From(beam.QueueFree));
    }

    // Halfway between the two, with Y from one to the other
    public static Transform3D Along(Vector3 from, Vector3 to)
    {
        Vector3 way = (to - from).Normalized();
        return new Transform3D(new Basis(way.Dot(Vector3.Down) > 0.999f ? new Quaternion(Vector3.Right, Mathf.Pi) : new Quaternion(Vector3.Up, way)), (from + to) * 0.5f);
    }
}
