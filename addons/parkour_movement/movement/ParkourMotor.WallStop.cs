using System;
using Godot;

namespace ParkourMovement;

// Meeting a wall head-on. At a run the character brakes and stops themselves with their hands;
// at a sprint it is too late for that, and they crash into it and go down.
public partial class ParkourMotor
{
    [ExportGroup("Wall stop")]
    [Export] public bool BraceAtWalls { get; set; } = true;
    [Export] public bool CrashIntoWalls { get; set; } = true;
    [Export] public float BraceMinSpeed { get; set; } = 2.8f;
    [Export] public float BraceDistance { get; set; } = 0.55f;      // body to wall at arm's length
    [Export] public float BraceDuration { get; set; } = 0.65f;
    [Export] public float CrashSpeed { get; set; } = 6.2f;          // before agility: above a run, below a sprint

    public event Action Braced;
    public event Action Crashed;

    public bool IsBracing { get; private set; }
    public float BraceProgress => Mathf.Clamp(_braceTime / BraceDuration, 0f, 1f);
    public Vector3 BracePoint { get; private set; }                 // on the wall at shoulder height, between the hands
    public Vector3 BraceNormal { get; private set; }

    // The last proper run, remembered for a moment after a wall has stopped it
    private Vector3 _runDir;
    private float _runSpeed, _runAge = 10f, _fastTime, _braceTime, _takeoffY;
    private bool _runningJump;

    private void TrackRun(float dt, bool onFloor, Vector3 velocity)
    {
        _runAge += dt;
        if (!onFloor) { _fastTime = 0f; return; }
        _takeoffY = Body.GlobalPosition.Y;
        _runningJump = false;
        Vector3 flat = Flat(velocity);
        float speed = flat.Length();
        bool blocked = Body.IsOnWall() && flat.Dot(Body.GetWallNormal()) < -0.5f * speed;
        if (blocked) return;
        _fastTime = speed > ScaleGroundSpeed(CrashSpeed) && !IsDashing ? _fastTime + dt : 0f;
        if (speed >= BraceMinSpeed && (speed >= _runSpeed * 0.95f || _runAge > 0.3f)) (_runDir, _runSpeed, _runAge) = (flat / speed, speed, 0f);
    }

    private bool TallWall(Vector3 dir, float reach, out Vector3 point, out Vector3 normal)
    {
        Vector3 feet = Body.GlobalPosition;
        normal = default;
        return Cast(feet + Vector3.Up * 1.35f, feet + Vector3.Up * 1.35f + dir * reach, out point, out normal, out _)
            && Mathf.Abs(normal.Y) < 0.3f && Hit(feet + Vector3.Up * ChestHeight, dir, reach, out _);
    }

    // Returns true if the character has gone down.
    private bool MeetWall(float dt, bool wasBracing, Vector3 wishDir, ref StepResult result)
    {
        if (CrashIntoWalls && _fastTime > 0.2f && _runAge < 0.1f && Body.IsOnWall() && _runDir.Dot(Body.GetWallNormal()) < -0.7f && TallWall(_runDir, 1f, out _, out Vector3 hard))
        {
            hard = Flat(hard).Normalized();
            _fastTime = 0f;
            Crashed?.Invoke();
            Pain(CrashHurts, "crash");
            Topple(hard * Mathf.Min(_runSpeed * 0.25f, 2.5f) + Vector3.Up * 0.8f, Vector3.Up.Cross(hard) * 2.5f, ref result); // thrown back off it
            return true;
        }

        if (!BraceAtWalls) return false;
        if (!wasBracing)
        {
            Vector3 flat = Flat(result.Velocity);
            float speed = flat.Length();
            if (speed < BraceMinSpeed || _fastTime > 0f || !TallWall(flat / speed, BraceDistance + speed * 0.09f, out _, out Vector3 normal)) return false;
            normal = Flat(normal).Normalized();
            if (flat.Dot(normal) > -0.8f * speed || Flat(wishDir).Dot(normal) > -0.5f) return false;
            BraceNormal = normal;
            _braceTime = 0f;
            Braced?.Invoke();
        }
        _braceTime += dt;
        bool done = _braceTime >= BraceDuration; // still pushing: stands against the wall instead of running at it again
        if ((done && Flat(wishDir).Dot(BraceNormal) > -0.3f) || Flat(wishDir).Dot(BraceNormal) > 0.3f || !TallWall(-BraceNormal, 1.6f, out Vector3 point, out _)) return false;
        IsBracing = true;
        BracePoint = point;
        float gap = Flat(Body.GlobalPosition - point).Dot(BraceNormal);
        Vector3 v = -BraceNormal * (done ? 0.6f : Mathf.Clamp((gap - BraceDistance) * 9f, -1f, _runSpeed));
        result.Velocity = new Vector3(v.X, result.Velocity.Y, v.Z);
        return false;
    }
}
