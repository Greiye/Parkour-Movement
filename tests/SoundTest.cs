using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;
using WeaponCrafting;
using Weapon = ParkourWeapons.Weapon;

// Run: godot --headless --fixed-fps 60 --path . res://tests/sound_test.tscn
// That moves, weapons, fights, classes, enemies, the crafting bench, menus and the fight music are heard, each with the right recording.
public partial class SoundTest : Node
{
    private DemoPlayer _player;
    private Node3D _scene;
    private int _failures;
    private readonly List<string> _hits = new(), _moves = new();

    private ParkourMotor Motor => _player.Motor;
    private ParkourWeapons.ParkourWeapons Weapons => _player.Weapons;
    private static readonly Vector3 Open = new(54f, 0.1f, 34f);

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _player.HitSounds.Played += (name, _) => _hits.Add(name);
        _player.Animator.Sounds.Played += (name, _) => _moves.Add(name);
        try
        {
            await Steps();
            _player.Enemies = false;
            _player.UseFamiliarity = false;
            Motor.ClumsyMovement = false;
            var missing = HitSounds.Names.Where(n => !_player.HitSounds.Has(n)).ToArray();
            Check("Every weapon and fight sound has a recording", missing.Length == 0, missing.Length == 0 ? $"{HitSounds.Names.Length}" : string.Join(", ", missing));
            Check("The hall is heard", _player.Ambience.Playing, "playing");
            await Pistol();
            await Thrown();
            await Hammer();
            await Fighting();
            await Holding();
            await Low();
            await Climbing();
            await Zip();
            await Moving();
            await Music();
            await Kits();
            await Making();
            await Menus();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Steps()
    {
        var roamer = _scene.GetChildren().OfType<CombatDummy>().Single(f => f.Mode == DummyMode.Roam);
        var on = new List<string>();
        roamer.Stepped += on.Add;
        _moves.Clear();
        await Frames(300);
        Check("Enemies have footsteps, which don't pass for the player's", on.Count > 2 && on.All(s => s == "stone") && !_moves.Any(m => m.StartsWith("step_")), $"{on.Count} steps");
    }

    private async Task Pistol()
    {
        await Place(Open);
        var wall = Wall("stone");
        Weapons.Draw(Weapon.Pistol);
        await Frames(20);
        await Attack();
        Check("A shot, and what it hits", Heard("pistol_draw", "shot", "bullet_stone") && !_hits.Contains("reload"), Hits());
        wall.SetMeta("surface", "wood");
        _hits.Clear();
        await Attack();
        Check("Wood sounds like wood", Heard("shot", "bullet_wood"), Hits());
        wall.SetMeta("surface", "metal");
        _hits.Clear();
        await Attack();
        Check("Metal rings", Heard("shot", "ring"), Hits());
        for (int i = 0; i < 14 && !_hits.Contains("reload"); i++) await Attack();
        Check("Reloads when empty", _hits.Count(h => h == "reload") == 1, $"{_hits.Count(h => h == "reload")}");
        Weapons.Draw(Weapon.None);
        Check("And is put away", _hits.Last() == "pistol_away", _hits.Last());
        wall.QueueFree();
        await Frames(2);
    }

    private async Task Thrown()
    {
        await Place(Open);
        var wall = Wall("wood");
        Weapons.Draw(Weapon.Knife);
        await Frames(20);
        _hits.Clear();
        Input.ActionPress("aim");
        await Frames(20);
        await Attack();
        await Frames(60);
        Input.ActionRelease("aim");
        Check("A knife sticks in wood", Heard("swing", "stick_wood"), Hits());
        Weapons.Draw(Weapon.None);
        wall.QueueFree();
        await Frames(2);
    }

    private async Task Hammer()
    {
        await Place(Open);
        var wall = Wall("metal", 1f);
        Weapons.Draw(Weapon.Hammer);
        await Frames(20);
        _hits.Clear();
        await Attack();
        await Frames(50);
        Check("The hammer lands on metal", Heard("hammer_swing", "hammer_metal"), Hits());
        Weapons.Draw(Weapon.None);
        wall.QueueFree();
        await Frames(2);
    }

    private async Task Fighting()
    {
        _player.Enemies = true;
        await Frames(2);
        var foe = _scene.GetChildren().OfType<CombatDummy>().First(f => f.Mode == DummyMode.Idle);
        _player.UseClass("Fighter");
        await Place(foe.GlobalPosition + foe.GlobalBasis.Z * -1.1f + Vector3.Up * 0.05f);
        _player.Rotation = new Vector3(0f, foe.Rotation.Y + Mathf.Pi, 0f);
        await Frames(10);
        await Tap("shared_lock");
        await Frames(20);
        _hits.Clear();
        await Tap("fighter_light");
        await Frames(25);
        Check("A cut and a cry", Heard("swing", "cut", "hurt"), Hits());
        _hits.Clear();
        await Frames(40);
        _hits.Clear();
        await Tap("fighter_shout");
        await Frames(10);
        Check("A war cry is a voice, not a punch", Heard("war_cry") && !_hits.Contains("punch") && !_hits.Contains("swing"), Hits());
        await Frames(60);
        _hits.Clear();
        foe.Combatant.Take(new HitInfo { Damage = 500f, Direction = Vector3.Forward });
        await Frames(50);
        Check("The beaten cry out and fall", Heard("death", "body_fall") && !_hits.Contains("hurt"), Hits());
        _player.Classes.StandDown();
        _player.UseClass("None");
        _player.Enemies = false;
        await Frames(5);
    }

    private async Task Holding()
    {
        _player.UseClass("Grappler");
        await Place(Open);
        var foe = new CombatDummy { Position = Open + Vector3.Forward * 1.1f, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(foe);
        await Frames(10);
        await Tap("shared_lock");
        await Frames(20);
        _hits.Clear();
        await Tap("grap_grab");
        await Frames(40);
        await Tap("grap_suplex");
        await Frames(60);
        Check("A grab, a scuffle and the floor", Heard("seize", "scuffle", "slam", "body_fall"), Hits());
        foe.QueueFree();
        _player.Classes.StandDown();
        _player.UseClass("None");
        await Frames(60);
    }

    private async Task Low()
    {
        await Place(Open);
        await Frames(20);
        _moves.Clear();
        await Tap("prone");
        await Frames(50);
        bool down = Motor.IsProne;
        Input.ActionPress("forward");
        await Frames(120);
        Input.ActionRelease("forward");
        Check("Crawling scrapes along", down && _moves.Count(m => m == "crawl") >= 2 && !_moves.Any(m => m.StartsWith("step_")), string.Join(", ", _moves));
        Motor.TryStand();
        await Frames(60);
    }

    private async Task Climbing()
    {
        Motor.LimbClimbing = true;
        await Place(new Vector3(70f, 0.1f, 24.7f));
        _moves.Clear();
        Input.ActionPress("forward");
        await Frames(20);
        await Tap("jump");
        await Frames(120);
        Input.ActionRelease("forward");
        Check("Hands take hold one by one", Motor.IsLimbClimbing && _moves.Count(m => m == "hold") >= 2, string.Join(", ", _moves));
        Motor.LimbClimbing = false;
        Motor.CancelAll();
    }

    private async Task Zip()
    {
        await Place(new Vector3(43f, 4.05f, -18f));
        _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
        Input.ActionPress("forward");
        for (int i = 0; i < 120 && _player.GlobalPosition.X < 45f; i++) await Frames(1);
        await Tap("jump");
        for (int i = 0; i < 40 && !Motor.IsOnZip; i++) await Frames(1);
        Input.ActionRelease("forward");
        await Frames(15);
        bool on = Motor.IsOnZip && !_player.Animator.Sounds.IsLooping("zip");
        await Tap("slide");
        await Frames(20);
        bool whirs = _player.Animator.Sounds.IsLooping("zip");
        for (int i = 0; i < 400 && Motor.IsOnZip; i++) await Frames(1);
        await Frames(30);
        Check("The zip line whirs once it slides, until its end", on && whirs && !_player.Animator.Sounds.IsLooping("zip"), $"on {on}, whirs {whirs}");
    }

    private bool Moved(string name) => _moves.Contains(name);

    private async Task Moving()
    {
        string Moves() => string.Join(", ", _moves.Distinct());
        var sounds = _player.Animator.Sounds;
        Motor.Agility.Rating = 10;

        await Place(new Vector3(18.5f, 0.05f, -34f), -Mathf.Pi / 2f);
        await Frames(5);
        _moves.Clear();
        Input.ActionPress("forward");
        await Frames(6);
        await Tap("jump");
        for (int i = 0; i < 60 && !Motor.IsOnPole; i++) await Frames(1);
        await Frames(150);
        Input.ActionRelease("forward");
        int hands = _moves.Count(m => m == "pipe_move");
        Input.ActionPress("slide");
        bool hissed = false;
        for (int i = 0; i < 90 && Motor.IsOnPole; i++) { await Frames(1); hissed |= sounds.IsLooping("pole_slide"); }
        Input.ActionRelease("slide");
        await Frames(30);
        Check("Hand over hand up a pole, and a hiss down it", hands >= 3 && hissed && Moved("let_go") && !sounds.IsLooping("pole_slide"), $"{hands} hands, hissed {hissed}");

        Motor.Agility.Rating = 12;
        await Place(new Vector3(-1.5f, 1.1f, -34f), -Mathf.Pi / 2f);
        await Frames(5);
        _moves.Clear();
        Input.ActionPress("forward");
        await Frames(12);
        await Tap("jump");
        for (int i = 0; i < 60 && !Motor.IsOnBar; i++) await Frames(1);
        bool bar = Motor.IsOnBar;
        await Frames(240);
        Input.ActionRelease("forward");
        Check("A bar creaks as they swing", bar && _moves.Count(m => m == "bar_creak") >= 2, $"on it {bar}: {Moves()}");

        await Place(new Vector3(-2f, 0.1f, -20f));
        await Frames(5);
        Input.ActionPress("forward");
        await Tap("jump");
        for (int i = 0; i < 90 && !Motor.IsHanging; i++) await Frames(1);
        Input.ActionRelease("forward");
        await Frames(40);
        bool hangs = Motor.IsHanging;
        _moves.Clear();
        Input.ActionPress("left");
        await Frames(120);
        Input.ActionRelease("left");
        Check("Hands shift along a ledge", hangs && Moved("shimmy"), $"hangs {hangs}: {Moves()}");

        await Place(new Vector3(46f, 0.1f, 8f), -Mathf.Pi / 2f);
        await Frames(5);
        _moves.Clear();
        Input.ActionPress("forward");
        await Frames(200);
        Input.ActionRelease("forward");
        Check("Cloth drags through a narrow gap", _moves.Count(m => m == "squeeze") >= 2, Moves());

        await Place(Open);
        await Frames(10);
        _moves.Clear();
        Input.ActionPress("forward");
        await Frames(45);
        Input.ActionRelease("forward");
        Input.ActionPress("right");
        await Frames(25);
        Input.ActionRelease("right");
        Check("A sharp turn scuffs", _moves.Count(m => m == "pivot") == 1, Moves());

        foreach (var surface in new[] { "metal", "wood", "grass", "gravel", "wet" })
        {
            var floor = new StaticBody3D();
            floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(6f, 0.2f, 6f) } });
            floor.SetMeta("surface", surface);
            _scene.AddChild(floor);
            floor.GlobalPosition = Open + Vector3.Up * 0.1f;
            await Place(Open + Vector3.Up * 3.4f);
            _moves.Clear();
            await Frames(70);
            Check($"Coming down hard on {surface} is heard", Moved("land_" + surface), Moves());
            floor.QueueFree();
            await Frames(2);
        }
        await Place(Open);
        await Frames(60);
    }

    private async Task Music()
    {
        var music = _player.Music;
        await Frames(500);
        Check("No music without a fight", !music.IsPlaying, $"{music.Loudness:0.00}");
        var foe = new CombatDummy { Position = Open + Vector3.Forward * 6f, Rotation = new Vector3(0f, Mathf.Pi, 0f), Mode = DummyMode.Idle };
        _scene.AddChild(foe);
        _player.UseClass("Fighter");
        await Frames(5);
        await Tap("shared_lock");
        await Frames(60);
        Check("Taking up a fight starts it, the low layer alone", music.IsPlaying && music.Loudness > 0.99f && music.HighLoudness < 0.05f, $"{music.Loudness:0.00}, {music.HighLoudness:0.00}");
        for (int i = 0; i < 6; i++) music.Stir(14f);
        await Frames(100);
        Check("Blows bring in the drums", music.HighLoudness > 0.9f, $"{music.HighLoudness:0.00}");
        _player.Classes.StandDown();
        foe.QueueFree();
        _player.UseClass("None");
        await Frames(420);
        bool fading = music.IsPlaying && music.Loudness < 1f;
        await Frames(300);
        Check("It fades out when the fight is over", fading && !music.IsPlaying, $"{music.Loudness:0.00}");
        music.Stir(10f);
        await Frames(30);
        bool on = music.IsPlaying;
        music.Enabled = false;
        await Frames(260);
        Check("The menu can switch it off", on && !music.IsPlaying, "off");
        music.Enabled = true;
        await Frames(300);

        _player.UseClass("Bard");
        await Tap("shared_lock");
        music.Stir(10f);
        await Frames(90);
        Check("It makes way for a Bard's own band", _player.Classes.InCombat && !music.IsPlaying, $"{music.Loudness:0.00}");
        _player.Classes.StandDown();
        await Frames(30);
        Check("And is back once the Bard is out of it", music.IsPlaying, $"{music.Loudness:0.00}");
        _player.UseClass("None");
        await Frames(700);
    }

    // What a class does sounds like what it is, and every name a kit asks for has a recording
    private async Task Kits()
    {
        var asked = new HashSet<string>();
        _player.Classes.Heard += (name, _, _, _) => asked.Add(name);
        foreach (var (kit, action, sound) in new[]
        {
            ("Sorcerer", "sorcerer_bolt", "spell_bolt"), ("Trapper", "trapper_throw", "trap_set"), ("Ranger", "ranger_loose", "bow_shot"), ("Cartomancer", "cards_trick", "card_flick"),
        })
        {
            _player.UseClass(kit);
            await Place(Open);
            var foe = new CombatDummy { Position = Open + Vector3.Forward * 6f, Rotation = new Vector3(0f, Mathf.Pi, 0f), Mode = DummyMode.Idle };
            _scene.AddChild(foe);
            await Frames(5);
            await Tap("shared_lock");
            await Frames(20);
            _hits.Clear();
            await Tap(action);
            await Frames(60);
            Check($"{kit}: {sound}", Heard(sound), Hits());
            foe.QueueFree();
            _player.Classes.StandDown();
            await Frames(3);
        }
        _player.UseClass("Fighter");
        await Place(Open);
        _hits.Clear();
        _player.Classes.Sword.Drawn = true;
        await Frames(3);
        _player.Classes.Sword.Drawn = false;
        Check("A sword is drawn and put away", Heard("sword_draw", "sword_away"), Hits());
        _player.UseClass("None");
        Check("Kits only ask for sounds there are", asked.Count > 0 && asked.All(_player.HitSounds.Has), string.Join(", ", asked.Where(n => !_player.HitSounds.Has(n))));
    }

    private async Task Making()
    {
        var bench = new WeaponBench { Folder = "user://test_sounds" };
        var heard = new List<string>();
        bench.Heard += heard.Add;
        AddChild(bench);
        await Frames(3);
        var flake = bench.Take(Blank.Flake, "flint");
        bench.Blow(0.01, 0.003, 0.5);
        var wood = bench.Take(Blank.Billet, "ash");
        bench.Stroke(-0.1, 0.1, 0);
        bench.SawAt(0.1);
        Check("The bench is heard at work", heard.Contains("bench_put") && heard.Any(h => h is "flake" or "stone_snap" or "peck") && heard.Any(h => h is "whittle" or "wood_tear") && heard.All(_player.HitSounds.Has), string.Join(", ", heard));
        bench.QueueFree();
        await Frames(2);
    }

    private async Task Menus()
    {
        var menu = new HBoxContainer();
        var one = new Button { Text = "One" };
        var two = new Button { Text = "Two" };
        menu.AddChild(one);
        menu.AddChild(two);
        AddChild(menu);
        MenuSounds.Hear(menu);
        two.GrabFocus();
        await Frames(4);
        string moved = MenuSounds.Last;
        two.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(4);
        Check("Menus click", moved == "move" && MenuSounds.Last == "pick", $"{moved}, {MenuSounds.Last}");
        menu.QueueFree();
    }

    // Ahead of the player, at arm's length or further
    private StaticBody3D Wall(string surface, float far = 3f)
    {
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(4f, 4f, 0.4f) } });
        body.SetMeta("surface", surface);
        _scene.AddChild(body);
        body.GlobalPosition = _player.GlobalPosition + new Vector3(0f, 2f, -far - 0.2f);
        return body;
    }

    private bool Heard(params string[] names) => names.All(_hits.Contains);
    private string Hits() => string.Join(", ", _hits.Distinct());

    private async Task Attack()
    {
        await Tap("attack");
        await Frames(25);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }

    private async Task Place(Vector3 pos, float yaw = 0f)
    {
        foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a);
        _player.Rotation = new Vector3(0f, yaw, 0f);
        _player.GlobalPosition = pos;
        _player.Velocity = Vector3.Zero;
        Motor.StayDown = false;
        Motor.CancelAll();
        await Frames(1);
    }
}
