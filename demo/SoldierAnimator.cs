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

    private readonly System.Collections.Generic.Dictionary<string, float> _gaits = new();
    private Skeleton3D _skeleton;

    // The rate at which a gait's feet keep pace with the ground
    private float Pace(string gait, float speed) => _gaits[gait] > 0f ? speed / (_gaits[gait] * _skeleton.GlobalBasis.Scale.X) : 1f;

    public bool IsTurningInPlace => _feet.IsTurning;

    private StepFeet _feet;
    private float _bodyYaw, _turnFrom, _turnClock = -1f, _feetBehind;

    public string Current { get; private set; } = "";

    private AnimationPlayer _anim;
    private float _lock;       // seconds a one-shot clip holds before movement clips resume
    private string _airClip = "jump_air";
    private float _airTime;
    private bool _wasAirborne;
    private bool _fellFront;
    private bool _ragdolled;
    private bool _backward;
    private float _crawlTime;
    private float _lurch;      // forward pitch of a stumble, fades out
    private float _yaw = Mathf.Pi;

    public override void _Ready()
    {
        _anim = (AnimationPlayer)Player.Visual.FindChildren("*", "AnimationPlayer", true, false)[0];
        foreach (var name in new[] { "idle", "slow_walk", "walk", "jog", "sprint", "jump_air", "wall_kick_air", "slide", "wall_run_left", "wall_run_right", "ledge_hang", "drunk_walk", "aerial", "crouch_idle", "crouch_walk", "crawl", "beam_walk", "pole_climb", "strafe_left", "strafe_right" })
            _anim.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;

        var motor = Player.Motor;
        PoseClips.AddTo(_anim, (Skeleton3D)Player.Visual.FindChildren("*", "Skeleton3D", true, false)[0]);
        SetUpHands(motor);
        motor.Dashed += () => OneShot("dash", 0.35f, 1.1f, motor.ScaleDuration(0.4f));
        motor.Lunged += () => OneShot("dash", 0.55f, 0.95f, motor.ScaleDuration(motor.LungeBaseDuration));
        motor.LungeEnded += () => _lock = 0f;
        motor.WallKicked += () => { OneShot("wall_kick", 0.12f, 0.96f, 0.5f); _airClip = "wall_kick_air"; };
        motor.SlideStarted += () => OneShot("slide_start", 0.2f, 0.45f, 0.18f);
        motor.SlideEnded += () => _lock = 0f;
        motor.WallRunStarted += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.RollEnded += () => { if (Current is "roll" or "crouch_idle") _lock = 0f; };
        motor.MantleStarted += () => OneShot("mantle", 0f, 0.62f, motor.ScaleDuration(motor.MantleBaseDuration));
        motor.MantleEnded += () => { _lock = 0f; _wasAirborne = false; _airTime = 0f; };
        motor.Rolled += () =>
        {
            float time = motor.ScaleDuration(motor.RollBaseDuration);
            if (motor.Roll == RollKind.Forward) OneShot("roll", 0.5f, 1.3f, time);
            else if (motor.Roll == RollKind.Back) OneShot("roll", 1.3f, 0.5f, time);
            else { Play("crouch_idle", 1f, 0.1f); _lock = time; }
            _wasAirborne = false; };
        motor.LedgeGrabbed += () => _lock = 0f;
        motor.LedgeLowered += () => OneShot("ledge_climb", 2.5f, 0f, motor.ScaleDuration(motor.LedgeClimbBaseDuration * 0.9f));
        motor.CatLeaped += () => { OneShot("jump_start", 0.2f, 0.9f, 0.45f); _airClip = "jump_air"; };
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
            if (kind == FlipKind.Front) OneShot("backflip", 1.12f, 0f, motor.FlipDuration); // reversed; from the very last frame it wouldn't play
            else if (kind == FlipKind.Back) OneShot("backflip", 0f, 1.15f, motor.FlipDuration);
            else OneShot(kind switch { FlipKind.RoundOff => "round_off", FlipKind.WallSpin => "wall_spin", FlipKind.SideLeft => "side_aerial_left", _ => "side_aerial_right" }, 0f, 0.99f, motor.FlipDuration);
            _wasAirborne = true;
        };
        motor.VaultStarted += () => { _lock = 0f; if (motor.IsVaultFlip) OneShot("backflip", 1.12f, 0f, motor.VaultDuration); };
        motor.PrecisionJumped += () => OneShot("jump_start", 0.2f, 0.9f, 0.45f);
        motor.PrecisionLanded += () => { OneShot("land", 0.15f, 1f, 0.4f); _wasAirborne = false; };
        motor.BarGrabbed += () => _lock = 0f;
        motor.BarReleased += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.PoleGrabbed += () => _lock = 0f;
        motor.PoleReleased += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.WallClimbStarted += () => _lock = 0f;
        motor.VaultEnded += () => { _lock = 0f; _wasAirborne = false; _airTime = 0f; };
        motor.FlipEnded += () => _lock = 0f;
        motor.Stumbled += () => { OneShot("drunk_walk", 0f, 1.5f, 0.55f); _lurch = 1f; };
        motor.Fell += front => { _fellFront = front; if (front) OneShot("fall_front", 1.7f, 3.85f, 0.75f); else OneShot("fall_back", 0.06f, 0.56f, 0.6f); };
        motor.GettingUp += () =>
        {
            if (_ragdolled)
            {
                // Get up from the way the body is lying
                Vector3 face = Player.GlobalBasis.Inverse() * motor.GetUpFacing;
                _yaw = Mathf.Atan2(face.X, face.Z);
                _ragdolled = false;
            }
            if (_fellFront) OneShot("fall_front", 3.85f, 1.2f, motor.GetUpTime); else OneShot("get_up", 0.2f, 1.54f, motor.GetUpTime); };
        motor.RagdollStarted += () => { _lock = 0f; Play("idle", 0f, 0.1f); };
        motor.RagdollEnded += () => _ragdolled = true;
        motor.RagdollRecovered += () =>
        {
            Vector3 face = Player.GlobalBasis.Inverse() * motor.GetUpFacing;
            _yaw = Mathf.Atan2(face.X, face.Z);
            _ragdolled = false;
            _airClip = "jump_air";
            _airTime = Player.IsOnFloor() ? 0f : 1f;
        };
        motor.GotUp += () => { _lock = 0f; _wasAirborne = false; };
        motor.Landed += hard =>
        {
            (_landing, _landClock, _landTime) = (hard, 0f, 0.25f + 0.4f * hard);
            if (!motor.IsMantling && Current is "jump_air" or "wall_kick_air" or "jump_start") _lock = 0f;
        };
        Player.Jumped += () => OneShot("jump_start", 0.2f, 0.9f, 0.45f);
    }

    private void SetUpHands(ParkourMotor motor)
    {
        var skeleton = _skeleton = (Skeleton3D)Player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        foreach (var gait in new[] { "slow_walk", "walk", "jog", "sprint", "crouch_walk" }) _gaits[gait] = PoseClips.GaitSpeed(_anim, skeleton, gait);
        skeleton.AddChild(Upper = new UpperBody { Motor = motor });
        var ik = new HandIK();
        skeleton.AddChild(ik);
        var legs = StepFeet.LegIk();
        skeleton.AddChild(legs);
        AddChild(_feet = new StepFeet { Motor = motor, Ik = legs });
        skeleton.AddChild(new LooseLegs { Motor = motor });
        skeleton.AddChild(new ParkourRagdoll { Motor = motor });
        AddChild(Sounds = new MoveSounds { Motor = motor, Skeleton = skeleton });
        Player.Jumped += () => Sounds.Play("jump");
        AddChild(Impacts = new ImpactFx { Motor = motor, Camera = Player.Camera });
        AddChild(new StaminaMeter { Motor = motor });
        AddChild(Hints = new MoveHint { Motor = motor });
        var hands = new LedgeHands { Motor = motor, Ik = ik };
        AddChild(hands);
        AddChild(Player.Weapons = new ParkourWeapons.ParkourWeapons { Motor = motor, Ik = ik, Hands = hands, Skeleton = skeleton, Camera = Player.Camera.GetNode<Camera3D>("SpringArm/Camera") });
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var motor = Player.Motor;
        Vector3 v = Player.Velocity;
        float speed = new Vector2(v.X, v.Z).Length();

        Upper.ViewDirection = -Player.Camera.GlobalBasis.Z;
        Upper.Attention = Player.Weapons.IsRaised || Player.Camera.Inside > 0.5f || motor.IsHolding ? 0f : 1f;

        Turn(dt, v, speed, motor);
        LeanToWall(dt, motor);
        Tilt(dt, motor, speed);

        bool onFloor = Player.IsOnFloor();
        _airTime = onFloor || motor.IsMantling || motor.IsVaulting || motor.IsSteppingUp || motor.IsOnLedge || motor.IsHolding ? 0f : _airTime + dt;
        if (_lock > 0f) _lock -= dt;

        if (motor.IsFallen || motor.IsFlipping || motor.IsRagdolling) return;
        if (motor.IsSqueezing)
        {
            _lock = 0f;
            Play("strafe_right", speed / 1.6f, 0.2f);
            return;
        }
        if (motor.IsHolding)
        {
            _wasAirborne = true;
            if (motor.IsClimbingPipe) Play("crouch_idle", 1f, 0.3f);
            else if (!motor.IsOnPole) Play("ledge_hang", 1f, 0.15f);
            else Play("pole_climb", motor.PoleClimb > -2f ? motor.PoleClimb * 1.2f : 0f, 0.15f);
            return;
        }
        if (motor.IsCrouching)
        {
            _lock = 0f;
            _wasAirborne = false;
            _crawlTime = motor.IsCrawling ? _crawlTime + dt : 0f;
            // Lying still holds the pose, but only once it has blended in: at rate 0 the blend would never finish
            if (motor.IsCrawling) Play("crawl", speed > 0.1f || _crawlTime > 0.35f ? speed : 0.7f, 0.25f);
            else if (speed > 0.2f) Play("crouch_walk", Pace("crouch_walk", speed), 0.2f);
            else Play("crouch_idle", 1f, 0.2f);
            return;
        }
        if (motor.IsVaulting)
        {
            if (!motor.IsVaultFlip) 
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
            _feet.ClimbPhase = Current == "wall_climb" ? (float)_anim.CurrentAnimationPosition : 0f;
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
        if (onFloor && Current == "wall_kick") _lock = 0f;
        if (_lock > 0f || motor.IsMantling) return;

        if (_airTime > 0.1f)
        {
            _wasAirborne = true;
            Play(motor.IsDropping && _airTime < 0.7f ? "idle" : _airClip, 1f, 0.2f); // a drop hangs straight, a jump doesn't
            return;
        }
        if (!onFloor) return;

        _airClip = "jump_air";
        _wasAirborne = false;

        // Each gait holds on a little past its threshold, so it doesn't flicker at the edge
        bool Above(float limit, params string[] faster) => speed > limit - (System.Array.IndexOf(faster, Current) >= 0 ? 0.15f : 0f);
        if (speed > 4f && (Player.IsSprinting || Above(6.8f, "sprint"))) Play("sprint", Pace("sprint", speed), 0.15f);
        else if (Above(2.4f, "jog", "sprint")) Play("jog", Pace("jog", speed), 0.2f);
        else if (motor.IsBalancing && _lock <= 0f && speed < 2.4f) Play("beam_walk", speed / 0.8f, 0.25f);
        else if (motor.Clumsiness > 0.4f && speed > 0.15f) Play("drunk_walk", Mathf.Max(speed / 0.9f, 0.4f), 0.25f);
        else if (Above(1.1f, "walk", "jog", "sprint")) Play("walk", Pace("walk", speed), 0.2f);
        else if (speed > 0.15f) Play("slow_walk", Mathf.Max(Pace("slow_walk", speed), 0.4f), 0.25f);
        else Play("idle", 1f, 0.25f);
    }

    // The body hangs clear of the wall so its collider fits; the model itself hangs close to it.
    private void LeanToWall(float dt, ParkourMotor motor)
    {
        Vector3 goal = Vector3.Zero;
        if (motor.IsOnLedge)
        {
            float close = motor.IsLedgeClimbing ? 1f - motor.LedgeProgress : 1f;
            goal = Player.GlobalBasis.Inverse() * -motor.LedgeNormal * (motor.HangDistance - 0.17f) * close;
        }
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
        bool still = speed < 0.5f && Player.IsOnFloor() && _lock <= 0f && Current is "idle" && !motor.IsCrouching && !motor.IsBalancing && !motor.IsSkidding
            && !motor.IsBracing && !motor.IsDashing && !motor.IsHolding && !motor.IsOnLedge && !motor.IsMantling && !motor.IsVaulting && !motor.IsFlipping
            && !motor.IsRolling && !motor.IsSliding && !motor.IsSqueezing && !motor.IsFallen && !motor.IsRagdolling;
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
        if (TurnInPlace(dt, speed, Player.Camera.View == CameraView.FirstPerson || Player.Weapons.IsRaised || Player.Classes.FacesView, motor)) return;
        if (motor.IsSkidding)
        {
            // Faces the way it slides, then swings round to push off the other way
            Vector3 way = Player.GlobalBasis.Inverse() * (motor.SkidReversing && motor.SkidProgress > 0.6f ? -motor.SkidDirection : motor.SkidDirection);
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(way.X, way.Z), 1f - Mathf.Exp(-TurnSpeed * dt));
            return;
        }
        if (motor.IsFallen || motor.IsRagdolling) return;
        if (motor.IsFlipping && motor.Flip == FlipKind.WallSpin) return; // turned in Tilt
        if (motor.IsSqueezing)
        {
            // Shoulder first
            Vector3 way = Player.GlobalBasis.Inverse() * motor.SqueezeAxis;
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(way.X, way.Z) + Mathf.Pi / 2f, 1f - Mathf.Exp(-TurnSpeed * dt));
            return;
        }
        if (motor.IsHolding)
        {
            Vector3 face = Player.GlobalBasis.Inverse() * (motor.IsOnZip || motor.IsOnPipe ? motor.LineDirection : motor.SwingForward);
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Atan2(face.X, face.Z), 1f - Mathf.Exp(-TurnSpeed * dt));
            return;
        }
        // From inside the body, or aiming, it faces where you look; running backward plays the steps in reverse
        bool firstPerson = Player.Camera.View == CameraView.FirstPerson || Player.Weapons.IsRaised || Player.Classes.FacesView;
        _backward = false;
        if (!mantling && !motor.IsFlipping && !motor.IsRolling && !motor.IsWallRunning && !motor.IsSliding && !motor.IsWallJumping && firstPerson)
        {
            Vector3 way = Player.GlobalBasis.Inverse() * velocity;
            _backward = speed > 0.5f && way.Z > 0.1f && Player.IsOnFloor();
            float turn = speed < 0.5f ? 0f : Mathf.Atan2(way.X, -way.Z);
            if (_backward) turn = Mathf.Wrap(turn + Mathf.Pi, -Mathf.Pi, Mathf.Pi);
            _yaw = Mathf.LerpAngle(_yaw, Mathf.Pi - Mathf.Clamp(turn, -0.8f, 0.8f), 1f - Mathf.Exp(-TurnSpeed * dt));
            return;
        }
        bool drifting = !Player.IsOnFloor() && !mantling && !motor.IsFlipping && !motor.IsWallRunning && !motor.IsWallJumping && !motor.IsVaulting && motor.AirFacing != Vector3.Zero;
        if (drifting) velocity = motor.AirFacing; // steering in the air doesn't turn the body
        else if (!mantling && !motor.IsFlipping && !motor.IsRolling && speed < 0.5f) return;
        Vector3 local = motor.IsFlipping ? Player.GlobalBasis.Inverse() * motor.FlipFacing : motor.IsRolling ? Player.GlobalBasis.Inverse() * motor.RollFacing : motor.IsOnLedge ? Player.GlobalBasis.Inverse() * -motor.LedgeNormal : mantling ? Player.GlobalBasis.Inverse() * -motor.MantleNormal : Player.GlobalBasis.Inverse() * velocity;
        float yaw = Mathf.Atan2(local.X, local.Z);
        if (motor.IsHanging && motor.OneHanded) yaw += OpenAngle(motor);
        _yaw = Mathf.LerpAngle(_yaw, yaw, 1f - Mathf.Exp(-TurnSpeed * dt));
    }

    // Leans the whole model: cartwheeling through a side aerial, swaying and lurching when clumsy.
    private void Tilt(float dt, ParkourMotor motor, float speed)
    {
        float roll = 0f, pitch = 0f, pivot = 0f;
        float arc = motor.IsVaulting ? Mathf.Sin(motor.VaultProgress * Mathf.Pi) : 0f, spin = 0f, dive = 0f;
        if (motor.IsVaulting)
        {
            if (motor.Vault == VaultKind.Speed) roll = -0.32f * arc * (Player.Weapons.IsRaised ? -1f : motor.VaultSide);
            else if (motor.Vault is VaultKind.Lazy or VaultKind.Spin) roll = -0.28f * arc * motor.VaultSide;
            else if (motor.Vault == VaultKind.Kong) { dive = 0.95f * Mathf.Sin(Mathf.Pow(motor.VaultProgress, 0.7f) * Mathf.Pi); pivot = 0.8f; }
            if (motor.Vault == VaultKind.Spin) spin = Mathf.Tau * Mathf.SmoothStep(0.1f, 0.95f, motor.VaultProgress) * motor.VaultSide;
        }
        else if (motor.IsCornerSwinging) roll = -0.35f * motor.CornerSide;
        else if (motor.IsFlipping && motor.Flip is FlipKind.SideLeft or FlipKind.SideRight)
        {
            float t = motor.FlipProgress;
            roll = Mathf.Tau * t * t * (3f - 2f * t) * (motor.Flip == FlipKind.SideRight ? 1f : -1f);
            pivot = 0.95f; // turn around the hips
        }
        else if (motor.IsRolling && motor.Roll is RollKind.Left or RollKind.Right)
        {
            roll = Mathf.Tau * Mathf.SmoothStep(0f, 1f, motor.RollProgress) * (motor.Roll == RollKind.Right ? 1f : -1f);
            pivot = 0.5f;
        }
        else if (!motor.IsFallen && !motor.IsOnLedge) roll = motor.Sway * 0.16f * Mathf.Min(speed / 2f, 1f);
        // A flip that lands or meets a wall early finishes its turn quickly instead of snapping upright
        _roll = motor.IsFlipping || motor.IsRolling ? roll : Mathf.LerpAngle(Mathf.Wrap(_roll, -Mathf.Pi, Mathf.Pi), roll, 1f - Mathf.Exp(-16f * dt));
        _lurch = Mathf.MoveToward(_lurch, 0f, dt * 1.6f);
        _climbLean = Mathf.Lerp(_climbLean, motor.IsWallClimbing ? -0.45f : 0f, 1f - Mathf.Exp(-14f * dt)); // feet on the wall
        _brace = Mathf.Lerp(_brace, motor.IsBracing ? 0.3f * Mathf.Sin(motor.BraceProgress * Mathf.Pi) : 0f, 1f - Mathf.Exp(-18f * dt)); // falls into the hands
        _skidLean = Mathf.Lerp(_skidLean, motor.IsSkidding ? -0.38f * (1f - motor.SkidProgress) : 0f, 1f - Mathf.Exp(-16f * dt)); // weight back over the heels
        // Knees give on landing, by how hard it was, then straighten; the first steps of a run lean into it
        _landClock = Mathf.Min(_landClock + dt, 10f);
        float give = _landClock < _landTime && Player.IsOnFloor() && !motor.IsRolling && !motor.IsFlipping ? Mathf.Sin(Mathf.Pi * Mathf.Sqrt(_landClock / _landTime)) : 0f;
        _landDip = Mathf.Lerp(_landDip, give * (0.05f + 0.4f * _landing), 1f - Mathf.Exp(-30f * dt));
        _startLean = Mathf.Lerp(_startLean, motor.IsStarting && speed > 1f ? 0.24f : 0f, 1f - Mathf.Exp(-(motor.IsStarting ? 20f : 6f) * dt));
        _dip = Mathf.Lerp(_dip, motor.IsSkidding ? 0.17f * (1f - 0.7f * motor.SkidProgress) : 0f, 1f - Mathf.Exp(-14f * dt)); // knees bent; StepFeet keeps the feet on the ground
        _lunge = Mathf.Lerp(_lunge, motor.IsLunging && !_backward ? 0.45f : 0f, 1f - Mathf.Exp(-14f * dt));
        pitch = 0.5f * Mathf.Sin(_lurch * Mathf.Pi) + _climbLean + _lunge + dive + _brace + _skidLean + _startLean + _landDip * 1.1f;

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
        else Player.Visual.Rotation = new Vector3(pitch, _yaw + spin, _roll);
        if (motor.IsOnBar) _tip = new Quaternion(Vector3.Up.Cross(motor.SwingForward).Normalized(), -motor.SwingAngle);
        else if (motor.IsBalancing) _tip = _tip.Slerp(new Quaternion(Vector3.Up.Cross(motor.BeamSide).Normalized(), 0.45f * motor.Lean), 1f - Mathf.Exp(-12f * dt));
        else _tip = _tip.Slerp(Quaternion.Identity, 1f - Mathf.Exp(-7f * dt));
        if (_tip.GetAngle() > 0.001f)
        {
            // Tilts that belong to the world rather than the model: a swing, or a wobble on a beam
            Quaternion body = Player.GlobalBasis.GetRotationQuaternion();
            Player.Visual.Quaternion = body.Inverse() * _tip * body * Player.Visual.Quaternion;
            if (!motor.IsBalancing && !motor.IsVaulting) pivot = 0.9f;
        }
        Vector3 up = Player.Visual.Basis.Y.Normalized();
        _tiltOffset = (Vector3.Up - up) * pivot;
        _feet.Dropped = _dip + _landDip + _feet.HipDrop;
        Player.Visual.Position = _wallLean + _tiltOffset + Vector3.Down * _feet.Dropped + Player.GlobalBasis.Inverse() * Player.Smoother.Offset;
    }

    private Vector3 _wallLean, _tiltOffset;
    private float _roll, _climbLean, _lunge, _brace, _skidLean, _dip, _oneHand, _landing, _landClock = 10f, _landTime = 1f, _landDip, _startLean;
    private Quaternion _tip = Quaternion.Identity;

    private void Play(string clip, float rate, float blend)
    {
        if (Current != clip) _anim.Play(clip, blend);
        _anim.SpeedScale = _backward && clip is ("sprint" or "jog" or "walk" or "slow_walk" or "crouch_walk" or "crawl") ? -rate : rate;
        Current = clip;
    }

    // Play clip from..to (seconds in the clip) over the given duration.
    private void OneShot(string clip, float from, float to, float duration)
    {
        _anim.Play(clip, 0.08);
        _anim.Seek(from, true);
        _anim.SpeedScale = (to - from) / duration;
        _lock = duration;
        Current = clip;
    }
}
