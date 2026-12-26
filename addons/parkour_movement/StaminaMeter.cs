using Godot;

namespace ParkourMovement;

// A thin bar low on the screen, shown only while stamina is not full, unless told to stay: white, amber when low, red while out of breath.
[GlobalClass]
public partial class StaminaMeter : CanvasLayer
{
    [Export] public ParkourMotor Motor { get; set; }

    public bool Enabled { get; set; } = true;       // host can turn the bar off entirely (diegetic-only mode); it fades out
    public bool Always { get; set; }
    public bool Hidden { get; set; }
    public bool IsShown => _bar.Visible;

    private Control _bar;
    private float _fade;

    public override void _Ready()
    {
        AddChild(_bar = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false });
        _bar.Draw += Paint;
    }

    public override void _Process(double delta)
    {
        bool on = Enabled && Motor.UseStamina && !Hidden && (Always || Motor.Stamina < 0.98f);
        _fade = Mathf.MoveToward(_fade, on ? 1f : 0f, (float)delta * (on ? 5f : 1.5f));
        _bar.Visible = _fade > 0f;
        if (_bar.Visible) _bar.QueueRedraw();
    }

    private void Paint()
    {
        Vector2 view = _bar.GetViewportRect().Size, size = new(180f, 4f), at = new((view.X - size.X) * 0.5f, view.Y - 42f);
        Color color = Motor.IsWinded ? new Color(1f, 0.35f, 0.3f) : Motor.Stamina < 0.35f ? new Color(1f, 0.75f, 0.25f) : Colors.White;
        _bar.DrawRect(new Rect2(at - Vector2.One, size + Vector2.One * 2f), new Color(0f, 0f, 0f, 0.4f * _fade));
        _bar.DrawRect(new Rect2(at, new Vector2(size.X * Motor.Stamina, size.Y)), new Color(color, 0.9f * _fade));
    }
}
