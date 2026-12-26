using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Mike's fix notes of 2026-12-25: poles, slides, debug mode, the button setup, modes, leaps, pushing, recoil and enemies with health kits.
// Run: godot --headless --fixed-fps 60 --path . res://tests/fix_notes_test.tscn
public partial class FixNotesTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private Node3D _scene;
    private DemoPlayer _player;
    private int _failures;

    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;

    public override async void _Ready()
    {
        GD.Seed(7);
        AddChild(_scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        Motor.ClumsyMovement = false;
        await Frames(2);
        try
        {
            await Slides();
            await Poles();
            await Modes();
            await Fighting();
            await Pushing();
            await Gun();
            await Lock();
            await Kits();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task<float> SlideLength(string kind)
    {
        await Stand(kind, Open + new Vector3(0f, 0f, 8f), 30);
        Classes.StandDown();
        Input.ActionPress("forward"); Input.ActionPress("sprint");
        await Frames(50);
        await Tap("slide", 2);
        Vector3 from = _player.GlobalPosition;
        await Until(() => !Motor.IsSliding, 200);
        float far = _player.GlobalPosition.DistanceTo(from);
        Input.ActionRelease("forward"); Input.ActionRelease("sprint");
        return far;
    }

    private async Task Slides()
    {
        float plain = await SlideLength("Fighter");
        int agility = Motor.Row.Rating;
        GameMode.Debug = true;
        await Frames(2);
        float debug = await SlideLength("Fighter");
        int inDebug = Motor.Row.Rating;
        GameMode.Debug = false;
        Check("Debug mode leaves agility alone, so slides are as long", agility == inDebug && plain > 3f && Mathf.Abs(plain - debug) < 0.4f, $"agility {agility} and {inDebug}, {plain:0.0} m and {debug:0.0} m");
        Motor.Agility.Rating = 8;

        var wall = Box(Open + new Vector3(0f, 1.5f, -2f), new Vector3(4f, 3f, 0.4f));
        await Stand(null, Open + new Vector3(0f, 0f, 5.5f), 30);
        bool crashed = false, planted = false;
        void Crash() => crashed = true;
        Motor.Crashed += Crash;
        Input.ActionPress("forward"); Input.ActionPress("sprint");
        await Until(() => _player.GlobalPosition.Z < Open.Z + 1.2f, 120);
        await Tap("slide");
        await Frames(2);
        bool slid = Motor.IsSliding;
        planted = await Until(() => Motor.IsPlanted, 60);
        Input.ActionRelease("forward"); Input.ActionRelease("sprint");
        await Frames(40);
        Check("Sliding into a wall plants the feet, then stands", planted && !crashed && !Motor.IsRagdolling && !Motor.IsFallen && !Motor.IsSliding && !Motor.IsProne, $"planted {planted}, crashed {crashed}, slid {slid}");
        Motor.Crashed -= Crash;
        wall.QueueFree();
        await Frames(2);
    }

    private async Task Poles()
    {
        foreach (int turn in new[] { 0, 90, 180, 270 })
        {
            Motor.CancelAll();
            _player.GlobalPosition = new Vector3(18.5f, 0.05f, -34f);
            _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
            Motor.Agility.Rating = 10;
            await Frames(5);
            Input.ActionPress("forward");
            await Frames(6);
            await Tap("jump");
            bool on = await Until(() => Motor.IsOnPole, 60);
            Input.ActionRelease("forward");
            await Frames(15);
            _player.RotateY(Mathf.DegToRad(turn));
            await Frames(2);
            float at = _player.GlobalPosition.Y;
            Input.ActionPress("forward"); await Frames(40); Input.ActionRelease("forward");
            float up = _player.GlobalPosition.Y - at;
            await Frames(3);
            at = _player.GlobalPosition.Y;
            Input.ActionPress("backward"); await Frames(12); Input.ActionRelease("backward");
            float down = _player.GlobalPosition.Y - at;
            Check($"Forward climbs a pole, back climbs down, seen from {turn} degrees", on && up > 0.2f && down < -0.05f, $"on {on}, {up:0.00} and {down:0.00} m");
        }
    }

    private async Task Modes()
    {
        await Stand(null, Open);
        Motor.Mode = LocomotionMode.Default;
        string seen = "";
        for (int i = 0; i < 3; i++) { await Tap("freerun", 3); seen += Motor.Mode + " "; }
        Check("The mode button goes round three modes", seen == "Parkour Freerun Default ", seen);
        Motor.AutoVault = true;
        Motor.Agility.Rating = 8;
        foreach (var (mode, by) in new[] { (LocomotionMode.Default, true), (LocomotionMode.Parkour, false) })
        {
            var box = Box(Open + new Vector3(0f, 0.45f, -1f), new Vector3(3f, 0.9f, 0.5f));
            await Stand(null, Open + new Vector3(0f, 0f, 4f));
            Motor.Mode = mode;
            bool vaulted = false;
            void Vault() => vaulted = true;
            Motor.VaultStarted += Vault;
            Input.ActionPress("forward");
            await Frames(80);
            Input.ActionRelease("forward");
            Motor.VaultStarted -= Vault;
            Check($"{mode}: a vault {(by ? "comes by itself" : "takes a press")}", vaulted == by, $"vaulted {vaulted}");
            box.QueueFree();
            await Frames(3);
        }
        Motor.AutoVault = false;
        Motor.Mode = LocomotionMode.Default;
        string Pad(string action) => ButtonMap.Name(action, true);
        Check("Xbox buttons: jump Y, low A, mode B", Pad("jump") == "Y" && Pad("slide") == "A" && Pad("freerun") == "B" && Pad("reload") == "B", $"{Pad("jump")} {Pad("slide")} {Pad("freerun")}");
    }

    private async Task Fighting()
    {
        var foe = Dummy(Open + new Vector3(0f, 0f, -6f));
        await Stand("Fighter", Open);
        Classes.Engage(foe.Combatant);
        await Frames(5);
        float top = _player.GlobalPosition.Y;
        Input.ActionPress("jump");
        for (int i = 0; i < 20; i++) { await Frames(1); top = Mathf.Max(top, _player.GlobalPosition.Y); }
        Input.ActionRelease("jump");
        Check("No jumping in a fight", top < 0.2f, $"{top:0.00} m");
        await Frames(40);
        await Tap("class_a", 1);
        Check("A ducks", Classes.Avoiding == Avoid.Duck, $"{Classes.Avoiding}");

        foreach (string name in new[] { "Karate", "Monk", "Taekwondo", "Boxer", "Brawler", "Stick Fighter", "Staff Fighter" })
        {
            foe.Combatant.Restore();
            foe.GlobalPosition = Open + new Vector3(0f, 0f, -3f);
            await Stand(name, Open + new Vector3(0f, 0f, 5f));
            Classes.Engage(foe.Combatant);
            await Frames(3);
            Input.ActionPress("forward"); Input.ActionPress("sprint");
            await Until(() => _player.GlobalPosition.Z < foe.GlobalPosition.Z + 3.6f, 120);
            float health = foe.Combatant.Health;
            Strike thrown = null;
            void See(Strike s) => thrown ??= s;
            Classes.Striker.Started += See;
            top = 0f;
            await Tap(Classes.Kit.ActionOn(PadSlot.Y));
            for (int i = 0; i < 50; i++) { await Frames(1); top = Mathf.Max(top, _player.GlobalPosition.Y); }
            Input.ActionRelease("forward"); Input.ActionRelease("sprint");
            Classes.Striker.Started -= See;
            Check($"{name}: Y at a run leaps and attacks", top > 0.25f && thrown != null, $"{top:0.0} m up, struck {thrown != null}, {health - foe.Combatant.Health:0} damage");
        }
        foreach (string name in new[] { "Capoeirista", "Staff Fighter" })
        {
            await Stand(name, Open);
            Classes.Engage(foe.Combatant);
            await Frames(5);
            Check($"{name}: sweeps with A and pushes with B", Classes.Kit.Label(PadSlot.A) == "Low sweep" && Classes.Kit.Label(PadSlot.B) == "Push kick", $"{Classes.Kit.Label(PadSlot.A)}, {Classes.Kit.Label(PadSlot.B)}");
        }
        foe.QueueFree();
        await Stand(null, Open);
    }

    private async Task Pushing()
    {
        float[] moved = new float[2];
        float balance = 100f, stamina = 1f;
        foreach (var (kind, i) in new[] { (PropKind.Crate, 0), (PropKind.Stool, 1) })
        {
            var prop = new Prop { Kind = kind, Position = Open + new Vector3(0f, 0.6f, -1.2f) };
            _scene.AddChild(prop);
            await Stand(null, Open + new Vector3(0f, 0f, 1.5f), 40);
            Vector3 from = prop.GlobalPosition;
            Input.ActionPress("forward");
            for (int f = 0; f < 60; f++) { await Frames(1); if (i == 0) (balance, stamina) = (Mathf.Min(balance, Self.Poise), Mathf.Min(stamina, Motor.Stamina)); }
            Input.ActionRelease("forward");
            moved[i] = (prop.GlobalPosition - from).Length();
            prop.QueueFree();
            await Frames(3);
        }
        Check("A crate is slower to push than a stool", moved[0] > 0.2f && moved[0] < moved[1] * 0.8f, $"{moved[0]:0.0} and {moved[1]:0.0} m");
        Check("Pushing it costs balance and stamina", balance is < 99f and > 40f && stamina is < 0.99f and > 0.5f, $"{balance:0} balance, {stamina * 100f:0}% stamina");
    }

    private async Task Gun()
    {
        await Stand(null, Open);
        var weapons = _player.Weapons;
        weapons.Draw(Weapon.Pistol);
        await Frames(20);
        Check("No circle from the hip", weapons.CircleShown == false, "");
        Input.ActionPress("aim");
        await Frames(40);
        bool circle = weapons.CircleShown;
        float before = _player.Camera.Pitch, peak = before;
        await Tap("attack");
        for (int i = 0; i < 40; i++) { await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); peak = Mathf.Max(peak, _player.Camera.Pitch); }
        float left = (_player.Camera.Pitch - before) / Mathf.Max(peak - before, 0.0001f);
        Check("A circle while aiming, and the view settles after a shot", circle && peak > before + 0.003f && left is < 0.5f and > -0.05f, $"kick {Mathf.RadToDeg(peak - before):0.00} degrees, {left * 100f:0}% stays");
        await Tap("jump", 10);
        Check("No jumping while aiming", _player.IsOnFloor(), "");
        Input.ActionRelease("aim");
        int rounds = weapons.Ammo;
        var mode = Motor.Mode;
        await Hold("reload", "freerun");
        await Until(() => weapons.Ammo == weapons.MagazineSize, 240);
        Check("With the pistol out the mode button reloads", rounds < weapons.MagazineSize && weapons.Ammo == weapons.MagazineSize && Motor.Mode == mode, $"{rounds} to {weapons.Ammo}, {Motor.Mode}");
        weapons.Draw(Weapon.None);
        await Frames(3);
    }

    private async Task Hold(params string[] both)
    {
        foreach (var a in both) Input.ActionPress(a);
        await Frames(3);
        foreach (var a in both) Input.ActionRelease(a);
        await Frames(2);
    }

    // The locked view and the enemy both glide from tick to tick, whatever part of one the screen is at
    private async Task Lock()
    {
        var foe = Dummy(Open + new Vector3(0f, 0f, -4f));
        await Stand("Fighter", Open);
        Classes.Engage(foe.Combatant);
        await Frames(40);
        Engine.MaxFps = 0;
        Input.ActionPress("right");
        await Frames(20);
        float worst = 0f, last = float.NaN;
        for (int i = 0; i < 60; i++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            float turned = _player.Smoother.YawOffset;
            worst = Mathf.Max(worst, Mathf.Abs(turned));
            last = turned;
        }
        Input.ActionRelease("right");
        Check("The locked view trails its last turn", worst > 0f && worst < 0.2f, $"{Mathf.RadToDeg(worst):0.0} degrees at most");
        foe.QueueFree();
        await Stand(null, Open);
    }

    private async Task Kits()
    {
        foreach (float chance in new[] { 0f, 1f })
        {
            await Stand(null, DemoPlayer.Arena + new Vector3(0f, 0f, 9f));
            _player.FoeKind = "Fighter";
            _player.FoeCount = 1;
            _player.FoeTuning.HealChance = chance;
            _player.FoesOn = true;
            await Frames(10);
            var foe = _player.Foes[0];
            foe.Brain.Notice(Self);
            await Frames(20);
            foe.Combatant.Health = foe.Combatant.MaxHealth * 0.3f;
            float low = foe.Combatant.Health;
            bool used = false;
            for (int i = 0; i < 700 && !used; i++) { Self.Restore(); await Frames(1); used = foe.Kits.IsUsing; }
            await Until(() => foe.Combatant.Health > low + 30f, 300);
            Check(chance > 0f ? "A hurt enemy with a kit backs off and heals" : "One without never does", used == chance > 0f && foe.Combatant.Health > low + 30f == chance > 0f, $"{low:0} to {foe.Combatant.Health:0}, {foe.Brain.Doing}");
            _player.FoesOn = false;
            await Frames(5);
        }
        Check("The chance is one in twenty", Mathf.IsEqualApprox(new EnemyTuning().HealChance, 0.05f), "");
    }

    private CombatDummy Dummy(Vector3 at)
    {
        var foe = new CombatDummy { Position = at, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(foe);
        return foe;
    }

    private StaticBody3D Box(Vector3 at, Vector3 size)
    {
        var body = new StaticBody3D { Position = at };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size } });
        _scene.AddChild(body);
        return body;
    }

    private async Task Look(float pitch) { _player.Camera.AddPitch(pitch - _player.Camera.Pitch); await Frames(20); }

    private async Task Stand(string kind, Vector3 at, int then = 35)
    {
        Motor.CancelAll();
        if (Classes.Kit?.Definition.Name != kind) _player.UseClass(kind);
        (_player.GlobalPosition, _player.Rotation, _player.Velocity) = (at, Vector3.Zero, Vector3.Zero);
        _player.Camera.AddPitch(-_player.Camera.Pitch);
        Self.Restore();
        Motor.RestoreStamina();
        await Frames(then);
    }

    private async Task Tap(string action, int after = 0)
    {
        Input.ActionPress(action);
        await Frames(1);
        Input.ActionRelease(action);
        await Frames(after);
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}
