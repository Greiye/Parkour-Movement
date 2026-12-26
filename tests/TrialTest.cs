using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// The four timed trials: a simple bot runs each from start to finish at the agility it asks for, then the rules.
// Run: godot --headless --fixed-fps 60 --path . res://tests/trial_test.tscn   (-- --part=1..4 runs one trial, 5 the rules)
public partial class TrialTest : Node
{
    private static readonly string[] Keys = ["forward", "backward", "left", "right", "jump", "sprint", "slide"];
    private Node3D _scene;
    private DemoPlayer _player;
    private Trial _trial;
    private int _failures;

    private ParkourMotor Motor => _player.Motor;
    private Vector3 At => _player.GlobalPosition;

    public override async void _Ready()
    {
        GD.Seed(7);
        Trial.File = $"user://trials_test_{OS.GetProcessId()}.cfg";
        AddChild(_scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        int part = 0;
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--part=")) part = arg[7..].ToInt();
        try
        {
            Func<Task>[] routes = [Rooftops, NoFloor, WallRuns, Gauntlet];
            for (int i = 0; i < routes.Length; i++) if (part == 0 || part == i + 1) await Finishes(i, routes[i]);
            if (part is 0 or 5) await Rules();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(Trial.File));
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Finishes(int index, Func<Task> route)
    {
        _trial = Trial.Begin(_player, index);
        int seen = 0;
        string splits = "";
        void Watch() { if (_trial.Step > seen) { seen = _trial.Step; splits += $"{_trial.Run.Gates[seen - 1].Name} {_trial.Time:0.0}, "; } }
        GetTree().PhysicsFrame += Watch;
        await Frames(20);
        await route();
        await Frames(3);
        GetTree().PhysicsFrame -= Watch;
        LetGo();
        Check($"{_trial.Run.Title} can be finished at agility {_trial.Run.Rating}", _trial.Finished && _trial.Counts, $"{splits}at {At}");
        Check($"{_trial.Run.Title}: gold asks for a clean run, but no more", _trial.Time <= _trial.Run.Gold && _trial.Time > _trial.Run.Gold * 0.8f, $"{_trial.Time:0.0} s: {_trial.Run.Medal(_trial.Time)}");
    }

    // Heads for a point, jumping when told to (again after a second), and climbs up whatever ledge it catches
    private async Task<bool> Go(Vector3 to, Func<bool> done, Func<bool> jump = null, bool sprint = true, int frames = 420)
    {
        Input.ActionPress("forward");
        if (sprint) Input.ActionPress("sprint"); else Input.ActionRelease("sprint");
        int hung = 0, wait = 0;
        for (int i = 0; i < frames && !done(); i++)
        {
            Vector3 way = to - At;
            if (!Motor.IsHanging) _player.Rotation = new Vector3(0f, Mathf.Atan2(-way.X, -way.Z), 0f);
            hung = Motor.IsHanging ? hung + 1 : 0;
            if (hung == 12 || i >= wait && jump?.Invoke() == true) { if (hung == 12) hung = -30; await Tap("jump"); await Frames(1); if (!_player.IsOnFloor()) wait = i + 60; }
            else await Frames(1);
        }
        bool ok = done();
        if (!ok) GD.Print($"  bot stuck on the way to {to}, at {At}, step {_trial.Step}, hanging {Motor.IsHanging}, fallen {Motor.IsFallen}");
        Input.ActionRelease("forward"); Input.ActionRelease("sprint");
        return ok;
    }

    private Func<bool> Gate(int n) => () => _trial.Step > n;
    private bool Standing => _player.IsOnFloor() && !Motor.IsMantling;

    private async Task Bars(int gate)
    {
        Input.ActionPress("forward");
        await Until(() => At.X > 2.1f, 120);
        await Tap("jump");
        float last = 0f;
        for (int i = 0; i < 900 && _trial.Step <= gate; i++)
        {
            await Frames(1);
            if (Motor.IsOnBar && Motor.SwingAngle > 0.75f && Motor.SwingAngle > last) await Tap("jump");
            last = Motor.SwingAngle;
            if (At.X > 12.9f) Input.ActionRelease("forward");
        }
        Input.ActionRelease("forward");
    }

    private async Task Pole(int gate)
    {
        await Go(new(20.5f, 0f, -34f), () => Motor.IsOnPole, () => At.X > 16.2f, false);
        Input.ActionPress("forward");
        await Until(() => At.Y > 4.2f, 400);
        Input.ActionRelease("forward");
        Input.ActionPress("right");
        await Until(() => At.X > 20.6f, 150);
        Input.ActionRelease("right");
        await Go(new(24.5f, 0f, -34f), Gate(gate), () => true, false, 200);
    }

    private async Task Roofs(int gate)
    {
        await Go(new(60f, 0f, -34f), Gate(gate), () => At.X > 52.3f);
    }

    private async Task TowerZipPipesBlock(int gate)
    {
        await Go(new(38f, 0f, -18f), () => At.X < 39f);
        await Go(new(41f, 0f, -18f), () => Standing && At.Y > 1.9f, () => At.X > 39.2f, false);
        await Go(new(44f, 0f, -18f), Gate(gate), () => true, false);
        await Go(new(60f, 0f, -18f), () => Motor.IsOnZip, () => At.X > 45f, false);
        await Tap("slide");
        await Until(Gate(gate + 1), 500);
        await Until(() => Standing, 60);
        await Go(new(48f, 0f, -14f), () => At.X < 49f);
        await Go(new(45f, 0f, -10f), Gate(gate + 2), () => At.DistanceTo(new(45f, At.Y, -10f)) < 2.6f, false);
        await Go(new(50f, 0f, -6f), () => At.Z > -7f && Standing && At.Y < 0.3f);
        await Go(new(51f, 0f, 0f), Gate(gate + 3), () => At.Z > -4f, false);
    }

    private async Task Rooftops()
    {
        await Roofs(0);
        await Frames(20);
        await Go(new(54f, 0f, -30.3f), Gate(1), () => At.X < 58.5f, false);
        await TowerZipPipesBlock(2);
    }

    private async Task NoFloor()
    {
        await Bars(0);
        await Pole(1);
        await Go(new(23.1f, 0f, -29f), Gate(2), () => At.Z > -32.8f, false);
        await Go(new(19f, 0f, -28f), () => Standing && At.X < 19.5f, () => At.X < 22.6f, false);
        await Go(new(14f, 0f, -28f), Gate(3), () => At.X < 18.9f, false);
        await Go(new(13f, 0f, -21.5f), Gate(4), () => At.Z > -26.8f);
    }

    private async Task WallRuns()
    {
        await Go(new(31.2f, 0f, 0f), () => Motor.IsWallRunning, () => At.Z < 6.5f);
        Input.ActionPress("forward"); Input.ActionPress("sprint");
        await Until(() => !Motor.IsWallRunning || At.Z < -0.5f, 90);
        await Tap("jump");
        await Until(Gate(1), 90);
        await Until(() => Standing, 200);
        await Go(new(28.7f, 0f, -25f), Gate(2), () => true);
        await Go(new(28.7f, 0f, -25f), () => At.Z < -23.3f);
        await Go(new(24f, 0f, -24f), () => At.X < 26f);
        await Go(new(11.75f, 0f, -17f), () => At.X < 12.2f);
        await Kick(3);
        await Until(() => Standing, 200);
        await Go(new(-11f, 0f, -14f), () => At.X < -10f);
        await Go(new(-16f, 0f, -14f), Gate(4), () => At.X < -13f, false);
    }

    private async Task Kick(int gate)
    {
        await Go(new(11.75f, 0f, -8f), () => At.Z > -13f, null, false);
        _player.Rotation = Vector3.Zero;
        Input.ActionPress("left");
        await Tap("jump");
        for (int i = 0; i < 200 && _trial.Step <= gate; i++)
        {
            await Frames(1);
            bool left = Input.IsActionPressed("left");
            if (left && At.X < 10.7f || !left && At.X > 12.8f)
            {
                await Tap("jump");
                Input.ActionRelease(left ? "left" : "right"); Input.ActionPress(left ? "right" : "left");
            }
        }
        Input.ActionRelease("left"); Input.ActionRelease("right");
    }

    private async Task Gauntlet()
    {
        foreach (float wall in new[] { -25f, -19f, -13f, -7f }) await Go(new(-1f, 0f, 26f), () => At.X > wall + 0.6f, () => At.X > wall - 1.3f);
        await Go(new(-1f, 0f, 26f), Gate(0));
        await Go(new(0f, 0f, 24f), () => At.X > -1f);
        await Go(new(0f, 0f, 19f), () => Standing && At.Y > 1.9f, () => At.Z < 22.6f, false);
        await Go(new(0f, 0f, 9f), Gate(1), () => At.Z < 17.4f);
        await Go(new(4f, 0f, -3f), () => At.Z < -2.5f);
        await Go(new(4f, 0f, -8f), () => Standing && At.Y > 2.4f, () => At.Z < -5.8f, false);
        await Go(new(8f, 0f, -8f), Gate(2), () => At.X > 4.9f, false);
        await Go(new(4f, 0f, -20f), () => At.Z < -19f);
        await Go(new(2f, 0f, -24f), Gate(3), () => At.Z < -22f, false, 900);
        await Go(new(-1f, 0f, -30f), () => At.Z < -28f && Standing, null, false);
        await Go(new(-1.5f, 0f, -34f), () => Standing && At.Y is > 0.9f and < 1.2f && At.Z < -33.8f, () => At.Z < -31.2f, false);
        await Frames(15);
        _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
        await Bars(4);
        await Pole(5);
        await Go(new(38f, 0f, -34f), () => At.X > 37f);
        await Go(new(42f, 0f, -34f), () => Standing && At.Y > 0.9f, () => At.X > 40.4f, false);
        await Go(new(44.5f, 0f, -34f), () => Standing && At.Y > 1.9f, () => true, false);
        await Roofs(6);
        await Frames(20);
        await TowerZipPipesBlock(7);
        await Go(new(46f, 0f, 13f), () => At.X < 47f && At.Z > 11f);
        await Go(new(46f, 0f, 14f), () => At.X < 47.5f && At.Z > 13.5f, null, false);
        await Go(new(52f, 0f, 14f), Gate(11), () => At.X > 48.7f, false);
    }

    private async Task Rules()
    {
        LetGo();
        Motor.Agility.Rating = 9;
        var run = Trial.All[1];
        _trial = Trial.Begin(_player, 1);
        await Frames(60);
        Check("The clock waits for the first step", _trial.Time == 0f && _trial.Step == 0, $"{_trial.Time:0.00}");
        _player.GlobalPosition = new(24.5f, 4.05f, -34f);
        await Frames(10);
        Check("Checkpoints only count in order", _trial.Step == 0, $"{_trial.Step}");
        _player.GlobalPosition = run.Gates[0].Back;
        await Frames(10);
        bool passed = _trial.Step == 1;
        float time = _trial.Time;
        _player.GlobalPosition = new(18f, 0.05f, -31f);
        await Frames(10);
        Check("The floor sends you back to the last checkpoint, and the clock runs on", passed && At.DistanceTo(run.Gates[0].Back) < 0.3f && _trial.Time > time + 0.1f, $"step {_trial.Step}, {At}");

        async Task Rest()
        {
            for (int i = _trial.Step; i < _trial.Run.Gates.Length; i++) { _player.GlobalPosition = _trial.Run.Gates[i].Back; _player.Velocity = Vector3.Zero; await Frames(10); }
        }
        await Rest();
        float first = _trial.Time;
        Check("The first finish is the best", _trial.Finished && Mathf.IsEqualApprox(Trial.Best(run), first) && _trial.Text.Contains("Gold"), _trial.Text);

        _trial = Trial.Begin(_player, 1);
        await Frames(5);
        _player.GlobalPosition += Vector3.Right;
        await Frames(120);
        await Rest();
        Check("A slower one does not replace it", _trial.Finished && _trial.Time > first && Mathf.IsEqualApprox(Trial.Best(run), first), $"{_trial.Time:0.00}, best {Trial.Best(run):0.00}");

        _trial = Trial.Begin(_player, 0);
        await Frames(5);
        Motor.Agility.Rating = 20;
        await Rest();
        Check("Nor does one with another agility count", _trial.Finished && !_trial.Counts && Trial.Best(Trial.All[0]) == 0f, _trial.Text);

        _trial = Trial.Begin(_player, 0);
        await Frames(5);
        _scene.GetNode<TestStations>("Stations").Go(0);
        await Frames(3);
        Check("Going to a station ends it", !IsInstanceValid(_trial), "");
        Check("Medals run gold, silver, bronze", Trial.All.All(t => t.Gold < t.Silver && t.Silver < t.Bronze), "");
    }

    private void LetGo() { foreach (var key in Keys) Input.ActionRelease(key); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}
