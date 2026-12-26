using Godot;
using ParkourMovement;

namespace ParkourClasses;

// The buttons a class may use, named as on an Xbox pad: X left, Y top, B right, A bottom. A gets low: it ducks, unless the class has a low move there. Jumping is off while fighting. R3 always locks on, and the D-pad, Start and Back are never a class's, but for the D-pad while a Bard plays freely.
public enum PadSlot { X, Y, B, RB, LB, LT, RT, L3, A }

public sealed record KitAction(string Name, PadSlot Slot);

// Where each slot is on the pad and keyboard. The one place to change every class, and each is an action of its own, so ButtonMap can rebind it for all of them.
public static class PadLayout
{
    // Until the player changes it
    public static (JoyButton Button, JoyAxis Axis, Key Key, MouseButton Mouse) For(PadSlot slot) => slot switch
    {
        PadSlot.A => (JoyButton.A, JoyAxis.Invalid, Key.Ctrl, MouseButton.None),
        PadSlot.X => (JoyButton.X, JoyAxis.Invalid, Key.None, MouseButton.Left),
        PadSlot.Y => (JoyButton.Y, JoyAxis.Invalid, Key.F, MouseButton.None),
        PadSlot.B => (JoyButton.B, JoyAxis.Invalid, Key.E, MouseButton.None),
        PadSlot.RB => (JoyButton.RightShoulder, JoyAxis.Invalid, Key.C, MouseButton.None),
        PadSlot.LB => (JoyButton.LeftShoulder, JoyAxis.Invalid, Key.G, MouseButton.None),
        PadSlot.LT => (JoyButton.Invalid, JoyAxis.TriggerLeft, Key.None, MouseButton.Right),
        PadSlot.RT => (JoyButton.Invalid, JoyAxis.TriggerRight, Key.Q, MouseButton.None),
        _ => (JoyButton.LeftStick, JoyAxis.Invalid, Key.Z, MouseButton.None),
    };

    // The slot's own action, which every class's follow
    public static string ActionOf(PadSlot slot)
    {
        string action = "class_" + slot.ToString().ToLowerInvariant();
        if (InputMap.HasAction(action)) return action;
        var (button, axis, key, mouse) = For(slot);
        // The triggers are the class's in the middle of a parkour move too
        Register(action, button, axis, key, mouse, slot is PadSlot.LT or PadSlot.RT ? ButtonUse.ClassMoving | ButtonUse.ClassFighting : ButtonUse.ClassFighting);
        return action;
    }

    // "X" on a pad, or what is printed there on the player's, "Left mouse" on a keyboard
    public static string Name(PadSlot slot, bool pad) => ButtonMap.Name(ActionOf(slot), pad) is { Length: > 0 } name ? name : "(not bound)";

    // Registers an action the project doesn't have yet. One it does have keeps its own bindings.
    public static void Register(StringName action, PadSlot slot) => ButtonMap.Follow(action, ActionOf(slot));

    public static void Register(StringName action, JoyButton button = JoyButton.Invalid, JoyAxis axis = JoyAxis.Invalid, Key key = Key.None, MouseButton mouse = MouseButton.None, ButtonUse use = ButtonUse.ClassFighting)
    {
        if (InputMap.HasAction(action)) return;
        ButtonMap.Use(action, use);
        InputMap.AddAction(action, 0.5f);
        const int anyDevice = -1;
        if (button != JoyButton.Invalid) InputMap.ActionAddEvent(action, new InputEventJoypadButton { ButtonIndex = button, Device = anyDevice });
        if (axis != JoyAxis.Invalid) InputMap.ActionAddEvent(action, new InputEventJoypadMotion { Axis = axis, AxisValue = 1f, Device = anyDevice });
        if (key != Key.None) InputMap.ActionAddEvent(action, new InputEventKey { PhysicalKeycode = key, Device = anyDevice });
        if (mouse != MouseButton.None) InputMap.ActionAddEvent(action, new InputEventMouseButton { ButtonIndex = mouse, Device = anyDevice });
    }
}
