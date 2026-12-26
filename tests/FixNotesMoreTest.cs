using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The second half of the fix notes: weapon wheel, aim assist, worn weapons, the training map and the tutorial.
// Run: godot --headless --fixed-fps 60 --path . res://tests/fix_notes_more_test.tscn
public partial class FixNotesMoreTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private Node3D _scene;
    private DemoPlayer _player;
    private int _failures;

    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private ParkourWeapons.ParkourWeapons Weapons => _player.Weapons;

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
            await Wheel();
            await Assist();
            await WallRuns();
            await Map();
            await Lessons();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Wheel()
    {
        await Stand(null, Open);
        Check("What is carried is worn", _player.Carried.Wears(Weapon.Pistol) && _player.Carried.Wears(Weapon.Knife) && _player.Carried.Wears(Weapon.Hammer), string.Join(", ", Weapons.Items.Select(i => $"{i.Name} {_player.Carried.Wears(i.Slot)}")));
        await Tap("weapon_next", 3);
        Check("A tap draws the next weapon", Weapons.Current == Weapon.Pistol && !_player.Wheel.IsOpen, $"{Weapons.Current}");
        Check("In the hand it is not on the hip too", !_player.Carried.Wears(Weapon.Pistol) && _player.Carried.Wears(Weapon.Knife), "");
        async Task Choose(string way)
        {
            Input.ActionPress("weapon_next");
            await Frames(25);
            if (way != null) { Input.ActionPress(way); await Frames(5); }
        }
        float yaw = _player.Rotation.Y;
        await Choose("look_right");     // empty hands on top, then the pistol, then the knife
        bool open = _player.Wheel.IsOpen;
        var picked = _player.Wheel.Picked;
        Input.ActionRelease("look_right");
        await Frames(2);
        Input.ActionRelease("weapon_next");
        await Frames(3);
        Check("Held, the stick picks and letting go draws", open && picked != null && Weapons.Item == picked && !_player.Wheel.IsOpen, $"open {open}, {picked?.Name}, holds {Weapons.Item?.Name}");
        Check("The view stays still meanwhile", Mathf.Abs(_player.Rotation.Y - yaw) < 0.01f, $"{_player.Rotation.Y - yaw:0.00}");
        await Choose("look_up");
        Input.ActionRelease("look_up"); Input.ActionRelease("weapon_next");
        await Frames(3);
        Check("Up is empty hands", Weapons.Current == Weapon.None, $"{Weapons.Current}");
    }

    private async Task<float> Turned(int frames)
    {
        float from = _player.Rotation.Y;
        Input.ActionPress("look_right", 1f);
        await Frames(frames);
        Input.ActionRelease("look_right");
        return Mathf.Abs(Mathf.AngleDifference(from, _player.Rotation.Y));
    }

    private async Task Assist()
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.LeftStick, Pressed = true });
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.LeftStick, Pressed = false });
        await Stand(null, Open);
        Weapons.Draw(Weapon.Pistol);
        await Frames(10);
        float free = await Turned(5);
        Input.ActionPress("aim");
        await Frames(30);
        float sights = await Turned(5);
        Check("Looks at 60% down the sights", Mathf.Abs(sights / free - 0.6f) < 0.08f, $"{sights / free * 100f:0}%");

        var foe = Dummy(Open + new Vector3(0f, 0f, -10f));
        async Task OnThem()
        {
            Vector3 to = foe.Combatant.PointOn(BodyZone.Torso) - _player.Camera.Camera.GlobalPosition;
            for (int i = 0; i < 12; i++)
            {
                to = foe.Combatant.PointOn(BodyZone.Torso) - _player.Camera.Camera.GlobalPosition;
                Vector3 ahead = -_player.Camera.Camera.GlobalBasis.Z;
                _player.RotateY(Mathf.AngleDifference(Mathf.Atan2(-ahead.X, -ahead.Z), Mathf.Atan2(-to.X, -to.Z)));
                _player.Camera.AddPitch(Mathf.Asin(to.Normalized().Y) - Mathf.Asin(ahead.Y));
                await Frames(2);
            }
        }
        await OnThem();
        bool found = _player.Assisted == foe.Combatant;
        float on = await Turned(2);
        await OnThem();
        _player.AimAssist = false;
        await Frames(2);
        float off = await Turned(2);
        _player.AimAssist = true;
        Check("Slower again over someone", found && on < off * 0.75f && on > off * 0.4f, $"found {found}, {on / off * 100f:0}%");
        async Task<float> Follow()
        {
            await OnThem();
            float yaw = _player.Rotation.Y;
            for (int i = 0; i < 10; i++) { foe.GlobalPosition += Vector3.Right * 0.03f; await Frames(1); }
            foe.GlobalPosition = Open + new Vector3(0f, 0f, -10f);
            float by = Mathf.Abs(Mathf.AngleDifference(yaw, _player.Rotation.Y));
            await Frames(5);
            return by;
        }
        float follows = await Follow();
        _player.AimAssist = false;
        float still = await Follow();
        _player.AimAssist = true;
        Check("Follows a moving one a little, and never when off", follows > 0.002f && follows < 0.02f && still < 0.0005f, $"{follows:0.0000} and {still:0.0000} rad");
        await OnThem();
        var wall = Box(Open + new Vector3(0f, 1.5f, -6f), new Vector3(4f, 3f, 0.4f));
        await Frames(4);
        Check("Not through a wall", _player.Assisted == null, "");
        wall.QueueFree(); foe.QueueFree();
        Input.ActionRelease("aim");
        Weapons.Draw(Weapon.None);
        await Frames(3);
    }

    // The leap from one long wall to the other, at the agility its sign asks for
    private async Task WallRuns()
    {
        var station = TestStations.All.First(s => s.Title == "Wall-run and leap");
        _player.UseClass("None");
        string far = "";
        bool across = false;
        foreach (int wait in new[] { 8, 14, 20, 26 })
        {
            Motor.CancelAll();
            _player.GoTo(station.Position, station.Yaw, station.Rating);
            await Frames(10);
            int runs = 0;
            void Run() => runs++;
            Motor.WallRunStarted += Run;
            Input.ActionPress("forward"); Input.ActionPress("sprint");
            await Until(() => _player.GlobalPosition.Z < 19f, 120);
            await Tap("jump");
            await Until(() => Motor.IsWallRunning, 40);
            await Frames(wait);
            bool still = Motor.IsWallRunning;
            float x = _player.GlobalPosition.X;
            await Tap("jump");
            await Frames(40);
            Input.ActionRelease("forward"); Input.ActionRelease("sprint");
            Motor.WallRunStarted -= Run;
            float leapt = Mathf.Abs(_player.GlobalPosition.X - x);
            across |= still && leapt > 2f;
            far += $"{wait}: {(still ? "running" : "over")}, {runs} runs, {leapt:0.0} m; ";
        }
        Check($"The wall-run course still works at agility {station.Rating}", across, far);
    }

    private async Task Map()
    {
        var menu = _scene.GetNode<PauseMenu>("PauseMenu");
        menu.Open();
        await Frames(2);
        menu.Map.Pick(0);
        Vector3 from = TestStations.All[0].Position;
        bool moved = menu.Map.Step(Vector2.Left);
        var there = TestStations.All[menu.Map.Picked];
        Check("The map steps to a station on the left", moved && there.Position.X < from.X, there.Title);
        int spot = Array.FindIndex(TestStations.All, s => s.Position == Open with { Y = 0.1f });
        menu.Map.Pick(spot);
        menu.Map.Next();
        Check("Several on one spot come in turn", menu.Map.Picked != spot && TestStations.All[menu.Map.Picked].Position == TestStations.All[spot].Position, TestStations.All[menu.Map.Picked].Title);
        int pole = Array.FindIndex(TestStations.All, s => s.Title == "Pole");
        menu.Map.Pick(pole);
        menu.Map.Chosen(menu.Map.Picked);
        await Frames(3);
        Check("Picking one goes there", !menu.Visible && _player.GlobalPosition.DistanceTo(TestStations.All[pole].Position) < 1f, $"{_player.GlobalPosition}");
    }

    private async Task Lessons()
    {
        _player.FoesOn = false;
        var tutorial = new Tutorial { Player = _player };
        _scene.AddChild(tutorial);
        await Frames(10);
        async Task<bool> Next(int from) => await Until(() => tutorial.Step > from || !IsInstanceValid(tutorial), 150);
        string stuck = "";
        async Task Lesson(int n, Func<Task> act)
        {
            if (tutorial.Step != n) { stuck += $"at {tutorial.Step}, not {n}; "; return; }
            await Frames(20);
            if (tutorial.Text == "Good") stuck += $"{n} passes by itself; ";
            await act();
            if (!await Next(n)) stuck += $"{n}: {tutorial.Text}; ";
        }
        await Lesson(0, async () => { Input.ActionPress("forward"); await Frames(70); Input.ActionRelease("forward"); await Turned(60); });
        await Lesson(1, async () => { Motor.AutoVault = true; Input.ActionPress("forward"); await Frames(120); Input.ActionRelease("forward"); Motor.AutoVault = false; });
        await Lesson(2, async () => { await Tap("freerun", 5); await Tap("freerun", 5); });
        await Lesson(3, async () => { await Tap("jump", 60); });
        await Lesson(4, async () =>
        {
            Input.ActionPress("forward"); await Frames(20); await Tap("jump", 120); Input.ActionRelease("forward");
            _player.GlobalPosition = Open + Vector3.Back * 6f; await Frames(20);
            Input.ActionPress("forward"); Input.ActionPress("sprint"); await Frames(50); await Tap("slide", 20); Input.ActionRelease("forward"); Input.ActionRelease("sprint");
        });
        var foe = Dummy(Vector3.Zero);
        await Lesson(5, async () => { foe.GlobalPosition = _player.GlobalPosition - _player.GlobalBasis.Z * 3f; await Tap("shared_lock", 10); await Tap("jump", 5); });
        await Lesson(6, async () =>
        {
            await Tap("shared_lock", 10);
            await Tap(Classes.Kit.ActionOn(PadSlot.X), 60);
            await Tap("class_a", 60);
            foe.GlobalPosition = _player.GlobalPosition - _player.GlobalBasis.Z * 2.5f;
            Classes.StandDown();
            Input.ActionPress("forward"); Input.ActionPress("sprint"); await Frames(60); Input.ActionRelease("forward"); Input.ActionRelease("sprint");
        });
        await Lesson(7, async () => { Weapons.Draw(Weapon.Pistol); await Frames(20); await Tap("attack", 30); await Tap("reload", 10); });
        Check("Each lesson waits, and doing it brings the next", stuck == "", stuck == "" ? $"{tutorial.Count} lessons" : stuck);
        await Until(() => !IsInstanceValid(tutorial), 400);
        Check("And then it is gone", !IsInstanceValid(tutorial), "");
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
