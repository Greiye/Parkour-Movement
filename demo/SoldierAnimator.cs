using Godot;
using ParkourMovement;

// Plays the soldier's clips from the demo player's movement and ParkourMotor events.
public partial class SoldierAnimator : Node
{
    [Export] public DemoPlayer Player { get; set; }
    [Export] public float TurnSpeed { get; set; } = 14f;
    [Export] public float TurnInPlaceAngle { get; set; } = 1.2f;   // standing still, the camera can go this far round before the body follows
    [Export] public float TurnInPlaceTime { get; set; } = 0.5f;

    public UpperBody Upper { get; private set; }
    public MoveSounds Sounds { get; private set; }
    public ImpactFx Impacts { get; private set; }
    public MoveHint Hints { get; private set; }
    public StaminaMeter Meter { get; private set; }

    private readonly System.Collections.Generic.Dictionary<string, float> _gaits = new();
    private Skeleton3D _skeleton;

    // The rate at which a gait's feet keep pace with the ground
    private float _leg, _ankle, _stride = 1f;       // Kori's leg, whose steps the gaits were measured on, and the one it walks on now beside it
    private void MeasureLegs()
    {
        Vector3 At(string bone) => _skeleton.GetBoneGlobalRest(Bone(bone)).Origin;
        float leg = At("LeftUpLeg").DistanceTo(At("LeftLeg")) + At("LeftLeg").DistanceTo(At("LeftFoot"));
        if (_leg == 0f) (_leg, _ankle) = (leg, At("LeftFoot").Y);
        _stride = leg / _leg;
        if (_feet != null) _feet.AnkleHeight = 0.1f + (At("LeftFoot").Y - _ankle) * Player.VisualHeight / Player.ModelHeight;       // boots have thicker soles
    }
    public float Pace(string gait, float speed) => _gaits[gait] > 0f ? speed / (_gaits[gait] * _stride * _skeleton.GlobalBasis.Scale.X) : 1f;

    public bool IsTurningInPlace => _feet.IsTurning;

    public ParkourClasses.KickLegs Kicks { get; private set; }
    private StepFeet _feet;
    public StepFeet Feet => _feet;
    private float _bodyYaw, _turnFrom, _turnClock = -1f, _feetBehind;

    public string Current { get; private set; } = "";

    private AnimationPlayer _anim;
    private float _lock;       // seconds a one-shot clip holds before movement clips resume
    private string _airClip = "jump_air";
    private float _airTime;
    private bool _wasAirborne;
    private bool _fellFront;
    private bool _backward;
    private float _crawlTime;
    private float _strafe;     // -1 or 1 while side-stepping with the body square to the view
    private float _yaw = Mathf.Pi;
    public float Yaw => _yaw;
    private float _blade;       // boxer stance blade yaw, smoothed
    public float BladeYaw => _blade;

    public override void _Ready()
    {
        _anim = (AnimationPlayer)Player.Visual.FindChildren("*", "AnimationPlayer", true, false)[0];
        foreach (var name in new[] { "idle", "slow_walk", "walk", "jog", "sprint", "jump_air", "wall_kick_air", "slide", "wall_run_left", "wall_run_right", "ledge_hang", "drunk_walk", "aerial", "crouch_idle", "crouch_walk", "crawl", "beam_walk", "pole_climb", "strafe_left", "strafe_right", "walk_back", "prone_aim", "guard", "box_stance", "karate_front_stance", "karate_back_stance", "taekwondo_bounce", "grapple_stance", "bjj_stance", "lucha_stance", "brawl_stance", "duel_stance" })
            PoseClips.Loop(_anim.GetAnimation(name));

        var motor = Player.Motor;
        PoseClips.AddTo(_anim, (Skeleton3D)Player.Visual.FindChildren("*", "Skeleton3D", true, false)[0]);
        SetUpHands(motor);
        motor.Dashed += () => StepOff(motor);
        motor.Lunged += () => OneShot("dash", 0.55f, 0.95f, motor.ScaleDuration(motor.LungeBaseDuration));
        motor.LungeEnded += () => _lock = 0f;
        motor.WallKicked += () => { OneShot("wall_kick", 0.12f, 0.96f, 0.5f); _airClip = "wall_kick_air"; };
        motor.SlideStarted += () => OneShot("slide_start", 0.2f, 0.45f, 0.18f);
        motor.SlideEnded += () => _lock = 0f;
        motor.ProneStarted += () => { if (Current is "slide" or "slide_start") { Play("back_dive", 1f, 0.35f); _lock = 0.45f; } };     // settles onto the back the way it slid, feet first
        motor.RolledOver += () => { if (Current == "back_dive") LieBack(); };
        motor.Rising += front => GetUp(front, motor.ScaleDuration(motor.RiseTime));
        motor.WallRunStarted += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.RollEnded += () => { if (Current is "forward_roll" or "back_roll" or "crouch_idle") _lock = 0f; };
        motor.MantleStarted += () => OneShot("mantle", 0f, 0.62f, motor.ScaleDuration(motor.MantleBaseDuration));
        motor.MantleEnded += () => { _lock = 0f; _wasAirborne = false; _airTime = 0f; };
        motor.Rolled += () =>
        {
            float time = motor.RollDuration;
            if (motor.Roll is RollKind.Forward or RollKind.Dive or RollKind.Dive360) OneShot("forward_roll", 0f, 0.99f, time);
            else if (motor.Roll == RollKind.Back) OneShot("back_roll", 0f, 0.99f, time);
            else { Play("crouch_idle", 1f, 0.1f); _lock = time; }
            _wasAirborne = false; };
        motor.LedgeGrabbed += () => _lock = 0f;
        motor.LedgeLowered += () => OneShot("ledge_climb", 2.5f, 0f, motor.ScaleDuration(motor.LedgeClimbBaseDuration * 0.9f));
        motor.CatLeaped += () => Leap(true);
        motor.CornerSwung += () => _lock = 0f;
        motor.ZipStarted += () => _lock = 0f;
        motor.ZipEnded += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.PipeGrabbed += () => _lock = 0f;
        motor.PipeReleased += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.LedgeJumped += () => OneShot("ledge_jump", 0f, 0.7f, motor.ScaleDuration(motor.LedgeJumpBaseDuration));
        motor.LedgeClimbStarted += () => OneShot("ledge_climb", 0f, 2.6f, motor.ScaleDuration(motor.LedgeClimbBaseDuration));
        motor.LedgeClimbEnded += () => { _lock = 0f; _wasAirborne = false; _airTime = 0f; };
        motor.LedgeReleased += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.FlipStarted += kind =>
        {
            var (clip, from, to, blend) = FlipPose.Of(motor, _tucked = TuckedAerials != (motor.TuckHeld || Input.IsActionPressed(motor.SlideAction)));
            if (kind == FlipKind.KipUp)
            {
                if (_supine > 0.5f) (_yaw, _roll, blend) = (_yaw + Mathf.Pi, 0f, 0f); // as in GetUp
                _supine = 0f;
            }
            OneShot(clip, from, to, motor.FlipDuration, blend);
            _wasAirborne = true;
        };
        motor.CartwheelKicked += () => { var (clip, _, to, blend) = FlipPose.Of(motor); OneShot(clip, motor.FlipProgress, to, motor.FlipDuration * (1f - motor.FlipProgress), blend); };
        motor.VaultStarted += () => { _lock = 0f; if (motor.IsVaultFlip) OneShot("backflip", 1.12f, 0f, motor.VaultDuration); };
        motor.PrecisionJumped += () => Leap(true);
        motor.PrecisionLanded += () => { Play("feet_together", 1f, 0.15f); _wasAirborne = false; _together = true; };
        motor.BarGrabbed += () => _lock = 0f;
        motor.BarReleased += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.PoleGrabbed += () => _lock = 0f;
        motor.PoleReleased += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.WallClimbStarted += () => _lock = 0f;
        motor.LimbClimbStarted += () => _lock = 0f;
        motor.LimbClimbEnded += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.VaultEnded += () => { _lock = 0f; _wasAirborne = false; _airTime = 0f; };
        motor.FlipEnded += () => _lock = 0f;
        motor.Stumbled += () => Reel.Hit(motor.StumbleDirection == Vector3.Zero ? Player.GlobalBasis * Facing : motor.StumbleDirection, 0.85f);
        motor.Fell += front =>
        {
            _fellFront = front;
            Reel.Stop();
            if (motor.IsPronedOut && !front && motor.HasKipUp) { FaceGetUp(motor); Play("sit_up", 0f, 0.05f); return; } // stays on the back, ready to spring up
            if (motor.IsPronedOut) { FaceGetUp(motor); Play("prone_aim", 1f, 0.05f); return; } // rolled onto the front, and lies there a moment
            if (front) OneShot("fall_front", 1.7f, 3.85f, 0.75f); else OneShot("fall_back", 0.06f, 0.56f, 0.6f);
        };
        motor.GettingUp += () =>
        {
            OneShot(_fellFront ? "push_up" : "sit_up", 0f, 0.99f, motor.GetUpTime, 0.2f);
        };
        motor.RagdollStarted += () => { _lock = 0f; Reel.Stop(); Play("idle", 0f, 0.1f); };
        motor.RagdollRecovered += () =>
        {
            FaceGetUp(motor);
            _airClip = "jump_air";
            _airTime = Player.IsOnFloor() ? 0f : 1f;
        };
        motor.GotUp += () => { _lock = 0f; _wasAirborne = false; };
        motor.Landed += hard =>
        {
            (_landing, _landClock, _landTime) = (hard, 0f, 0.25f + 0.4f * hard);
            if (!motor.IsMantling && Current is "jump_air" or "wall_kick_air" or "jump_up" or "jump_stride_left" or "jump_stride_right") _lock = 0f;
            if (LandsStanding(motor)) { _lock = 0f; OneShot("land", 0f, 0.86f, motor.ScaleDuration(0.8f), 0.08f); }
        };
        Player.Jumped += () => Leap(new Vector2(Player.Velocity.X, Player.Velocity.Z).Length() > 1.4f);
    }

