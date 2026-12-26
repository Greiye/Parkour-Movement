using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The pause menu's page for changing buttons: a line for each action with its key and its pad button. Pick one, then press what it should be.
// Actions that aren't listed here come under Other by themselves, so a new one needs nothing.
public partial class ButtonsPage : VBoxContainer
{
    private sealed record Line(string Heading, string Text, string Key, string Pad, ButtonUse Use = ButtonUse.Always);

    private const ButtonUse Parkour = ButtonUse.Plain | ButtonUse.ClassMoving, Climb = Parkour | ButtonUse.Limbs;

    private static readonly Line[] Lines =
    [
        One("Moving", "Forward", "forward"), One("Moving", "Backward", "backward"), One("Moving", "Left", "left"), One("Moving", "Right", "right"),
        One("Moving", "Jump, vault, climb", "jump", Climb), new("Moving", "Sprint", "sprint", "sprint_toggle"), One("Moving", "Walk", "walk"),
        One("Moving", "Dash", "dash", Parkour), One("Moving", "Crouch, slide, let go", "slide", Climb), One("Moving", "Flip", "flip", Parkour), One("Moving", "Mode: default, parkour, free-running", "freerun", Parkour), One("Moving", "Reload", DemoPlayer.ReloadAction, ButtonUse.Plain),
        One("Moving", "Go limp", "ragdoll", Climb), One("Moving", "Prone", "prone", Parkour), One("Moving", "Use a health kit", DemoPlayer.HealAction),
        One("Camera and screen", "Look up", "look_up"), One("Camera and screen", "Look down", "look_down"), One("Camera and screen", "Look left", "look_left"), One("Camera and screen", "Look right", "look_right"),
        One("Camera and screen", "Change the view", "camera_view"), One("Camera and screen", "Start over", "reset"), One("Camera and screen", "Slow motion", "slowmo"),
        One("Camera and screen", "Photo", CaptureTool.CaptureTool.PhotoAction), One("Camera and screen", "Record", CaptureTool.CaptureTool.RecordAction), One("Camera and screen", "Hide the text", CaptureTool.CaptureTool.HideAction),
        One("Camera and screen", "Agility up", "agility_up"), One("Camera and screen", "Agility down", "agility_down"),
        One("Weapons, without a class", "Attack", "attack", ButtonUse.Plain), One("Weapons, without a class", "Aim", "aim", ButtonUse.Plain), One("Weapons, without a class", "Next weapon", "weapon_next", ButtonUse.Plain),
        One("Weapons, without a class", "Pistol", "pistol", ButtonUse.Plain), One("Weapons, without a class", "Knife", "knife", ButtonUse.Plain), One("Weapons, without a class", "Hammer", "hammer", ButtonUse.Plain),
        One("Classes", "Lock on, draw weapons", ClassController.LockAction, ButtonUse.ClassMoving | ButtonUse.ClassFighting), One("Classes", "Sword", ClassController.SwordAction, ButtonUse.ClassMoving | ButtonUse.ClassFighting),
        .. Enum.GetValues<PadSlot>().Select((slot, i) => One("Classes", $"Class move {i + 1}", PadLayout.ActionOf(slot), slot is PadSlot.LT or PadSlot.RT ? ButtonUse.ClassMoving | ButtonUse.ClassFighting : ButtonUse.ClassFighting)),
        One("Classes", "Grappler: jerk with the mouse", "grap_jerk", ButtonUse.ClassFighting),
        One("Climbing by limb, and limp", "Left hand", "limb_left_hand", ButtonUse.Limbs), One("Climbing by limb, and limp", "Right hand", "limb_right_hand", ButtonUse.Limbs),
        One("Climbing by limb, and limp", "Left leg", "limb_left_leg", ButtonUse.Limbs), One("Climbing by limb, and limp", "Right leg", "limb_right_leg", ButtonUse.Limbs),
    ];

    private static Line One(string heading, string text, string action, ButtonUse use = ButtonUse.Always) => new(heading, text, action, action, use);

    public Func<ClassKit> Kit { get; set; }         // the class whose moves to name
    public Action Changed { get; set; }             // buttons or lines did
    public bool Listening => _cell != null;
    public string Said => _said.Text;

    private readonly Dictionary<Button, (Line Line, bool Pad)> _cells = new();
    private readonly List<(Label Label, PadSlot Slot)> _slots = new();
    private string[] _shown = [];
    private VBoxContainer _rows;
    private Button _reset, _cell;
    private Label _said;

