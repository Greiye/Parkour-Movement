using System;
using Godot;

namespace ParkourMovement;

// Wall kicks and wall-runs.
public partial class ParkourMotor
{
    [ExportGroup("Wall kick")]
    [Export] public float WallKickUp { get; set; } = 4.5f;
    [Export] public float WallKickOut { get; set; } = 5f;
    [Export] public float WallKickMaxAngle { get; set; } = 50f;     // degrees the launch may lean from straight off the wall
    [Export] public float WallKickLockTime { get; set; } = 0.45f;   // direction and look are forced for this long
    [Export] public float WallKickFade { get; set; } = 0.85f;       // height kept by each further kick in one airtime
    [Export] public float WallContactGrace { get; set; } = 0.12f;   // seconds after leaving a wall it can still be kicked
    [Export] public bool TurnBodyOnWallKick { get; set; } = true;   // yaw Body to face the launch direction

    [ExportGroup("Wall run")]
    [Export] public float WallRunMinSpeed { get; set; } = 4f;   // speed needed to start
    [Export] public float WallRunSpeed { get; set; } = 8f;
    [Export] public float WallRunSideReach { get; set; } = 0.75f;
    [Export] public float WallRunMinHeight { get; set; } = 0.4f; // clearance below the feet
    [Export] public float WallRunChainGain { get; set; } = 1.08f;   // speed gained by each wall-run after the first in one airtime
    [Export] public float WallRunMaxSpeed { get; set; } = 13f;

    public event Action WallKicked;
    public event Action WallRunStarted;
    public event Action WallRunEnded;

    public bool IsWallRunning { get; private set; }
    public bool IsWallJumping => _jumpLock > 0f;                // direction is forced; the host should also ignore look input
    public Vector3 WallNormal { get; private set; }             // wall being run on, pointing away from it

    private int _wallKicksUsed;
    private Vector3 _lastKickNormal;
    private Vector3 _contactNormal;
    private float _contactTimer;
    private float _jumpLock;
    private Vector3 _jumpVelocity;      // horizontal velocity held during the lock
    private int _wallRunsUsed;
    private float _wallRunTimer;
    private float _wallRunSpeed;
    private Vector3 _lastRunNormal;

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
        float chained = _wallRunsUsed > 1 ? Mathf.Min(_wallRunSpeed * WallRunChainGain, WallRunMaxSpeed) : 0f;
        _wallRunSpeed = Mathf.Max(Mathf.Max(flat.Length(), WallRunSpeed * row.MoveSpeed), chained);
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
}
