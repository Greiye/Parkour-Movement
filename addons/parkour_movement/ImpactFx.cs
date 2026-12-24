using Godot;

namespace ParkourMovement;

// What a hit on the ground or a wall does around the character: dust, a camera knock and controller rumble.
[GlobalClass]
public partial class ImpactFx : Node3D
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public ParkourCamera Camera { get; set; }          // optional
    [Export] public bool Dust { get; set; } = true;
    [Export] public bool Shake { get; set; } = true;            // camera and controller

    public int Puffs { get; private set; }

    private CpuParticles3D _skid;

    private static CpuParticles3D Cloud(int amount, float life) => new()
    {
        Emitting = false, Amount = amount, Lifetime = life, Direction = Vector3.Up, Spread = 80f, Gravity = Vector3.Up * 0.3f,
        InitialVelocityMin = 0.4f, InitialVelocityMax = 1.3f, DampingMin = 1.5f, DampingMax = 2.5f, ScaleAmountMin = 0.6f, ScaleAmountMax = 1.6f,
        EmissionShape = CpuParticles3D.EmissionShapeEnum.Sphere, EmissionSphereRadius = 0.18f,
        ColorRamp = new Gradient { Colors = new[] { new Color(0.75f, 0.72f, 0.66f, 0.32f), new Color(0.75f, 0.72f, 0.66f, 0f) }, Offsets = new[] { 0f, 1f } },
        Mesh = new SphereMesh
        {
            Radius = 0.07f, Height = 0.14f, RadialSegments = 8, Rings = 4,
            Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, Transparency = BaseMaterial3D.TransparencyEnum.Alpha },
        },
        CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
    };

    public override void _Ready()
    {
        TopLevel = true;
        AddChild(_skid = Cloud(24, 0.6f));
        Motor.Landed += hard => { if (hard < 0.25f) return; Puff(Feet, hard); Knock(hard * 0.8f); };
        Motor.Crashed += () => { Puff(Feet + Vector3.Up, 0.5f); Knock(1f); };
        Motor.Rolled += () => Knock(0.25f);
        Motor.Braced += () => Knock(0.2f);
        Motor.LedgeGrabbed += () => Knock(0.2f);
        Motor.WallKicked += () => Puff(Feet + Vector3.Up * 0.3f, 0.2f);
    }

    private Vector3 Feet => Motor.Body.GlobalPosition + Vector3.Up * 0.08f;

    public override void _Process(double delta)
    {
        bool scraping = Dust && Motor.Body.IsOnFloor() && ((Motor.IsSkidding && Motor.SkidProgress < 0.7f) || Motor.IsSliding);
        if (scraping) _skid.GlobalPosition = Feet + (Motor.IsSkidding ? Motor.SkidDirection * 0.45f : Vector3.Zero);
        _skid.Emitting = scraping;
    }

    private void Puff(Vector3 at, float hard)
    {
        if (!Dust) return;
        Puffs++;
        var cloud = Cloud(8 + (int)(22f * hard), 0.7f);
        (cloud.OneShot, cloud.Explosiveness) = (true, 0.95f);
        (cloud.InitialVelocityMin, cloud.InitialVelocityMax) = (0.8f, 1.2f + 2f * hard);
        AddChild(cloud);
        cloud.GlobalPosition = at;
        cloud.Emitting = true;
        cloud.CreateTween().TweenCallback(Callable.From(cloud.QueueFree)).SetDelay(1.0);
    }

    private void Knock(float hard) => Knock(hard, hard);

    public void Knock(float shake, float rumble)
    {
        if (!Shake) return;
        if (shake > 0f) Camera?.Knock(shake);
        if (rumble <= 0f) return;
        foreach (int pad in Input.GetConnectedJoypads()) Input.StartJoyVibration(pad, Mathf.Min(0.5f * rumble, 1f), Mathf.Min(0.6f * rumble, 1f), 0.08f + 0.12f * rumble);
    }
}
