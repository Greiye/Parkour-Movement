using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Plays every class through its own buttons, one kit at a time.
// Run: godot --headless --fixed-fps 60 --path . res://tests/all_classes_test.tscn -- --class=Ranger   (none for all)
public partial class AllClassesTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;

    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;
    private Combatant Self => _player.Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private float Dealt => Foe.MaxHealth - Foe.Health;
    private T Kit<T>() where T : ClassKit => (T)Classes.Kit;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        Motor.ClumsyMovement = false;
        _player.Enemies = false;
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--class="))?[8..] ?? "";
        (string Name, Func<Task> Test)[] all = [("Ranger", Ranger), ("Monk", Monk), ("Boxer", Boxer), ("Taekwondo", Taekwondo)];
        try
        {
            foreach (var (name, test) in all)
            {
                if (only != "" && only != name) continue;
                _player.UseClass(name);
                Check($"{name} equips", Classes.Kit?.Definition.Name == name, Classes.Kit?.Definition.Name ?? "none");
                await test();
            }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Ranger()
    {
        var kit = Kit<RangerKit>();
        await Face(Vector3.Forward * 9f);
        Hold("ranger_draw");
        await Frames(60);
        await Press("ranger_loose", 30);
        Check("Full draw hits hard", Dealt is >= 24f and <= 28f, $"{Dealt}");
        Free();
        await Face(Vector3.Forward * 9f);
        await Press("ranger_loose", 30);
        Check("Snap shot", Dealt is >= 6f and <= 10f, $"{Dealt}");
        Check("Twelve arrows, less two", kit.Left(RangerKit.Arrow.Broadhead) is 10 or 11, $"{kit.Left(RangerKit.Arrow.Broadhead)}");

        // A piton in the big wall, and then hanging from it
        await Press("ranger_arrow", 5);
        Check("LB is the next arrow", kit.Nocked == RangerKit.Arrow.Piton, $"{kit.Nocked}");
        await Away();
        await Place(new Vector3(29f, 0.05f, 8f), -Mathf.Pi / 2f);
        await Look(0.35f);
        await Press("shared_lock", 5);
        await Press("ranger_loose", 30);
        int holds = ParkourMotor.SharedHandholds.Count;
        Vector3 at = holds > 0 ? ParkourMotor.SharedHandholds[0].Point : Vector3.Zero;
        Check("Piton arrow leaves a hold", holds == 1 && at.Y > 1.5f, $"{holds} at {at}");
        Classes.StandDown();
        await Place(new Vector3(31.2f, Mathf.Max(0.05f, at.Y - 2.4f), at.Z), -Mathf.Pi / 2f);
        Hold("forward");
        await Tap("jump");
        bool hung = await Until(() => Motor.IsOnLedge, 60);
        Check("Hangs from it", hung, $"{_player.GlobalPosition}");
        Free();
        await Frames(20);

        // A line up to the wall
        await Away();
        await Place(new Vector3(20f, 0.05f, 8f), -Mathf.Pi / 2f);
        await Look(0.42f);
        await Press("shared_lock", 5);
        await Press("ranger_arrow", 5);
        await Press("ranger_loose", 45);
        var line = _player.GetParent().GetChildren().OfType<ZipLine>().LastOrDefault();
        Check("Line arrow strings a zip line", kit.Nocked == RangerKit.Arrow.Line && line != null && line.High.Y - line.Low.Y > 1.5f, line == null ? "none" : $"{line.High} to {line.Low}");
        if (line != null)
        {
            Classes.StandDown();
            Vector3 along = line.High.Lerp(line.Low, 0.25f);
            await Place(along + Vector3.Down * 2.1f, Mathf.Pi / 2f);
            Hold("forward");
            bool rode = await Until(() => Motor.IsOnZip, 40);
            Check("Which can be ridden", rode, $"{_player.GlobalPosition}");
        }

        // From a wall run
        Free();
        await Face(Vector3.Forward * 9f);
        for (int i = 0; i < 2; i++) await Press("ranger_arrow", 5);
        await WallRunAt("ranger_loose", 9f);
        Check("Shoots out of a wall run", Dealt > 5f && _wasRunning, $"{Dealt}, running {_wasRunning}");

        await Face(Vector3.Forward * 1.3f);
        Vector3 from = _player.GlobalPosition;
        await Press("ranger_kickoff", 60);
        Check("Kick-off springs back", Dealt > 5f && _player.GlobalPosition.DistanceTo(from) > 2f, $"{Dealt}, {_player.GlobalPosition.DistanceTo(from):0.0} m");
    }

    private async Task Monk()
    {
        var kit = Kit<MonkKit>();
        await Face(Vector3.Forward * 1.1f);
        await Press("monk_left", 14); await Press("monk_left", 14);
        float two = Dealt;
        await Press("monk_right", 24);
        Check("X X Y string", two > 8f && Dealt - two > 9f, $"{two} then {Dealt - two}");
        await Press("monk_kick", 40);
        Check("Front kick", Foe.Health < Foe.MaxHealth - 28f, $"{Dealt}");

        await Face(Vector3.Forward * 1.1f, DummyMode.Attack);
        await Until(() => _foe.Striker.IsBusy, 200);
        await Frames(25);
        await Tap("monk_parry");
        await Until(() => kit.Opening, 20);
        Check("Parry opens them up", kit.Opening && Self.Health == Self.MaxHealth, $"{kit.Label(PadSlot.X)}, health {Self.Health}");
        float before = Dealt;
        await Press("monk_left", 20);
        Check("Elbow out of a parry", Dealt > before + 7f, $"{Dealt - before}");

        await Face(Vector3.Forward * 1.1f, DummyMode.Attack);
        await Until(() => _foe.Striker.IsBusy, 200);
        await Frames(27);
        await Tap("monk_slip");
        await Until(() => kit.Opening, 20);
        Check("Slip opens them up", kit.Opening && Self.Health == Self.MaxHealth, $"health {Self.Health}");

        await Face(Vector3.Forward * 1.1f);
        Foe.Unbalance(200f, 0f);
        await Frames(2);
        Hold("monk_power");
        await Press("monk_right", 30);
        Free();
        Check("Finisher floors", Dealt is > 30f and < 40f && Foe.Floored > 0f, $"{Dealt}, floored {Foe.Floored:0.0}");

        await WallRunAt("monk_power", 3.5f);
        Check("Flying kick out of a wall run", Dealt > 12f && _wasRunning, $"{Dealt}, running {_wasRunning}");

        await SlideAt("monk_power", 4.5f);
        Check("Slide sweep floors", Dealt > 4f && Foe.Floored > 0f && _wasRunning, $"{Dealt}, floored {Foe.Floored:0.0}, sliding {_wasRunning}");
    }

    private async Task Boxer()
    {
        var kit = Kit<BoxerKit>();
        await Face(Vector3.Forward * 1.1f);
        await Press("monk_left", 12);
        float jab = Dealt;
        Hold("monk_power");
        await Press("monk_right", 40);
        Free();
        Check("Loaded cross", Dealt - jab > 18f, $"jab {jab}, loaded {Dealt - jab}");
        await Press("monk_stance", 5);
        await Face(Vector3.Forward * 1.1f, DummyMode.Attack);
        Hold("monk_parry");
        await Until(() => Self.Health < Self.MaxHealth, 200);
        Check("Peek-a-boo guards", Self.Guarding && Self.Health > Self.MaxHealth - 5f, $"{Self.Health}");
        Free();
    }

    private async Task Taekwondo()
    {
        var kit = Kit<TaekwondoKit>();
        await Face(Vector3.Forward * 1.9f);
        await Press("monk_right", 40);
        float tip = Dealt;
        await Face(Vector3.Forward * 0.85f);
        await Press("monk_right", 40);
        Check("Best at the end of its reach", tip > Dealt * 1.8f, $"{tip} against {Dealt}");
        await Press("monk_stance", 5);
        await Face(Vector3.Forward * 1.7f);
        await Press("monk_right", 25);
        Check("Low kicks slow", Foe.Slowed > 0f, $"{Foe.Slowed:0.0} s");
    }

    // --- helpers

    private bool _wasRunning;

    // Runs along the long wall and presses the button with a foe that far ahead
    private async Task WallRunAt(string action, float ahead)
    {
        await NewFoe(new Vector3(30.9f, 0.05f, 10f - ahead));
        Motor.Agility.Rating = Mathf.Max(Motor.Agility.Rating, 11);
        await Place(new Vector3(31.3f, 0.05f, 17f));
        await Frames(10);
        await Press("shared_lock", 5);
        await Place(new Vector3(31.3f, 1.5f, 17f));
        _player.Velocity = new Vector3(0f, 2f, -7f);
        Hold("forward");
        await Until(() => Motor.IsWallRunning, 40);
        await Until(() => _player.GlobalPosition.Z < 11.5f || !Motor.IsWallRunning, 60);
        _wasRunning = Motor.IsWallRunning;
        await Press(action, 60);
        Free();
    }

    private async Task SlideAt(string action, float ahead)
    {
        await NewFoe(Open + Vector3.Forward * (6f + ahead));
        await Place(Open);
        await Frames(10);
        await Press("shared_lock", 5);
        _player.Velocity = Vector3.Forward * 8f;
        Hold("forward");
        Hold("sprint");
        await Frames(20);
        await Tap(Classes.Kit.Actions.First(a => a.Slot == PadSlot.RB).Name);
        await Until(() => Motor.IsSliding, 10);
        await Until(() => _foe.GlobalPosition.DistanceTo(_player.GlobalPosition) < 2.6f || !Motor.IsSliding, 60);
        _wasRunning = Motor.IsSliding;
        await Press(action, 25);
        Free();
    }

    private async Task<CombatDummy> NewFoe(Vector3 at, DummyMode mode = DummyMode.Idle, float health = 100f)
    {
        await Away();
        _foe = new CombatDummy { Mode = mode, Position = at, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(_foe);
        Self.Restore();
        await Frames(3);
        return _foe;
    }

    private async Task Away()
    {
        Free();
        Classes.StandDown();
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
    }

    // A fresh foe ahead of a fresh player, locked on
    private async Task Face(Vector3 offset, DummyMode mode = DummyMode.Idle)
    {
        await NewFoe(Open + offset, mode);
        await Place(Open);
        await Frames(10);
        await Press("shared_lock", 25);
    }

    private async Task Look(float pitch) { _player.Camera.AddPitch(pitch - _player.Camera.Pitch); await Frames(20); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private static void Hold(string action) => Input.ActionPress(action);
    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Press(string action, int then) { await Tap(action); await Frames(then); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }

    private async Task Place(Vector3 at, float yaw = 0f)
    {
        Free();
        _player.Rotation = new Vector3(0f, yaw, 0f);
        _player.GlobalPosition = at;
        _player.Velocity = Vector3.Zero;
        Motor.CancelAll();
        await Frames(1);
    }
}
