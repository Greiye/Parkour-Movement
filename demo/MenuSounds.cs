using System.Collections.Generic;
using Godot;
using ParkourMovement;

// Clicks for menus. Hangs from the root, so that what a button does to the scene doesn't cut its own sound off.
public partial class MenuSounds : Node
{
    public static bool Enabled = true;
    public static string Last { get; private set; } = "";

    private static MenuSounds _one;
    private readonly Dictionary<string, AudioStreamRandomizer> _takes = new();
    private readonly AudioStreamPlayer[] _players = new AudioStreamPlayer[4];
    private int _next;
    private ulong _at;

    public override void _Ready()
    {
        AudioBuses.Ensure();
        ProcessMode = ProcessModeEnum.Always;
        for (int i = 0; i < _players.Length; i++) AddChild(_players[i] = new AudioStreamPlayer { VolumeDb = -4f, Bus = AudioBuses.Menu });
    }

    public override void _ExitTree() => _one = null;

    // "move", "pick", "change", "back", "open" or "close"
    public static void Play(Node from, string name)
    {
        if (!Enabled || !from.IsInsideTree()) return;
        if (_one == null) from.GetTree().Root.CallDeferred(Node.MethodName.AddChild, _one = new MenuSounds { Name = "MenuSounds" });
        Callable.From(() => _one?.Sound(name)).CallDeferred();
    }

    // Every button, list and slider under this one. Call it once they are all there
    public static void Hear(Node menu)
    {
        foreach (var node in menu.FindChildren("*", "Control", true, false))
        {
            var control = (Control)node;
            if (control.FocusMode != Control.FocusModeEnum.None) control.FocusEntered += () => { if (control.IsVisibleInTree()) Play(control, "move"); };
            if (control is OptionButton list) list.ItemSelected += _ => Play(control, "change");
            else if (control is BaseButton button) button.Pressed += () => Play(control, button.ToggleMode ? "change" : "pick");
            else if (control is Slider slider) slider.ValueChanged += _ => { if (slider.HasFocus()) Play(control, "change"); };
        }
    }

    private void Sound(string name)
    {
        // Picking something also moves to it: the louder one is enough
        ulong now = Time.GetTicksMsec();
        if (name is "move" or "change" && now - _at < 40) return;
        _at = now;
        Last = name;
        if (!_takes.TryGetValue(name, out var takes))
        {
            _takes[name] = takes = new AudioStreamRandomizer { RandomPitch = 1.03f };
            for (int i = 1; ResourceLoader.Exists($"res://demo/sounds/ui/{name}_{i:00}.wav"); i++) takes.AddStream(-1, GD.Load<AudioStream>($"res://demo/sounds/ui/{name}_{i:00}.wav"));
        }
        var player = _players[_next = (_next + 1) % _players.Length];
        player.Stream = takes;
        player.Play();
    }
}
