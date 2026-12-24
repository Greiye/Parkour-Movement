using System.Collections.Generic;
using System.Linq;
using System.Text;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Pauses the game and lists what the player can do at the current agility.
public partial class PauseMenu : CanvasLayer
{
    [Export] public DemoPlayer Player { get; set; }
    [Export] public TestStations Stations { get; set; }
    [Export] public RandomCourse Course { get; set; }
    [Export] public CanvasLayer Hud { get; set; }

    public string MovesText => _moves.GetParsedText();

    public OptionButton ClassPicker { get; private set; }

    public PadSheetView Sheet { get; private set; }
    public TabBar Tabs { get; private set; }    // the moves list, then the pages of the gamepad sheet

    private RichTextLabel _moves;
    private PadPage[] _pages;
    private Button _resume;
    private CheckButton _magic, _speed, _tilt, _slow, _vault, _attempt, _smooth, _knives, _stamina, _sounds, _shake, _hints;
    private HSlider _agility, _station, _slowSpeed;
    private Label _agilityLabel, _stationLabel, _slowLabel;
    private Button _go;
    private OptionButton _rate, _weapon;
    private HSlider _familiar, _weight, _parts;
    private Label _familiarLabel, _weightLabel, _partsLabel;
    private readonly List<(CheckButton Button, System.Func<bool> Now)> _more = new();
    private bool _stationPressed;
    private readonly List<(CheckButton Button, MoveSet Set)> _sets = new();
    private bool _usingPad;
    private bool _hudWasVisible;

    public override void _Ready()
    {
        Layer = 50;
        ProcessMode = ProcessModeEnum.Always;
        Visible = false;
        UsePad();

        var shade = new ColorRect { Color = new Color(0.04f, 0.05f, 0.07f, 0.88f) };
        AddChild(shade);
        shade.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var margin = new MarginContainer();
        AddChild(margin);
        margin.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 32);

        var columns = new HBoxContainer();
        columns.AddThemeConstantOverride("separation", 40);
        margin.AddChild(columns);

