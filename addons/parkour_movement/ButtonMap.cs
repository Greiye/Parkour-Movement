using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourMovement;

// When an action is listened for. Two that never are at the same time may share a button.
[Flags]
public enum ButtonUse { Plain = 1, ClassMoving = 2, ClassFighting = 4, Limbs = 8, Always = Plain | ClassMoving | ClassFighting | Limbs }

// Changes the buttons of Godot's input actions while the game runs, for the pad and for keys and mouse apart. Knows any action by itself,
// from the project or added later. The changes last until the game is closed; Changes and Set are enough for a game that wants to keep them.
public static class ButtonMap
{
    // Always the way into the pause menu, so nothing else can have them
    public static readonly Key MenuKey = Key.Escape;
    public static readonly JoyButton MenuButton = JoyButton.Start;

    public static int Version { get; private set; }         // goes up with every change

    private static readonly Dictionary<string, InputEvent[]> _defaults = new();
    private static readonly Dictionary<string, string> _leaders = new();
    private static readonly Dictionary<string, ButtonUse> _uses = new();

    // Every action a player could rebind. One that follows another, or came without any button, isn't
    public static IEnumerable<string> Actions
    {
        get { Notice(); return _defaults.Where(d => d.Value.Length > 0 && !_leaders.ContainsKey(d.Key) && InputMap.HasAction(d.Key)).Select(d => d.Key); }
    }

    // Always, unless told otherwise
    public static void Use(string action, ButtonUse use) => _uses[action] = use;

