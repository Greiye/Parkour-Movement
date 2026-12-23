using System;
using Godot;

namespace ParkourMovement;

// Controller-agnostic parkour maneuvers for any CharacterBody3D whose origin is at its feet.
//
// Each physics frame, the host controller calls Step() after computing its own velocity
// and before MoveAndSlide(). Step() may change the velocity (dash, wall jump, roll, slide,
// wall-run), consume the jump press (wall kick, wall-run jump), or take over the body entirely (mantle, vault, ledge).
public enum RollKind { Forward, Back, Left, Right }

[GlobalClass]
public partial class ParkourMotor : Node
{
    [Export] public CharacterBody3D Body { get; set; }
    [Export] public ParkourAgility Agility { get; set; }

    [ExportGroup("Input actions")]
    [Export] public StringName JumpAction { get; set; } = "jump";
    [Export] public StringName DashAction { get; set; } = "dash";
    [Export] public StringName SlideAction { get; set; } = "slide";

    [ExportGroup("Mantle")]
    [Export] public float ChestHeight { get; set; } = 0.6f;   // wall probe height above feet
    [Export] public float WallReach { get; set; } = 0.8f;
    [Export] public float MinLedgeHeight { get; set; } = 0.6f;
    [Export] public float ClimbExitSpeed { get; set; } = 2.5f;  // carried out of a mantle or ledge climb while pushing on
    [Export] public float MantleBaseDuration { get; set; } = 0.45f;
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask { get; set; } = 1;

    [ExportGroup("Dash")]
    [Export] public float DashSpeed { get; set; } = 14f;
    [Export] public float DashBaseDuration { get; set; } = 0.18f;

    [ExportGroup("Wall kick")]
    [Export] public float WallKickUp { get; set; } = 4.5f;
    [Export] public float WallKickOut { get; set; } = 5f;
    [Export] public float WallKickMaxAngle { get; set; } = 50f;     // degrees the launch may lean from straight off the wall
    [Export] public float WallKickLockTime { get; set; } = 0.45f;   // direction and look are forced for this long
    [Export] public float WallKickFade { get; set; } = 0.85f;       // height kept by each further kick in one airtime
    [Export] public float WallContactGrace { get; set; } = 0.12f;   // seconds after leaving a wall it can still be kicked
    [Export] public bool TurnBodyOnWallKick { get; set; } = true;   // yaw Body to face the launch direction

    [ExportGroup("Slide")]
    [Export] public CollisionShape3D Collider { get; set; }     // capsule to lower while sliding; optional
    [Export] public float SlideSpeed { get; set; } = 9f;
    [Export] public float SlideMinSpeed { get; set; } = 3f;     // speed needed to start
    [Export] public float SlideHeight { get; set; } = 0.9f;

    [ExportGroup("Wall run")]
    [Export] public float WallRunMinSpeed { get; set; } = 4f;   // speed needed to start
    [Export] public float WallRunSpeed { get; set; } = 8f;
    [Export] public float WallRunSideReach { get; set; } = 0.75f;
    [Export] public float WallRunMinHeight { get; set; } = 0.4f; // clearance below the feet

    [ExportGroup("Roll")]
    [Export] public float RollMinFallSpeed { get; set; } = 6f;
    [Export] public float RollSpeed { get; set; } = 5f;         // slowest a roll travels
    [Export] public float RollBaseDuration { get; set; } = 0.6f;
    [Export] public float RollFollowSpeed { get; set; } = 2.5f;  // slower than this, the held direction picks the roll

    public event Action Dashed;
    public event Action WallKicked;
    public event Action MantleStarted;
    public event Action MantleEnded;
    public event Action Rolled;
    public event Action RollEnded;
    public event Action SlideStarted;
    public event Action SlideEnded;
    public event Action WallRunStarted;
    public event Action WallRunEnded;

    public AgilityRow Row => AllowMagic ? FullRow : RealRow();   // what the character can do right now
    private AgilityRow FullRow => Agility?.Row ?? AgilityTable.Default;

