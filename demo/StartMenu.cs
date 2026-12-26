using System;
using System.Linq;
using Godot;
using ParkourMovement;
using ParkourWeapons;

// The first screen: pick a module and start in it. Most of them are places on the test map; weapon crafting has a scene of its own.
// "-- --module=<id>" and "-- --building=<path>" go straight there.
public partial class StartMenu : Control
{
    public const string Scene = "res://demo/start_menu.tscn", Map = "res://demo/parkour_test.tscn", Bench = "res://demo/workshop.tscn";

    // Arrive runs once the scene is up
    public sealed record Module(string Id, string Title, string Blurb, string Scene, Action<Node> Arrive = null);

    public static readonly Module[] Modules =
    [
        new("tutorial", "Tutorial", "Eight short lessons: moving, the three modes, climbing, fighting and weapons.", Map, map => { Crafted(map); map.AddChild(new Tutorial { Name = "Tutorial", Player = map.GetNode<DemoPlayer>("Player") }); }),
        Place("campaign", TavernCampaign.Title, "Through the tavern, waves of enemies in the back room, then the boss. Beat him to win. You play as the class picked for the arena.", TavernCampaign.Title, player => player.UseClass(ArenaClass)),
        Place("parkour", "Parkour course", "Run, vault, wall-run and flip through the test course. The pause menu has every station.", "Walk, run, sprint"),
        Place("climbing", "Climbing wall", "Move one hand or foot at a time up the wall.", "Limb climbing", player => player.Motor.LimbClimbing = true),
        Place("weapons", "Weapons range", "Pistol, knives, hammer, and whatever you made at the crafting bench.", "Knife", TakeUp),
        Place("arena", "Class arena", "Fight as the class picked beside it.", "Class arena", player => player.UseClass(ArenaClass)),
        Place("swords", "Sword yard", "Steer the blade yourself against a swordsman and a practice post, as the class picked for the arena.", "Sword yard", player => { player.UseClass(ArenaClass); player.Classes.ToggleSword(); }),
        new("random", "Random course", "Every obstacle once, in a new order each time.", Map, map => { Crafted(map); map.GetNode<RandomCourse>("RandomCourse").Go(GD.Randi() % 10000); }),
        Place("buildings", "Building yard", "Parkour through buildings from the BuildingModule. Drop a .building.json on the window to load your own.", "Building yard:"),
        new("crafting", "Weapon crafting", "Whittle, knap and bind your own knife, club or hammer, then fight with it.", Bench),
    ];

    public static WeaponFamiliarity Practice { get; private set; }     // kept from one module to the next. Null when a scene is run by itself
    public static string ArenaClass = "Fighter";
    public static string InHand;        // the crafted weapon to arrive at the range with

    private static string Credits => $"Parkour Movement v{ProjectSettings.GetSetting("application/config/version", "0.0.0")}\nAftab Sedehi — game tester\nAnimations, sounds, models and code by others: see the CREDITS.md files and THIRD_PARTY.md.";

    private static bool _started;

    private Label _blurb;
    private TextureRect _view;
    private VBoxContainer _list;
    private bool _leaving;

    private static Module Place(string id, string title, string blurb, string station, Action<DemoPlayer> then = null) => new(id, title, blurb, Map, map =>
    {
        Crafted(map);
        map.GetNode<TestStations>("Stations").Go(Math.Max(0, Array.FindIndex(TestStations.All, s => s.Title.StartsWith(station))));
        then?.Invoke(map.GetNode<DemoPlayer>("Player"));
    });

    private static void Crafted(Node map) => map.AddChild(new CraftedWeapons { Name = "CraftedWeapons", Player = map.GetNode<DemoPlayer>("Player") });

    private static void TakeUp(DemoPlayer player)
    {
        if (player.Weapons.Items.Find(i => i.Made != null && i.Id.EndsWith("#" + InHand)) is { } mine) player.Weapons.Draw(mine);
        InHand = null;
    }

    public static void Go(SceneTree tree, string id) => Go(tree, Modules.First(m => m.Id == id));

    public static void Go(SceneTree tree, Module module)
    {
        Practice ??= new();
        Enter(tree, module.Scene);
        if (module.Arrive == null) return;
        void There() { tree.SceneChanged -= There; module.Arrive(tree.CurrentScene); }
        tree.SceneChanged += There;
    }

    public static void Back(SceneTree tree) => Enter(tree, Scene);

    private static void Enter(SceneTree tree, string scene)
    {
        tree.Paused = false;
        Input.MouseMode = Input.MouseModeEnum.Visible;      // the map takes it back
        tree.ChangeSceneToFile(scene);
    }

