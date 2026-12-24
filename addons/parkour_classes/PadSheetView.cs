using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// One page of the gamepad sheet: the pad in the middle, what its buttons do on either side.
public partial class PadSheetView : ScrollContainer
{
    public PadPage Page { get; private set; }
    public string Text { get; private set; } = "";

    // The first layer is plain, the others have their own colour
    private static readonly string[] Inks = { "#e8edf2", "#8fd0dc", "#f0b866", "#c3a6f0" };
    private VBoxContainer _box;

    public override void _Ready()
    {
        HorizontalScrollMode = ScrollMode.Disabled;
        FocusMode = FocusModeEnum.None;
    }

    public void Show(PadPage page)
    {
        Page = page;
        Text = "";
        _box?.QueueFree();
        AddChild(_box = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill });
        _box.AddThemeConstantOverride("separation", 10);
        if (page.Note != "") _box.AddChild(Line($"[color=#aab4c0]{MoveList.Fill(page.Note, true)}[/color]"));
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 14);
        _box.AddChild(row);
        row.AddChild(Side(PadSheet.LeftSide));
        var middle = new VBoxContainer { SizeFlagsVertical = SizeFlags.ShrinkBegin };
        middle.AddThemeConstantOverride("separation", 12);
        middle.AddChild(new PadPicture());
        for (int i = 0; i < page.Layers.Length; i++)
        {
            var layer = page.Layers[i];
            middle.AddChild(Line($"[color={Inks[i % Inks.Length]}]{(layer.Tag == "" ? "" : $"[b]{layer.Tag}:[/b] ")}{MoveList.Fill(layer.When, true)}[/color]"));
        }
        row.AddChild(middle);
        row.AddChild(Side(PadSheet.RightSide));
    }

    private VBoxContainer Side(PadPart[] parts)
    {
        var side = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        side.AddThemeConstantOverride("separation", 9);
        foreach (var part in parts)
        {
            var lines = Page.For(part).ToArray();
            if (lines.Length == 0) continue;
            var row = new HBoxContainer();
            row.AddThemeConstantOverride("separation", 8);
            string name = PadSheet.Name(part);
            var color = PadSheet.ColorOf(name);
            var badge = new Label { Text = name, CustomMinimumSize = new Vector2(58f, 24f), HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center, SizeFlagsVertical = SizeFlags.ShrinkBegin };
            badge.AddThemeFontSizeOverride("font_size", 13);
            badge.AddThemeStyleboxOverride("normal", new StyleBoxFlat
            {
                BgColor = color with { A = 0.25f }, BorderColor = color, BorderWidthLeft = 1, BorderWidthRight = 1, BorderWidthTop = 1, BorderWidthBottom = 1,
                CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6,
            });
            row.AddChild(badge);
            row.AddChild(Line(string.Join("\n", lines.Select(l => $"[color={Inks[l.Layer % Inks.Length]}]{(l.Tag == "" ? "" : $"[b]{l.Tag}:[/b] ")}{MoveList.Fill(l.Text, true)}[/color]"))));
            side.AddChild(row);
            Text += $"{name}: {string.Join("; ", lines.Select(l => l.Text))}\n";
        }
        return side;
    }

    private static RichTextLabel Line(string text)
    {
        var line = new RichTextLabel { BbcodeEnabled = true, Text = text, FitContent = true, ScrollActive = false, SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Pass };
        line.AddThemeFontSizeOverride("normal_font_size", 14);
        line.AddThemeFontSizeOverride("bold_font_size", 14);
        return line;
    }

    private partial class PadPicture : Control
    {
        private const float Shown = 0.66f, Sharp = 2f;
        private Texture2D _art;

        public override void _Ready()
        {
            CustomMinimumSize = PadSheet.ArtSize * Shown;
            var image = new Image();
            if (image.LoadSvgFromString(PadSheet.Art("#aab4c0", "#1b222b", "#2c3642"), Sharp) == Error.Ok) _art = ImageTexture.CreateFromImage(image);
        }

        public override void _Draw()
        {
            if (_art != null) DrawTextureRect(_art, new Rect2(Vector2.Zero, PadSheet.ArtSize * Shown), false);
            foreach (var (part, at) in PadSheet.Spots)
            {
                bool face = part is PadPart.FaceTop or PadPart.FaceRight or PadPart.FaceBottom or PadPart.FaceLeft;
                int size = face ? 15 : part is PadPart.Back or PadPart.Start ? 9 : 12;
                DrawString(ThemeDB.FallbackFont, at * Shown + new Vector2(-30f, size * 0.36f), PadSheet.Name(part), HorizontalAlignment.Center, 60f, size, face ? Colors.Black : Colors.White);
            }
        }
    }
}
