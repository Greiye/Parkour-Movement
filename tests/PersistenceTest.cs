using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Run: godot --headless --fixed-fps 60 --path . res://tests/persistence_test.tscn
// Options and bindings survive a restart, against a throwaway config file: round-trip, no file,
// a corrupt file, a schema from the future, a rebind with its swap, and reset to defaults.
public partial class PersistenceTest : Node
{
    private int _failures, _checks;
    private DemoPlayer _player;
    private PauseMenu _menu;

    private void Check(string what, bool ok, string saw = "")
    {
        _checks++;
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(saw == "" ? "" : $"  ({saw})")}");
    }

    private string Path => ProjectSettings.GlobalizePath(OptionsStore.File);
    private ConfigFile Saved() { var f = new ConfigFile(); f.Load(OptionsStore.File); return f; }

    public override async void _Ready()
    {
        OptionsStore.File = "user://persistence_test.cfg";
        if (File.Exists(Path)) File.Delete(Path);

        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        _menu = scene.GetNode<PauseMenu>("PauseMenu");
        for (int i = 0; i < 5; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);

        NoFile();
        RoundTrip();
        Corrupt();
        FromTheFuture();
        Bindings();
        Reset();
        GD.Print(_failures == 0 ? $"ALL PASSED ({_checks} checks)" : $"{_failures} of {_checks} FAILED");
        if (File.Exists(Path)) File.Delete(Path);
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private CheckButton Row(string text) =>
        _menu.FindChildren("*", "CheckButton", true, false).Cast<CheckButton>().First(b => b.Text == text);

    private void NoFile()
    {
        Check("No file: defaults stand", !_player.MetersOnScreen && _player.Motor.UseStamina);
        Check("No file: nothing written yet", !File.Exists(Path));
        Check("Every option registered once", OptionsStore.Keys.Distinct().Count() == OptionsStore.Keys.Length,
            $"{OptionsStore.Keys.Length} keys");
        Check("Session state is not saved", !OptionsStore.Keys.Any(k => k.StartsWith("practice.station") || k.Contains("familiarity") || k == "combat.weapon" || k.Contains("changed-parts") || k.Contains("show-skills")));
    }

    private void RoundTrip()
    {
        Row("Meters on screen").SetPressed(true);       // through the menu, as a player would
        Check("Changing an option writes the file", File.Exists(Path));
        Check("Saved under its group and label", (bool)Saved().GetValue("options", "camera-and-screen.meters-on-screen", false));
        Check("Schema is stamped", (int)Saved().GetValue("meta", "schema", -1) == OptionsStore.Schema);
        _player.MetersOnScreen = false;                 // a fresh start, then the file is read
        OptionsStore.Apply();
        Check("Round-trip: the option comes back", _player.MetersOnScreen);
        Row("Meters on screen").SetPressed(false);
    }

    private void Corrupt()
    {
        Row("Meters on screen").SetPressed(true);
        File.WriteAllText(Path, "this is not [ a config file");
        OptionsStore.Apply();
        Check("Corrupt file: defaults, not a crash", !_player.MetersOnScreen);
        Check("Corrupt file: rewritten clean", (int)Saved().GetValue("meta", "schema", -1) == OptionsStore.Schema);
    }

    private void FromTheFuture()
    {
        var file = new ConfigFile();
        file.SetValue("meta", "schema", OptionsStore.Schema + 99);
        file.SetValue("options", "camera-and-screen.meters-on-screen", true);
        file.Save(OptionsStore.File);
        OptionsStore.Apply();
        Check("Unknown schema: defaults, not its values", !_player.MetersOnScreen);
        Check("Unknown schema: rewritten at this schema", (int)Saved().GetValue("meta", "schema", -1) == OptionsStore.Schema);
    }

    private void Bindings()
    {
        string dashWas = ButtonMap.Name("dash", false), jumpWas = ButtonMap.Name("jump", false);
        ButtonMap.Set("dash", new InputEventKey { PhysicalKeycode = Key.F, Device = -1 });
        OptionsStore.SaveBindings();
        ButtonMap.Reset();
        Check("Reset puts the usual button back", ButtonMap.Name("dash", false) == dashWas, ButtonMap.Name("dash", false));
        OptionsStore.ApplyBindings();
        Check("Binding round-trip", ButtonMap.Name("dash", false) == "F", ButtonMap.Name("dash", false));

        // Steal jump's key: the swap moves jump onto dash's old one, and both are kept
        var jumpKey = ButtonMap.Of("jump", false).OfType<InputEventKey>().First();
        ButtonMap.Set("dash", jumpKey);
        Check("Swap: jump took dash's key", ButtonMap.Name("jump", false) == "F", ButtonMap.Name("jump", false));
        OptionsStore.SaveBindings();
        ButtonMap.Reset();
        OptionsStore.ApplyBindings();
        Check("Swap round-trip: dash", ButtonMap.Name("dash", false) == jumpWas, ButtonMap.Name("dash", false));
        Check("Swap round-trip: jump", ButtonMap.Name("jump", false) == "F", ButtonMap.Name("jump", false));
        ButtonMap.Reset();
        OptionsStore.SaveBindings();
    }

    private void Reset()
    {
        Row("Meters on screen").SetPressed(true);
        var reset = _menu.FindChildren("*", "Button", true, false).Cast<Button>()
            .First(b => b.Text == "Reset options to defaults");
        reset.EmitSignal(Button.SignalName.Pressed);
        Check("Reset row: back to defaults", !_player.MetersOnScreen);
        Check("Reset row: the file says so too", !(bool)Saved().GetValue("options", "camera-and-screen.meters-on-screen", true));
    }
}