    public override void _Ready()
    {
        AddChild(_said = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0f, 50f), VerticalAlignment = VerticalAlignment.Center, Modulate = new Color("#8fd0dc") });
        AddChild(_reset = new Button { Text = "Back to the usual buttons" });
        _reset.Pressed += () => { ButtonMap.Reset(); Say("All buttons are back as they came."); Changed?.Invoke(); };
        GrapplerKit.BindJerk();
        ClassController.BindSword();
        foreach (var line in Lines) { ButtonMap.Use(line.Key, line.Use); ButtonMap.Use(line.Pad, line.Use); }
        Hint();
        Sync();
    }

    public Button Cell(string action, bool pad) => _cells.FirstOrDefault(c => c.Value.Pad == pad && (pad ? c.Value.Line.Pad : c.Value.Line.Key) == action).Key;

    private void Say(string text) => _said.Text = text;
    private void Hint() => Say($"Pick a button and press the new one. {ButtonMap.Name("pause", false)} and {ButtonMap.Name("pause", true)} always open this menu.");

    public void Opened() { _cell = null; Hint(); Sync(); }

    // As bound now, with a line for whatever has been added
    public void Sync()
    {
        var known = Lines.SelectMany(l => new[] { l.Key, l.Pad }).ToHashSet();
        string[] actions = [.. ButtonMap.Actions];
        if (!actions.SequenceEqual(_shown))
        {
            _shown = actions;
            Lay([.. Lines.Where(l => actions.Contains(l.Key) || actions.Contains(l.Pad)),
                .. actions.Where(a => !known.Contains(a) && a != "pause").Select(a => One("Other", a.Replace('_', ' ').Capitalize().ToLower() is var name ? char.ToUpper(name[0]) + name[1..] : a, a))]);
        }
        foreach (var (cell, (line, pad)) in _cells)
        {
            string action = pad ? line.Pad : line.Key, name = ButtonMap.Name(action, pad);
            cell.Text = cell == _cell ? "Press..." : name == "" ? "-" : name;
            cell.Modulate = cell == _cell || ButtonMap.IsChanged(action, pad) ? new Color("#ffd479") : Colors.White;
        }
        var kit = Kit?.Invoke();
        foreach (var (label, slot) in _slots)
        {
            string does = kit?.Sheet.FirstOrDefault()?.TextOf(slot) ?? "";
            label.Text = $"Class move {(int)slot + 1}{(does == "" ? "" : $": {does.Split('.', ':', ',', '(')[0].Trim()}")}";
        }
    }

    private void Lay(Line[] lines)
    {
        if (_rows != null) { _rows.Hide(); _rows.QueueFree(); }
        AddChild(_rows = new VBoxContainer());
        _cells.Clear();
        _slots.Clear();
        foreach (var group in lines.GroupBy(l => l.Heading))
        {
            var head = new HBoxContainer();
            head.AddChild(Wide(new Label { Text = group.Key }, 1.5f));
            foreach (string device in new[] { "Keyboard, mouse", "Gamepad" }) head.AddChild(Wide(new Label { Text = device, HorizontalAlignment = HorizontalAlignment.Center }, 1f));
            head.Modulate = new Color("#8fd0dc");
            _rows.AddChild(head);
            foreach (var line in group)
            {
                var row = new HBoxContainer();
                var label = Wide(new Label { Text = line.Text, ClipText = true, TextOverrunBehavior = TextServer.OverrunBehavior.TrimEllipsis }, 1.5f);
                row.AddChild(label);
                foreach (bool pad in new[] { false, true })
                {
                    var cell = Wide(new Button { ClipText = true }, 1f);
                    cell.Pressed += () => Listen(cell);
                    _cells[cell] = (line, pad);
                    row.AddChild(cell);
                }
                foreach (var slot in Enum.GetValues<PadSlot>()) if (line.Key == PadLayout.ActionOf(slot)) _slots.Add((label, slot));
                _rows.AddChild(row);
            }
        }
    }

    private static T Wide<T>(T control, float share) where T : Control
    {
        (control.SizeFlagsHorizontal, control.SizeFlagsStretchRatio, control.CustomMinimumSize) = (SizeFlags.ExpandFill, share, new Vector2(1f, 0f));
        return control;
    }

    // Up and down stay among the keys or the pad's buttons, left from the keys goes back to the groups
    public void Chain(Control entry)
    {
        var rows = _cells.Keys.Chunk(2).ToArray();
        void Link(Control c, Control up, Control down, Control left, Control right)
            => (c.FocusNeighborTop, c.FocusNeighborBottom, c.FocusNeighborLeft, c.FocusNeighborRight) = (c.GetPathTo(up), c.GetPathTo(down), c.GetPathTo(left), c.GetPathTo(right));
        // Wrap: up from the reset lands on the last line, down from the last line back on the reset
        Link(_reset, rows[^1][0], rows[0][0], entry, _reset);
        for (int i = 0; i < rows.Length; i++)
            for (int side = 0; side < 2; side++)
                Link(rows[i][side], i == 0 ? _reset : rows[i - 1][side], i == rows.Length - 1 ? _reset : rows[i + 1][side], side == 0 ? entry : rows[i][0], rows[i][1]);
    }

    private void Listen(Button cell)
    {
        _cell = cell;
        var (line, pad) = _cells[cell];
        Say(pad ? $"{line.Text}: press a button, or push a stick or trigger, on the gamepad. {ButtonMap.Name("pause", true)} or any key leaves it as it is."
            : $"{line.Text}: press a key or a mouse button. {ButtonMap.Name("pause", false)} or the gamepad leaves it as it is.");
        Sync();
    }

    // Everything pressed while Listening comes here first
    public void Hear(InputEvent e)
    {
        if (_cell == null || e is InputEventMouseMotion || !(e.IsPressed() || e is InputEventJoypadMotion)) return;
        var (line, pad) = _cells[_cell];
        var to = ButtonMap.Pressed(e);
        bool fromPad = e is InputEventJoypadButton or InputEventJoypadMotion;
        if (to == null && e is InputEventJoypadMotion or InputEventKey { Echo: true }) return;     // not far enough yet, or the key that picked the line
        _cell = null;
        if (to == null || fromPad != pad) Hint();
        else
        {
            string action = pad ? line.Pad : line.Key;
            var moved = ButtonMap.Set(action, to);
            var others = moved.Select(a => (Name: _cells.Values.FirstOrDefault(c => c.Pad == pad && (pad ? c.Line.Pad : c.Line.Key) == a).Line?.Text.Split(',')[0] ?? a, Now: ButtonMap.Name(a, pad)));
            Say($"{line.Text} is on {ButtonMap.Name(to)}.{(moved.Length == 0 ? "" : $" Moved: {string.Join(", ", others.Select(o => $"{o.Name} to {(o.Now == "" ? "no button" : o.Now)}"))}.")}");
        }
        if (Changed != null) Changed(); else Sync();
    }
}
