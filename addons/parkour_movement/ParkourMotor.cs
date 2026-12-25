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

    // Extra timing dials for a host game. The shipped cadence lives in the agility curve itself
    // (AgilityTable: slow low-to-mid range, very fast top end), so these default to 1 and 1.
    // See docs/timing-cadence.md for the numbers and the comparison behind them.
    [ExportGroup("Timing")]
    [Export] public float CadenceScale { get; set; } = 1f;   // multiplies maneuver and recovery durations, on top of the curve
    [Export] public float PaceScale { get; set; } = 1f;      // multiplies ground speeds, on top of the curve

    [ExportGroup("Input actions")]
    [Export] public StringName JumpAction { get; set; } = "jump";
    [Export] public StringName DashAction { get; set; } = "dash";
    [Export] public StringName SlideAction { get; set; } = "slide";

    public AgilityRow Row => Allowed(AllowMagic ? FullRow : RealRow());   // what the character can do right now
    private AgilityRow FullRow => Agility?.Row ?? AgilityTable.Default;

    public bool FaceView { get; set; }                          // set by the host while the character faces the view, e.g. aiming: then backing off an edge falls backward
    public Vector3 AirFacing { get; private set; }              // the way they were heading when they left the ground; air steering doesn't turn it

    private bool _wasOnFloor = true;
    private float _lastFallSpeed;

    private Shape3D _standingShape;
    private Vector3 _standingShapePosition;

    // Scale a controller's base speed by agility. Pass the unscaled value every time.
    public float ScaleGroundSpeed(float baseSpeed) => baseSpeed * Row.MoveSpeed * PaceScale * (1f + MomentumBonus * Momentum);
    public float ScaleSprintSpeed(float baseSpeed) => ScaleGroundSpeed(baseSpeed) * SprintBoost;
    public float ScaleAirControl(float baseLerp) => baseLerp * Row.AirControl;
    public float ScaleDuration(float baseSeconds) => baseSeconds * Row.ManeuverTime * CadenceScale;
    // A burst keeps its old length whatever the cadence: stretching it would stretch how far it carries.
    internal float BurstDuration(float baseSeconds) => baseSeconds * Row.ManeuverTime;

    public struct StepResult
    {
        public Vector3 Velocity;
        public bool JumpConsumed;   // host must not also jump this frame
        public bool TookOver;       // host must skip its own gravity/steering and MoveAndSlide
        public bool Jump;           // host should do its plain jump now; also true for slightly late or early presses
    }

    // wishDir: desired horizontal direction in world space (may be zero).
    public StepResult Step(double delta, Vector3 velocity, Vector3 wishDir)
    {
        UpdateStamina((float)delta);
        bool busy = ReadPresses((float)delta, velocity);
        var result = StepMoves(delta, velocity, wishDir);
        KeepPresses(busy, ref result);
        return result;
    }

    private StepResult StepMoves(double delta, Vector3 velocity, Vector3 wishDir)
    {
        float dt = (float)delta;
        var result = new StepResult { Velocity = velocity };
        RefreshAllowed();
        bool wasBracing = IsBracing, wasSkidding = IsSkidding;
        IsBracing = IsSkidding = IsStarting = false;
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
        if (IsMantling || IsOnLedge || IsVaulting || IsHolding) IsDropping = false;
        if (IsMantling || IsOnLedge || IsVaulting || IsHolding) AirFacing = Vector3.Zero; // taken afresh on leaving
        if (IsMantling)
        {
            StepMantle(dt);
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
            return result;
        }

        if (HoldIsGone) ReleaseLedge();
        if (StepLaunch(ref result)) return result;
        if (IsOnLedge)
        {
            StepLedge(dt, row, wishDir, ref result);
            return result;
        }

        if (IsLimbClimbing)
        {
            StepLimbClimb(dt, row, wishDir, ref result);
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

        if (IsHolding)
        {
            if (IsOnZip) StepZip(dt, wishDir, ref result);
            else if (IsOnPipe) StepPipe(dt, wishDir, ref result);
            else if (IsOnBar) StepBar(dt, wishDir, ref result);
            else StepPole(dt, row, wishDir, ref result);
            return result;
        }

        if (_landGrace > 0f) _landGrace -= dt;
        bool onFloor = Body.IsOnFloor() || _lateJump; // a late press takes off as if from the edge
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
        TrackRun(dt, onFloor, result.Velocity);
        TrackSteadyRun(dt, onFloor, result.Velocity, wishDir);
        TrackRunUp(dt, onFloor, result.Velocity);
        KeepDropping(onFloor, ref result);
        if (IsSqueezing && StepSqueeze(dt, wishDir, ref result)) return result;
        if (IsCatLeaping && StepCatLeap(dt, onFloor, ref result)) return result;
        if (IsTicTac && StepTicTac(dt, ref result)) return result;
        if (IsCornerSwinging && StepCornerSwing(dt, wishDir, ref result)) return result;
        KeepHop(dt, onFloor, ref result);
        if (IsHandstanding && StepHandstand(dt, onFloor, row, wishDir, ref result)) return result;
        if (IsFlipping && StepFlip(dt, onFloor, row, wishDir, ref result)) return result;
        if ((IsPrecisionJumping || IsPrecisionLanding) && StepPrecision(dt, onFloor, ref result)) return result;
        UpdateCover(dt, onFloor, wishDir, result.Velocity);
        if (IsCrouching)
        {
            StepCrouch(dt, onFloor, wishDir, ref result);
            return result;
        }
        if (IsRising && StepRise(dt, onFloor, wishDir, ref result)) return result;
        if (IsStumbling)
        {
            if (RanIntoWall(ref result)) return result;
            StepStumble(dt, ref result);
            return result;
        }

        if (IsLunging && StepLunge(dt, onFloor, ref result)) return result;
        if (IsRolling && StepRoll(dt, onFloor, ref result)) return result;
        if (IsSliding && StepSlide(dt, onFloor, row, ref result)) return result;
        if (IsWallClimbing && StepWallClimb(dt, wishDir, ref result)) return result;
        if (IsWallRunning && StepWallRun(dt, onFloor, row, wishDir, ref result)) return result;

        if (!IsDashing && TryStartLimbClimb(dt, wishDir, ref result)) return result;

        if (!onFloor && (TryGrabBar(dt, row, result.Velocity, wishDir) || TryGrabZip(dt, row, result.Velocity, wishDir)))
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
            && JumpPressed)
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

        if (onFloor && !IsDashing && TryStartCornerSwing(row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && TryStartVault(dt, row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && TryStepUp(dt, row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && !IsFreerunning && TryStartPrecision(row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && !IsFreerunning && TryStartTicTac(row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && !IsFreerunning && TryStartCatLeap(row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && Allows(MoveSet.Parkour) && TryStartSqueeze(wishDir)) return result;
        if (onFloor && !IsDashing && (TrySwingUnder(row, ref result) || TryDropDown(row, wishDir, ref result))) return result;
        if (!IsDashing && !IsWallJumping && TryStartWallClimb(onFloor, row, wishDir, ref result)) return result;
        if (onFloor && !(IsDashing && DashHeld) && TryStartSlide(row, ref result)) return result;
        if (onFloor && TryStartFlip(row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing && TryStartCrouch(ref result)) return result;
        if (!IsDashing && !IsWallJumping && StepBalance(dt, onFloor, row, wishDir, ref result)) return result;
        if (onFloor && !IsDashing) TryStumble(dt, result.Velocity, wishDir);
        if (!onFloor && !IsDashing && !result.JumpConsumed && TryStartWallRun(row, wishDir, ref result)) return result;

        if (onFloor && !IsDashing && MeetWall(dt, wasBracing, wishDir, ref result)) return result;
        if (StepDash(dt, onFloor, row, wishDir, ref result)) return result;
        StepSkid(dt, onFloor, wasSkidding, wishDir, ref result);
        StepWeight(dt, onFloor, wasSkidding, wishDir, ref result);

        // Mantle when falling or at the top of a jump into a ledge
        if (!onFloor && _mantleCooldown <= 0f && TryFindLedge(row, out Vector3 top) && TimeToMantle(result.Velocity, top))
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
            else if (row.Has(Maneuver.Roll) && !StaysUp && _lastFallSpeed >= RollMinFallSpeed) TryStartRoll(velocity, wishDir, row);
            TouchDown(_lastFallSpeed);
            ResetAirCounters();
        }
        _wasOnFloor = onFloor;
    }

    private static Vector3 Flat(Vector3 v) => new(v.X, 0f, v.Z);

    // Call after teleporting or respawning the body: stops any maneuver and clears counters.
    public void CancelAll()
    {
        StopRagdoll();
        RestoreStamina();
        _dashTimer = 0f;
        _dashCooldown = 0f;
        _jumpLock = 0f;
        _contactTimer = 0f;
        EndRoll();
        EndLunge();
        EndFlip();
        EndHandstand();
        _onBack = false;
        _landGrace = 0f;
        EndVault();
        IsSteppingUp = IsDropping = IsCatLeaping = IsTicTac = IsCornerSwinging = false;
        _runUp = _riseTimer = _hopSpeed = _slideBuffer = _zipCooldown = _fastTime = 0f;
        _runAge = 10f;
        IsBracing = IsSkidding = _runningJump = false;
        _steadyRun = _recover = 0f;
        _airAge = _jumpAge = _slideAge = 1f;
        EndSqueeze();
        ReleaseZip();
        ReleasePipe();
        EndWallClimb();
        EndLimbClimb(0f);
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

    private bool Hit(Vector3 from, Vector3 dir, float length, out Vector3 normal)
    {
        return Cast(from, from + dir * length, out _, out normal, out _);
    }

}
