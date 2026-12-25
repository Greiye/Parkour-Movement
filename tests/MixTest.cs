using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Skills of several classes on one pad. godot --headless --fixed-fps 60 --path . res://tests/mix_test.tscn [-- --part=fuzz --seed=N]
public partial class MixTest : Node
{
    private DemoPlayer _player;
    private CombatDummy _foe;
    private Node3D _scene;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private float Dealt => _foe.Combatant.MaxHealth - _foe.Combatant.Health;
    private MixKit Mix => (MixKit)Classes.Kit;
    private static Skill[] Book => DemoPlayer.Skills.Value;
    private static Skill The(string id) => Book.Single(s => s.Id == id);

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = _player.Enemies = _player.Motor.ClumsyMovement = false;
        Wounds.Roll = () => 0.95f;
        string Arg(string name) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name))?[name.Length..];
        try
        {
            if (Arg("--part=") == "fuzz") await Fuzz(int.Parse(Arg("--seed=") ?? "1"));
            else { Catalogue(); Loadouts(); await Strikes(); await Lending(); await Hands(); await Grabs(); await Magic(); await Blades(); await Slips(); await Pistols(); await Holds(); await Upside(); await Carried(); await Remapped(); await Needs(); await Menu(); await Bare(); }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Catalogue()
    {
        foreach (string name in DemoPlayer.ClassNames.Skip(1))
        {
            var kit = DemoPlayer.KitNamed(name);
            var slots = kit.Actions.Select(a => a.Slot).Distinct().ToList();
            kit.Discard();
            var skills = Book.Where(s => s.Class == name).ToList();
            Check($"{name}: a skill for every button", slots.All(s => skills.Count(k => k.Home == s) == 1) && skills.All(s => s.Name.Length is > 2 and < 40), string.Join(", ", skills.Select(s => s.Name)));
            Check($"{name}: has a type", SkillBook.TypeOf(name) != SkillBook.Other, SkillBook.TypeOf(name));
        }
        Check("Every skill has its own id", Book.Select(s => s.Id).Distinct().Count() == Book.Length, $"{Book.Length} skills");
        Check("What each goes with exists", Book.All(s => s.With.All(w => Book.Any(o => o.Class == s.Class && o.Home == w))), "");
        Check("None has to be bought first yet", Book.All(s => s.Requires.Length == 0), "");
    }

    private void Loadouts()
    {
        var loadout = new Loadout("Monk", Book);
        Check("A class is a loadout", loadout.IsPlain && loadout.Kit(DemoPlayer.KitNamed) is MonkKit, "");
        loadout.Put(PadSlot.X, The("Monk.Y"));
        Check("A skill already on the pad changes places", loadout.Skills[PadSlot.X].Id == "Monk.Y" && loadout.Skills[PadSlot.Y].Id == "Monk.X" && !loadout.IsPlain, "");
        loadout.Put(PadSlot.X, null);
        loadout.Put(PadSlot.B, The("Boxer.X"));
        Check("Buttons can be empty, or another class's", !loadout.Skills.ContainsKey(PadSlot.X) && loadout.Skills[PadSlot.B].Class == "Boxer", "");
        loadout.Reset();
        Check("And back", loadout.IsPlain, "");
    }

    // A Monk who throws lightning and shoots a bow
    private async Task Strikes()
    {
        Use("Monk", (PadSlot.Y, "Sorcerer.X"), (PadSlot.LT, "Ranger.LT"), (PadSlot.B, "Boxer.X"));
        Check("The pad says whose", _player.Pad != null && Mix.Title == "Monk mix" && Mix.Definition.Name == "Monk", Mix.Title);
        await Face(1.1f);
        await Tap(PadSlot.X, 30);
        float fist = Dealt;
        await Face(1.1f);
        await Tap(PadSlot.B, 30);
        float jab = Dealt;
        await Face(6f);
        await Tap(PadSlot.Y, 60);
        Check("Three classes' skills each hit", fist > 0f && jab > 0f && Dealt > 0f, $"Monk {fist}, Boxer {jab}, Sorcerer {Dealt}");
        Check("The Sorcerer's mana comes with it", Mix.As<SorcererKit>().Status != "" && Mix.Status == Mix.As<SorcererKit>().Status, Mix.Status);
        await Tap(PadSlot.X, 10);
        Check("And goes again with the next fist", Mix.Status == Mix.As<MonkKit>().Status, Mix.Status);
    }

    // The bow is on LT and Power on RT: an arrow needs RT while it is drawn
    private async Task Lending()
    {
        await Face(9f);
        string before = Text(PadSlot.RT);
        Hold(PadSlot.LT);
        await Frames(60);
        string drawn = Text(PadSlot.RT);
        Check("The bow is in hand", Mix.Prop == KitProp.Bow && Mix.Pose.Kind == KitPoseKind.Bow, $"{Mix.Prop}");
        await Tap(PadSlot.RT, 30);
        Check("Drawn, RT looses the arrow", before.StartsWith("Power") && !drawn.StartsWith("Power") && Dealt >= 24f, $"{before}, then {drawn}, {Dealt}");
        Free();
        await Frames(5);
        Check("Let go, it is Power again", Text(PadSlot.RT).StartsWith("Power"), Text(PadSlot.RT));

        // Held as the button changes hands, it isn't a press of the other
        Hold(PadSlot.LT); await Frames(20); Hold(PadSlot.RT); await Frames(3); Release(PadSlot.LT); await Frames(10);
        Check("Still held, it waits to be pressed again", !Mix.Status.Contains("POWER"), Mix.Status);
        Free(); await Frames(3); Hold(PadSlot.RT); await Frames(3);
        Check("Then it is Power", Mix.As<MonkKit>().Status.Contains("POWER"), Mix.As<MonkKit>().Status);
        Free();
    }

    // A Fighter with a Rogue's daggers and knives
    private async Task Hands()
    {
        Use("Fighter", (PadSlot.Y, "Rogue.Y"), (PadSlot.LT, "Rogue.LT"));
        await Face(1.3f);
        string own = _player.WeaponInHand;
        await Tap(PadSlot.Y, 30);
        float dagger = Dealt;
        string theirs = _player.WeaponInHand;
        await Tap(PadSlot.X, 30);
        Check("The weapon in hand follows the skill", dagger > 0f && own != theirs && _player.WeaponInHand == own, $"{own}, {theirs}, {_player.WeaponInHand}");
        await Face(6f);
        int knives = _player.Weapons.Knives;
        Hold(PadSlot.LT);
        await Frames(30);
        bool raised = _player.Weapons.IsRaised;
        string throws = Text(PadSlot.RT);
        await Tap(PadSlot.RT, 40);
        Check("Aiming, RT throws", raised && throws == "Throw knife" && Dealt > 0f, $"{throws}, {Dealt}, {knives} to {_player.Weapons.Knives}");
        Free();
        await Frames(30);
        Check("The Fighter's guard is whole again", !_player.Weapons.IsRaised && Text(PadSlot.RT) != "Throw knife", Text(PadSlot.RT));

        Use("Rogue", (PadSlot.LT, "Fighter.LT"), (PadSlot.X, "Fighter.RT"));
        await Face(1.3f);
        Hold(PadSlot.LT); await Frames(10);
        bool guard = Self.Guarding;
        Free(); await Frames(5);
        Check("Another class's guard", guard && !Self.Guarding, Text(PadSlot.LT));
        Hold(PadSlot.X); await Frames(5);
        var menu = new[] { PadSlot.Y, PadSlot.B, PadSlot.LB }.Select(Text).ToList();
        Check("A held palette brings its skills", menu.Contains("Leap") && menu.Contains("Bash"), $"{string.Join(", ", menu)}, {Text(PadSlot.RT)}");
        Free();
    }

    // A Boxer who grabs. The hold has the whole pad until it ends
    private async Task Grabs()
    {
        Use("Boxer", (PadSlot.LT, "Grappler.B"));
        var grappler = Mix.As<GrapplerKit>();
        await Face(1f);
        string jab = Text(PadSlot.X);
        await Tap(PadSlot.LT, 40);
        Check("Grabs", grappler.Hold.Victim != null && Mix.HandsFull, Mix.Status);
        string slam = string.Join(", ", new[] { PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RB, PadSlot.RT }.Select(Text));
        foreach (var slot in new[] { PadSlot.Y, PadSlot.B, PadSlot.RB }) { await Tap(slot, 60); if (grappler.Hold.Victim == null) break; }
        Check("The hold's moves come with it", Dealt > 0f, $"{slam}; {Dealt}");
        for (int i = 0; i < 600 && grappler.Hold.Victim != null; i++) await Frames(1);
        await Frames(60);
        if (grappler.Hold.Victim != null) await Tap(PadSlot.LT, 30);
        Check("Then it boxes again", Text(PadSlot.X) == jab, $"{jab}, {Text(PadSlot.X)}");
    }

    private async Task Magic()
    {
        Use("Grappler", (PadSlot.X, "Wizard.X"), (PadSlot.Y, "Cartomancer.X"), (PadSlot.B, "Tinkerer.X"), (PadSlot.LT, "Sorcerer.RT"), (PadSlot.RT, "Generalist.RT"), (PadSlot.LB, "Trapper.X"), (PadSlot.L3, "Bard.X"));
        List<string> hit = new();
        foreach (var slot in new[] { PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.LT, PadSlot.RT, PadSlot.LB, PadSlot.L3 })
        {
            await Face(1.6f);
            for (int i = 0; i < 4 && Dealt <= 0f; i++)
            {
                Hold(slot); await Frames(slot is PadSlot.LT ? 45 : 2); Free(); await Frames(30);
                if (Mix.As<WizardKit>().TextFor(PadSlot.RT) is { Length: > 0 } && slot == PadSlot.X) await Tap(PadSlot.RT, 40);     // what was written is cast with RT
            }
            hit.Add($"{_player.Loadout.Skills[slot].Id} {Dealt:0}");
        }
        Check("Seven classes on one pad", hit.Count(h => !h.EndsWith(" 0")) >= 6, string.Join(", ", hit));
        _player.UseClass("None");
        await Frames(5);
        Check("Nothing of it is left", Classes.Kit == null && !Placed.Of(Self).Any() && Self.Armour == 0f && !Self.Guarding && !Self.Hidden, "");
    }

    private async Task Needs()
    {
        var loadout = new Loadout("Boxer", Book);
        loadout.Put(PadSlot.LB, The("Monk.RT"));
        loadout.Put(PadSlot.RT, The("Ranger.LB"));
        Check("Says what is no use alone", loadout.Lacks(The("Ranger.LB")) && !loadout.Lacks(The("Boxer.X")), "");
        _player.UseLoadout(loadout);
        await Face(1.1f);
        Hold(PadSlot.LB); await Frames(4);
        Check("Power brings its fists", Text(PadSlot.X).StartsWith("Left hand"), Text(PadSlot.X));
        await Tap(PadSlot.X, 40);
        Check("And they hit", Dealt > 0f, $"{Dealt}");
        Free(); await Frames(4);
        Check("Until it is let go", !Text(PadSlot.X).StartsWith("Left hand"), Text(PadSlot.X));
    }

    // The page in the pause menu
    private async Task Menu()
    {
        _player.UseClass("Monk");
        var menu = _scene.FindChildren("*", "", true, false).OfType<PauseMenu>().First();
        menu.Open();
        menu.SkillTypes.Select(3);
        menu.SkillTypes.EmitSignal(OptionButton.SignalName.ItemSelected, 3);
        var picker = menu.SkillPickers[PadSlot.LT];
        int Line(string text) => Enumerable.Range(0, picker.ItemCount).First(i => picker.GetItemText(i) == text);
        string first = picker.GetItemText(0);
        int at = Line(The("Ranger.LT").Name);
        picker.Select(at);
        picker.EmitSignal(OptionButton.SignalName.ItemSelected, at);
        Check("Picked in the pause menu", first.EndsWith("(Monk)") && _player.Loadout.Skills[PadSlot.LT].Id == "Ranger.LT" && Classes.Kit is MixKit && picker.GetItemText(0).EndsWith("(Ranger)"), $"{first}, then {picker.GetItemText(0)}");
        menu.ClassPicker.EmitSignal(OptionButton.SignalName.ItemSelected, menu.ClassPicker.Selected);
        Check("Picking a class is that class as it was", Classes.Kit is MonkKit && _player.Loadout.IsPlain, "");
        menu.Close();
        await Frames(2);
    }

    // Nothing at all on the pad
    private async Task Bare()
    {
        var loadout = new Loadout("Fighter", Book);
        foreach (var slot in loadout.Skills.Keys.ToList()) loadout.Put(slot, null);
        _player.UseLoadout(loadout);
        await Face(2f);
        foreach (var slot in Enum.GetValues<PadSlot>()) await Tap(slot, 5);
        Check("An empty pad does nothing", Dealt == 0f && Text(PadSlot.X) == "", Mix.Status);
    }

    // A Boxer with half of a Duelist: the sword is out only while it is used
    private async Task Blades()
    {
        Use("Boxer", (PadSlot.LT, "Duelist.LT"), (PadSlot.Y, "Duelist.X"));
        var blade = Classes.Sword;
        await Face(1.4f);
        bool before = blade.Drawn;
        await Tap(PadSlot.Y, 20);
        bool drawn = blade.Drawn;
        Hold(PadSlot.LT);
        Input.ActionPress(ClassController.SteerAction);     // both are LT
        await Frames(10);
        bool steers = blade.Steering;
        Free();
        await Frames(10);
        Check("The first press draws, then LT steers", !before && drawn && steers && !blade.Steering, $"{before}, {drawn}, {steers}, {Text(PadSlot.LT)}");
        await Tap(PadSlot.Y, 90);
        float cut = Dealt;
        Check("The swing is on another button", cut > 0f, $"{cut}, {Text(PadSlot.Y)}");
        await Tap(PadSlot.X, 40);
        Check("A jab puts the sword away", !blade.Drawn && _player.WeaponInHand == WeaponFamiliarity.Unarmed && Mix.InHand is BoxerKit, _player.WeaponInHand);
        Use("Duelist", (PadSlot.B, "Taekwondo.B"));
        await Face(1.4f);
        if (!blade.Drawn) await Tap(PadSlot.X, 20);
        bool out_ = blade.Drawn;
        await Tap(PadSlot.B, 60);
        Check("A Duelist kicks", out_ && Dealt > 0f, $"{Dealt}, {Text(PadSlot.B)}");
        _player.UseClass("Monk");
        await Frames(3);
        Check("No sword is left over", !blade.Drawn, "");
    }

    // A Fighter who slips like a Boxer, and calls where the cut goes
    private async Task Slips()
    {
        Use("Fighter", (PadSlot.RB, "Boxer.RB"), (PadSlot.B, "Gunslinger.RT"));
        await Face(2.5f);
        bool still = Mix.Lean == default;
        Input.ActionPress("left");
        await Frames(2);
        Hold(PadSlot.RB); await Frames(1); Release(PadSlot.RB);
        float most = 0f;
        for (int i = 0; i < 40; i++) { await Frames(1); most = Mathf.Max(most, Self.HeadShift.Length()); }
        Free();
        await Frames(60);
        Check("The head slips aside and comes back", still && most > 0.2f && Mix.Lean == default, $"{most:0.00} m");
        await Face(4f);
        Classes.Call(new(0f, 1f));
        var called = Classes.Called;
        await Tap(PadSlot.B, 30);
        Check("A called shot from a mix", called == BodyZone.Head && Dealt > 0f, $"{called}, {Dealt}");
    }

    // A Monk with a Gunslinger's aim and shot, and a Boxer's jab
    private async Task Pistols()
    {
        Use("Monk", (PadSlot.LT, "Gunslinger.LT"), (PadSlot.B, "Gunslinger.RT"), (PadSlot.X, "Boxer.X"));
        await Face(5f);
        Hold(PadSlot.LT);
        await Frames(25);
        string gun = _player.WeaponInHand;
        await Tap(PadSlot.B, 30);
        Check("Aims and shoots", Dealt > 0f && gun != WeaponFamiliarity.Unarmed, $"{gun}, {Dealt}");
        Free();
        await Face(1.2f);
        await Tap(PadSlot.X, 40);
        Check("Then boxes", Dealt > 0f && _player.WeaponInHand == WeaponFamiliarity.Unarmed, $"{Dealt}, {_player.WeaponInHand}");
    }

    // A Boxer who picks up chairs, and one who does jiu-jitsu
    private async Task Holds()
    {
        Use("Boxer", (PadSlot.LT, "Brawler.LB"));
        await Face(1.6f);
        string jab = Text(PadSlot.X);
        var chair = Prop.Spawn(_scene, PropKind.Chair, _player.Position + Vector3.Forward * 0.9f);
        await Frames(12);
        await Tap(PadSlot.LT, 25);
        bool held = _player.PropHands.Held == chair;
        string swing = Text(PadSlot.X);
        await Tap(PadSlot.X, 45);
        Check("Picks up a chair and swings it", held && swing != jab && Dealt > 10f, $"{held}, {swing}, {Dealt}");
        await Tap(PadSlot.LT, 25);
        Check("Puts it down and boxes", _player.PropHands.Held == null && Text(PadSlot.X) == jab, Text(PadSlot.X));
        if (IsInstanceValid(chair)) chair.QueueFree();

        Use("Boxer", (PadSlot.LT, "Jiu-Jitsu Fighter.B"));
        await Face(1f);
        await Tap(PadSlot.LT, 40);
        bool caught = Mix.HandsFull && Mix.Hold?.Victim != null;
        string hip = Text(PadSlot.X);
        await Tap(PadSlot.X, 60);
        Check("Grabs, and throws over the hip", caught && hip != jab && Dealt > 0f, $"{hip}, {Dealt}");
        Classes.StandDown();
        await Face(1.2f);
        Check("Let go, it is a jab", Text(PadSlot.X) == jab, Text(PadSlot.X));
    }

    // A Boxer on their hands
    private async Task Upside()
    {
        foreach (string id in new[] { "Gymnast.LB", "Capoeirista.LB" })
        {
            Use("Boxer", (PadSlot.LT, id));
            await Face(4f);
            var body = _player.Motor;
            string jab = Text(PadSlot.X);
            Hold(PadSlot.LT);
            bool up = false;
            string there = jab;
            for (int i = 0; i < 90; i++) { await Frames(1); if (!body.IsHandstanding) continue; up = true; there = Text(PadSlot.X); }
            Free();
            for (int i = 0; i < 240 && (body.IsHandstanding || body.IsCartwheel); i++) { if (i == 60) await Tap(PadSlot.LT, 1); await Frames(1); }
            await Frames(20);
            string after = Text(PadSlot.X);
            Check($"{id}: its own moves while it lasts", after == jab && (id[0] == 'C' || up && there != jab), $"handstand {up}, X: {there}, then {after}");
        }
    }

    // A Monk with a shield, a Boxer with a staff
    private async Task Carried()
    {
        Use("Monk", (PadSlot.LT, "Shieldbearer.LT"), (PadSlot.B, "Shieldbearer.RT"));
        await Face(5f);
        Hold(PadSlot.LT);
        await Frames(15);
        bool up = Mix.Prop == KitProp.Shield && Mix.As<ShieldbearerKit>().IsRaised;
        Free();
        await Frames(10);
        await Tap(PadSlot.B, 8);
        bool gone = !Mix.As<ShieldbearerKit>().HasShield;
        string call = Text(PadSlot.B);
        await Tap(PadSlot.X, 60);
        Check("Shield up, thrown, and a kick meanwhile", up && gone, $"{up}, {gone}, {call}");
        for (int i = 0; i < 300 && !Mix.As<ShieldbearerKit>().HasShield; i++) await Frames(1);
        Check("It comes back", Mix.As<ShieldbearerKit>().HasShield && Dealt > 0f, $"{Dealt}");

        Use("Boxer", (PadSlot.Y, "Staff Fighter.X"));
        await Face(1.6f);
        await Tap(PadSlot.X, 40);
        string fists = _player.WeaponInHand;
        float jab = Dealt;
        await Tap(PadSlot.Y, 60);
        Check("The staff comes out for its sweep", Mix.InHand is StaffFighterKit && _player.WeaponInHand != fists && Dealt > jab, $"{fists}, {_player.WeaponInHand}, {jab} to {Dealt}");

        Use("Boxer", (PadSlot.Y, "Stick Fighter.X"), (PadSlot.B, "Stick Fighter.Y"), (PadSlot.LT, "Stick Fighter.B"));
        await Face(1.4f);
        await Tap(PadSlot.Y, 18);
        await Tap(PadSlot.Y, 18);
        string end = Text(PadSlot.B);
        await Tap(PadSlot.B, 30);
        Check("A string of the sticks, on other buttons", end == "Temple shot" && Mix.Prop == KitProp.Sticks && Dealt > 15f, $"{end}, {Mix.Prop}, {Dealt}");
        await Tap(PadSlot.X, 30);
        Check("A jab puts the sticks away", Mix.Prop == KitProp.None, $"{Mix.Prop}, {Mix.InHand}");
    }

    // What the player changed in the menu holds for a mix as well
    private async Task Remapped()
    {
        async Task Pad(JoyButton button)
        {
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
            await Frames(2);
            Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
            await Frames(40);
        }
        ButtonMap.Reset();
        Use("Monk", (PadSlot.X, "Boxer.X"), (PadSlot.B, "Staff Fighter.X"));
        ButtonMap.Set(PadLayout.ActionOf(PadSlot.X), new InputEventJoypadButton { ButtonIndex = JoyButton.Paddle1 });
        await Face(1.2f);
        await Pad(JoyButton.X);
        float old = Dealt;
        await Pad(JoyButton.Paddle1);
        Check("A mixed skill goes where its button went", old == 0f && Dealt > 0f, $"{old}, {Dealt}");
        Use("Monk", (PadSlot.X, "Taekwondo.X"));
        await Face(1.4f);
        await Pad(JoyButton.Paddle1);
        Check("So does one picked afterwards", Dealt > 0f && Mix.InHand is TaekwondoKit, $"{Dealt}");
        var stray = Classes.Kit.Actions.Where(a => ButtonMap.Name(a.Name, true) != ButtonMap.Name(PadLayout.ActionOf(a.Slot), true)).Select(a => a.Name).ToList();
        Check("All of the mix follows", stray.Count == 0, string.Join(", ", stray));
        ButtonMap.Reset();
    }

    // Any skills on any buttons, pressed at random with and without somebody there
    private async Task Fuzz(int seed)
    {
        var random = new Random(seed);
        var slots = Enum.GetValues<PadSlot>();
        HashSet<string> tried = new();
        for (int round = 0; round < 24; round++)
        {
            var loadout = new Loadout(DemoPlayer.ClassNames[1 + random.Next(DemoPlayer.ClassNames.Length - 1)], Book);
            foreach (var slot in slots) if (random.Next(5) > 0) loadout.Put(slot, Book[random.Next(Book.Length)]);
            _player.UseLoadout(loadout);
            await Face(1f + random.Next(3));
            Self.Restore();
            for (int i = 0; i < 40; i++)
            {
                var slot = slots[random.Next(slots.Length)];
                if (random.Next(2) == 0) Hold(slot); else Release(slot);
                if (random.Next(12) == 0) Input.ActionPress("jump"); else Input.ActionRelease("jump");
                if (random.Next(3) == 0) Input.ActionPress("forward"); else Input.ActionRelease("forward");
                await Frames(1 + random.Next(12));
                if (Classes.Kit is MixKit mix && mix.Kits.Any(k => k.Host != Classes)) throw new Exception("A part lost its host");
            }
            foreach (var skill in loadout.Skills.Values) tried.Add(skill.Id);
        }
        Free();
        _player.UseClass("None");
        await Frames(30);
        Check($"Mashed {tried.Count} of {Book.Length} skills in 24 mixes", !Self.Guarding && !Self.Hidden && Self.Armour == 0f && !Placed.Of(Self).Any(), "nothing left behind");
    }

    // --- helpers

    private void Use(string name, params (PadSlot Slot, string Id)[] put)
    {
        var loadout = new Loadout(name, Book);
        foreach (var (slot, id) in put) loadout.Put(slot, The(id));
        _player.UseLoadout(loadout);
    }

    private string Text(PadSlot slot) => _player.Pad.TextFor(slot);
    private string Key(PadSlot slot) => Classes.Kit?.ActionOn(slot);
    private void Hold(PadSlot slot) { if (Key(slot) is { } key) Input.ActionPress(key); }
    private void Release(PadSlot slot) { if (Key(slot) is { } key) Input.ActionRelease(key); }
    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Tap(PadSlot slot, int then) { Hold(slot); await Frames(1); Release(slot); await Beats(then); }
    // As many written frames as that: while a blow is under way they go by as slowly as it does
    private async Task Beats(int n) { for (float gone = 0f; gone < n; gone += Classes.Striker.InTempo(1f)) await Frames(1); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Face(float away)
    {
        Free();
        if (IsInstanceValid(_foe)) _foe.QueueFree();
        _player.GlobalPosition = new Vector3(0f, 0.05f, 6f);
        _player.Rotation = Vector3.Zero;
        _player.Velocity = Vector3.Zero;
        _foe = new CombatDummy { Name = "Foe", Position = _player.Position + Vector3.Forward * away };
        _scene.AddChild(_foe);
        await Frames(20);
        _foe.LookAt(_player.GlobalPosition with { Y = _foe.GlobalPosition.Y });
        if (!Classes.InCombat) { Input.ActionPress("shared_lock"); await Frames(1); Input.ActionRelease("shared_lock"); }
        await Frames(5);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}
