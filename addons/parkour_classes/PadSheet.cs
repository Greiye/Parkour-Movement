using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// The places on a gamepad, in the order a sheet lists them: down the left side, then down the right
public enum PadPart { LT, LB, LeftStick, L3, Up, Left, Right, Down, Back, RT, RB, FaceTop, FaceRight, FaceBottom, FaceLeft, RightStick, R3, Start }

// What the buttons do in one situation. The first layer of a page needs no tag; the others are told apart by theirs.
public sealed record PadLayer(string Tag, string When, (PadPart Part, string Text)[] Lines)
{
    public static PadLayer Of(string tag, string when, params (PadSlot Slot, string Text)[] lines)
        => new(tag, when, lines.Select(l => (Part: PadSheet.PartOf(l.Slot), l.Text)).Where(l => l.Part != PadSheet.Nowhere).ToArray()) { _slots = lines };

    // The words for one of the class's own buttons, wherever the player has it
    public string TextOf(PadSlot slot) => Array.Find(_slots, l => l.Slot == slot).Text;
    private (PadSlot Slot, string Text)[] _slots = [];

    public PadLayer With(PadPart part, string text) => this with { Lines = [.. Lines, (part, text)] };

    // By action, so a rebound button moves its line. Actions without a button on the pad are left out.
    public static PadLayer Bound(string tag, string when, params (string Action, string Text)[] lines)
        => new(tag, when, lines.Select(l => (Part: PadSheet.PartOf(l.Action), l.Text)).Where(l => l.Part != null).Select(l => (l.Part.Value, l.Text)).ToArray());
}

public sealed record PadPage(string Title, string Note, PadLayer[] Layers)
{
    // The lines for one button, the same words in several layers only once
    public IEnumerable<(int Layer, string Tag, string Text)> For(PadPart part)
        => Layers.SelectMany((layer, i) => layer.Lines.Where(l => l.Part == part).Select(l => (Layer: i, layer.Tag, l.Text)))
            .GroupBy(l => l.Text).Select(g => (g.First().Layer, string.Join(", ", g.Select(l => l.Tag).Where(t => t != "")), g.Key));
}

// A reference sheet for the gamepad. PadSheetView shows a page in a menu, PadSheetHtml writes them all for a printer.
public static class PadSheet
{
    public static readonly PadPart[] LeftSide = Enum.GetValues<PadPart>().Where(p => p <= PadPart.Back).ToArray(), RightSide = Enum.GetValues<PadPart>().Where(p => p > PadPart.Back).ToArray();

    // What is printed on it
    public static string Name(PadPart part) => part switch
    {
        PadPart.FaceTop => PadButtons.Name(JoyButton.Y), PadPart.FaceRight => PadButtons.Name(JoyButton.B),
        PadPart.FaceBottom => PadButtons.Name(JoyButton.A), PadPart.FaceLeft => PadButtons.Name(JoyButton.X),
        PadPart.LeftStick => "L stick", PadPart.RightStick => "R stick",
        PadPart.Up => "D-pad ↑", PadPart.Down => "D-pad ↓", PadPart.Left => "D-pad ←", PadPart.Right => "D-pad →",
        _ => part.ToString(),
    };

    public const PadPart Nowhere = (PadPart)(-1);       // the player has moved it off the pad, or to a button that isn't in the picture

    public static PadPart PartOf(PadSlot slot) => PartOf(PadLayout.ActionOf(slot)) ?? Nowhere;

    // A kit's words name the buttons as they came. This has them follow the player's
    private static string Live(string text) => Regex.Replace(text, @"\b(LT|RT|LB|RB|L3|R3)\b", m => $"{{{(m.Value == "R3" ? ClassController.LockAction : PadLayout.ActionOf(Enum.Parse<PadSlot>(m.Value)))}}}");

    public static PadPart? PartOf(string action)
    {
        if (!InputMap.HasAction(action)) return null;
        foreach (var e in InputMap.ActionGetEvents(action))
            if ((e is InputEventJoypadButton b ? PartOf(b.ButtonIndex) : e is InputEventJoypadMotion m ? PartOf(m.Axis) : null) is { } part) return part;
        return null;
    }

    public static PadPart? PartOf(JoyButton button) => button switch
    {
        JoyButton.A => PadPart.FaceBottom, JoyButton.B => PadPart.FaceRight, JoyButton.X => PadPart.FaceLeft, JoyButton.Y => PadPart.FaceTop,
        JoyButton.LeftShoulder => PadPart.LB, JoyButton.RightShoulder => PadPart.RB, JoyButton.LeftStick => PadPart.L3, JoyButton.RightStick => PadPart.R3,
        JoyButton.DpadUp => PadPart.Up, JoyButton.DpadDown => PadPart.Down, JoyButton.DpadLeft => PadPart.Left, JoyButton.DpadRight => PadPart.Right,
        JoyButton.Back => PadPart.Back, JoyButton.Start => PadPart.Start, _ => null,
    };

