using System;
using Godot;

namespace ParkourMovement;

// Precision jumps: a jump toward a small target (a post, rail or beam) lands exactly on it and sticks.
// Targets are found from the geometry when jump is pressed; with none in reach it is an ordinary jump.
public partial class ParkourMotor
{
    [ExportGroup("Precision jump")]
    [Export] public float PrecisionSpeed { get; set; } = 2.95f;      // fastest standing jump, before agility
    [Export] public float PrecisionTargetSize { get; set; } = 0.8f; // wider targets are left to ordinary jumps
    [Export] public float PrecisionStick { get; set; } = 0.25f;     // seconds spent absorbing the landing

    public event Action PrecisionJumped;
    public event Action PrecisionLanded;

    public bool IsPrecisionJumping { get; private set; }
    public bool IsPrecisionLanding => _stickTimer > 0f;
    public Vector3 PrecisionTarget { get; private set; }

    private Vector3 _precisionFrom;
    private float _precisionTime, _precisionAir, _stickTimer;

    private bool TryStartPrecision(AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!row.Has(Maneuver.PrecisionJump) || !JumpPressed) return false;
        Vector3 dir = Flat(wishDir.LengthSquared() > 0.01f ? wishDir : -Body.GlobalBasis.Z).Normalized();
        float speed = Flat(result.Velocity).Length();
        float fastest = Mathf.Max(PrecisionSpeed * row.MoveSpeed, Mathf.Min(speed, FlipMaxSpeed * row.MoveSpeed));
        foreach (float degrees in new[] { 0f, 5f, -5f, 10f, -10f, 15f, -15f })
        {
            if (!FindTarget(dir.Rotated(Vector3.Up, Mathf.DegToRad(degrees)), fastest, speed < 1.5f, out Vector3 target, out float up, out float air)) continue;
            Vector3 flat = Flat(target - Body.GlobalPosition);
            if (_peeking) return Peeked(Maneuver.PrecisionJump, target);
            PrecisionTarget = target;
            _precisionFrom = Body.GlobalPosition;
            _precisionAir = air;
            _precisionTime = 0f;
            _stickTimer = 0f;
            IsPrecisionJumping = true;
            result.Velocity = flat / air + Vector3.Up * up;
            result.JumpConsumed = true;
            PrecisionJumped?.Invoke();
            return true;
        }
        return false;
    }

    // The nearest reachable small top along dir with a drop before it.
    private bool FindTarget(Vector3 dir, float fastest, bool standing, out Vector3 target, out float up, out float air)
    {
        target = default;
        up = air = 0f;
        Vector3 feet = Body.GlobalPosition;
        const float none = -99f;
        float Top(Vector3 at) => Cast(at + Vector3.Up * 1.4f, at + Vector3.Down * 3f, out Vector3 p, out _, out _) ? p.Y - feet.Y : none;

        float reach = fastest * 1.1f, before = 0f;
        for (float s = 0.3f; s < reach; s += 0.1f)
        {
            float h = Top(feet + dir * s);
            bool rises = h > none && h - before > 0.3f && (standing || before < -0.4f);
            before = h;
            if (!rises) continue;

            float end = s;
            while (end - s < 1.2f && Mathf.Abs(Top(feet + dir * (end + 0.05f)) - h) < 0.1f) end += 0.05f;
            Vector3 side = dir.Cross(Vector3.Up), at = feet + dir * Mathf.Min((s + end) * 0.5f, s + 0.3f);
            float right = 0f, left = 0f;
            while (right < 0.6f && Mathf.Abs(Top(at + side * (right + 0.05f)) - h) < 0.1f) right += 0.05f;
            while (left < 0.6f && Mathf.Abs(Top(at - side * (left + 0.05f)) - h) < 0.1f) left += 0.05f;
            bool thin = right + left <= PrecisionTargetSize;
            if (!thin && end - s > PrecisionTargetSize) continue;
            if (thin) at += side * (right - left) * 0.5f;

            up = Mathf.Max(4.2f, Mathf.Sqrt(2f * Gravity * Mathf.Max(h + 0.25f, 0f)));
            if (up > 5.2f) continue;
            air = (up + Mathf.Sqrt(up * up - 2f * Gravity * h)) / Gravity;
            Vector3 flat = Flat(at - feet);
            if (flat.Length() / air > fastest) return false;
            target = new Vector3(at.X, feet.Y + h + 0.02f, at.Z);
            return Fits(target) && !Hit(feet + Vector3.Up * 1.6f, flat.Normalized(), flat.Length(), out _);
        }
        return false;
    }

    // Returns true while the jump or its landing controls the velocity.
    private bool StepPrecision(float dt, bool onFloor, ref StepResult result)
    {
        if (IsPrecisionLanding)
        {
            _stickTimer -= dt;
            result.Velocity = new Vector3(0f, result.Velocity.Y, 0f);
            return onFloor && !JumpPressed; // a jump cuts it short
        }

        _precisionTime += dt;
        float fall = Mathf.Max(Body.GlobalPosition.Y - PrecisionTarget.Y, 0f), vy = result.Velocity.Y;
        if (onFloor && _precisionTime > 0.1f)
        {
            IsPrecisionJumping = false;
            _stickTimer = ScaleDuration(PrecisionStick);
            _lean = 0f;
            result.Velocity = Vector3.Zero;
            result.JumpConsumed = true;
            PrecisionLanded?.Invoke();
            if (Beyond(Maneuver.PrecisionJump))
            {
                // Can't kill the speed in time and tips over the far side
                Vector3 on = Flat(PrecisionTarget - _precisionFrom).Normalized();
                _stickTimer = 0f;
                Fail(Maneuver.PrecisionJump, true, on * 1.8f, Vector3.Up.Cross(on) * 2.5f, ref result);
            }
            return true;
        }
        if (_precisionTime > _precisionAir + 0.2f) { IsPrecisionJumping = false; return false; }

        // Keep aiming at the target for the time that is left
        float left = Mathf.Max((vy + Mathf.Sqrt(vy * vy + 2f * Gravity * fall)) / Gravity, dt);
        Vector3 v = (Flat(PrecisionTarget - Body.GlobalPosition) / left).LimitLength(FlipMaxSpeed * 1.5f);
        result.Velocity = new Vector3(v.X, vy, v.Z);
        result.JumpConsumed = true;
        _lastFallSpeed = Mathf.Max(_lastFallSpeed, -vy);
        return true;
    }
}