    // Down on both feet and not going anywhere: the knees fold and straighten as they were captured. Any step cuts it short
    private bool LandsStanding(ParkourMotor motor) => motor.FreeToAct && !motor.IsCrouching && !Player.Classes.KitHasButtons && !Player.Weapons.IsRaised
        && Player.WipClip == null && (Player.Velocity with { Y = 0f }).Length() < 0.5f && (_sinceAir < 0.1f || Current is "jump_up" or "jump_air");
    private float _sinceAir = 1f;   // since a jump clip that comes down on both feet. The motor tells of a landing a step after the feet are down

    [Export] public bool TuckedAerials { get; set; }     // side aerials balled up rather than with the legs out straight. Slide, held at any point of it, does the other

    private static string AerialClip(FlipKind kind, bool tucked) => (tucked ? "side_aerial_tuck" : "side_aerial") + (kind == FlipKind.SideLeft ? "_left" : "_right");
    private string AerialClip(FlipKind kind) => AerialClip(kind, _tucked);
    private bool _tucked;
    private float _tuckTurn;
    private float _stanceLean, _stanceDip;
    private float _supine;      // 0 on the front, 1 on the back
    private bool _together;     // landed on something small, and hasn't moved off yet

    // Off the front, pushing up on both hands; off the back, sitting up over one
    private void GetUp(bool front, float time, float to = 0.99f)
    {
        if (!front && Current == "back_dive") { OneShot("sit_up", 0f, to, time, 0.15f); return; }
        if (front || _supine < 0.5f) { OneShot("push_up", 0f, to, time, 0.15f); return; }
        // Lying on the back is lying on the front turned over: the same pose as facing the other way, tipped back
        (_yaw, _roll, _supine) = (_yaw + Mathf.Pi, 0f, 0f);
        OneShot("sit_up", 0f, to, time, 0f);
    }

    // From the pose of lying back in a dive or a slide to the same one as lying down has it, turned over: see GetUp
    private void LieBack() { (_yaw, _roll, _supine) = (_yaw + Mathf.Pi, 0f, 1f); Play("supine_aim", 1f, 0f); }

    public void ShoveOff(float seconds) { if (Player.IsOnFloor()) OneShot("two_hand_shove", 0f, 0.99f, seconds); }

    // Over the shoulders and down, in time with the hold
    // A whole-body move that no parkour state cuts short, such as a kick thrown out of a wall run
    public void PlayMove(string clip, float seconds) { OneShot(clip, 0f, 0.99f, seconds); _moveTime = seconds; }
    private float _moveTime;

    // A strike that has to land on time: up to the blow in one stretch of the clip, home again in the other
    public void WindUp(string clip, float lands, float seconds) => OneShot(clip, 0f, lands, seconds);
    public void FollowThrough(string clip, float lands, float seconds)
    {
        if (Current != clip) return;
        _anim.Seek(lands, true);
        _anim.SpeedScale = (0.99f - lands) / seconds;
        _lock = seconds;
    }

    public void Suplex(float over) => OneShot("suplex", 0f, 0.99f, over / 0.48f);

    // Any clip of the Grappler's
    public void Wrestle(string clip, float seconds) => OneShot(clip, 0f, 0.99f, seconds);

    private Vector3 Facing => new(Mathf.Sin(_yaw), 0f, Mathf.Cos(_yaw)); // the model's, in the body's own space

    private void FaceGetUp(ParkourMotor motor)
    {
        Vector3 face = Player.GlobalBasis.Inverse() * motor.GetUpFacing;
        _yaw = Mathf.Atan2(face.X, face.Z);
    }

    // A dash runs the way it goes. Facing someone, a dodge steps aside or back instead, and the body stays aimed at them.
    private void StepOff(ParkourMotor motor)
    {
        Vector3 way = Player.GlobalBasis.Inverse() * motor.DashDirection;
        float time = Mathf.Max(motor.StepDuration * 1.1f, 0.32f);
        if (Player.Classes is { KitHasButtons: true, Kit.StepClip: "" }) return;
        if (Player.Classes is { KitHasButtons: true, Kit.StepClip: { } own }) OneShot(own + (way.X < 0f ? "_left" : "_right"), 0f, 0.99f, time * 1.2f);
        else if (!FacesView || way.Z < -0.75f) OneShot("dash", 0.35f, 1.1f, motor.ScaleDuration(0.4f));
        else if (way.Z > 0.75f) OneShot("dodge_back", 0.08f, 0.72f, time);
        else OneShot(way.X < 0f ? "side_step_left" : "side_step_right", 0f, 0.99f, time);
    }

    private ParkourClasses.Hold Wrestled => Player.Classes.Kit?.Hold;

    private bool FacesView => Player.Camera.View == CameraView.FirstPerson || Player.Weapons.IsRaised || Player.Classes.FacesView;

    // A plain jump follows its own arc: the clip is wound on by how fast the body is rising or falling, so it opens at the
    // top and has the feet out for the ground whatever the height.
    private void Leap(bool running)
    {
        _lock = 0f;
        _rise = 1f;
        _leaping = true;
        _airClip = !running ? "jump_up" : _feet.LeftAhead ? "jump_stride_right" : "jump_stride_left";
        Play(_airClip, 1f, 0.08f);
        _anim.Seek(0.0, true);
    }

    private float _rise;        // the fastest it has gone up since taking off
    private bool _leaping;

    private void WindJump(float up)
    {
        _rise = Mathf.Max(_rise, up);
        float goal = Mathf.Clamp(0.5f - 0.5f * up / _rise, 0f, 1f) * 0.99f;
        if (up < -1.35f * _rise) { _leaping = false; _airClip = "jump_air"; return; } // a longer drop than it was a jump
        Play(_airClip, 1f, 0.12f);
        _anim.SpeedScale = Mathf.Clamp((goal - (float)_anim.CurrentAnimationPosition) / 0.05f, 0.01f, 5f);
    }