    // Adds an action that has the same buttons as another, now and after every change
    public static void Follow(string action, string leader)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action, InputMap.ActionGetDeadzone(leader));
        _leaders[action] = leader;
        Copy(leader, action);
    }

    public static InputEvent[] Of(string action, bool pad) => InputMap.HasAction(action) ? InputMap.ActionGetEvents(action).Where(e => IsPad(e) == pad).ToArray() : [];

    public static bool IsChanged(string action, bool pad)
    {
        Notice();
        return _defaults.TryGetValue(action, out var before) && !before.Where(e => IsPad(e) == pad).Select(Code).ToHashSet().SetEquals(Of(action, pad).Select(Code));
    }

    // Null when it isn't a press of something that can be bound. A stick or trigger counts once it is most of the way
    public static InputEvent Pressed(InputEvent e) => e switch
    {
        InputEventKey { Pressed: true, Echo: false } k when Physical(k) is not (Key.None or Key.Escape) => new InputEventKey { PhysicalKeycode = Physical(k), Device = -1 },
        InputEventMouseButton { Pressed: true } m => new InputEventMouseButton { ButtonIndex = m.ButtonIndex, Device = -1 },
        InputEventJoypadButton { Pressed: true } b when b.ButtonIndex != MenuButton => new InputEventJoypadButton { ButtonIndex = b.ButtonIndex, Device = -1 },
        InputEventJoypadMotion { AxisValue: > 0.6f or < -0.6f } a => new InputEventJoypadMotion { Axis = a.Axis, AxisValue = Mathf.Sign(a.AxisValue), Device = -1 },
        _ => null,
    };

    // Gives an action this button, in place of what it had on that device. Whoever used the button at the same time gets the old one, so
    // two buttons trade places as far as they must. Returns the others that moved.
    public static string[] Set(string action, InputEvent to)
    {
        Notice();
        bool pad = IsPad(to);
        string code = Code(to);
        var old = Of(action, pad).FirstOrDefault(e => Code(e) != code);
        bool had = Of(action, pad).Any(e => Code(e) == code);
        var moved = new List<string>();
        if (!had)
        {
            var (here, there) = (old == null ? [] : Holding(old), Holding(to));
            var (look, next) = (new Queue<(string Name, bool Here)>([(action, true)]), new HashSet<string> { action });
            while (look.TryDequeue(out var one))
                foreach (string other in one.Here ? there : here)
                    if (Clash(one.Name, other, pad) && next.Add(other)) look.Enqueue((other, !one.Here));
            foreach (string other in next)
            {
                if (other == action) continue;
                bool wasHere = here.Contains(other);
                Replace(other, wasHere ? old : to, wasHere ? to : old);
                moved.Add(other);
            }
        }
        foreach (var e in Of(action, pad)) InputMap.ActionEraseEvent(action, e);
        InputMap.ActionAddEvent(action, Fresh(to));
        Changed(moved.Append(action));
        return [.. moved];
    }

    public static void Reset() => Restore(new Dictionary<string, InputEvent[]>());

    // Every action back to the buttons it came with, then the given ones laid over them. Actions
    // not named keep their defaults; names that aren't actions are ignored. For a game keeping
    // bindings between runs: BindingCodes out, FromCode back in.
    public static void Restore(IReadOnlyDictionary<string, InputEvent[]> saved)
    {
        Notice();
        foreach (string action in Actions.ToArray())
        {
            InputMap.ActionEraseEvents(action);
            foreach (var e in saved.TryGetValue(action, out var events) ? events : _defaults[action])
                InputMap.ActionAddEvent(action, Fresh(e));
        }
        Changed(Actions.ToArray());
    }

    // An action's buttons as plain strings a config file can hold: "key E", "mouse Left",
    // "button X", "axis LeftX -1"
    public static string[] BindingCodes(string action) =>
        InputMap.HasAction(action) ? [.. InputMap.ActionGetEvents(action).Select(Code)] : [];

    // Null for a code this build doesn't know
    public static InputEvent FromCode(string code)
    {
        var parts = code.Split(' ');
        return parts switch
        {
            ["key", var key] when Enum.TryParse<Key>(key, out var k) && k is not (Key.None or Key.Escape)
                => new InputEventKey { PhysicalKeycode = k, Device = -1 },
            ["mouse", var mouse] when Enum.TryParse<MouseButton>(mouse, out var m)
                => new InputEventMouseButton { ButtonIndex = m, Device = -1 },
            ["button", var button] when Enum.TryParse<JoyButton>(button, out var b) && b != MenuButton
                => new InputEventJoypadButton { ButtonIndex = b, Device = -1 },
            ["axis", var axis, var sign] when Enum.TryParse<JoyAxis>(axis, out var a) && float.TryParse(sign, out var s)
                => new InputEventJoypadMotion { Axis = a, AxisValue = Mathf.Sign(s), Device = -1 },
            _ => null,
        };
    }

    // Would one button do both at once? Those that share one from the start are meant to
    public static bool Clash(string a, string b, bool pad)
    {
        if (a == b || (_uses.GetValueOrDefault(a, ButtonUse.Always) & _uses.GetValueOrDefault(b, ButtonUse.Always)) == 0) return false;
        return !_defaults[a].Where(e => IsPad(e) == pad).Select(Code).Intersect(_defaults[b].Select(Code)).Any();
    }

    // True once per press. An event of a trigger or stick says it is pressed again and again
    public static bool Hit(InputEvent e, StringName action) => e is InputEventJoypadMotion ? e.IsActionPressed(action) && Input.IsActionJustPressedByEvent(action, e) : e.IsActionPressed(action);

    public static bool Share(string a, string b, InputEvent e) => InputMap.HasAction(a) && InputMap.HasAction(b) && e.IsAction(a) && e.IsAction(b);

    // "" when it has none there
    public static string Name(string action, bool pad) => string.Join(" or ", Of(action, pad).Select(Name));

    public static string Name(InputEvent e) => e switch
    {
        InputEventJoypadButton b => PadButtons.Name(b.ButtonIndex),
        InputEventJoypadMotion { Axis: JoyAxis.TriggerLeft } => "LT",
        InputEventJoypadMotion { Axis: JoyAxis.TriggerRight } => "RT",
        InputEventJoypadMotion m => $"{(m.Axis is JoyAxis.LeftX or JoyAxis.LeftY ? "L" : "R")} stick {(m.Axis is JoyAxis.LeftX or JoyAxis.RightX ? m.AxisValue < 0f ? "left" : "right" : m.AxisValue < 0f ? "up" : "down")}",
        InputEventMouseButton m => m.ButtonIndex switch
        {
            MouseButton.WheelUp => "Wheel up", MouseButton.WheelDown => "Wheel down", MouseButton.WheelLeft => "Wheel left", MouseButton.WheelRight => "Wheel right",
            MouseButton.Xbutton1 => "Mouse 4", MouseButton.Xbutton2 => "Mouse 5", _ => $"{m.ButtonIndex} mouse",
        },
        InputEventKey k => Physical(k) switch { Key.Bracketleft => "[", Key.Bracketright => "]", Key.Escape => "Esc", var key => OS.GetKeycodeString(key) },
        _ => "",
    };

    private static bool IsPad(InputEvent e) => e is InputEventJoypadButton or InputEventJoypadMotion;
    private static Key Physical(InputEventKey k) => k.PhysicalKeycode != Key.None ? k.PhysicalKeycode : k.Keycode;

    private static string Code(InputEvent e) => e switch
    {
        InputEventJoypadButton b => $"button {b.ButtonIndex}", InputEventJoypadMotion m => $"axis {m.Axis} {Mathf.Sign(m.AxisValue)}",
        InputEventMouseButton m => $"mouse {m.ButtonIndex}", InputEventKey k => $"key {Physical(k)}", _ => e.AsText(),
    };

    private static InputEvent Fresh(InputEvent e) => (InputEvent)e.Duplicate();

    private static string[] Holding(InputEvent e) => Actions.Where(a => Of(a, IsPad(e)).Any(o => Code(o) == Code(e))).ToArray();

    // Remembers how each action came
    private static void Notice()
    {
        foreach (string action in InputMap.GetActions().Select(a => a.ToString()))
            if (!action.StartsWith("ui_") && !_defaults.ContainsKey(action)) _defaults[action] = [.. InputMap.ActionGetEvents(action).Select(Fresh)];
    }

    private static void Replace(string action, InputEvent from, InputEvent to)
    {
        foreach (var e in Of(action, IsPad(from ?? to))) if (Code(e) == Code(from)) InputMap.ActionEraseEvent(action, e);
        if (to != null) InputMap.ActionAddEvent(action, Fresh(to));
    }

    private static void Copy(string from, string to)
    {
        InputMap.ActionEraseEvents(to);
        foreach (var e in InputMap.ActionGetEvents(from)) InputMap.ActionAddEvent(to, Fresh(e));
    }

    private static void Changed(IEnumerable<string> actions)
    {
        var all = actions.ToHashSet();
        foreach (var (follower, leader) in _leaders) if (all.Contains(leader) && InputMap.HasAction(follower)) Copy(leader, follower);
        // A button held through the change would stay down for good
        foreach (string action in all.Concat(_leaders.Where(l => all.Contains(l.Value)).Select(l => l.Key))) if (InputMap.HasAction(action)) Input.ActionRelease(action);
        Version++;
    }
}
