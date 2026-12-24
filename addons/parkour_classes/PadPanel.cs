using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Draws a gamepad in the corner with what each button does at this moment, the player's health and stamina above it,
// and a marker on whoever is locked on. Fills the screen; put it in a CanvasLayer.
public partial class PadPanel : Control
{
    public ClassController Classes { get; set; }
    public Camera3D Camera { get; set; }
    public bool UsingPad { get; set; } = true;                              // false names keys instead
    public Dictionary<PadSlot, string> KeyNames { get; set; } = new();      // the keyboard's names for the slots outside combat, where they differ
    public Dictionary<PadSlot, string> ParkourText { get; set; } = new();   // what the slots do outside combat

    private static readonly Color Faint = new(1f, 1f, 1f, 0.3f), Back = new(0.05f, 0.07f, 0.1f, 0.72f), Lit = new(0.56f, 0.82f, 0.86f);
    private const float Wide = 500f, High = 236f;
    private Font _font;

    public System.Func<PadSlot, string> TextNow { get; set; }              // the same, but asked for every frame; wins when it isn't null
    public System.Func<string> JumpText { get; set; }                       // what the bottom button does outside combat
    public System.Func<string> Note { get; set; }                           // one line under the bars, without a class
    public bool AlwaysShown { get; set; } = true;                           // also without a class

    // L3 stays the host's sprint unless the class takes it
    public string TextFor(PadSlot slot) => Classes.SwordLabel(slot) ?? (Classes.KitHasButtons ? (slot != PadSlot.L3 || Classes.Kit.ClaimsSprintToggle ? Classes.Kit.TextFor(slot) : Parkour(slot)) : TriggerActs(slot) ? Classes.Kit.TextFor(slot) : Parkour(slot));
    private string Parkour(PadSlot slot) => TextNow?.Invoke(slot) ?? ParkourText.GetValueOrDefault(slot, "");
    // The class's triggers, also from traversal and in the middle of a move. On a keyboard RT's key is parkour's until weapons are out
    private bool TriggerActs(PadSlot slot) => (slot == PadSlot.LT || (slot == PadSlot.RT && (UsingPad || Classes.InCombat))) && (Classes.DrawsAndActs(slot) || Classes is { TriggersLive: true, Kit.TriggersInMotion: true });

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _font = ThemeDB.FallbackFont;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        Visible = Classes.Kit != null || AlwaysShown;
        if (Visible) QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 o = Size - new Vector2(Wide + 16f, High + 16f);
        DrawRect(new Rect2(o, Wide, High), Back);
        var self = Classes.Self;
        Bar(o + new Vector2(12f, 26f), 230f, self.Health / self.MaxHealth, new Color(0.85f, 0.35f, 0.3f), $"Health {self.Health:0}");
        Bar(o + new Vector2(258f, 26f), 230f, self.Stamina / 100f, new Color(0.45f, 0.75f, 0.4f), $"Stamina {self.Stamina:0}");
        Write(o + new Vector2(12f, 54f), Classes.Kit == null ? $"No class   {Note?.Invoke()}" : $"{Classes.Kit.Definition.Name}: {(Classes.Notice != "" ? Classes.Notice : Classes.InCombat ? Classes.SwordStatus ?? Classes.Kit.Status : "weapons away")}", 13, Classes.Notice != "" ? Colors.White : Lit);

        // Left column reads left to right, right column mirrors it, as on the pad
        Row(o, 0, false, PadSlot.LT); Row(o, 0, true, PadSlot.RT);
        Row(o, 1, false, PadSlot.LB); Row(o, 1, true, PadSlot.RB);
        Row(o, 2, false, PadSlot.L3); Row(o, 2, true, PadSlot.Y);
        Row(o, 3, true, PadSlot.X);
        Row(o, 4, true, PadSlot.B);
        Row(o, 3, false, Classes.Kit == null ? (UsingPad ? "Back" : "T") : UsingPad ? "R3" : "Tab", Classes.Kit == null ? "Camera" : Classes.LockPutsAway ? "Weapons away" : "Lock on", false);
        bool jump = UsingPad ? Input.IsJoyButtonPressed(0, JoyButton.A) : Input.IsPhysicalKeyPressed(Key.Space);
        Row(o, 4, false, UsingPad ? PadButtons.Name(JoyButton.A) : "Space", Classes.BlocksJump ? "" : Classes.KitHasButtons ? "Jump, vault, climb" : JumpText?.Invoke() ?? "Jump, vault, climb", jump);

        if (IsInstanceValid(Classes.Target) && Classes.Target.IsInsideTree() && Camera != null) Marker(Classes.Target);
    }

    private void Row(Vector2 o, int row, bool right, PadSlot slot)
    {
        var (button, axis, key, mouse) = PadLayout.For(slot);
        bool down = (button != JoyButton.Invalid && Input.IsJoyButtonPressed(0, button)) || (axis != JoyAxis.Invalid && Input.GetJoyAxis(0, axis) > 0.5f)
            || (key != Key.None && Input.IsPhysicalKeyPressed(key)) || (mouse != MouseButton.None && Input.IsMouseButtonPressed(mouse));
        Row(o, row, right, !UsingPad && !Classes.KitHasButtons && KeyNames.TryGetValue(slot, out string own) ? own : PadLayout.Name(slot, UsingPad), TextFor(slot), down);
    }

    private void Row(Vector2 o, int row, bool right, string name, string text, bool down)
    {
        float wide = UsingPad ? 34f : 86f;
        Vector2 at = o + new Vector2(right ? 258f : 12f, 70f + row * 32f);
        Color color = UsingPad ? PadSheet.ColorOf(name) : PadSheet.ColorOf("");
        if (text == "") color.A = 0.35f;
        DrawRect(new Rect2(at, wide, 26f), down ? color : color with { A = color.A * 0.25f });
        DrawRect(new Rect2(at, wide, 26f), color, false, 1.5f);
        DrawString(_font, at + new Vector2(0f, 18f), name, HorizontalAlignment.Center, wide, 13, down ? Colors.Black : Colors.White);
        Write(at + new Vector2(wide + 8f, 18f), text == "" ? "-" : text, 14, text == "" ? Faint : Colors.White);
    }

    private void Bar(Vector2 at, float wide, float full, Color color, string text)
    {
        DrawRect(new Rect2(at.X, at.Y - 16f, wide, 18f), new Color(1f, 1f, 1f, 0.12f));
        DrawRect(new Rect2(at.X, at.Y - 16f, wide * Mathf.Clamp(full, 0f, 1f), 18f), color with { A = 0.75f });
        Write(at + new Vector2(6f, -2f), text, 13, Colors.White);
    }

    private void Marker(Combatant target)
    {
        Vector3 chest = target.Body.GlobalPosition + Vector3.Up * 1.1f;
        if (Camera.IsPositionBehind(chest)) return;
        Vector2 at = Camera.UnprojectPosition(chest);
        DrawArc(at, 16f, 0f, Mathf.Tau, 32, Lit, 2.5f, true);
        DrawCircle(at, 3f, Lit);
        Vector2 top = Camera.UnprojectPosition(target.Body.GlobalPosition + Vector3.Up * 2.15f);
        DrawRect(new Rect2(top.X - 40f, top.Y, 80f, 7f), Back);
        DrawRect(new Rect2(top.X - 40f, top.Y, 80f * target.Health / target.MaxHealth, 7f), new Color(0.85f, 0.35f, 0.3f));
    }

    private void Write(Vector2 at, string text, int size, Color color) => DrawString(_font, at, text, HorizontalAlignment.Left, -1f, size, color);
}