    public Reel Reel { get; private set; }
    public ParkourClasses.SlipBody Slip { get; private set; }
    public HandSway Sway { get; private set; }
    public LooseLegs Legs { get; private set; }

    // How heavy what is in the hands is, next to a sword. Nothing in the middle of a blow or a parkour move
    private float WeaponWeight()
    {
        var classes = Player.Classes;
        if (!Player.Motor.FreeToAct || classes.Striker.IsBusy || Player.Weapons.IsSwinging) return 0f;
        if (classes.Sword.Drawn) return classes.Sword.IsBusy ? 0f : 1f;
        if (classes.InCombat && classes.Kit.Prop != ParkourClasses.KitProp.None) return classes.Kit.Prop == ParkourClasses.KitProp.Staff ? 1.2f : 0.8f;
        return (Player.Weapons.IsAiming ? 1f - 0.5f * Player.Weapons.FirstPerson : 1f) * Player.Weapons.Current switch { ParkourWeapons.Weapon.None => 0f, ParkourWeapons.Weapon.Hammer => 1.3f, _ => 0.7f };
    }
    [Export] public bool SurfaceLock { get; set; } = true;     // the body is drawn to a hold the arms are too short for: see BodyPull
    private BodyPull _pull;

    // Climbing up onto a ledge, down from it and riding are keyed for hips as high as Kori's: a body with shorter legs is held that much higher meanwhile
    private float _climbLift;
    private float ClimbLift(ParkourMotor motor, float dt)
    {
        float top = motor.IsLowering ? 1f - motor.LedgeProgress : motor.LedgeProgress;
        bool climbs = motor.IsLedgeClimbing || motor.IsLowering;
        float goal = 0f;
        if (_skeleton.MotionScale != 1f && (climbs || Player.Ride != null))
        {
            int hips = Bone("Hips");
            float less = Player.VisualHeight / Player.ModelHeight * (1f / _skeleton.MotionScale - 1f);
            goal = climbs ? (less * _skeleton.GetBoneRest(hips).Origin.Y + 0.05f) * (1f - Mathf.SmoothStep(0.75f, 0.92f, top)) : less * _skeleton.GetBonePosePosition(hips).Y;
        }
        Hands.ShoulderGive = _skeleton.MotionScale == 1f ? 0f : 0.1f;
        return _climbLift = Mathf.Lerp(_climbLift, goal, 1f - Mathf.Exp(-_pull.Quick * dt));
    }

    // The holds it is on for so far: ledges, climbing up onto one, and the speed vault
    private bool Pulls(ParkourMotor motor) => SurfaceLock && (motor.IsHanging && !motor.OneHanded || motor.IsMantling || motor.IsVaulting && motor.Vault == VaultKind.Speed);

    private PoseInertia _inertia;
    public LedgeHands Hands { get; private set; }

