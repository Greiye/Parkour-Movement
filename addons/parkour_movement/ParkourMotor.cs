using System;
using Godot;

namespace ParkourMovement;

// Controller-agnostic parkour maneuvers for any CharacterBody3D whose origin is at its feet.
//
// Each physics frame, the host controller calls Step() after computing its own velocity
// and before MoveAndSlide(). Step() may change the velocity (dash, wall kick, roll, slide,
// wall-run), consume the jump press (wall kick, wall-run jump), or take over the body entirely (mantle).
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
    [Export] public float MantleBaseDuration { get; set; } = 0.45f;
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask { get; set; } = 1;

    [ExportGroup("Dash")]
    [Export] public float DashSpeed { get; set; } = 14f;
    [Export] public float DashBaseDuration { get; set; } = 0.18f;

    [ExportGroup("Wall kick")]
    [Export] public float WallKickUp { get; set; } = 4.5f;
    [Export] public float WallKickOut { get; set; } = 5f;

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

    public event Action Dashed;
    public event Action WallKicked;
    public event Action MantleStarted;
    public event Action MantleEnded;
    public event Action Rolled;
    public event Action SlideStarted;
    public event Action SlideEnded;
    public event Action WallRunStarted;
    public event Action WallRunEnded;

    public AgilityRow Row => Agility?.Row ?? AgilityTable.Default;

    public bool IsMantling { get; private set; }
    public bool IsDashing => _dashTimer > 0f;
    public bool IsSliding { get; private set; }
    public bool IsWallRunning { get; private set; }
    public Vector3 WallNormal { get; private set; }             // wall being run on, pointing away from it

    private int _wallKicksUsed;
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
    private float _mantleDuration;

    // Scale a controller's base speed by agility. Pass the unscaled value every time.
    public float ScaleGroundSpeed(float baseSpeed) => baseSpeed * Row.MoveSpeed;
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
        var row = Row;

        if (_dashCooldown > 0f) _dashCooldown -= dt;

        if (IsMantling)
        {
            StepMantle(dt);
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
            return result;
        }

        bool onFloor = Body.IsOnFloor();
        HandleLanding(onFloor, ref result.Velocity, row);

        if (IsSliding && StepSlide(dt, onFloor, row, ref result)) return result;
        if (IsWallRunning && StepWallRun(dt, onFloor, row, wishDir, ref result)) return result;

        // Wall kick first, so one press can't also trigger the host's jump
        if (!onFloor && row.Has(Maneuver.WallKick) && Body.IsOnWall()
            && _wallKicksUsed < row.WallKicks && Input.IsActionJustPressed(JumpAction))
        {
            Vector3 n = Body.GetWallNormal();
            result.Velocity = new Vector3(n.X * WallKickOut, WallKickUp, n.Z * WallKickOut);
            _wallKicksUsed++;
            result.JumpConsumed = true;
            WallKicked?.Invoke();
        }

        if (onFloor && TryStartSlide(row, ref result)) return result;
        if (!onFloor && !IsDashing && !result.JumpConsumed && TryStartWallRun(row, wishDir, ref result)) return result;

        // Start a dash
        if (row.Has(Maneuver.Dash) && _dashCooldown <= 0f && Input.IsActionJustPressed(DashAction)
            && (onFloor || _airDashesUsed < row.AirDashes))
        {
            Vector3 dir = new Vector3(wishDir.X, 0f, wishDir.Z);
            if (dir.LengthSquared() < 0.01f) dir = -Body.GlobalBasis.Z;
            _dashDir = dir.Normalized();
            _dashTimer = ScaleDuration(DashBaseDuration);
            _dashCooldown = row.DashCooldown;
            if (!onFloor) _airDashesUsed++;
            Dashed?.Invoke();
        }

        // Dash is a short timed impulse; afterwards the host's own speed applies again
        if (_dashTimer > 0f)
        {
            _dashTimer -= dt;
            result.Velocity.X = _dashDir.X * DashSpeed;
            result.Velocity.Z = _dashDir.Z * DashSpeed;
            result.Velocity.Y = Mathf.Max(result.Velocity.Y, 0f);
        }

        // Mantle when falling or at the top of a jump into a ledge
        if (!onFloor && result.Velocity.Y <= 0.5f && TryFindLedge(row, out Vector3 top))
        {
            BeginMantle(top, row);
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
        }

        if (!onFloor) _lastFallSpeed = Mathf.Max(_lastFallSpeed, -result.Velocity.Y);
        return result;
    }

    private void HandleLanding(bool onFloor, ref Vector3 velocity, AgilityRow row)
    {
        if (onFloor && !_wasOnFloor)
        {
            if (row.Has(Maneuver.Roll) && _lastFallSpeed >= RollMinFallSpeed)
            {
                Vector3 flat = new Vector3(velocity.X, 0f, velocity.Z);
                if (flat.LengthSquared() > 0.01f)
                    velocity += flat.Normalized() * _lastFallSpeed * row.RollMomentum;
                Rolled?.Invoke();
            }
            ResetAirCounters();
        }
        _wasOnFloor = onFloor;
    }

    // Call after teleporting or respawning the body: stops any maneuver and clears counters.
    public void CancelAll()
    {
        _dashTimer = 0f;
        _dashCooldown = 0f;
        EndSlide();
        EndWallRun();
        if (IsMantling)
        {
            IsMantling = false;
            MantleEnded?.Invoke();
        }
        _wasOnFloor = Body?.IsOnFloor() ?? true;
        ResetAirCounters();
    }

    public void ResetAirCounters()
    {
        _wallKicksUsed = 0;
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
        LowerCollider();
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
        if (_standingShape != null)
        {
            Collider.Shape = _standingShape;
            Collider.Position = _standingShapePosition;
            _standingShape = null;
        }
        SlideEnded?.Invoke();
    }

    private void LowerCollider()
    {
        if (Collider?.Shape is not CapsuleShape3D capsule) return;
        _standingShape = capsule;
        _standingShapePosition = Collider.Position;
        float height = Mathf.Max(SlideHeight, capsule.Radius * 2f);
        Collider.Shape = new CapsuleShape3D { Radius = capsule.Radius, Height = height };
        // Keep the bottom of the capsule where it was
        Collider.Position = _standingShapePosition - Vector3.Up * (capsule.Height - height) * 0.5f;
    }

    private bool CanStand()
    {
        if (_standingShape is not CapsuleShape3D capsule) return true;
        // Slightly slimmer and raised, so walls and floor the body is touching don't count
        float height = capsule.Height - 0.1f;
        var query = new PhysicsShapeQueryParameters3D
        {
            Shape = new CapsuleShape3D { Radius = Mathf.Min(capsule.Radius - 0.03f, height * 0.5f), Height = height },
            Transform = Body.GlobalTransform.TranslatedLocal(_standingShapePosition + Vector3.Up * 0.05f),
            CollisionMask = WorldMask,
            Exclude = new Godot.Collections.Array<Rid> { Body.GetRid() },
        };
        return Body.GetWorld3D().DirectSpaceState.IntersectShape(query, 1).Count == 0;
    }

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

        if (Input.IsActionJustPressed(JumpAction))
        {
            EndWallRun();
            result.Velocity = along * _wallRunSpeed + WallNormal * WallKickOut + Vector3.Up * WallKickUp;
            result.JumpConsumed = true;
            _lastFallSpeed = 0f;
            WallKicked?.Invoke();
            return true;
        }

        bool holding = wishDir.LengthSquared() > 0.01f && along.Dot(wishDir.Normalized()) > 0.2f;
        if (onFloor || !holding || _wallRunTimer >= row.WallRunTime || !FindRunWall(-WallNormal, out Vector3 normal)
            || Hit(Body.GlobalPosition + Vector3.Up * ChestHeight, along, WallRunSideReach, out _))
        {
            EndWallRun();
            return false;
        }

        WallNormal = _lastRunNormal = normal; // follow gently curved walls
        result.Velocity = WallRunVelocity(Along(normal, along), row);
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
        var hit = Body.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(
            from, from + dir * length, WorldMask, new Godot.Collections.Array<Rid> { Body.GetRid() }));
        normal = hit.Count > 0 ? hit["normal"].AsVector3() : default;
        return hit.Count > 0;
    }

    private bool TryFindLedge(AgilityRow row, out Vector3 top)
    {
        top = default;
        if (!row.Has(Maneuver.Mantle)) return false;

        var space = Body.GetWorld3D().DirectSpaceState;
        var exclude = new Godot.Collections.Array<Rid> { Body.GetRid() };
        Vector3 feet = Body.GlobalPosition;
        Vector3 fwd = -Body.GlobalBasis.Z;
        fwd = new Vector3(fwd.X, 0f, fwd.Z).Normalized();

        // 1) Wall at chest height
        Vector3 chest = feet + Vector3.Up * ChestHeight;
        var wallHit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(chest, chest + fwd * WallReach, WorldMask, exclude));
        if (wallHit.Count == 0) return false;
        Vector3 wallPoint = wallHit["position"].AsVector3();

        // 2) Top surface just past the wall face, within reach
        float maxH = row.MantleMaxHeight;
        Vector3 from = new Vector3(wallPoint.X, feet.Y + maxH + 0.3f, wallPoint.Z) + fwd * 0.25f;
        Vector3 to = new Vector3(from.X, feet.Y + MinLedgeHeight, from.Z);
        var topHit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to, WorldMask, exclude));
        if (topHit.Count == 0) return false;

        Vector3 surface = topHit["position"].AsVector3();
        float h = surface.Y - feet.Y;
        if (h < MinLedgeHeight || h > maxH) return false;

        // 3) Headroom above the ledge
        Vector3 head = surface + Vector3.Up * 0.05f;
        var roof = space.IntersectRay(PhysicsRayQueryParameters3D.Create(head, head + Vector3.Up * 1.8f, WorldMask, exclude));
        if (roof.Count > 0) return false;

        top = surface + Vector3.Up * 0.02f;
        return true;
    }

    private void BeginMantle(Vector3 top, AgilityRow row)
    {
        IsMantling = true;
        _mantleStart = Body.GlobalPosition;
        _mantleEnd = top;
        _mantleElapsed = 0f;
        _mantleDuration = MantleBaseDuration * row.ManeuverTime;
        _dashTimer = 0f;
        Body.Velocity = Vector3.Zero;
        MantleStarted?.Invoke();
    }

    private void StepMantle(float dt)
    {
        _mantleElapsed += dt;
        float t = Mathf.Clamp(_mantleElapsed / _mantleDuration, 0f, 1f);

        // Rise first, then move over the ledge
        float rise = Mathf.Clamp(t / 0.6f, 0f, 1f);
        float over = Mathf.Clamp((t - 0.4f) / 0.6f, 0f, 1f);
        rise = rise * rise * (3f - 2f * rise);
        over = over * over * (3f - 2f * over);

        float y = Mathf.Lerp(_mantleStart.Y, _mantleEnd.Y, rise);
        float x = Mathf.Lerp(_mantleStart.X, _mantleEnd.X, over);
        float z = Mathf.Lerp(_mantleStart.Z, _mantleEnd.Z, over);
        Body.GlobalPosition = new Vector3(x, y, z);
        Body.Velocity = Vector3.Zero;

        if (t >= 1f)
        {
            IsMantling = false;
            _wasOnFloor = true;
            ResetAirCounters();
            MantleEnded?.Invoke();
        }
    }
}
