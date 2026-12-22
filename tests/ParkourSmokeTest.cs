using System;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Headless smoke test: drives the demo player through each maneuver at different ratings.
// Run: godot --headless --fixed-fps 60 --path . res://tests/smoke_test.tscn
public partial class ParkourSmokeTest : Node
{
    private DemoPlayer _player;
    private int _failures;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(2);

        var skeleton = (Skeleton3D)_player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        int head = -1;
        for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith("HeadTop_End")) head = i;
        float height = (skeleton.GlobalTransform * skeleton.GetBoneGlobalRest(head)).Origin.Y - _player.GlobalPosition.Y;
        Check("Soldier is human sized", height > 1.7f && height < 1.9f, $"{height:0.00} m");

        foreach (var (h, rating, expect) in new[] { (1.5f, 5, false), (2.0f, 8, true), (2.5f, 8, false), (2.5f, 20, true), (3.0f, 20, false) })
            Check($"Mantle {h} m at agility {rating}", await Mantle(h, rating) == expect, expect ? "should climb" : "should not climb");

        Check("Dash at agility 12", await Dash(12) > 12f, "fast burst");
        Check("No dash at agility 8", await Dash(8) < 9f, "no burst");
        Check("Wall kick at agility 10", await WallKick(10), "pushed off wall");
        Check("No wall kick at agility 8", !await WallKick(8), "stays on wall");
        Check("Roll at agility 10", await Roll(10), "rolled");
        Check("No roll at agility 8", !await Roll(8), "no roll");
        Check("Speed scales with agility", await RunSpeed(20) > await RunSpeed(1) * 1.5f, "20 much faster than 1");

        await CheckAnimations();

        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    // Clips seen by the animator while the maneuvers above run again.
    private async Task CheckAnimations()
    {
        var animator = _player.GetNode<SoldierAnimator>("Animator");
        var seen = new System.Collections.Generic.HashSet<string>();
        void Watch() => seen.Add(animator.Current);
        GetTree().PhysicsFrame += Watch;
        async Task Expect(Func<Task> run, params string[] clips)
        {
            seen.Clear();
            await run();
            foreach (var c in clips) Check($"Animation '{c}'", seen.Contains(c), "saw " + string.Join(", ", seen));
        }
        await Expect(() => Mantle(2.0f, 8), "jump_start", "mantle");
        await Expect(async () => { await Dash(12); await Frames(90); }, "dash", "idle");
        await Expect(async () => { await WallKick(10); await Frames(120); }, "wall_kick", "wall_kick_air", "land");
        await Expect(() => Roll(10), "jump_air", "roll", "sprint");
        await Expect(() => RunSpeed(1), "jog");
        GetTree().PhysicsFrame -= Watch;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Place(Vector3 pos, int rating, float yaw = 0f)
    {
        foreach (var a in new[] { "forward", "backward", "left", "right", "jump", "dash" }) Input.ActionRelease(a);
        _player.Motor.Agility.Rating = rating;
        _player.Rotation = new Vector3(0f, yaw, 0f);
        _player.GlobalPosition = pos;
        _player.Velocity = Vector3.Zero;
        _player.Motor.CancelAll();
        await Frames(1);
    }

    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }

    // Mantle boxes are 2.5 m wide at z = -8, heights 1.0/1.5/2.0/2.5/3.0 m at x = -8, -4, 0, 4, 8.
    // Standing jump into the box face while holding forward.
    private async Task<bool> Mantle(float h, int rating)
    {
        float x = -8f + Mathf.Round((h - 1.0f) / 0.5f) * 4f;
        await Place(new Vector3(x, 0.05f, -6.3f), rating);
        await Frames(5);
        Input.ActionPress("forward");
        await Tap("jump");
        float peak = 0f; bool mantled = false;
        for (int i = 0; i < 120; i++) { await Frames(1); peak = Mathf.Max(peak, _player.GlobalPosition.Y); mantled |= _player.Motor.IsMantling; }
        Input.ActionRelease("forward");
        return mantled && peak > h - 0.1f;  // climbed onto the top
    }

    private async Task<float> Dash(int rating)
    {
        await Place(new Vector3(20f, 0.1f, 20f), rating);
        await Frames(5);
        Input.ActionPress("dash");
        await Frames(2);
        Input.ActionRelease("dash");
        var v = _player.Velocity;
        return new Vector2(v.X, v.Z).Length();
    }

    // Kick walls: inner faces at x = 10.25 and 13.25, z from -15 to -5.
    private async Task<bool> WallKick(int rating)
    {
        await Place(new Vector3(10.65f, 4f, -10f), rating);
        Input.ActionPress("left");
        await Frames(10);
        Input.ActionPress("jump");
        await Frames(2);
        Input.ActionRelease("jump");
        Input.ActionRelease("left");
        return _player.Velocity.X > 2f && _player.Velocity.Y > 0f;
    }

    private async Task<bool> Roll(int rating)
    {
        bool rolled = false;
        Action onRoll = () => rolled = true;
        _player.Motor.Rolled += onRoll;
        await Place(new Vector3(25f, 6f, -25f), rating);
        Input.ActionPress("forward");
        await Frames(90);
        Input.ActionRelease("forward");
        _player.Motor.Rolled -= onRoll;
        return rolled;
    }

    private async Task<float> RunSpeed(int rating)
    {
        await Place(new Vector3(-25f, 0.1f, 25f), rating);
        Input.ActionPress("forward");
        await Frames(60);
        Input.ActionRelease("forward");
        var v = _player.Velocity;
        return new Vector2(v.X, v.Z).Length();
    }
}