    public bool IsMantling { get; private set; }
    public float MantleProgress => Mathf.Clamp(_mantleElapsed / Mathf.Max(_mantleDuration, 0.01f), 0f, 1f);
    public Vector3 MantleEdge { get; private set; }             // where the hands go
    public Vector3 MantleNormal { get; private set; }
    public bool IsDashing => _dashTimer > 0f;
    public bool IsSliding { get; private set; }
    public bool IsWallRunning { get; private set; }
    public bool FaceView { get; set; }                          // set by the host while the character faces the view, e.g. aiming: then backing off an edge falls backward
    public bool IsRolling { get; private set; }
    public RollKind Roll { get; private set; }
    public Vector3 AirFacing { get; private set; }              // the way they were heading when they left the ground; air steering doesn't turn it
    public Vector3 RollFacing { get; private set; }             // the way the character looks; a back or side roll doesn't travel that way
    public float RollProgress => IsRolling ? Mathf.Clamp(1f - _rollTimer / ScaleDuration(RollBaseDuration), 0f, 1f) : 0f;
    public bool IsWallJumping => _jumpLock > 0f;                // direction is forced; the host should also ignore look input
    public Vector3 WallNormal { get; private set; }             // wall being run on, pointing away from it

    private int _wallKicksUsed;
    private Vector3 _lastKickNormal;
    private Vector3 _contactNormal;
    private float _contactTimer;
    private float _jumpLock;
    private Vector3 _jumpVelocity;      // horizontal velocity held during the lock

    private float _rollTimer;
    private float _rollAirTime;
    private Vector3 _rollVelocity;

    private int _airDashesUsed;
    private float _dashCooldown;
    private float _dashTimer;
    private Vector3 _dashDir;
    private bool _wasOnFloor = true;
    private float _lastFallSpeed;

    private float _slideTimer;
    private Vector3 _slideDir;
    private float _slideStartSpeed;
    private Shape3D _standingShape;
    private Vector3 _standingShapePosition;

    private int _wallRunsUsed;
    private float _wallRunTimer;
    private float _wallRunSpeed;
    private Vector3 _lastRunNormal;

    private Vector3 _mantleStart;
    private Vector3 _mantleEnd;
    private float _mantleElapsed;
    private Vector3 _mantleEdge, _mantleNormal, _wish;
    private float _mantleDuration;

    // Scale a controller's base speed by agility. Pass the unscaled value every time.
    public float ScaleGroundSpeed(float baseSpeed) => baseSpeed * Row.MoveSpeed * (1f + MomentumBonus * Momentum);
    public float ScaleSprintSpeed(float baseSpeed) => ScaleGroundSpeed(baseSpeed) * Row.SprintSpeed;
    public float ScaleAirControl(float baseLerp) => baseLerp * Row.AirControl;
    public float ScaleDuration(float baseSeconds) => baseSeconds * Row.ManeuverTime;

    public struct StepResult
    {
        public Vector3 Velocity;
        public bool JumpConsumed;   // host must not also jump this frame
        public bool TookOver;       // host must skip its own gravity/steering and MoveAndSlide
    }

