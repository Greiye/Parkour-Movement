using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Third-person test controller for ParkourMotor. Not part of the module.
public partial class DemoPlayer : CharacterBody3D
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public ParkourCamera Camera { get; set; }
    [Export] public Node3D Visual { get; set; }
    [Export] public Label Hud { get; set; }
    [Export] public CaptureTool.CaptureTool Capture { get; set; }

    [Export] public float BaseRunSpeed { get; set; } = 5.5f;
    [Export] public float SlowWalkSpeed { get; set; } = 0.8f;
    [Export] public float WalkSpeed { get; set; } = 1.8f;
    [Export] public float BaseAirLerp { get; set; } = 3f;
    [Export] public float GroundLerp { get; set; } = 12f;
    [Export] public float JumpVelocity { get; set; } = 5f;
    [Export] public float MouseSensitivity { get; set; } = 0.003f;
    [Export] public Vector2 StickLookSpeed { get; set; } = new(3.2f, 2.2f); // radians per second at full tilt
    [Export] public float VisualHeight { get; set; } = 1.8f;
    [Export] public float ModelHeight { get; set; } = 2.79f; // height of the imported model, feet at its origin

    public event Action Jumped;

    public string Task { get; set; } = ""; // what to try at the current test station

    public ParkourWeapons.ParkourWeapons Weapons { get; set; }
    [Export] public MotionSmoother Smoother { get; set; }
    [Export] public SlowMotion SlowMotion { get; set; }

    public ClassController Classes { get; private set; }
    public PadPanel Pad { get; private set; }
    private readonly List<CombatDummy> _dummies = new();
    [Export] public float LockTurnSpeed { get; set; } = 12f;   // radians per second

    public bool IsSprinting { get; private set; }
    public SoldierAnimator Animator => _animator ??= (SoldierAnimator)GetNode("Animator");
    private SoldierAnimator _animator;

    private bool _sprintToggled;
    private bool _usingPad;
    private Label _help;
    private float _spawnYaw;
    private Vector3 _push;      // knockback in the velocity since last frame

    private float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private Vector3 _spawn;
    private string _lastEvent = "-";
    private float _eventTimer;

    public override void _Ready()
    {
        _spawn = GlobalPosition;
        _spawnYaw = Rotation.Y;
        Hud.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        Hud.OffsetRight = 400f;
        _help = new Label { VerticalAlignment = VerticalAlignment.Bottom };
        Hud.GetParent().AddChild(_help);
        _help.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.BottomLeft, Control.LayoutPresetMode.Minsize, 16);
        _help.GrowVertical = Control.GrowDirection.Begin;
        Motor.Agility ??= new ParkourAgility();
        SetUpClasses();
        Input.MouseMode = Input.MouseModeEnum.Captured;
        // Skinned mesh AABBs ignore the skeleton's scale, so size from the known model height
        Visual.Scale = Vector3.One * (VisualHeight / ModelHeight);

        if (Capture != null)
            Capture.Tag = () => $"agility{Motor.Row.Rating}" + (_eventTimer > 0f ? "-" + _lastEvent.ToLower().Replace(' ', '-') : "");

        Motor.Dashed += () => Flash("Dash");
        Motor.Lunged += () => Flash("Lunge");
        Weapons.Fired += () => Camera.AddPitch(0.012f);
        Weapons.Slashed += kind => Flash(kind == 3 ? "Stab" : "Slash");
        Weapons.KnifeThrown += () => Flash("Knife throw");
        Weapons.KnifeTaken += () => Flash("Knife back");
        Motor.WallKicked += () => Flash("Wall jump");
        Motor.MantleStarted += () => Flash("Mantle");
        Motor.SlideStarted += () => Flash("Slide");
        Motor.WallRunStarted += () => Flash("Wall run");
        Motor.LedgeGrabbed += () => Flash("Ledge grab");
        Motor.LedgeJumped += () => Flash("Ledge jump");
        Motor.LedgeClimbStarted += () => Flash("Ledge climb");
        Motor.FlipStarted += kind => Flash(kind switch
        {
            FlipKind.RoundOff => "Round-off",
            FlipKind.WallSpin => "Wallspin",
            FlipKind.Front => Motor.FlipChain > 1 ? $"Front flip x{Motor.FlipChain}" : "Front flip",
            FlipKind.Back when Motor.FlipChain > 1 => $"Backflip x{Motor.FlipChain}",
            FlipKind.Back => Motor.IsWallFlip ? "Wall backflip" : "Backflip",
            _ => Motor.IsWallFlip ? "Wall aerial" : "Side aerial",
        });
        Motor.WallClimbStarted += () => Flash("Wall climb");
        Motor.PrecisionJumped += () => Flash("Precision jump");
        Motor.BalanceStarted += () => Flash("Balance");
        Motor.BalanceLost += () => Flash("Lost balance");
        Motor.CrouchStarted += () => Flash("Crouch");
        Motor.ProneStarted += () => Flash("Prone");
        Motor.BarGrabbed += () => Flash("Bar swing");
        Motor.PoleGrabbed += () => Flash("Pole");
        Motor.RagdollStarted += () => { if (!(_lastEvent.StartsWith("Failed") || _lastEvent == "Crash") || _eventTimer < 1.1f) Flash("Ragdoll"); };
        Motor.RagdollRecovered += () => Flash("Recovered");
        Motor.FlipBotched += () => Flash("Mistimed landing");
        Motor.Winded += () => Flash("Out of breath");
        Motor.Braced += () => Flash("Stopped at the wall");
        Motor.Skidded += () => Flash("Skid");
        Motor.Crashed += () => Flash("Crash");
        Motor.CatLeaped += () => Flash("Cat leap");
        Motor.TicTacked += () => Flash("Tic-tac");
        Motor.CornerSwung += () => Flash("Corner swing");
        Motor.LedgeLowered += () => Flash("Drop to hang");
        Motor.ZipStarted += () => Flash("Zip line");
        Motor.PipeGrabbed += () => Flash("Pipe hang");
        Motor.SlideHopped += () => Flash("Slide-hop");
        Motor.SqueezeStarted += () => Flash("Squeeze");
        Motor.SteppedUp += () => Flash("Step up");
        Motor.VaultStarted += () => Flash(Motor.Vault switch { VaultKind.Flip => "Vault flip", VaultKind.Spin => "Spin vault", VaultKind.Kong => "Kong vault", VaultKind.Lazy => "Lazy vault", VaultKind.Step => "Step vault", _ => "Speed vault" });
        Motor.Stumbled += () => Flash("Stumble");
        Motor.Fell += _ => Flash("Fall");
        Motor.JumpBotched += () => Flash("Weak jump");
        Motor.MoveFailed += move => Flash("Failed " + MoveName(move));
        Motor.LedgeSlipped += () => Flash("Lost grip");
        Motor.Rolled += () => Flash(Motor.Roll switch { RollKind.Forward => "Roll", RollKind.Back => "Back roll", _ => "Side roll" });
    }

    private void SetUpClasses()
    {
        CollisionLayer |= Combatant.FighterLayer;
        CollisionMask |= Combatant.FighterLayer;
        Weapons.TargetLayers |= Combatant.FighterLayer;
        var self = new Combatant { Body = this };
        var striker = new Striker { Fighter = self };
        AddChild(self);
        AddChild(striker);
        AddChild(Classes = new ClassController { Motor = Motor, Self = self, Striker = striker, Weapons = Weapons });
        AddChild(new StrikeArms { Classes = Classes, Ik = Weapons.Ik, Skeleton = Weapons.Skeleton });
        Hud.GetParent().AddChild(Pad = new PadPanel
        {
            Classes = Classes, Camera = Camera.Camera,
            ParkourText = new()
            {
                [PadSlot.X] = "Dash", [PadSlot.Y] = "Free-running", [PadSlot.B] = "Slide, crouch, drop", [PadSlot.RB] = "Flip", [PadSlot.LB] = "Ragdoll (hold)", [PadSlot.L3] = "Sprint",
            },
        });
    }

    public static readonly string[] ClassNames = { "None", "Fighter", "Rogue", "Grappler" };

    // Someone to practise on comes and goes with the class
    public void UseClass(string name)
    {
        Classes.Use(name switch { "Fighter" => new FighterKit(), "Rogue" => new RogueKit(), "Grappler" => new GrapplerKit(), _ => null });
        if (Classes.Kit == null) { foreach (var dummy in _dummies) dummy.QueueFree(); _dummies.Clear(); return; }
        if (_dummies.Count > 0) return;
        for (int i = 0; i < 3; i++)
        {
            var dummy = new CombatDummy { Mode = (DummyMode)i, Position = new Vector3(17f + 3f * i, 0.05f, 22f), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
            _dummies.Add(dummy);
            GetParent().AddChild(dummy);
        }
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            if (!Motor.IsWallJumping && !Classes.FacesTarget) RotateY(-m.Relative.X * MouseSensitivity);
            Camera.AddPitch(-m.Relative.Y * MouseSensitivity);
        }
        if (e is InputEventJoypadButton || e is InputEventJoypadMotion { AxisValue: > 0.3f or < -0.3f }) _usingPad = true;
        else if (e is InputEventKey or InputEventMouseButton) _usingPad = false;

        if (e is InputEventMouseButton { Pressed: true })
            Input.MouseMode = Input.MouseModeEnum.Captured;

        if (e.IsActionPressed("agility_up")) Motor.Agility.Rating = Mathf.Min(Motor.Agility.Rating + 1, AgilityTable.Max);
        if (e.IsActionPressed("agility_down")) Motor.Agility.Rating = Mathf.Max(Motor.Agility.Rating - 1, AgilityTable.Min);
        // With a class, R3 is lock-on
        if (e.IsActionPressed("camera_view") && !(e is InputEventJoypadButton && Classes.Kit != null)) { Camera.Cycle(); Flash(ViewName()); }
        if (e.IsActionPressed("sprint_toggle") && !(Classes.KitHasButtons && Classes.Kit.ClaimsSprintToggle)) _sprintToggled = !_sprintToggled;
        if (e.IsActionPressed("reset")) Respawn();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Look(dt / (float)Engine.TimeScale); // looking round stays quick in slow motion
        Vector2 input = Input.GetVector("left", "right", "forward", "backward");
        Vector3 wishDir = Motor.Stagger((GlobalBasis * new Vector3(input.X, 0f, input.Y)).Normalized());

        // Knockback is added on top of walking, so take out last frame's before working out this one's
        Vector3 v = Velocity;
        if (_push != Vector3.Zero) v -= _push.Normalized() * Mathf.Clamp(v.Dot(_push.Normalized()), 0f, _push.Length());
        Classes.Tick(dt, wishDir);
        if (!Classes.Self.IsAlive) { Respawn(); return; }
        float speed = GaitSpeed(input) * Classes.MoveScale;
        Camera.Aiming = Weapons.IsAiming;
        Camera.Steady = Weapons.IsRaised;
        Weapons.FirstPerson = Camera.Inside;
        Camera.Sprinting = IsSprinting && new Vector2(v.X, v.Z).Length() > Motor.ScaleGroundSpeed(BaseRunSpeed) * 1.05f;
        float lerp = IsOnFloor() ? GroundLerp * Classes.Grip : Motor.ScaleAirControl(BaseAirLerp);
        Vector3 target = wishDir * speed;
        v.X = Mathf.Lerp(v.X, target.X, 1f - Mathf.Exp(-lerp * dt));
        v.Z = Mathf.Lerp(v.Z, target.Z, 1f - Mathf.Exp(-lerp * dt));
        if (!IsOnFloor()) v.Y -= _gravity * dt;
        v += _push = Classes.Self.Push;

        Motor.FaceView = Camera.View == CameraView.FirstPerson || Weapons.IsRaised || Classes.FacesView;
        var step = Motor.Step(delta, v, wishDir);
        if (!step.TookOver)
        {
            v = step.Velocity;
            if (step.Jump && !Classes.BlocksJump)
            {
                v.Y = JumpVelocity * Motor.JumpScale();
                Jumped?.Invoke();
            }
            Velocity = v;
            MoveAndSlide();
        }
        else _push = Vector3.Zero;

        if (GlobalPosition.Y < -20f) Respawn();
        UpdateHud(dt);
    }

    private void Look(float dt)
    {
        Vector2 stick = Input.GetVector("look_left", "look_right", "look_up", "look_down");
        stick *= stick.Length(); // finer control near the centre
        if (Classes.FacesTarget)
        {
            Vector3 aim = Classes.Aim;
            Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-aim.X, -aim.Z), LockTurnSpeed * dt), 0f);
        }
        else if (!Motor.IsWallJumping) RotateY(-stick.X * StickLookSpeed.X * dt);
        Camera.AddPitch(-stick.Y * StickLookSpeed.Y * dt);
    }

    // How far the stick is pushed sets the gait: slow walk, walk, then run. Keys always push fully.
    private float GaitSpeed(Vector2 input)
    {
        float push = Mathf.Min(input.Length(), 1f);
        if (push < 0.5f || input.Y > -0.3f) _sprintToggled = false;
        IsSprinting = push > 0.5f && input.Y < -0.3f && (_sprintToggled || Input.IsActionPressed("sprint"));
        if (IsSprinting) return Motor.ScaleSprintSpeed(BaseRunSpeed);
        if (Input.IsActionPressed("walk")) push = Mathf.Min(push, 0.65f);

        float speed = push <= 0.35f ? Mathf.Lerp(0.3f, SlowWalkSpeed, push / 0.35f)
            : push <= 0.65f ? Mathf.Lerp(SlowWalkSpeed, WalkSpeed, (push - 0.35f) / 0.3f)
            : Mathf.Lerp(WalkSpeed, BaseRunSpeed, (push - 0.65f) / 0.35f);
        return Motor.ScaleGroundSpeed(speed);
    }

    private static string MoveName(Maneuver move) => move switch
    {
        Maneuver.WallKick => "wall kick", Maneuver.WallRun => "wall run", Maneuver.WallClimb => "wall climb", Maneuver.WallSpin => "wallspin",
        Maneuver.SideAerial => "side aerial", Maneuver.RoundOff => "round-off", Maneuver.FrontFlip => "front flip",
        Maneuver.LedgeJump => "ledge jump", Maneuver.PrecisionJump => "precision jump", Maneuver.CatLeap => "cat leap", Maneuver.TicTac => "tic-tac", Maneuver.CornerSwing => "corner swing", _ => move.ToString().ToLower(),
    };

    private string ViewName() => Camera.View switch
    {
        CameraView.OverShoulder => "Over the shoulder",
        CameraView.FirstPerson => "First person",
        _ => "Third person",
    };

    // Moves the player to a test station, and makes it the reset point.
    public void GoTo(Vector3 position, float yaw, int rating)
    {
        (_spawn, _spawnYaw) = (position, yaw);
        if (Classes.Kit == null) Motor.Agility.Rating = rating;
        Respawn();
    }

    private void Respawn()
    {
        GlobalPosition = _spawn;
        Velocity = Vector3.Zero;
        Rotation = new Vector3(0f, _spawnYaw, 0f);
        Camera.ResetPitch();
        _sprintToggled = false;
        Motor.CancelAll();
        Weapons.Restock();
        Classes.StandDown();
        Classes.Self.Restore();
        _push = Vector3.Zero;
    }

    private void UpdateHud(float dt)
    {
        if (Hud == null) return;
        if (_eventTimer > 0f) _eventTimer -= dt;
        var row = Motor.Row;
        Vector3 flat = new Vector3(Velocity.X, 0f, Velocity.Z);
        Hud.Text =
            $"Agility {row.Rating} ({row.Label}){(Motor.AllowMagic ? "   MAGIC" : "")}{(Motor.IsFreerunning ? "   FREE-RUNNING" : "")}\n" +
            $"Unlocked: {string.Join(", ", row.Unlocked)}\n" +
            $"Speed {flat.Length():0.0} m/s   Vault {row.VaultHeight:0.00} m   Mantle reach {row.MantleMaxHeight:0.00} m above feet\n" +
            $"Wall kicks {row.WallKicks}   Air dashes {row.AirDashes}   Dash cooldown {row.DashCooldown:0.0}s\n" +
            $"Slide {row.SlideTime:0.00}s   Wall runs {row.WallRuns} x {row.WallRunTime:0.0}s\n" +
            (Motor.UseStamina && Motor.Stamina < 1f ? $"Stamina {Motor.Stamina * 100f:0}%\n" : "") +
            (Motor.LimitedGrip && Motor.Grip < 1f ? $"Grip {Motor.Grip * 100f:0}%, {Motor.Grip * row.GripTime:0} s left\n" : "") +
            (Motor.IsHanging ? (_usingPad ? "On ledge: stick to shimmy, A up / to the side / away, B drop\n" : "On ledge: move to shimmy, Space up / to the side / away, C drop\n") : "") +
            (Motor.IsOnBar ? $"On bar: push with the swing, {(_usingPad ? "A lets go, B drops" : "Space lets go, C drops")}\n" : "") +
            (Motor.IsOnPole ? $"On pole: push toward it to climb, sideways to go round, {(_usingPad ? "A leaps, B slides down" : "Space leaps, C slides down")}\n" : "") +
            (Motor.IsOnZip ? $"Zip line: {(_usingPad ? "A leaps off, B lets go" : "Space leaps off, C lets go")}\n" : "") +
            (Motor.IsOnPipe ? $"On pipe: forward and back move, {(_usingPad ? "A climbs on top, or leaps while moving, B drops" : "Space climbs on top, or leaps while moving, C drops")}\n" : "") +
            (Motor.IsBalancing ? $"Balance [{Meter(Motor.Lean)}]\n" : "") +
            (Motor.IsRagdolling ? $"Falling: {(_usingPad ? "B tuck, A spread, stick" : "C tuck, Space spread, WASD")} to reach out. Hold {(_usingPad ? "LB" : "G")} to stay limp, let go to recover. Spin {Motor.Ragdoll.SpinSpeed / Mathf.Tau:0.0} turns/s\n" : "") +
            (Weapons.Current == Weapon.Pistol ? $"Pistol {(Weapons.IsReloading ? "reloading" : $"{Weapons.Ammo} / {Weapons.MagazineSize}")}\n" : Weapons.Current == Weapon.Knife ? $"Knives {(Weapons.InfiniteKnives ? "unlimited" : Weapons.Knives)}\n" : "") +
            (SlowMotion.IsSlow ? "SLOW MOTION\n" : "") +
            $"Momentum {new string('|', Mathf.RoundToInt(Motor.Momentum * 20f))}\n" +
            $"Last: {(_eventTimer > 0f ? _lastEvent : "-")}\n" +
            (Task != "" ? "\n" + Task : "");
        Pad.UsingPad = _usingPad;
        _help.Text = Classes.Kit != null ? (_usingPad ? "Back reset, Start pause" : "R reset, Esc pause, T camera") : _usingPad
            ? "Left stick move (tilt sets pace), L3 sprint, A jump, B slide or crouch, X dash (hold to lunge), RB flip, Y free-running on/off, hold LB ragdoll, hold B prone, R3 camera\n" +
              "LT aim, RT attack, D-pad right next weapon, left slow motion, up photo, down record\n" +
              "Back reset, Start pause, moves list and test stations"
            : "WASD move, Shift sprint, Alt walk, Space jump, E dash (hold to lunge), C or Ctrl slide (crouch when slow), F flip, Z prone, Q free-running on/off, hold G ragdoll, T camera\n" +
              "1 pistol, 2 knife, left mouse attack, right mouse aim, X slow motion\n" +
              "[ / ] agility, R reset, Esc pause, moves list and test stations, P photo, V record, H hide this";
    }

    // A dot sliding between the two ends
    private static string Meter(float lean)
    {
        var bar = new string('-', 21).ToCharArray();
        bar[Mathf.Clamp(Mathf.RoundToInt((lean + 1f) * 10f), 0, 20)] = 'O';
        return new string(bar);
    }

    private void Flash(string name) { _lastEvent = name; _eventTimer = 1.2f; }
}
