using Godot;

namespace ParkourMovement;

// The hint for landing a backflip: a ring on the ground closes in on the landing spot. Red, a press fails; white, it counts.
// Optional; without it the timing works the same.
[GlobalClass]
public partial class FlipCue : Node3D
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public Color Color { get; set; } = Colors.White;               // while a press counts
    [Export] public Color FailColor { get; set; } = new(1f, 0.12f, 0.1f);   // while it would be a mistake
    [Export] public float Opacity { get; set; } = 0.85f;
    [Export] public bool Rumble { get; set; } = true;       // a light tap on the gamepad as the window opens

    private MeshInstance3D _ring;
    private StandardMaterial3D _material;
    private float _glint;
    private bool _wasOpen, _missed;

    public override void _Ready()
    {
        TopLevel = true;
        _material = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
        };
        _ring = new MeshInstance3D
        {
            Mesh = new TorusMesh { InnerRadius = 0.95f, OuterRadius = 1f, Material = _material },
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off, Visible = false,
        };
        AddChild(_ring);
        Motor.FlipTimed += () => (_glint, _missed) = (1f, false);
        Motor.FlipBotched += () => (_glint, _missed) = (1f, true);
    }

    public override void _Process(double delta)
    {
        _glint = Mathf.MoveToward(_glint, 0f, (float)delta * 4f);
        float cue = Motor.LandingCue;
        bool open = Motor.IsLandingWindow;
        if (open && !_wasOpen && Rumble)
            foreach (int pad in Input.GetConnectedJoypads()) Input.StartJoyVibration(pad, 0.2f, 0f, 0.06f);
        _wasOpen = open;

        _ring.Visible = cue > 0f || _glint > 0f;
        if (cue > 0f)
        {
            GlobalPosition = Motor.LandingPoint + Vector3.Up * 0.03f;
            _ring.Scale = Vector3.One * Mathf.Lerp(1.1f, 0.4f, cue);
            _material.AlbedoColor = new Color(open ? Color : FailColor, Opacity * (open ? 1f : 0.35f + 0.4f * cue));
        }
        else
        {
            _ring.Scale = Vector3.One * Mathf.Lerp(0.75f, 0.4f, _glint);
            _material.AlbedoColor = new Color(_missed ? FailColor : Color, Opacity * _glint);
        }
    }
}
