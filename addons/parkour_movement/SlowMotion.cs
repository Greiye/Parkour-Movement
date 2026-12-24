using Godot;

namespace ParkourMovement;

// Eases the whole game into slow motion and back when its action is pressed, and stops it for an instant when something lands.
public partial class SlowMotion : Node
{
    [Export] public StringName Action { get; set; } = "slowmo";
    // How fast the game runs in slow motion: 0.35 = 35% speed. Takes effect at once.
    [Export]
    public float Scale
    {
        get => _scale;
        set { _scale = Mathf.Clamp(value, 0.05f, 1f); if (_blend > 0f) Apply(); }
    }
    [Export] public float EaseTime { get; set; } = 0.25f;       // real seconds

    // Turn off to disable the button; also ends slow motion that is running
    [Export]
    public bool Allowed
    {
        get => _allowed;
        set { _allowed = value; if (!value) IsSlow = false; }
    }

    public bool IsSlow { get; set; }

    [Export] public float FreezeScale { get; set; } = 0.03f;
    public bool IsFrozen { get; private set; }
    public float Real { get; private set; }                     // seconds the last frame took, whatever the game's speed

    private bool _allowed = true;
    private float _blend;
    private float _scale = 0.35f;
    private float _freeze;

    // For this many real seconds, from the next frame. The longest one asked for counts.
    public void Freeze(float seconds) => _freeze = Mathf.Max(_freeze, seconds);

    public override void _Process(double delta)
    {
        if (Allowed && InputMap.HasAction(Action) && Input.IsActionJustPressed(Action)) IsSlow = !IsSlow;
        float real = Real = (float)(delta / Engine.TimeScale);
        if (IsFrozen) _freeze = Mathf.Max(0f, _freeze - real);
        if (_blend == (IsSlow ? 1f : 0f) && IsFrozen == _freeze > 0f) return;
        IsFrozen = _freeze > 0f;
        _blend = Mathf.MoveToward(_blend, IsSlow ? 1f : 0f, real / Mathf.Max(EaseTime, 0.01f));
        Apply();
    }

    private void Apply() => Engine.TimeScale = IsFrozen ? FreezeScale : Mathf.Lerp(1f, Scale, _blend * _blend * (3f - 2f * _blend));

    // A menu mustn't open into it
    public override void _Notification(int what)
    {
        if (what != NotificationPaused || !IsFrozen) return;
        (IsFrozen, _freeze) = (false, 0f);
        Apply();
    }

    public override void _ExitTree() => Engine.TimeScale = 1f;
}