    public override void _Ready()
    {
        PauseMenu.UsePad();
        Lay();
        MenuSounds.Hear(this);
        if (_started) return;
        _started = true;
        PadButtons.NintendoStyle = false;    // as the map has it
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            // The map loads the building itself
            if (arg.StartsWith("--building=")) { var tree = GetTree(); Callable.From(() => Enter(tree, Map)).CallDeferred(); return; }
            if (arg.StartsWith("--module=") && Array.Find(Modules, m => m.Id == arg["--module=".Length..]) is { } asked) { var tree = GetTree(); Callable.From(() => Go(tree, asked)).CallDeferred(); return; }
        }
    }

    private void Lay()
    {
        AddChild(new ColorRect { Color = new Color("1b1e22") });
        AddChild(_view = new TextureRect { ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize, StretchMode = TextureRect.StretchModeEnum.KeepAspectCovered });
        // Dark on the left, where the list is
        AddChild(new TextureRect
        {
            ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
            Texture = new GradientTexture2D { Width = 256, Height = 4, FillTo = Vector2.Right, Gradient = new Gradient { Offsets = [0f, 0.32f, 0.62f], Colors = [new Color(0.07f, 0.08f, 0.09f, 0.97f), new Color(0.07f, 0.08f, 0.09f, 0.88f), new Color(0.07f, 0.08f, 0.09f, 0f)] } },
        });
        var margin = new MarginContainer();
        AddChild(margin);
        foreach (Control full in GetChildren().Cast<Control>()) { full.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect); full.MouseFilter = MouseFilterEnum.Ignore; }
        foreach (var side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 40);

        margin.AddChild(_list = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ShrinkBegin, CustomMinimumSize = new Vector2(330f, 0f) });
        _list.AddThemeConstantOverride("separation", 4);
        var title = new Label { Text = "Parkour Movement" };
        title.AddThemeFontSizeOverride("font_size", 34);
        _list.AddChild(title);
        var pick = new Label { Text = "Pick a module", Modulate = new Color(1f, 1f, 1f, 0.65f) };
        _list.AddChild(pick);
        _list.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 10f) });
        Button first = null;
        foreach (var module in Modules)
        {
            var button = Entry(module.Title, module.Blurb, module.Id);
            button.Pressed += () => Pick(module);
            first ??= button;
            if (module.Id != "arena") { _list.AddChild(button); continue; }
            var row = new HBoxContainer();
            _list.AddChild(row);
            row.AddChild(button);
            button.SizeFlagsHorizontal = SizeFlags.ExpandFill;
            var picker = new OptionButton { Name = "ArenaClass" };
            foreach (var name in DemoPlayer.ClassNames.Skip(1)) picker.AddItem(name);
            picker.Select(Math.Max(0, Array.IndexOf(DemoPlayer.ClassNames, ArenaClass) - 1));
            picker.ItemSelected += i => ArenaClass = DemoPlayer.ClassNames[i + 1];
            row.AddChild(picker);
        }
        var credits = Entry("Credits", Credits, "");
        credits.Pressed += () => _blurb.Text = Credits;
        _list.AddChild(credits);
        var quit = Entry("Quit", "", "");
        quit.Pressed += () => GetTree().Quit();
        _list.AddChild(quit);
        // Down goes entry by entry. Left to itself it goes to the class list, which is as wide as its longest name.
        var entries = Modules.Select(m => (Button)_list.FindChild(m.Id, true, false)).Append(credits).Append(quit).ToArray();
        for (int i = 0; i < entries.Length; i++)
        {
            var next = entries[(i + 1) % entries.Length];   // down from Quit wraps to the top, up from the top to Quit
            entries[i].FocusNeighborBottom = entries[i].GetPathTo(next);
            next.FocusNeighborTop = next.GetPathTo(entries[i]);
        }
        _list.AddChild(new Control { SizeFlagsVertical = SizeFlags.ExpandFill });
        _list.AddChild(_blurb = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0f, 72f), VerticalAlignment = VerticalAlignment.Bottom });
        first.GrabFocus();
    }

    private Button Entry(string text, string blurb, string picture)
    {
        var button = new Button { Text = text, Alignment = HorizontalAlignment.Left, Name = picture == "" ? text : picture };
        button.AddThemeFontSizeOverride("font_size", 20);
        static StyleBoxFlat Box(Color fill, int bar) => new() { BgColor = fill, BorderColor = new Color("f08a3c"), BorderWidthLeft = bar, ContentMarginLeft = 14, ContentMarginRight = 12, ContentMarginTop = 5, ContentMarginBottom = 5 };
        var lit = Box(new Color(1f, 1f, 1f, 0.13f), 4);
        button.AddThemeStyleboxOverride("normal", Box(Colors.Transparent, 0));
        foreach (var state in new[] { "hover", "pressed", "focus" }) button.AddThemeStyleboxOverride(state, lit);
        button.FocusEntered += () =>
        {
            if (_blurb != null) _blurb.Text = blurb;
            string path = $"res://demo/menu/{picture}.jpg";
            if (ResourceLoader.Exists(path)) _view.Texture = GD.Load<Texture2D>(path);
        };
        button.GuiInput += e => { if (e is InputEventMouseMotion && !button.HasFocus()) button.GrabFocus(); };      // one entry lit at a time, whatever is used
        return button;
    }

    // Says so first: the map takes a moment
    private async void Pick(Module module)
    {
        if (_leaving) return;
        _leaving = true;
        _blurb.Text = "Loading " + module.Title.ToLowerInvariant();
        var tree = GetTree();
        for (int i = 0; i < 2; i++) await ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        Go(tree, module);
    }
}
