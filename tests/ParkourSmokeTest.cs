using System.Collections.Generic;
using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;
using ParkourWeapons;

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
        _player.UseFamiliarity = false; // tested on its own
        _player.Enemies = false;
        _player.Motor.FallDamage = false; // tested on its own
        Check("Magic is off by default", !_player.Motor.AllowMagic, "off");
        _player.Motor.AllowMagic = true; // most of these tests go up to the full table
        _player.Motor.ClumsyMovement = false; // random stumbles are tested on their own
        _player.Motor.AttemptBeyondSkill = _player.Motor.LimitedGrip = false; // likewise attempts and grip
        Check("Stamina is on by default", _player.Motor.UseStamina, "on");
        Cadence();
        Stats();
        _player.Motor.UseStamina = false; // has its own tests
        _player.Motor.FreerunToggle = false; // held in these tests; the toggle has its own

        var skeleton = (Skeleton3D)_player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        int head = -1;
        for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith("HeadTop_End")) head = i;
        float height = (skeleton.GlobalTransform * skeleton.GetBoneGlobalRest(head)).Origin.Y - _player.GlobalPosition.Y;
        Check("The player is human sized", height > 1.7f && height < 1.9f, $"{height:0.00} m");

        // "-- --part=N" runs one of six parts, so they can run at the same time
        int part = 0;
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--part=")) part = arg[7..].ToInt();
        bool Runs(int n) => part == 0 || part == n;

        if (Runs(1))
        {
            foreach (var (h, rating, expect) in new[] { (1.5f, 5, false), (2.0f, 8, true), (2.5f, 8, false), (2.5f, 20, true), (3.0f, 20, false) })
                Check($"Mantle {h} m at agility {rating}", await Mantle(h, rating) == expect, expect ? "should climb" : "should not climb");

            Check("Dash at agility 12", await Dash(12) > 7f, "fast burst");
            Check("No dash at agility 8", await Dash(8) < 2f, "no burst");
            Check("Wall kick at agility 10", await WallKick(10), "pushed off wall");
            Check("No wall kick at agility 8", !await WallKick(8), "stays on wall");
            Check("Roll at agility 10", await Roll(10), "rolled");
            Check("No roll at agility 8", !await Roll(8), "no roll");
            Check("Slide under bar at agility 7", await Slide(7, 6f) < 2f, "passes the 1.1 m gap");
            bool slid = false;
            Action onSlide = () => slid = true;
            _player.Motor.SlideStarted += onSlide;
            await Slide(6, 6f);
            _player.Motor.SlideStarted -= onSlide;
            Check("No slide at agility 6", !slid && _player.Motor.IsCrouching, "crouches instead");
            Check("Slide through 6 m tunnel", await Slide(8, -3f, 170) < -11.5f, "stays low until clear");
            Check("Ends a slide lying on the back", !_player.Motor.IsSliding && _player.Motor.IsProne && _player.Motor.IsSupine, "prone");
            await Tap("jump");
            await Frames(75);
            Check("Stands up after sliding", !_player.Motor.IsCrouching && !_player.Motor.IsRising && ((CapsuleShape3D)_player.Motor.Collider.Shape).Height > 1.7f, "full height collider");
            var (dist11, runs11) = await WallRun(11, false);
            var (dist20, runs20) = await WallRun(20, false);
            var (_, runs10) = await WallRun(10, false);
            var (_, chain) = await WallRun(15, true);
            var (_, noChain) = await WallRun(11, true);
            Check("Wall run at agility 11", runs11 == 1 && dist11 > 3f, $"{dist11:0.0} m");
            Check("No wall run at agility 10", runs10 == 0, "falls past");
            Check("Longer wall run at agility 20", runs20 == 1 && dist20 > dist11 * 1.5f, $"{dist20:0.0} m");
            Check("Wall run chain at agility 15", chain == 2, $"{chain} runs");
            Check("No chain at agility 11", noChain == 1, $"{noChain} runs");
            await WallJumpRules();
            await RollRules();
            await Ledges();
            await MoveHints();
            await PlantedFeet();
            NewPoses();
        }
        if (Runs(2))
        {
            await Flips();
            await WallFlips();
            await FlipChain();
            await Vaults();
            await Freerun();
            await WallSpinAndClimb();
            await ClimbTiming();
            await WallStops();
            await Skids();
            await TurnsInPlace();
        }
        if (Runs(6))
        {
            await Forgiveness();
            await StartsAndLandings();
            await FeetFit();
            await SteadyAim();
            await StaminaTires();
            await LooksAround();
            await SoundsAndImpacts();
            await ClimbingOnlyExample();
        }
        if (Runs(3))
        {
            await Precision();
            await Balance();
            await Crouch();
            await Prone();
            await Swing();
            await Pole();
            await MomentumRules();
            await Ragdoll();
            await Magic();
            await NoMagic();
            await Clumsy();
            await Stations();
            await Sprint();
            await Gamepad();
            await CameraViews();
            await Pause();
            Check("Speed scales with agility", await RunSpeed(20) > await RunSpeed(1) * 1.5f, "20 much faster than 1");
            float top = 0f, before = 0f;
            bool rises = true;
            for (int i = AgilityTable.Min; i <= AgilityTable.Max; i++) { top = 5.5f * AgilityTable.Get(i).MoveSpeed * AgilityTable.Get(i).SprintSpeed; rises &= top > before; before = top; }
            Check("Sprint rises with agility to a human speed", rises && top is > 9f and < 10f, $"{top:0.0} m/s at 20");
        }
        if (Runs(5))
        {
            await AutoVault();
            await Pistol();
            await Knife();
            await Slow();
            await Attempts();
            await GripRules();
            await StepUps();
            await RoundAndSloped();
            await FallRolls();
            await Lunges();
            await LedgeShooting();
            await MovingTargets();
            await Smoothing();
        }
        if (Runs(6))
        {
            await Leaps();
            await Lines();
            await CornersAndGaps();
            await VaultKinds();
            await DropToHang();
            await Flow();
            await Layers();
            await Shuffled();
        }
        if (Runs(4)) await CheckAnimations();

        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // The agility speed curve is nonlinear: slow low-to-mid range (Soul Reaver cadence at 8),
    // very fast top end kept. These anchors lock the shape; speed is a playstyle, not a mandate,
    // so rating 8 is the viable baseline and 17-20 is expression, not a requirement.
    private void Cadence()
    {
        var motor = _player.Motor;
        int rating = motor.Agility.Rating;
        bool Near(float a, float b) => Mathf.Abs(a - b) < 0.005f;
        bool Anchor(int r, float maneuver, float move) =>
            Near(AgilityTable.Get(r).ManeuverTime, maneuver) && Near(AgilityTable.Get(r).MoveSpeed, move);
        Check("Agility curve anchors: slow mid, fast top",
            Anchor(1, 1.45f, 0.72f) && Anchor(8, 1.18f, 0.92f) && Anchor(12, 0.95f, 1.05f) && Anchor(20, 0.52f, 1.36f),
            $"maneuver x{AgilityTable.Get(1).ManeuverTime:0.00}/{AgilityTable.Get(8).ManeuverTime:0.00}/{AgilityTable.Get(12).ManeuverTime:0.00}/{AgilityTable.Get(20).ManeuverTime:0.00} at 1/8/12/20");
        motor.Agility.Rating = 8;
        Check("Rating 8 is Soul Reaver cadence",
            Near(motor.ScaleDuration(motor.MantleBaseDuration), 0.767f)
            && Near(motor.ScaleDuration(motor.RollBaseDuration), 0.708f)
            && Near(motor.ScaleDuration(motor.LedgeClimbBaseDuration), 1.298f)
            && Near(motor.ScaleGroundSpeed(5.5f), 5.06f),
            $"mantle {motor.ScaleDuration(motor.MantleBaseDuration):0.000} s, roll {motor.ScaleDuration(motor.RollBaseDuration):0.000} s, ledge climb {motor.ScaleDuration(motor.LedgeClimbBaseDuration):0.000} s, run {motor.ScaleGroundSpeed(5.5f):0.00} m/s");
        motor.Agility.Rating = 20;
        Check("Rating 20 stays very fast",
            Near(motor.ScaleDuration(motor.MantleBaseDuration), 0.338f) && Near(motor.ScaleGroundSpeed(5.5f), 7.48f),
            $"mantle {motor.ScaleDuration(motor.MantleBaseDuration):0.000} s, run {motor.ScaleGroundSpeed(5.5f):0.00} m/s");
        Check("Timing dials default to the shipped curve", motor.CadenceScale == 1f && motor.PaceScale == 1f,
            $"{motor.CadenceScale:0.00} / {motor.PaceScale:0.00}");
        motor.Agility.Rating = rating;
    }

    // Seven stats: six on CharacterStats plus the motor's Agility. Intellect and Willpower are
    // derived scales only; 8 is normal (x1), endpoints locked so the ranges cannot drift silently.
    private void Stats()
    {
        var stats = new ParkourClasses.CharacterStats();
        bool Near(float a, float b) => Mathf.Abs(a - b) < 0.005f;
        Check("Intellect and Willpower are normal at 8",
            stats.Intellect == 8 && stats.Willpower == 8
            && Near(stats.Research, 1f) && Near(stats.MapMemory, 1f)
            && Near(stats.ManaBurnTolerance, 1f) && Near(stats.HoldEscape, 1f),
            $"research x{stats.Research:0.00}, map memory x{stats.MapMemory:0.00}, mana burn x{stats.ManaBurnTolerance:0.00}");
        stats[ParkourClasses.Stat.Intellect] = 1;
        stats[ParkourClasses.Stat.Willpower] = 20;
        Check("Intellect and Willpower endpoints, through the indexer",
            stats.Intellect == 1 && stats.Willpower == 20
            && Near(stats.Research, 0.6f) && Near(stats.Appraisal, 0.7f) && Near(stats.MapMemory, 0.5f) && Near(stats.CraftQuality, 0.7f)
            && Near(stats.ManaBurnTolerance, 1.8f) && Near(stats.FearResist, 1.8f) && Near(stats.HoldEscape, 1.6f) && Near(stats.PainFunction, 1.5f),
            $"at 1: research x{stats.Research:0.00}; at 20: mana burn x{stats.ManaBurnTolerance:0.00}, hold escape x{stats.HoldEscape:0.00}");
        stats.Intellect = 20;
        stats.Willpower = 1;
        Check("Intellect and Willpower other endpoints",
            Near(stats.Research, 1.8f) && Near(stats.MapMemory, 2f)
            && Near(stats.ManaBurnTolerance, 0.6f) && Near(stats.HoldEscape, 0.7f),
            $"at 20: research x{stats.Research:0.00}, map memory x{stats.MapMemory:0.00}; at 1: mana burn x{stats.ManaBurnTolerance:0.00}");
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    // Runs with the given buttons held until x is passed
    private async Task RunTo(float x, params string[] held)
    {
        foreach (var a in held) Input.ActionPress(a);
        for (int i = 0; i < 300 && _player.GlobalPosition.X < x; i++) await Frames(1);
    }

    private async Task<bool> Until(Func<bool> done, int frames)
    {
        for (int i = 0; i < frames && !done(); i++) await Frames(1);
        return done();
    }

    private const float ToEast = -Mathf.Pi / 2f;

    private async Task Leaps()
    {
        var motor = _player.Motor;
        async Task<(bool leapt, bool caught)> Cat(int rating)
        {
            await Place(new Vector3(44f, 2.05f, -34f), rating, ToEast);
            await RunTo(52.3f, "forward", "sprint");
            await Tap("jump");
            bool leapt = await Until(() => motor.IsCatLeaping, 3), caught = await Until(() => motor.IsOnLedge, 90);
            Input.ActionRelease("forward"); Input.ActionRelease("sprint");
            return (leapt, caught);
        }
        var good = await Cat(12);
        await Frames(20);
        float edge = motor.LedgePoint.Y;
        await Tap("jump");
        await Frames(100);
        Check("Cat leap catches the far edge and climbs up", good == (true, true) && Mathf.Abs(edge - 3.2f) < 0.05f && _player.GlobalPosition.Y > 3.1f, $"edge {edge:0.0} m, up at {_player.GlobalPosition.Y:0.0} m");
        Check("No cat leap at agility 9", !(await Cat(9)).leapt, "ordinary jump");

        async Task<(bool stepped, bool caught)> Tic(int rating)
        {
            bool pushed = false;
            Action onTic = () => pushed = true;
            motor.TicTacked += onTic;
            await Place(new Vector3(45f, 0.05f, -26f), rating, ToEast);
            await RunTo(50.7f, "forward");
            await Tap("jump");
            await Until(() => motor.IsOnLedge, 90);
            motor.TicTacked -= onTic;
            Input.ActionRelease("forward");
            return (pushed, motor.IsOnLedge);
        }
        var tic = await Tic(11);
        Check("Tic-tac off the wall onto the high ledge", tic == (true, true) && Mathf.Abs(motor.LedgePoint.Y - 3.4f) < 0.05f && motor.LedgePoint.Z < -29f, $"{tic}, edge at {motor.LedgePoint}");
        Check("No tic-tac at agility 9", (await Tic(9)) == (false, false), "stays down");
    }

    private async Task Lines()
    {
        var motor = _player.Motor;
        async Task<bool> Zip()
        {
            await Place(new Vector3(43f, 4.05f, -18f), 8, ToEast);
            await RunTo(45f, "forward");
            await Tap("jump");
            bool on = await Until(() => motor.IsOnZip, 40);
            Input.ActionRelease("forward");
            await Frames(15);
            await Tap("slide");
            return on;
        }
        bool caught = await Zip();
        float off = 0f, top = 0f;
        while (motor.IsOnZip && _player.GlobalPosition.X < 70f)
        {
            Vector3 cable = new Vector3(45f, 6.25f, -18f), hands = _player.GlobalPosition + Vector3.Up * motor.HangReach;
            Vector3 way = new Vector3(17f, -3.75f, 0f).Normalized(), away = hands - cable;
            if (motor.LineDistance > 3f) off = Mathf.Max(off, (away - way * away.Dot(way)).Length());
            top = Mathf.Max(top, motor.ZipSpeed);
            await Frames(1);
        }
        await Frames(40);
        Check("Zip line carries you to its end", caught && _player.GlobalPosition.X > 60f && off < 0.03f && top is > 4f and < 11.1f && _player.IsOnFloor() && !motor.IsFallen, $"to x {_player.GlobalPosition.X:0}, {top:0.0} m/s, {off * 100f:0} cm off the cable");
        await Zip();
        await Frames(40);
        await Tap("slide");
        await Frames(2);
        Check("Slide lets go of the zip line", !motor.IsOnZip && _player.GlobalPosition.X < 60f, $"x {_player.GlobalPosition.X:0}");

        await Place(new Vector3(48f, 0.05f, -10f), 10, ToEast);
        Input.ActionPress("forward");
        await Frames(4);
        await Tap("jump");
        bool hung = await Until(() => motor.IsOnPipe, 50);
        float from = _player.GlobalPosition.X;
        await Frames(90);
        float moved = _player.GlobalPosition.X - from;
        Input.ActionRelease("forward");
        await Frames(5);
        Check("Hangs from a pipe and goes along it", hung && motor.IsOnPipe && moved is > 1f and < 3f, $"{moved:0.0} m in 1.5 s");
        await Tap("jump");
        await Until(() => !motor.IsOnPipe, 90);
        await Frames(20);
        bool up = motor.IsBalancing && Mathf.Abs(_player.GlobalPosition.Y - 2.6f) < 0.06f;
        Check("Climbs on top of the pipe and balances", up, $"feet at {_player.GlobalPosition.Y:0.00} m");
        Input.ActionPress("forward");
        await Frames(30);
        Input.ActionRelease("forward");
        await Frames(10);
        await Tap("slide");
        await Frames(40);
        bool under = motor.IsOnPipe && _player.GlobalPosition.Y < 0.8f;
        await Tap("slide");
        await Frames(40);
        Check("Swings under it again, then drops", up && under && !motor.IsOnPipe && _player.IsOnFloor(), "under, then down");
        await Place(new Vector3(1.6f, 1.05f, -34f), 12, ToEast);
        Input.ActionPress("forward");
        await Tap("jump");
        Check("A bar taken across is still swung on", await Until(() => motor.IsOnBar, 60) && !motor.IsOnPipe, "bar");
        Input.ActionRelease("forward");
    }

    private async Task CornersAndGaps()
    {
        var motor = _player.Motor;
        async Task<(bool swung, float x, float z, float speed)> Corner(int rating, bool pressed = false)
        {
            bool swung = false;
            Action onSwing = () => swung = true;
            motor.CornerSwung += onSwing;
            await Place(new Vector3(pressed ? 49f : 47f, 0.05f, -3f), rating, ToEast);
            if (pressed) Input.ActionPress("right");
            await RunTo(55f, "forward");
            float before = FlatSpeed();
            Input.ActionPress("right");
            await Tap("jump");
            await Frames(2);
            Input.ActionRelease("right");
            await Until(() => swung && !motor.IsCornerSwinging, 60);
            float speed = FlatSpeed() / before;
            await Frames(15);
            Input.ActionRelease("forward");
            motor.CornerSwung -= onSwing;
            return (swung, _player.GlobalPosition.X, _player.GlobalPosition.Z, speed);
        }
        var (went, x, z, kept) = await Corner(12);
        float facing = Mathf.Abs(Mathf.AngleDifference(_player.Rotation.Y, Mathf.Pi));
        Check("Corner swing goes round without slowing", went && x is > 56f and < 57.2f && z > -1.5f && kept > 0.9f && facing < 0.1f, $"to {x:0.0}, {z:0.0}, {kept * 100f:0}% speed, {Mathf.RadToDeg(facing):0} degrees off");
        Check("Also while pressed against the wall", (await Corner(12, true)).swung, "swung");
        Check("No corner swing at agility 10", !(await Corner(10)).swung, "plain jump");

        await Place(new Vector3(47f, 0.05f, 8.1f), 8, ToEast);
        Input.ActionPress("forward");
        bool squeezed = await Until(() => motor.IsSqueezing, 120);
        await Until(() => _player.GlobalPosition.X > 53.5f, 400);
        Input.ActionRelease("forward");
        Check("Squeezes through a 0.5 m gap", squeezed && !motor.IsSqueezing && _player.GlobalPosition.X > 53.4f && ((CapsuleShape3D)motor.Collider.Shape).Radius > 0.3f, $"out at {_player.GlobalPosition.X:0.0}");
        await Place(new Vector3(47f, 0.05f, 8.1f), 8, ToEast);
        Input.ActionPress("forward");
        await Until(() => _player.GlobalPosition.X > 50f, 300);
        Input.ActionRelease("forward");
        Input.ActionPress("backward");
        await Until(() => _player.GlobalPosition.X < 48f, 300);
        Input.ActionRelease("backward");
        Check("Backs out of the gap", !motor.IsSqueezing && _player.GlobalPosition.X < 48.1f, $"{_player.GlobalPosition.X:0.0}");
    }

    private async Task VaultKinds()
    {
        var motor = _player.Motor;
        async Task<(VaultKind? kind, bool over)> Try(Vector3 from, float yaw, int rating, float past, params string[] held)
        {
            VaultKind? kind = null;
            Action onVault = () => kind = motor.Vault;
            motor.VaultStarted += onVault;
            await Place(from, rating, yaw);
            foreach (var a in held) Input.ActionPress(a);
            for (int i = 0; i < 200 && kind == null; i++) { if (i > 6 && _player.GlobalPosition.X > past - (held.Contains("walk") ? 0.95f : 1.3f)) await Tap("jump"); await Frames(1); }
            await Until(() => !motor.IsVaulting, 90);
            foreach (var a in held) Input.ActionRelease(a);
            motor.VaultStarted -= onVault;
            return (kind, _player.GlobalPosition.X > past);
        }
        var walk = await Try(new Vector3(-22f, 0.05f, 26f), ToEast, 8, -19f, "forward", "walk");
        var run = await Try(new Vector3(-23f, 0.05f, 26f), ToEast, 8, -19f, "forward");
        var fast = await Try(new Vector3(-12.5f, 0.05f, 26f), ToEast, 14, -7f, "forward", "sprint");
        var slant = await Try(new Vector3(-22.5f, 0.05f, 28f), ToEast - 0.6f + 1.2f * 1f, 12, -19f, "forward");
        var spin = await Try(new Vector3(-22.5f, 0.05f, 28f), ToEast - 0.6f + 1.2f * 1f, 14, -19f, "forward", "freerun");
        Check("Vault style follows speed and angle", walk == (VaultKind.Step, true) && run == (VaultKind.Speed, true) && fast == (VaultKind.Kong, true) && slant == (VaultKind.Lazy, true) && spin == (VaultKind.Spin, true),
            $"walking {walk}, running {run}, sprinting {fast}, slanted {slant}, free-running {spin}");
        var window = await Try(new Vector3(45f, 0.05f, 14f), ToEast, 10, 50f, "forward");
        Check("Dives through a window", window == (VaultKind.Kong, true), $"{window}");
    }

    private async Task DropToHang()
    {
        var motor = _player.Motor;
        await Place(new Vector3(-15.4f, 4.05f, -14f), 10, ToEast);
        Input.ActionPress("forward");
        await Frames(12);
        await Tap("slide");
        bool lowering = await Until(() => motor.IsLowering, 3);
        Input.ActionRelease("forward");
        bool hung = await Until(() => motor.IsHanging, 120);
        Check("Climbs down over an edge to hang", lowering && hung && Mathf.Abs(motor.LedgePoint.Y - 4f) < 0.05f && _player.GlobalPosition.Y < 2.3f, $"{lowering}, {hung}, feet at {_player.GlobalPosition.Y:0.0} m");
        await Place(new Vector3(-17f, 4.05f, -14f), 10, ToEast);
        Input.ActionPress("forward");
        await Frames(3);
        await Tap("slide");
        Input.ActionRelease("forward");
        await Frames(3);
        Check("Away from an edge it crouches", !motor.IsOnLedge && motor.IsCrouching, "crouch");
    }

    private async Task Flow()
    {
        var motor = _player.Motor;
        await Place(new Vector3(35f, 0.05f, 20f), 12, ToEast);
        Input.ActionPress("forward");
        Input.ActionPress("sprint");
        await Frames(40);
        float sprint = FlatSpeed();
        var slides = new System.Collections.Generic.List<float>();
        Action onSlide = () => slides.Add(0f);
        motor.SlideStarted += onSlide;
        await Tap("slide");
        for (int hop = 0; hop < 3; hop++)
        {
            await Frames(4);
            slides[^1] = FlatSpeed();
            await Tap("jump");
            await Until(() => !_player.IsOnFloor(), 5);
            await Until(() => _player.Velocity.Y < 0f && _player.GlobalPosition.Y < 0.4f, 90);
            await Tap("slide");
            await Until(() => motor.IsSliding, 15);
        }
        await Frames(4);
        slides[^1] = FlatSpeed();
        motor.SlideStarted -= onSlide;
        Input.ActionRelease("forward"); Input.ActionRelease("sprint");
        bool faster = slides.Count == 4;
        for (int i = 1; i < slides.Count; i++) faster &= slides[i] > slides[i - 1];
        Check("Slide-hops build speed, up to a limit", faster && slides[^1] > sprint && slides[^1] <= motor.SlideHopMaxSpeed + 0.1f, $"sprint {sprint:0.0}, slides {string.Join(", ", slides.Select(v => v.ToString("0.0")))} m/s");
        await Place(new Vector3(20f, 0.05f, 20f), 12);
        await Frames(30);
        Input.ActionPress("forward");
        await Frames(60);
        float run = FlatSpeed();
        Input.ActionRelease("forward");
        Check("Speed is ordinary again afterwards", Mathf.Abs(run - 5.5f * motor.Row.MoveSpeed) < 0.6f, $"{run:0.0} m/s");
    }

    // Climbing only, as a more traditional game would use it
    private async Task Layers()
    {
        var motor = _player.Motor;
        motor.Moves = MoveSet.Climbing;
        motor.AttemptBeyondSkill = true;
        var seen = new System.Collections.Generic.HashSet<string>();
        void Watch()
        {
            if (motor.IsVaulting) seen.Add("vault");
            if (motor.IsSliding) seen.Add("slide");
            if (motor.IsDashing || motor.IsLunging) seen.Add("dash");
            if (motor.IsFlipping || motor.IsFreerunning) seen.Add("flip");
            if (motor.IsWallRunning || motor.IsWallJumping || motor.IsWallClimbing || motor.IsTicTac) seen.Add("wall move");
            if (motor.IsCatLeaping || motor.IsPrecisionJumping || motor.IsCornerSwinging || motor.IsSqueezing) seen.Add("leap");
            if (motor.IsRolling) seen.Add("roll");
            if (motor.IsRagdolling || motor.IsFallen || motor.IsStumbling) seen.Add("fall");
        }
        GetTree().PhysicsFrame += Watch;
        await Place(new Vector3(20f, 0.05f, 26f), 14);
        await Frames(5);
        Input.ActionPress("freerun");
        Input.ActionPress("forward");
        await Frames(20);
        foreach (var a in new[] { "dash", "flip", "jump", "slide" }) { await Tap(a); await Frames(25); }
        Input.ActionRelease("freerun");
        await Vault(14, -19f);
        await WallRun(15, true);
        await WallKick(14);
        await Roll(14);
        await Place(new Vector3(45f, 0.05f, -26f), 14, ToEast);
        await RunTo(50.7f, "forward");
        await Tap("jump");
        await Frames(30);
        await Place(new Vector3(47f, 0.05f, 8.1f), 14, ToEast);
        Input.ActionPress("forward");
        await Frames(60);
        Input.ActionRelease("forward");
        GetTree().PhysicsFrame -= Watch;
        Check("With only climbing on, no other move can happen", seen.Count == 0, seen.Count == 0 ? "none seen" : "saw " + string.Join(", ", seen));
        Check("Climbing still works on its own", await Mantle(2.0f, 14), "mantled");
        await Place(new Vector3(20f, 0.05f, 26f), 14);
        await Frames(5);
        await Tap("jump");
        await Frames(8);
        bool jumped = _player.GlobalPosition.Y > 0.4f;
        await Frames(60);
        await Tap("slide");
        await Frames(3);
        Check("So do jumping and crouching", jumped && motor.IsCrouching, "both");
        motor.AlsoAllow.Add(Maneuver.Vault);
        bool vaults = (await Vault(14, -19f)).vaulted;
        motor.AlsoAllow.Clear();
        motor.Moves = MoveSet.All;
        motor.NeverAllow.Add(Maneuver.Dash);
        bool dashes = await Dash(14) > 7f;
        motor.NeverAllow.Clear();
        Check("Single moves can be added or left out", vaults && !dashes, "vault added, dash removed");
        motor.Moves = MoveSet.Movement;
        Check("No climbing with everything off", !await Mantle(2.0f, 14), "stays down");
        motor.Moves = MoveSet.All;
        motor.AttemptBeyondSkill = false;
        Check("All back on", (await Vault(14, -19f)).vaulted && await Dash(14) > 7f, "vault and dash");
    }

    private async Task Shuffled()
    {
        var course = GetNode<RandomCourse>("ParkourTest/RandomCourse");
        course.Go(1);
        var first = course.Order.ToArray();
        await Frames(20);
        bool stands = _player.IsOnFloor() && _player.GlobalPosition.Z > 80f;
        string bad = "";
        for (int i = 1; i < course.Placed.Count; i++)
        {
            Aabb Box(Node3D g) => g.GlobalTransform * g.GetMeta("bounds").AsAabb();
            Aabb a = Box(course.Placed[i - 1]), b = Box(course.Placed[i]);
            if (a.Intersects(b)) bad += $" {course.Order[i - 1]} and {course.Order[i]};";
            if (b.Position.Z < course.Start.Z - course.Width / 2f || b.End.Z > course.Start.Z + course.Width / 2f) bad += $" {course.Order[i]} off the track;";
        }
        // Everything on the map is there but the floors
        int pieces = GetNode("ParkourTest/Course").GetChildren().Count(n => !n.Name.ToString().StartsWith("Floor")), placed = course.Placed.Sum(g => g.GetChildCount() - 1);
        Check("Random course has every obstacle once", stands && first.Distinct().Count() == RandomCourse.All.Length && first.Length == RandomCourse.All.Length && placed == pieces, $"{first.Length} obstacles, {placed} of {pieces} pieces, {course.Length:0} m");
        Check("None overlap or leave the track", bad == "", bad == "" ? "clear" : bad);
        // The start of each is free to stand on
        string blocked = "";
        foreach (var group in course.Placed)
        {
            await Place(group.GlobalPosition + Vector3.Up * 0.05f, 10, ToEast);
            await Frames(12);
            if (!_player.IsOnFloor() || Mathf.Abs(_player.GlobalPosition.Y) > 0.1f || _player.GlobalPosition.DistanceTo(group.GlobalPosition) > 0.2f) blocked += " " + group.Name;
        }
        Check("Every obstacle can be reached", blocked == "", blocked == "" ? "clear" : blocked);
        course.Build(2);
        var other = course.Order.ToArray();
        course.Build(1);
        Check("Seeds give their own order, always the same", !first.SequenceEqual(other) && first.SequenceEqual(course.Order), string.Join(", ", first.Take(4)));
        foreach (var child in course.GetChildren()) child.Free();
        await Frames(2);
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
        await Expect(() => Mantle(2.0f, 8), "jump_up", "mantle");
        await Expect(async () => { await Dash(12); await Frames(90); }, "dash", "idle");
        await Expect(async () => { await WallKick(10); await Frames(120); }, "wall_kick", "wall_kick_air");
        await Expect(() => Roll(10), "jump_air", "forward_roll", "jog");
        await Expect(Sprint, "sprint");
        await Expect(() => RunSpeed(1), "jog");
        await Expect(() => Slide(8, 6f), "slide_start", "slide");
        await Expect(() => WallRun(15, true), "wall_run_right", "wall_run_left", "wall_kick");
        await Expect(Ledges, "ledge_hang", "ledge_jump", "ledge_climb");
        await Expect(Flips, "backflip", "side_aerial_right");
        await Expect(async () => await Vault(8, -25f), "vault_speed_right", "jog");
        await Expect(Crouch, "crouch_walk", "crouch_idle", "crawl");
        await Expect(Balance, "beam_walk");
        await Expect(Pole, "pole_climb");
        await Expect(Clumsy, "drunk_walk", "fall_front", "fall_back", "push_up", "sit_up");
        GetTree().PhysicsFrame -= Watch;
    }

    // The marker names a move and where; pressing jump then does that move, and looking alone never does.
    private async Task MoveHints()
    {
        var motor = _player.Motor;
        const float east = -Mathf.Pi / 2f;
        string wrong = "";
        async Task Try(string name, Maneuver move, Vector3 at, float yaw, int rating, Func<bool> doing, Vector3 near, params string[] held)
        {
            await Place(at, rating, yaw);
            await Frames(12);
            foreach (var a in held) Input.ActionPress(a);
            ParkourMotor.NextMove? next = null;
            for (int i = 0; i < 150 && next?.Move != move; i++) { next = motor.Peek(); if (next?.Move != move) await Frames(1); }
            if (next?.Move != move) { wrong += $"{name} never shown at {_player.GlobalPosition}; "; return; }
            if (next.Value.Point.DistanceTo(near) > 0.6f) wrong += $"{name} marked at {next.Value.Point}; ";
            if (doing()) wrong += $"{name} began by itself; ";
            await Tap("jump");
            bool did = false;
            for (int i = 0; i < 90 && !did; i++) { did = doing(); await Frames(1); }
            if (!did) wrong += $"{name} did not happen; ";
        }
        await Try("mantle", Maneuver.Mantle, new Vector3(-4f, 0.05f, -6.3f), 0f, 8, () => motor.IsMantling, new Vector3(-4f, 1.5f, -7f), "forward");
        await Try("vault", Maneuver.Vault, new Vector3(-23f, 0.05f, 26f), east, 8, () => motor.IsVaulting, new Vector3(-19f, 0.8f, 26f), "forward");
        await Try("wall climb", Maneuver.WallClimb, new Vector3(-16f, 0.05f, -21f), Mathf.Pi, 16, () => motor.IsWallClimbing, new Vector3(-16f, 1.5f, -15.5f), "forward");
        await Try("precision", Maneuver.PrecisionJump, new Vector3(-35.3f, 1.05f, -34f), east, 10, () => motor.IsPrecisionJumping, new Vector3(-33.2f, 1f, -34f));
        Check("Hints show what the jump button would do", wrong == "", wrong == "" ? "mantle, vault, wall climb, precision jump" : wrong);

        motor.AttemptBeyondSkill = true;
        await Place(new Vector3(-4f, 0.05f, -5f), 8);
        await Frames(12);
        Input.ActionPress("forward");
        await Frames(28);
        var easy = motor.Peek();
        Check("A ledge in reach is not marked as risky", easy is { Move: Maneuver.Mantle, Sure: true }, $"{easy}");
        await Place(new Vector3(-16f, 0.05f, -21f), 8, Mathf.Pi);
        await Frames(12);
        Input.ActionPress("forward");
        ParkourMotor.NextMove? hard = null;
        for (int i = 0; i < 90 && hard == null; i++) { await Frames(1); hard = motor.Peek(); }
        Check("A wall climb beyond the character is", hard is { Move: Maneuver.WallClimb, Sure: false }, $"{hard}");
        motor.AttemptBeyondSkill = false;

        await Place(new Vector3(20f, 0.05f, 28f), 14);
        await Frames(12);
        Input.ActionPress("forward");
        await Frames(20);
        Check("No hint in the open", motor.Peek() == null, $"{motor.Peek()}");
        bool vaulted = false;
        Action onVault = () => vaulted = true;
        motor.VaultStarted += onVault;
        await Place(new Vector3(-23f, 0.05f, 26f), 8, east);
        await Frames(12);
        Input.ActionPress("forward");
        for (int i = 0; i < 90; i++) { motor.Peek(); await Frames(1); }
        motor.VaultStarted -= onVault;
        Check("Hints never start a move", !vaulted && _player.GlobalPosition.X < -19f, $"stopped at x {_player.GlobalPosition.X:0.0}");
        await Place(new Vector3(20f, 0.05f, 20f), 8);
    }

    // How fast the feet slide over the ground while they are down, after all IK
    private async Task PlantedFeet()
    {
        var sk = (Skeleton3D)_player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        var feet = new int[2];
        for (int i = 0; i < sk.GetBoneCount(); i++) { string n = sk.GetBoneName(i); if (n.EndsWith("LeftFoot")) feet[0] = i; if (n.EndsWith("RightFoot")) feet[1] = i; }
        var now = new Vector3[2];
        void Final() { for (int k = 0; k < 2; k++) now[k] = (sk.GlobalTransform * sk.GetBoneGlobalPose(feet[k])).Origin; }
        sk.SkeletonUpdated += Final;
        foreach (var (name, strength, sprint) in new[] { ("walking", 0.5f, false), ("running", 1f, false), ("sprinting", 1f, true) })
        {
            await Place(new Vector3(-16f, 0.05f, -24f), 8);
            await Frames(12);
            Input.ActionPress("forward", strength);
            if (sprint) Input.ActionPress("sprint");
            await Frames(30);
            var last = new Vector3[2];
            float slip = 0f, speed = 0f;
            int down = 0;
            for (int i = 0; i < 60; i++)
            {
                await Frames(1);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                speed += _player.Velocity.Length() / 60f;
                for (int k = 0; k < 2; k++)
                {
                    float floor = _player.GlobalPosition.Y + 0.16f;
                    if (i > 0 && now[k].Y < floor && last[k].Y < floor) { slip += (now[k] - last[k] with { Y = now[k].Y }).Length() * 60f; down++; }
                    last[k] = now[k];
                }
            }
            slip /= Mathf.Max(down, 1);
            Check($"Feet stay planted while {name}", down > 5 && slip < 0.05f * speed, $"slide {slip:0.00} m/s at {speed:0.0} m/s");
        }
        sk.SkeletonUpdated -= Final;
        await Place(new Vector3(20f, 0.05f, 20f), 8);
    }

    private void NewPoses()
    {
        var anim = (AnimationPlayer)_player.Visual.FindChildren("*", "AnimationPlayer", true, false)[0];
        string missing = "";
        foreach (var clip in new[] { "vault_speed_right", "vault_speed_left", "vault_lazy_right", "vault_lazy_left", "vault_kong", "vault_step", "wall_climb", "side_aerial_right", "side_aerial_left", "round_off", "wall_spin" })
            if (!anim.HasAnimation(clip) || anim.GetAnimation(clip).GetTrackCount() < 20) missing += clip + " ";
        Check("Vaults, wall climbs and aerials have their own clips", missing == "", missing == "" ? "11 clips" : "missing " + missing);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Place(Vector3 pos, int rating, float yaw = 0f)
    {
        foreach (var a in new[] { "forward", "backward", "left", "right", "jump", "dash", "slide", "sprint", "flip", "freerun", "ragdoll", "prone", "attack", "aim" }) Input.ActionRelease(a);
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
        await Place(new Vector3(20f, 0.05f, 20f), rating);
        await Frames(15);
        Input.ActionPress("dash");
        await Frames(3);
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
    private async Task<float> Slide(int rating, float slideAtZ, int frames = 110)
    {
        await Place(new Vector3(-28f, 0.05f, slideAtZ + 4f), rating);
        Input.ActionPress("forward");
        for (int i = 0; i < 90 && _player.GlobalPosition.Z > slideAtZ; i++) await Frames(1);
        await Tap("slide");
        await Frames(frames);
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
        for (int i = 0; i < 100 && _player.GlobalPosition.Y > 0.5f; i++) { await Tap("jump"); await Frames(1); } // lower, the mashing jumps again on landing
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
        foreach (var (held, kind, way) in new[] { ("backward", RollKind.Back, Vector3.Back), ("left", RollKind.Left, Vector3.Left), ("right", RollKind.Right, Vector3.Right) })
        {
            await Place(new Vector3(20f, 4f, 20f), 10);
            for (int i = 0; i < 90 && _player.GlobalPosition.Y > 0.8f; i++) await Frames(1);
            Input.ActionPress(held);
            for (int i = 0; i < 20 && !_player.Motor.IsRolling; i++) await Frames(1);
            start = _player.GlobalPosition;
            bool right = _player.Motor.IsRolling && _player.Motor.Roll == kind;
            float lowest = 1f;
            for (int i = 0; i < 90 && _player.Motor.IsRolling; i++) { await Frames(1); lowest = Mathf.Min(lowest, _player.Visual.GlobalBasis.Y.Normalized().Y); }
            Input.ActionRelease(held);
            moved = _player.GlobalPosition - start;
            Check($"{kind} roll", right && moved.Dot(way) > 2f && moved.Length() < moved.Dot(way) + 0.2f && (kind == RollKind.Back || lowest < -0.8f), $"{moved.Dot(way):0.0} m");
        }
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

        await Grab(-3f, 8);
        Vector3 from = _player.GlobalPosition;
        Input.ActionPress("backward");
        await Tap("slide");
        float drift = 0f;
        bool dropped = false;
        for (int i = 0; i < 60 && !_player.IsOnFloor(); i++)
        {
            await Frames(1);
            dropped |= motor.IsDropping;
            if (!_player.IsOnFloor()) drift = Mathf.Max(drift, new Vector2(_player.GlobalPosition.X - from.X, _player.GlobalPosition.Z - from.Z).Length());
        }
        Input.ActionRelease("backward");
        Check("Dropping falls straight down, even holding back", dropped && drift < 0.01f && _player.IsOnFloor(), $"{drift * 100f:0} cm sideways");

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
        Check("Backflip at agility 13", back.Z > 1.5f && Mathf.Abs(back.X) < 0.1f && peak is > 0.8f and < 1.1f, $"{back.Z:0.0} m back, {peak:0.0} m high");
        Check("No backflip at agility 12", !(await DoFlip(12, "")).flipped, "stays");
        var (right, _, _) = await DoFlip(14, "right");
        var (left, _, _) = await DoFlip(14, "left");
        var kind = FlipKind.Back;
        void Note(FlipKind k) => kind = k;
        Check("Side aerials at agility 14", right.X > 3f && left.X < -3f && Mathf.Abs(right.Z) < 0.3f, $"{right.X:0.0} m, {left.X:0.0} m");
        _player.Motor.FlipStarted += Note;
        await DoFlip(13, "right");
        _player.Motor.FlipStarted -= Note;
        Check("A cartwheel instead at agility 13", kind == FlipKind.CartRight, $"{kind}");
        await Frames(10);
        Check("Stands level after flips", Mathf.Abs(_player.Visual.Rotation.Z) < 0.05f, $"{_player.Visual.Rotation.Z:0.00} rad");
    }

    // Flips while facing RunWall_A (face x = 31.75), from the floor or in the air.
    private async Task<(bool flipped, float outward, float rise)> WallBackflip(int rating, float height)
    {
        await Place(new Vector3(31.3f, height, 10f), rating, -Mathf.Pi / 2f);
        await Frames(height < 1f ? 20 : 3);
        Vector3 start = _player.GlobalPosition;
        await Tap("flip");
        await Frames(1);
        bool flipped = _player.Motor.IsFlipping && _player.Motor.IsWallFlip && _player.Motor.Flip == FlipKind.Back;
        float peak = start.Y;
        for (int i = 0; i < 100 && _player.Motor.IsFlipping; i++) { await Frames(1); peak = Mathf.Max(peak, _player.GlobalPosition.Y); }
        return (flipped, start.X - _player.GlobalPosition.X, peak - start.Y);
    }

    // Runs along wall A, then flips. Returns the flip, and whether it caught wall B.
    private async Task<(bool flipped, FlipKind kind, float outward, float ahead, int runs)> RunAerial(int rating, float startZ, float flipZ)
    {
        var motor = _player.Motor;
        int runs = 0;
        Action onRun = () => runs++;
        motor.WallRunStarted += onRun;
        await Place(new Vector3(31.3f, 1.5f, startZ), rating);
        _player.Velocity = new Vector3(0f, 2f, -7f);
        Input.ActionPress("forward");
        for (int i = 0; i < 100 && !(motor.IsWallRunning && _player.GlobalPosition.Z < flipZ); i++) await Frames(1);
        Vector3 start = _player.GlobalPosition;
        await Tap("flip");
        await Frames(1);
        bool flipped = motor.IsFlipping && motor.IsWallFlip;
        FlipKind kind = motor.Flip;
        for (int i = 0; i < 100 && motor.IsFlipping; i++) await Frames(1);
        Vector3 end = _player.GlobalPosition;
        await Frames(5);
        Input.ActionRelease("forward");
        motor.WallRunStarted -= onRun;
        return (flipped, kind, start.X - end.X, start.Z - end.Z, runs);
    }

    private async Task WallFlips()
    {
        var (floor, floorOut, floorRise) = await WallBackflip(13, 0.1f);
        Check("Backflip off a wall from the ground", floor && floorOut > 2.5f && floorRise > 0.8f, $"{floorOut:0.0} m out, {floorRise:0.0} m up");
        var (air, airOut, airRise) = await WallBackflip(13, 3f);
        Check("Backflip off a wall in the air", air && airOut > 2.5f && airRise > 0.7f, $"{airOut:0.0} m out, {airRise:0.0} m up");
        Check("No wall backflip at agility 12", !(await WallBackflip(12, 3f)).flipped, "falls");

        // Steering back into one wall and mashing flip must not climb it
        int flips = 0;
        Action<FlipKind> onFlip = _ => flips++;
        _player.Motor.FlipStarted += onFlip;
        await Place(new Vector3(31.3f, 4.5f, 10f), 20, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        for (int i = 0; i < 100 && !_player.IsOnFloor(); i++) { await Tap("flip"); await Frames(1); }
        _player.Motor.FlipStarted -= onFlip;
        Check("One wall can't be flipped off repeatedly", flips == 1, $"{flips} flips");

        var run = await RunAerial(14, 14f, 11f);
        Check("Side aerial from a wall-run", run.flipped && run.kind == FlipKind.SideLeft && run.outward > 2.5f && run.ahead is > 3f and < 7f, $"{run.outward:0.0} m out, {run.ahead:0.0} m along");
        Check("No wall-run aerial at agility 13", !(await RunAerial(13, 14f, 11f)).flipped, "keeps running");
        var chain = await RunAerial(15, 4f, 0f);
        Check("Aerial lands in a run on the far wall", chain.flipped && chain.runs == 2, $"{chain.runs} wall-runs");
        await Frames(60);
        Check("Stands level after wall flips", Mathf.Abs(_player.Visual.Rotation.Z) < 0.05f, $"{_player.Visual.Rotation.Z:0.00} rad");
    }

    // Runs, does a round-off, then presses flip a set time before each landing (negative: after touchdown).
    private async Task<(int chain, bool stumbled, float travel, bool roundOff)> Chain(int rating, float pressAt, int presses)
    {
        var motor = _player.Motor;
        int best = 0;
        bool stumbled = false, roundOff = false;
        Action<FlipKind> onFlip = kind => { best = Mathf.Max(best, motor.FlipChain); roundOff |= kind == FlipKind.RoundOff; };
        Action onBotch = () => stumbled = true;
        motor.FlipStarted += onFlip; motor.FlipBotched += onBotch;
        await Place(new Vector3(20f, 0.05f, 34f), rating);
        Input.ActionPress("forward");
        await Frames(40);
        Vector3 start = _player.GlobalPosition;
        await Tap("flip");
        await Frames(4);
        Input.ActionRelease("forward");
        for (int n = 0; n < presses; n++)
        {
            for (int i = 0; i < 100 && motor.IsFlipping; i++)
            {
                float h = _player.GlobalPosition.Y, vy = _player.Velocity.Y;
                if (pressAt > 0f && (vy + Mathf.Sqrt(vy * vy + 19.6f * h)) / 9.8f <= pressAt) break;
                await Frames(1);
            }
            if (pressAt < 0f) await Frames(Mathf.RoundToInt(-pressAt * 60f));
            await Tap("flip");
            for (int i = 0; i < 30 && _player.GlobalPosition.Y > 0.3f && _player.Velocity.Y < 0f; i++) await Frames(1);
            await Frames(12);
        }
        for (int i = 0; i < 100 && motor.IsFlipping; i++) await Frames(1);
        await Frames(3);
        motor.FlipStarted -= onFlip; motor.FlipBotched -= onBotch;
        return (best, stumbled, start.Z - _player.GlobalPosition.Z, roundOff);
    }

    private async Task FlipChain()
    {
        var alone = await Chain(12, 0f, 0);
        Check("Round-off at agility 12", alone.roundOff && alone.travel > 2f && !alone.stumbled, $"{alone.travel:0.0} m");
        Check("No round-off at agility 11", !(await Chain(11, 0f, 0)).roundOff, "runs on");
        Check("Standing flip is still a backflip", (await DoFlip(13, "")).moved.Z > 1.5f, "backwards");
        var timed = await Chain(13, 0.08f, 5);
        Check("Timed presses chain backflips", timed.chain == 5 && !timed.stumbled && timed.travel > 12f, $"x{timed.chain}, {timed.travel:0.0} m");
        var late = await Chain(13, -0.03f, 1);
        Check("A press just after touchdown counts", late.chain == 1 && !late.stumbled, $"x{late.chain}");
        var early = await Chain(13, 0.4f, 1);
        Check("Pressing too early ends in a ragdoll", early.chain == 0 && early.stumbled && _player.Motor.IsRagdolling, "goes limp");
        var none = await Chain(13, 0f, 0);
        Check("Not pressing lands normally", none.chain == 0 && !none.stumbled, "stops");
        var tooLate = await Chain(13, -0.25f, 1);
        Check("A late press starts a new flip, not a chain", tooLate.chain <= 1 && !tooLate.stumbled, $"x{tooLate.chain}");
        await Frames(90);
    }

    // Vault walls at z = 26: 0.6, 0.8 and 1.0 m high at x = -25, -19, -13 (0.3 m thick); 0.9 m high, 1 m thick at x = -7.
    private async Task<(bool vaulted, bool passed, float speed)> Vault(int rating, float x)
    {
        var motor = _player.Motor;
        bool vaulted = false;
        Action onVault = () => vaulted = true;
        motor.VaultStarted += onVault;
        await Place(new Vector3(x - 4f, 0.05f, 26f), rating, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        for (int i = 0; i < 120 && _player.GlobalPosition.X < x - 1.3f; i++) await Frames(1);
        await Tap("jump");
        await Frames(1);
        _inverted = false;
        for (int i = 0; i < 60 && motor.IsVaulting; i++) { await Frames(1); _inverted |= UpsideDown(); }
        await Frames(2);
        float speed = FlatSpeed();
        bool passed = _player.GlobalPosition.X > x + 0.5f;
        Input.ActionRelease("forward");
        motor.VaultStarted -= onVault;
        await Frames(10);
        return (vaulted, passed && _player.IsOnFloor(), speed);
    }

    private async Task Vaults()
    {
        var low = await Vault(8, -25f);
        Check("Vaults a low wall at full speed", low.vaulted && low.passed && low.speed > 5f, $"{low.speed:0.0} m/s after");
        var deep = await Vault(8, -7.35f);
        Check("Vaults a 1 m thick block", deep.vaulted && deep.passed, "over");
        var one = await Vault(1, -25f);
        Check("Agility 1 can vault 0.6 m", one.vaulted && one.passed, "over");
        Check("Agility 1 can't vault 1 m", !(await Vault(1, -13f)).vaulted, "too high");
        var high = await Vault(8, -13f);
        Check("Agility 8 vaults 1 m", high.vaulted && high.passed, "over");
        await Place(new Vector3(-8f, 0.05f, -3f), 8);
        Input.ActionPress("forward");
        await Frames(28);
        await Tap("jump");
        await Frames(2);
        Input.ActionRelease("forward");
        Check("A 2.5 m deep box isn't vaulted", !_player.Motor.IsVaulting, "jumps");
        await Frames(60);
    }

    // Whether the model's head is well below its hips
    private bool UpsideDown()
    {
        var skeleton = (Skeleton3D)_player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        float Y(string bone)
        {
            for (int i = 0; i < skeleton.GetBoneCount(); i++)
                if (skeleton.GetBoneName(i).EndsWith(bone)) return (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(i)).Origin.Y;
            return 0f;
        }
        return Y("Head") < Y("Hips") - 0.2f;
    }

    private bool _inverted; // during the last StuntJump or Vault

    // Jumps from the open floor with free-running held; returns the stunt, if any.
    private async Task<FlipKind?> StuntJump(int rating, string direction, int runFrames)
    {
        await Place(new Vector3(20f, 0.05f, 30f), rating);
        await Frames(5);
        Input.ActionPress("freerun");
        if (direction != "") Input.ActionPress(direction);
        await Frames(runFrames);
        await Tap("jump");
        await Frames(1);
        FlipKind? kind = _player.Motor.IsFlipping ? _player.Motor.Flip : null;
        if (direction != "") Input.ActionRelease(direction);
        _inverted = false;
        for (int i = 0; i < 100 && _player.Motor.IsFlipping; i++) { await Frames(1); _inverted |= UpsideDown(); }
        Input.ActionRelease("freerun");
        await Frames(15);
        return kind;
    }

    private async Task Freerun()
    {
        var motor = _player.Motor;
        Check("Free-run jump, standing: backflip", await StuntJump(14, "", 2) == FlipKind.Back && _inverted, "backflip");
        float z = 30f;
        Check("Free-run jump, running: front flip", await StuntJump(14, "forward", 30) == FlipKind.Front && _inverted && z - _player.GlobalPosition.Z > 5f, $"{z - _player.GlobalPosition.Z:0.0} m");
        Check("Free-run jump, sideways: aerial", await StuntJump(14, "left", 20) == FlipKind.SideLeft && _inverted, "aerial");
        Check("Free-run jump at agility 8 is a plain jump", await StuntJump(8, "forward", 30) == null, "jump");

        await Place(new Vector3(20f, 0.05f, 30f), 14);
        Input.ActionPress("forward");
        await Frames(20);
        await Tap("jump");
        await Frames(1);
        Check("Without the button, jumps stay plain", !motor.IsFlipping && !_player.IsOnFloor(), "jump");

        bool flipped = false;
        Action onVault = () => flipped = motor.IsVaultFlip;
        motor.VaultStarted += onVault;
        Task<(bool, bool passed, float)> run = Vault(14, -19f);
        Input.ActionPress("freerun");
        bool passed = (await run).passed;
        bool styled = flipped && _inverted;
        Input.ActionRelease("freerun");
        await Vault(14, -19f);
        motor.VaultStarted -= onVault;
        Check("Free-run vault flips over", styled && passed, "over");
        Check("Normal vault stays efficient", !flipped && !_inverted, "plain vault");

        // Off a wall-run, with jump instead of the flip button
        await Place(new Vector3(31.3f, 1.5f, 14f), 14);
        _player.Velocity = new Vector3(0f, 2f, -7f);
        Input.ActionPress("forward");
        for (int i = 0; i < 60 && !motor.IsWallRunning; i++) await Frames(1);
        Input.ActionPress("freerun");
        await Tap("jump");
        await Frames(1);
        Check("Free-run jump off a wall-run: aerial", motor.IsFlipping && motor.Flip == FlipKind.SideLeft, "aerial");

        await Grab(-3f, 14);
        Input.ActionPress("freerun");
        Input.ActionPress("backward");
        await Tap("jump");
        await Frames(1);
        Check("Free-run leap off a ledge: backflip", motor.IsFlipping && motor.Flip == FlipKind.Back, "backflip");
        Input.ActionRelease("backward");
        Input.ActionRelease("freerun");
        await Frames(90);
    }

    // Runs straight at the back of the 4 m drop tower (face z = -16). Returns the highest point and whether it got on top.
    private async Task<(float peak, bool climbed, bool onTop)> RunUpWall(int rating)
    {
        bool climbed = false;
        Action onClimb = () => climbed = true;
        _player.Motor.WallClimbStarted += onClimb;
        await Place(new Vector3(-16f, 0.05f, -21f), rating, Mathf.Pi);
        Input.ActionPress("forward");
        for (int i = 0; i < 120 && _player.GlobalPosition.Z < -17f; i++) await Frames(1);
        await Tap("jump");
        float peak = 0f;
        for (int i = 0; i < 80; i++) { await Frames(1); peak = Mathf.Max(peak, _player.GlobalPosition.Y); }
        if (_player.Motor.IsHanging) { await Tap("jump"); await Frames(80); }
        Input.ActionRelease("forward");
        _player.Motor.WallClimbStarted -= onClimb;
        return (peak, climbed, _player.GlobalPosition.Y > 3.9f);
    }

    // Jumping early, late or at a sprint all has to work, with magic off too
    private async Task ClimbTiming()
    {
        var motor = _player.Motor;
        motor.AllowMagic = false;
        string bad = "";
        int tried = 0;
        foreach (string pace in new[] { "", "sprint" })
            foreach (float gap in new[] { 1.9f, 1.3f, 0.9f, 0.6f, 0.36f })
            {
                if (pace == "sprint" && gap < 0.4f) continue; // that is a crash
                tried++;
                await Place(new Vector3(-16f, 0.05f, -24f), 10, Mathf.Pi);
                Input.ActionPress("forward");
                if (pace != "") Input.ActionPress(pace);
                await Until(() => _player.GlobalPosition.Z > -16f - gap || motor.BraceProgress > 0.5f && motor.IsBracing, 200);
                await Tap("jump");
                await Until(() => motor.IsHanging, 90);
                bool hung = motor.IsHanging;
                await Frames(20);
                await Tap("jump");
                await Frames(80);
                Input.ActionRelease("forward"); Input.ActionRelease("sprint");
                if (!hung || _player.GlobalPosition.Y < 3.9f) bad += $" {pace} {gap:0.0} m: {(hung ? "hung" : "missed")}, {_player.GlobalPosition.Y:0.0} m;";
            }
        Check("Runs up a 4 m wall at agility 10, however it is timed", bad == "", bad == "" ? $"{tried} of {tried}" : bad);
        await Place(new Vector3(0f, 0.05f, -2.5f), 10);
        Input.ActionPress("forward");
        await Until(() => _player.GlobalPosition.Z < -5.8f, 200);
        await Tap("jump");
        await Frames(90);
        Input.ActionRelease("forward");
        Check("Runs up and over a 2 m wall", _player.GlobalPosition.Y > 1.9f || _player.GlobalPosition.Z < -9f, $"{_player.GlobalPosition}");
        motor.AllowMagic = true;
    }

    private StaticBody3D Slab(Vector3 size, Vector3 at, float pitch = 0f)
    {
        var body = new StaticBody3D();
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        AddChild(body);
        body.GlobalPosition = at;
        body.Rotation = new Vector3(pitch, 0f, 0f);
        return body;
    }

    private async Task Forgiveness()
    {
        var motor = _player.Motor;
        int jumps = 0;
        Action onJump = () => jumps++;
        _player.Jumped += onJump;
        var slab = Slab(new Vector3(3f, 1f, 8f), new Vector3(0f, 29.5f, 0f));
        // Runs off the edge and presses jump this many frames later
        async Task<int> Late(int frames)
        {
            await Place(new Vector3(0f, 30.05f, 3f), 8);
            await Frames(8);
            Input.ActionPress("forward");
            await Until(() => !_player.IsOnFloor(), 200);
            await Frames(frames);
            jumps = 0;
            await Tap("jump");
            await Frames(3);
            await Tap("jump");
            await Frames(6);
            Input.ActionRelease("forward");
            return jumps;
        }
        int soon = await Late(3), late = await Late(14);
        Check("Jump just after an edge still counts, once", soon == 1 && late == 0, $"{soon} after 3 frames, {late} after 14");
        // Falls straight down and presses jump at this height above the ground
        async Task<int> Early(float height)
        {
            await Place(new Vector3(0f, 31.5f, 0f), 8);
            await Until(() => _player.GlobalPosition.Y < 30f + height, 100);
            jumps = 0;
            await Tap("jump");
            await Frames(40);
            return jumps;
        }
        int near = await Early(0.35f), high = await Early(1.3f);
        Check("Jump just before landing happens on landing", near == 1 && high == 0, $"{near} from 0.35 m, {high} from 1.3 m");
        await Place(new Vector3(0f, 30.05f, 0f), 8);
        await Frames(10);
        jumps = 0;
        await Tap("jump");
        await Frames(4);
        await Tap("jump");
        await Frames(8);
        Check("No second jump in the air", jumps == 1, $"{jumps}");
        slab.QueueFree();
        await Frames(1);
        // A slide pressed in the air just before touching down at a run
        await Place(new Vector3(-16f, 0.05f, -24f), 10);
        await Frames(8);
        Input.ActionPress("forward");
        await Frames(40);
        await Tap("jump");
        await Frames(20);
        await Until(() => _player.Velocity.Y < 0f && _player.GlobalPosition.Y < 0.4f, 100);
        await Tap("slide");
        bool slid = false;
        for (int i = 0; i < 15; i++) { await Frames(1); slid |= motor.IsSliding; }
        Input.ActionRelease("forward");
        Check("Slide just before landing happens on landing", slid, $"{slid}");
        _player.Jumped -= onJump;
    }

    private async Task StartsAndLandings()
    {
        var motor = _player.Motor;
        int starts = 0;
        float hard = -1f;
        Action onStart = () => starts++;
        Action<float> onLand = h => hard = h;
        motor.PushedOff += onStart;
        motor.Landed += onLand;
        var speeds = new List<float>();
        foreach (int rating in new[] { 1, 8, 20 })
        {
            await Place(new Vector3(-16f, 0.05f, -24f), rating);
            await Frames(10);
            Input.ActionPress("forward");
            await Frames(6);
            speeds.Add(-_player.Velocity.Z / motor.ScaleGroundSpeed(5.5f));
            await Frames(40);
            speeds.Add(-_player.Velocity.Z / motor.ScaleGroundSpeed(5.5f));
            Input.ActionRelease("forward");
            await Frames(50);
        }
        Check("Starts push off, quicker with agility", starts == 3 && speeds[0] < speeds[2] && speeds[2] < speeds[4] && speeds[1] > 0.8f && speeds[3] > 0.95f && speeds[5] > 0.95f, string.Join(", ", speeds.Select(s => s.ToString("0.00"))));

        var lands = new List<float>();
        string slow = "";
        motor.NeverAllow.Add(Maneuver.Roll);
        foreach (float drop in new[] { 0.4f, 1.2f, 3.5f })
        {
            hard = -1f;
            await Place(new Vector3(-16f, drop, -24f), 8);
            Input.ActionPress("forward");
            await Until(() => hard >= 0f, 120);
            await Frames(3);
            slow += $" {-_player.Velocity.Z:0.0}";
            lands.Add(hard);
            await Frames(40);
            Input.ActionRelease("forward");
            await Frames(30);
        }
        bool recovering = motor.LandingRecovery > 0f;
        motor.NeverAllow.Remove(Maneuver.Roll);
        Check("Landings are harder from higher", lands[0] < lands[1] && lands[1] < lands[2] && lands[0] < 0.2f && lands[2] > 0.5f && !recovering, string.Join(", ", lands.Select(h => h.ToString("0.00"))) + ";" + slow + " m/s after");
        motor.PushedOff -= onStart;
        motor.Landed -= onLand;
    }

    private async Task StaminaTires()
    {
        var motor = _player.Motor;
        motor.UseStamina = true;
        int winded = 0;
        Action onWinded = () => winded++;
        motor.Winded += onWinded;
        // A closed loop of sprinting: turned round long before anything is in the way
        async Task<(float Left, float Slowest)> Sprint(int rating, int frames)
        {
            await Place(new Vector3(-60f, 0.05f, -60f), rating);
            var floor = Slab(new Vector3(30f, 1f, 30f), new Vector3(-60f, -0.5f, -60f));
            await Frames(8);
            Input.ActionPress("forward");
            Input.ActionPress("sprint");
            float slowest = 9f;
            for (int i = 0; i < frames; i++)
            {
                _player.RotateY(0.03f);
                await Frames(1);
                if (i > 60) slowest = Mathf.Min(slowest, new Vector2(_player.Velocity.X, _player.Velocity.Z).Length() / motor.ScaleGroundSpeed(5.5f));
            }
            Input.ActionRelease("forward");
            Input.ActionRelease("sprint");
            floor.QueueFree();
            return (motor.Stamina, slowest);
        }
        motor.ClumsyMovement = false;
        var unfit = await Sprint(1, 300);
        var normal = await Sprint(8, 300);
        var fit = await Sprint(20, 300);
        Check("Sprinting tires the unfit sooner", unfit.Left < normal.Left - 0.15f && normal.Left < fit.Left - 0.1f && winded == 0, $"{unfit.Left:0.00}, {normal.Left:0.00}, {fit.Left:0.00} left after 5 s");
        motor.StaminaUse = 6f;
        var spent = await Sprint(8, 420);
        motor.StaminaUse = 1f;
        Check("Out of breath still runs, and recovers on the move", winded >= 1 && spent.Slowest > 0.9f && spent.Left > 0f, $"never under {spent.Slowest * 100f:0}% of a run");
        await Place(new Vector3(-16f, 0.05f, -24f), 8);
        await Frames(5);
        motor.Tire(1f);
        bool out_ = motor.IsWinded;
        await Until(() => !motor.IsWinded, 200);
        bool back = !motor.IsWinded;
        await Until(() => motor.Stamina >= 1f, 300);
        Check("Standing still gets the breath back", out_ && back && motor.Stamina >= 1f, $"{motor.Stamina:0.00}");
        // No move is refused, however tired
        motor.Tire(1f);
        bool climbed = false;
        Action onMantle = () => climbed = true;
        motor.MantleStarted += onMantle;
        await Place(new Vector3(0f, 0.05f, -6.3f), 8);
        await Frames(5);
        motor.Tire(1f);
        Input.ActionPress("forward");
        await Tap("jump");
        await Frames(90);
        Input.ActionRelease("forward");
        motor.MantleStarted -= onMantle;
        Check("Exhausted, moves still work", climbed, "mantled");
        motor.UseStamina = false;
        await Frames(2);
        motor.Tire(1f);
        Check("Stamina can be turned off", motor.Stamina >= 1f && !motor.IsWinded, "never tires");
        motor.Winded -= onWinded;
    }

    private async Task LooksAround()
    {
        var upper = _player.Animator.Upper;
        await Place(new Vector3(-16f, 0.05f, -24f), 8);
        await Frames(40);
        for (int i = 0; i < 10; i++) { _player.RotateY(0.08f); await Frames(1); }
        await Frames(40);
        float left = upper.Yaw;
        for (int i = 0; i < 20; i++) { _player.RotateY(-0.08f); await Frames(1); }
        await Frames(40);
        float right = upper.Yaw;
        _player.Rotation = Vector3.Zero;
        _player.Camera.AddPitch(0.5f);
        await Frames(60);
        float up = upper.Pitch;
        _player.Camera.ResetPitch();
        Check("The head turns to where the camera looks", left > 0.4f && right < -0.4f && up > 0.3f, $"{left:0.00} left, {right:0.00} right, {up:0.00} up");
        await Place(new Vector3(-16f, 0.05f, -24f), 8, Mathf.Pi);
        await Frames(30);
        Input.ActionPress("forward");
        await Until(() => _player.GlobalPosition.Z > -18.6f, 200);
        await Frames(6);
        float wall = upper.Pitch;
        Input.ActionRelease("forward");
        Check("Looks up at a wall ahead", wall > 0.12f, $"{wall:0.00} up");
        await Frames(40);
    }

    private async Task SoundsAndImpacts()
    {
        var motor = _player.Motor;
        var sounds = _player.Animator.Sounds;
        var heard = new List<string>();
        Action<string, Vector3> onPlay = (name, _) => heard.Add(name);
        sounds.Played += onPlay;
        string steps = "";
        foreach (var (held, low, high) in new[] { ("walk", 2, 6), ("", 3, 9) })
        {
            await Place(new Vector3(-16f, 0.05f, -24f), 8);
            await Frames(20);
            Input.ActionPress("forward");
            if (held != "") Input.ActionPress(held);
            await Frames(40);
            heard.Clear();
            await Frames(90);
            int count = heard.Count(n => n == "step_stone");
            steps += $" {count}";
            if (count < low || count > high) steps += "!";
            Input.ActionRelease("forward");
            if (held != "") Input.ActionRelease(held);
        }
        Check("Footsteps follow the feet", !steps.Contains('!'), $"walk and run:{steps} in 1.5 s");
        var slab = Slab(new Vector3(3f, 1f, 3f), new Vector3(-16f, 29.5f, 0f));
        slab.SetMeta("surface", "metal");
        heard.Clear();
        int puffs = _player.Animator.Impacts.Puffs;
        await Place(new Vector3(-16f, 33f, 0f), 5);
        await Until(() => _player.IsOnFloor(), 120);
        await Frames(4);
        Check("Landings sound like the ground and raise dust", heard.Contains("step_metal") && heard.Contains("land") && _player.Animator.Impacts.Puffs == puffs + 1, string.Join(", ", heard));
        slab.QueueFree();
        sounds.Enabled = false;
        heard.Clear();
        sounds.Play("grab");
        Check("Sounds can be turned off", heard.Count == 0, "silent");
        sounds.Enabled = true;

        // Every sound has a recording
        var recorded = MoveRecordings.Load(sounds.Recordings);
        int takes = recorded.Values.Select(r => r.Stream).OfType<AudioStreamRandomizer>().Sum(r => r.StreamsCount);
        Check("Recordings are found", recorded.Count == 78 && takes > recorded.Count, $"{recorded.Count} sounds, {takes} takes");
        Check("Without the folder nothing is recorded", MoveRecordings.Load("res://nowhere").Count == 0, "falls back to synthesised");

        // The slide goes on for as long as the character slides
        bool looped = false, metal = false;
        int agility = _player.Motor.Agility.Rating;
        var strip = Slab(new Vector3(6f, 1f, 40f), new Vector3(-16f, 29.5f, 0f));
        strip.SetMeta("surface", "metal");
        await Place(new Vector3(-16f, 30.05f, 16f), 12);
        heard.Clear();
        Input.ActionPress("forward");
        await Frames(50);
        Input.ActionPress("slide");
        for (int i = 0; i < 40; i++)
        {
            await Frames(1);
            if (!motor.IsSliding) continue;
            looped = true;
            metal |= sounds.IsLooping("slide_loop_metal");
        }
        Input.ActionRelease("slide");
        Input.ActionRelease("forward");
        await Until(() => !motor.IsSliding, 120);
        await Frames(20);
        Check("Slides scrape until they end", looped && metal && !sounds.IsLooping("slide_loop_metal") && heard.Contains("skid") && heard.Contains("slide_end_metal"), string.Join(", ", heard.Distinct()));
        await Tap("jump"); // up off the ground first
        await Until(() => motor.IsRising || motor.IsFlipping, 5);
        await Until(() => motor.FreeToAct && _player.IsOnFloor(), 120);
        await Frames(5);
        heard.Clear();
        Input.ActionPress("jump");
        await Frames(3);
        Input.ActionRelease("jump");
        await Frames(50);
        Check("Jumps are heard", heard.Contains("jump"), string.Join(", ", heard));
        strip.QueueFree();

        // A limp body is heard hitting the ground, as hard as it hits
        float loudest = -99f;
        Action<string, Vector3> onCrash = (name, _) => { if (name == "crash") loudest = Mathf.Max(loudest, sounds.LastVolumeDb - sounds.VolumeDb); };
        sounds.Played += onCrash;
        await Place(new Vector3(-16f, 12f, -24f), 10);
        bool limp = false;
        await Until(() => { limp |= motor.IsRagdolling; return limp && !motor.IsRagdolling; }, 600);
        sounds.Played -= onCrash;
        Check("A hard fall is loud", limp && loudest > -4f, $"{loudest:0.0} dB");
        await Until(() => !motor.IsFallen, 300);
        _player.Motor.Agility.Rating = agility;
        sounds.Played -= onPlay;
        await Frames(60);
    }

    // The starter for games that want only movement and climbing, far from the rest of the test yard
    private async Task ClimbingOnlyExample()
    {
        await Place(new Vector3(-16f, 0.05f, -24f), 8);
        _player.ProcessMode = ProcessModeEnum.Disabled;
        var yard = GD.Load<PackedScene>("res://examples/climbing_only/climbing_only.tscn").Instantiate<Node3D>();
        yard.Position = new Vector3(0f, 200f, 0f);
        AddChild(yard);
        var climber = yard.GetNode<ClimbingOnlyPlayer>("Player");
        var motor = climber.Motor;
        var did = new HashSet<string>();
        motor.MantleStarted += () => did.Add("mantle");
        motor.LedgeGrabbed += () => did.Add("ledge");
        motor.LedgeJumped += () => did.Add("ledge jump");
        motor.VaultStarted += () => did.Add("vault");
        motor.Dashed += () => did.Add("dash");
        motor.SlideStarted += () => did.Add("slide");
        motor.FlipStarted += _ => did.Add("flip");
        motor.WallClimbStarted += () => did.Add("wall climb");
        motor.WallKicked += () => did.Add("wall kick");
        async Task At(float x, float z, bool forward = true)
        {
            Input.ActionRelease("forward");
            climber.Position = new Vector3(x, 0.05f, z);
            climber.Velocity = Vector3.Zero;
            motor.CancelAll();
            await Frames(10);
            if (forward) Input.ActionPress("forward");
        }
        await At(-1.5f, -2f);
        foreach (string button in new[] { "dash", "slide", "flip" }) { await Tap(button); await Frames(5); }
        await At(-1.5f, -4.6f);
        await Tap("jump");
        await Frames(70);
        bool top = climber.Position.Y > 1.1f;
        await At(-6f, -2f);
        await Frames(75);
        bool stairs = climber.Position.Y > 0.9f || climber.Position.Z < -6.5f;
        await At(3.5f, -4.8f);
        await Tap("jump");
        await Until(() => motor.IsMantling || motor.IsHanging, 60);
        await Frames(20);
        if (motor.IsHanging) await Tap("jump");
        await Frames(80);
        bool wall = climber.Position.Y > 2.5f;
        await At(10f, -5.6f);
        await Tap("jump");
        await Until(() => motor.IsHanging, 60);
        await Frames(20);
        await Tap("jump");
        await Frames(60);
        Input.ActionRelease("forward");
        float high = climber.Position.Y;
        string all = string.Join(", ", did.OrderBy(d => d));
        Check("Climbing-only example climbs, and does nothing else", top && stairs && wall && did.Contains("ledge") && high > 2.2f && did.All(d => d is "mantle" or "ledge" or "ledge jump"), $"{all}; block {top}, stairs {stairs}, wall {wall}, tower at {high:0.0} m");
        yard.QueueFree();
        _player.ProcessMode = ProcessModeEnum.Inherit;
        await Frames(2);
    }

    private async Task FeetFit()
    {
        var skeleton = (Skeleton3D)_player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        BoneAttachment3D Foot(string side)
        {
            var at = new BoneAttachment3D { BoneName = Enumerable.Range(0, skeleton.GetBoneCount()).Select(i => skeleton.GetBoneName(i)).First(n => n.EndsWith(side + "Foot")) };
            skeleton.AddChild(at);
            return at;
        }
        BoneAttachment3D left = Foot("Left"), right = Foot("Right");
        async Task<(float Left, float Right)> Heights(Func<Vector3, float> ground)
        {
            await Frames(50);
            return (left.GlobalPosition.Y - ground(left.GlobalPosition), right.GlobalPosition.Y - ground(right.GlobalPosition));
        }
        await Place(new Vector3(-16f, 0.05f, -24f), 8);
        var flat = await Heights(_ => 0f);
        string bad = "", broke = "";
        var feet = _player.Animator.GetChildren().OfType<StepFeet>().First();
        foreach (float yaw in new[] { 0f, 1.57f, 3.14f })
        {
            var slope = Slab(new Vector3(8f, 1f, 8f), new Vector3(0f, 30f, 0f), 0.45f);
            await Place(new Vector3(0f, 30.8f, 0f), 8, yaw);
            var on = await Heights(p => slope.GlobalPosition.Y + 0.5f / Mathf.Cos(0.45f) - Mathf.Tan(0.45f) * p.Z);
            if (Mathf.Abs(on.Left - flat.Left) > 0.04f || Mathf.Abs(on.Right - flat.Right) > 0.04f) bad += $" {yaw:0.0}: {on.Left - flat.Left:0.00}, {on.Right - flat.Right:0.00};";
            // On and off it in the smallest steps: rounding errors must not add up
            try
            {
                for (int i = 0; i < 10000; i++)
                {
                    if (i % 200 == 0) _player.GlobalPosition += Vector3.Right * (i % 400 == 0 ? 20f : -20f);
                    feet._Process(0.001);
                }
            }
            catch (InvalidOperationException e) { broke = e.Message; }
            slope.QueueFree();
            await Frames(1);
        }
        Check("Feet stand on a slope, whichever way it faces", bad == "", bad == "" ? $"ankles {flat.Left:0.00} m up, as on the flat" : bad);
        Check("Feet go on and off a slope for long at a high frame rate", broke == "", broke == "" ? "steady" : broke);
        // One foot on a kerb
        Slab(new Vector3(8f, 1f, 8f), new Vector3(0f, 29.5f, 0f));
        Slab(new Vector3(2f, 0.2f, 4f), new Vector3(1.02f, 30.1f, 0f));
        await Place(new Vector3(0f, 30.3f, 0f), 8);
        var kerb = await Heights(p => p.X > 0.02f ? 30.2f : 30f);
        Check("Feet find a kerb on one side", Mathf.Abs(kerb.Left - flat.Left) < 0.04f && Mathf.Abs(kerb.Right - flat.Right) < 0.04f, $"{kerb.Left - flat.Left:0.00}, {kerb.Right - flat.Right:0.00} m off");
        foreach (var slab in GetChildren().OfType<StaticBody3D>().Where(b => b.GlobalPosition.Y > 25f)) slab.QueueFree();
        left.QueueFree();
        right.QueueFree();
        await Frames(1);
    }

    private async Task SteadyAim()
    {
        var weapons = _player.Weapons;
        var camera = weapons.Camera;
        var view = _player.Camera.View;
        _player.Camera.View = CameraView.FirstPerson;
        string bad = "";
        float worst = 0f, sway = 0f;
        foreach (var weapon in new[] { ParkourWeapons.Weapon.Pistol, ParkourWeapons.Weapon.Knife })
            foreach (string move in new[] { "", "forward", "backward", "left", "right" })
            {
                await Place(new Vector3(-16f, 0.05f, -30f), 8);
                weapons.Draw(weapon);
                Input.ActionPress("aim");
                if (move != "") Input.ActionPress(move);
                await Frames(50);
                var held = (Node3D)_player.Visual.FindChildren(weapon.ToString(), "Node3D", true, false)[0];
                Vector3 low = Vector3.One * 9f, high = -low, eyeLow = low, eyeHigh = high;
                for (int i = 0; i < 45; i++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    Vector3 at = camera.GlobalTransform.AffineInverse() * held.GlobalPosition, eye = _player.GlobalTransform.AffineInverse() * camera.GlobalPosition;
                    (low, high, eyeLow, eyeHigh) = (low.Min(at), high.Max(at), eyeLow.Min(eye), eyeHigh.Max(eye));
                }
                float gun = (high - low).Length(), eyes = (eyeHigh - eyeLow).Length();
                (worst, sway) = (Mathf.Max(worst, gun), Mathf.Max(sway, eyes));
                if (gun > 0.01f || eyes > 0.03f) bad += $" {weapon} {move}: held {gun * 100f:0.0} cm, eyes {eyes * 100f:0.0} cm;";
                Input.ActionRelease("aim");
                if (move != "") Input.ActionRelease(move);
            }
        weapons.Draw(ParkourWeapons.Weapon.None);
        _player.Camera.View = view;
        await Frames(30);
        Check("Aiming in first person holds steady on the move", bad == "", bad == "" ? $"weapon within {worst * 100f:0.0} cm, eyes {sway * 100f:0.0} cm" : bad);
    }

    private async Task Skids()
    {
        var motor = _player.Motor;
        int skids = 0;
        Action onSkid = () => skids++;
        motor.Skidded += onSkid;
        Vector3 start = new(-16f, 0.05f, -24f);
        // Runs, lets go (or holds something else) and returns how far it still went
        async Task<float> Stop(int rating, string then, params string[] held)
        {
            await Place(start, rating);
            await Frames(8);
            foreach (var a in held) Input.ActionPress(a);
            await Frames(45);
            skids = 0;
            foreach (var a in held) Input.ActionRelease(a);
            if (then != "") Input.ActionPress(then);
            float from = _player.GlobalPosition.Z, far = 0f;
            for (int i = 0; i < 70; i++) { await Frames(1); far = Mathf.Max(far, from - _player.GlobalPosition.Z); }
            if (then != "") Input.ActionRelease(then);
            return far;
        }
        string bad = "";
        foreach (int rating in new[] { 1, 8, 14, 20 })
        {
            float run = await Stop(rating, "", "forward");
            int one = skids;
            float left = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();
            float sprint = await Stop(rating, "", "forward", "sprint");
            if (one != 1 || skids != 1 || left > 0.1f || run is < 0.4f or > 2f || sprint <= run || sprint > 3.5f) bad += $" {rating}: {one}/{skids} skids, {run:0.0} m, {sprint:0.0} m, still {left:0.0};";
        }
        Check("Letting go at a run skids to a stop, longer from a sprint", bad == "", bad == "" ? "agility 1 to 20" : bad);
        await Stop(8, "", "forward", "walk");
        Check("No skid from a walk", skids == 0, $"{skids}");
        float before = await Stop(8, "backward", "forward");
        Check("Pulling back skids, then runs the other way", skids == 1 && _player.GlobalPosition.Z > start.Z - 2.5f && _player.Velocity.Z > 3f, $"{before:0.0} m, then {_player.Velocity.Z:0.0} m/s back");
        await Stop(8, "right", "forward");
        Check("Turning aside doesn't skid", skids == 0 && _player.Velocity.X > 3f, $"{skids}");
        motor.SkidToStop = false;
        float dead = await Stop(8, "", "forward");
        motor.SkidToStop = true;
        Check("Skidding can be turned off", skids == 0 && dead < 0.7f, $"{dead:0.0} m");
        await Place(start, 8);
        await Frames(8);
        Input.ActionPress("forward");
        await Frames(45);
        Input.ActionRelease("forward");
        await Frames(5);
        bool was = motor.IsSkidding;
        await Tap("jump");
        await Frames(4);
        Check("Jumping cuts a skid short", was && !motor.IsSkidding && _player.GlobalPosition.Y > 0.2f, $"{_player.GlobalPosition.Y:0.0} m up");
        // Letting go right before the edge of a platform
        var platform = new StaticBody3D();
        platform.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3f, 1f, 8f) } });
        AddChild(platform);
        platform.GlobalPosition = new Vector3(0f, 29.5f, 0f);
        string fell = "";
        foreach (string pace in new[] { "", "sprint" })
            foreach (float room in new[] { 0.7f, 1f, 1.5f })
            {
                await Place(new Vector3(0f, 30.05f, 3.4f), 10);
                await Frames(8);
                skids = 0;
                Input.ActionPress("forward");
                if (pace != "") Input.ActionPress(pace);
                await Until(() => _player.GlobalPosition.Z < -4f + room, 120);
                Input.ActionRelease("forward"); Input.ActionRelease("sprint");
                await Frames(60);
                if (skids != 1 || _player.GlobalPosition.Y < 29.9f) fell += $" {pace} {room} m: {skids} skids, {_player.GlobalPosition};";
            }
        platform.QueueFree();
        Check("A skid stops at an edge", fell == "", fell == "" ? "6 of 6" : fell);
        motor.Skidded -= onSkid;
    }

    private async Task TurnsInPlace()
    {
        var soldier = (SoldierAnimator)_player.FindChildren("*", "", true, false).First(n => n is SoldierAnimator);
        float Facing() { Vector3 f = _player.Visual.GlobalBasis.Z; return Mathf.Atan2(-f.X, -f.Z); }
        float Off(float a, float b) => Mathf.Abs(Mathf.Wrap(a - b, -Mathf.Pi, Mathf.Pi));
        await Place(new Vector3(-16f, 0.05f, -24f), 8);
        await Frames(40);
        async Task Look(float angle) { for (int i = 0; i < 20; i++) { _player.RotateY(angle / 20f); await Frames(1); } }
        float first = Facing();
        await Look(0.8f);
        await Frames(10);
        bool held = Off(Facing(), first) < 0.05f && !soldier.IsTurningInPlace;
        await Look(0.7f);
        bool turning = soldier.IsTurningInPlace;
        await Frames(50);
        Check("Standing still, the body stays put, then steps round", held && turning && !soldier.IsTurningInPlace && Off(Facing(), _player.Rotation.Y) < 0.1f, $"held {held}, turned {turning}, {Off(Facing(), _player.Rotation.Y):0.00} rad off");
        await Look(-3f);
        await Frames(60);
        Check("Turns right round on the spot", Off(Facing(), _player.Rotation.Y) < 0.1f, $"{Off(Facing(), _player.Rotation.Y):0.00} rad off");
    }

    private async Task WallStops()
    {
        var motor = _player.Motor;
        int braced = 0, crashed = 0;
        Action onBrace = () => braced++, onCrash = () => crashed++;
        motor.Braced += onBrace;
        motor.Crashed += onCrash;
        async Task<float> At(Vector3 from, float yaw, int rating, int frames, params string[] held)
        {
            (braced, crashed) = (0, 0);
            await Place(from, rating, yaw);
            await Frames(8);
            float nearest = 9f;
            foreach (var a in held) Input.ActionPress(a);
            for (int i = 0; i < frames; i++) { await Frames(1); if (motor.IsBracing) nearest = Mathf.Min(nearest, -16f - _player.GlobalPosition.Z); }
            foreach (var a in held) Input.ActionRelease(a);
            return nearest;
        }
        Vector3 start = new(-16f, 0.05f, -24f);
        string runs = "", sprints = "";
        foreach (int rating in new[] { 1, 8, 14, 20 })
        {
            float gap = await At(start, Mathf.Pi, rating, 200, "forward");
            if (braced != 1 || crashed != 0 || gap is < 0.3f or > 0.6f) runs += $" {rating}: {braced} stops, {crashed} crashes, {gap:0.00} m;";
            await At(start, Mathf.Pi, rating, 170, "forward", "sprint");
            bool down = motor.IsRagdolling || motor.IsFallen;
            if (crashed != 1 || !down) sprints += $" {rating}: {crashed} crashes, down {down};";
            await Until(() => !motor.IsRagdolling && !motor.IsFallen, 500);
            if (motor.IsRagdolling || motor.IsFallen) sprints += $" {rating} stays down;";
        }
        Check("Running into a wall stops at arm's length", runs == "", runs == "" ? "agility 1 to 20" : runs);
        Check("Sprinting into a wall crashes, then gets up", sprints == "", sprints == "" ? "agility 1 to 20" : sprints);
        await At(start, Mathf.Pi, 8, 110, "forward", "walk");
        Check("Walking up to a wall does neither", braced == 0 && crashed == 0, "nothing");
        await At(new Vector3(31f, 0.05f, 16f), -0.35f, 8, 90, "forward", "sprint");
        Check("Sprinting along a wall at a slant does neither", braced == 0 && crashed == 0 && !motor.IsRagdolling, "slides along");
        motor.CrashIntoWalls = false;
        await At(start, Mathf.Pi, 8, 120, "forward", "sprint");
        motor.CrashIntoWalls = true;
        Check("Crashing can be turned off", crashed == 0 && !motor.IsRagdolling, "stands");
        motor.Braced -= onBrace;
        motor.Crashed -= onCrash;
    }

    private async Task WallSpinAndClimb()
    {
        var motor = _player.Motor;
        var plain = await RunUpWall(8);
        Check("No wall climb at agility 8", !plain.climbed && !plain.onTop, $"{plain.peak:0.0} m");
        var climb = await RunUpWall(16);
        Check("Runs up a 4 m wall at agility 16", climb.climbed && climb.onTop, $"rose {climb.peak:0.0} m, on top");

        async Task<bool> Spin(int rating)
        {
            await Place(new Vector3(31.25f, 0.05f, 16f), rating);
            Input.ActionPress("forward");
            Input.ActionPress("freerun");
            await Frames(25);
            await Tap("jump");
            await Frames(1);
            Input.ActionRelease("forward");
            Input.ActionRelease("freerun");
            return motor.IsFlipping && motor.Flip == FlipKind.WallSpin;
        }
        bool spun = await Spin(12);
        for (int i = 0; i < 100 && motor.IsFlipping; i++) await Frames(1);
        await Frames(30);
        Check("Wallspin at agility 12", spun && _player.IsOnFloor() && Mathf.Abs(_player.GlobalPosition.X - 31.3f) < 0.3f, "along the wall");
        Check("No wallspin at agility 11", !await Spin(11), "jumps");
        Check("Stands level after a wallspin", Mathf.Abs(_player.Visual.Rotation.Z) < 0.1f, $"{_player.Visual.Rotation.Z:0.00} rad");
        await Frames(60);
    }

    private async Task Precision()
    {
        var motor = _player.Motor;
        async Task<bool> JumpTo(Vector3 target)
        {
            Input.ActionPress("forward");
            await Tap("jump");
            await Frames(1);
            bool started = motor.IsPrecisionJumping;
            for (int i = 0; i < 90 && motor.IsPrecisionJumping; i++) await Frames(1);
            Input.ActionRelease("forward");
            await Frames(25);
            return started && _player.IsOnFloor() && _player.GlobalPosition.DistanceTo(target) < 0.15f;
        }
        await Place(new Vector3(-35.3f, 1.05f, -34f), 10, -Mathf.Pi / 2f);
        await Frames(10);
        bool one = await JumpTo(new Vector3(-33.2f, 1f, -34f));
        Check("Precision jump to a post, without a run-up", one && motor.IsBalancing, $"{_player.GlobalPosition}");
        bool two = await JumpTo(new Vector3(-31.2f, 1.2f, -33.6f));
        Check("Next post, off to the side and higher", two, $"{_player.GlobalPosition}");
        bool three = await JumpTo(new Vector3(-29.2f, 1f, -34.2f));
        bool beam = await JumpTo(new Vector3(-27f, 1f, -34f));
        Check("Feet together on a small top", _player.Animator.Current == "feet_together", _player.Animator.Current);
        Check("On to the end of a beam", three && beam && motor.IsBalancing, $"{_player.GlobalPosition}");
        await Place(new Vector3(-35.3f, 1.05f, -34f), 7, -Mathf.Pi / 2f);
        await Frames(10);
        Check("No precision jump at agility 7", !await JumpTo(new Vector3(-33.2f, 1f, -34f)), "plain jump");
        await Place(new Vector3(20f, 0.05f, 20f), 10);
        await Frames(10);
        await Tap("jump");
        await Frames(1);
        Check("Jumps stay plain with no small target", !motor.IsPrecisionJumping && !_player.IsOnFloor(), "jump");
        await Frames(60);
    }

    // Walks the 10 m beam from x = -34 to -24 at z = -37.5. counter: steer against the lean.
    private async Task<(bool across, bool lost, float drift)> WalkBeam(int rating, bool counter, ulong seed)
    {
        var motor = _player.Motor;
        bool lost = false;
        Action onLost = () => lost = true;
        motor.BalanceLost += onLost;
        motor.Rng.Seed = seed;
        await Place(new Vector3(-33.6f, 1.05f, -37.5f), rating, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        float drift = 0f;
        for (int i = 0; i < 1100 && !lost && _player.GlobalPosition.X < -23.5f; i++)
        {
            await Frames(1);
            if (motor.IsBalancing && _player.GlobalPosition.X > -33f) drift = Mathf.Max(drift, Mathf.Abs(_player.GlobalPosition.Z + 37.5f));
            if (!counter) continue;
            float right = motor.Lean * motor.BeamSide.Dot(_player.GlobalBasis.X); // lean toward the player's right
            Input.ActionRelease("left");
            Input.ActionRelease("right");
            if (motor.IsBalancing && Mathf.Abs(right) > 0.25f) Input.ActionPress(right > 0f ? "left" : "right");
        }
        foreach (var a in new[] { "forward", "left", "right" }) Input.ActionRelease(a);
        motor.BalanceLost -= onLost;
        return (_player.GlobalPosition.X >= -23.6f && _player.GlobalPosition.Y > 0.9f, lost, drift);
    }

    private async Task Balance()
    {
        var motor = _player.Motor;
        bool clumsy = motor.ClumsyMovement;
        motor.ClumsyMovement = true;
        var steady = await WalkBeam(10, true, 1);
        Check("Agility 10 walks a beam by steering against the lean", steady.across && steady.drift < 0.1f, $"{steady.drift:0.00} m off centre");
        int slipped = 0;
        for (ulong seed = 1; seed <= 4; seed++) { if ((await WalkBeam(10, false, seed)).lost) slipped++; }
        Check("and comes off if it doesn't", slipped >= 3, $"{slipped} of 4");
        for (int i = 0; i < 60 && !_player.IsOnFloor(); i++) await Frames(1);
        Check("but lands on its feet", !motor.IsFallen, "standing");
        await Place(new Vector3(-30f, 1.05f, -37.5f), 10, -Mathf.Pi / 2f);
        float swung = 0f;
        for (int i = 0; i < 600; i++) { await Frames(1); swung = Mathf.Max(swung, Mathf.Abs(motor.Lean)); }
        Check("Standing still on a beam it steadies itself", motor.IsBalancing && swung < 0.35f && _player.Animator.Current == "beam_idle", $"leans {swung:0.00}");
        int fell = 0;
        for (ulong seed = 1; seed <= 4; seed++) { if ((await WalkBeam(2, false, seed)).lost) fell++; }
        await Frames(20);
        Check("Agility 2 topples if left alone", fell >= 3, $"{fell} of 4");
        for (int i = 0; i < 60 && !motor.IsFallen; i++) await Frames(1);
        Check("and falls over on landing", motor.IsFallen, "down");
        int kept = 0;
        for (ulong seed = 1; seed <= 2; seed++) { if ((await WalkBeam(3, true, seed)).across) kept++; }
        Check("Countering the lean keeps agility 3 on", kept == 2, $"{kept} of 2, ended at {_player.GlobalPosition}");
        motor.ClumsyMovement = clumsy;

        await Place(new Vector3(-30f, 1.05f, -37.5f), 12, -Mathf.Pi / 2f);
        await Frames(20);
        bool on = motor.IsBalancing;
        await Hold("left", 60);
        await Frames(30);
        Check("Holding sideways steps off", on && _player.GlobalPosition.Y < 0.2f && !motor.IsFallen, "stepped down");
        await Place(new Vector3(20f, 0.05f, 20f), 12);
        await Frames(10);
        Check("Open floor isn't a beam", !motor.IsBalancing, "no");
    }

    private async Task Crouch()
    {
        var motor = _player.Motor;
        await Place(new Vector3(-35f, 0.05f, -28f), 1, -Mathf.Pi / 2f);
        await Frames(5);
        await Tap("slide");
        await Frames(20);
        bool down = motor.IsCrouching && !motor.IsCrawling;
        Input.ActionPress("forward");
        bool crouchedUnder = false, crawled = false, roseAgain = false;
        for (int i = 0; i < 900 && _player.GlobalPosition.X < -23.4f; i++)
        {
            await Frames(1);
            float x = _player.GlobalPosition.X;
            if (x is > -31.5f and < -30.5f) crouchedUnder = !motor.IsCrawling;
            if (x is > -26.5f and < -25.5f)
            {
                crawled = motor.IsCrawling;
                if (i % 10 == 0) await Tap("jump"); // can't stand up in here
            }
            if (x > -23.8f) roseAgain = motor.IsCrouching && !motor.IsCrawling;
        }
        Input.ActionRelease("forward");
        Check("Crouches through a 1.2 m gap", down && crouchedUnder, "at agility 1");
        Check("Crawls through a 0.8 m gap", crawled && roseAgain && _player.GlobalPosition.X > -23.5f, $"x {_player.GlobalPosition.X:0.0}");
        await Tap("slide");
        await Frames(5);
        Check("Stands up again", !motor.IsCrouching && Mathf.IsEqualApprox(((CapsuleShape3D)motor.Collider.Shape).Height, 1.8f), "standing");
    }

    private async Task Prone()
    {
        var motor = _player.Motor;
        float Height() => ((CapsuleShape3D)motor.Collider.Shape).Height;
        await Place(new Vector3(20f, 0.05f, 20f), 8);
        await Frames(5);
        await Tap("prone");
        await Frames(3);
        bool prone = motor.IsProne && motor.IsCrawling && Height() < 0.85f;
        Input.ActionPress("forward");
        await Frames(60);
        float crawl = FlatSpeed();
        Input.ActionRelease("forward");
        await Tap("slide");
        await Frames(3);
        bool crouched = motor.IsCrouching && !motor.IsProne && !motor.IsCrawling;
        await Tap("prone");
        await Frames(3);
        bool again = motor.IsProne;
        await Tap("jump");
        await Frames(3);
        Check("Prone, crawl, crouch, prone, stand", prone && crawl is > 0.5f and < 1.5f && crouched && again && !motor.IsCrouching && Height() > 1.7f && _player.IsOnFloor(), $"crawls at {crawl:0.0} m/s");

        await Until(() => !motor.IsRising, 90);
        await Hold("slide", 40);
        bool held = motor.IsProne;
        await Tap("prone");
        await Frames(3);
        Check("Holding slide goes prone, prone again stands", held && !motor.IsCrouching, "held 0.7 s");

        Input.ActionPress("forward");
        await Frames(50);
        float from = FlatSpeed();
        await Tap("prone");
        await Frames(4);
        float skid = FlatSpeed();
        await Frames(60);
        Input.ActionRelease("forward");
        Check("Dropping prone from a run slows smoothly", motor.IsProne && skid > from * 0.6f && FlatSpeed() < 1.5f, $"{from:0.0}, {skid:0.0}, {FlatSpeed():0.0} m/s");

        await Place(new Vector3(-33.5f, 0.05f, -28f), 8, -Mathf.Pi / 2f);
        await Tap("prone");
        Input.ActionPress("forward");
        for (int i = 0; i < 300 && _player.GlobalPosition.X < -31f; i++) await Frames(1);
        Input.ActionRelease("forward");
        await Tap("jump");
        await Frames(3);
        Check("Rises only as far as there is room", motor.IsCrouching && !motor.IsProne && !motor.IsCrawling, "crouches in the 1.2 m gap");
    }

    private async Task NoMagic()
    {
        var motor = _player.Motor;
        int bursts = 0;
        Action<Vector3> onBurst = _ => bursts++;
        motor.MagicBurst += onBurst;
        motor.AllowMagic = false;
        float dash = await Dash(20);
        var (far, runs) = await WallRun(20, false);
        var (_, chain) = await WallRun(20, true);
        await Place(new Vector3(10.65f, 4f, -10f), 20, Mathf.Pi / 2f);
        int kicks = 0;
        Action onKick = () => kicks++;
        motor.WallKicked += onKick;
        Input.ActionPress("forward");
        for (int i = 0; i < 100 && !_player.IsOnFloor(); i++) { await Tap("jump"); await Frames(1); }
        Input.ActionRelease("forward");
        motor.WallKicked -= onKick;
        var row = motor.Row;
        Check("Magic off stops magic moves", bursts == 0 && dash > 7f && row.AirDashes == 1, $"{bursts} bursts, {dash:0.0} m/s");
        Check("Magic off keeps the human part", runs == 1 && far > 4f && chain == 1 && kicks >= 2 && row.WallKicks == 2 && row.LedgeJumpReach < 1.91f, $"{far:0.0} m wall run, {kicks} kicks");
        motor.AllowMagic = true;
        await AirDashes(20, 2);
        Check("Magic back on", bursts == 1, $"{bursts} burst on the second air dash");
        motor.MagicBurst -= onBurst;
    }

    private async Task Pause()
    {
        var menu = GetNode<PauseMenu>("ParkourTest/PauseMenu");
        await Place(new Vector3(20f, 3f, 20f), 10);
        void Escape(bool down) => Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = Key.Escape, Keycode = Key.Escape, Pressed = down });
        Escape(true);
        await Frames(3);
        Escape(false);
        Vector3 at = _player.GlobalPosition;
        await Frames(20);
        Check("Escape pauses", menu.Visible && GetTree().Paused && _player.GlobalPosition == at, "frozen in the air");
        string keys = menu.MovesText;
        Check("Moves list shows keys and unlocks", keys.Contains("Hold C, or Z") && keys.Contains("Agility 14") && !keys.Contains("{") && !keys.Contains("not bound"), $"{MoveList.All.Length} moves");
        async Task Down(int times) { for (int i = 0; i < times; i++) await Button(JoyButton.DpadDown); }
        string Lit() => (GetViewport().GuiGetFocusOwner() as Button)?.Text;
        async Task ToGroup(string name) { for (int i = 0; i < 20 && Lit() != name; i++) await Button(JoyButton.DpadDown); }     // by label, however many come before it
        async Task ToRow(string name) { for (int i = 0; i < 40 && Lit() != name; i++) await Button(JoyButton.DpadDown); }
        await ToGroup("Movement");
        await Button(JoyButton.DpadRight);
        await ToRow("Magic moves");
        await Button(JoyButton.A);
        string pad = menu.MovesText;
        Check("Gamepad toggles magic in the menu", !_player.Motor.AllowMagic && pad.Contains("Hold A. A rises") && !pad.Contains("not bound"), "off, gamepad buttons shown");
        await Button(JoyButton.A);
        await Button(JoyButton.B);
        string back = Lit();
        await Button(JoyButton.RightShoulder);
        string next = Lit();
        await Button(JoyButton.A);
        string first = Lit();
        await Button(JoyButton.LeftShoulder);
        Check("B goes back to the categories, LB and RB turn them", menu.Visible && back == "Movement" && next == "Combat" && first == "Infinite knives" && Lit() == "Stamina", $"{back}, {next}, {first}, {Lit()}");
        await Button(JoyButton.B);
        await Button(JoyButton.B);
        await Frames(2);
        Check("B closes the menu", !menu.Visible && !GetTree().Paused && _player.Motor.AllowMagic && !_player.Motor.IsCrouching, "running again");
        await Button(JoyButton.Start);
        bool open = menu.Visible;
        await Button(JoyButton.A);
        await Frames(2);
        Check("Start opens it, A resumes without jumping", open && !menu.Visible && _player.Velocity.Y <= 0f, "resumed");

        // Wrap-around, categories, folds, contextual class rows, volume sliders
        await Button(JoyButton.Start);
        string top = Lit();
        await Button(JoyButton.DpadUp);
        string wrappedUp = Lit();
        await Button(JoyButton.DpadDown);
        Check("Menu wraps up from Resume to Quit and back", top == "Resume" && wrappedUp == "Quit" && Lit() == "Resume", $"{top}, {wrappedUp}, {Lit()}");
        await ToGroup("Movement");
        await Button(JoyButton.DpadRight);
        string firstRow = Lit();
        await Button(JoyButton.DpadUp);
        string lastRow = Lit();
        await Button(JoyButton.DpadDown);
        Check("Rows wrap from first to last and back", firstRow == "Stamina" && lastRow.StartsWith("Advanced") && Lit() == "Stamina", $"{firstRow}, {lastRow}, {Lit()}");
        var entries = menu.FindChildren("*", "Button", true, false).Cast<Button>().Select(x => x.Text).ToArray();
        Check("Six categories on the left", new[] { "Movement", "Combat", "Classes", "World", "Practice", "System" }.All(entries.Contains)
            && !entries.Contains("Skills") || entries.Contains("Skills"), string.Join(",", entries.Where(e => new[] { "Movement", "Combat", "Classes", "World", "Practice", "System" }.Contains(e))));
        // Every old group is still there as a heading, and old rows are still reachable somewhere
        var headings = menu.FindChildren("*", "Button", true, false).Cast<Button>().Select(x => x.Text).ToHashSet();
        string[] groups = ["Movement", "Skills", "Combat", "Shields", "Body parts", "Capoeirista", "Hit impact", "Flying moves", "Enemies", "Allies", "Props", "Gunslinger", "Boxing and clinch", "Stats", "Camera and screen", "Sound", "Training map", "Practice", "Duelist", "Campaign", "Timed trials", "Buttons"];
        var labels = menu.FindChildren("*", "Label", true, false).Cast<Label>().Select(x => x.Text).ToArray();
        string[] rows = ["Stamina", "Magic moves", "Infinite knives", "Health for each body part", "Hits have impact", "Practice enemies", "Allies", "Things to grab and break", "Camera shake and rumble", "Movement sounds", "Hall ambience", "Slow motion button", "Start the tavern campaign"];
        Check("Every old group and its rows are still in the menu", groups.All(headings.Contains) && rows.All(r => headings.Contains(r) || labels.Any(l => l.StartsWith(r))),
            string.Join(",", groups.Where(g => !headings.Contains(g)).Concat(rows.Where(r => !headings.Contains(r) && !labels.Any(l => l.StartsWith(r))))));
        // Advanced fold: staff vault sliders start folded, expand on press
        var staffLabel = menu.FindChildren("*", "Label", true, false).Cast<Label>().First(l => l.Text.StartsWith("Staff vault height"));
        var advancedBox = staffLabel.GetParent().GetParent() as Control;
        bool folded = !advancedBox.Visible;
        var advancedButton = advancedBox.GetParent().GetChildren().OfType<Button>().First(x => x.Text.StartsWith("Advanced"));
        advancedButton.EmitSignal(BaseButton.SignalName.Pressed);
        Check("Advanced fold expands the tuning sliders", folded && advancedBox.Visible, advancedButton.Text);
        advancedButton.EmitSignal(BaseButton.SignalName.Pressed);
        // Contextual: no class, so Shields is hidden until Other classes opens
        var shields = menu.FindChildren("*", "Button", true, false).Cast<Button>().First(x => x.Text == "Shields");
        var shieldsBox = shields.GetParent() as Control;
        bool hidden = !shieldsBox.Visible;
        var other = menu.FindChildren("*", "Button", true, false).Cast<Button>().First(x => x.Text.StartsWith("Other classes"));
        other.EmitSignal(BaseButton.SignalName.Pressed);
        Check("Other classes reaches non-current class tuning", hidden && shieldsBox.Visible, other.Text);
        other.EmitSignal(BaseButton.SignalName.Pressed);
        // Volume: defaults, slider to bus, mute at 0, persistence
        string savedPath = AudioBuses.SettingsPath;
        AudioBuses.SettingsPath = "user://audio_test.cfg";
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(AudioBuses.SettingsPath));
        AudioBuses.Reload();
        bool defaults = AudioBuses.Percent(AudioBuses.Master) == 75f && AudioBuses.All.Skip(1).All(bus => AudioBuses.Percent(bus) == 100f);
        var master = menu.FindChildren("*", "HSlider", true, false).Cast<HSlider>()
            .Single(x => ((x.GetParent().GetChild(0) as Label)?.Text ?? "").StartsWith("Master volume"));
        master.Value = 0;
        bool muted = AudioServer.IsBusMute(AudioServer.GetBusIndex(AudioBuses.Master));
        master.Value = 40;
        AudioBuses.Reload();
        bool kept = AudioBuses.Percent(AudioBuses.Master) == 40f && Mathf.Abs(AudioServer.GetBusVolumeDb(AudioServer.GetBusIndex(AudioBuses.Master)) - Mathf.LinearToDb(0.4f)) < 0.01f;
        Check("Volume sliders drive buses, mute at 0, and persist", defaults && muted && kept, $"defaults {defaults}, muted {muted}, kept {kept}");
        DirAccess.RemoveAbsolute(ProjectSettings.GlobalizePath(AudioBuses.SettingsPath));
        AudioBuses.SettingsPath = savedPath;
        AudioBuses.Reload();
        menu.Close();
        await Frames(2);

        // Pick a station and the slow motion speed, by gamepad
        GetNode<TestStations>("ParkourTest/Stations").Go(0);
        await Button(JoyButton.Start);
        await ToGroup("Practice");
        for (int i = 0; i < 4; i++) await Button(JoyButton.DpadRight);
        await Button(JoyButton.A); // straight from the slider
        await Frames(3);
        var third = TestStations.All[3];
        Check("Picks a test station in the menu", !menu.Visible && _player.Motor.Row.Rating == third.Rating && _player.GlobalPosition.DistanceTo(third.Position) < 0.3f, third.Title);
        await Button(JoyButton.Start);
        await ToGroup("Practice");
        await Button(JoyButton.A);
        // Down to the slow motion speed slider, found by its label
        for (int i = 0; i < 10; i++)
        {
            var owner = GetViewport().GuiGetFocusOwner() as Control;
            string label = (owner?.GetParent()?.GetChild(0) as Label)?.Text ?? "";
            if (label.StartsWith("Slow motion speed")) break;
            await Button(JoyButton.DpadDown);
        }
        for (int i = 0; i < 3; i++) await Button(JoyButton.DpadRight);
        await Button(JoyButton.Start);
        await Tap("slowmo");
        await Frames(40);
        double slow = Engine.TimeScale;
        await Tap("slowmo");
        await Frames(40);
        Check("Slow motion speed can be set", Mathf.Abs(slow - 0.5) < 0.01 && Engine.TimeScale == 1.0, $"{slow:0.00}");
        _player.SlowMotion.Scale = 0.35f;

        // Every switch: flipped, it stays so the next time the menu opens
        var stuck = new List<string>();
        var switches = menu.FindChildren("*", "CheckButton", true, false).Cast<CheckButton>().ToArray();
        foreach (var one in switches)
        {
            menu.Open();
            bool was = one.ButtonPressed;
            one.ButtonPressed = !was;
            menu.Close();
            menu.Open();
            if (one.ButtonPressed == was) stuck.Add(one.Text);
            one.ButtonPressed = was;
            menu.Close();
        }
        Check("Every switch in the menu works", stuck.Count == 0, stuck.Count == 0 ? $"{switches.Length} switches" : string.Join(", ", stuck));
    }

    private async Task AutoVault()
    {
        var motor = _player.Motor;
        Check("Auto vault is off by default", !motor.AutoVault, "off");
        motor.AutoVault = true;
        async Task<int> RunThrough(int rating)
        {
            int vaults = 0;
            Action onVault = () => vaults++;
            motor.VaultStarted += onVault;
            await Place(new Vector3(-32f, 0.05f, 26f), rating, -Mathf.Pi / 2f);
            Input.ActionPress("forward");
            await Frames(330);
            Input.ActionRelease("forward");
            motor.VaultStarted -= onVault;
            return vaults;
        }
        int agile = await RunThrough(12);
        float x = _player.GlobalPosition.X;
        int normal = await RunThrough(11);
        motor.AutoVault = false;
        int off = await RunThrough(12);
        motor.AutoVault = false;
        Check("Vaults without jumping in the default mode, whatever the agility", agile == 4 && x > -6f && normal == 4 && off == 0, $"{agile} at 12, {normal} at 11, {off} turned off");
    }

    // Fires while a move is under way and reports whether the shot hit the target straight ahead
    private async Task<bool> ShootDuring(Func<Task> move, Func<bool> under, int rating = 16)
    {
        var target = GetNode<Target>("ParkourTest/Course/Target_1");
        for (int i = 0; i < 260 && target.IsDown; i++) await Frames(1);
        await Place(new Vector3(12f, 0.05f, 36f), rating, -Mathf.Pi / 2f);
        await Until(() => _player.IsOnFloor(), 20);
        await move();
        for (int i = 0; i < 90 && !under(); i++) await Frames(1);
        // Look at the target the way a player would
        Vector3 to = target.GlobalPosition + Vector3.Up * 0.9f - _player.Camera.Camera.GlobalPosition;
        _player.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
        int fired = 0, before = target.Hits;
        bool during = false;
        Action onFire = () => { fired++; during = under(); };
        _player.Weapons.Fired += onFire;
        for (int i = 0; i < 20 && fired == 0; i++)
        {
            to = target.GlobalPosition + Vector3.Up * 0.9f - _player.Camera.Camera.GlobalPosition;
            _player.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
            _player.Camera.ResetPitch();
            _player.Camera.AddPitch(Mathf.Asin(to.Normalized().Y));
            if (i == 1) await Tap("attack"); else await Frames(1);
        }
        _player.Weapons.Fired -= onFire;
        return fired == 1 && during && target.Hits == before + 1;
    }

    private async Task Pistol()
    {
        var (motor, weapons) = (_player.Motor, _player.Weapons);
        await Place(new Vector3(12f, 0.05f, 36f), 16, -Mathf.Pi / 2f);
        await Tap("pistol");
        await Frames(3);
        Check("Draws the pistol", weapons.Current == Weapon.Pistol && weapons.IsShown, $"{weapons.Ammo} rounds");
        async Task Run() { Input.ActionPress("forward"); await Frames(12); }
        string missed = "";
        async Task Try(string name, Func<Task> move, Func<bool> under) { if (!await ShootDuring(move, under)) missed += name + ", "; }
        await Try("standing", () => Frames(1), () => true);
        await Try("running", Run, () => true);
        await Try("jumping", () => Tap("jump"), () => !_player.IsOnFloor());
        await Try("sliding", async () => { Input.ActionPress("forward"); await Frames(30); await Tap("slide"); }, () => motor.IsSliding);
        await Try("crouching", () => Tap("slide"), () => motor.IsCrouching);
        await Try("prone", () => Tap("prone"), () => motor.IsProne);
        await Try("flipping", () => Tap("flip"), () => motor.IsFlipping);
        Check("Shoots and hits in every move", missed == "", missed == "" ? "standing, running, jumping, sliding, crouching, prone, flipping" : "missed: " + missed);

        int shots = 0;
        Action onFire = () => shots++;
        weapons.Fired += onFire;
        await Place(new Vector3(20f, 8f, 20f), 16);
        Input.ActionPress("ragdoll");
        await Frames(10);
        await Tap("attack");
        await Frames(15);
        Check("Fires while limp", shots == 1 && motor.IsRagdolling, $"{shots} shots, limp {motor.IsRagdolling}, {weapons.Current}, {weapons.Ammo} rounds, raised {weapons.IsRaised}, usable {weapons.CanUse}");
        await Place(new Vector3(-1f, 0.05f, -20f), 12);
        await Frames(5);
        Input.ActionPress("forward");
        await Frames(10);
        await Tap("jump");
        for (int i = 0; i < 90 && !motor.IsHanging; i++) await Frames(1);
        Input.ActionRelease("forward");
        await Frames(15);
        shots = 0;
        await Tap("attack");
        await Frames(15);
        Check("Fires one-handed from a ledge", shots == 1 && motor.IsHanging, "hanging");
        await Place(new Vector3(31.3f, 1.5f, 14f), 20);
        _player.Velocity = new Vector3(0f, 2f, -7f);
        Input.ActionPress("forward");
        for (int i = 0; i < 60 && !motor.IsWallRunning; i++) await Frames(1);
        shots = 0;
        await Tap("attack");
        for (int i = 0; i < 20 && shots == 0; i++) await Frames(1);
        Check("Fires during a wall-run", shots == 1 && motor.IsWallRunning, $"{shots} shots");
        await Place(new Vector3(20f, 3f, -34f), 10, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        for (int i = 0; i < 60 && !motor.IsOnPole; i++) await Frames(1);
        Input.ActionRelease("forward");
        shots = 0;
        await Tap("attack");
        for (int i = 0; i < 20 && shots == 0; i++) await Frames(1);
        Check("Fires one-handed from a pole", shots == 1 && motor.IsOnPole, $"{shots} shots");
        weapons.Fired -= onFire;

        // Fires, then slashes, in the middle of each move
        async Task<string> During(Weapon weapon)
        {
            string failed = "";
            bool hit = false;
            Func<bool> under = null;
            Action onUse = () => hit |= under();
            Action<int> onCut = _ => hit |= under();
            weapons.Fired += onUse; weapons.Slashed += onCut;
            async Task Use(string name, Func<Task> start, Func<bool> doing)
            {
                (hit, under) = (false, doing);
                weapons.Restock();
                await Place(new Vector3(20f, 0.05f, 20f), 14);
                await Frames(60); // the last swing is over, and the pistol down
                weapons.Draw(weapon);
                await start();
                for (int i = 0; i < 100 && !doing(); i++) await Frames(1);
                if (!doing()) name += $" (never started, at {_player.GlobalPosition}, floor {_player.IsOnFloor()})";
                await Tap("attack");
                for (int i = 0; i < 25 && !hit; i++) await Frames(1);
                if (!hit) failed += name + ", ";
            }
            async Task Go(Vector3 at, int rating, float yaw, int run) { await Place(at, rating, yaw); await Frames(10); Input.ActionPress("forward"); await Frames(run); }
            const float east = -Mathf.Pi / 2f;
            await Use("mantle", async () => { await Go(new Vector3(-4f, 0.05f, -6.3f), 8, 0f, 0); await Tap("jump"); }, () => motor.IsMantling);
            await Use("ledge climb", async () => { await Go(new Vector3(13f, 0.05f, -18.6f), 12, 0f, 0); await Tap("jump"); for (int i = 0; i < 90 && !motor.IsHanging; i++) await Frames(1); await Frames(20); await Tap("jump"); }, () => motor.IsLedgeClimbing);
            await Use("vault", async () => { await Go(new Vector3(-29f, 0.05f, 26f), 8, east, 0); for (int i = 0; i < 90 && _player.GlobalPosition.X < -26.3f; i++) await Frames(1); await Tap("jump"); }, () => motor.IsVaulting);
            await Use("bar", async () => { await Go(new Vector3(-1.5f, 1.05f, -34f), 12, east, 0); for (int i = 0; i < 90 && _player.GlobalPosition.X < 2.1f; i++) await Frames(1); await Tap("jump"); }, () => motor.IsOnBar);
            await Use("wallspin", async () => { await Go(new Vector3(31.25f, 0.05f, 16f), 12, 0f, 0); motor.FreerunToggle = motor.IsFreerunning = true; await Frames(25); await Tap("jump"); }, () => motor.IsFlipping && motor.Flip == FlipKind.WallSpin);
            await Use("round-off", async () => { await Go(new Vector3(20f, 0.05f, 30f), 14, 0f, 30); await Tap("flip"); }, () => motor.IsFlipping);
            await Use("side aerial", async () => { await Place(new Vector3(20f, 0.05f, 20f), 14); await Frames(3); Input.ActionPress("right"); await Frames(3); await Tap("flip"); }, () => motor.IsFlipping);
            await Use("landing roll", async () => { await Place(new Vector3(20f, 3.5f, 20f), 12); Input.ActionPress("forward"); }, () => motor.IsRolling);
            await Use("wall climb", async () => { await Go(new Vector3(-16f, 0.05f, -21f), 16, Mathf.Pi, 0); for (int i = 0; i < 90 && _player.GlobalPosition.Z < -17f; i++) await Frames(1); await Tap("jump"); }, () => motor.IsWallClimbing);
            await Use("slide", async () => { await Go(new Vector3(20f, 0.05f, 30f), 14, 0f, 30); await Tap("slide"); }, () => motor.IsSliding);
            await Use("wall run", async () => { await Place(new Vector3(31.3f, 1.5f, 14f), 20); _player.Velocity = new Vector3(0f, 2f, -7f); Input.ActionPress("forward"); }, () => motor.IsWallRunning);
            weapons.Fired -= onUse; weapons.Slashed -= onCut;
            motor.IsFreerunning = motor.FreerunToggle = false;
            await Place(new Vector3(20f, 0.05f, 20f), 12);
            return failed;
        }
        const string stunts = "mantle, ledge climb, vault, bar, wallspin, round-off, side aerial, roll, wall climb, slide, wall run";
        string notShot = await During(Weapon.Pistol), notCut = await During(Weapon.Knife);
        Check("Pistol fires in every stunt", notShot == "", notShot == "" ? stunts : "not in: " + notShot);
        Check("Knife slashes in every stunt", notCut == "", notCut == "" ? stunts : "not in: " + notCut);
        weapons.Fired += onFire;
        weapons.Restock();
        weapons.Draw(Weapon.Pistol);
        await Place(new Vector3(12f, 0.05f, 36f), 16, -Mathf.Pi / 2f);
        for (int i = 0; i < 200 && !weapons.IsReloading; i++) { await Tap("attack"); await Frames(3); }
        bool empty = weapons.Ammo == 0;
        await Frames(100);
        Check("Reloads when empty", empty && weapons.Ammo == weapons.MagazineSize, $"{weapons.Ammo} rounds");
        weapons.Fired -= onFire;
        weapons.Draw(Weapon.None);
    }

    private async Task Knife()
    {
        var (motor, weapons) = (_player.Motor, _player.Weapons);
        var target = GetNode<Target>("ParkourTest/Course/Target_2");
        for (int i = 0; i < 260 && target.IsDown; i++) await Frames(1);
        await Place(new Vector3(23.1f, 0.05f, 34f), 14, -Mathf.Pi / 2f);
        weapons.Restock();
        _player.Camera.ResetPitch();
        weapons.Draw(Weapon.Knife);
        var kinds = new System.Collections.Generic.List<int>();
        Action<int> onSlash = kinds.Add;
        weapons.Slashed += onSlash;
        int before = target.Hits;
        for (int i = 0; i < 2; i++) { await Tap("attack"); await Frames(25); }
        int slashed = target.Hits - before;
        bool down = target.IsDown;
        await Tap("attack");
        await Frames(25);
        weapons.Slashed -= onSlash;
        Check("Slashes twice, then stabs", string.Join(",", kinds) == "1,2,3" && slashed == 2 && down, $"{string.Join(",", kinds)}, {slashed} hits");

        async Task ThrowAt(float height)
        {
            Input.ActionPress("aim");
            await Frames(15);
            _player.Camera.ResetPitch();
            _player.Camera.AddPitch(0.01f);
            for (int i = 0; i < 40; i++)
            {
                // The camera sits off to one side, so home in on the spot
                await Frames(1);
                Vector3 eye = _player.Camera.Camera.GlobalPosition, to = new Vector3(33.75f, height, 36f) - eye;
                _player.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
                _player.Camera.ResetPitch();
                _player.Camera.AddPitch(Mathf.Asin(to.Normalized().Y));
            }
            await Tap("attack");
            await Frames(45);
            Input.ActionRelease("aim");
        }
        int stuck = 0;
        Action onStuck = () => stuck++;
        weapons.KnifeStuck += onStuck;
        await Place(new Vector3(30f, 0.05f, 36f), 14, -Mathf.Pi / 2f);
        weapons.Draw(Weapon.Knife);
        await ThrowAt(2.7f);
        await ThrowAt(4.2f);
        weapons.KnifeStuck -= onStuck;
        Check("Thrown knives stick in the wall", stuck == 2 && weapons.Knives == 1, $"{stuck} stuck, {weapons.Knives} left");

        _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
        Input.ActionPress("forward");
        for (int i = 0; i < 200 && _player.GlobalPosition.X < 32.9f; i++) await Frames(1);
        await Tap("jump");
        for (int i = 0; i < 90 && !motor.IsHanging; i++) await Frames(1);
        await Frames(15);
        float first = motor.LedgePoint.Y;
        bool held = motor.IsHanging && motor.HeldHandhold != null;
        await Tap("jump");
        await Frames(50);
        float second = motor.LedgePoint.Y;
        bool higher = motor.IsHanging && motor.HeldHandhold != null && second > first + 1f;
        Check("Climbs from knife to knife", held && higher, $"{first:0.0} m, then {second:0.0} m");
        await Tap("jump");
        for (int i = 0; i < 120 && !(motor.IsHanging && motor.HeldHandhold == null); i++) await Frames(1);
        bool top = motor.IsHanging && motor.LedgePoint.Y > 5.9f;
        Input.ActionRelease("forward");
        await Tap("jump");
        await Frames(120);
        Check("Springs off the last one to the top", top && _player.GlobalPosition.Y > 5.9f, $"{_player.GlobalPosition.Y:0.0} m up");

        await Place(new Vector3(33.1f, 0.05f, 36f), 14, -Mathf.Pi / 2f);
        await Frames(5);
        Input.ActionPress("forward");
        await Tap("jump");
        for (int i = 0; i < 90 && !motor.IsHanging; i++) await Frames(1);
        await Frames(10);
        bool hanging = motor.HeldHandhold != null;
        await Tap("attack");
        await Frames(3);
        Input.ActionRelease("forward");
        Check("Pulling out the knife you hang from drops you", hanging && !motor.IsOnLedge && weapons.Knives == 2, $"{weapons.Knives} knives");
        weapons.Restock();
        weapons.Draw(Weapon.None);
        Check("Restock clears the wall", weapons.Knives == 3, "3 knives");
    }

    // Moves above the character's rating: what fails, and how
    private async Task Attempts()
    {
        var motor = _player.Motor;
        motor.AttemptBeyondSkill = true;
        string failed = "";
        bool limp = false, stumbled = false;
        Action<Maneuver> onFail = move => failed += move + " ";
        Action onLimp = () => limp = true, onStumble = () => stumbled = true;
        motor.MoveFailed += onFail; motor.RagdollStarted += onLimp; motor.Stumbled += onStumble;
        async Task Try(string name, int rating, string move, bool goesLimp, Func<Task> run)
        {
            (failed, limp, stumbled) = ("", false, false);
            await run();
            bool ok = failed.Trim() == move && limp == goesLimp && stumbled != goesLimp;
            Check($"{name} at agility {rating}", ok, $"{(limp ? "ragdoll" : stumbled ? "stumble" : "nothing")}, failed: {failed}");
        }
        async Task Flip(int rating, string hold) { await DoFlip(rating, hold); await Frames(20); }
        await Try("Backflip attempt", 8, "Backflip", true, () => Flip(8, ""));
        await Try("Backflip attempt", 12, "Backflip", true, () => Flip(12, ""));
        await Try("Cartwheel attempt", 1, "Cartwheel", true, () => Flip(1, "right"));
        await Try("Round-off attempt", 8, "RoundOff", true, () => Chain(8, 0f, 0));
        await Try("Wall run attempt", 9, "WallRun", false, async () => { await WallRun(9, false); await Frames(60); });
        await Try("Wall run attempt", 4, "WallRun", true, async () => { await WallRun(4, false); await Frames(60); });
        await Try("Wall kick attempt", 8, "WallKick", false, async () => { await WallKick(8); await Frames(120); });
        await Try("Wall kick attempt", 3, "WallKick", true, async () => { await WallKick(3); await Frames(30); });
        await Try("Slide attempt", 5, "Slide", false, async () => { await Slide(5, 6f); await Frames(30); });
        await Try("Slide attempt", 2, "Slide", true, async () => { await Slide(2, 6f); await Frames(30); });
        await Try("Dash attempt", 10, "Dash", false, async () => { await Dash(10); await Frames(40); });
        await Try("Air dash attempt", 4, "Dash", true, () => AirDashes(4, 1));
        await Place(new Vector3(20f, 0.05f, 20f), 8);
        await Try("Nothing goes wrong by itself", 8, "", false, async () =>
        {
            stumbled = true; // nothing is expected to change this
            await RunSpeed(8);
        });
        motor.MoveFailed -= onFail; motor.RagdollStarted -= onLimp; motor.Stumbled -= onStumble;
        for (int i = 0; i < 400 && (motor.IsRagdolling || motor.IsFallen); i++) await Frames(1);
        motor.AttemptBeyondSkill = false;
    }

    private async Task GripRules()
    {
        var motor = _player.Motor;
        var meter = _player.GetNode<GripMeter>("GripMeter");
        _player.MetersOnScreen = true;   // meters are off by default now; this check is about the meter itself
        motor.LimitedGrip = motor.AttemptBeyondSkill = true;
        async Task<float> HangFor(int rating, float most)
        {
            if (!await Grab(-3f, rating)) return -1f;
            float time = 15f / 60f;
            while (motor.IsHanging && time < most) { await Frames(1); time += 1f / 60f; }
            return time;
        }
        float weak = await HangFor(1, 20f);
        bool limp = motor.IsRagdolling;
        float low = await HangFor(4, 20f), normal = await HangFor(8, 20f);
        Check("Agility decides how long you hang", limp && motor.IsRagdolling && weak is > 1.5f and < 2.3f && low is > 3.5f and < 4.2f && normal is > 9f and < 10f, $"{weak:0.0} s at 1, {low:0.0} s at 4, {normal:0.0} s at 8, then limp");
        float strong = await HangFor(14, 12f);
        Check("Agility 14 hangs on", strong >= 12f && motor.Grip > 0.6f && meter.IsShown, $"grip {motor.Grip * 100f:0}% after 12 s, meter shown");
        float before = motor.Grip;
        await Tap("slide");
        await Frames(120);
        Check("Grip comes back on the ground", motor.Grip > before + 0.2f && !meter.IsShown, $"{before * 100f:0}% to {motor.Grip * 100f:0}%");
        await Place(new Vector3(20f, 3f, -34f), 7, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        for (int i = 0; i < 60 && !motor.IsOnPole; i++) await Frames(1);
        Input.ActionRelease("forward");
        bool on = motor.IsOnPole;
        await Frames(490);
        Check("Grip runs out on a pole too", on && !motor.IsOnPole, "falls off");
        await Place(new Vector3(20f, 0.05f, 20f), 8);
        motor.LimitedGrip = motor.AttemptBeyondSkill = false;
        _player.MetersOnScreen = false;
    }

    private async Task<(float x, float y, float slowest, int steps)> RunLane(int rating, Vector3 from, float toX)
    {
        var motor = _player.Motor;
        int steps = 0;
        Action onStep = () => steps++;
        motor.SteppedUp += onStep;
        await Place(from, rating, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        await Frames(25);
        float slowest = 99f, top = 0f;
        for (int i = 0; i < 240 && _player.GlobalPosition.X < toX; i++)
        {
            float x = _player.GlobalPosition.X;
            await Frames(3);
            slowest = Mathf.Min(slowest, (_player.GlobalPosition.X - x) * 20f);
            top = Mathf.Max(top, _player.GlobalPosition.Y);
        }
        Input.ActionRelease("forward");
        motor.SteppedUp -= onStep;
        return (_player.GlobalPosition.X, top, slowest, steps);
    }

    private async Task StepUps()
    {
        var run = await RunLane(8, new Vector3(8.5f, 0.05f, -28f), 14f);
        Check("Steps up two blocks without slowing", run.steps == 2 && run.y > 0.68f && run.slowest > 3.5f, $"{run.steps} steps, {run.y:0.0} m up, never under {run.slowest:0.0} m/s");
        var low = await RunLane(2, new Vector3(8.5f, 0.05f, -28f), 14f);
        Check("Too high a step at agility 2", low.steps == 1 && low.y is > 0.25f and < 0.4f || low.steps == 0 && low.x < 11f, $"{low.steps} steps, x {low.x:0.0}");
        var stairs = await RunLane(8, new Vector3(15.5f, 0.05f, -22f), 21.3f);
        Check("Runs up stairs", stairs.x >= 21.2f && stairs.y > 0.83f && stairs.slowest > 3f, $"{stairs.y:0.00} m up, never under {stairs.slowest:0.0} m/s");
    }

    // The roll goes the way the body falls, without anything held on landing
    private async Task FallRolls()
    {
        var motor = _player.Motor;
        async Task<string> Fall(Vector3 velocity, bool aiming)
        {
            await Place(new Vector3(20f, 4f, 20f), 10);
            if (aiming) { _player.Weapons.Draw(Weapon.Pistol); Input.ActionPress("aim"); }
            await Frames(2);
            _player.Velocity = velocity;
            motor.CancelAll();
            for (int i = 0; i < 90 && !motor.IsRolling; i++) { _player.Velocity = new Vector3(velocity.X, _player.Velocity.Y, velocity.Z); await Frames(1); }
            Vector3 start = _player.GlobalPosition;
            string kind = motor.IsRolling ? motor.Roll.ToString() : "none";
            for (int i = 0; i < 60 && motor.IsRolling; i++) await Frames(1);
            bool along = (_player.GlobalPosition - start).Normalized().Dot(velocity.Normalized()) > 0.98f;
            Input.ActionRelease("aim");
            _player.Weapons.Draw(Weapon.None);
            return kind + (along ? "" : " the wrong way");
        }
        string back = await Fall(Vector3.Back * 4f, true), left = await Fall(Vector3.Left * 4f, true), right = await Fall(Vector3.Right * 4f, true), ahead = await Fall(Vector3.Forward * 4f, true);
        Check("Rolls the way you fall", (back, left, right, ahead) == ("Back", "Left", "Right", "Forward"), $"{back}, {left}, {right}, {ahead}");
        await Frames(60);
    }

    private async Task Lunges()
    {
        var motor = _player.Motor;
        var seen = new System.Collections.Generic.List<string>();
        void Note(string what) { if (seen.Count == 0 || seen[^1] != what) seen.Add(what); }
        Action onDash = () => Note("dash"), onLunge = () => Note("lunge"), onRoll = () => Note("roll"), onProne = () => Note("prone");
        motor.Dashed += onDash; motor.Lunged += onLunge; motor.Rolled += onRoll; motor.ProneStarted += onProne;
        async Task<string> Run(int dashFor, int slideFrom, int slideFor)
        {
            await Place(new Vector3(20f, 0.05f, 24f), 14);
            await Frames(5);
            seen.Clear();
            for (int i = 0; i < 120; i++)
            {
                if (i == 0) Input.ActionPress("dash");
                if (i == dashFor) Input.ActionRelease("dash");
                if (i == slideFrom) Input.ActionPress("slide");
                if (i == slideFrom + slideFor) Input.ActionRelease("slide");
                await Frames(1);
            }
            return string.Join(" ", seen);
        }
        string tap = await Run(4, -1, 0), held = await Run(18, -1, 0), roll = await Run(60, -1, 0), prone = await Run(60, 14, 30);
        bool lying = motor.IsProne;
        await Tap("jump");
        await Frames(10);
        string through = await Run(50, 42, 40);
        bool still = motor.IsProne;
        await Tap("jump");
        motor.Dashed -= onDash; motor.Lunged -= onLunge; motor.Rolled -= onRoll; motor.ProneStarted -= onProne;
        Check("Holding dash lunges", tap == "dash" && held == "dash lunge", $"tap: {tap}; held: {held}");
        Check("Lunge turns into a roll", roll == "dash lunge roll", roll);
        Check("Lunge and roll turn into prone", prone == "dash lunge prone" && lying && through == "dash lunge roll prone" && still, $"{prone}; {through}");
        await Frames(20);
    }

    private async Task LedgeShooting()
    {
        var (motor, weapons) = (_player.Motor, _player.Weapons);
        var legs = (LooseLegs)_player.Visual.FindChildren("*", "SkeletonModifier3D", true, false).First(n => n is LooseLegs);
        weapons.Restock();
        weapons.Draw(Weapon.Pistol);
        float swing = 0f;
        void Watch() => swing = Mathf.Max(swing, legs.Swing);
        GetTree().ProcessFrame += Watch;
        bool hung = await Grab(-3f, 14);
        await Hold("right", 25);
        GetTree().ProcessFrame -= Watch;
        await Frames(150);
        float still = legs.Swing;
        Check("Legs swing loose on a ledge, then settle", hung && swing is > 0.05f and < 0.6f && still < 0.03f, $"{swing * 100f:0} cm, then {still * 100f:0.0} cm");

        int shots = 0;
        Action onFire = () => shots++;
        weapons.Fired += onFire;
        var sk = weapons.Skeleton;
        int hand = Enumerable.Range(0, sk.GetBoneCount()).First(i => sk.GetBoneName(i).EndsWith("LeftHand"));
        float worst = 0f;
        // Bone poses only include the hand placement while the skeleton is being posed
        Vector3 at = default;
        var ik = (HandIK)sk.GetChildren().First(n => n is HandIK);
        void Read() => at = sk.GlobalTransform * sk.GetBoneGlobalPose(hand).Origin;
        ik.ModificationProcessed += Read;
        Input.ActionPress("aim");
        foreach (float yaw in new[] { 0f, -Mathf.Pi / 2f, Mathf.Pi, Mathf.Pi / 2f })
        {
            _player.Rotation = new Vector3(0f, yaw, 0f);
            await Frames(35);
            await Tap("attack");
            await Frames(10);
            worst = Mathf.Max(worst, Mathf.Abs(at.Y - motor.LedgePoint.Y) + Mathf.Abs((at - motor.LedgePoint).Dot(motor.LedgeNormal)));
        }
        ik.ModificationProcessed -= Read;
        Input.ActionRelease("aim");
        weapons.Fired -= onFire;
        Check("Hangs one-handed and shoots every way", shots == 4 && motor.IsHanging && worst < 0.12f, $"{shots} shots, the other hand within {worst * 100f:0} cm of the edge");

        motor.LimitedGrip = true;
        await Frames(90);      // the pistol is down again
        float from = motor.Grip;
        await Frames(60);
        float two = from - motor.Grip;
        Input.ActionPress("aim");
        await Frames(30);
        from = motor.Grip;
        await Frames(60);
        float one = from - motor.Grip;
        Input.ActionRelease("aim");
        motor.LimitedGrip = false;
        Check("One hand tires faster", one > two * 1.4f, $"{one / two:0.0} times");
        weapons.Draw(Weapon.None);
        await Tap("slide");
        await Frames(40);
    }

    private async Task MovingTargets()
    {
        var weapons = _player.Weapons;
        var spinner = GetNode<SpinnerTarget>("ParkourTest/Course/Spinner");
        var slider = GetNode<Target>("ParkourTest/Course/Slider_2");
        async Task Aim(Func<Vector3> at, int frames)
        {
            for (int i = 0; i < frames; i++)
            {
                Vector3 eye = _player.Camera.Camera.GlobalPosition, to = at() - eye;
                _player.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
                _player.Camera.ResetPitch();
                _player.Camera.AddPitch(Mathf.Asin(to.Normalized().Y));
                await Frames(1);
            }
        }
        await Place(new Vector3(-31f, 0.05f, 34.5f), 14, -Mathf.Pi / 2f);
        weapons.Restock();
        weapons.Draw(Weapon.Pistol);
        Input.ActionPress("aim");
        float moved = 0f;
        for (int i = 0; i < 30; i++)
        {
            Vector3 before = spinner.Paddles[0][0].Centre;
            await Frames(1);
            moved += before.DistanceTo(spinner.Paddles[0][0].Centre);
        }
        for (int k = 0; k < 5; k++)
        {
            var paddle = spinner.Paddles[0][k];
            for (int tries = 0; tries < 6 && !paddle.IsDown; tries++)
            {
                await Aim(() => paddle.Centre, 14);
                Input.ActionPress("attack");
                await Aim(() => paddle.Centre, 2);
                Input.ActionRelease("attack");
                await Aim(() => paddle.Centre, 4);
                if (weapons.Ammo < 2) weapons.Restock();
            }
        }
        int score = spinner.Score[0];
        await Frames(130);
        Check("Spinner: five hits score and reset the wheel", moved > 0.04f && score == 5 && !System.Array.Exists(spinner.Paddles[0], p => p.IsDown), $"score {score}, paddles moved {moved:0.0} m in half a second");
        Input.ActionRelease("aim");

        await Place(new Vector3(-23f, 0.05f, 36f), 14, -Mathf.Pi / 2f);
        float low = 99f, high = -99f;
        for (int i = 0; i < 320; i++) { await Frames(1); low = Mathf.Min(low, slider.GlobalPosition.Z); high = Mathf.Max(high, slider.GlobalPosition.Z); }
        Check("Sliding target", high - low is > 4.8f and < 5.1f, $"travels {high - low:0.0} m");

        weapons.InfiniteKnives = true;
        weapons.Draw(Weapon.Knife);
        int thrown = 0;
        Action onThrow = () => thrown++;
        weapons.KnifeThrown += onThrow;
        await Place(new Vector3(30f, 0.05f, 36f), 14, -Mathf.Pi / 2f);
        Input.ActionPress("aim");
        for (int i = 0; i < 24; i++) { await Tap("attack"); await Frames(40); }
        Input.ActionRelease("aim");
        weapons.KnifeThrown -= onThrow;
        int outThere = _player.GetParent().GetChildren().Count(n => n is ThrownKnife);
        bool plenty = weapons.Knives == 3 && weapons.Current == Weapon.Knife;
        weapons.InfiniteKnives = false;
        weapons.Restock();
        Check("Infinite knives", thrown == 24 && plenty && outThere <= 20, $"{thrown} thrown, {outThere} kept in the world");
        weapons.Draw(Weapon.None);
        await Frames(5);
    }

    private async Task RoundAndSloped()
    {
        var motor = _player.Motor;
        async Task<bool> Over(float x)
        {
            int vaults = 0;
            Action onVault = () => vaults++;
            motor.VaultStarted += onVault;
            await Place(new Vector3(x - 3.6f, 0.05f, -28f), 8, -Mathf.Pi / 2f);
            Input.ActionPress("forward");
            for (int i = 0; i < 120 && _player.GlobalPosition.X < x - 1.4f; i++) await Frames(1);
            await Tap("jump");
            for (int i = 0; i < 90 && _player.GlobalPosition.X < x + 1.2f; i++) await Frames(1);
            Input.ActionRelease("forward");
            motor.VaultStarted -= onVault;
            return vaults == 1 && _player.GlobalPosition.X > x + 1.1f;
        }
        Check("Vaults a round log", await Over(19f), "over");
        Check("Vaults a sloped block", await Over(23f), "over");

        await Place(new Vector3(13f, 0.05f, -18.6f), 12);
        await Frames(10);
        Input.ActionPress("forward");
        await Tap("jump");
        for (int i = 0; i < 70 && !motor.IsHanging; i++) await Frames(1);
        Input.ActionRelease("forward");
        await Frames(15);
        bool hung = motor.IsHanging;
        float worst = 0f;
        for (int i = 0; i < 400; i++)
        {
            // Keep facing the wall, as a player following the curve would
            _player.Rotation = new Vector3(0f, Mathf.Atan2(motor.LedgeNormal.X, motor.LedgeNormal.Z), 0f);
            Input.ActionPress("right");
            await Frames(1);
            worst = Mathf.Max(worst, Mathf.Abs(new Vector2(motor.LedgePoint.X - 13f, motor.LedgePoint.Z + 21.5f).Length() - 2f));
        }
        Input.ActionRelease("right");
        float turned = Mathf.RadToDeg(Mathf.Abs(Vector3.Back.SignedAngleTo(motor.LedgeNormal, Vector3.Up)));
        Check("Shimmies round a curved ledge", hung && motor.IsHanging && turned > 90f && worst < 0.03f, $"{turned:0} degrees round, within {worst * 100f:0.0} cm of the edge");
    }

    // The drawn model must not jerk where one move joins the next
    private async Task Smoothing()
    {
        var (motor, smoother) = (_player.Motor, _player.Smoother);
        // Largest change of the drawn speed within a few ticks of a join
        async Task<(float jerk, float off, float rest)> Measure(bool smooth, Func<Task> run)
        {
            smoother.Enabled = smooth;
            float jerk = 0f, off = 0f;
            Vector3 last = default, speed = default;
            int near = 0, ticks = 0;
            bool was = false;
            void Look()
            {
                bool held = motor.IsMantling || motor.IsOnLedge || motor.IsVaulting;
                Vector3 at = _player.GlobalPosition + smoother.Offset, v = (at - last) * 60f;
                if (held != was) near = 4;
                if (near-- > 0 && ticks > 2) jerk = Mathf.Max(jerk, (v - speed).Length());
                ticks++;
                (was, last, speed) = (held, at, v);
                off = Mathf.Max(off, smoother.Offset.Length());
            }
            var probe = new FrameEnd { Run = Look };
            AddChild(probe);
            await run();
            probe.QueueFree();
            await Frames(90);
            return (jerk, off, smoother.Offset.Length());
        }
        foreach (var (name, run) in new (string, Func<Task>)[] { ("ledge grab", () => Grab(-3f, 8)), ("mantle", () => Mantle(2f, 8)), ("vault", () => Vault(8, -25f)) })
        {
            var raw = await Measure(false, run);
            var soft = await Measure(true, run);
            float most = name == "vault" ? 0.9f : 0.7f; // a vault already keeps most of its speed
            Check($"Smooth join: {name}", soft.jerk < raw.jerk * most && raw.off == 0f && soft.off < 0.36f && soft.rest < 0.005f,
                $"speed jumps by {raw.jerk:0.0} m/s without, {soft.jerk:0.0} with; at most {soft.off * 100f:0} cm from the body, {soft.rest * 100f:0.0} at rest");
        }
        smoother.Enabled = true;
    }

    // Runs after everything else has been placed for the frame, so it sees what is drawn
    private partial class FrameEnd : Node
    {
        public Action Run;
        public override void _Ready() => ProcessPriority = 1000;
        public override void _Process(double delta) => Run();
    }

    private async Task Slow()
    {
        await Place(new Vector3(20f, 0.05f, 20f), 8);
        await Tap("slowmo");
        await Frames(40);
        double slow = Engine.TimeScale;
        await Tap("slowmo");
        await Frames(40);
        double back = Engine.TimeScale;
        await Tap("slowmo");
        await Frames(40);
        _player.SlowMotion.Allowed = false;
        await Frames(40);
        await Tap("slowmo");
        await Frames(20);
        double off = Engine.TimeScale;
        _player.SlowMotion.Allowed = true;
        Check("Slow motion on and off", Mathf.Abs(slow - 0.35) < 0.01 && back == 1.0 && off == 1.0, $"{slow:0.00}, {back:0.00}, {off:0.00} when disabled");
    }

    private async Task Swing()
    {
        var motor = _player.Motor;
        int bars = 0;
        Action onBar = () => bars++;
        motor.BarGrabbed += onBar;
        async Task Run(int rating)
        {
            bars = 0;
            await Place(new Vector3(-1.5f, 1.05f, -34f), rating, -Mathf.Pi / 2f);
            await Frames(5);
            Input.ActionPress("forward");
            for (int i = 0; i < 90 && _player.GlobalPosition.X < 2.1f; i++) await Frames(1);
            await Tap("jump");
            float last = 0f;
            for (int i = 0; i < 900 && !(i > 60 && _player.IsOnFloor()); i++)
            {
                await Frames(1);
                // Let go on the way up in front, once swinging high enough
                if (motor.IsOnBar && motor.SwingAngle > 0.75f && motor.SwingAngle > last) await Tap("jump");
                last = motor.SwingAngle;
            }
            Input.ActionRelease("forward");
        }
        await Run(7);
        Check("No bar swing at agility 7", bars == 0, "misses");
        await Run(8);
        int normal = bars;
        await Run(12);
        Check("Swings from bar to bar and lands", bars == 3 && _player.GlobalPosition.X > 12.5f && _player.GlobalPosition.Y > 0.9f, $"{bars} bars, x {_player.GlobalPosition.X:0.0}, {normal} at agility 8");
        motor.BarGrabbed -= onBar;
    }

    private async Task Pole()
    {
        var motor = _player.Motor;
        await Place(new Vector3(18.5f, 0.05f, -34f), 10, -Mathf.Pi / 2f);
        await Frames(5);
        Input.ActionPress("forward");
        await Frames(6);
        await Tap("jump");
        for (int i = 0; i < 60 && !motor.IsOnPole; i++) await Frames(1);
        bool on = motor.IsOnPole;
        await Frames(260);
        float high = _player.GlobalPosition.Y;
        Input.ActionRelease("forward");
        Check("Climbs a pole to the top", on && motor.IsOnPole && high > 4.2f && high < 4.5f, $"{high:0.0} m");
        await Hold("right", 95);
        float round = _player.GlobalPosition.X;
        Input.ActionPress("forward");
        await Tap("jump");
        for (int i = 0; i < 90 && !_player.IsOnFloor(); i++) { await Frames(1); if (_player.GlobalPosition.X > 23f) Input.ActionRelease("forward"); }
        Input.ActionRelease("forward");
        await Frames(5);
        Check("Goes round it and leaps to the platform", round > 20.6f && _player.GlobalPosition.Y > 3.9f, $"{_player.GlobalPosition}");

        await Place(new Vector3(20f, 3f, -34f), 10, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        await Frames(4);
        Input.ActionRelease("forward");
        on = motor.IsOnPole;
        await Tap("slide");
        await Frames(75);
        Check("Slides down a pole", on && !motor.IsOnPole && _player.IsOnFloor(), "at the bottom");
    }

    private async Task MomentumRules()
    {
        var motor = _player.Motor;
        await Place(new Vector3(-32f, 0.05f, 26f), 12, -Mathf.Pi / 2f);
        await Frames(5);
        Input.ActionPress("forward");
        await Frames(30);
        float before = FlatSpeed();
        foreach (float x in new[] { -25f, -19f, -13f })
        {
            for (int i = 0; i < 120 && _player.GlobalPosition.X < x - 1.3f; i++) await Frames(1);
            await Tap("jump");
            await Frames(40);
        }
        float built = motor.Momentum, after = FlatSpeed();
        Check("Clean vaults build momentum and speed", built > 0.4f && after > before * 1.03f, $"{built:0.00}, {before:0.0} to {after:0.0} m/s");
        Input.ActionRelease("forward");
        await Frames(150);
        Check("Stopping loses it", motor.Momentum < 0.05f, $"{motor.Momentum:0.00}");
    }

    // Lets go high up, spinning, holding one action. Returns the average spin once the pose is reached.
    private async Task<float> SpinWhile(string hold)
    {
        var motor = _player.Motor;
        await Place(new Vector3(20f, 40f, 20f), 10);
        _player.Velocity = Vector3.Zero;
        motor.StartRagdoll(new Vector3(-5f, 0f, 0f));
        if (hold != "") Input.ActionPress(hold);
        await Frames(45);
        float sum = 0f;
        for (int i = 0; i < 40; i++) { await Frames(1); sum += motor.Ragdoll.SpinSpeed; }
        if (hold != "") Input.ActionRelease(hold);
        return sum / 40f;
    }

    private async Task Ragdoll()
    {
        var motor = _player.Motor;
        float tucked = await SpinWhile("slide"), loose = await SpinWhile(""), spread = await SpinWhile("jump");
        Check("Tucking spins faster, spreading slower", tucked > loose * 1.15f && spread < loose * 0.95f, $"{tucked:0.0}, {loose:0.0}, {spread:0.0} rad/s");
        float reach = await SpinWhile("left");
        Check("Reaching out with one side slows the spin", reach < tucked * 0.85f, $"{reach:0.0} rad/s");

        // Off the 12 m tower
        bool started = false;
        string first = "";
        float worst = 0f;
        Action onStart = () => started = true;
        Action<string, float> onImpact = (part, speed) => { if (first == "") first = part; worst = Mathf.Max(worst, speed); };
        motor.RagdollStarted += onStart;
        motor.Ragdoll.Impact += onImpact;
        await Place(new Vector3(-36f, 12.05f, 16f), 10, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        for (int i = 0; i < 200 && !motor.IsRagdolling; i++) await Frames(1);
        Input.ActionRelease("forward");
        float height = _player.GlobalPosition.Y;
        Check("A long fall turns into a ragdoll", started && height is > 0.5f and < 5f, $"at {height:0.0} m");
        int frames = 0;
        bool sane = true;
        for (; frames < 900 && motor.IsRagdolling; frames++) { await Frames(1); sane &= motor.Ragdoll.Center.Y > -0.3f && _player.GlobalPosition.DistanceTo(new Vector3(-33f, 0f, 16f)) < 16f; }
        Check("Hits the ground and comes to rest", sane && worst > 4f && !motor.IsRagdolling, $"{first} first, {worst:0} m/s, {frames / 60f:0.0} s");
        await Frames(110);
        Check("Gets up and can move", !motor.IsFallen && _player.IsOnFloor() && !motor.Collider.Disabled, $"{_player.GlobalPosition}");

        started = false;
        await Place(new Vector3(20f, 0.05f, 20f), 1);
        await Frames(5);
        Input.ActionPress("forward");
        await Frames(30);
        Input.ActionPress("ragdoll");
        await Frames(3);
        Input.ActionRelease("forward");
        await Frames(400);
        bool down = motor.IsRagdolling && motor.Ragdoll.Center.Y < 0.5f;
        Input.ActionRelease("ragdoll");
        for (int i = 0; i < 90 && motor.IsRagdolling; i++) await Frames(1);
        bool rising = motor.IsFallen;
        await Frames(200);
        Check("Stays limp while held, gets up when let go", started && down && rising && !motor.IsFallen, $"at agility 1: started {started}, down {down}, rising {rising}, up {!motor.IsFallen}");

        // Let go in mid-air: upright again, still moving, and lands as usual
        await Place(new Vector3(20f, 6f, 20f), 10);
        _player.Velocity = new Vector3(0f, 0f, -3f);
        Input.ActionPress("ragdoll");
        await Frames(25);
        bool limp = motor.IsRagdolling;
        Input.ActionRelease("ragdoll");
        await Frames(3);
        bool inAir = !motor.IsRagdolling && !_player.IsOnFloor() && _player.Velocity.Y < -2f && _player.Velocity.Z < -1.5f;
        await Frames(120);
        Check("Recovers in mid-air", limp && inAir && _player.IsOnFloor() && !motor.IsFallen && !motor.Collider.Disabled, $"{_player.GlobalPosition}");

        // Let go while tumbling along the ground
        bool rolled = false;
        Action onRoll = () => rolled = true;
        motor.Rolled += onRoll;
        await Place(new Vector3(20f, 0.05f, 28f), 14);
        await Frames(5);
        Input.ActionPress("forward");
        Input.ActionPress("sprint");
        await Frames(50);
        Input.ActionPress("ragdoll");
        for (int i = 0; i < 90 && !(motor.IsRagdolling && motor.Ragdoll.Center.Y < 0.55f); i++) await Frames(1);
        Input.ActionRelease("ragdoll");
        Input.ActionRelease("forward");
        await Frames(20);
        Check("Rolls out of a tumble", rolled && !motor.IsRagdolling && !motor.IsFallen, $"at {FlatSpeed():0.0} m/s");
        motor.Rolled -= onRoll;

        // Falling too fast to save: letting go only helps after the landing
        await Place(new Vector3(20f, 50f, 20f), 10);     // above the roof, for room to fall
        Input.ActionPress("ragdoll");
        await Frames(100);
        Input.ActionRelease("ragdoll");
        await Frames(5);
        Check("A deadly fall can't be saved in the air", motor.IsRagdolling && _player.GlobalPosition.Y > 1f, $"at {_player.GlobalPosition.Y:0} m");
        await Place(new Vector3(20f, 7f, 20f), 10);
        started = false;
        await Frames(100);
        Check("A 7 m drop is still landed", !started && _player.IsOnFloor(), "lands");
        motor.RagdollStarted -= onStart;
        motor.Ragdoll.Impact -= onImpact;
    }

    private async Task AirDashes(int rating, int count)
    {
        await Place(new Vector3(20f, 14f, 20f), rating);
        for (int i = 0; i < count; i++) { if (i > 0) await Frames(50); await Tap("dash"); await Frames(1); }
    }

    private async Task Magic()
    {
        var vfx = _player.GetNode<MagicVfx>("MagicVfx");
        int before = vfx.Bursts;
        async Task<int> Count(Func<Task> run) { before = vfx.Bursts; await run(); return vfx.Bursts - before; }

        bool trail = false;
        int dash = await Count(async () =>
        {
            await AirDashes(20, 2);
            for (int i = 0; i < 6; i++) { await Frames(1); trail |= vfx.IsTrailing; }
        });
        int first = await Count(() => AirDashes(20, 1)), ground = await Count(async () => await Dash(20));
        Check("The first dash is not magic", first == 0 && ground == 0, $"{first} in the air, {ground} on the ground");
        Check("The second air dash is magic", dash == 1 && trail, $"{dash} burst, trail {trail}");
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
        int stumbles = 0, falls = 0, weak = 0;
        Action onStumble = () => stumbles++, onWeak = () => weak++;
        Action<bool> onFall = _ => falls++;
        motor.Stumbled += onStumble; motor.Fell += onFall; motor.JumpBotched += onWeak;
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

        // Moved away while limp: the next fall is an ordinary one, here onto the back
        motor.StartRagdoll(Vector3.Zero);
        await Frames(10);
        bool limp = motor.IsRagdolling;
        await Place(new Vector3(20f, 0.1f, 20f), 1);
        await Frames(10);
        motor.FallOver(false);
        await Frames(10);
        Check("Falls normally after a cancelled ragdoll", limp && _player.Animator.Current == "fall_back", _player.Animator.Current);
        await Frames(170);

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

        motor.ClumsyMovement = false;
        motor.Stumbled -= onStumble; motor.Fell -= onFall; motor.JumpBotched -= onWeak;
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
        await Place(new Vector3(20f, 0.1f, 25f), 8);
        Input.ActionPress("forward");
        await Frames(50);
        float run = FlatSpeed();
        Input.ActionPress("sprint");
        await Frames(50);
        float sprint = FlatSpeed(), lens = _player.Camera.Lens, fov = _player.Camera.Camera.Fov;
        _player.Camera.SpeedEffects = false;
        await Frames(60);
        Check("Sprint widens and bends the view, unless turned off", lens > 0.1f && fov > _player.Camera.Camera.Fov + 7f && _player.Camera.Lens < 0.01f, $"{fov:0} degrees, lens {lens:0.00}");
        _player.Camera.SpeedEffects = true;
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

        await Button(JoyButton.Y);
        bool rose = !_player.IsOnFloor() && _player.Velocity.Y > 0f;
        var motor = _player.Motor;
        motor.FreerunToggle = true;
        await Button(JoyButton.B);
        await Button(JoyButton.B);
        await Frames(20);
        bool stays = motor.IsFreerunning;
        await Button(JoyButton.B);
        await Frames(2);
        Check("B goes through the modes, free-running among them", stays && !motor.IsFreerunning, "on, then off");
        // Weapon triggers and stunts together
        await Place(new Vector3(20f, 0.05f, 20f), 14);
        int shots = 0;
        Action onFire = () => shots++;
        _player.Weapons.Restock();
        _player.Weapons.Fired += onFire;
        await Button(JoyButton.B);
        await Button(JoyButton.B);
        await Button(JoyButton.DpadRight);      // from here B reloads
        Stick(JoyAxis.TriggerLeft, 1f);
        await Frames(15);
        await Button(JoyButton.Y);
        await Frames(3);
        Stick(JoyAxis.TriggerRight, 1f);
        await Frames(6);
        bool both = motor.IsFlipping && shots == 1 && _player.Weapons.IsAiming;
        Stick(JoyAxis.TriggerRight, 0f);
        Stick(JoyAxis.TriggerLeft, 0f);
        motor.IsFreerunning = false;
        Check("Aims and fires during a free-running flip", both, $"{shots} shot");
        await Place(new Vector3(20f, 5f, 20f), 14);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.LeftShoulder, Pressed = true });
        await Frames(6);
        Stick(JoyAxis.TriggerRight, 1f);
        await Frames(15);
        bool limp = motor.IsRagdolling && shots == 2;
        Stick(JoyAxis.TriggerRight, 0f);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.LeftShoulder, Pressed = false });
        Check("LB ragdolls, still firing", limp, $"{shots} shots");
        _player.Weapons.Fired -= onFire;
        _player.Weapons.Draw(Weapon.None);
        motor.FreerunToggle = false;
        Check("Y jumps", rose, "up");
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
        await Button(JoyButton.Back);
        float early = camera.Arm.SpringLength;
        float shoulder = await Distance();
        await Button(JoyButton.Back);
        float first = await Distance();
        var head = (GeometryInstance3D)_player.Visual.FindChild("KORIHead", true, false);
        var body = (GeometryInstance3D)_player.Visual.FindChild("KORI", true, false);
        Check("First person hides only the head", head.CastShadow == GeometryInstance3D.ShadowCastingSetting.ShadowsOnly && body.CastShadow == GeometryInstance3D.ShadowCastingSetting.On, "body visible");
        float eyes = camera.Camera.GlobalPosition.Y;
        await Tap("slide");
        await Frames(40);
        Check("First person sinks with the body", camera.Camera.GlobalPosition.Y < eyes - 0.3f && _player.Motor.IsCrouching, $"{eyes:0.0} to {camera.Camera.GlobalPosition.Y:0.0} m");
        await Tap("slide");
        await Frames(20);
        await Button(JoyButton.Back);
        float back = await Distance();
        Check("Camera morphs between views", early > 1.7f && early < 4f, $"passing {early:0.0} m");
        Check("Camera views", third > 3.5f && shoulder > 1.2f && shoulder < 2f && first < 0.25f && back > 3.5f,
            $"{third:0.0} m, {shoulder:0.0} m, {first:0.00} m, {back:0.0} m");

        // Back is the view with a class too, and R3 never is
        var view = camera.View;
        await Button(JoyButton.RightStick);
        bool still = camera.View == view;
        _player.UseClass("Fighter");
        await Button(JoyButton.RightStick);
        still &= camera.View == view;
        await Button(JoyButton.Back);
        Check("Back changes the view with a class, R3 only locks on", still && camera.View != view, $"{view} to {camera.View}");

        // Held, it starts over and leaves the view alone
        view = camera.View;
        Vector3 away = _player.GlobalPosition;
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Back, Pressed = true });
        await Frames(20);
        bool early20 = _player.GlobalPosition.DistanceTo(away) < 0.5f;
        await Frames(30);
        float moved = _player.GlobalPosition.DistanceTo(away);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Back, Pressed = false });
        await Frames(2);
        Check("Holding Back starts over", early20 && moved > 3f && camera.View == view, $"moved {moved:0.0} m, still {camera.View}");
        _player.UseClass("None");
        while (camera.View != CameraView.ThirdPerson) camera.Cycle();
        await Frames(30);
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
