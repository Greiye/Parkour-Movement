using Godot;

namespace ParkourMovement;

// Built-in look for ParkourMotor's magic: a burst with a flash and an expanding ring, plus a trail of
// sparks while magic is carrying the character. Everything is made in code, so there are no assets to copy.
[GlobalClass]
public partial class MagicVfx : Node3D
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public Color CoreColor { get; set; } = new(0.55f, 0.85f, 1f);
    [Export] public Color EdgeColor { get; set; } = new(0.55f, 0.25f, 1f);
    [Export] public float Height { get; set; } = 1f;     // centre of the effect above the body's origin

    public int Bursts { get; private set; }
    public bool IsTrailing => _trail.Emitting;

    private CpuParticles3D _burst, _trail;
    private OmniLight3D _light;
    private float _ringTimer;
    private float _afterglow;

    public override void _Ready()
    {
        TopLevel = true;
        _burst = Sparks(48, 0.5f, 0.16f);
        _burst.OneShot = true;
        _burst.Explosiveness = 0.95f;
        _burst.Spread = 40f;
        _burst.InitialVelocityMin = 2f;
        _burst.InitialVelocityMax = 7f;
        _trail = Sparks(140, 0.6f, 0.14f);
        _trail.Spread = 180f;
        _trail.InitialVelocityMin = 0.1f;
        _trail.InitialVelocityMax = 0.8f;
        _trail.EmissionShape = CpuParticles3D.EmissionShapeEnum.Box;
        _trail.EmissionBoxExtents = new Vector3(0.25f, 0.75f, 0.25f);
        _light = new OmniLight3D { LightColor = CoreColor, LightEnergy = 0f, OmniRange = 6f, Position = Vector3.Up * 1.3f }; // above the head: inside the body it leaves a dark spot
        AddChild(_light);
        Motor.MagicBurst += Burst;
    }

    private CpuParticles3D Sparks(int amount, float life, float size)
    {
        var glow = new GradientTexture2D
        {
            Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f), Width = 32, Height = 32,
            Gradient = new Gradient { Offsets = new[] { 0f, 0.35f, 1f }, Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0.5f), new Color(1f, 1f, 1f, 0f) } },
        };
        var material = Glow();
        material.AlbedoTexture = glow;
        material.BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles;
        material.BillboardKeepScale = true; // otherwise sparks not spawned yet show as a black spot
        var fade = new Curve();
        fade.AddPoint(new Vector2(0f, 1f));
        fade.AddPoint(new Vector2(1f, 0f));
        var p = new CpuParticles3D
        {
            Emitting = false, Amount = amount, Lifetime = life, LocalCoords = false, Gravity = Vector3.Zero, DampingMin = 4f, DampingMax = 8f,
            Mesh = new QuadMesh { Size = Vector2.One * size, Material = material }, ScaleAmountMin = 0.5f, ScaleAmountMax = 1.6f, ScaleAmountCurve = fade,
            ColorRamp = new Gradient { Offsets = new[] { 0f, 0.4f, 1f }, Colors = new[] { Colors.White, CoreColor, new Color(EdgeColor, 0f) } },
        };
        AddChild(p);
        return p;
    }

    private static StandardMaterial3D Glow() => new()
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
    };

    private void Burst(Vector3 dir)
    {
        Bursts++;
        Follow();
        _burst.Direction = -dir;
        _burst.Restart();
        _light.LightEnergy = 5f;
        Ring(GlobalPosition, dir, 1.1f);
    }

    // A ring of light facing along dir that grows and fades.
    private void Ring(Vector3 at, Vector3 dir, float size)
    {
        var material = Glow();
        material.AlbedoColor = CoreColor;
        var ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.9f, OuterRadius = 1f, Material = material }, TopLevel = true,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        };
        AddChild(ring);
        ring.GlobalTransform = new Transform3D(new Basis(new Quaternion(Vector3.Up, dir.Normalized())).Scaled(Vector3.One * 0.15f), at);
        var tween = ring.CreateTween().SetParallel();
        tween.TweenProperty(ring, "scale", Vector3.One * size, 0.4f).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.Out);
        tween.TweenProperty(material, "albedo_color", new Color(EdgeColor, 0f), 0.4f);
        tween.Chain().TweenCallback(Callable.From(ring.QueueFree));
    }

    private void Follow() => GlobalPosition = Motor.Body.GlobalPosition + Vector3.Up * Height;

    public override void _Process(double delta)
    {
        Follow();
        bool active = Motor.IsMagicActive;
        _afterglow = active ? 0.25f : _afterglow - (float)delta;
        _trail.Emitting = _afterglow > 0f;
        _light.LightEnergy = Mathf.MoveToward(_light.LightEnergy, active ? 1.5f : 0f, (float)delta * 14f);

        // Glowing footprints of light along a magic wall-run
        if (!Motor.IsWallRunning || !active) { _ringTimer = 0f; return; }
        if ((_ringTimer -= (float)delta) > 0f) return;
        _ringTimer = 0.16f;
        Ring(Motor.Body.GlobalPosition + Vector3.Up * 0.25f - Motor.WallNormal * 0.35f, Motor.WallNormal, 0.4f);
    }
}