    // wishDir: desired horizontal direction in world space (may be zero).
    public StepResult Step(double delta, Vector3 velocity, Vector3 wishDir)
    {
        float dt = (float)delta;
        var result = new StepResult { Velocity = velocity };
        var row = AttemptRow();
        UpdateFreerun();

        if (IsRagdolling)
        {
            RagdollWish = Body.GlobalBasis.Inverse() * wishDir;
            TrackRagdollButton();
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
            return result;
        }

        if (_dashCooldown > 0f) _dashCooldown -= dt;
        UpdateClumsiness(dt);
        if (UpdateGrip(dt, ref result)) return result;

        _wish = wishDir;
        if (IsMantling || IsOnLedge || IsVaulting || IsOnBar || IsOnPole) IsDropping = false;
        if (IsMantling || IsOnLedge || IsVaulting || IsOnBar || IsOnPole) AirFacing = Vector3.Zero; // taken afresh on leaving
        if (IsMantling)
        {
            StepMantle(dt);
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
            return result;
        }

        if (IsOnLedge)
        {
            StepLedge(dt, row, wishDir, ref result);
            return result;
        }

        if (IsVaulting)
        {
            StepVault(dt, ref result);
            return result;
        }

        if (IsSteppingUp)
        {
            StepStepUp(dt, ref result);
            return result;
        }

        if (IsOnBar || IsOnPole)
        {
            if (IsOnBar) StepBar(dt, wishDir, ref result);
            else StepPole(dt, row, wishDir, ref result);
            return result;
        }

        if (_landGrace > 0f) _landGrace -= dt;
        bool onFloor = Body.IsOnFloor();
        if (CheckRagdoll(result.Velocity, onFloor))
        {
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
            return result;
        }
        UpdateMomentum(dt, onFloor);
        HandleLanding(onFloor, result.Velocity, wishDir, row);

        if (IsFallen)
        {
            StepFallen(dt, onFloor, ref result);
            return result;
        }
        KeepDropping(onFloor, ref result);
        if (IsFlipping && StepFlip(dt, onFloor, row, wishDir, ref result)) return result;
        if ((IsPrecisionJumping || IsPrecisionLanding) && StepPrecision(dt, onFloor, ref result)) return result;
        if (IsCrouching)
        {
            StepCrouch(dt, onFloor, wishDir, ref result);
            return result;
        }
        if (IsStumbling)
        {
            StepStumble(dt, ref result);
            return result;
        }

        if (IsLunging && StepLunge(dt, onFloor, ref result)) return result;
        if (IsRolling && StepRoll(dt, onFloor, ref result)) return result;
        if (IsSliding && StepSlide(dt, onFloor, row, ref result)) return result;
        if (IsWallClimbing && StepWallClimb(dt, wishDir, ref result)) return result;
        if (IsWallRunning && StepWallRun(dt, onFloor, row, wishDir, ref result)) return result;

        if (!onFloor && TryGrabBar(dt, row, result.Velocity, wishDir))
        {
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
            return result;
        }
        if (!IsDashing && TryStartWallFlip(onFloor, row, wishDir, ref result)) return result;

        // Wall kick first, so one press can't also trigger the host's jump
        TrackWallContact(dt, onFloor);
        if (!onFloor && row.Has(Maneuver.WallKick) && _contactTimer > 0f && _wallKicksUsed < row.WallKicks
            && _contactNormal.Dot(_lastKickNormal) < 0.7f // needs a different wall each time
            && Input.IsActionJustPressed(JumpAction))
        {
            float up = WallKickUp * Mathf.Pow(WallKickFade, _wallKicksUsed) * (Beyond(Maneuver.WallKick) ? 0.6f : 1f);
            _wallKicksUsed++;
            StartWallJump(_contactNormal, KickDirection(_contactNormal) * WallKickOut, up, ref result);
            if (Beyond(Maneuver.WallKick))
            {
                Fail(Maneuver.WallKick, FarBeyond(Maneuver.WallKick), result.Velocity, Vector3.Up.Cross(_lastKickNormal) * 2f, ref result);
                if (IsRagdolling || IsFallen) return result;
            }
            if (_wallKicksUsed > RealWallKicks) Burst(result.Velocity);
        }
        else if (IsWallJumping) StepWallJump(dt, onFloor, ref result);
        if (IsWallJumping) wishDir = _jumpVelocity.Normalized();

        if (onFloor && !IsDashing && TryStartVault(dt, row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && TryStepUp(dt, row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && !IsFreerunning && TryStartPrecision(row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && TryStartWallClimb(row, wishDir, ref result)) return result;
        if (onFloor && !(IsDashing && DashHeld) && TryStartSlide(row, ref result)) return result;
        if (onFloor && TryStartFlip(row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && TryStartCrouch(ref result)) return result;
        if (!IsDashing && !IsWallJumping && StepBalance(dt, onFloor, row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing) TryStumble(dt, result.Velocity, wishDir);
        if (!onFloor && !IsDashing && !result.JumpConsumed && TryStartWallRun(row, wishDir, ref result)) return result;

        // Start a dash
        if (row.Has(Maneuver.Dash) && !IsWallJumping && _dashCooldown <= 0f && Input.IsActionJustPressed(DashAction)
            && (onFloor || _airDashesUsed < row.AirDashes))
        {
            Vector3 dir = new Vector3(wishDir.X, 0f, wishDir.Z);
            if (dir.LengthSquared() < 0.01f) dir = -Body.GlobalBasis.Z;
            _dashDir = dir.Normalized();
            _dashTimer = ScaleDuration(DashBaseDuration);
            _dashCooldown = row.DashCooldown;
            if (!onFloor) _airDashesUsed++;
            _magicDash = !onFloor && _airDashesUsed > RealAirDashes;
            Dashed?.Invoke();
            if (_magicDash) Burst(_dashDir);
            if (Beyond(Maneuver.Dash)) { _dashTimer *= 0.6f; Fail(Maneuver.Dash, FarBeyond(Maneuver.Dash) && !onFloor, result.Velocity, Vector3.Up.Cross(_dashDir) * 3f, ref result); }
            if (IsRagdolling || IsFallen) return result;
        }

        // Dash is a short timed impulse; afterwards the host's own speed applies again
        if (_dashTimer > 0f)
        {
            _dashTimer -= dt;
            result.Velocity.X = _dashDir.X * DashSpeed;
            result.Velocity.Z = _dashDir.Z * DashSpeed;
            if (_magicDash) result.Velocity.Y = Mathf.Max(result.Velocity.Y, 0f); // only magic holds the body up
            if (_dashTimer <= 0f && onFloor)
            {
                TryStartLunge();
                if (!IsLunging) StumbleIfDue(result.Velocity);
            }
        }

        // Mantle when falling or at the top of a jump into a ledge
        if (!onFloor && result.Velocity.Y <= 0.5f && _mantleCooldown <= 0f && TryFindLedge(row, out Vector3 top))
        {
            if (FumbleMantle(ref result)) return result;
            BeginMantle(top, row);
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
        }
        // A higher ledge, out of mantle reach, is caught with the hands instead
        else if (!onFloor && !result.JumpConsumed && TryGrabLedge(dt, row, result.Velocity, wishDir))
        {
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
        }

        if (!onFloor) _lastFallSpeed = Mathf.Max(_lastFallSpeed, -result.Velocity.Y);
        return result;
    }

    private void HandleLanding(bool onFloor, Vector3 velocity, Vector3 wishDir, AgilityRow row)
    {
        if (FaceView && !IsWallJumping && !IsWallRunning) AirFacing = Flat(-Body.GlobalBasis.Z).Normalized();
        else if ((onFloor && _wasOnFloor) || IsWallJumping || IsWallRunning || IsDashing || AirFacing == Vector3.Zero)
            AirFacing = Flat(velocity).Length() > 1.5f ? Flat(velocity).Normalized() : Flat(-Body.GlobalBasis.Z).Normalized();
        if (onFloor && !_wasOnFloor)
        {
            if (ClumsyLanding(velocity) || (!IsFlipping && !IsDashing && StumbleIfDue(velocity))) { }
            else if (row.Has(Maneuver.Roll) && _lastFallSpeed >= RollMinFallSpeed) TryStartRoll(velocity, wishDir, row);
            ResetAirCounters();
        }
        _wasOnFloor = onFloor;
    }

    // A roll always travels the way the body is falling: over the shoulder when that is backward, sideways when it is to
    // the side. Coming down nearly straight, the held direction decides; with none it goes forward, or back from a wall.
    private void TryStartRoll(Vector3 velocity, Vector3 wishDir, AgilityRow row)
    {
        Vector3 move = Flat(velocity), wish = Flat(wishDir), facing = AirFacing, dir;
        if (move.Length() >= RollFollowSpeed) dir = move.Normalized();
        else if (wish.LengthSquared() > 0.01f) dir = wish.Normalized();
        else if (move.Length() >= 1.5f) dir = move.Normalized();
        else dir = RoomToRoll(facing) ? facing : -facing;
        StartRoll(dir, facing, Mathf.Max(0f, move.Dot(dir)), row);
    }

    private bool RoomToRoll(Vector3 dir) => !Hit(Body.GlobalPosition + Vector3.Up * ChestHeight, dir, 1.2f, out _);

    private void StartRoll(Vector3 dir, Vector3 facing, float speed, AgilityRow row)
    {
        if (!RoomToRoll(dir)) return; // land normally
        float ahead = dir.Dot(facing);
        Vector3 side = Vector3.Up.Cross(dir);
        if (ahead < -0.7f) (Roll, RollFacing) = (RollKind.Back, -dir);
        else if (ahead < 0.5f) (Roll, RollFacing) = dir.Dot(facing.Cross(Vector3.Up)) > 0f ? (RollKind.Right, side) : (RollKind.Left, -side);
        else (Roll, RollFacing) = (RollKind.Forward, dir);

        IsRolling = true;
        _rollTimer = ScaleDuration(RollBaseDuration);
        _rollAirTime = 0f;
        _rollVelocity = dir * (Mathf.Max(speed, RollSpeed * row.MoveSpeed) + _lastFallSpeed * row.RollMomentum);
        _jumpLock = 0f;
        _dashTimer = 0f;
        Rolled?.Invoke();
    }

    // Returns true while the roll still controls the velocity. Steering, jumping and dashing wait until it ends.
    private bool StepRoll(float dt, bool onFloor, ref StepResult result)
    {
        _rollTimer -= dt;
        _rollAirTime = onFloor ? 0f : _rollAirTime + dt;
        bool blocked = Body.IsOnWall() && _rollVelocity.Normalized().Dot(Body.GetWallNormal()) < -0.7f;
        if (_rollTimer <= 0f || _rollAirTime > 0.1f || blocked)
        {
            bool prone = _rollTimer <= 0f && onFloor && Input.IsActionPressed(SlideAction);
            EndRoll();
            if (prone) StartCrouch(true, ref result);
            return prone;
        }
        result.Velocity = new Vector3(_rollVelocity.X, result.Velocity.Y, _rollVelocity.Z);
        result.JumpConsumed = Input.IsActionJustPressed(JumpAction);
        return true;
    }

    private void EndRoll()
    {
        if (!IsRolling) return;
        IsRolling = false;
        RollEnded?.Invoke();
    }

    private void TrackWallContact(float dt, bool onFloor)
    {
        if (_contactTimer > 0f) _contactTimer -= dt;
        if (onFloor) { _contactTimer = 0f; return; }
        if (!Body.IsOnWall()) return;
        Vector3 n = Body.GetWallNormal();
        if (Mathf.Abs(n.Y) > 0.3f) return;
        _contactNormal = Flat(n).Normalized();
        _contactTimer = WallContactGrace;
    }

    // The view direction bounced off the wall, kept within WallKickMaxAngle of straight out.
    private Vector3 KickDirection(Vector3 normal)
    {
        Vector3 look = Flat(-Body.GlobalBasis.Z).Normalized();
        if (look.Dot(normal) < 0f) look -= 2f * look.Dot(normal) * normal;
        return LimitAngle(normal, look);
    }

    private Vector3 LimitAngle(Vector3 normal, Vector3 dir)
    {
        float limit = Mathf.DegToRad(WallKickMaxAngle);
        return normal.Rotated(Vector3.Up, Mathf.Clamp(normal.SignedAngleTo(dir, Vector3.Up), -limit, limit));
    }

    private void StartWallJump(Vector3 normal, Vector3 horizontal, float up, ref StepResult result)
    {
        _lastKickNormal = _lastRunNormal = normal;
        _contactTimer = 0f;
        _dashTimer = 0f;
        _lastFallSpeed = 0f;
        _jumpVelocity = Flat(horizontal);
        _jumpLock = ScaleDuration(WallKickLockTime);
        result.Velocity = _jumpVelocity + Vector3.Up * up;
        result.JumpConsumed = true;
        WallKicked?.Invoke();
    }

    // Holds the launch direction and turns the body to face it.
    private void StepWallJump(float dt, bool onFloor, ref StepResult result)
    {
        _jumpLock -= dt;
        Vector3 dir = _jumpVelocity.Normalized();
        if (onFloor || (Body.IsOnWall() && dir.Dot(Body.GetWallNormal()) < -0.3f)) _jumpLock = 0f;
        if (!IsWallJumping) return;

        result.Velocity = new Vector3(_jumpVelocity.X, result.Velocity.Y, _jumpVelocity.Z);
        if (!TurnBodyOnWallKick) return;
        Vector3 rot = Body.GlobalRotation;
        rot.Y = Mathf.LerpAngle(rot.Y, Mathf.Atan2(-dir.X, -dir.Z), 1f - Mathf.Exp(-14f * dt));
        Body.GlobalRotation = rot;
    }

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    // Call after teleporting or respawning the body: stops any maneuver and clears counters.
    public void CancelAll()
    {
        StopRagdoll();
        _dashTimer = 0f;
        _dashCooldown = 0f;
        _jumpLock = 0f;
        _contactTimer = 0f;
        EndRoll();
        EndLunge();
        EndFlip();
        _landGrace = 0f;
        EndVault();
        IsSteppingUp = IsDropping = false;
        EndWallClimb();
        EndCrouch();
        EndBalance();
        IsPrecisionJumping = false;
        _stickTimer = _tipTimer = _balanceCooldown = 0f;
        ReleaseBar();
        ReleasePole();
        LetPass();
        StandUp();
        _stumbleTimer = _mantleCooldown = 0f;
        _fallOnLanding = _stumbleOnLanding = false;
        Grip = 1f;
        EndSlide();
        EndWallRun();
        ReleaseLedge();
        _ledgeCooldown = 0f;
        if (IsMantling)
        {
            IsMantling = false;
            MantleEnded?.Invoke();
        }
        AirFacing = Vector3.Zero;
        _wasOnFloor = Body?.IsOnFloor() ?? true;
        ResetAirCounters();
        Momentum = 0f;
        _lastMove = "";
    }

    public void ResetAirCounters()
    {
        _wallKicksUsed = 0;
        _lastKickNormal = Vector3.Zero;
        _airDashesUsed = 0;
        _wallRunsUsed = 0;
        _lastRunNormal = Vector3.Zero;
        _lastFallSpeed = 0f;
    }

    private bool TryStartSlide(AgilityRow row, ref StepResult result)
    {
        if (!row.Has(Maneuver.Slide) || !Input.IsActionJustPressed(SlideAction)) return false;
        Vector3 flat = new Vector3(result.Velocity.X, 0f, result.Velocity.Z);
        if (flat.Length() < SlideMinSpeed) return false;

        IsSliding = true;
        _dashTimer = 0f;
        _slideTimer = 0f;
        _slideDir = flat.Normalized();
        _slideStartSpeed = Mathf.Max(flat.Length(), SlideSpeed * row.MoveSpeed);
        LowerCollider(SlideHeight);
        SlideStarted?.Invoke();
        result.Velocity = new Vector3(_slideDir.X * _slideStartSpeed, result.Velocity.Y, _slideDir.Z * _slideStartSpeed);
        return true;
    }

    // Returns true while the slide still controls the velocity.
    private bool StepSlide(float dt, bool onFloor, AgilityRow row, ref StepResult result)
    {
        _slideTimer += dt;
        bool canStand = CanStand();
        bool jump = Input.IsActionJustPressed(JumpAction);
        if (canStand && (jump || !onFloor || _slideTimer >= row.SlideTime))
        {
            EndSlide();
            if (Beyond(Maneuver.Slide) && !jump && onFloor)
            {
                Fail(Maneuver.Slide, FarBeyond(Maneuver.Slide), result.Velocity, Vector3.Up.Cross(_slideDir) * 2f, ref result);
                StumbleIfDue(result.Velocity);
                return IsRagdolling || IsFallen;
            }
            return false; // the host handles the jump
        }

        // Slow to half speed over the slide; under a low ceiling, keep that speed until there is headroom
        float t = Mathf.Clamp(_slideTimer / Mathf.Max(row.SlideTime, 0.01f), 0f, 1f);
        float speed = Mathf.Lerp(_slideStartSpeed, _slideStartSpeed * 0.5f, t * t);

        // Blocked by a wall: turn back rather than being stuck under a low ceiling
        if (Body.IsOnWall() && _slideDir.Dot(Body.GetWallNormal()) < -0.7f)
        {
            if (canStand) { EndSlide(); return false; }
            _slideDir = -_slideDir;
        }

        result.Velocity = new Vector3(_slideDir.X * speed, result.Velocity.Y, _slideDir.Z * speed);
        result.JumpConsumed = jump;
        return true;
    }

    private void EndSlide()
    {
        if (!IsSliding) return;
        IsSliding = false;
        RestoreCollider();
        SlideEnded?.Invoke();
    }

    private void RestoreCollider()
    {
        if (_standingShape == null) return;
        Collider.Shape = _standingShape;
        Collider.Position = _standingShapePosition;
        _standingShape = null;
    }

    private void LowerCollider(float to)
    {
        if ((_standingShape ?? Collider?.Shape) is not CapsuleShape3D capsule) return;
        if (_standingShape == null) _standingShapePosition = Collider.Position;
        _standingShape = capsule;
        float height = Mathf.Max(to, capsule.Radius * 2f);
        Collider.Shape = new CapsuleShape3D { Radius = capsule.Radius, Height = height };
        // Keep the bottom of the capsule where it was
        Collider.Position = _standingShapePosition - Vector3.Up * (capsule.Height - height) * 0.5f;
    }

    private bool CanStand() => _standingShape == null || Fits(Body.GlobalPosition);

    private bool TryStartWallRun(AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!row.Has(Maneuver.WallRun) || _wallRunsUsed >= row.WallRuns || result.Velocity.Y > 3f) return false;
        Vector3 flat = new Vector3(result.Velocity.X, 0f, result.Velocity.Z);
        if (flat.Length() < WallRunMinSpeed || wishDir.LengthSquared() < 0.01f) return false;

        Vector3 side = flat.Normalized().Cross(Vector3.Up);
        if (!FindRunWall(side, out Vector3 normal) && !FindRunWall(-side, out normal)) return false;
        if (normal.Dot(_lastRunNormal) > 0.7f) return false; // needs a different wall each time

        Vector3 along = Along(normal, flat);
        if (along.Dot(flat.Normalized()) < 0.5f || along.Dot(wishDir.Normalized()) < 0.5f) return false;
        if (Hit(Body.GlobalPosition + Vector3.Up * 0.1f, Vector3.Down, WallRunMinHeight + 0.1f, out _)) return false;

        IsWallRunning = true;
        _jumpLock = 0f;
        WallNormal = _lastRunNormal = normal;
        _wallRunsUsed++;
        _wallRunTimer = 0f;
        _wallRunSpeed = Mathf.Max(flat.Length(), WallRunSpeed * row.MoveSpeed);
        WallRunStarted?.Invoke();
        result.Velocity = WallRunVelocity(along, row);
        return true;
    }

    // Returns true while the wall-run still controls the velocity.
    private bool StepWallRun(float dt, bool onFloor, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        _wallRunTimer += dt;
        Vector3 along = Along(WallNormal, new Vector3(result.Velocity.X, 0f, result.Velocity.Z));

        if (TryStartRunAerial(row, along, ref result)) return true;
        if (Input.IsActionJustPressed(JumpAction))
        {
            EndWallRun();
            StartWallJump(WallNormal, along * _wallRunSpeed + WallNormal * WallKickOut, WallKickUp, ref result);
            return true;
        }

        bool holding = wishDir.LengthSquared() > 0.01f && along.Dot(wishDir.Normalized()) > 0.2f;
        if (onFloor || !holding || _wallRunTimer >= row.WallRunTime || !FindRunWall(-WallNormal, out Vector3 normal)
            || Hit(Body.GlobalPosition + Vector3.Up * ChestHeight, along, WallRunSideReach, out _))
        {
            bool slipped = Beyond(Maneuver.WallRun) && !onFloor && _wallRunTimer >= row.WallRunTime;
            EndWallRun();
            if (slipped) Fail(Maneuver.WallRun, FarBeyond(Maneuver.WallRun), result.Velocity + WallNormal, along * (along.Cross(Vector3.Up).Dot(WallNormal) > 0f ? 2f : -2f), ref result);
            return IsRagdolling || IsFallen;
        }

        WallNormal = _lastRunNormal = normal; // follow gently curved walls
        result.Velocity = WallRunVelocity(Along(normal, along), row);
        CheckWallRunMagic(along);
        _lastFallSpeed = 0f;
        return true;
    }

    // Rise a little, level out, then sink, while pressing lightly into the wall.
    private Vector3 WallRunVelocity(Vector3 along, AgilityRow row)
    {
        float t = _wallRunTimer / Mathf.Max(row.WallRunTime, 0.01f);
        return along * _wallRunSpeed - WallNormal * 0.5f + Vector3.Up * Mathf.Lerp(1.8f, -1.5f, t);
    }

    private void EndWallRun()
    {
        if (!IsWallRunning) return;
        IsWallRunning = false;
        _magicRun = false;
        WallRunEnded?.Invoke();
    }

    private static Vector3 Along(Vector3 normal, Vector3 heading)
    {
        Vector3 along = normal.Cross(Vector3.Up).Normalized();
        return along.Dot(heading) < 0f ? -along : along;
    }

    // A near-vertical wall beside the body, tall enough to cover both chest and head.
    private bool FindRunWall(Vector3 dir, out Vector3 normal)
    {
        Vector3 feet = Body.GlobalPosition;
        return Hit(feet + Vector3.Up * 1.5f, dir, WallRunSideReach, out normal)
            && Hit(feet + Vector3.Up * ChestHeight, dir, WallRunSideReach, out normal)
            && Mathf.Abs(normal.Y) < 0.2f;
    }

    private bool Hit(Vector3 from, Vector3 dir, float length, out Vector3 normal)
    {
        return Cast(from, from + dir * length, out _, out normal, out _);
    }

    private bool TryFindLedge(AgilityRow row, out Vector3 top)
    {
        top = default;
        if (!row.Has(Maneuver.Mantle)) return false;

        Vector3 feet = Body.GlobalPosition;
        Vector3 fwd = -Body.GlobalBasis.Z;
        fwd = new Vector3(fwd.X, 0f, fwd.Z).Normalized();

        // 1) Wall at chest height
        Vector3 chest = feet + Vector3.Up * ChestHeight;
        if (!Cast(chest, chest + fwd * WallReach, out Vector3 wallPoint, out Vector3 face, out _)) return false;

        // 2) Top surface just past the wall face, within reach
        float maxH = row.MantleMaxHeight;
        // (a sloping or rounded face has its top further in)
        Vector3 surface = default;
        bool found = false;
        for (float d = 0.25f; d < 0.8f && !found; d += 0.2f)
        {
            Vector3 from = new Vector3(wallPoint.X, feet.Y + maxH + 0.3f, wallPoint.Z) + fwd * d;
            found = Cast(from, new Vector3(from.X, feet.Y + MinLedgeHeight, from.Z), out surface, out Vector3 up, out _)
                && up.Y > 0.7f && surface.Y - feet.Y >= MinLedgeHeight && surface.Y - feet.Y <= maxH;
            if (face.Y < 0.1f) break;
        }
        if (!found) return false;

        // 3) Headroom above the ledge
        Vector3 head = surface + Vector3.Up * 0.05f;
        if (Cast(head, head + Vector3.Up * 1.8f, out _, out _, out _)) return false;

        top = surface + Vector3.Up * 0.02f;
        _mantleNormal = Flat(face).Normalized();
        _mantleEdge = new Vector3(wallPoint.X, surface.Y, wallPoint.Z);
        if (face.Y >= 0.1f) _mantleEdge = surface + _mantleNormal * 0.1f;
        return true;
    }

    private void BeginMantle(Vector3 top, AgilityRow row)
    {
        IsMantling = true;
        _mantleStart = Body.GlobalPosition;
        _mantleEnd = top;
        (MantleEdge, MantleNormal) = (_mantleEdge, _mantleNormal);
        _mantleElapsed = 0f;
        _mantleDuration = MantleBaseDuration * row.ManeuverTime;
        _dashTimer = 0f;
        _jumpLock = 0f;
        Body.Velocity = Vector3.Zero;
        MantleStarted?.Invoke();
    }

    // Pushing forward through a climb comes out of it already moving
    private Vector3 ClimbExit() => Flat(_wish) * ScaleGroundSpeed(ClimbExitSpeed);

    private void StepMantle(float dt)
    {
        _mantleElapsed += dt;
        float t = Mathf.Clamp(_mantleElapsed / _mantleDuration, 0f, 1f);

        Body.GlobalPosition = ClimbPath(_mantleStart, _mantleEnd, t);
        Body.Velocity = Vector3.Zero;

        if (t >= 1f)
        {
            IsMantling = false;
            Body.Velocity = ClimbExit();
            _wasOnFloor = true;
            ResetAirCounters();
            MantleEnded?.Invoke();
        }
    }
}
