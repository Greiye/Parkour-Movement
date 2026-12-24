using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Run: godot --headless --fixed-fps 60 --path . res://tests/sound_test.tscn
// That weapons, fights, climbing, zip lines and enemies are heard, each with the right recording.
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
        bool on = Motor.IsOnZip;
        await Frames(20);
        bool whirs = _player.Animator.Sounds.IsLooping("zip");
        for (int i = 0; i < 400 && Motor.IsOnZip; i++) await Frames(1);
        await Frames(30);
        Check("The zip line whirs until its end", on && whirs && !_player.Animator.Sounds.IsLooping("zip"), $"on {on}, whirs {whirs}");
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
