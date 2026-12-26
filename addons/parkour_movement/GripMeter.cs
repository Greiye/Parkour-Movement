using Godot;

namespace ParkourMovement;

// A ring beside the hands that empties as the grip gives out: white, then amber, then a pulsing red.
[GlobalClass]
public partial class GripMeter : CanvasLayer
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public float Radius { get; set; } = 17f;
    [Export] public bool Rumble { get; set; } = true;

    public bool Enabled { get; set; } = true;       // host can hide the ring (diegetic-only mode); the rumble below still runs
    public bool IsShown => _dial.Visible;

    private Control _dial;
    private float _fade, _time, _buzz;

    public override void _Ready()
    {
        AddChild(_dial = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false });
        _dial.Draw += Paint;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        // A failing grip trembles in the gamepad whether or not the ring is shown
        if (Rumble && Motor.LimitedGrip && Motor.IsGripping && Motor.Grip < 0.3f && (_buzz -= dt) <= 0f)
        {
            _buzz = 0.25f;
            foreach (int pad in Input.GetConnectedJoypads()) Input.StartJoyVibration(pad, 0.3f * (1f - Motor.Grip / 0.3f), 0f, 0.12f);
        }
        bool on = Enabled && Motor.LimitedGrip && Motor.IsGripping;
        _fade = Mathf.MoveToward(_fade, on ? 1f : 0f, dt * (on ? 6f : 2.5f));
        _dial.Visible = _fade > 0f;
        if (!_dial.Visible) return;

        _time += dt;
        if (on)
        {
            var camera = GetViewport().GetCamera3D();
            Vector3 hands = Motor.IsHolding || Motor.IsLimbClimbing ? Motor.Body.GlobalPosition + Vector3.Up * 1.7f : Motor.LedgePoint;
            Vector2 view = GetViewport().GetVisibleRect().Size, at = view * 0.5f;
            if (camera != null && !camera.IsPositionBehind(hands)) at = camera.UnprojectPosition(hands + camera.GlobalBasis.X * 0.5f);
            Vector2 edge = (Vector2.One * 60f).Min(view * 0.5f);
            _dial.Position = at.Clamp(edge, view - edge);
        }
        _dial.QueueRedraw();
    }

    private void Paint()
    {
        float grip = Motor.Grip, low = Mathf.Clamp(1f - grip / 0.3f, 0f, 1f);
        float beat = low > 0f ? 0.5f + 0.5f * Mathf.Sin(_time * (8f + 10f * low)) : 0f;
        Color color = grip > 0.5f ? new Color(1f, 0.75f, 0.25f).Lerp(Colors.White, (grip - 0.5f) * 2f) : new Color(1f, 0.25f, 0.2f).Lerp(new Color(1f, 0.75f, 0.25f), grip * 2f);
        float radius = Radius * (1f + 0.15f * low * beat);
        _dial.DrawArc(Vector2.Zero, radius, 0f, Mathf.Tau, 48, new Color(0f, 0f, 0f, 0.45f * _fade), 8f, true);
        if (grip > 0.005f) _dial.DrawArc(Vector2.Zero, radius, -Mathf.Pi / 2f, -Mathf.Pi / 2f + Mathf.Tau * grip, 48, new Color(color, _fade), 5f, true);
    }
}