        var scroll = new ScrollContainer { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, CustomMinimumSize = new Vector2(265f, 0f) };
        columns.AddChild(scroll);
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(250f, 0f) };
        left.AddThemeConstantOverride("separation", 7);
        scroll.AddChild(left);
        var title = new Label { Text = "Paused" };
        title.AddThemeFontSizeOverride("font_size", 30);
        left.AddChild(title);
        left.AddChild(new Label { Text = "Class" });
        ClassPicker = new OptionButton();
        foreach (var name in DemoPlayer.ClassNames) ClassPicker.AddItem(name);
        ClassPicker.ItemSelected += i => { Player.UseClass(DemoPlayer.ClassNames[(int)i]); ShowMoves(); };
        left.AddChild(ClassPicker);
        _resume = new Button { Text = "Resume" };
        _resume.Pressed += Close;
        left.AddChild(_resume);
        _stationLabel = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart };
        left.AddChild(_stationLabel);
        _station = new HSlider { MinValue = 0, MaxValue = TestStations.All.Length - 1, Step = 1 };
        _station.ValueChanged += _ => ShowStation();
        left.AddChild(_station);
        // Straight from the slider too. On letting go, so the press doesn't also jump
        _station.GuiInput += e =>
        {
            if (e.IsActionPressed("ui_accept")) _stationPressed = true;
            else if (e.IsActionReleased("ui_accept") && _stationPressed) { _stationPressed = false; _station.AcceptEvent(); GoToStation(); }
        };
        _station.FocusExited += () => _stationPressed = false;
        _go = new Button { Text = "Go to this station" };
        _go.Pressed += GoToStation;
        left.AddChild(_go);
        _magic = new CheckButton { Text = "Magic moves" };
        _magic.Toggled += on => { Player.Motor.AllowMagic = on; Refresh(); };
        left.AddChild(_magic);
        _stamina = new CheckButton { Text = "Stamina" };
        _stamina.Toggled += on => Player.Motor.UseStamina = on;
        left.AddChild(_stamina);
        _hints = new CheckButton { Text = "Move hints" };
        _hints.Toggled += on => Player.Animator.Hints.Enabled = on;
        left.AddChild(_hints);
        _sounds = new CheckButton { Text = "Movement sounds" };
        _sounds.Toggled += on => Player.Animator.Sounds.Enabled = on;
        left.AddChild(_sounds);
        _shake = new CheckButton { Text = "Camera shake and rumble" };
        _shake.Toggled += on => Player.Animator.Impacts.Shake = on;
        left.AddChild(_shake);
        _slow = new CheckButton { Text = "Slow motion button" };
        _slow.Toggled += on => Player.SlowMotion.Allowed = on;
        left.AddChild(_slow);
        _slowLabel = new Label();
        left.AddChild(_slowLabel);
        _slowSpeed = new HSlider { MinValue = 10, MaxValue = 90, Step = 5 };
        _slowSpeed.ValueChanged += value => { Player.SlowMotion.Scale = (float)value / 100f; ShowSlowSpeed(); };
        left.AddChild(_slowSpeed);
        void Add(string text, System.Func<bool> now, System.Action<bool> set)
        {
            var button = new CheckButton { Text = text };
            button.Toggled += on => { set(on); Refresh(); };
            left.AddChild(button);
            _more.Add((button, now));
        }
        var motor = Player.Motor;
        Add("Limb climbing", () => motor.LimbClimbing, on => motor.LimbClimbing = on);
        Add("Take cover by itself", () => motor.AutoCover, on => motor.AutoCover = on);
        Add("Tucked side aerials", () => Player.Animator.TuckedAerials, on => Player.Animator.TuckedAerials = on);
        Add("Move limbs in ragdoll", () => motor.Ragdoll.LimbControl, on => motor.Ragdoll.LimbControl = on);
        Add("Grab things in ragdoll", () => motor.Ragdoll.CanGrab, on => motor.Ragdoll.CanGrab = on);
        Add("Falls and mistakes hurt", () => motor.FallDamage, on => motor.FallDamage = on);
        Add("Hand on nearby walls", () => Player.Animator.Hands.TouchWalls, on => Player.Animator.Hands.TouchWalls = on);
        Add("Push enemies by running", () => Player.Classes.Shover.Enabled, on => Player.Classes.Shover.Enabled = on);
        Add("Aim sway", () => Player.Camera.AimSway, on => Player.Camera.AimSway = on);
        Add("Practice enemies", () => Player.Enemies, on => Player.Enemies = on);
        Add("Weapon and fight sounds", () => Player.HitSounds.Enabled, on => Player.HitSounds.Enabled = on);
        Add("Grunts and effort", () => Player.Animator.Sounds.Voice, on => Player.Animator.Sounds.Voice = on);
        Add("Hall ambience", () => Player.Ambience.VolumeDb > -60f, on => Player.Ambience.VolumeDb = on ? -4f : -80f);
        Add("Moves panel without a class", () => Player.Pad.AlwaysShown, on => Player.Pad.AlwaysShown = on);
        Add("Pad labels: B at the bottom", () => PadButtons.NintendoStyle, on => PadButtons.NintendoStyle = on);
        _vault = new CheckButton { Text = $"Auto vault (agility {Player.Motor.AutoVaultRating}+)" };
        _vault.Toggled += on => Player.Motor.AutoVault = on;
        left.AddChild(_vault);
        _knives = new CheckButton { Text = "Infinite knives" };
        _knives.Toggled += on => Player.Weapons.InfiniteKnives = on;
        left.AddChild(_knives);
        _attempt = new CheckButton { Text = "Attempt moves you may fail" };
        _attempt.Toggled += on => { Player.Motor.AttemptBeyondSkill = on; Refresh(); };
        left.AddChild(_attempt);
        _smooth = new CheckButton { Text = "Motion smoothing" };
        _smooth.Toggled += on => Player.Smoother.Enabled = on;
        left.AddChild(_smooth);
        _speed = new CheckButton { Text = "Speed effects" };
        _speed.Toggled += on => Player.Camera.SpeedEffects = on;
        left.AddChild(_speed);
        _tilt = new CheckButton { Text = "First-person tilt" };
        _tilt.Toggled += on => Player.Camera.FirstPersonTilt = on;
        left.AddChild(_tilt);
        foreach (var (name, set) in new[] { ("Climbing moves", MoveSet.Climbing), ("Parkour moves", MoveSet.Parkour), ("Free-running moves", MoveSet.Freerunning) })
        {
            var layer = new CheckButton { Text = name };
            layer.Toggled += on => { Player.Motor.Moves = on ? Player.Motor.Moves | set : Player.Motor.Moves & ~set; Refresh(); };
            left.AddChild(layer);
            _sets.Add((layer, set));
        }
        var random = new Button { Text = "New random course" };
        random.Pressed += () => { Close(); Course.Go(GD.Randi() % 10000); };
        left.AddChild(random);
        _agilityLabel = new Label();
        left.AddChild(_agilityLabel);
        _agility = new HSlider { MinValue = AgilityTable.Min, MaxValue = AgilityTable.Max, Step = 1 };
        _agility.ValueChanged += value => { Player.Motor.Agility.Rating = (int)value; Refresh(); };
        left.AddChild(_agility);
        AddFamiliarity(left);
        AddGrappling(left);
        AddBodyParts(left);
        var modules = new Button { Text = "Main menu" };
        modules.Pressed += () => StartMenu.Back(GetTree());
        left.AddChild(modules);
        var quit = new Button { Text = "Quit" };
        quit.Pressed += () => GetTree().Quit();
        left.AddChild(quit);

        _moves = new RichTextLabel { BbcodeEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };
        _moves.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        var right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 10);
        columns.AddChild(right);
        right.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 14f) }); // the capture buttons are above
        var top = new HBoxContainer();
        right.AddChild(top);
        _pages = PadPages.All();
        Tabs = new TabBar { FocusMode = Control.FocusModeEnum.None, ClipTabs = false };
        Tabs.AddTab("Moves");
        foreach (var page in _pages) Tabs.AddTab(page.Title);
        Tabs.TabChanged += _ => ShowTab();
        top.AddChild(new Label { Text = $"{PadButtons.Name(JoyButton.LeftShoulder)} " });
        top.AddChild(Tabs);
        top.AddChild(new Label { Text = $" {PadButtons.Name(JoyButton.RightShoulder)}" });
        right.AddChild(_moves);
        Sheet = new PadSheetView { SizeFlagsVertical = Control.SizeFlags.ExpandFill, Visible = false };
        right.AddChild(Sheet);
    }

    // Godot's own menu actions have no gamepad buttons by default
    public static void UsePad()
    {
        foreach (var (action, button) in new[] { ("ui_accept", JoyButton.A), ("ui_cancel", JoyButton.B) })
        {
            var press = new InputEventJoypadButton { ButtonIndex = button, Device = -1 };
            if (!InputMap.ActionHasEvent(action, press)) InputMap.ActionAddEvent(action, press);
        }
    }

    public override void _Input(InputEvent e)
    {
        bool pad = e is InputEventJoypadButton or InputEventJoypadMotion { AxisValue: > 0.3f or < -0.3f };
        if (pad || e is InputEventKey or InputEventMouseButton)
        {
            if (_usingPad != pad && Visible) { _usingPad = pad; Refresh(); }
            _usingPad = pad;
        }
        int turn = !Visible ? 0 : e is InputEventJoypadButton { Pressed: true } b ? (b.ButtonIndex == JoyButton.RightShoulder ? 1 : b.ButtonIndex == JoyButton.LeftShoulder ? -1 : 0)
            : e is InputEventKey { Pressed: true } k ? (k.Keycode == Key.Pagedown ? 1 : k.Keycode == Key.Pageup ? -1 : 0) : 0;
        if (turn != 0)
        {
            Tabs.CurrentTab = Mathf.PosMod(Tabs.CurrentTab + turn, Tabs.TabCount);
            GetViewport().SetInputAsHandled();
            return;
        }
        // The right button closes when let go, so the press doesn't also crouch the player
        bool back = Visible && e is InputEventJoypadButton && e.IsActionReleased("ui_cancel");
        if (!back && !e.IsActionPressed("pause")) return;
        if (Visible) Close(); else Open();
        GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        if (!Visible) return;
        float scroll = Input.GetAxis("look_up", "look_down") * 900f * (float)delta;
        if (Mathf.Abs(scroll) > 0.5f) (Sheet.Visible ? Sheet.GetVScrollBar() : _moves.GetVScrollBar()).Value += scroll;
    }

    public void Open()
    {
        if (Visible) return;
        Visible = true;
        _hudWasVisible = Hud.Visible;
        Hud.Visible = false;
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _magic.SetPressedNoSignal(Player.Motor.AllowMagic);
        _stamina.SetPressedNoSignal(Player.Motor.UseStamina);
        _hints.SetPressedNoSignal(Player.Animator.Hints.Enabled);
        _sounds.SetPressedNoSignal(Player.Animator.Sounds.Enabled);
        _shake.SetPressedNoSignal(Player.Animator.Impacts.Shake);
        _speed.SetPressedNoSignal(Player.Camera.SpeedEffects);
        _slow.SetPressedNoSignal(Player.SlowMotion.Allowed);
        _vault.SetPressedNoSignal(Player.Motor.AutoVault);
        _knives.SetPressedNoSignal(Player.Weapons.InfiniteKnives);
        _attempt.SetPressedNoSignal(Player.Motor.AttemptBeyondSkill);
        _smooth.SetPressedNoSignal(Player.Smoother.Enabled);
        _tilt.SetPressedNoSignal(Player.Camera.FirstPersonTilt);
        foreach (var (button, now) in _more) button.SetPressedNoSignal(now());
        _slowSpeed.SetValueNoSignal(Mathf.Round(Player.SlowMotion.Scale * 100f));
        ShowSlowSpeed();
        _station.SetValueNoSignal(Stations.Current);
        ShowStation();
        ClassPicker.Select(Mathf.Max(0, System.Array.IndexOf(DemoPlayer.ClassNames, Player.Classes.Kit?.Definition.Name)));
        string picked = Player.WeaponInHand ?? PickedWeapon;
        ListWeapons();
        _weapon.Select(Mathf.Max(0, WeaponIds.IndexOf(picked)));
        ShowFamiliarity();
        ShowGrappling();
        ShowMoves();
        _moves.ScrollToLine(0);
        _resume.GrabFocus();
    }

    public void Close()
    {
        if (!Visible) return;
        Visible = false;
        Hud.Visible = _hudWasVisible;
        GetTree().Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Captured;
    }

    private void ShowTab()
    {
        int page = Tabs.CurrentTab - 1;
        _moves.Visible = page < 0;
        Sheet.Visible = page >= 0;
        if (page < 0) return;
        Sheet.Show(_pages[page]);
        Sheet.ScrollVertical = 0;
    }

    // The switches follow the class, which sets both
    private void ShowMoves()
    {
        foreach (var (button, set) in _sets) button.SetPressedNoSignal(Player.Motor.Allows(set));
        _agility.SetValueNoSignal(Player.Motor.Row.Rating);
        Refresh();
    }

    // --- weapon familiarity, for testing

    private const int Parts = 4;
    private readonly List<string> WeaponIds = new();
    private string PickedWeapon => WeaponIds[_weapon.Selected];

    private void AddFamiliarity(Container left)
    {
        var known = Player.Familiarity;
        left.AddChild(new Label { Text = "Familiarity gain" });
        _rate = new OptionButton();
        foreach (var name in new[] { "Off", "Normal", "x10", "x100", "Max" }) _rate.AddItem(name);
        _rate.ItemSelected += i => { known.Rate = (GainRate)(int)i; ShowFamiliarity(); };
        left.AddChild(_rate);
        _weapon = new OptionButton();
        ListWeapons();
        _weapon.ItemSelected += _ => ShowFamiliarity();
        left.AddChild(_weapon);
        _familiarLabel = new Label();
        left.AddChild(_familiarLabel);
        _familiar = new HSlider { MinValue = 0, MaxValue = 100, Step = 5 };
        _familiar.ValueChanged += value => { known.SetLevel(PickedWeapon, (float)value / 100f); ShowFamiliarity(); };
        left.AddChild(_familiar);
        _weightLabel = new Label();
        left.AddChild(_weightLabel);
        _weight = new HSlider { MinValue = 50, MaxValue = 150, Step = 10 };
        _weight.ValueChanged += value => { known.SetWeight(PickedWeapon, (float)value / 100f); ShowFamiliarity(); };
        left.AddChild(_weight);
        _partsLabel = new Label();
        left.AddChild(_partsLabel);
        _parts = new HSlider { MinValue = 0, MaxValue = Parts, Step = 1 };
        _parts.ValueChanged += value => { for (int i = 1; i <= Parts; i++) Fit(PickedWeapon, $"part {i}", i <= (int)value ? "new" : "stock"); ShowFamiliarity(); };
        left.AddChild(_parts);
        var reset = new Button { Text = "Reset familiarity" };
        reset.Pressed += () => { known.Reset(); ShowFamiliarity(); };
        left.AddChild(reset);
    }

    // Everyone's, then those taken from enemies
    private void ListWeapons()
    {
        WeaponIds.Clear();
        WeaponIds.AddRange(DemoPlayer.WeaponNames.Keys);
        WeaponIds.AddRange(Player.Weapons.Items.Where(i => i.Taken || i.Made != null).Select(i => i.Id));
        _weapon.Clear();
        foreach (var id in WeaponIds) _weapon.AddItem(Player.NameOf(id));
    }

    private void Fit(string weapon, string slot, string part)
    {
        if (Player.Familiarity.PartOf(weapon, slot) == null) Player.Familiarity.SetPart(weapon, slot, "stock");
        Player.Familiarity.SetPart(weapon, slot, part);
    }

    private void ShowFamiliarity()
    {
        var known = Player.Familiarity;
        _rate.Select((int)known.Rate);
        _familiar.Editable = known.Rate != GainRate.Max;
        _familiar.SetValueNoSignal(known.Learned(PickedWeapon) * 100f);
        _familiarLabel.Text = Player.FamiliarityText(PickedWeapon);
        _weight.SetValueNoSignal(known.WeightOf(PickedWeapon) * 100f);
        _weightLabel.Text = $"Weight, as if modded: {known.WeightOf(PickedWeapon) * 100f:0}%";
        int changed = Enumerable.Range(1, Parts).Count(i => known.PartOf(PickedWeapon, $"part {i}") == "new");
        _parts.SetValueNoSignal(changed);
        _partsLabel.Text = $"Changed parts: {changed}";
    }

    private OptionButton _escapes;
    private readonly List<(Label Label, HSlider Slider, string Name, System.Func<int> Now)> _stats = new();

    // How soon a held enemy gets out, and the player's own stats
    private void AddGrappling(Container left)
    {
        left.AddChild(new Label { Text = "Held enemies escape" });
        _escapes = new OptionButton();
        foreach (var name in new[] { "Never", "Slowly", "Normally", "Fast" }) _escapes.AddItem(name);
        _escapes.ItemSelected += i => Player.Classes.EscapeTime = (EscapeTime)(int)i;
        left.AddChild(_escapes);
        var stats = Player.Classes.Self.Stats;
        void Add(string name, System.Func<int> now, System.Action<int> set)
        {
            var label = new Label();
            var slider = new HSlider { MinValue = 1, MaxValue = 20, Step = 1 };
            slider.ValueChanged += value => { set((int)value); ShowGrappling(); };
            left.AddChild(label);
            left.AddChild(slider);
            _stats.Add((label, slider, name, now));
        }
        Add("Strength", () => stats.Strength, v => stats.Strength = v);
        Add("Endurance", () => stats.Endurance, v => stats.Endurance = v);
        Add("Wisdom", () => stats.Wisdom, v => stats.Wisdom = v);
        Add("Charisma", () => stats.Charisma, v => stats.Charisma = v);
    }

    // Off is one health bar for everyone
    private void AddBodyParts(Container left)
    {
        var parts = new CheckButton { Text = "Health for each body part" };
        parts.Toggled += on => Player.BodyParts = on;
        left.AddChild(parts);
        _more.Add((parts, () => Player.BodyParts));
    }

    private void ShowGrappling()
    {
        _escapes.Select((int)Player.Classes.EscapeTime);
        foreach (var (label, slider, name, now) in _stats) { slider.SetValueNoSignal(now()); label.Text = $"{name} {now()}"; }
    }

    private void GoToStation() { Close(); Stations.Go((int)_station.Value); }

    private void ShowStation()
    {
        var station = TestStations.All[(int)_station.Value];
        _stationLabel.Text = $"Station {(int)_station.Value + 1} of {TestStations.All.Length}: {station.Title}{(_usingPad ? $"  ({PadButtons.Name(JoyButton.A)} goes there)" : "  (Enter goes there)")}";
    }

    private void ShowSlowSpeed() => _slowLabel.Text = $"Slow motion speed: {_slowSpeed.Value:0}%";

    private void Refresh()
    {
        var motor = Player.Motor;
        var row = motor.Row;
        _agilityLabel.Text = $"Agility {row.Rating} ({row.Label})";
        ShowStation();
        ShowTab(); // the letters may have changed

        var text = new StringBuilder("[table=3]");
        string group = "";
        foreach (var move in MoveList.All.Append(SlowMove).Where(m => MoveList.Included(m, motor)).Concat(Player.Classes.Kit == null ? ParkourWeapons.ParkourWeapons.Moves : []))
        {
            if (move.Group != group)
            {
                group = move.Group;
                text.Append($"[cell][font_size=20]{group}[/font_size][/cell][cell] [/cell][cell] [/cell]");
            }
            int at = MoveList.UnlocksAt(move);
            bool tooLow = row.Rating < at, noMagic = move.Magic && !motor.AllowMagic;
            string color = tooLow || noMagic ? "#6b7480" : "#e8edf2";
            string note = tooLow ? $"Agility {at}{(motor.AttemptBeyondSkill && !noMagic && move.Needs is not (null or Maneuver.Roll) && move.From == 1 ? ", fails before" : "")}" : noMagic ? "Magic is off" : Limit(move, row);
            text.Append($"[cell padding=12,2,12,2][color={color}]{move.Name}[/color][/cell]");
            text.Append($"[cell padding=0,2,12,2][color={color}]{MoveList.HowTo(move, _usingPad)}[/color][/cell]");
            text.Append($"[cell padding=0,2,0,2][color={(tooLow || noMagic ? color : "#8fd0dc")}]{note}[/color][/cell]");
        }
        _moves.Text = text.Append("[/table]").ToString();
    }

    public static readonly MoveInfo SlowMove = new("Weapons", "Slow motion", null, "{slowmo} on and off");

    private string Limit(MoveInfo move, AgilityRow row) => move.Name switch
    {
        "Sprint" when Player.Motor.UseStamina => $"tires in {Player.Motor.SprintLasts:0} s",
        "Wall kick" => $"{row.WallKicks} in a row",
        "Wall run" => $"{row.WallRuns} x {row.WallRunTime:0.0} s",
        "Second air dash" => $"{row.AirDashes} in the air",
        "Ledge grab" or "Bar swing" or "Pole climb" => $"grip {row.GripTime:0} s",
        "Mantle" => $"up to {row.MantleMaxHeight:0.0} m",
        "Step up" => $"up to {row.StepUpHeight:0.0} m",
        "Vault" => $"up to {row.VaultHeight:0.0} m",
        "Ledge jump" => $"{row.LedgeJumpReach:0.0} m",
        _ => "",
    };
}
