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
    public ButtonsPage Buttons { get; private set; }
    public GroundsMap Map { get; private set; }

    private PadPage[] _pages;
    private (int Map, bool Style) _pagesFor;        // the buttons they were made with
    private Button _resume, _reference;
    private readonly List<(Button Entry, ScrollContainer Page)> _groups = new();   // the six categories
    private readonly Dictionary<string, VBoxContainer> _categoryOptions = new();
    private sealed class Subgroup
    {
        public string Name, Category;
        public string[] Classes;                 // null: always shown. Else only for these classes, unless Other classes is open
        public VBoxContainer Box, Advanced;
        public Button Header, AdvancedButton;
    }
    private readonly List<Subgroup> _subgroups = new();
    private readonly Dictionary<Container, Subgroup> _byBox = new();
    private Button _otherClasses;
    private bool _otherOpen;
    private Container _left;
    private Control _right, _lists;     // options of one group, or the moves list and the gamepad sheet
    private Label _title;
    private int _group = -1;            // -1 shows the moves list
    private readonly List<System.Action> _sync = new();     // reads every option again
    private HSlider _station, _familiar;
    private OptionButton _weapon;
    private int _stationPicked, _weaponPicked;
    private bool _stationPressed, _backPressed;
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

        var column = new VBoxContainer();
        columns.AddChild(column);
        var title = new Label { Text = "Paused" };
        title.AddThemeFontSizeOverride("font_size", 30);
        column.AddChild(title);
        // More groups than fit on the screen, so it scrolls along with the pick
        var scroll = new ScrollContainer { FollowFocus = true, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(270f, 0f) };
        column.AddChild(scroll);
        var edge = new MarginContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };   // room for the frame around the first and last
        foreach (var side in new[] { "left", "right", "top", "bottom" }) edge.AddThemeConstantOverride("margin_" + side, 3);
        scroll.AddChild(edge);
        var left = new VBoxContainer { CustomMinimumSize = new Vector2(250f, 0f) };
        _left = left;
        left.AddThemeConstantOverride("separation", 4);
        edge.AddChild(left);
        _right = new VBoxContainer { SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        columns.AddChild(_right);
        _right.AddChild(new Control { CustomMinimumSize = new Vector2(0f, 14f) }); // the capture buttons are above
        _title = new Label();
        _title.AddThemeFontSizeOverride("font_size", 20);
        _right.AddChild(_title);

        _resume = Press(left, "Resume", Close);
        _resume.FocusEntered += () => ShowGroup(-1);
        ClassPicker = new OptionButton { TooltipText = "Class" };
        foreach (var name in DemoPlayer.ClassNames) ClassPicker.AddItem(name == "None" ? "No class" : name);
        ClassPicker.ItemSelected += i => { Player.UseClass(DemoPlayer.ClassNames[(int)i]); Refresh(); };
        ClassPicker.FocusEntered += () => ShowGroup(-1);
        _sync.Add(() => ClassPicker.Select(Mathf.Max(0, System.Array.IndexOf(DemoPlayer.ClassNames, Player.Classes.Kit?.Definition.Name))));
        left.AddChild(ClassPicker);
        left.AddChild(new HSeparator());
        _reference = Press(left, "Moves and buttons", () => { });
        _reference.ToggleMode = true;
        _reference.FocusEntered += () => ShowGroup(-1);
        AddOptions(left);
        left.AddChild(new HSeparator());
        Press(left, "Main menu", () => StartMenu.Back(GetTree()));
        Press(left, "Quit", () => GetTree().Quit());

        _moves = new RichTextLabel { BbcodeEnabled = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill, FocusMode = Control.FocusModeEnum.None };
        _moves.SizeFlagsVertical = Control.SizeFlags.ExpandFill;
        var right = new VBoxContainer { SizeFlagsVertical = Control.SizeFlags.ExpandFill };
        right.AddThemeConstantOverride("separation", 10);
        _right.AddChild(right);
        _lists = right;
        var top = new HBoxContainer();
        right.AddChild(top);
        _pages = PadPages.All();
        Tabs = new TabBar { FocusMode = Control.FocusModeEnum.None, ClipTabs = true, SizeFlagsHorizontal = Control.SizeFlags.ExpandFill };
        Tabs.AddTab("Moves");
        foreach (var page in _pages) Tabs.AddTab(page.Title);
        Tabs.TabChanged += _ => ShowTab();
        top.AddChild(new Label { Text = $"{PadButtons.Name(JoyButton.LeftShoulder)} " });
        top.AddChild(Tabs);
        top.AddChild(new Label { Text = $" {PadButtons.Name(JoyButton.RightShoulder)}" });
        right.AddChild(_moves);
        Sheet = new PadSheetView { SizeFlagsVertical = Control.SizeFlags.ExpandFill, Visible = false };
        right.AddChild(Sheet);

        Chain(left);
        Rechain();
        ChainButtons();
        MenuSounds.Hear(this);
    }

    // The Luchador's, and whoever else learns them
    private void AddFlying(Container flying)
    {
        Toggle(flying, "Dives find their target", () => LuchaRules.Now.FindTarget, on => LuchaRules.Now.FindTarget = on);
        Toggle(flying, "A missed dive costs time", () => LuchaRules.Now.MissHurts, on => LuchaRules.Now.MissHurts = on);
        void Rule(string text, float min, float max, float step, System.Func<LuchaRules, float> now, System.Action<LuchaRules, float> set)
            => Slide(flying, () => $"{text}: {now(LuchaRules.Now) * 100f:0}%", min * 100f, max * 100f, step * 100f, () => Mathf.Round(now(LuchaRules.Now) * 100f), v => set(LuchaRules.Now, (float)v / 100f));
        Rule("Damage", 0f, 3f, 0.1f, r => r.Damage, (r, v) => r.Damage = v);
        Rule("More for each metre fallen", 0f, 0.5f, 0.05f, r => r.PerMetre, (r, v) => r.PerMetre = v);
        Rule("How far dives carry", 0.5f, 2f, 0.1f, r => r.Reach, (r, v) => r.Reach = v);
        Rule("Springboard height", 0.5f, 2f, 0.1f, r => r.Height, (r, v) => r.Height = v);
        Press(flying, "Back to the usual numbers", () => { LuchaRules.Now = new(); Refresh(); });
    }

    // --- the options. One line each, in the group it belongs to

    private void AddOptions(Container left)
    {
        foreach (var category in new[] { "Movement", "Combat", "Classes", "World", "Practice", "System" }) Category(left, category);
        var motor = Player.Motor;
        var animator = Player.Animator;

        var movement = Group(left, "Movement");
        Toggle(movement, "Stamina", () => motor.UseStamina, on => motor.UseStamina = on);
        Toggle(movement, "Falls and mistakes hurt", () => motor.FallDamage, on => motor.FallDamage = on);
        Toggle(movement, "Attempt moves you may fail", () => motor.AttemptBeyondSkill, on => motor.AttemptBeyondSkill = on);
        Toggle(movement, "Magic moves", () => motor.AllowMagic, on => motor.AllowMagic = on);
        // The class sets these three too
        foreach (var (name, set) in new[] { ("Climbing moves", MoveSet.Climbing), ("Parkour moves", MoveSet.Parkour), ("Free-running moves", MoveSet.Freerunning) })
            Toggle(movement, name, () => motor.Allows(set), on => motor.Moves = on ? motor.Moves | set : motor.Moves & ~set);
        Toggle(movement, "Limb climbing", () => motor.LimbClimbing, on => motor.LimbClimbing = on);
        Toggle(movement, "Vault by itself (Default mode)", () => motor.AutoVault, on => motor.AutoVault = on);
        Toggle(movement, "Take cover by itself", () => motor.AutoCover, on => motor.AutoCover = on);
        Toggle(movement, "Tucked side aerials", () => animator.TuckedAerials, on => animator.TuckedAerials = on);
        Choice(movement, () => "Flip with left or right", ["Hardest you can", "Cartwheel", "One-handed cartwheel", "Side aerial"], () => (int)motor.SideMove, i => motor.SideMove = (SideMove)i);
        Toggle(movement, "Straight and twisting flips", () => motor.FlipShapes, on => motor.FlipShapes = on);
        Toggle(movement, "Handsprings over walls", () => motor.VaultSprings, on => motor.VaultSprings = on);
        Toggle(movement, "Giant swings on bars", () => motor.GiantSwings, on => motor.GiantSwings = on);
        Toggle(movement, "Release moves between bars", () => motor.ReleaseMoves, on => motor.ReleaseMoves = on);
        Slide(movement, () => $"Handstand walking speed: {motor.HandstandSpeed:0.0} m/s", 0.3, 2.5, 0.1, () => motor.HandstandSpeed, v => motor.HandstandSpeed = (float)v);
        Toggle(movement, "Hand on nearby walls", () => animator.Hands.TouchWalls, on => animator.Hands.TouchWalls = on);
        Toggle(movement, "Move limbs in ragdoll", () => motor.Ragdoll.LimbControl, on => motor.Ragdoll.LimbControl = on);
        Toggle(movement, "Grab things in ragdoll", () => motor.Ragdoll.CanGrab, on => motor.Ragdoll.CanGrab = on);

        AddSkills(left);

        var combat = Group(left, "Combat");
        Toggle(combat, "Infinite knives", () => Player.Weapons.InfiniteKnives, on => Player.Weapons.InfiniteKnives = on);
        Toggle(combat, "Aim at body parts with small stick movements", () => Player.Classes.CalledShots, on => Player.Classes.CalledShots = on);
        Toggle(combat, "Lean over a ledge to aim down", () => Player.Classes.LeansOut, on => Player.Classes.LeansOut = on);
        Toggle(combat, "Aim sway", () => Player.Camera.AimSway, on => Player.Camera.AimSway = on);
        AddFamiliarity(combat);
        Slide(combat, () => $"Combat weight: {(CombatTempo.Weight <= 0f ? "none, as quick as it gets" : $"{CombatTempo.Weight:0.0}")}", 0, 2.5, 0.1, () => CombatTempo.Weight, v => CombatTempo.Weight = (float)v);
        Slide(combat, () => $"Staff vault height: {StaffFighterKit.VaultHeight:0.0} m", 1, 6, 0.25, () => StaffFighterKit.VaultHeight, v => StaffFighterKit.VaultHeight = (float)v);
        Slide(combat, () => $"Staff vault speed: {StaffFighterKit.VaultDistance * 100f:0}%", 25, 200, 5, () => Mathf.Round(StaffFighterKit.VaultDistance * 100f), v => StaffFighterKit.VaultDistance = (float)v / 100f);
        Toggle(combat, "Staff vaults out of parkour moves", () => StaffFighterKit.VaultFromMoves, on => StaffFighterKit.VaultFromMoves = on);
        Slide(combat, () => $"Look speed while aiming: {Player.AimLookSpeed * 100f:0}%", 20, 100, 5, () => Mathf.Round(Player.AimLookSpeed * 100f), v => Player.AimLookSpeed = (float)v / 100f);
        Toggle(combat, "Aim assist on a gamepad", () => Player.AimAssist, on => Player.AimAssist = on);
        Slide(combat, () => $"Aim assist strength: {Player.AssistStrength * 100f:0}%", 0, 150, 10, () => Mathf.Round(Player.AssistStrength * 100f), v => Player.AssistStrength = (float)v / 100f);

        var shield = Group(left, "Shields");
        Toggle(shield, "A thrown shield comes back by itself", () => ShieldRules.ComesBack, on => ShieldRules.ComesBack = on);
        Toggle(shield, "Covers only what it is held in front of", () => ShieldRules.Aimed, on => ShieldRules.Aimed = on);
        Slide(shield, () => $"Bounces of a thrown shield: {ShieldRules.Bounces}", 0, 8, 1, () => ShieldRules.Bounces, v => ShieldRules.Bounces = (int)v);
        Slide(shield, () => $"Perfect block window: {ShieldRules.PerfectWindow * 1000f:0} ms", 0, 500, 50, () => Mathf.Round(ShieldRules.PerfectWindow * 1000f), v => ShieldRules.PerfectWindow = (float)v / 1000f);
        Slide(shield, () => $"Damage through a shield: {ShieldRules.Through * 100f:0}%", 0, 100, 5, () => Mathf.Round(ShieldRules.Through * 100f), v => ShieldRules.Through = (float)v / 100f);
        Slide(shield, () => $"Stamina a block costs: {ShieldRules.Cost * 100f:0}%", 0, 200, 10, () => Mathf.Round(ShieldRules.Cost * 100f), v => ShieldRules.Cost = (float)v / 100f);
        Press(shield, "Back to the usual numbers", () => { ShieldRules.Reset(); Refresh(); });

        var body = Group(left, "Body parts");
        Toggle(body, "Health for each body part", () => Player.BodyParts, on => Player.BodyParts = on);    // off is one bar for everyone
        Toggle(body, "Wounds show on the body", () => WoundMarks.Enabled, on => WoundMarks.Enabled = on);
        void Rule(string text, float min, float max, float step, System.Func<WoundRules, float> now, System.Action<WoundRules, float> set)
            => Slide(body, () => $"{text}: {now(Wounds.Rules) * 100f:0}%", min * 100f, max * 100f, step * 100f, () => Mathf.Round(now(Wounds.Rules) * 100f), v => set(Wounds.Rules, (float)v / 100f));
        Rule("Damage to the head", 0.5f, 5f, 0.25f, r => r.HeadDamage, (r, v) => r.HeadDamage = v);
        Rule("Damage to arms and legs", 0.1f, 2f, 0.1f, r => r.LimbDamage, (r, v) => r.LimbDamage = v);
        Rule("Toughness of each part", 0.25f, 4f, 0.25f, r => r.Toughness, (r, v) => r.Toughness = v);
        Rule("Chance to bleed", 0f, 3f, 0.1f, r => r.BleedChance, (r, v) => r.BleedChance = v);
        Rule("Blood loss", 0f, 5f, 0.25f, r => r.BloodLoss, (r, v) => r.BloodLoss = v);
        Rule("Chance to break a limb", 0f, 3f, 0.1f, r => r.BreakChance, (r, v) => r.BreakChance = v);
        Rule("Slowed by wounds", 0f, 1.5f, 0.1f, r => r.Handicap, (r, v) => r.Handicap = v);
        Rule("Healing speed", 0f, 5f, 0.25f, r => r.Healing, (r, v) => r.Healing = v);
        body.AddChild(new HSeparator());
        Toggle(body, "Broken arms and legs go limp", () => Wounds.Rules.LimpLimbs, on => Wounds.Rules.LimpLimbs = on);
        Rule("Looseness of a limp limb", 0.25f, 3f, 0.25f, r => r.Floppiness, (r, v) => r.Floppiness = v);
        Toggle(body, "Broken legs make them crawl", () => Wounds.Rules.Crawl, on => Wounds.Rules.Crawl = on);
        Choice(body, () => "They crawl with", ["One broken leg", "Both legs broken"], () => Wounds.Rules.CrawlLegs - 1, i => Wounds.Rules.CrawlLegs = i + 1);
        Rule("Crawling speed", 0.25f, 3f, 0.25f, r => r.CrawlSpeed, (r, v) => r.CrawlSpeed = v);
        Toggle(body, "Limp limbs and crawling for you too", () => Wounds.Rules.PlayerToo, on => Wounds.Rules.PlayerToo = on);
        Rule("Time a joint lock or choke takes", 0.25f, 3f, 0.25f, r => r.LockTime, (r, v) => r.LockTime = v);
        Press(body, "Back to the usual numbers", () => { Wounds.Rules = new(); Refresh(); });

        var capoeira = Group(left, "Capoeirista");
        var ginga = Ginga.Rules;
        Toggle(capoeira, "Ginga: sways, and kicks on the beat", () => ginga.Sways, on => ginga.Sways = on);     // off, every kick is on the beat
        Slide(capoeira, () => $"One sway there and back: {ginga.Sway:0.0} s", 0.6f, 2.4f, 0.1f, () => ginga.Sway, v => ginga.Sway = (float)v);
        Slide(capoeira, () => $"Time to be on the beat: {ginga.Window:0.00} s", 0.06f, 0.6f, 0.02f, () => ginga.Window, v => ginga.Window = (float)v);
        Slide(capoeira, () => $"Harder on the beat: {ginga.Bonus * 100f:0}%", 0, 100, 5, () => Mathf.Round(ginga.Bonus * 100f), v => ginga.Bonus = (float)v / 100f);
        Slide(capoeira, () => $"Quicker for each kick in rhythm: {ginga.PerRhythm * 100f:0}%", 0, 12, 1, () => Mathf.Round(ginga.PerRhythm * 100f), v => ginga.PerRhythm = (float)v / 100f);
        Toggle(capoeira, "Drum on the beat", () => ginga.Drum, on => ginga.Drum = on);
        Toggle(capoeira, "Kicks run into each other", () => ginga.Flows, on => ginga.Flows = on);
        Toggle(capoeira, "High blows pass over low moves", () => ginga.Ducks, on => ginga.Ducks = on);
        Toggle(capoeira, "Sweeps always trip", () => ginga.AlwaysTrips, on => ginga.AlwaysTrips = on);
        Slide(capoeira, () => $"Tripped for {ginga.Trip:0.0} s", 0.5f, 4f, 0.1f, () => ginga.Trip, v => ginga.Trip = (float)v);

        var impact = Group(left, "Hit impact");
        Toggle(impact, "Hits have impact", () => HitImpact.Enabled, on => HitImpact.Enabled = on);
        Toggle(impact, "When you are hit too", () => HitImpact.WhenHit, on => HitImpact.WhenHit = on);
        void Feel(string text, System.Func<ImpactRules, float> now, System.Action<ImpactRules, float> set)
            => Slide(impact, () => $"{text}: {now(HitImpact.Rules) * 100f:0}%", 0, 300, 10, () => Mathf.Round(now(HitImpact.Rules) * 100f), v => set(HitImpact.Rules, (float)v / 100f));
        Feel("Freeze", r => r.Freeze, (r, v) => r.Freeze = v);
        Feel("Camera shake", r => r.Shake, (r, v) => r.Shake = v);
        Feel("Controller rumble", r => r.Rumble, (r, v) => r.Rumble = v);
        Feel("Knocked off balance", r => r.Reaction, (r, v) => r.Reaction = v);
        Feel("Sparks", r => r.Sparks, (r, v) => r.Sparks = v);
        Feel("Thump of heavy hits", r => r.Thump, (r, v) => r.Thump = v);
        Press(impact, "Back to the usual feel", () => { HitImpact.Rules = new(); Refresh(); });

        AddFlying(Group(left, "Flying moves"));

        var enemies = Group(left, "Enemies");
        Toggle(enemies, "Practice enemies", () => Player.Enemies, on => Player.Enemies = on);
        string[] dummies = [DemoPlayer.PlainFew, DemoPlayer.EveryWeapon, .. DemoPlayer.DummyNames.Values];
        Choice(enemies, () => "Which", dummies, () => System.Array.IndexOf(dummies, Player.LineUp), i => Player.LineUp = dummies[i]);
        Slide(enemies, () => $"How eager they are: {(Player.DummyDrive <= 0f ? "they never attack" : $"{Player.DummyDrive * 100f:0}%")}", 0, 100, 10, () => Mathf.Round(Player.DummyDrive * 100f), v => Player.DummyDrive = (float)v / 100f);
        Toggle(enemies, "Their swords parry", () => Player.DummiesParry, on => Player.DummiesParry = on);
        Toggle(enemies, "Push enemies by running", () => Player.Classes.Shover.Enabled, on => Player.Classes.Shover.Enabled = on);
        Choice(enemies, () => "Held enemies escape", ["Never", "Slowly", "Normally", "Fast"], () => (int)Player.Classes.EscapeTime, i => Player.Classes.EscapeTime = (EscapeTime)i);
        AddFightingEnemies(enemies);
        AddAllies(Group(left, "Allies"));

        var props = Group(left, "Props");
        Toggle(props, "Things to grab and break", () => Player.PropSpots?.On ?? true, on => Player.PropSpots.On = on);
        Toggle(props, "They can break", () => Prop.Rules.Breakable, on => Prop.Rules.Breakable = on);
        Toggle(props, "Light up the one in reach", () => Prop.Rules.Glow, on => Prop.Rules.Glow = on);
        void Much(string text, float min, float max, float step, System.Func<PropRules, float> now, System.Action<PropRules, float> set)
            => Slide(props, () => $"{text}: {now(Prop.Rules) * 100f:0}%", min * 100f, max * 100f, step * 100f, () => Mathf.Round(now(Prop.Rules) * 100f), v => set(Prop.Rules, (float)v / 100f));
        Much("Toughness", 0.25f, 5f, 0.25f, r => r.Toughness, (r, v) => r.Toughness = v);
        Much("Throwing speed", 0.5f, 2f, 0.1f, r => r.Throw, (r, v) => r.Throw = v);
        Much("Damage to people", 0f, 3f, 0.25f, r => r.Hurt, (r, v) => r.Hurt = v);
        Much("Number of pieces", 0.25f, 2f, 0.25f, r => r.Pieces, (r, v) => r.Pieces = v);
        Slide(props, () => $"Pieces lie for {Prop.Rules.Lie:0} s", 1, 60, 1, () => Prop.Rules.Lie, v => Prop.Rules.Lie = (float)v);
        Slide(props, () => Prop.Rules.Back <= 0f ? "New ones: never" : $"New ones after {Prop.Rules.Back:0} s", 0, 120, 5, () => Prop.Rules.Back, v => Prop.Rules.Back = (float)v);
        Press(props, "Put them all back", () => Player.PropSpots.Restock());
        Press(props, "Back to the usual numbers", () => { Prop.Rules = new(); Refresh(); });

        var gunslinger = Group(left, "Gunslinger");
        Toggle(gunslinger, "Slows time in slides, dives and the air", () => GunslingerKit.SlowsTime, on => GunslingerKit.SlowsTime = on);
        Slide(gunslinger, () => $"Focus lasts: {GunslingerKit.FocusSeconds:0.#} s", 1, 15, 0.5, () => GunslingerKit.FocusSeconds, v => GunslingerKit.FocusSeconds = (float)v);
        Slide(gunslinger, () => $"Focus fills in: {GunslingerKit.RefillSeconds:0.#} s", 0.5, 20, 0.5, () => GunslingerKit.RefillSeconds, v => GunslingerKit.RefillSeconds = (float)v);
        Slide(gunslinger, () => $"Dive speed: {GunslingerKit.DiveSpeed:0.#} m/s", 4, 12, 0.5, () => GunslingerKit.DiveSpeed, v => GunslingerKit.DiveSpeed = (float)v);

        var boxing = Group(left, "Boxing and clinch");
        Slide(boxing, () => $"Roll under lasts {BoxerKit.RollTime:0.00} s", 0.3, 1, 0.05, () => BoxerKit.RollTime, v => BoxerKit.RollTime = (float)v);
        Slide(boxing, () => $"Feint fools them for {BoxerKit.FooledFor:0.0} s", 0, 2, 0.1, () => BoxerKit.FooledFor, v => BoxerKit.FooledFor = (float)v);
        Slide(boxing, () => $"Body shots tire x{BoxerKit.BodyDrain:0.0}", 0, 3, 0.1, () => BoxerKit.BodyDrain, v => BoxerKit.BodyDrain = (float)v);
        Slide(boxing, () => $"Clinch gives back {Hold.ClinchRest:0} a second", 0, 60, 2, () => Hold.ClinchRest, v => Hold.ClinchRest = (float)v);
        Slide(boxing, () => $"Clinch takes {Hold.ClinchDrain:0} a second", 0, 60, 2, () => Hold.ClinchDrain, v => Hold.ClinchDrain = (float)v);

        var stats = Group(left, "Stats");
        var self = Player.Classes.Self.Stats;
        Slide(stats, () => $"Agility {motor.Row.Rating} ({motor.Row.Label})", AgilityTable.Min, AgilityTable.Max, 1, () => motor.Row.Rating, v => motor.Agility.Rating = (int)v);
        Slide(stats, () => $"Strength {self.Strength}", 1, 20, 1, () => self.Strength, v => self.Strength = (int)v);
        Slide(stats, () => $"Endurance {self.Endurance}", 1, 20, 1, () => self.Endurance, v => self.Endurance = (int)v);
        Slide(stats, () => $"Wisdom {self.Wisdom}", 1, 20, 1, () => self.Wisdom, v => self.Wisdom = (int)v);
        Slide(stats, () => $"Charisma {self.Charisma}", 1, 20, 1, () => self.Charisma, v => self.Charisma = (int)v);

        var screen = Group(left, "Camera and screen");
        Toggle(screen, "Camera shake and rumble", () => animator.Impacts.Shake, on => animator.Impacts.Shake = on);
        Toggle(screen, "Speed effects", () => Player.Camera.SpeedEffects, on => Player.Camera.SpeedEffects = on);
        Toggle(screen, "First-person tilt", () => Player.Camera.FirstPersonTilt, on => Player.Camera.FirstPersonTilt = on);
        Toggle(screen, "Motion smoothing", () => Player.Smoother.Enabled, on => Player.Smoother.Enabled = on);
        Toggle(screen, "Move hints", () => animator.Hints.Enabled, on => animator.Hints.Enabled = on);
        Toggle(screen, "Moves panel without a class", () => Player.Pad.AlwaysShown, on => Player.Pad.AlwaysShown = on);
        Toggle(screen, "Pad labels: B at the bottom", () => PadButtons.NintendoStyle, on => PadButtons.NintendoStyle = on);
        Toggle(screen, "Meters on screen", () => Player.MetersOnScreen, on => Player.MetersOnScreen = on);

        var sound = Group(left, "Sound");
        Toggle(sound, "Movement sounds", () => animator.Sounds.Enabled, on => animator.Sounds.Enabled = on);
        Toggle(sound, "Grunts and effort", () => animator.Sounds.Voice, on => animator.Sounds.Voice = on);
        Toggle(sound, "Weapon and fight sounds", () => Player.HitSounds.Enabled, on => Player.HitSounds.Enabled = on);
        Slide(sound, () => Player.Music.Enabled ? $"Fight music: {MusicShare():0}%" : "Fight music: off", 0, 100, 10, () => Player.Music.Enabled ? MusicShare() : 0,
            v => { Player.Music.Enabled = v > 0; if (v > 0) Player.Music.VolumeDb = MusicFull + Mathf.LinearToDb((float)v / 100f); });
        Toggle(sound, "Menu clicks", () => MenuSounds.Enabled, on => MenuSounds.Enabled = on);
        Choice(sound, () => "Bard's key", BardKit.KeyNames, () => BardKit.KeyIndex, i => BardKit.KeyIndex = i);
        Choice(sound, () => "Bard's scale", ["Major", "Minor"], () => BardKit.Minor ? 1 : 0, i => BardKit.Minor = i == 1);
        Choice(sound, () => "Bard's band", ["Off", "In fights", "Always"], () => (int)BardKit.Band, i => BardKit.Band = (BardBand)i);
        Toggle(sound, "Bard's staff", () => BardKit.ShowStaff, on => BardKit.ShowStaff = on);
        Toggle(sound, "Hall ambience", () => Player.Ambience.VolumeDb > -60f, on => Player.Ambience.VolumeDb = on ? -4f : -80f);
        foreach (var bus in AudioBuses.All)
        {
            string name = bus;
            Slide(sound, () => $"{name} volume: {AudioBuses.Percent(name):0}%", 0, 100, 5, () => AudioBuses.Percent(name), v => AudioBuses.SetPercent(name, (float)v));
        }

        var grounds = Group(left, "Training map");
        grounds.AddChild(Map = new GroundsMap { Player = Player, Course = Player.GetParent().GetNode("Course"), Chosen = i => { _stationPicked = i; GoToStation(); } });

        var practice = Group(left, "Practice");
        _station = Slide(practice, StationText, 0, TestStations.All.Length - 1, 1, () => _stationPicked, v => _stationPicked = (int)v);
        // Straight from the slider too. On letting go, so the press doesn't also jump
        _station.GuiInput += e =>
        {
            if (e.IsActionPressed("ui_accept")) _stationPressed = true;
            else if (e.IsActionReleased("ui_accept") && _stationPressed) { _stationPressed = false; _station.AcceptEvent(); GoToStation(); }
        };
        _station.FocusExited += () => _stationPressed = false;
        Press(practice, "Go to this station", GoToStation);
        Press(practice, "New random course", () => { Close(); Course.Go(GD.Randi() % 10000); });
        Toggle(practice, "Slow motion button", () => Player.SlowMotion.Allowed, on => Player.SlowMotion.Allowed = on);
        Slide(practice, () => $"Slow motion speed: {Player.SlowMotion.Scale * 100f:0}%", 10, 90, 5, () => Mathf.Round(Player.SlowMotion.Scale * 100f), v => Player.SlowMotion.Scale = (float)v / 100f);
        Toggle(practice, "Debug mode: top stats, nothing runs out", () => GameMode.Debug, on => { GameMode.Debug = on; Refresh(); });
        Toggle(practice, "Infinite health kits", () => Player.Kits.Infinite, on => Player.Kits.Infinite = on);
        Toggle(practice, "Health kits only stop bleeding and splint", () => Player.Kits.Delve, on => Player.Kits.Delve = on);
        Press(practice, "Take a photo", () => { Close(); Player.CreateTween().TweenCallback(Callable.From(Player.Capture.TakePhoto)).SetDelay(0.2); });
        var duelist = Group(left, "Duelist");
        void Duel(string text, float min, float max, float step, string unit, System.Func<float> now, System.Action<float> set)
            => Slide(duelist, () => $"{text}: {now():0.##}{unit}", min, max, step, () => now(), v => set((float)v));
        Duel("Blade speed", 0.5f, 3f, 0.05f, "x", () => DuelistKit.Rules.BladeSpeed, v => DuelistKit.Rules.BladeSpeed = v);
        Duel("Extra time to parry", 0f, 0.4f, 0.02f, "s", () => DuelistKit.Rules.ParryTime, v => DuelistKit.Rules.ParryTime = v);
        Duel("Time to riposte", 0.2f, 3f, 0.1f, " s", () => DuelistKit.Rules.RiposteTime, v => DuelistKit.Rules.RiposteTime = v);
        Duel("Riposte damage", 1f, 4f, 0.1f, "x", () => DuelistKit.Rules.RiposteDamage, v => DuelistKit.Rules.RiposteDamage = v);
        Duel("Lunge step", 0f, 5f, 0.1f, " m", () => DuelistKit.Rules.LungeReach, v => DuelistKit.Rules.LungeReach = v);
        Toggle(duelist, "Beating someone open disarms", () => DuelistKit.Rules.Disarms, on => DuelistKit.Rules.Disarms = on);
        Press(duelist, "Back to the usual numbers", () => { DuelistKit.Rules = new(); Refresh(); });
        AddCampaign(Group(left, "Campaign"));
        var trials = Group(left, "Timed trials");
        for (int i = 0; i < Trial.All.Length; i++)
        {
            int n = i;
            var button = Press(trials, Trial.Label(Trial.All[n]), () => { Close(); Trial.Begin(Player, n); });
            VisibilityChanged += () => button.Text = Trial.Label(Trial.All[n]);
        }

        // Last, so the groups above stay where they are
        var buttons = Group(left, "Buttons");
        buttons.AddChild(Buttons = new ButtonsPage { Kit = () => Player.Classes.Kit, Changed = Refresh });
        _sync.Add(() => { Buttons.Sync(); ChainButtons(); });
        FinishOptions();
    }

    // Its enemies have numbers of their own
    private void AddCampaign(Container group)
    {
        var rules = TavernCampaign.Rules;
        void Percent(string text, int from, int to, System.Func<float> now, System.Action<float> set) =>
            Slide(group, () => $"{text}: {now() * 100f:0}%", from, to, 10, () => Mathf.Round(now() * 100f), v => set((float)v / 100f));
        Press(group, "Start the tavern campaign", () => { Close(); Stations.Go(System.Array.FindIndex(TestStations.All, s => s.Title == TavernCampaign.Title)); });
        Slide(group, () => $"Waves: {rules.Waves}", 1, 10, 1, () => rules.Waves, v => rules.Waves = (int)v);
        Slide(group, () => $"Enemies in the first wave: {rules.FirstWave}", 1, 8, 1, () => rules.FirstWave, v => rules.FirstWave = (int)v);
        Slide(group, () => $"More with each wave: {rules.MoreEachWave}", 0, 3, 1, () => rules.MoreEachWave, v => rules.MoreEachWave = (int)v);
        Percent("Enemy health", 10, 300, () => rules.FoeHealth, v => rules.FoeHealth = v);
        Percent("Enemy damage", 0, 300, () => rules.FoeDamage, v => rules.FoeDamage = v);
        Percent("Boss health", 50, 1000, () => rules.BossHealth, v => rules.BossHealth = v);
        Percent("Boss damage", 0, 300, () => rules.BossDamage, v => rules.BossDamage = v);
        Slide(group, () => $"Helpers the boss calls: {rules.Helpers}", 0, 4, 1, () => rules.Helpers, v => rules.Helpers = (int)v);
        Percent("Furniture and bottles", 0, 200, () => rules.Clutter, v => rules.Clutter = v);
        Slide(group, () => rules.Layout == 0 ? "Where they are: new each time" : $"Where they are: layout {rules.Layout}", 0, 50, 1, () => rules.Layout, v => rules.Layout = (int)v);
    }

    private void ChainButtons()
    {
        if (!Buttons.IsInsideTree()) return;
        var header = _subgroups.First(g => g.Name == "Buttons").Header;
        Buttons.Chain(header);
        var reset = Buttons.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == "Back to the usual buttons");
        header.FocusNeighborRight = header.GetPathTo(reset);
    }

    // An entry on the left, with its own page on the right
    // Those that fight back, and how
    private void AddFightingEnemies(Container group)
    {
        var tuning = Player.FoeTuning;
        string[] kinds = [DemoPlayer.AnyClass, .. DemoPlayer.ClassNames.Where(n => n != "None").Union(EnemyType.All.Select(e => e.Name))];
        void Percent(string text, int from, int to, System.Func<float> now, System.Action<float> set) =>
            Slide(group, () => $"{text}: {now() * 100f:0}%", from, to, 5, () => Mathf.Round(now() * 100f), v => set((float)v / 100f));
        Toggle(group, "Fighting enemies", () => Player.FoesOn, on => Player.FoesOn = on);
        Choice(group, () => "Their class", kinds, () => System.Array.IndexOf(kinds, Player.FoeKind), i => Player.FoeKind = kinds[i]);
        Slide(group, () => $"How many: {Player.FoeCount}", 1, 8, 1, () => Player.FoeCount, v => Player.FoeCount = (int)v);
        Toggle(group, "Chase", () => tuning.Chase, on => tuning.Chase = on);
        Toggle(group, "Attack", () => tuning.Attack, on => tuning.Attack = on);
        Toggle(group, "Block", () => tuning.Block, on => tuning.Block = on);
        Toggle(group, "Dodge", () => tuning.Dodge, on => tuning.Dodge = on);
        Toggle(group, "Take turns", () => tuning.TakeTurns, on => tuning.TakeTurns = on);
        Slide(group, () => $"Attack at once: {tuning.AttackAtOnce}", 1, 8, 1, () => tuning.AttackAtOnce, v => tuning.AttackAtOnce = (int)v);
        Toggle(group, "Get up again", () => tuning.GetUp, on => tuning.GetUp = on);
        Toggle(group, "Hear, suspect and learn", () => tuning.Mind, on => tuning.Mind = on);
        Toggle(group, "Tough ones only fall off balance", () => tuning.Tough, on => tuning.Tough = on);
        Toggle(group, "Learn blows you repeat", () => tuning.LearnRepeats, on => tuning.LearnRepeats = on);
        Toggle(group, "Show what they think", () => tuning.ShowThoughts, on => tuning.ShowThoughts = on);
        Percent("Health", 10, 500, () => tuning.Health, v => tuning.Health = v);
        Percent("Damage", 0, 300, () => tuning.Damage, v => tuning.Damage = v);
        Percent("Speed", 20, 200, () => tuning.Speed, v => tuning.Speed = v);
        Percent("Aggression", 0, 100, () => tuning.Aggression, v => tuning.Aggression = v);
        Percent("Chance to block or dodge", 0, 100, () => tuning.BlockChance, v => tuning.BlockChance = v);
        Percent("Chance to use a health kit when hurt", 0, 100, () => tuning.HealChance, v => tuning.HealChance = v);
        Slide(group, () => $"Reaction time: {tuning.Reaction * 1000f:0} ms", 0, 1000, 50, () => Mathf.Round(tuning.Reaction * 1000f), v => tuning.Reaction = (float)v / 1000f);
        Slide(group, () => $"See as far as: {tuning.Sight:0} m", 2, 40, 1, () => tuning.Sight, v => tuning.Sight = (float)v);
    }

    // Those on the player's side, and how they go about it
    private void AddAllies(Container group)
    {
        var tuning = Player.AllyTuning;
        string[] kinds = [DemoPlayer.AnyClass, .. DemoPlayer.ClassNames.Where(n => n != "None")];
        void Percent(string text, int from, int to, System.Func<float> now, System.Action<float> set) =>
            Slide(group, () => $"{text}: {now() * 100f:0}%", from, to, 5, () => Mathf.Round(now() * 100f), v => set((float)v / 100f));
        void Metres(string text, int from, int to, System.Func<float> now, System.Action<float> set) =>
            Slide(group, () => $"{text}: {now():0.#} m", from, to, 0.5, () => now(), v => set((float)v));
        Toggle(group, "Allies", () => Player.AlliesOn, on => Player.AlliesOn = on);
        Choice(group, () => "Allies' class", kinds, () => System.Array.IndexOf(kinds, Player.AllyKind), i => Player.AllyKind = kinds[i]);
        Slide(group, () => $"Number of allies: {Player.AllyCount}", 1, 6, 1, () => Player.AllyCount, v => Player.AllyCount = (int)v);
        Choice(group, () => "They go for", ["Whoever you fight", "Whoever is nearest to you", "Whoever is nearest to them"], () => (int)tuning.Target, i => tuning.Target = (AllyTarget)i);
        Toggle(group, "Follow you (off: hold their spot)", () => tuning.Follow, on => tuning.Follow = on);
        Toggle(group, "Appear beside you when left behind", () => tuning.KeepUp, on => tuning.KeepUp = on);
        Toggle(group, "Stay out of your way", () => tuning.MakeWay, on => tuning.MakeWay = on);
        Toggle(group, "Start fights themselves", () => tuning.StartFights, on => tuning.StartFights = on);
        Toggle(group, "Fight practice enemies too", () => tuning.Practice, on => tuning.Practice = on);
        Toggle(group, "Enemies go for them too", () => tuning.DrawFire, on => tuning.DrawFire = on);
        Toggle(group, "Allies chase", () => tuning.Chase, on => tuning.Chase = on);
        Toggle(group, "Allies attack", () => tuning.Attack, on => tuning.Attack = on);
        Toggle(group, "Allies block", () => tuning.Block, on => tuning.Block = on);
        Toggle(group, "Allies dodge", () => tuning.Dodge, on => tuning.Dodge = on);
        Toggle(group, "Allies take turns", () => tuning.TakeTurns, on => tuning.TakeTurns = on);
        Slide(group, () => $"Allies on one enemy at once: {tuning.AttackAtOnce}", 1, 6, 1, () => tuning.AttackAtOnce, v => tuning.AttackAtOnce = (int)v);
        Toggle(group, "Allies can be beaten", () => tuning.CanFall, on => tuning.CanFall = on);
        Toggle(group, "Allies get up again", () => tuning.GetUp, on => tuning.GetUp = on);
        Slide(group, () => $"Allies stay down: {tuning.DownTime:0} s", 1, 30, 1, () => tuning.DownTime, v => tuning.DownTime = (float)v);
        Toggle(group, "Green ring and arrow", () => tuning.ShowMark, on => tuning.ShowMark = on);
        Toggle(group, "Allies' names and health", () => tuning.ShowName, on => tuning.ShowName = on);
        Toggle(group, "Show what allies think", () => tuning.ShowThoughts, on => tuning.ShowThoughts = on);
        Metres("Follow this close", 1, 8, () => tuning.Distance, v => tuning.Distance = v);
        Metres("Fight this far from you", 3, 32, () => tuning.Range, v => tuning.Range = v);
        Percent("Allies' health", 10, 500, () => tuning.Health, v => tuning.Health = v);
        Percent("Allies' damage", 0, 300, () => tuning.Damage, v => tuning.Damage = v);
        Percent("Allies' speed", 20, 200, () => tuning.Speed, v => tuning.Speed = v);
        Percent("Allies' aggression", 0, 100, () => tuning.Aggression, v => tuning.Aggression = v);
        Percent("Allies block or dodge", 0, 100, () => tuning.BlockChance, v => tuning.BlockChance = v);
        Slide(group, () => $"Allies' reaction time: {tuning.Reaction * 1000f:0} ms", 0, 1000, 50, () => Mathf.Round(tuning.Reaction * 1000f), v => tuning.Reaction = (float)v / 1000f);
        Metres("Allies see as far as", 2, 40, () => tuning.Sight, v => tuning.Sight = v);
    }

    // Six categories on the left; the old groups nest inside them, one level down.
    private static readonly Dictionary<string, string> CategoryOf = new()
    {
        ["Movement"] = "Movement",
        ["Combat"] = "Combat", ["Body parts"] = "Combat", ["Hit impact"] = "Combat",
        ["Skills"] = "Classes", ["Stats"] = "Classes", ["Shields"] = "Classes", ["Capoeirista"] = "Classes",
        ["Flying moves"] = "Classes", ["Gunslinger"] = "Classes", ["Boxing and clinch"] = "Classes", ["Duelist"] = "Classes",
        ["Enemies"] = "World", ["Allies"] = "World", ["Props"] = "World",
        ["Training map"] = "Practice", ["Practice"] = "Practice", ["Campaign"] = "Practice", ["Timed trials"] = "Practice",
        ["Camera and screen"] = "System", ["Sound"] = "System", ["Buttons"] = "System",
    };

    // Class tuning shown only while that class (or a skill of it) is in use
    private static readonly Dictionary<string, string[]> ClassesOf = new()
    {
        ["Shields"] = ["Shieldbearer"], ["Capoeirista"] = ["Capoeirista"], ["Flying moves"] = ["Luchador"],
        ["Gunslinger"] = ["Gunslinger"], ["Boxing and clinch"] = ["Boxer", "Grappler", "Jiu-Jitsu Fighter"], ["Duelist"] = ["Duelist"],
    };

    private void Category(Container left, string name)
    {
        int index = _groups.Count;
        var page = new ScrollContainer { FollowFocus = true, Visible = false, HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled, SizeFlagsVertical = Control.SizeFlags.ExpandFill, CustomMinimumSize = new Vector2(PageWidth + 15f, 0f), SizeFlagsHorizontal = Control.SizeFlags.ShrinkBegin };
        _right.AddChild(page);
        var edge = new MarginContainer();   // room for the frame around the first and last
        foreach (var side in new[] { "left", "top", "bottom" }) edge.AddThemeConstantOverride("margin_" + side, 3);
        page.AddChild(edge);
        var options = new VBoxContainer { CustomMinimumSize = new Vector2(PageWidth, 0f) };
        options.AddThemeConstantOverride("separation", 10);
        edge.AddChild(options);
        var entry = Press(left, name, () => First(index).GrabFocus());
        entry.ToggleMode = true;
        entry.FocusEntered += () => ShowGroup(index);
        _groups.Add((entry, page));
        _categoryOptions[name] = options;
    }

    private VBoxContainer Group(Container left, string name)
    {
        var box = new VBoxContainer();
        var sub = new Subgroup { Name = name, Category = CategoryOf[name], Classes = ClassesOf.GetValueOrDefault(name), Box = box };
        var header = new Button { Text = name, Alignment = HorizontalAlignment.Left, FocusMode = name == "Buttons" ? Control.FocusModeEnum.All : Control.FocusModeEnum.None };
        header.AddThemeFontSizeOverride("font_size", 20);
        header.Modulate = new Color("#8fd0dc");
        sub.Header = header;
        box.AddChild(header);
        _categoryOptions[sub.Category].AddChild(box);
        _subgroups.Add(sub);
        _byBox[box] = sub;
        return box;
    }

    // Sliders a player reaches for stay out; the tuning lab folds away
    private static readonly string[] FrontSliders =
    [
        "Station", "Slow motion speed", "Fight music", "Master volume", "Movement volume", "Fight volume",
        "Music volume", "Menu volume", "Ambience volume", "Agility", "Strength", "Endurance", "Wisdom",
        "Charisma", "How many", "Number of allies", "How eager", "Look speed while aiming", "Aim assist strength",
    ];

    private Container SlideTarget(Container group, System.Func<string> text)
    {
        if (!_byBox.TryGetValue(group, out var sub)) return group;
        string label = text();
        if (FrontSliders.Any(f => label.StartsWith(f))) return group;
        if (sub.Advanced == null)
        {
            sub.Advanced = new VBoxContainer { Visible = false };
            sub.AdvancedButton = new Button { Text = "Advanced \u25b8", Alignment = HorizontalAlignment.Left };
            var advanced = sub.Advanced;
            var button = sub.AdvancedButton;
            button.Pressed += () => { advanced.Visible = !advanced.Visible; button.Text = advanced.Visible ? "Advanced \u25be" : "Advanced \u25b8"; Rechain(); };
            sub.Box.AddChild(button);
            sub.Box.AddChild(advanced);
        }
        return sub.Advanced;
    }

    private void FinishOptions()
    {
        // Advanced folds go last in their group, however the rows were built
        foreach (var sub in _subgroups.Where(g => g.Advanced != null))
        {
            sub.Box.MoveChild(sub.AdvancedButton, -1);
            sub.Box.MoveChild(sub.Advanced, -1);
        }
        // Classes reads Skills, Stats, then the class groups; Practice and System in reading order too
        void Order(string category, params string[] names)
        {
            var options = _categoryOptions[category];
            for (int i = 0; i < names.Length; i++)
            {
                var box = _subgroups.First(g => g.Name == names[i]).Box;
                options.MoveChild(box, i);
            }
        }
        Order("Classes", "Skills", "Stats", "Shields", "Capoeirista", "Flying moves", "Gunslinger", "Boxing and clinch", "Duelist");
        Order("Combat", "Combat", "Body parts", "Hit impact");
        Order("World", "Enemies", "Allies", "Props");
        Order("Practice", "Practice", "Training map", "Campaign", "Timed trials");
        Order("System", "Camera and screen", "Sound", "Buttons");
        _otherClasses = new Button { Text = "Other classes \u25b8", Alignment = HorizontalAlignment.Left };
        _otherClasses.Pressed += () =>
        {
            _otherOpen = !_otherOpen;
            _otherClasses.Text = _otherOpen ? "Other classes \u25be" : "Other classes \u25b8";
            UpdateContextual();
            Rechain();
        };
        _categoryOptions["Classes"].AddChild(_otherClasses);
        UpdateContextual();
    }

    private void UpdateContextual()
    {
        var mine = new HashSet<string>();
        if (Player.Loadout is { } loadout)
        {
            mine.Add(loadout.Class);
            foreach (var skill in loadout.Skills.Values) if (skill != null) mine.Add(skill.Class);
        }
        else if (Player.Classes.Kit?.Definition.Name is { } name) mine.Add(name);
        foreach (var sub in _subgroups.Where(g => g.Classes != null))
            sub.Box.Visible = _otherOpen || sub.Classes.Any(mine.Contains);
    }

    // Chain every category page again: only what is showing, wrapping at both ends
    private void Rechain()
    {
        if (_left != null) Chain(_left);
        for (int i = 0; i < _groups.Count; i++)
        {
            var (entry, page) = _groups[i];
            var controls = Chain(page.GetChild(0), page);
            if (controls.Length == 0) continue;
            entry.FocusNeighborRight = entry.GetPathTo(controls[0]);
            foreach (var control in controls) control.FocusNeighborLeft = control.GetPathTo(entry);
        }
        ChainButtons();
    }

    private const float MusicFull = -6f;      // the usual level is half of this
    private float MusicShare() => Mathf.Round(Mathf.DbToLinear(Player.Music.VolumeDb - MusicFull) * 10f) * 10f;

    private const float PageWidth = 520f, LabelWidth = 250f;

    private void Toggle(Container group, string text, System.Func<bool> now, System.Action<bool> set)
    {
        var button = new CheckButton { Text = text };
        button.Toggled += on => { set(on); Refresh(); };
        _sync.Add(() => button.SetPressedNoSignal(now()));
        group.AddChild(button);
    }

    private HSlider Slide(Container group, System.Func<string> text, double min, double max, double step, System.Func<double> now, System.Action<double> set)
    {
        var slider = new HSlider { MinValue = min, MaxValue = max, Step = step, SizeFlagsVertical = Control.SizeFlags.Fill };
        slider.ValueChanged += value => { set(value); Refresh(); };
        _sync.Add(() => slider.SetValueNoSignal(now()));
        return Row(SlideTarget(group, text), text, slider);
    }

    private OptionButton Choice(Container group, System.Func<string> text, string[] names, System.Func<int> now, System.Action<int> set)
    {
        var choice = new OptionButton();
        foreach (var name in names) choice.AddItem(name);
        choice.ItemSelected += i => { set((int)i); Refresh(); };
        _sync.Add(() => choice.Select(now()));
        return Row(group, text, choice);
    }

    private static Button Press(Container group, string text, System.Action pressed)
    {
        var button = new Button { Text = text };
        button.Pressed += pressed;
        group.AddChild(button);
        return button;
    }

    private T Row<T>(Container group, System.Func<string> text, T control) where T : Control
    {
        var row = new HBoxContainer { CustomMinimumSize = new Vector2(0f, 31f) };
        var label = new Label { CustomMinimumSize = new Vector2(LabelWidth, 0f), AutowrapMode = TextServer.AutowrapMode.WordSmart, VerticalAlignment = VerticalAlignment.Center };
        control.SizeFlagsHorizontal = Control.SizeFlags.ExpandFill;
        _sync.Add(() => label.Text = text());
        // A slider hardly shows that it is picked
        control.FocusEntered += () => label.Modulate = new Color("#8fd0dc");
        control.FocusExited += () => label.Modulate = Colors.White;
        row.AddChild(label);
        row.AddChild(control);
        group.AddChild(row);
        return control;
    }

    // Up and down stay in the column, and wrap from either end to the other.
    // Inside a category page only showing rows count: folded and other-class rows are skipped.
    private static Control[] Chain(Node column, Node page = null)
    {
        bool Showing(Control c)
        {
            for (Node at = c; at != null && at != page; at = at.GetParent())
                if (at is Control { Visible: false }) return false;
            return true;
        }
        var all = column.FindChildren("*", "Control", true, false).Cast<Control>()
            .Where(c => c.FocusMode == Control.FocusModeEnum.All && Showing(c)).ToArray();
        for (int i = 0; i < all.Length; i++)
        {
            all[i].FocusNeighborTop = all[i].GetPathTo(all[Mathf.PosMod(i - 1, all.Length)]);
            all[i].FocusNeighborBottom = all[i].GetPathTo(all[Mathf.PosMod(i + 1, all.Length)]);
            all[i].FocusNeighborLeft = all[i].FocusNeighborRight = ".";
        }
        return all;
    }

    private Control First(int group)
    {
        var page = _groups[group].Page;
        bool Showing(Control c)
        {
            for (Node at = c; at != null && at != page; at = at.GetParent())
                if (at is Control { Visible: false }) return false;
            return true;
        }
        return page.GetChild(0).FindChildren("*", "Control", true, false).Cast<Control>()
            .First(c => c.FocusMode == Control.FocusModeEnum.All && Showing(c));
    }

    private bool InPage => _group >= 0 && GetViewport().GuiGetFocusOwner() is { } at && _groups[_group].Page.IsAncestorOf(at);

    private void ShowGroup(int group)
    {
        _group = group;
        _lists.Visible = group < 0;
        _title.Visible = group >= 0;
        _reference.SetPressedNoSignal(group < 0);
        for (int i = 0; i < _groups.Count; i++)
        {
            _groups[i].Entry.SetPressedNoSignal(i == group);
            _groups[i].Page.Visible = i == group;
        }
        if (group >= 0) _title.Text = $"{PadButtons.Name(JoyButton.LeftShoulder)}   {_groups[group].Entry.Text}   {PadButtons.Name(JoyButton.RightShoulder)}";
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
        if (Visible && Buttons.Listening && e is not InputEventMouseMotion)
        {
            Buttons.Hear(e);
            GetViewport().SetInputAsHandled();
            return;
        }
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
            if (_group < 0) Tabs.CurrentTab = Mathf.PosMod(Tabs.CurrentTab + turn, Tabs.TabCount);
            else
            {
                bool inside = InPage;
                int next = Mathf.PosMod(_group + turn, _groups.Count);
                _groups[next].Entry.GrabFocus();
                if (inside) First(next).GrabFocus();
            }
            GetViewport().SetInputAsHandled();
            return;
        }
        // The right button goes back when let go, so the press doesn't also crouch the player. A list of choices keeps its own press
        if (e is InputEventJoypadButton && e.IsActionPressed("ui_cancel")) _backPressed = Visible;
        bool back = Visible && _backPressed && e is InputEventJoypadButton && e.IsActionReleased("ui_cancel");
        if (back)
        {
            _backPressed = false;
            if (InPage) { _groups[_group].Entry.GrabFocus(); GetViewport().SetInputAsHandled(); return; }
        }
        if (!back && !e.IsActionPressed("pause")) return;
        if (Visible) Close(); else Open();
        GetViewport().SetInputAsHandled();
    }

    public override void _Process(double delta)
    {
        if (!Visible || _group >= 0) return;
        float scroll = Input.GetAxis("look_up", "look_down") * 900f * (float)delta;
        if (Mathf.Abs(scroll) > 0.5f) (Sheet.Visible ? Sheet.GetVScrollBar() : _moves.GetVScrollBar()).Value += scroll;
    }

    public void Open()
    {
        if (Visible) return;
        Visible = true;
        MenuSounds.Play(this, "open");
        _hudWasVisible = Hud.Visible;
        Hud.Visible = false;
        GetTree().Paused = true;
        Input.MouseMode = Input.MouseModeEnum.Visible;
        _stationPicked = Stations.Current;
        string picked = Player.WeaponInHand ?? PickedWeapon;
        Buttons.Opened();
        ListWeapons();
        _weaponPicked = Mathf.Max(0, WeaponIds.IndexOf(picked));
        Refresh();
        _moves.ScrollToLine(0);
        _resume.GrabFocus();
    }

    public void Close()
    {
        if (!Visible) return;
        MenuSounds.Play(this, "close");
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

    // --- weapon familiarity, for testing

    private const int Parts = 4;
    private readonly List<string> WeaponIds = new();
    private string PickedWeapon => WeaponIds[_weaponPicked];

    private void AddFamiliarity(Container combat)
    {
        var known = Player.Familiarity;
        Choice(combat, () => "Familiarity gain", ["Off", "Normal", "x10", "x100", "Max"], () => (int)known.Rate, i => known.Rate = (GainRate)i);
        _weapon = Choice(combat, () => "Weapon", [], () => _weaponPicked, i => _weaponPicked = i);
        ListWeapons();
        _familiar = Slide(combat, () => Player.FamiliarityText(PickedWeapon), 0, 100, 5, () => known.Learned(PickedWeapon) * 100f, v => known.SetLevel(PickedWeapon, (float)v / 100f));
        _sync.Add(() => _familiar.Editable = known.Rate != GainRate.Max);
        Slide(combat, () => $"Weight, as if modded: {known.WeightOf(PickedWeapon) * 100f:0}%", 50, 150, 10, () => known.WeightOf(PickedWeapon) * 100f, v => known.SetWeight(PickedWeapon, (float)v / 100f));
        int Changed() => Enumerable.Range(1, Parts).Count(i => known.PartOf(PickedWeapon, $"part {i}") == "new");
        Slide(combat, () => $"Changed parts: {Changed()}", 0, Parts, 1, () => Changed(), v => { for (int i = 1; i <= Parts; i++) Fit(PickedWeapon, $"part {i}", i <= (int)v ? "new" : "stock"); });
        Press(combat, "Reset familiarity", () => { known.Reset(); Refresh(); });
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

    private void GoToStation() { Close(); Stations.Go(_stationPicked); }

    private string StationText() => $"Station {_stationPicked + 1} of {TestStations.All.Length}: {TestStations.All[_stationPicked].Title}{(_usingPad ? $"  ({PadButtons.Name(JoyButton.A)} goes there)" : "  (Enter goes there)")}";

    private void Refresh()
    {
        UpdateContextual();
        Rechain();
        var motor = Player.Motor;
        var row = motor.Row;
        foreach (var read in _sync) read();
        if (_pagesFor != (ButtonMap.Version, PadButtons.NintendoStyle)) (_pagesFor, _pages) = ((ButtonMap.Version, PadButtons.NintendoStyle), PadPages.All());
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
