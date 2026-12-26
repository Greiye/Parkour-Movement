using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Climbing a line and sliding down it, tying the Ranger's line by hand, feet against the wall while hanging, and leaning out over an edge to shoot.
// Run: godot --headless --fixed-fps 60 --path . res://tests/lines_test.tscn
public partial class LinesTest : Node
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
            await Climbing();
            await Tying();
            await Feet();
            await Leaning();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Climbing()
    {
        // 45 degrees, going up ahead
        Vector3 low = Open + new Vector3(0f, 1f, 0f), up = new Vector3(0f, 1f, -1f).Normalized();
        var line = new ZipLine { Position = low, End = up * 14f };
        _scene.AddChild(line);
        async Task<bool> Catch(float along)
        {
            await Stand(null, Open + new Vector3(0f, 0f, 3f), 40);
            await Stand(null, low + up * along + Vector3.Down * (Motor.HangReach + 0.1f), 1);
            Input.ActionPress("forward");
            bool on = await Until(() => Motor.IsOnZip, 20);
            Input.ActionRelease("forward");
            await Frames(10);
            return on;
        }
        bool caught = await Catch(3f);
        float at = Motor.LineDistance;
        await Frames(120);
        Check("Taking hold of a line never slides", caught && Motor.IsOnZip && !Motor.IsZipping && Mathf.Abs(Motor.LineDistance - at) < 0.001f, $"caught {caught}, moved {Motor.LineDistance - at:0.00} m");

        caught = await Catch(3f);
        at = Motor.LineDistance;
        Motor.RestoreStamina();
        Input.ActionPress("forward");
        int frames = 0;
        while (Motor.IsOnZip && Motor.LineDistance - at < 7.99f && Motor.Stamina > 0f && frames++ < 1500) await Frames(1);
        float far = Motor.LineDistance - at, left = Motor.Stamina;
        Check("8 m up at 45 degrees takes a normal character's whole stamina", caught && far > 7.9f && left < 0.05f, $"{far:0.0} m in {frames / 60f:0.0} s, {left * 100f:0}% left");
        while (Motor.Stamina > 0f && frames++ < 1600) await Frames(1);
        at = Motor.LineDistance;
        await Frames(30);
        Check("Out of breath they get no higher", Motor.LineDistance - at < 0.05f, $"{Motor.LineDistance - at:0.00} m");
        Input.ActionRelease("forward");

        await Catch(6f);
        at = _player.GlobalPosition.Y;
        await Tap("slide", 30);
        bool sliding = Motor.IsZipping && _player.GlobalPosition.Y < at - 0.5f;
        await Tap("slide", 3);
        Check("The slide button slides down, and lets go the second time", sliding && !Motor.IsOnZip, $"sliding {sliding}, on {Motor.IsOnZip}");
        await Until(() => _player.IsOnFloor(), 120);

        await Catch(4f);
        Input.ActionPress("backward");
        bool down = await Until(() => !Motor.IsOnZip, 400);
        Input.ActionRelease("backward");
        await Frames(20);
        Check("Climbs down until the feet are on the floor", down && _player.IsOnFloor() && !Motor.IsFallen, $"{_player.GlobalPosition - Open}");
        line.QueueFree();
        await Frames(2);
    }

    private async Task Tying()
    {
        var wall = Box(Open + new Vector3(0f, 3f, -8f), new Vector3(6f, 6f, 0.4f));
        await Stand("Ranger", Open);
        var kit = Classes.Kit.As<RangerKit>();
        async Task Shoot()
        {
            await Look(0.42f);
            await Tap("ranger_loose", 45);
        }
        ZipLine Tied() => _player.GetParent().GetChildren().OfType<ZipLine>().LastOrDefault(l => l.Paint.IsEqualApprox(new Color(0.55f, 0.75f, 0.4f)) && !l.IsQueuedForDeletion());
        await Tap("shared_lock", 5);
        for (int i = 0; i < 2; i++) await Tap("ranger_arrow", 20);
        int had = kit.Left(RangerKit.Arrow.Line);
        await Shoot();
        await Look(1.2f);
        Check("The near end stays in the hand", kit.Nocked == RangerKit.Arrow.Line && kit.HoldsLine && Tied() == null, $"{kit.Nocked}, holds {kit.HoldsLine}");

        string sky = kit.LineEnd.Why;
        await Look(-0.05f);
        string wide = kit.LineEnd.Why;
        await Tap("ranger_loose", 5);
        Check("Not to the air, nor to what is out of reach", sky == "Nothing there to tie it to" && wide == "Out of reach" && Tied() == null && kit.HoldsLine, $"{sky}; {wide}");

        var foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + new Vector3(0.4f, 0f, -1.3f), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(foe);
        await Frames(10);
        string body = "";
        for (float pitch = 0f; pitch > -0.8f && body != "That wouldn't hold"; pitch -= 0.1f) { await Look(pitch); body = kit.LineEnd.Why; }
        await Tap("ranger_loose", 5);
        Check("Nor to somebody", body == "That wouldn't hold" && Tied() == null, body);
        foe.QueueFree();

        await Look(-0.95f);
        var (ring, why) = kit.LineEnd;
        await Tap("ranger_loose", 5);
        float off = Tied() is { } tied ? Mathf.Min(tied.High.DistanceTo(ring), tied.Low.DistanceTo(ring)) : 99f;
        Check("Tied just where the ring was", why == "" && off < 0.02f && !kit.HoldsLine, $"{why}, {off * 100f:0.0} cm off, {ring - Open}");
        Check("An arrow was spent on it", kit.Left(RangerKit.Arrow.Line) == had - 1, $"{had} to {kit.Left(RangerKit.Arrow.Line)}");

        await Shoot();
        bool held = kit.HoldsLine;
        await Tap("ranger_draw", 5);
        Check("Let go of, the arrow comes back", held && !kit.HoldsLine && kit.Left(RangerKit.Arrow.Line) == had - 1, $"held {held}, {kit.Left(RangerKit.Arrow.Line)}");
        await Frames(20);
        await Shoot();
        held = kit.HoldsLine;
        Self.Health -= 5f;
        await Frames(3);
        Check("Hurt, they drop it", held && !kit.HoldsLine, $"held {held}");
        wall.QueueFree();
        await Stand(null, Open);
    }

    private async Task Feet()
    {
        var legs = _player.Animator.Legs;
        async Task<bool> Hang()
        {
            await Stand(null, Open + new Vector3(0f, 0f, 0.6f));
            Input.ActionPress("forward");
            await Tap("jump");
            bool on = await Until(() => Motor.IsHanging, 70);
            Input.ActionRelease("forward");
            return on;
        }
        float Off(int side, float wall) => Mathf.Abs(legs.Ball(side).Z - wall);
        var wall = Box(Open + new Vector3(0f, 1.3f, -1.5f), new Vector3(6f, 2.7f, 1f));
        bool hung = await Hang();
        await Frames(120);
        float left = Off(0, wall.Position.Z + 0.5f), right = Off(1, wall.Position.Z + 0.5f), hips = legs.OnWall;
        Check("Both feet are on the wall", hung && Motor.IsHanging && hips > 0.99f && left < 0.03f && right < 0.03f, $"hung {hung}, {hips:0.0}, {left * 100f:0.0} and {right * 100f:0.0} cm off");
        Vector3 before = legs.Ball(0);
        int apart = 0, both = 0;
        Input.ActionPress("right");
        for (int i = 0; i < 90; i++)
        {
            await Frames(1);
            bool l = Off(0, wall.Position.Z + 0.5f) > 0.03f, r = Off(1, wall.Position.Z + 0.5f) > 0.03f;
            if (l || r) apart++;
            if (l && r) both++;
        }
        Input.ActionRelease("right");
        await Frames(40);
        Check("They step along it in turn", legs.Ball(0).DistanceTo(before) > 0.4f && apart > 10 && both < 6, $"{legs.Ball(0).DistanceTo(before):0.0} m, {apart} frames with one off, {both} with both");
        wall.QueueFree();
        await Frames(2);

        var slab = Box(Open + new Vector3(0f, 2.5f, -1.5f), new Vector3(6f, 0.3f, 1f));
        hung = await Hang();
        await Frames(120);
        Check("Nothing below the ledge: they hang loose", hung && Motor.IsHanging && legs.OnWall < 0.01f, $"hung {hung}, {legs.OnWall:0.0}");
        slab.QueueFree();
        await Stand(null, Open);
    }

    private async Task Leaning()
    {
        var roof = Box(Open + new Vector3(0f, 1.6f, 2f), new Vector3(4f, 3.3f, 4f));     // its edge is at z 0
        Vector3 top = Open + new Vector3(0f, 3.25f, 0.4f);
        var weapons = _player.Weapons;
        weapons.Restock();
        Vector3 end = default;
        void See(Vector3 from, Vector3 to) => end = to;
        weapons.Shot += See;
        await Stand(null, top);
        weapons.Draw(Weapon.Pistol);
        await Frames(40);
        Input.ActionPress("aim");
        await Look(-Mathf.DegToRad(70f));
        await Frames(40);
        float lean = Classes.LeaningOut;
        await Tap("attack", 5);
        Check("Shoots the ground at the foot of the wall", lean > 0.99f && end.Y < Open.Y + 0.05f && end.Z < Open.Z, $"lean {lean:0.0}, hit {end - Open}");
        Check("Without falling off", _player.GlobalPosition.DistanceTo(top) < 0.15f, $"{_player.GlobalPosition - top}");
        await Look(-0.3f);
        await Frames(20);
        Check("Looking up again stands up again", Classes.LeaningOut < 0.01f, $"{Classes.LeaningOut:0.0}");
        await Stand(null, top + new Vector3(0f, 0f, 1.5f));
        await Look(-Mathf.DegToRad(70f));
        await Frames(30);
        Check("Not away from the edge", Classes.LeaningOut < 0.01f, $"{Classes.LeaningOut:0.0}");
        Input.ActionRelease("aim");
        weapons.Shot -= See;
        roof.QueueFree();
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