    public static PadPart? PartOf(JoyAxis axis) => axis switch
    {
        JoyAxis.TriggerLeft => PadPart.LT, JoyAxis.TriggerRight => PadPart.RT,
        JoyAxis.LeftX or JoyAxis.LeftY => PadPart.LeftStick, JoyAxis.RightX or JoyAxis.RightY => PadPart.RightStick, _ => null,
    };

    // A class in combat: its own sheet, and what every class shares
    public static PadPage ForClass(ClassKit kit)
    {
        var layers = kit.Sheet.ToArray();
        var shared = new List<(PadPart, string)>
        {
            (PadPart.LeftStick, "Move, aim dodges and throws"), (PadPart.RightStick, "Nudge: body part, flick: target"),
        };
        void Bound(string action, string text) { if (PartOf(action) is { } part) shared.Add((part, text)); }
        if (!Array.Exists(kit.Actions, a => a.Slot == PadSlot.A)) shared.Add((PartOf(PadSlot.A), "Duck"));
        if (kit.LeapSlot != null) shared.Add((PartOf(PadSlot.Y), "At a run: leaping attack"));
        Bound(ClassController.LockAction, "Lock on, or weapons away");
        if (!kit.ClaimsSprintToggle) Bound("sprint_toggle", "Sprint");
        if (layers.Length > 0) layers[0] = layers[0] with { Lines = [.. layers[0].Lines, .. shared] };
        layers = Array.ConvertAll(layers, l => l with { Tag = Live(l.Tag), When = Live(l.When), Lines = Array.ConvertAll(l.Lines, line => (line.Part, Live(line.Text))) });
        return new(kit.Definition.Name, Live($"LT or RT draws weapons and acts. R3 draws or stows them. Without them, the rest are parkour's.{(kit.SheetNote == "" ? "" : " " + kit.SheetNote)}"), layers);
    }

    // --- the drawing, for screen and paper alike

    public static readonly Vector2 ArtSize = new(420f, 284f);

    // Where each name goes on it
    public static readonly (PadPart Part, Vector2 At)[] Spots =
    [
        (PadPart.LT, new(100f, 17f)), (PadPart.RT, new(320f, 17f)), (PadPart.LB, new(100f, 44f)), (PadPart.RB, new(320f, 44f)),
        (PadPart.L3, new(104f, 122f)), (PadPart.R3, new(262f, 186f)), (PadPart.Back, new(180f, 104f)), (PadPart.Start, new(240f, 104f)),
        (PadPart.FaceTop, new(316f, 92f)), (PadPart.FaceRight, new(346f, 122f)), (PadPart.FaceBottom, new(316f, 152f)), (PadPart.FaceLeft, new(286f, 122f)),
    ];

    // Face buttons by the letter on them, as the players of an Xbox know them
    public static Color ColorOf(string name) => name switch
    {
        "A" => new Color(0.45f, 0.8f, 0.4f), "B" => new Color(0.9f, 0.4f, 0.35f), "X" => new Color(0.4f, 0.6f, 0.95f), "Y" => new Color(0.95f, 0.8f, 0.3f), _ => new Color(0.75f, 0.78f, 0.82f),
    };

    public static string Art(string line, string body, string part)
    {
        string Face(PadPart p, float x, float y) => FormattableString.Invariant($"<circle cx='{x}' cy='{y}' r='16' fill='#{ColorOf(Name(p)).ToHtml(false)}' stroke='{line}'/>");
        return $"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {ArtSize.X} {ArtSize.Y}' width='{ArtSize.X}' height='{ArtSize.Y}'><g stroke-width='2' stroke-linejoin='round'>"
            + $"<g fill='{part}' stroke='{line}'><path d='M66 31 C66 12 80 5 100 5 L128 5 Q136 5 136 13 L136 31 Z'/><path d='M354 31 C354 12 340 5 320 5 L292 5 Q284 5 284 13 L284 31 Z'/>"
            + "<path d='M56 64 C58 42 70 34 90 34 L142 34 Q150 34 150 42 L150 64 Z'/><path d='M364 64 C362 42 350 34 330 34 L278 34 Q270 34 270 42 L270 64 Z'/></g>"
            + $"<path fill='{body}' stroke='{line}' d='M118 58 C160 53 260 53 302 58 C352 58 374 92 390 146 C406 200 414 256 386 273 C354 288 334 246 304 226 L116 226 C86 246 66 288 34 273 C6 256 14 200 30 146 C46 92 68 58 118 58 Z'/>"
            + $"<g fill='{part}' stroke='{line}'><circle cx='104' cy='122' r='29'/><circle cx='104' cy='122' r='20'/><circle cx='262' cy='186' r='29'/><circle cx='262' cy='186' r='20'/>"
            + "<path d='M148 157 h20 v19 h19 v20 h-19 v19 h-20 v-19 h-19 v-20 h19 Z'/><rect x='162' y='95' width='36' height='18' rx='9'/><rect x='222' y='95' width='36' height='18' rx='9'/></g>"
            + Face(PadPart.FaceTop, 316f, 92f) + Face(PadPart.FaceRight, 346f, 122f) + Face(PadPart.FaceBottom, 316f, 152f) + Face(PadPart.FaceLeft, 286f, 122f) + "</g></svg>";
    }
}
