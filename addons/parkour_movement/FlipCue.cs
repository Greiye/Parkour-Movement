using Godot;

namespace ParkourMovement;

// The quiet hint for landing a backflip: a thin ring on the ground closes in on the landing spot and
// brightens while a press counts. Optional; without it the timing works the same.
[GlobalClass]
public partial class FlipCue : Node3D
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public Color Color { get; set; } = new(1f, 0.95f, 0.85f);
    [Export] public float Opacity { get; set; } = 0.7f;
    [Export] public bool Rumble { get; set; } = true;       // a light tap on the gamepad as the window opens

    private MeshInstance3D _ring;
    private StandardMaterial3D _material;
    private float _glint;
    private bool _wasOpen;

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
        Motor.FlipTimed += () => _glint = 1f;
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
            _material.AlbedoColor = new Color(Color, Opacity * (open ? 1f : 0.45f * cue));
        }
        else
        {
            _ring.Scale = Vector3.One * Mathf.Lerp(0.75f, 0.4f, _glint);
            _material.AlbedoColor = new Color(Color, Opacity * _glint);
        }
    }
}
