using Godot;

namespace ParkourMovement;

// Eases the whole game into slow motion and back when its action is pressed.
public partial class SlowMotion : Node
{
    [Export] public StringName Action { get; set; } = "slowmo";
    [Export] public float Scale { get; set; } = 0.35f;
    [Export] public float EaseTime { get; set; } = 0.25f;       // real seconds

    // Turn off to disable the button; also ends slow motion that is running
    [Export]
    public bool Allowed
    {
        get => _allowed;
        set { _allowed = value; if (!value) IsSlow = false; }
    }

    public bool IsSlow { get; set; }

    private bool _allowed = true;
    private float _blend;

    public override void _Process(double delta)
    {
        if (Allowed && InputMap.HasAction(Action) && Input.IsActionJustPressed(Action)) IsSlow = !IsSlow;
        if (_blend == (IsSlow ? 1f : 0f)) return;
        float real = (float)(delta / Engine.TimeScale);
        _blend = Mathf.MoveToward(_blend, IsSlow ? 1f : 0f, real / Mathf.Max(EaseTime, 0.01f));
        Engine.TimeScale = Mathf.Lerp(1f, Scale, _blend * _blend * (3f - 2f * _blend));
    }

    public override void _ExitTree() => Engine.TimeScale = 1f;
}
