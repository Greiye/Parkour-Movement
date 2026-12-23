using System;
using Godot;

namespace ParkourMovement;

// Letting go at a run, or turning straight back, skids to a halt over a step or two instead of stopping dead.
// Steering anywhere else, jumping or any other move cuts it short.
public partial class ParkourMotor
{
    [ExportGroup("Skid")]
    [Export] public bool SkidToStop { get; set; } = true;
    [Export] public float SkidMinSpeed { get; set; } = 3.5f;        // before agility: above a walk, below a run
    [Export] public float SkidBaseDuration { get; set; } = 0.22f;   // plus SkidPerSpeed for every m/s; shorter with agility
    [Export] public float SkidPerSpeed { get; set; } = 0.035f;

    public event Action Skidded;

    public bool IsSkidding { get; private set; }
    public bool SkidReversing { get; private set; }                 // turning back, not just stopping
    public float SkidProgress => IsSkidding ? Mathf.Clamp(_skidTime / _skidDuration, 0f, 1f) : 0f;
    public Vector3 SkidDirection { get; private set; }

    private float _skidTime, _skidDuration = 1f, _skidSpeed, _steadyRun;

    private void TrackSteadyRun(float dt, bool onFloor, Vector3 velocity, Vector3 wishDir)
    {
        if (!onFloor || IsDashing || IsSliding || IsRolling || IsFlipping || IsCrouching) { _steadyRun = 0f; return; }
        Vector3 flat = Flat(velocity), wish = Flat(wishDir);
        if (wish.LengthSquared() < 0.01f) return; // just let go
        if (flat.Dot(wish.Normalized()) > 0.7f * flat.Length()) _steadyRun = flat.Length() > ScaleGroundSpeed(SkidMinSpeed) ? _steadyRun + dt : 0f;
    }

    private void StepSkid(float dt, bool onFloor, bool wasSkidding, Vector3 wishDir, ref StepResult result)
    {
        Vector3 wish = Flat(wishDir);
        bool let = wish.LengthSquared() < 0.01f;
        if (!SkidToStop || !onFloor || FaceView || IsDashing || IsBracing || IsBalancing || IsStumbling || result.JumpConsumed || Input.IsActionJustPressed(JumpAction)) return;
        if (!wasSkidding)
        {
            Vector3 flat = Flat(result.Velocity);
            float speed = flat.Length();
            if (_steadyRun < 0.2f || speed < ScaleGroundSpeed(SkidMinSpeed) || !(let || wish.Normalized().Dot(flat / speed) < -0.7f)) return;
            _steadyRun = _skidTime = 0f;
            SkidReversing = false;
            SkidDirection = flat / speed;
            _skidSpeed = speed;
            _skidDuration = ScaleDuration(SkidBaseDuration + SkidPerSpeed * speed);
        }
        bool back = !let && wish.Normalized().Dot(SkidDirection) < -0.7f;
        if (!let && !back) return;
        _skidTime += dt * (back ? 1.25f : 1f); // digs in harder to turn back
        if (_skidTime >= _skidDuration || (Body.IsOnWall() && Body.GetWallNormal().Dot(SkidDirection) < -0.5f)) return;
        // Never over an edge
        Vector3 ahead = Body.GlobalPosition + SkidDirection * 0.55f;
        if (!Cast(ahead + Vector3.Up * 0.4f, ahead + Vector3.Down * 0.6f, out _, out _, out _)) return;
        SkidReversing = back;
        IsSkidding = true;
        Vector3 v = SkidDirection * _skidSpeed * (1f - _skidTime / _skidDuration);
        result.Velocity = new Vector3(v.X, result.Velocity.Y, v.Z);
        if (!wasSkidding) Skidded?.Invoke();
    }
}