    private void SetUpHands(ParkourMotor motor)
    {
        var skeleton = _skeleton = (Skeleton3D)Player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        foreach (var gait in new[] { "slow_walk", "walk", "jog", "sprint", "crouch_walk" }) _gaits[gait] = PoseClips.GaitSpeed(_anim, skeleton, gait);
        // The clips are named for the foot that leads, which is the other way from where they go
        (_gaits["strafe_right"], _gaits["strafe_left"]) = (PoseClips.GaitSpeed(_anim, skeleton, "strafe_right", Vector3.Right), PoseClips.GaitSpeed(_anim, skeleton, "strafe_left", Vector3.Left));
        MeasureLegs();
        skeleton.RestUpdated += MeasureLegs;
        _gaits["walk_back"] = PoseClips.GaitSpeed(_anim, skeleton, "walk_back", -1f);
        skeleton.AddChild(_inertia = new PoseInertia());
        skeleton.AddChild(Upper = new UpperBody { Motor = motor });
        skeleton.AddChild(Reel = new Reel());
        skeleton.AddChild(Slip = new ParkourClasses.SlipBody());
        var legs = StepFeet.LegIk();
        skeleton.AddChild(Kicks = new ParkourClasses.KickLegs { Ik = legs, Offset = () => Player.Smoother.Offset });
        ClimbPose.Add(skeleton, motor);
        var ik = new HandIK();
        skeleton.AddChild(ik);
        skeleton.AddChild(Sway = new HandSway { Amount = WeaponWeight, Tired = () => Mathf.Max(motor.Exertion, 1f - Player.Classes.Self.Stamina / Player.Classes.Self.FullStamina), Grip = () => Mathf.Min(motor.LimitedGrip && motor.IsGripping ? motor.Grip : 1f, Player.Classes.Self.Trembles) });
        skeleton.AddChild(legs);
        AddChild(_feet = new StepFeet { Motor = motor, Ik = legs, Inertia = _inertia });
        skeleton.AddChild(Legs = new LooseLegs { Motor = motor });
        skeleton.AddChild(new ParkourRagdoll { Motor = motor });
        // Last of all, but not where hands or feet are on something on purpose
        LimbClearance.Add(skeleton, Player, () => Player.Ride is SteamMotorcycles.SteamMotorcycle || motor.IsHolding || motor.IsLimbClimbing || motor.IsWallRunning || motor.IsWallClimbing || motor.IsHandstanding || motor.IsSqueezing,
            () => motor.IsVaulting || motor.IsMantling || motor.IsOnLedge || motor.IsSteppingUp, () => motor.IsCrawling || motor.IsSliding || motor.IsRolling, () => motor.IsRagdolling);
        SoftParts.On(skeleton);     // after everything that moves the body
        AddChild(Sounds = new MoveSounds { Motor = motor, Skeleton = skeleton });
        Player.Jumped += () => Sounds.Play("jump");
        AddChild(Impacts = new ImpactFx { Motor = motor, Camera = Player.Camera });
        AddChild(Meter = new StaminaMeter { Motor = motor, Enabled = Player.MetersOnScreen });
        AddChild(Hints = new MoveHint { Motor = motor });
        var hands = Hands = new LedgeHands { Motor = motor, Ik = ik };
        AddChild(hands);
        _pull = new BodyPull { Ik = ik };
        AddChild(Player.Weapons = new ParkourWeapons.ParkourWeapons { Motor = motor, Ik = ik, Hands = hands, Skeleton = skeleton, Camera = Player.Camera.GetNode<Camera3D>("SpringArm/Camera") });
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var motor = Player.Motor;
        Vector3 v = Player.Velocity;
        float speed = new Vector2(v.X, v.Z).Length();

        Upper.ViewDirection = -Player.Camera.GlobalBasis.Z;
        Upper.Attention = Player.WipClip != null || Player.Weapons.IsRaised || Player.Camera.Inside > 0.5f || motor.IsHolding ? 0f : 1f;
        _feet.Suspended = Player.WipClip != null;   // the WIP clip owns the feet (sword stance, butterfly scissor)

        if (Current == "back_dive" && _lock <= 0f && motor.IsSupine && !motor.IsDiving) LieBack();      // before the body is turned below, so that both change at once
        _sinceAir = Current is "jump_up" or "jump_air" ? 0f : _sinceAir + dt;
        Turn(dt, v, speed, motor);
        LeanToWall(dt, speed, motor);
        Tilt(dt, motor, speed);

        var shover = Player.Classes.Shover;
        bool shoving = shover is { IsShoving: true };
        Hands.Facing = Player.GlobalBasis * Facing;
        Hands.HandsFree = !Player.Weapons.IsRaised && !Player.Classes.KitHasButtons && !shoving;
        if (motor.Ragdoll != null) (motor.Ragdoll.View, motor.Ragdoll.RightHandBusy) = (Player.Camera.GlobalBasis, Player.Weapons.IsShown);
        bool aerial = motor.IsFlipping && motor.Flip is FlipKind.SideLeft or FlipKind.SideRight;
        if (aerial && motor.FlipProgress < 0.9f && _tucked != (TuckedAerials != (motor.TuckHeld || Input.IsActionPressed(motor.SlideAction)))) SwapAerial(motor);
        _tuckTurn = Mathf.MoveToward(_tuckTurn, !aerial ? 0f : _tucked ? 0.06f : -0.03f, dt * 0.5f);

        bool onFloor = Player.IsOnFloor() && !(_leaping && v.Y > 1f); // pressed to a wall, the floor can still count for a moment after a jump
        _airTime = onFloor || motor.IsLimbClimbing || motor.IsMantling || motor.IsVaulting || motor.IsSteppingUp || motor.IsOnLedge || motor.IsHolding ? 0f : _airTime + dt;
        if (_lock > 0f) _lock -= dt;
        if (motor.IsMantling || motor.IsOnLedge || motor.IsVaulting || motor.IsHolding) (_leaping, _airClip) = (false, "jump_air"); // that jump is over

        ShapeFlip(motor);
        // WIP professions scrub their own PoseClips by mechanic phase (deploy,
        // ride/carve/pulse, ollie, kickflip, bail, butterfly kick)
        if (Player.WipClip is { } wipClip) { _moveTime = 0f; _wasAirborne |= !onFloor; Hold(wipClip, Player.WipClipAt); return; }
        if (motor.IsFallen || motor.IsFlipping || motor.IsRagdolling) { _moveTime = 0f; return; }
        if ((_moveTime -= dt) > 0f) { _wasAirborne |= !onFloor; return; }
        if (Player.Idling.Doing == IdleBrain.State.Acting)
        {
            Vector3 to = Player.GlobalBasis.Inverse() * (Player.Idling.Spot - Player.GlobalPosition);
            if (new Vector2(to.X, to.Z).LengthSquared() > 0.01f) _yaw = Mathf.Atan2(to.X, to.Z);
            Play("drink", 0.5f, 0.35f);
            return;
        }
        if (Wrestled is { Victim: not null } hold && (hold.Ground != ParkourClasses.GroundPosition.None || hold.Locked != null || hold.Move == ParkourClasses.HoldMove.Swing))
        {
            if (hold.Locked is { } locked) { _lock = 0f; Play(locked.Clip, 1f / hold.LockTime, 0.22f); return; }
            if (Current.StartsWith("ground_") && _lock > 0f) return;
            _lock = 0f;
            Play(hold.Ground switch
            {
                ParkourClasses.GroundPosition.FullMount => "mount_full", ParkourClasses.GroundPosition.SideControl => "mount_side",
                ParkourClasses.GroundPosition.BackControl => "mount_back", ParkourClasses.GroundPosition.HalfGuard => "mount_half", _ => "swing_round",
            }, hold.Ground == ParkourClasses.GroundPosition.None ? 1f + 1.5f * hold.MoveProgress : 0.7f, 0.18f);
            return;
        }
        if (Wrestled is { Clinching: true } && onFloor && (v with { Y = 0f }).Length() < 0.4f) { _lock = 0f; Play("tie_up", 0.55f, 0.2f); return; }
        if (Current.StartsWith("mount_") || Current.StartsWith("lock_") || Current is "swing_round" or "elbow_drop" or "heads_drop" && onFloor) _lock = 0f;
        if (shoving && onFloor && Current != "two_hand_shove") { OneShot("two_hand_shove", 0f, 0.99f, shover.Duration * (1f - shover.Progress)); return; }
        if (motor.IsLimbClimbing)
        {
            _wasAirborne = true;
            Play("idle", 0.6f, 0.25f); // the limbs are placed one by one on top of it
            return;
        }
        if (motor.IsSqueezing)
        {
            _lock = 0f;
            Play("strafe_right", Pace("strafe_right", speed), 0.2f);
            return;
        }
        if (motor.IsHandstanding)
        {
            float over = motor.GymTurn / Mathf.Pi;
            if (over < 0.99f) Hold("handstand_up", over);
            else if (over > 1.01f) Hold("handstand_over", over - 1f);
            else if (_moveTime > 0f && _lock > 0f) return;  // a kick thrown from it
            else Play("handstand", 0.25f + 1.1f * speed, 0.2f);
            (_lock, _wasAirborne) = (0f, false);
            return;
        }
        if (motor.IsHolding)
        {
            _wasAirborne = true;
            if (motor.IsClimbingPipe) Play("crouch_idle", 1f, 0.3f);
            else if (!motor.IsOnPole) Play(motor.IsGiantSwing ? "giant_swing" : "ledge_hang", 1f, motor.IsGiantSwing ? 0.3f : 0.15f);
            else Play("pole_climb", motor.PoleClimb > -2f ? motor.PoleClimb * 1.2f : 0f, 0.15f);
            return;
        }
        if (motor.IsCrouching)
        {
            _wasAirborne = false;
            if (_supine > 0.5f && !motor.IsProne) GetUp(false, motor.ScaleDuration(0.5f), 0.7f);
            if (_lock > 0f && Current == (motor.IsSupine ? "back_dive" : "sit_up")) return;
            _lock = 0f;
            _crawlTime = motor.IsCrawling ? _crawlTime + dt : 0f;
            if (motor.IsDiving) { Play(motor.IsSupine ? "back_dive" : "prone_aim", 1f, 0.12f); return; }
            if (Current == "back_dive" && motor.IsSupine) return;       // until LieBack
            // Lying still holds the pose, but only once it has blended in: at rate 0 the blend would never finish
            if (motor.IsSupine) { if (speed > 0.1f) Play("supine_crawl", speed * 1.6f, 0.3f); else Play("supine_aim", 1f, 0.4f); }
            else if (motor.IsProne && speed <= 0.1f && _crawlTime > 0.35f) Play("prone_aim", 1f, 0.3f);
            else if (motor.IsCrawling) Play("crawl", speed > 0.1f || _crawlTime > 0.35f ? speed : 0.7f, 0.25f);
            else if (speed > 0.2f) Play("crouch_walk", Pace("crouch_walk", speed), 0.2f);
            else Play("crouch_idle", 1f, 0.2f);
            return;
        }
        if (motor.IsVaulting)
        {
            if (motor.Vault == VaultKind.Handspring)
            {
                const float push = 3.75f; // where the clip's hands leave the ground
                Hold("handspring", motor.VaultTurn < push ? motor.VaultTurn / push * 0.42f : Mathf.Lerp(0.42f, 0.99f, (motor.VaultTurn - push) / (Mathf.Tau - push)));
            }
            else if (!motor.IsVaultFlip)
            {
                string side = Player.Weapons.IsRaised || motor.VaultSide < 0f ? "_left" : "_right"; // the hand that goes down
                Play(motor.Vault switch { VaultKind.Kong => "vault_kong", VaultKind.Step => "vault_step", VaultKind.Speed => "vault_speed" + side, _ => "vault_lazy" + side }, 1f / motor.VaultDuration, 0.09f);
            }
            return;
        }
        if (motor.IsOnLedge)
        {
            if (motor.IsHanging) Play("ledge_hang", 1f, 0.15f);
            _wasAirborne = true;
            return;
        }
        if (motor.IsBracing)
        {
            _lock = 0f;
            Play(motor.BraceProgress < 0.25f ? "walk" : "idle", 1f, 0.12f);
            return;
        }
        if (motor.IsSkidding)
        {
            _lock = 0f;
            _wasAirborne = false;
            Play("idle", 1f, 0.15f);
            return;
        }
        if (motor.IsWallClimbing)
        {
            _wasAirborne = true;
            Play("wall_climb", 1.9f, 0.08f);
            Hands.ClimbPhase = _feet.ClimbPhase = Current == "wall_climb" ? (float)_anim.CurrentAnimationPosition : 0f;
            return;
        }
        if (motor.IsWallRunning)
        {
            bool wallOnRight = Player.Velocity.Cross(Vector3.Up).Dot(motor.WallNormal) < 0f;
            _wasAirborne = true;
            Play(wallOnRight ? "wall_run_right" : "wall_run_left", speed / 5f, 0.12f);
            return;
        }
        if (motor.IsSliding)
        {
            if (_lock <= 0f) Play("slide", 1f, 0.1f);
            return;
        }

        // Touching down ends a jump clip early, but not a roll or dash
        if (onFloor && Current == "wall_kick" || Current == "land" && (speed > 0.5f || !onFloor)) _lock = 0f;
        if (Current is "push_up" or "sit_up" && !motor.IsRising) _lock = 0f;
        if (_lock > 0f || motor.IsMantling) return;

        if (_leaping && !onFloor && v.Y != 0f) { _wasAirborne = true; WindJump(v.Y); if (_leaping) return; }
        if (_airTime > 0.1f)
        {
            _wasAirborne = true;
            Play(motor.IsDropping && _airTime < 0.7f ? "idle" : _airClip, 1f, 0.2f); // a drop hangs straight, a jump doesn't
            return;
        }
        if (!onFloor) return;

        _airClip = "jump_air";
        _wasAirborne = _leaping = false;

        if (LeansOnWall(speed, motor))
        {
            Play(LeanFacing(motor, out float side) ? "lean_back" : side > 0f ? "lean_side_left" : "lean_side_right", 1f, 0.3f);
            return;
        }
        if (speed > 0.4f) _together = false;
        if (speed < 0.15f && (_together || motor.IsBalancing)) { Play(_together || motor.BeamDirection == Vector3.Zero ? "feet_together" : "beam_idle", 1f, 0.25f); return; }

        // Stance clip at rest and while guard-creeping (slow); faster
        // steps use gait clips with guard hands over them.
        if (Player.Classes is { KitHasButtons: true, Kit.StandsIn: { } stance }
            && (speed <= 0.15f || stance.Walks || (Player.Classes.Self.Guarding && speed <= 0.7f)) && !motor.IsBalancing)
        {
            Play(stance.Clip, stance.Rate, 0.15f);
            if (stance.At > 0f && Mathf.Abs(stance.At - (float)_anim.CurrentAnimationPosition) is > 0.08f and < 0.92f) _anim.Seek(stance.At, true);
            return;
        }

        // Facing the view, stepping back and to the side have their own steps; faster than that, the hips turn and the chest stays square
        if (_backward && speed > 0.15f && !motor.IsBalancing) { Play("walk_back", Mathf.Max(Pace("walk_back", speed), 0.4f), 0.2f); return; }
        if (_strafe != 0f && speed > 0.15f && !motor.IsBalancing) { string side = _strafe < 0f ? "strafe_right" : "strafe_left"; Play(side, Mathf.Max(Pace(side, speed), 0.3f), 0.2f); return; }

        // Each gait holds on a little past its threshold, so it doesn't flicker at the edge
        bool Above(float limit, params string[] faster) => speed > limit - (System.Array.IndexOf(faster, Current) >= 0 ? 0.15f : 0f);
        if (speed > 4f && (Player.IsSprinting || Above(6.8f, "sprint"))) Play("sprint", Pace("sprint", speed), 0.15f);
        else if (Above(2.4f, "jog", "sprint")) Play("jog", Pace("jog", speed), 0.2f);
        else if (motor.IsBalancing && _lock <= 0f && speed < 2.4f) Play("beam_walk", Mathf.Max(speed / 0.8f, 0.35f), 0.25f);
        else if (motor.Clumsiness > 0.4f && speed > 0.15f) Play("drunk_walk", Mathf.Max(speed / 0.9f, 0.4f), 0.25f);
        else if (Above(1.1f, "walk", "jog", "sprint")) Play("walk", Pace("walk", speed), 0.2f);
        else if (speed > 0.15f) Play("slow_walk", Mathf.Max(Pace("slow_walk", speed), 0.4f), 0.25f);
        else Play("idle", 1f, 0.25f);
    }

