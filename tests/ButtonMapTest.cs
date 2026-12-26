using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Run: godot --headless --fixed-fps 60 --path . res://tests/button_map_test.tscn
// Changes buttons in the pause menu with real key and pad events, then presses the new ones in play.
public partial class ButtonMapTest : Node
{
    private DemoPlayer _player;
    private PauseMenu _menu;
    private int _failures;

    private ButtonsPage Page => _menu.Buttons;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        _menu = scene.GetNode<PauseMenu>("PauseMenu");
        await Frames(5);
        PadButtons.NintendoStyle = false;       // so the letters below are where Godot has them
        string before = All();
        await Defaults();
        await Swaps();
        await Triggers();
        await Classes();
        await Gymnastics();
        await Back();
        await WhileTheBardPlays();
        await Props();
        await PauseStays();
        await NewActions();
        await Everything();
        await ResetsAll(before);
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Defaults()
    {
        await Open();
        Check("Every action has a line", ButtonMap.Actions.Where(a => a != "pause").All(a => Page.Cell(a, true) != null || Page.Cell(a, false) != null), $"{ButtonMap.Actions.Count()} actions");
        Check("Lines show the buttons", Page.Cell("dash", true).Text == "X" && Page.Cell("dash", false).Text == "E" && Page.Cell("aim", true).Text == "LT" && Page.Cell("sprint_toggle", true).Text == "L3", Page.Cell("dash", true).Text);
        // Buttons nests in System now: in through the category, down to its heading by label
        var entry = _menu.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == "System");
        entry.GrabFocus();
        await Pad(JoyButton.DpadRight);
        for (int i = 0; i < 60 && (GetViewport().GuiGetFocusOwner() as Button)?.Text != "Buttons"; i++) await Pad(JoyButton.DpadDown);
        await Pad(JoyButton.DpadRight);
        await Pad(JoyButton.DpadDown);
        Check("The pad walks to the lines", GetViewport().GuiGetFocusOwner() == Page.Cell("forward", false), $"{(GetViewport().GuiGetFocusOwner() as Button)?.Text}");
        await Pad(JoyButton.DpadRight);
        await Pad(JoyButton.DpadDown);
        Check("Down stays with the pad's buttons", GetViewport().GuiGetFocusOwner() == Page.Cell("backward", true));
        await Pad(JoyButton.A);
        Check("A picks a line", Page.Listening);
        await Pad(JoyButton.Start);
        Check("Start leaves it as it was", !Page.Listening && _menu.Visible && ButtonMap.Name("backward", true) == "L stick down", ButtonMap.Name("backward", true));
        await Close();
    }

    private async Task Swaps()
    {
        await Pick("dash", true);
        await Pad(JoyButton.Y);
        Check("Dash takes Y and jump gets X", ButtonMap.Name("dash", true) == "Y" && ButtonMap.Name("jump", true) == "X", Page.Said);
        Check("It says what moved", Page.Said.Contains("Dash is on Y") && Page.Said.Contains("Jump to X"), Page.Said);
        Check("Keys are left alone", ButtonMap.Name("dash", false) == "E" && ButtonMap.Name("freerun", false) == "Q");
        Check("Class moves and the other limbs keep theirs", ButtonMap.Name(PadLayout.ActionOf(PadSlot.X), true) == "X" && ButtonMap.Name(PadLayout.ActionOf(PadSlot.Y), true) == "Y" && ButtonMap.Name("limb_right_leg", true) == "B");
        await Pick("dash", false);
        await Tap(Key.K);
        Check("A free key moves nothing", ButtonMap.Name("dash", false) == "K" && !Page.Said.Contains("Moved"), Page.Said);
        await Pick("dash", false);
        await Mouse(MouseButton.Xbutton1);
        Check("A mouse button works too", ButtonMap.Name("dash", false) == "Mouse 4", ButtonMap.Name("dash", false));
        await Pick("dash", false);
        await Pad(JoyButton.A);
        Check("The other device leaves it", !Page.Listening && ButtonMap.Name("dash", false) == "Mouse 4");
        await Close();
        Check("The help names the new ones", MoveList.ButtonFor("dash", true) == "Y" && MoveList.ButtonFor("dash", false) == "Mouse 4");
        await Place();
        bool old = await Dashes(JoyButton.X);
        await Place();
        Check("The new button dashes, the old one doesn't", await Dashes(JoyButton.Y) && !old);
    }

    // A trigger sends an event for every bit it moves
    private async Task Triggers()
    {
        await Pick("sprint_toggle", true);
        await Axis(JoyAxis.TriggerRight, 0.3f);
        Check("A light touch isn't a pick", Page.Listening);
        await Axis(JoyAxis.TriggerRight, 0.9f);
        await Axis(JoyAxis.TriggerRight, 0f);
        Check("Sprint is on RT, and Attack and class move 7 on L3", ButtonMap.Name("sprint_toggle", true) == "RT" && ButtonMap.Name("attack", true) == "L3" && ButtonMap.Name(PadLayout.ActionOf(PadSlot.RT), true) == "L3", Page.Said);
        await Close();
        await Place();
        Input.ActionPress("forward");
        await Frames(20);
        float walk = Speed;
        foreach (float v in new[] { 0.55f, 0.7f, 0.85f, 1f }) await Axis(JoyAxis.TriggerRight, v);
        await Frames(50);
        float run = Speed;
        await Axis(JoyAxis.TriggerRight, 0f);
        Input.ActionRelease("forward");
        Check("One pull switches sprint once", run > walk + 1f, $"{walk:0.0} to {run:0.0} m/s");
        Reset();
    }

    private async Task Classes()
    {
        _player.UseClass("Monk");
        await Pick(PadLayout.ActionOf(PadSlot.X), true);
        await Pad(JoyButton.RightShoulder);
        Check("Class moves trade places", PadLayout.Name(PadSlot.X, true) == "RB" && PadLayout.Name(PadSlot.RB, true) == "X" && ButtonMap.Name("dash", true) == "X", Page.Said);
        await Close();
        foreach (string name in DemoPlayer.ClassNames.Skip(1))
        {
            _player.UseClass(name);
            await Frames(2);
            var stray = _player.Classes.Kit.Actions.Where(a => !ButtonMap.Of(a.Name, true).Select(e => e.AsText()).SequenceEqual(ButtonMap.Of(PadLayout.ActionOf(a.Slot), true).Select(e => e.AsText()))).Select(a => a.Name).ToArray();
            Check($"{name}'s moves follow", stray.Length == 0, string.Join(", ", stray));
        }
        _player.UseClass("Boxer");
        await Place();
        await Pad(JoyButton.RightStick);
        var boxer = (BoxerKit)_player.Classes.Kit;
        bool rolled = false, ducked = false;
        async Task Hold(JoyButton button, int frames, System.Action watch)
        {
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
            for (int i = 0; i < frames; i++) { await Frames(1); watch(); }
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
            await Frames(40);
        }
        await Hold(JoyButton.RightShoulder, 30, () => rolled |= boxer.Rolling);
        await Hold(JoyButton.X, 30, () => ducked |= boxer.Rolling);
        Check("The Boxer rolls with the new button only", ducked && !rolled);
        string low = "";
        Input.ActionPress("backward");
        await Hold(JoyButton.RightShoulder, 8, () => low = _player.Classes.Striker.Current?.Clip ?? low);
        Input.ActionRelease("backward");
        Check("And goes to the body", low.Contains("body"), low);
        await Pad(JoyButton.RightStick);
        _player.UseClass("Monk");
        await Frames(2);
        var sheet = _player.Classes.Kit.Sheet;
        string text = _player.Classes.Kit.Label(PadSlot.X);
        Check("The class sheet follows", sheet[0].Lines.Any(l => l.Part == PadPart.RB && l.Text.Contains(text.Split(' ')[0])), text);
        await Pick(ClassController.LockAction, true);
        await Pad(JoyButton.DpadUp);
        await Close();
        await Pad(JoyButton.RightStick);
        Check("The old lock button does nothing", !_player.Classes.InCombat);
        await Pad(JoyButton.DpadUp);
        Check("The new one draws weapons", _player.Classes.InCombat);
        await Pad(JoyButton.DpadUp);
        _player.UseClass("");
        Reset();
    }

    // Every gymnastic move is on flip, jump or crouch, and the Gymnast's on the class buttons
    private async Task Gymnastics()
    {
        await Pick("flip", true);
        await Pad(JoyButton.Y);
        await Close();
        await Place();
        Input.ActionPress("left");
        await Frames(4);
        await Pad(JoyButton.RightShoulder);
        bool old = _player.Motor.IsFlipping;
        await Frames(60);
        await Place();
        await Pad(JoyButton.Y);
        Check("Flips to the side follow", _player.Motor.IsFlipping && !old, $"{_player.Motor.Flip}, the old one {old}");
        Input.ActionRelease("left");
        await Frames(90);
        await Pick(PadLayout.ActionOf(PadSlot.X), true);
        await Pad(JoyButton.B);
        await Close();
        _player.UseClass("Gymnast");
        await Place();
        await Pad(JoyButton.RightStick);
        await Frames(20);
        var kit = (GymnastKit)_player.Classes.Kit;
        string says = MoveList.ButtonFor("gym_cartwheel", true);
        await Pad(JoyButton.B);
        await Frames(20);
        Check("The Gymnast's cartwheel kick follows", says == "B" && kit.Routine.Contains("Cartwheel kick"), $"{says}: {string.Join(", ", kit.Routine)}");
        await Frames(60);
        _player.UseClass("");
        Reset();
    }

    // A tap changes the view, holding starts over. Apart, each does its own
    private async Task Back()
    {
        await Pick("camera_view", true);
        await Pad(JoyButton.Paddle1);
        Check("The view leaves Back to starting over", ButtonMap.Name("camera_view", true) == PadButtons.Name(JoyButton.Paddle1) && ButtonMap.Name("reset", true) == PadButtons.Name(JoyButton.Back), Page.Said);
        await Close();
        await Place();
        var view = _player.Camera.View;
        await Pad(JoyButton.Paddle1);
        Check("The new button changes the view", _player.Camera.View != view);
        view = _player.Camera.View;
        await Pad(JoyButton.Back);
        Check("A tap on Back starts over", _player.Camera.View == view && _player.GlobalPosition.DistanceTo(Spot) > 3f, $"{_player.GlobalPosition}");
        Reset();
        await Place();
        view = _player.Camera.View;
        await Pad(JoyButton.Back);
        Check("Together again, a tap changes the view", _player.Camera.View != view && _player.GlobalPosition.DistanceTo(Spot) < 1f);
        await Pick("dash", true);
        await Pad(JoyButton.Back);
        Check("Both move when Back is taken", ButtonMap.Name("camera_view", true) == "X" && ButtonMap.Name("reset", true) == "X", Page.Said);
        await Close();
        view = _player.Camera.View;
        await Pad(JoyButton.X);
        Check("And tap and hold go with them", _player.Camera.View != view && _player.GlobalPosition.DistanceTo(Spot) < 1f);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.X, Pressed = true });
        await Frames(60);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.X, Pressed = false });
        await Frames(2);
        Check("Held, it starts over", _player.GlobalPosition.DistanceTo(Spot) > 3f, $"{_player.GlobalPosition}");
        Reset();
    }

    // The Bard takes the D-pad and the letters while playing, and gives them back to change
    private async Task WhileTheBardPlays()
    {
        _player.UseClass("Bard");
        await Frames(2);
        await Pad(JoyButton.RightStick);
        await Pad(JoyButton.LeftStick);
        bool playing = ((BardKit)_player.Classes.Kit).Playing;
        Check("The Bard has the D-pad", playing && ButtonMap.Name("slowmo", true) == "", ButtonMap.Name("slowmo", true));
        await Pick("slowmo", true);
        await Pad(JoyButton.DpadUp);
        Check("The menu changes the real ones", ButtonMap.Name("slowmo", true) == "D-pad up" && ButtonMap.Name(DemoPlayer.HealAction, true) == "D-pad left", Page.Said);
        await Close();
        _player.UseClass("");
        await Frames(2);
        Check("They are there when it stops", ButtonMap.Name("slowmo", true) == "D-pad up" && ButtonMap.Name("slowmo", false) == "X", ButtonMap.Name("slowmo", true));
        Reset();
    }

    // Props are picked up and put down with the buttons for attack and aim, whichever those are
    private async Task Props()
    {
        await Pick("attack", true);
        await Pad(JoyButton.RightShoulder);
        await Close();
        await Place();
        _player.Rotation = Vector3.Zero;
        _player.Motor.CancelAll();
        var bottle = Prop.Spawn((Node3D)_player.GetParent(), PropKind.All.First(k => k.Name == "bottle"), Spot + new Vector3(0f, 0f, -0.9f));
        await Frames(10);
        string near = _player.PropHands.AttackText;
        await Pad(JoyButton.RightShoulder);
        await Frames(25);
        Check("Props follow too", near == "Pick up bottle" && _player.PropHands.Held == bottle, $"'{near}', holding {_player.PropHands.Held?.Kind.Name}, {_player.Weapons.Current} in hand, {_player.PropHands.Listening}");
        _player.PropHands.PutDown();
        bottle.QueueFree();
        Reset();
        await Frames(2);
    }

    private async Task PauseStays()
    {
        await Pick("jump", false);
        await Tap(Key.Escape);
        Check("Esc can't be taken", !Page.Listening && _menu.Visible && ButtonMap.Name("jump", false) == "Space");
        Check("The pause menu has no line", Page.Cell("pause", true) == null);
        await Tap(Key.Escape);
        Check("Esc closes the menu", !_menu.Visible);
        await Pad(JoyButton.Start);
        Check("Start opens it", _menu.Visible);
        await Close();
    }

    private async Task NewActions()
    {
        PadLayout.Register("test_new_move", JoyButton.Paddle2, key: Key.F9);
        await Open();
        Check("An action added later gets a line", Page.Cell("test_new_move", false)?.Text == "F9");
        await Close();
        await Pick("test_new_move", false);
        await Tap(Key.F10);
        await Close();
        Check("And can be changed", ButtonMap.Name("test_new_move", false) == "F10");
        await Open();
        InputMap.EraseAction("test_new_move");
        await Close();
    }

    // Whatever is done, nothing ends up on one button with something it would clash with, or without one it had
    private async Task Everything()
    {
        var dice = new RandomNumberGenerator { Seed = 7 };
        string[] actions = [.. ButtonMap.Actions.Where(a => a != "pause")];
        InputEvent[] pad = [.. actions.SelectMany(a => ButtonMap.Of(a, true))], keys = [.. actions.SelectMany(a => ButtonMap.Of(a, false))];
        var bad = new System.Collections.Generic.List<string>();
        for (int i = 0; i < 300 && bad.Count == 0; i++)
        {
            bool onPad = i % 2 == 0;
            string action = actions[dice.RandiRange(0, actions.Length - 1)];
            if (ButtonMap.Of(action, onPad).Length == 0) continue;
            var pool = onPad ? pad : keys;
            ButtonMap.Set(action, pool[dice.RandiRange(0, pool.Length - 1)]);
            foreach (string a in actions)
            {
                if (ButtonMap.IsChanged(a, onPad) && ButtonMap.Of(a, onPad).Length == 0) bad.Add($"{a} lost its button after {action}, {i}");
                foreach (string b in actions.Where(b => string.CompareOrdinal(a, b) < 0 && ButtonMap.Clash(a, b, onPad)))
                    if (ButtonMap.Of(a, onPad).Select(ButtonMap.Name).Intersect(ButtonMap.Of(b, onPad).Select(ButtonMap.Name)).Any()) bad.Add($"{a} and {b} share {ButtonMap.Name(a, onPad)} after {action}, {i}");
            }
        }
        Check("300 changes at random leave no clash and nothing without a button", bad.Count == 0, string.Join("; ", bad.Take(3)));
        await Open();
        await Close();
    }

    private async Task ResetsAll(string before)
    {
        await Open();
        var reset = Page.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text.StartsWith("Back to"));
        reset.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
        Check("Reset brings them all back", before.Split('\n').Except(All().Split('\n')).ToArray() is [] && !ButtonMap.Actions.Any(a => ButtonMap.IsChanged(a, true) || ButtonMap.IsChanged(a, false)) && Page.Cell("dash", true).Text == "X", Page.Said);
        await Close();
    }

    private static string All() => string.Join("\n", InputMap.GetActions().Select(a => a.ToString()).Where(a => !a.StartsWith("ui_") && !a.StartsWith("test_")).Order().Select(a => $"{a}: {string.Join(", ", InputMap.ActionGetEvents(a).Select(e => e.AsText()).Order())}"));

    private static readonly Vector3 Spot = new(20f, 0.05f, 28f);

    private float Speed => new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();

    private static void Reset() => ButtonMap.Reset();

    private async Task Pick(string action, bool pad)
    {
        await Open();
        Page.Cell(action, pad).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(1);
    }

    private async Task Open() { _menu.Open(); await Frames(1); }
    private async Task Close() { _menu.Close(); await Frames(2); }

    private async Task Place()
    {
        _player.GlobalPosition = Spot;
        _player.Velocity = Vector3.Zero;
        await Frames(20);
    }

    private async Task<bool> Dashes(JoyButton button)
    {
        Input.ActionPress("forward");
        await Frames(15);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
        bool dashed = false;
        for (int i = 0; i < 12; i++) { await Frames(1); dashed |= _player.Motor.IsDashing; }
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
        Input.ActionRelease("forward");
        await Frames(40);
        return dashed;
    }

    private async Task Pad(JoyButton button)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
        await Frames(2);
    }

    private async Task Axis(JoyAxis axis, float value) { Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value }); await Frames(2); }

    private async Task Tap(Key key)
    {
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventKey { Keycode = key, PhysicalKeycode = key, Pressed = false });
        await Frames(2);
    }

    private async Task Mouse(MouseButton button)
    {
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventMouseButton { ButtonIndex = button, Pressed = false });
        await Frames(2);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool ok, string detail = "")
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : $": {detail}")}");
    }
}
