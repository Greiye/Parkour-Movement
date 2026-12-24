using System.Collections.Generic;

namespace ParkourClasses;

// The buttons of a fighter nobody is holding a pad for. Give one to ClassController.Pad and its kit reads this instead of the player's.
public sealed class VirtualPad
{
    private readonly HashSet<PadSlot> _held = new(), _pressed = new();
    private bool _jump;

    public void Down(PadSlot slot) { if (_held.Add(slot)) _pressed.Add(slot); }
    public void Up(PadSlot slot) => _held.Remove(slot);
    public void UpAll() => _held.Clear();
    public Godot.Vector2 Look { get; set; }         // the right stick, up being +Y

    public void Jump() => _jump = true;

    public bool IsHeld(PadSlot slot) => _held.Contains(slot);
    public bool IsPressed(PadSlot slot) => _pressed.Contains(slot);
    public bool IsJumpPressed => _jump;

    // A press lasts one frame. The controller calls this at the end of each of its own.
    internal void EndFrame() { _pressed.Clear(); _jump = false; }
}
