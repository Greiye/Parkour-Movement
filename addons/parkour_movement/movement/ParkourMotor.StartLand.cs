using System;
using Godot;

namespace ParkourMovement;

// Weight at both ends of a run or jump: a short push-off from a standstill, and landings that cost more the harder they are.
public partial class ParkourMotor
{
    [ExportGroup("Starts and landings")]
    [Export] public bool EaseStarts { get; set; } = true;
    [Export] public float StartBaseDuration { get; set; } = 0.22f;
    [Export] public bool HeavyLandings { get; set; } = true;        // a hard landing slows the next steps; a roll avoids it
    [Export] public float HeavyFallSpeed { get; set; } = 6.5f;

    public event Action PushedOff;
    public event Action<float> Landed;                              // how hard, 0..1; not when rolling or falling over

    public bool IsStarting { get; private set; }
    public float LandingRecovery => _recoverFor > 0f ? _recover / _recoverFor : 0f; // 1 just after a hard landing, 0 when over it

    private float _startTime = 10f, _recover, _recoverFor;

    private void TouchDown(float fallSpeed)
    {
        HurtByLanding(fallSpeed);
        if (fallSpeed < 1.5f || InMove) return;
        float hard = Mathf.Clamp((fallSpeed - 2f) / 9f, 0f, 1f);
        if (HeavyLandings && fallSpeed > HeavyFallSpeed) _recover = _recoverFor = ScaleDuration(0.2f + 0.45f * hard);
        Landed?.Invoke(hard);
    }

    private void StepWeight(float dt, bool onFloor, bool wasSkidding, Vector3 wishDir, ref StepResult result)
    {
        IsStarting = false;
        if (_recover > 0f) _recover -= dt;
        if (!onFloor || IsDashing || InMove || result.JumpConsumed || JumpPressed) { _startTime = 10f; return; }
        Vector3 flat = Flat(result.Velocity);
        float speed = flat.Length(), most = float.MaxValue;
        bool wish = Flat(wishDir).LengthSquared() > 0.01f;
        if ((!wish && speed < 0.6f) || (wasSkidding && !IsSkidding && SkidReversing)) _startTime = 0f;
        float time = ScaleDuration(StartBaseDuration);
        if (EaseStarts && !FaceView && wish && _startTime < time)
        {
            bool first = _startTime <= 0f;
            _startTime += dt;
            most = ScaleGroundSpeed(1.2f + 5f * _startTime / time);
            IsStarting = true;
            if (first) PushedOff?.Invoke();
        }
        if (_recover > 0f) most = Mathf.Min(most, ScaleGroundSpeed(Mathf.Lerp(5.5f, 1.2f, LandingRecovery)));
        if (speed <= most) return;
        flat *= most / speed;
        result.Velocity = new Vector3(flat.X, result.Velocity.Y, flat.Z);
    }
}
