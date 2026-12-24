using System;
using Godot;

namespace ParkourMovement;

// Stepping up: low blocks, kerbs and stairs are walked onto without a jump and without losing speed.
public partial class ParkourMotor
{
    [ExportGroup("Step up")]
    [Export] public bool AutoStepUp { get; set; } = true;
    [Export] public float StepUpMinSpeed { get; set; } = 1f;    // slowest a step is taken

    public event Action SteppedUp;                              // onto something high enough to need a proper step

    public bool IsSteppingUp { get; private set; }
    public bool IsHighStep { get; private set; }
    public float StepProgress => Mathf.Clamp(_stepTime / _stepDuration, 0f, 1f);
    public Vector3 StepPoint { get; private set; }              // where the leading foot goes

    private Vector3 _stepFrom, _stepTo, _stepDir;
    private float _stepTime, _stepDuration = 1f, _stepSpeed, _stepPeak, _stepFront;

    private bool TryStepUp(float dt, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!AutoStepUp || wishDir.LengthSquared() < 0.01f || JumpPressed) return false;
        Vector3 dir = Flat(wishDir).Normalized(), feet = Body.GlobalPosition;
        float speed = Mathf.Max(Flat(result.Velocity).Dot(dir), StepUpMinSpeed);
        if (!Cast(feet + Vector3.Up * 0.07f, feet + Vector3.Up * 0.07f + dir * (0.45f + speed * 0.05f), out Vector3 face, out Vector3 normal, out _)) return false;
        if (normal.Y > 0.7f || dir.Dot(Flat(normal).Normalized()) > -0.5f) return false; // walkable, or passing by

        // The first flat top behind the face; a sloping face puts it further in
        float front = Flat(face - feet).Length(), limit = row.StepUpHeight;
        float Top(float d) => Cast(feet + dir * d + Vector3.Up * (limit + 0.1f), feet + dir * d + Vector3.Down * 0.3f, out Vector3 p, out Vector3 n, out _) && n.Y > 0.7f ? p.Y - feet.Y : -1f;
        float edge = 0f, height = 0f;
        for (float d = front + 0.04f; d < front + 0.45f && height < 0.08f; d += 0.08f) (edge, height) = (d, Top(d));
        if (height < 0.08f || height > limit) return false;

        // Stand on it, on the next stair, on the far side of something narrow, or just on its edge where the next stair is as high and close
        foreach (float past in new[] { 0.4f, 0.3f, 0.5f, 0.7f, 0.1f })
        {
            float end = Top(edge + past);
            if (end > limit || end < -0.25f) continue;
            float peak = Mathf.Max(height, end);
            Vector3 to = feet + dir * (edge + past) + Vector3.Up * (end + 0.01f);
            if (!Fits(to) || Hit(feet + Vector3.Up * (peak + 0.3f), dir, edge + past + 0.2f, out _) || Hit(feet + Vector3.Up * 1.7f, Vector3.Up, peak + 0.05f, out _)) continue;

            IsSteppingUp = true;
            IsHighStep = height > 0.22f;
            StepPoint = feet + dir * (edge + 0.1f) + Vector3.Up * height;
            (_stepFrom, _stepTo, _stepDir, _stepSpeed) = (feet, to, dir, speed);
            _stepPeak = feet.Y + peak;
            _stepFront = Mathf.Clamp((edge + 0.1f) / (edge + past), 0.4f, 0.8f);
            _stepTime = 0f;
            _stepDuration = Mathf.Max((edge + past) / speed, peak / 3f); // legs only lift so fast
            if (IsHighStep) SteppedUp?.Invoke();
            StepStepUp(dt, ref result); // moves in this tick already, so nothing is lost on stairs
            return true;
        }
        return false;
    }

    private void StepStepUp(float dt, ref StepResult result)
    {
        _stepTime += dt;
        float t = StepProgress;
        Vector3 at = _stepFrom.Lerp(_stepTo, t);
        at.Y = t < _stepFront ? Mathf.Lerp(_stepFrom.Y, _stepPeak, Mathf.SmoothStep(0f, 1f, t / _stepFront))
            : Mathf.Lerp(_stepPeak, _stepTo.Y, Mathf.SmoothStep(0f, 1f, (t - _stepFront) / (1f - _stepFront)));
        Body.GlobalPosition = at;
        Body.Velocity = result.Velocity = _stepDir * _stepSpeed;
        result.TookOver = true;
        if (t < 1f) return;
        IsSteppingUp = false;
        _wasOnFloor = true;
        _lastFallSpeed = 0f;
        if (IsHighStep && Rng.Randf() < Clumsiness * 0.25f) Stumble(_stepDir); // catches a toe
    }
}
