using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Debug and normal play, the bars, and health kits.
// Run: godot --headless --fixed-fps 60 --path . res://tests/game_mode_test.tscn
public partial class GameModeTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private DemoPlayer _player;
    private int _failures;

    private Combatant Self => _player.Classes.Self;
    private HealthKits Kits => _player.Kits;
    private ParkourMotor Motor => _player.Motor;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        Motor.ClumsyMovement = false;
        try
        {
            Check("Tests start in normal play", !GameMode.Debug && !_player.ShowsDebug, "");
            await Debug();
            await Ammo();
            await Healing();
            await Interrupted();
            await Refused();
            await Pickups();
            await Regrowth();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GameMode.Debug = false;
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Debug()
    {
        await Place();
        int agility = Motor.Row.Rating;
        Self.Stats.Strength = 11;
        GameMode.Debug = true;
        await Frames(2);
        Check("Debug has every stat at 20, and leaves agility alone", Motor.Row.Rating == 8 && Enum.GetValues<Stat>().All(s => Self.Stats[s] == 20) && _player.ShowsDebug, $"agility {Motor.Row.Rating}");
        Self.Suffer(200f, null, true);
        Self.Take(new HitInfo { Direction = Vector3.Forward, Damage = 200f });
        Self.Stamina = 0f;
        Motor.Tire(1f);
        bool stands = Self.IsAlive;
        await Frames(2);
        Check("200 damage leaves full health", stands && Self.Health == Self.MaxHealth && !Self.Wounds.Bleeding && Self.Wounds.BrokenOf(Wounds.All) == 0, $"{Self.Health}");
        Check("Neither stamina runs down", Self.Stamina == Self.FullStamina && Motor.Stamina > 0.99f, $"{Self.Stamina}, {Motor.Stamina}");
        _player.UseClass("Fighter");
        Check("Another class keeps its agility too", Motor.Row.Rating == 9, $"{Motor.Row.Rating}");
        GameMode.Debug = false;
        Check("Off, the class's own agility is back", Motor.Row.Rating == _player.Classes.Kit.Definition.Agility && Self.Stats.Strength == 11 && Self.Stats.Willpower == 8 && !_player.ShowsDebug, $"agility {Motor.Row.Rating}, strength {Self.Stats.Strength}");
        _player.UseClass("");
        Check("And one's own without a class", Motor.Row.Rating == agility, $"{Motor.Row.Rating}");
        Self.Stats.Strength = 8;

        var meter = _player.Animator.Meter;
        await Frames(40);
        bool full = meter.IsShown && !_player.Pad.HideBars;
        GameMode.InCity = true;
        await Frames(60);
        Check("The bars always show, but not in the city", full && !meter.IsShown && _player.Pad.HideBars, "");
        GameMode.InCity = false;
    }

    private async Task Ammo()
    {
        await Place();
        var guns = _player.Weapons;
        await Tap("pistol", 40);
        int shots = 0;
        Action fired = () => shots++;
        guns.Fired += fired;
        for (int i = 0; i < 4000 && !(guns.Ammo == 0 && guns.OutOfAmmo); i++) { if (i % 12 == 0) await Tap("attack", 1); else await Frames(1); }
        await Tap("attack", 30);
        Check("The pistol runs out", shots == guns.MagazineSize * 4 && !guns.IsReloading && !guns.TryReload(), $"{shots} shots, {guns.Reserve} left");
        guns.Fired -= fired;
        await Tap("pistol", 20);
        guns.Restock();
        Check("And is filled on starting over", guns.Ammo == guns.MagazineSize && guns.Reserve == 3 * guns.MagazineSize && !guns.InfiniteKnives, $"{guns.Ammo}, {guns.Reserve}");
    }

    private async Task Healing()
    {
        await Place();
        Self.Health = 50f;
        Kits.Count = 2;
        await Tap("heal", 1);
        Check("A kit takes its time", Kits.IsUsing && Self.Health < 55f && Kits.Count == 2, $"{Self.Health:0}");
        await Frames(75);
        float half = Self.Health;
        Input.ActionPress("forward");
        await Frames(30);
        float pace = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();
        bool still = Kits.IsUsing;
        await Frames(60);
        await Frames(40);
        float run = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();
        Input.ActionRelease("forward");
        Check("It heals 40, evenly over 2.5 s", half is > 65f and < 75f && Mathf.Abs(Self.Health - 90f) < 0.5f && Kits.Count == 1, $"{half:0} half way, {Self.Health:0}, {Kits.Count} left");
        Check("At half pace meanwhile", still && pace < run * 0.6f && pace > run * 0.4f, $"{pace:0.0} of {run:0.0} m/s");
    }

    private async Task Interrupted()
    {
        await Place();
        Self.Health = 40f;
        Kits.Count = 1;
        await Tap("heal", 60);
        Self.Take(new HitInfo { Direction = Vector3.Forward, Damage = 5f });
        await Frames(2);
        bool stopped = !Kits.IsUsing;
        float then = Self.Health;
        await Frames(120);
        Check("A hit stops it and the kit is kept", stopped && Kits.Count == 1 && Self.Health <= then + 0.1f, $"{then:0} health, {Kits.Count} kit");
        await Tap("heal", 120);
        Check("Used again it gives only the rest", Kits.Count == 0 && Self.Health is > 74f and < 76f, $"{Self.Health:0}");
        Self.Health = 40f;
        Kits.Count = 1;
        await Tap("heal", 20);
        await Tap("dash", 3);
        Check("A dash stops it", !Kits.IsUsing && Kits.Count == 1, "");
        await Frames(60);
    }

    private async Task Refused()
    {
        await Place();
        Kits.Refill();
        Self.Restore();
        string why = "";
        Kits.Refused += text => why = text;
        await Tap("heal", 2);
        Check("Not when unhurt, and it says so", !Kits.IsUsing && why == "Not hurt", why);
        Self.Health = 40f;
        Kits.Count = 0;
        await Tap("heal", 2);
        Check("Nor without any", !Kits.IsUsing && why == "No health kits", why);
        Kits.Infinite = true;
        await Tap("heal", 160);
        Check("Infinite kits never run out", Self.Health > 79f && Kits.Count == 0, $"{Self.Health:0}");
        Kits.Infinite = false;
        Kits.Count = 1;
        Kits.Delve = true;
        Self.Health = 60f;
        Self.Wounds.Break(BodyZone.LeftArm);
        await Tap("heal", 160);
        Check("In a dungeon it splints and doesn't heal", Self.Health < 61f && !Self.Wounds.Broken(BodyZone.LeftArm) && Kits.Count == 0, $"{Self.Health:0}");
        Kits.Delve = false;
        Self.Restore();
    }

    private async Task Pickups()
    {
        var spot = _player.GetParent().GetChildren().OfType<HealthKitPickup>().First();
        spot.Back = 1f;
        Kits.Count = 1;
        await Place(spot.GlobalPosition + Vector3.Up * 0.1f);
        await Frames(3);
        bool taken = Kits.Count == 2 && !spot.IsThere;
        await Place();
        await Frames(65);
        Check("Kits lie about, and come back", taken && spot.IsThere, $"{Kits.Count}");
    }

    private async Task Regrowth()
    {
        await Place();
        Self.Suffer(80f);
        Self.Wounds.Reset();
        await Frames(700);
        Check("By itself health only comes back to a third", Mathf.Abs(Self.Health - Self.MaxHealth / 3f) < 0.5f, $"{Self.Health:0}");
    }

    private async Task Place(Vector3? at = null)
    {
        Motor.CancelAll();
        _player.Velocity = Vector3.Zero;
        _player.GlobalPosition = at ?? Open;
        _player.Rotation = Vector3.Zero;
        await Frames(10);
    }

    private async Task Tap(string action, int after)
    {
        Input.ActionPress(action);
        await Frames(1);
        Input.ActionRelease(action);
        await Frames(after);
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}
