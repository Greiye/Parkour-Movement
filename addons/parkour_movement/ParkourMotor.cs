using System;
using Godot;

namespace ParkourMovement;

// Controller-agnostic parkour maneuvers for any CharacterBody3D whose origin is at its feet.
//
// Each physics frame, the host controller calls Step() after computing its own velocity
// and before MoveAndSlide(). Step() may change the velocity (dash, wall kick, roll),
// consume the jump press (wall kick), or take over the body entirely (mantle).
[GlobalClass]
public partial class ParkourMotor : Node
{
    [Export] public CharacterBody3D Body { get; set; }
    [Export] public ParkourAgility Agility { get; set; }

    [ExportGroup("Input actions")]
    [Export] public StringName JumpAction { get; set; } = "jump";
    [Export] public StringName DashAction { get; set; } = "dash";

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

    [ExportGroup("Roll")]
    [Export] public float RollMinFallSpeed { get; set; } = 6f;

    public event Action Dashed;
    public event Action WallKicked;
    public event Action MantleStarted;
    public event Action MantleEnded;
    public event Action Rolled;

    public AgilityRow Row => Agility?.Row ?? AgilityTable.Default;

    public bool IsMantling { get; private set; }
    public bool IsDashing => _dashTimer > 0f;

    private int _wallKicksUsed;
    private int _airDashesUsed;
    private float _dashCooldown;
    private float _dashTimer;
    private Vector3 _dashDir;
    private bool _wasOnFloor = true;
    private float _lastFallSpeed;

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

    // Call after teleporting or respawning the body: stops any dash or mantle and clears counters.
    public void CancelAll()
    {
        _dashTimer = 0f;
        _dashCooldown = 0f;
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
        _lastFallSpeed = 0f;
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
