using Godot;

namespace ParkourMovement;

// What the face buttons are called on the player's gamepad. Godot names them by where they are on an Xbox pad; on a
// Nintendo-style pad the same places read, from the top and clockwise, X A B Y.
public static class PadButtons
{
    public static bool NintendoStyle { get; set; }

    public static string Name(JoyButton button) => button switch
    {
        JoyButton.A => NintendoStyle ? "B" : "A",       // the bottom one
        JoyButton.B => NintendoStyle ? "A" : "B",       // right
        JoyButton.X => NintendoStyle ? "Y" : "X",       // left
        JoyButton.Y => NintendoStyle ? "X" : "Y",       // top
        JoyButton.LeftShoulder => "LB",
        JoyButton.RightShoulder => "RB",
        JoyButton.LeftStick => "L3",
        JoyButton.RightStick => "R3",
        JoyButton.DpadUp => "D-pad up",
        JoyButton.DpadDown => "D-pad down",
        JoyButton.DpadLeft => "D-pad left",
        JoyButton.DpadRight => "D-pad right",
        _ => button.ToString(),
    };
}