    // Waiting in cover at a wall: back to it when looking away from it, else a shoulder on it. Aiming, the body comes off it.
    private bool LeansOnWall(float speed, ParkourMotor motor) => motor.IsTakingCover && !motor.IsLowCover && speed < 0.5f && !Player.Weapons.IsRaised
        && (!FacesView || LeanFacing(motor, out _));

    // True with the back to the wall; else side is 1 with the left shoulder on it, -1 with the right
    private bool LeanFacing(ParkourMotor motor, out float side)
    {
        Vector3 view = Player.GlobalBasis.Inverse() * motor.CoverNormal; // the view looks along -Z
        if (Mathf.Abs(view.X) > 0.3f) _leanSide = Mathf.Sign(view.X);
        side = _leanSide;
        return -view.Z > 0.5f;
    }

    // The body hangs clear of the wall so its collider fits; the model itself hangs close to it.
    private void LeanToWall(float dt, float speed, ParkourMotor motor)
    {
        Vector3 goal = Vector3.Zero;
        if (motor.IsOnLedge)
        {
            float close = motor.IsLedgeClimbing ? 1f - motor.LedgeProgress : 1f;
            goal = Player.GlobalBasis.Inverse() * -motor.LedgeNormal * (motor.HangDistance - Mathf.Lerp(0.17f, 0.35f, Legs.OnWall)) * close;
        }
        else if (LeansOnWall(speed, motor)) goal = Player.GlobalBasis.Inverse() * motor.CoverNormal * 0.12f; // the feet stand off, for a lean that shows
        else if (motor.IsLimbClimbing) goal = Player.GlobalBasis.Inverse() * -motor.ClimbNormal * 0.1f;
        // One-handed, the body hangs under the hand that holds on, and swings out as it turns to aim
        _oneHand = Mathf.MoveToward(_oneHand, motor.OneHanded ? 1f : 0f, dt * 5f);
        if (motor.IsHanging && _oneHand > 0f)
        {
            Vector3 right = Vector3.Up.Cross(motor.LedgeNormal);
            float open = Mathf.Clamp(-OpenAngle(motor) / 1.9f, 0f, 1f);
            goal += Player.GlobalBasis.Inverse() * (right * -0.17f * open + motor.LedgeNormal * 0.06f * open + Vector3.Up * 0.05f) * _oneHand;
        }
        _wallLean = _wallLean.Lerp(goal, 1f - Mathf.Exp(-18f * dt));
    }

    // How far the body turns from the wall toward the aim. It opens to the right, away from the hand that holds on.
    private float OpenAngle(ParkourMotor motor)
    {
        Vector3 aim = Player.Weapons.AimPoint - Player.GlobalPosition;
        float angle = (-motor.LedgeNormal).SignedAngleTo(new Vector3(aim.X, 0f, aim.Z).Normalized(), Vector3.Up);
        if (angle > 1.9f) angle -= Mathf.Tau;
        return Mathf.Clamp(angle, -1.9f, 0.35f);
    }

    // Standing still, the feet stay where they are while the camera goes round, until it is far enough to step round after it.
    // Seen from inside or aiming, the body follows the view at once and only the feet lag. Returns true while it sets the facing.
    private bool TurnInPlace(float dt, float speed, bool facesView, ParkourMotor motor)
    {
        float now = Player.GlobalRotation.Y, turned = Mathf.Wrap(now - _bodyYaw, -Mathf.Pi, Mathf.Pi);
        _bodyYaw = now;
        _turned = Mathf.Abs(turned) > 1f ? 0f : turned;
        bool still = speed < 0.15f && Player.IsOnFloor() && _lock <= 0f && (Current == "idle" || Current is "box_stance" or "karate_front_stance" or "karate_back_stance") && !motor.IsCrouching && !motor.IsBalancing && !motor.IsSkidding
            && !motor.IsBracing && !motor.IsDashing && !motor.IsHolding && !motor.IsOnLedge && !motor.IsMantling && !motor.IsVaulting && !motor.IsFlipping
            && !motor.IsLimbClimbing && !motor.IsRolling && !motor.IsSliding && !motor.IsSqueezing && !motor.IsFallen && !motor.IsRagdolling;
        if (!still || Mathf.Abs(turned) > 1f) // moving, or put somewhere else
        {
            if (_turnClock >= 0f || !still) _feet.StopTurn();
            _turnClock = -1f;
            _feetBehind = 0f;
            return false;
        }
        if (facesView)
        {
            _turnClock = -1f;
            _feetBehind += turned;
            if (Mathf.Abs(_feetBehind) > 0.35f && !_feet.IsTurning)
            {
                _feet.Turn(motor.ScaleDuration(0.3f), _feetBehind > 0f);
                _feetBehind = 0f;
            }
            return false;
        }
        _yaw -= turned; // hold the facing in the world
        float off = Mathf.Wrap(Mathf.Pi - _yaw, -Mathf.Pi, Mathf.Pi);
        if (_turnClock < 0f && Mathf.Abs(off) > TurnInPlaceAngle)
        {
            _turnClock = 0f;
            _turnFrom = now + _yaw;
            _feet.Turn(motor.ScaleDuration(TurnInPlaceTime), off > 0f);
        }
        if (_turnClock >= 0f)
        {
            _turnClock += dt / motor.ScaleDuration(TurnInPlaceTime);
            float way = Mathf.Wrap(now + Mathf.Pi - _turnFrom, -Mathf.Pi, Mathf.Pi);
            _yaw = _turnFrom + way * Mathf.SmoothStep(0f, 1f, Mathf.Min(_turnClock, 1f)) - now;
            if (_turnClock >= 1f) _turnClock = -1f;
        }
        return true;
    }

