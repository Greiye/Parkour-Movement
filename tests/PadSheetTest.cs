using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Run: godot --headless --fixed-fps 60 --path . res://tests/pad_sheet_test.tscn
// The gamepad sheet against the real buttons, in the pause menu and as printed. Add -- --write to print it again after a change.
public partial class PadSheetTest : Node
{
    private DemoPlayer _player;
    private PauseMenu _menu;
    private int _failures;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        _menu = scene.GetNode<PauseMenu>("PauseMenu");
        await Frames(5);
        string file = ProjectSettings.GlobalizePath(PadPages.PrintedAt), printed = PadPages.Printed();
        if (OS.GetCmdlineUserArgs().Contains("--write"))
        {
            System.IO.Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file));
            System.IO.File.WriteAllText(file, printed);
            GD.Print($"Wrote {file}");
        }
        await Frames(40);      // down on the ground first
        foreach (string name in DemoPlayer.ClassNames.Skip(1)) await Labels(name);
        Pages();
        Check("The printed sheet is up to date", System.IO.File.Exists(file) && System.IO.File.ReadAllText(file).ReplaceLineEndings("\n") == printed, "else run with -- --write");
        Check("Nothing on it is unbound", !printed.Contains("not bound") && !printed[printed.IndexOf("<body>")..].Contains('{'), $"{printed.Length} characters");
        await Menu();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Each button in combat says on the screen what the sheet says, and the sheet leaves none out
    private async Task Labels(string name)
    {
        _player.UseClass(name);
        await Frames(2);
        var kit = _player.Classes.Kit;
        var wrong = new List<string>();
        void Compare(PadLayer layer, IEnumerable<PadSlot> slots)
        {
            foreach (var slot in slots)
            {
                string live = kit.Label(slot), said = layer.Lines.Where(l => l.Part == PadSheet.PartOf(slot)).Select(l => l.Text).FirstOrDefault("");
                if (live == "" ? said != "" && !said.Contains(", if ") : !Says(said, live)) wrong.Add($"{layer.Tag} {slot}: '{live}' is '{said}'");
            }
        }
        var slots = kit.Actions.Select(a => a.Slot).Distinct().ToArray();
        Compare(kit.Sheet[0], slots);
        // The layer behind a held trigger
        string held = name switch { "Fighter" => "fighter_palette1", "Rogue" => "rogue_aim", _ => null };
        if (held != null)
        {
            Input.ActionPress(ClassController.LockAction);
            await Frames(2);
            Input.ActionRelease(ClassController.LockAction);
            Input.ActionPress(held);
            await Frames(3);
            Compare(kit.Sheet[1], kit.Sheet[1].Lines.Select(l => slots.First(s => PadSheet.PartOf(s) == l.Part)));
            Input.ActionRelease(held);
            await Frames(1);
        }
        var covered = kit.Sheet.SelectMany(l => l.Lines).Select(l => l.Part).ToHashSet();
        wrong.AddRange(slots.Where(s => !covered.Contains(PadSheet.PartOf(s))).Select(s => $"{s} is missing"));
        Check($"{name}: the sheet matches the buttons", wrong.Count == 0, wrong.Count == 0 ? $"{slots.Length} buttons" : string.Join("; ", wrong));
    }

    // A button that changes with what's in hand ("Next trap: Tripwire") is told by its first words, or named among the others
    private static bool Says(string said, string live) =>
        said.StartsWith(live) || said.Contains(live, System.StringComparison.OrdinalIgnoreCase) || (live.IndexOf(':') is > 0 and var colon && said.StartsWith(live[..(colon + 1)]));

    private void Pages()
    {
        string On(PadPage page, PadPart part) => string.Join("; ", page.For(part).Select(l => l.Text));
        var foot = PadPages.All()[0];
        Check("On foot, by the real bindings", On(foot, PadPart.FaceTop).StartsWith("Jump") && On(foot, PadPart.FaceBottom).StartsWith("Crouch") && On(foot, PadPart.FaceRight).StartsWith("Next mode") && On(foot, PadPart.FaceLeft).StartsWith("Dash")
            && On(foot, PadPart.Right).StartsWith("Pistol") && System.Enum.GetValues<PadPart>().All(p => foot.For(p).Any()), "every part of the pad has a use");
        Check("Letters are the Xbox pad's", PadSheet.Name(PadPart.FaceBottom) == "A" && PadSheet.Name(PadPart.FaceRight) == "B" && PadSheet.Name(PadPart.FaceTop) == "Y" && PadSheet.Name(PadPart.FaceLeft) == "X", "A at the bottom, Y on top");
    }

    private async Task Menu()
    {
        _player.UseClass("None");
        _menu.Open();
        await Frames(2);
        bool moves = !_menu.Sheet.Visible;
        await Press(JoyButton.RightShoulder);
        Check("RB turns to the sheet", moves && _menu.Sheet.Visible && _menu.Sheet.Page.Title == "On foot" && _menu.Sheet.Text.Contains("Y: Jump"), _menu.Sheet.Page?.Title);
        await Press(JoyButton.LeftShoulder);
        await Press(JoyButton.LeftShoulder);
        Check("LB goes round to the last class", _menu.Sheet.Page.Title == DemoPlayer.ClassNames[^1] && _menu.Sheet.Text.Contains("X: "), _menu.Sheet.Page.Title);
        await Press(JoyButton.RightShoulder);
        Check("Back on the moves", !_menu.Sheet.Visible && _menu.Visible, "after the last page");
        _menu.Close();
    }

    private async Task Press(JoyButton button)
    {
        foreach (bool down in new[] { true, false })
        {
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = down });
            await Frames(2);
        }
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}
