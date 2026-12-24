using System;
using Godot;

// What the campaign says on the screen: a line or two in the middle, the boss's health, and the end.
public partial class CampaignScreen : CanvasLayer
{
    public event Action Again;
    public bool Ended => _end.Visible;

    private Label _big, _small, _bossName, _score;
    private VBoxContainer _lines, _bar;
    private ProgressBar _health;
    private Control _end;
    private Button _again;
    private Tween _fade;

    public override void _Ready()
    {
        (Layer, ProcessMode) = (20, ProcessModeEnum.Always);
        AddChild(_lines = Column(0.1f));
        _lines.AddChild(_big = Line(44));
        _lines.AddChild(_small = Line(22));
        AddChild(_bar = Column(0.03f));
        _bar.AddChild(_bossName = Line(20));
        _health = new ProgressBar { CustomMinimumSize = new(460f, 16f), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, MaxValue = 1, Step = 0.001, ShowPercentage = false };
        _health.AddThemeStyleboxOverride("fill", new StyleBoxFlat { BgColor = new(0.75f, 0.12f, 0.08f) });
        _health.AddThemeStyleboxOverride("background", new StyleBoxFlat { BgColor = new(0.05f, 0.05f, 0.06f, 0.8f) });
        _bar.AddChild(_health);

        AddChild(_end = new ColorRect { Color = new(0.05f, 0.04f, 0.03f, 0.78f) });
        _end.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var middle = new CenterContainer();
        _end.AddChild(middle);
        middle.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var box = new VBoxContainer { CustomMinimumSize = new(420f, 0f) };
        box.AddThemeConstantOverride("separation", 12);
        middle.AddChild(box);
        var won = Line(60);
        (won.Text, won.Modulate) = ("You win", new(1f, 0.85f, 0.5f));
        box.AddChild(won);
        box.AddChild(_score = Line(20));
        _again = Choice(box, "Play again", () => { Reset(); Again?.Invoke(); });
        Choice(box, "Main menu", () => StartMenu.Back(GetTree()));
        Reset();
    }

    public void Reset()
    {
        bool ended = _end.Visible;
        _end.Visible = _bar.Visible = false;
        _fade?.Kill();
        _lines.Modulate = Colors.Transparent;
        if (!ended) return;
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    public void Say(string big, string small)
    {
        (_big.Text, _small.Text) = (big, small);
        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(_lines, "modulate", Colors.White, 0.2f);
        _fade.TweenInterval(2.4f);
        _fade.TweenProperty(_lines, "modulate", Colors.Transparent, 0.6f);
    }

    public void Boss(string name, float health)
    {
        _bar.Visible = name != null;
        (_bossName.Text, _health.Value) = (name ?? "", health);
    }

    // A moment to see him go down first
    public void Win(string line, float time, int beaten, int falls)
    {
        _score.Text = $"{line}\n\nTime {(int)time / 60}:{(int)time % 60:00}    Beaten {beaten}    Knocked out {falls}";
        _fade?.Kill();
        _fade = CreateTween();
        _fade.TweenProperty(_lines, "modulate", Colors.Transparent, 0.3f);
        _fade.TweenInterval(1.7f);
        _fade.TweenCallback(Callable.From(() =>
        {
            _bar.Visible = false;
            _end.Visible = true;
            GetTree().Paused = true;
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _again.GrabFocus();
        }));
    }

    // The pause menu waits until the end is answered
    public override void _Input(InputEvent e)
    {
        if (Ended && e.IsActionPressed("pause")) GetViewport().SetInputAsHandled();
    }

    private static VBoxContainer Column(float top)
    {
        var column = new VBoxContainer { AnchorRight = 1f, AnchorTop = top, AnchorBottom = top, MouseFilter = Control.MouseFilterEnum.Ignore };
        return column;
    }

    private static Label Line(int size)
    {
        var line = new Label { HorizontalAlignment = HorizontalAlignment.Center };
        line.AddThemeFontSizeOverride("font_size", size);
        line.AddThemeConstantOverride("outline_size", 8);
        line.AddThemeColorOverride("font_outline_color", Colors.Black);
        return line;
    }

    private static Button Choice(Container box, string text, Action act)
    {
        var button = new Button { Text = text };
        button.Pressed += act;
        box.AddChild(button);
        return button;
    }
}