    // Face the direction of travel; face the ledge while mantling or hanging.
    private void Turn(float dt, Vector3 velocity, float speed, ParkourMotor motor)
    {
        bool mantling = motor.IsMantling || motor.IsOnLedge;
        if (Wrestled is { Faces: { } faces })
        {
            // On top of someone, or swinging them round: turned to them whatever the camera does
            Vector3 way = Player.GlobalBasis.Inverse() * faces;
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(way.X, way.Z), 1f - Mathf.Exp(-(Wrestled.Move == ParkourClasses.HoldMove.Swing ? 60f : TurnSpeed) * dt));
            (_backward, _strafe, Upper.Square) = (false, 0f, 0f);
            return;
        }
        if (TurnInPlace(dt, speed, Player.Camera.View == CameraView.FirstPerson || Player.Weapons.IsRaised || Player.Classes.FacesView, motor)) return;
        if (LeansOnWall(speed, motor))
        {
            Vector3 way = Player.GlobalBasis.Inverse() * motor.CoverNormal;
            if (!LeanFacing(motor, out float side)) way = way.Rotated(Vector3.Up, side * Mathf.Pi / 2f);
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(way.X, way.Z), 1f - Mathf.Exp(-0.7f * TurnSpeed * dt));
            return;
        }
        if (motor.IsSkidding)
        {
            // Faces the way it slides, then swings round to push off the other way
            Vector3 way = Player.GlobalBasis.Inverse() * (motor.SkidReversing && motor.SkidProgress > 0.6f ? -motor.SkidDirection : motor.SkidDirection);
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(way.X, way.Z), 1f - Mathf.Exp(-TurnSpeed * dt));
            return;
        }
        if (motor.IsFallen || motor.IsRagdolling) return;
        if (motor.IsRising) { _yaw -= _turned; return; }
        if (motor.IsFlipping && motor.Flip is FlipKind.WallSpin or FlipKind.KipUp) return; // turned in Tilt
        if (motor.IsSqueezing)
        {
            // Shoulder first
            Vector3 way = Player.GlobalBasis.Inverse() * motor.SqueezeAxis;
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(way.X, way.Z) + Mathf.Pi / 2f, 1f - Mathf.Exp(-TurnSpeed * dt));
            return;
        }
        if (motor.IsSupine)
        {
            // Lies as it was, whichever way they look; pushing along, in line with the way it goes, head or feet first
            (_backward, _strafe, Upper.Square) = (false, 0f, 0f);
            _yaw -= _turned;
            if (speed < 0.1f || Current == "back_dive" && !motor.IsDiving) return;
            Vector3 way = Player.GlobalBasis.Inverse() * velocity;
            if (motor.IsDiving) { _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(-way.X, -way.Z), 1f - Mathf.Exp(-TurnSpeed * dt)); return; }    // feet last
            float along = Mathf.Atan2(way.X, way.Z);
            if (Mathf.Abs(Mathf.AngleDifference(_yaw, along)) > Mathf.Pi / 2f) along += Mathf.Pi;
            _yaw = Mathf.LerpAngle(_yaw, along, 1f - Mathf.Exp(-0.3f * TurnSpeed * dt));
            return;
        }
        if (motor.IsLimbClimbing)
        {
            Vector3 wall = Player.GlobalBasis.Inverse() * -motor.ClimbNormal;
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(wall.X, wall.Z), 1f - Mathf.Exp(-TurnSpeed * dt));
            return;
        }
        if (motor.IsHolding)
        {
            Vector3 face = Player.GlobalBasis.Inverse() * (motor.IsOnZip || motor.IsOnPipe ? motor.LineDirection : motor.SwingForward);
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(face.X, face.Z), 1f - Mathf.Exp(-TurnSpeed * dt));
            return;
        }
        // From inside the body, or aiming, it faces where you look; running backward plays the steps in reverse
        bool firstPerson = FacesView;
        (_backward, Upper.Square) = (false, 0f);
        float strafed = _strafe;
        _strafe = 0f;
        if (!mantling && !motor.IsFlipping && !motor.IsHandstanding && !motor.IsRolling && !motor.IsWallRunning && !motor.IsSliding && !motor.IsWallJumping && firstPerson)
        {
            // Someone held may have swung off to one side: turned to them, with the legs still going the way it walks
            float aside = Wrestled is { Victim: not null } hold ? Player.Classes.Self.Facing.SignedAngleTo(hold.Toward, Vector3.Up) : 0f;
            Vector3 way = (Player.GlobalBasis.Inverse() * velocity).Rotated(Vector3.Up, -aside);
            _backward = speed > 0.15f && way.Z > 0.1f && Player.IsOnFloor();
            float turn = speed < 0.15f ? 0f : Mathf.Atan2(way.X, -way.Z);
            if (_backward) turn = Mathf.Wrap(turn + Mathf.Pi, -Mathf.Pi, Mathf.Pi);
            if (motor.IsDashing || Current.StartsWith("side_step") || Current == "dodge_back") turn = 0f; // steps aside with the eyes on the target
            else if (!_backward && Player.IsOnFloor() && !motor.IsCrouching && speed > 0.15f && speed < (strafed != 0f ? 3f : 2.6f) && Mathf.Abs(turn) > 1f) (_strafe, turn) = (Mathf.Sign(turn), 0f);
            turn = Mathf.Clamp(turn, _backward ? -0.5f : -0.8f, _backward ? 0.5f : 0.8f);
            Upper.Square = turn;
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Pi - turn + aside, 1f - Mathf.Exp(-TurnSpeed * dt));
            return;
        }
        bool drifting = !Player.IsOnFloor() && !mantling && !motor.IsFlipping && !motor.IsWallRunning && !motor.IsWallJumping && !motor.IsVaulting && motor.AirFacing != Vector3.Zero;
        if (drifting) velocity = motor.AirFacing; // steering in the air doesn't turn the body
        else if (!mantling && !motor.IsFlipping && !motor.IsHandstanding && !motor.IsRolling && speed < 0.15f) return;
        Vector3 local = motor.IsHandstanding ? Player.GlobalBasis.Inverse() * motor.HandstandFacing : motor.IsFlipping ? Player.GlobalBasis.Inverse() * motor.FlipFacing : motor.IsRolling ? Player.GlobalBasis.Inverse() * motor.RollFacing : motor.IsOnLedge ? Player.GlobalBasis.Inverse() * -motor.LedgeNormal : mantling ? Player.GlobalBasis.Inverse() * -motor.MantleNormal : Player.GlobalBasis.Inverse() * velocity;
        float yaw = Mathf.Atan2(local.X, local.Z);
        if (motor.IsHanging && motor.OneHanded) yaw += OpenAngle(motor);
        _yaw = Mathf.LerpAngle(_yaw, yaw, 1f - Mathf.Exp(-TurnSpeed * dt));
    }

    // Leans the whole model: cartwheeling through a side aerial, swaying and lurching when clumsy.
    private void Tilt(float dt, ParkourMotor motor, float speed)
    {
        float roll = 0f, pitch = 0f, pivot = 0f, lift = 0f;
        float arc = motor.IsVaulting ? Mathf.Sin(motor.VaultProgress * Mathf.Pi) : 0f, spin = 0f, dive = 0f;
        if (motor.IsVaulting)
        {
            if (motor.Vault == VaultKind.Speed) (roll, pivot) = (0.5f * arc * (Player.Weapons.IsRaised ? -1f : motor.VaultSide), 0.95f); // shoulders over the hand that is down, legs up on the other side
            else if (motor.Vault is VaultKind.Lazy or VaultKind.Spin) roll = -0.28f * arc * motor.VaultSide;
            else if (motor.Vault == VaultKind.Kong) { dive = 0.95f * Mathf.Sin(Mathf.Pow(motor.VaultProgress, 0.7f) * Mathf.Pi); pivot = 0.8f; }
            if (motor.Vault == VaultKind.Spin) spin = Mathf.Tau * Mathf.SmoothStep(0.1f, 0.95f, motor.VaultProgress) * motor.VaultSide;
        }
        else if (motor.IsCornerSwinging) roll = -0.35f * motor.CornerSide;
        else if (motor.IsFlipping && motor.Flip is FlipKind.SideLeft or FlipKind.SideRight)
        {
            float t = motor.FlipProgress;
            t += _tuckTurn * 4f * t * (1f - t);     // balled up it comes round sooner, stretched out later; both end on the feet
            roll = Mathf.Tau * t * t * (3f - 2f * t) * (motor.Flip == FlipKind.SideRight ? 1f : -1f);
            pivot = 0.95f; // turn around the hips
        }
        else if (motor.IsRolling && motor.Roll == RollKind.Dive360)
        {
            roll = Mathf.Tau * Mathf.SmoothStep(0f, 1f, motor.RollProgress);
            pivot = 0.5f;
        }
        else if (motor.IsRolling && motor.Roll is RollKind.Left or RollKind.Right)
        {
            roll = Mathf.Tau * Mathf.SmoothStep(0f, 1f, motor.RollProgress) * (motor.Roll == RollKind.Right ? 1f : -1f);
            pivot = 0.5f;
        }
        else if (!motor.IsFallen && !motor.IsOnLedge) roll = motor.Sway * 0.16f * Mathf.Min(speed / 2f, 1f);
        // Over onto the back: a roll along the body's length, the head staying where it is
        _supine = Mathf.MoveToward(_supine, motor.IsSupine && !motor.IsDiving && Current != "back_dive" ? 1f : 0f, dt / (motor.IsProne ? 0.55f : 0.3f));
        float over = Mathf.SmoothStep(0f, 1f, _supine);
        if (_supine > 0f) pivot = 0.17f;
        // A flip that lands or meets a wall early finishes its turn quickly instead of snapping upright
        _roll = motor.IsFlipping || motor.IsRolling ? roll : Mathf.LerpAngle(Mathf.Wrap(_roll, -Mathf.Pi, Mathf.Pi), roll, 1f - Mathf.Exp(-16f * dt));
        _climbLean = Mathf.Lerp(_climbLean, motor.IsWallClimbing ? -0.06f : 0f, 1f - Mathf.Exp(-14f * dt)); // feet on the wall
        _brace = Mathf.Lerp(_brace, motor.IsBracing ? 0.3f * Mathf.Sin(motor.BraceProgress * Mathf.Pi) : 0f, 1f - Mathf.Exp(-18f * dt)); // falls into the hands
        _skidLean = Mathf.Lerp(_skidLean, motor.IsSkidding ? -0.24f * (1f - motor.SkidProgress) : 0f, 1f - Mathf.Exp(-16f * dt)); // weight back over the heels
        // Knees give on landing, by how hard it was, then straighten; the first steps of a run lean into it
        _landClock = Mathf.Min(_landClock + dt, 10f);
        float give = _landClock < _landTime && Player.IsOnFloor() && !motor.IsRolling && !motor.IsFlipping ? Mathf.Sin(Mathf.Pi * Mathf.Sqrt(_landClock / _landTime)) : 0f;
        _landDip = Mathf.Lerp(_landDip, give * (0.05f + 0.4f * _landing) * (Current == "land" ? 0.25f : 1f), 1f - Mathf.Exp(-30f * dt));
        _startLean = Mathf.Lerp(_startLean, motor.IsStarting && speed > 1f ? 0.24f : 0f, 1f - Mathf.Exp(-(motor.IsStarting ? 20f : 6f) * dt));
        _dip = Mathf.Lerp(_dip, motor.IsSkidding ? 0.11f * (1f - 0.7f * motor.SkidProgress) : 0f, 1f - Mathf.Exp(-14f * dt)); // knees bent; StepFeet keeps the feet on the ground
        _lunge = Mathf.Lerp(_lunge, motor.IsLunging && !_backward ? 0.45f : 0f, 1f - Mathf.Exp(-14f * dt));
        _stanceLean = Mathf.Lerp(_stanceLean, motor.IsPlyoCharging ? 0.24f : motor.IsVaultPrimed ? 0.13f : 0f, 1f - Mathf.Exp(-20f * dt));
        _stanceDip = Mathf.Lerp(_stanceDip, motor.IsPlyoCharging ? 0.075f : motor.IsVaultPrimed ? 0.025f : 0f, 1f - Mathf.Exp(-20f * dt));
        pitch = _climbLean + _lunge + dive + _brace + _skidLean + _startLean + _landDip * 1.1f + _stanceLean;
        if (!Player.IsOnFloor() && !motor.IsFlipping && !motor.IsRolling && !motor.IsVaulting)
        {
            pitch += motor.AirSpinRotation.Y;
            if (motor.AirSpinRotation.Y != 0f) pivot = 0.95f;       // over about the hips, so the head doesn't go through the floor
            spin += motor.AirSpinRotation.X;
        }

        if (motor.IsFlipping && motor.Flip == FlipKind.RoundOff)
        {
            // A cartwheel that also turns half round, so it lands facing back the way it came
            float t = motor.FlipProgress;
            Vector3 heading = (Player.GlobalBasis.Inverse() * motor.FlipFacing).Normalized();
            _yaw = Mathf.Atan2(heading.X, heading.Z) + Mathf.Pi * Mathf.SmoothStep(0f, 1f, t);
            _roll = 0f;
            pivot = 0.95f;
            Player.Visual.Quaternion = new Quaternion(Vector3.Up.Cross(heading).Normalized(), Mathf.Tau * t) * new Quaternion(Vector3.Up, _yaw);
        }
        else if (motor.IsHandstanding || motor.IsCartwheel || motor.IsFlipping && motor.Flip is FlipKind.Handspring or FlipKind.Webster or FlipKind.KongSpring || motor.IsVaulting && motor.Vault == VaultKind.Handspring)
        {
            // Over about the hips. Upside down on straight arms they are a little higher than on the feet
            Vector3 heading = (Player.GlobalBasis.Inverse() * motor.GymHeading).Normalized();
            _roll = 0f;
            pivot = 0.95f;
            lift = motor.IsFlipping && motor.Flip is FlipKind.Webster or FlipKind.KongSpring ? 0f : 0.13f * Mathf.Pow(Mathf.Sin(motor.GymTurn * 0.5f), 2f);
            Player.Visual.Quaternion = new Quaternion(Vector3.Up.Cross(heading).Normalized(), motor.GymTurn) * new Quaternion(Vector3.Up, _yaw);
        }
        else if (motor.IsFlipping && motor.Flip == FlipKind.WallSpin)
        {
            // Flat against the wall, facing it, head leading along it
            Vector3 heading = (Player.GlobalBasis.Inverse() * motor.FlipFacing).Normalized();
            Vector3 wall = Player.GlobalBasis.Inverse() * -motor.WallNormal;
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(wall.X, wall.Z), 1f - Mathf.Exp(-20f * dt));
            _roll = 0f;
            pivot = 0.95f;
            Player.Visual.Quaternion = new Quaternion(Vector3.Up.Cross(heading).Normalized(), Mathf.Tau * motor.FlipProgress) * new Quaternion(Vector3.Up, _yaw);
        }
        else
        {
            // Boxer stance is visible: bladed, lead shoulder forward,
            // mirrored in southpaw; switching animates through square.
            float bladeGoal = Player.Classes is { InCombat: true, Kit: ParkourClasses.BoxerKit }
                ? ParkourClasses.StanceRules.Blade(Player.Southpaw) : 0f;
            _blade = Mathf.MoveToward(_blade, bladeGoal, dt * 3.2f);
            Player.Visual.Rotation = new Vector3(pitch, _yaw + spin + _blade, _roll + Mathf.Pi * over);
            // WIP professions pose procedurally (butterfly kick flat spin) until mocap lands
            if (Player.WipVisualPose is { } wipPose) { Player.Visual.Quaternion = wipPose; pivot = 0.95f; }
        }
        if (motor.IsOnBar || motor.IsRoping) _tipPivot = motor.IsOnBar ? 0.9f : 1.2f; else if (motor.IsBalancing) _tipPivot = 0f; // and stays there while it straightens up
        if (motor.IsOnBar) _tip = new Quaternion(Vector3.Up.Cross(motor.SwingForward).Normalized(), -motor.SwingAngle);
        else if (motor.IsRoping)
        {
            // Hung from the line: the head goes some of the way toward where it is fast
            Vector3 fast = (motor.RopeAnchor - Player.GlobalPosition).Normalized();
            Quaternion hung = new Quaternion(Vector3.Up, Vector3.Up.Slerp(fast, motor.IsRopeSwinging ? 0.7f : 0.45f).Normalized());
            _tip = _tip.Slerp(hung, 1f - Mathf.Exp(-9f * dt)).Normalized();
        }
        else if (motor.IsBalancing) _tip = _tip.Slerp(new Quaternion(Vector3.Up.Cross(motor.BeamSide).Normalized(), 0.45f * motor.Lean), 1f - Mathf.Exp(-12f * dt)).Normalized();
        else if (LeansOnWall(speed, motor))
        {
            // As far over as brings the shoulders to the wall
            float gap = (Player.GlobalPosition - motor.CoverPoint).Dot(motor.CoverNormal) + 0.12f - (LeanFacing(motor, out _) ? 0.14f : 0.23f);
            _tipPivot = 0f;
            _tip = _tip.Slerp(new Quaternion(Vector3.Up.Cross(-motor.CoverNormal).Normalized(), Mathf.Clamp(gap / 1.4f, 0f, 0.26f)), 1f - Mathf.Exp(-8f * dt)).Normalized();
        }
        else _tip = _tip.Slerp(Quaternion.Identity, 1f - Mathf.Exp(-7f * dt)).Normalized();
        if (_tip.GetAngle() > 0.001f)
        {
            // Tilts that belong to the world rather than the model: a swing, or a wobble on a beam
            Quaternion body = Player.GlobalBasis.GetRotationQuaternion();
            Player.Visual.Quaternion = body.Inverse() * _tip * body * Player.Visual.Quaternion;
            if (_tipPivot > 0f && !motor.IsVaulting) pivot = _tipPivot;
        }
        Vector3 up = Player.Visual.Basis.Y.Normalized();
        _tiltOffset = (Vector3.Up - up) * pivot + Vector3.Up * (lift - _stanceDip);
        _feet.Dropped = _dip + _landDip + _feet.HipDrop + (Player.IsOnFloor() ? Reel.HipDrop + Slip.HipDrop : 0f);
        _feet.Ahead = Player.IsOnFloor() ? Player.GlobalBasis.Inverse() * Player.Classes.Self.Facing * Player.Classes.HipsAhead : Vector3.Zero;
        Player.Visual.Position = _wallLean + _tiltOffset + Vector3.Down * _feet.Dropped + Vector3.Up * (Player.WipVisualLift + ClimbLift(motor, dt)) + Player.GlobalBasis.Inverse() * Player.Smoother.Offset + Player.Camera.Settle + _feet.Ahead
            + Player.GlobalBasis.Inverse() * _pull.Step(Player.GlobalPosition, Pulls(motor), dt);
        if (motor.FlipTwist == 0f) return;
        // A twist turns about the body's own length, through the hips, whatever way up they are
        if (_hipsBone < 0) (_hipsBone, _neckBone) = (Bone("Hips"), Bone("Neck"));
        Vector3 hips = _skeleton.ToGlobal(_skeleton.GetBoneGlobalPose(_hipsBone).Origin), neck = _skeleton.ToGlobal(_skeleton.GetBoneGlobalPose(_neckBone).Origin);
        var turn = new Basis((neck - hips).Normalized(), motor.FlipTwist);
        Player.Visual.GlobalTransform = new Transform3D(turn, hips - turn * hips) * Player.Visual.GlobalTransform;
    }

    private Vector3 _wallLean, _tiltOffset;
    private float _leanSide = 1f;
    private float _roll, _climbLean, _lunge, _brace, _skidLean, _dip, _oneHand, _landing, _landClock = 10f, _landTime = 1f, _landDip, _startLean, _tipPivot, _turned;
    private Quaternion _tip = Quaternion.Identity; // normalized at each step, since rounding adds up and Slerp then throws

    // What a cross-fade of this long comes to when speeds are kept: it starts gently, so it takes longer to settle
    private static float Settling(float blend) => blend <= 0f ? 0f : Mathf.Clamp(blend * 1.6f + 0.08f, 0.16f, 0.6f);

    private void Play(string clip, float rate, float blend)
    {
        if (Current != clip)
        {
            _anim.SpeedScale = 1f; // a clip begun while the last one still runs backward counts as already over, and never plays
            _anim.Play(clip, 0.0);
            _anim.Advance(0.0);
            _inertia.Begin(Settling(blend));
        }
        _anim.SpeedScale = _backward && clip is ("crouch_walk" or "crawl") ? -rate : rate;
        Current = clip;
    }

    private int _hipsBone = -1, _neckBone = -1;
    private int Bone(string name) { for (int i = 0; i < _skeleton.GetBoneCount(); i++) if (_skeleton.GetBoneName(i).EndsWith(name)) return i; return 0; }

    // Between the tucked and the straight version of a flip, at the same point of it
    private void ShapeFlip(ParkourMotor motor)
    {
        if (!motor.IsFlipping || Current != (motor.IsLayout ? "backflip" : "backflip_layout")) return;
        double at = _anim.CurrentAnimationPosition;
        float rate = _anim.SpeedScale;
        _anim.Play(Current = motor.IsLayout ? "backflip_layout" : "backflip", 0.0);
        _inertia.Begin(Settling(0.12f));
        _anim.Seek(at, true);
        _anim.SpeedScale = rate;
    }

    // A clip held at this point of it, for a move that something else times
    private void Hold(string clip, float at)
    {
        Play(clip, 0f, 0.12f);
        _anim.Seek(Mathf.Clamp(at, 0f, 0.99f), true);
    }

    // The other kind of side aerial, from the same point in it
    private void SwapAerial(ParkourMotor motor)
    {
        float at = (float)_anim.CurrentAnimationPosition, rate = _anim.SpeedScale;
        _tucked = !_tucked;
        _anim.Play(Current = AerialClip(motor.Flip), 0.0);
        _inertia.Begin(Settling(0.12f));
        _anim.Seek(at, true);
        _anim.SpeedScale = rate;
    }

    // Play clip from..to (seconds in the clip) over the given duration.
    private void OneShot(string clip, float from, float to, float duration, float blend = 0.08f)
    {
        _anim.SpeedScale = 1f; // as in Play
        _anim.Play(clip, 0.0);
        _inertia.Begin(Settling(blend));
        _anim.Advance(0.0);
        _anim.Seek(from, true);
        _anim.SpeedScale = (to - from) / duration;
        _lock = duration;
        Current = clip;
    }
}
