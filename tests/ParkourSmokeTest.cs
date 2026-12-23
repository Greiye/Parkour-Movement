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
        _player.Motor.ClumsyMovement = false; // random stumbles are tested on their own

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
        Check("Slide under bar at agility 7", await Slide(7, 6f) < 2f, "passes the 1.1 m gap");
        Check("No slide at agility 6", await Slide(6, 6f) > 4f, "blocked by the bar");
        Check("Slide through 6 m tunnel", await Slide(8, -3f) < -11.5f, "stays low until clear");
        Check("Stands up after sliding", !_player.Motor.IsSliding && ((CapsuleShape3D)_player.Motor.Collider.Shape).Height > 1.7f, "full height collider");
        var (dist11, runs11) = await WallRun(11, false);
        var (dist20, runs20) = await WallRun(20, false);
        var (_, runs10) = await WallRun(10, false);
        var (_, chain) = await WallRun(15, true);
        var (_, noChain) = await WallRun(11, true);
        Check("Wall run at agility 11", runs11 == 1 && dist11 > 4f, $"{dist11:0.0} m");
        Check("No wall run at agility 10", runs10 == 0, "falls past");
        Check("Longer wall run at agility 20", runs20 == 1 && dist20 > dist11 * 1.5f, $"{dist20:0.0} m");
        Check("Wall run chain at agility 15", chain == 2, $"{chain} runs");
        Check("No chain at agility 11", noChain == 1, $"{noChain} runs");
        await WallJumpRules();
        await RollRules();
        await Ledges();
        await Flips();
        await Magic();
        await Clumsy();
        await Stations();
        await Sprint();
        await Gamepad();
        await CameraViews();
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
        await Expect(() => Roll(10), "jump_air", "roll", "jog");
        await Expect(Sprint, "sprint");
        await Expect(() => RunSpeed(1), "jog");
        await Expect(() => Slide(8, 6f), "slide_start", "slide");
        await Expect(() => WallRun(15, true), "wall_run_right", "wall_run_left", "wall_kick");
        await Expect(Ledges, "ledge_hang", "ledge_jump", "ledge_climb");
        await Expect(Flips, "backflip", "aerial");
        await Expect(Clumsy, "drunk_walk", "fall_front", "fall_back", "get_up");
        GetTree().PhysicsFrame -= Watch;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Place(Vector3 pos, int rating, float yaw = 0f)
    {
        foreach (var a in new[] { "forward", "backward", "left", "right", "jump", "dash", "slide", "sprint", "flip" }) Input.ActionRelease(a);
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

    // Bar at z = 4 and tunnel at z = -5..-11, both with a 1.1 m gap. Returns the final z.
    private async Task<float> Slide(int rating, float slideAtZ)
    {
        await Place(new Vector3(-28f, 0.05f, slideAtZ + 4f), rating);
        Input.ActionPress("forward");
        for (int i = 0; i < 90 && _player.GlobalPosition.Z > slideAtZ; i++) await Frames(1);
        await Tap("slide");
        await Frames(110);
        Input.ActionRelease("forward");
        return _player.GlobalPosition.Z;
    }

    // Wall A: face x = 31.75, z 18..-2. Wall B: face x = 28.25, z -2..-22.
    // Returns distance covered on the wall and the number of wall-runs. chain: jump from A across to B.
    private async Task<(float, int)> WallRun(int rating, bool chain)
    {
        int runs = 0; float dist = 0f; bool jumped = false;
        Action onRun = () => runs++;
        _player.Motor.WallRunStarted += onRun;
        await Place(new Vector3(31.3f, 1.5f, chain ? 4f : 17f), rating);
        _player.Velocity = new Vector3(0f, 2f, -7f);
        Input.ActionPress("forward");
        float last = _player.GlobalPosition.Z;
        for (int i = 0; i < 150; i++)
        {
            await Frames(1);
            float z = _player.GlobalPosition.Z;
            if (_player.Motor.IsWallRunning) dist += last - z;
            last = z;
            if (chain && !jumped && _player.Motor.IsWallRunning && z < 0f) { jumped = true; await Tap("jump"); }
            if (_player.IsOnFloor()) break;
        }
        Input.ActionRelease("forward");
        _player.Motor.WallRunStarted -= onRun;
        return (dist, runs);
    }

    private float FlatSpeed() => new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();

    private async Task WallJumpRules()
    {
        int kicks = 0;
        Action onKick = () => kicks++;
        _player.Motor.WallKicked += onKick;

        // Looking straight at the wall (-X): thrown straight back, turned to face away, steering ignored
        await Place(new Vector3(10.65f, 4f, -10f), 10, Mathf.Pi / 2f);
        Input.ActionPress("forward");
        await Frames(10);
        await Tap("jump");
        Input.ActionRelease("forward");
        Input.ActionPress("left");
        bool held = true, locked = true;
        for (int i = 0; i < 18; i++)
        {
            await Frames(1);
            locked &= _player.Motor.IsWallJumping;
            held &= _player.Velocity.X > 4.9f && Mathf.Abs(_player.Velocity.Z) < 0.1f;
        }
        Input.ActionRelease("left");
        float facing = (-_player.GlobalBasis.Z).Dot(Vector3.Right);
        Check("Wall jump holds its direction", kicks == 1 && held && locked, $"velocity {_player.Velocity.X:0.0}, {_player.Velocity.Z:0.0}");
        Check("Wall jump turns the view away from the wall", facing > 0.97f, $"facing {facing:0.00}");
        await Frames(15);
        Check("Wall jump gives control back", !_player.Motor.IsWallJumping, "unlocked");

        // Looking along the wall: launched at the 50 degree limit
        await Place(new Vector3(10.65f, 4f, -7f), 10);
        Input.ActionPress("left");
        await Frames(10);
        await Tap("jump");
        Input.ActionRelease("left");
        await Frames(2);
        float angle = Mathf.RadToDeg(Mathf.Atan2(-_player.Velocity.Z, _player.Velocity.X));
        Check("Wall jump angle is limited", Mathf.Abs(angle - 50f) < 1f, $"{angle:0} degrees");

        // One flat wall, always steering back into it and mashing jump
        kicks = 0;
        await Place(new Vector3(31.3f, 5f, 10f), 18, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        for (int i = 0; i < 100 && !_player.IsOnFloor(); i++)
        {
            if (!_player.Motor.IsWallJumping) _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
            await Tap("jump");
            await Frames(1);
        }
        Check("One wall can't be kicked repeatedly", kicks == 1, $"{kicks} kicks");

        // Two facing walls, no steering at all beyond forward
        kicks = 0;
        await Place(new Vector3(10.65f, 4f, -10f), 18, Mathf.Pi / 2f);
        Input.ActionPress("forward");
        for (int i = 0; i < 100 && !_player.IsOnFloor(); i++) { await Tap("jump"); await Frames(1); }
        Input.ActionRelease("forward");
        Check("Facing walls can be kicked in turn", kicks == 3, $"{kicks} kicks");
        _player.Motor.WallKicked -= onKick;
    }

    private async Task RollRules()
    {
        // Straight drop, no input until the roll; then steer hard sideways
        await Place(new Vector3(25f, 6f, -25f), 10);
        for (int i = 0; i < 120 && !_player.Motor.IsRolling; i++) await Frames(1);
        Vector3 start = _player.GlobalPosition;
        Input.ActionPress("right");
        int frames = 0;
        while (_player.Motor.IsRolling && frames++ < 120) await Frames(1);
        Input.ActionRelease("right");
        Vector3 moved = _player.GlobalPosition - start;
        Check("Roll from a straight drop travels forward", moved.Z < -2f, $"{-moved.Z:0.0} m");
        Check("Roll ignores steering", Mathf.Abs(moved.X) < 0.2f, $"{moved.X:0.00} m sideways");
    }

    private async Task<bool> Grab(float x, int rating)
    {
        await Place(new Vector3(x, 0.05f, -22.6f), rating);
        await Frames(20);
        Input.ActionPress("forward");
        await Tap("jump");
        for (int i = 0; i < 70 && !_player.Motor.IsHanging; i++) await Frames(1);
        Input.ActionRelease("forward");
        await Frames(15);
        return _player.Motor.IsHanging;
    }

    private async Task Hold(string action, int frames) { Input.ActionPress(action); await Frames(frames); Input.ActionRelease(action); await Frames(1); }

    private async Task LedgeJump(string direction)
    {
        Input.ActionPress(direction);
        await Tap("jump");
        await Frames(1);
        Input.ActionRelease(direction);
        await Frames(45);
    }

    // Climbing wall at z = -23.75. Ledge tops: 1 at 3.0 m (x -5..-1), 2 at 3.0 m (x 0..3), 3 at 4.3 m (x 1..3),
    // 4 at 5.6 m and 5 at 7.0 m (x -1.5..2.5).
    private async Task Ledges()
    {
        var motor = _player.Motor;
        Check("No ledge grab at agility 4", !await Grab(-3f, 4), "falls");
        bool grabbed = await Grab(-3f, 5);
        Check("Ledge grab at agility 5", grabbed && Mathf.Abs(_player.GlobalPosition.Y - 1.1f) < 0.02f, $"feet at {_player.GlobalPosition.Y:0.00} m");
        await Frames(60);
        Check("Hangs without falling", motor.IsHanging && Mathf.Abs(_player.GlobalPosition.Y - 1.1f) < 0.02f, $"{_player.GlobalPosition.Y:0.00} m");

        var skeleton = (Skeleton3D)_player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        float WristError()
        {
            float worst = 0f;
            for (int i = 0; i < skeleton.GetBoneCount(); i++)
            {
                string name = skeleton.GetBoneName(i);
                if (!name.EndsWith("LeftHand") && !name.EndsWith("RightHand")) continue;
                Vector3 p = (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(i)).Origin;
                worst = Mathf.Max(worst, Mathf.Max(Mathf.Abs(p.Y - motor.LedgePoint.Y), Mathf.Abs(p.Z - motor.LedgePoint.Z)));
            }
            return worst;
        }
        float wrist = 0f;
        void Measure() => wrist = Mathf.Max(wrist, WristError());
        skeleton.SkeletonUpdated += Measure;
        await Frames(5);
        skeleton.SkeletonUpdated -= Measure;
        Check("Hands are on the ledge", wrist > 0f && wrist < 0.08f, $"wrists within {wrist * 100f:0} cm");

        float x = _player.GlobalPosition.X;
        await Hold("right", 60);
        float moved = _player.GlobalPosition.X - x;
        Check("Shimmy", moved > 0.6f && motor.IsHanging, $"{moved:0.0} m");
        await Hold("right", 240);
        Check("Shimmy stops at the ledge end", motor.IsHanging && _player.GlobalPosition.X > -1.4f && _player.GlobalPosition.X < -1.1f, $"x {_player.GlobalPosition.X:0.00}, ledge ends at -1.0");
        await LedgeJump("right");
        Check("No ledge jump at agility 5", _player.GlobalPosition.X < -1f && motor.IsHanging, "stays");
        await Tap("jump");
        await Frames(80);
        Check("Can't climb without room on top", motor.IsHanging, "wall above the ledge");
        await Tap("slide");
        await Frames(50);
        Check("Drops from the ledge", !motor.IsOnLedge && _player.IsOnFloor(), "on the floor");

        await Grab(-1.4f, 10);
        await Hold("right", 40);
        await LedgeJump("right");
        Check("Ledge jump sideways at agility 10", motor.IsHanging && _player.GlobalPosition.X > 0f, $"x {_player.GlobalPosition.X:0.0}");
        await Hold("right", 90);
        var tops = new System.Collections.Generic.List<string>();
        for (int i = 0; i < 3; i++) { await LedgeJump("forward"); tops.Add($"{motor.LedgePoint.Y:0.0}"); }
        Check("Ledge jumps up the wall", string.Join(" ", tops) == "4.3 5.6 7.0" && motor.IsHanging, string.Join(", ", tops));
        await Tap("jump");
        await Frames(90);
        Check("Climbs onto the top", !motor.IsOnLedge && _player.IsOnFloor() && _player.GlobalPosition.Y > 6.95f, $"feet at {_player.GlobalPosition.Y:0.00} m");

        await Grab(-3f, 8);
        float z = _player.GlobalPosition.Z;
        Input.ActionPress("backward");
        await Tap("jump");
        await Frames(1);
        Input.ActionRelease("backward");
        await Frames(20);
        Check("Jumps off, away from the wall", !motor.IsOnLedge && _player.GlobalPosition.Z > z + 1f, $"{_player.GlobalPosition.Z - z:0.0} m out");
        await Frames(40);
    }

    private async Task<(Vector3 moved, float peak, bool flipped)> DoFlip(int rating, string side)
    {
        await Place(new Vector3(19f, 0.1f, 4f), rating);
        await Frames(20);
        Vector3 start = _player.GlobalPosition;
        if (side != "") Input.ActionPress(side);
        await Tap("flip");
        await Frames(1);
        if (side != "") Input.ActionRelease(side);
        bool flipped = _player.Motor.IsFlipping;
        Input.ActionPress("forward"); // must not steer the flip
        float peak = 0f;
        for (int i = 0; i < 100 && _player.Motor.IsFlipping; i++) { await Frames(1); peak = Mathf.Max(peak, _player.GlobalPosition.Y); }
        Input.ActionRelease("forward");
        return (_player.GlobalPosition - start, peak, flipped);
    }

    private async Task Flips()
    {
        var (back, peak, _) = await DoFlip(13, "");
        Check("Backflip at agility 13", back.Z > 1.8f && Mathf.Abs(back.X) < 0.1f && peak > 1.2f, $"{back.Z:0.0} m back, {peak:0.0} m high");
        Check("No backflip at agility 12", !(await DoFlip(12, "")).flipped, "stays");
        var (right, _, _) = await DoFlip(14, "right");
        var (left, _, _) = await DoFlip(14, "left");
        Check("Side aerials at agility 14", right.X > 3f && left.X < -3f && Mathf.Abs(right.Z) < 0.3f, $"{right.X:0.0} m, {left.X:0.0} m");
        Check("No side aerial at agility 13", !(await DoFlip(13, "right")).flipped, "stays");
        await Frames(10);
        Check("Stands level after flips", Mathf.Abs(_player.Visual.Rotation.Z) < 0.05f, $"{_player.Visual.Rotation.Z:0.00} rad");
    }

    private async Task Magic()
    {
        var vfx = _player.GetNode<MagicVfx>("MagicVfx");
        int before = vfx.Bursts;
        async Task<int> Count(Func<Task> run) { before = vfx.Bursts; await run(); return vfx.Bursts - before; }

        bool trail = false;
        int dash = await Count(async () =>
        {
            await Place(new Vector3(20f, 5f, 20f), 12);
            await Tap("dash");
            for (int i = 0; i < 6; i++) { await Frames(1); trail |= vfx.IsTrailing; }
        });
        Check("Air dash shows magic", dash == 1 && trail, $"{dash} burst, trail {trail}");
        await Frames(60);
        Check("Magic fades", !vfx.IsTrailing, "trail off");
        int shortRun = await Count(() => WallRun(11, false)), longRun = await Count(() => WallRun(20, false));
        Check("Only long wall-runs are magic", shortRun == 0 && longRun == 1, $"{shortRun} at 11, {longRun} at 20");
        int kicks = await Count(async () =>
        {
            await Place(new Vector3(10.65f, 4f, -10f), 18, Mathf.Pi / 2f);
            Input.ActionPress("forward");
            for (int i = 0; i < 100 && !_player.IsOnFloor(); i++) { await Tap("jump"); await Frames(1); }
            Input.ActionRelease("forward");
        });
        Check("Only the third wall kick is magic", kicks == 1, $"{kicks} burst");
        int leaps = await Count(async () =>
        {
            await Place(new Vector3(-6.2f, 0.05f, -25.4f), 16, Mathf.Pi);
            await Frames(10);
            Input.ActionPress("forward");
            await Tap("jump");
            for (int i = 0; i < 70 && !_player.Motor.IsHanging; i++) await Frames(1);
            Input.ActionRelease("forward");
            await Frames(15);
            await Hold("left", 120);
            await LedgeJump("left");
        });
        Check("Long ledge jump is magic", leaps == 1 && _player.Motor.IsHanging && _player.GlobalPosition.X > -3.5f, $"{leaps} burst, x {_player.GlobalPosition.X:0.0}");
    }

    private async Task Clumsy()
    {
        var motor = _player.Motor;
        int stumbles = 0, falls = 0, weak = 0, slips = 0;
        Action onStumble = () => stumbles++, onWeak = () => weak++, onSlip = () => slips++;
        Action<bool> onFall = _ => falls++;
        motor.Stumbled += onStumble; motor.Fell += onFall; motor.JumpBotched += onWeak; motor.LedgeSlipped += onSlip;
        motor.ClumsyMovement = true;
        motor.Rng.Seed = 7;

        async Task Run(int rating, int seconds)
        {
            stumbles = falls = 0;
            for (int s = 0; s < seconds; s += 5)
            {
                await Place(new Vector3(-10f, 0.1f, 32f), rating, -Mathf.Pi / 2f);
                Input.ActionPress("forward");
                Input.ActionPress("sprint");
                await Frames(300);
            }
            Input.ActionRelease("forward");
            Input.ActionRelease("sprint");
        }
        await Run(1, 40);
        int s1 = stumbles, f1 = falls;
        await Run(5, 40);
        int s5 = stumbles, f5 = falls;
        await Run(8, 10);
        Check("Agility 1 stumbles and falls", s1 + f1 >= 5 && f1 >= 2, $"{s1} stumbles, {f1} falls in 40 s of sprinting");
        Check("Agility 5 is steadier", s5 + f5 < s1 + f1, $"{s5} stumbles, {f5} falls");
        Check("Agility 8 never stumbles", stumbles + falls == 0, "steady");

        await Place(new Vector3(20f, 0.1f, 20f), 1);
        motor.FallOver(true);
        await Frames(60);
        bool down = motor.IsFallen;
        await Frames(120);
        Check("Falls down, then gets up", down && !motor.IsFallen, "up again");

        falls = 0;
        await Place(new Vector3(-16f, 4.1f, -12.3f), 1, Mathf.Pi);
        Input.ActionPress("forward");
        await Frames(100);
        Input.ActionRelease("forward");
        Check("Agility 1 falls on a 4 m landing", falls >= 1, $"{falls} falls");
        await Frames(200);

        weak = 0;
        for (int i = 0; i < 300; i++) motor.JumpScale();
        Check("Some jumps are weak at agility 1", weak > 50 && weak < 130, $"{weak} of 300");

        falls = slips = 0;
        await Grab(-3f, 5);
        await Frames(260);
        Check("Agility 5 loses grip and falls", slips == 1 && falls == 1, $"{slips} slip, {falls} fall");
        await Frames(100);
        slips = 0;
        await Grab(-3f, 8);
        await Frames(400);
        Check("Agility 8 can hang on", slips == 0 && motor.IsHanging, "still hanging");

        motor.ClumsyMovement = false;
        motor.Stumbled -= onStumble; motor.Fell -= onFall; motor.JumpBotched -= onWeak; motor.LedgeSlipped -= onSlip;
    }

    private async Task Stations()
    {
        var stations = GetNode<TestStations>("ParkourTest/Stations");
        string bad = "";
        for (int i = 0; i < TestStations.All.Length; i++)
        {
            await Place(new Vector3(20f, 0.1f, 20f), 8);
            stations.Go(i);
            await Frames(20);
            var s = TestStations.All[i];
            if (!_player.IsOnFloor() || _player.GlobalPosition.DistanceTo(s.Position) > 0.15f || _player.Motor.Row.Rating != s.Rating) bad += $" {s.Title};";
        }
        Check("Every test station is usable", bad == "", bad == "" ? $"{TestStations.All.Length} stations" : "bad:" + bad);
        stations.Go(0);
    }

    private async Task Sprint()
    {
        await Place(new Vector3(-20f, 0.1f, 25f), 8);
        Input.ActionPress("forward");
        await Frames(50);
        float run = FlatSpeed();
        Input.ActionPress("sprint");
        await Frames(50);
        float sprint = FlatSpeed();
        Input.ActionRelease("sprint");
        Input.ActionRelease("forward");
        Check("Sprint is faster than running", sprint > run * 1.35f, $"{run:0.0} to {sprint:0.0} m/s");
    }

    private static void Stick(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });

    private async Task Button(JoyButton button)
    {
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true });
        await Frames(2);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false });
        await Frames(2);
    }

    // Real gamepad events through the project's input map
    private async Task Gamepad()
    {
        var animator = _player.GetNode<SoldierAnimator>("Animator");
        await Place(new Vector3(-20f, 0.1f, 28f), 8);
        await Frames(40);
        foreach (var (tilt, clip) in new[] { (0.4f, "slow_walk"), (0.65f, "walk"), (1f, "jog") })
        {
            Stick(JoyAxis.LeftY, -tilt);
            await Frames(50);
            Check($"Left stick {tilt * 100:0}%", animator.Current == clip, $"{animator.Current} at {FlatSpeed():0.0} m/s");
        }
        await Button(JoyButton.LeftStick);
        await Frames(40);
        Check("L3 sprints", animator.Current == "sprint", $"{animator.Current} at {FlatSpeed():0.0} m/s");
        Stick(JoyAxis.LeftY, 0f);
        await Frames(40);
        Check("Releasing the stick stops", FlatSpeed() < 0.1f && !_player.IsSprinting, $"{animator.Current}");

        float yaw = _player.Rotation.Y;
        Stick(JoyAxis.RightX, 1f);
        await Frames(20);
        Stick(JoyAxis.RightX, 0f);
        Check("Right stick turns the view", _player.Rotation.Y < yaw - 0.5f, $"{yaw - _player.Rotation.Y:0.0} rad right");

        await Button(JoyButton.A);
        Check("A jumps", !_player.IsOnFloor() && _player.Velocity.Y > 0f, $"{_player.Velocity.Y:0.0} m/s up");
    }

    private async Task CameraViews()
    {
        await Place(new Vector3(20f, 0.1f, 20f), 8);
        await Frames(60);
        var camera = _player.Camera;
        async Task<float> Distance()
        {
            await Frames(60);
            Vector3 head = _player.GlobalPosition + Vector3.Up * 1.65f;
            return camera.Camera.GlobalPosition.DistanceTo(head);
        }
        float third = await Distance();
        await Button(JoyButton.Y);
        float early = camera.Arm.SpringLength;
        float shoulder = await Distance();
        await Button(JoyButton.Y);
        float first = await Distance();
        await Button(JoyButton.Y);
        float back = await Distance();
        Check("Camera morphs between views", early > 1.7f && early < 4f, $"passing {early:0.0} m");
        Check("Camera views", third > 3.5f && shoulder > 1.2f && shoulder < 2f && first < 0.1f && back > 3.5f,
            $"{third:0.0} m, {shoulder:0.0} m, {first:0.00} m, {back:0.0} m");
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
