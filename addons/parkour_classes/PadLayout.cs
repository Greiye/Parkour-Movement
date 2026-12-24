using Godot;
using ParkourMovement;

namespace ParkourClasses;

// The buttons a class may use, named as on an Xbox pad: X left, Y top, B right. The bottom one always jumps, R3 always locks on, and the D-pad, Start and Back are never a class's, but for the D-pad while a Bard plays freely.
public enum PadSlot { X, Y, B, RB, LB, LT, RT, L3 }

public sealed record KitAction(string Name, PadSlot Slot);

// Where each slot is on the pad and keyboard. The one place to change to remap every class.
public static class PadLayout
{
    public static (JoyButton Button, JoyAxis Axis, Key Key, MouseButton Mouse) For(PadSlot slot) => slot switch
    {
        PadSlot.X => (JoyButton.X, JoyAxis.Invalid, Key.None, MouseButton.Left),
        PadSlot.Y => (JoyButton.Y, JoyAxis.Invalid, Key.F, MouseButton.None),
        PadSlot.B => (JoyButton.B, JoyAxis.Invalid, Key.E, MouseButton.None),
        PadSlot.RB => (JoyButton.RightShoulder, JoyAxis.Invalid, Key.C, MouseButton.None),
        PadSlot.LB => (JoyButton.LeftShoulder, JoyAxis.Invalid, Key.G, MouseButton.None),
        PadSlot.LT => (JoyButton.Invalid, JoyAxis.TriggerLeft, Key.None, MouseButton.Right),
        PadSlot.RT => (JoyButton.Invalid, JoyAxis.TriggerRight, Key.Q, MouseButton.None),
        _ => (JoyButton.LeftStick, JoyAxis.Invalid, Key.Z, MouseButton.None),
    };

    // "X" on a pad, or what is printed there on the player's, "Left mouse" on a keyboard
    public static string Name(PadSlot slot, bool pad)
    {
        var (button, _, key, mouse) = For(slot);
        if (pad) return button == JoyButton.Invalid ? slot.ToString() : PadButtons.Name(button);
        return mouse == MouseButton.Left ? "Left mouse" : mouse == MouseButton.Right ? "Right mouse" : key.ToString();
    }

    // Registers an action the project doesn't have yet. One it does have keeps its own bindings.
    public static void Register(StringName action, PadSlot slot)
    {
        var (button, axis, key, mouse) = For(slot);
        Register(action, button, axis, key, mouse);
    }

    public static void Register(StringName action, JoyButton button = JoyButton.Invalid, JoyAxis axis = JoyAxis.Invalid, Key key = Key.None, MouseButton mouse = MouseButton.None)
    {
        if (InputMap.HasAction(action)) return;
        InputMap.AddAction(action, 0.5f);
        const int anyDevice = -1;
        if (button != JoyButton.Invalid) InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button, Device = anyDevice });
        if (axis != JoyAxis.Invalid) InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = axis, AxisValue = 1f, Device = anyDevice });
        if (key != Key.None) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key, Device = anyDevice });
        if (mouse != MouseButton.None) InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = mouse, Device = anyDevice });
    }
}
