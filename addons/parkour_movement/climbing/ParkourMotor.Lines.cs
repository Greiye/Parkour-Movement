using System;
using Godot;

namespace ParkourMovement;

// Zip lines, and hanging along pipes. A thin bar jumped at along its length is hung from hand over hand; jumped at
// across, it is swung on. Jump pulls up on top of a pipe; slide, while balancing on one, swings down under it.
public partial class ParkourMotor
{
    [ExportGroup("Zip lines and pipes")]
    [Export] public float ZipMaxSpeed { get; set; } = 11f;
    [Export] public float PipeSpeed { get; set; } = 1.1f;

    public event Action ZipStarted;
    public event Action ZipEnded;
    public event Action PipeGrabbed;
    public event Action PipeReleased;

    public bool IsOnZip { get; private set; }
    public bool IsOnPipe { get; private set; }
    public bool IsClimbingPipe => IsOnPipe && _pipeUp > 0f;
    public Vector3 LineDirection { get; private set; }  // the way the character faces along the line or pipe
    public float LineDistance { get; private set; }     // how far along it the hands are, metres
    public float ZipSpeed { get; private set; }

    private Vector3 _lineStart, _pipeFrom;
    private float _lineLength, _pipeUp, _pipeRadius, _zipCooldown, _holdTime = 0.12f;

    private Vector3 LinePoint => _lineStart + LineDirection * LineDistance;

    private bool TryGrabZip(float dt, AgilityRow row, Vector3 velocity, Vector3 wishDir)
    {
        if (_zipCooldown > 0f) { _zipCooldown -= dt; return false; }
        if (!row.Has(Maneuver.ZipLine) || wishDir.LengthSquared() < 0.01f || velocity.Y < -GrabMaxFallSpeed) return false;
        Vector3 hands = Body.GlobalPosition + Vector3.Up * HangReach;
        foreach (var line in ZipLine.All)
        {
            if (line.GetWorld3D() != Body.GetWorld3D()) continue;
            Vector3 high = line.High, way = line.Low - high;
            float length = way.Length();
            way /= length;
            float along = Mathf.Clamp((hands - high).Dot(way), 0.2f, length);
            if (along > length - 1.5f || (high + way * along).DistanceTo(hands) > 0.55f || !Fits(high + way * along + Vector3.Down * HangReach)) continue;
            (_lineStart, LineDirection, _lineLength, LineDistance) = (high, way, length, along);
            BarPoint = LinePoint;
            ZipSpeed = Mathf.Max(velocity.Dot(way), 1.5f);
            IsOnZip = true;
            StartHold(0.12f);
            ZipStarted?.Invoke();
            return true;
        }
        return false;
    }

    private void StartHold(float time)
    {
        _barStart = Body.GlobalPosition;
        _barBlend = 0f;
        _holdTime = time;
        _dashTimer = _jumpLock = 0f;
        ResetAirCounters();
    }

    private void StepZip(float dt, ref StepResult result)
    {
        result.JumpConsumed = true;
        bool jump = Input.IsActionJustPressed(JumpAction);
        ZipSpeed = Mathf.Min(ZipSpeed + (-LineDirection.Y * Gravity - 0.12f * ZipSpeed) * dt, ZipMaxSpeed);
        float next = LineDistance + ZipSpeed * dt;
        Vector3 to = _lineStart + LineDirection * next + Vector3.Down * HangReach;
        bool end = next > _lineLength - 0.8f || Hit(to + Vector3.Up * 0.3f, Vector3.Down, 0.4f, out _) || !Fits(to);
        if (jump || end || Input.IsActionJustPressed(SlideAction))
        {
            ReleaseZip();
            // Runs it off at the end rather than being flung
            result.Velocity = Flat(LineDirection).Normalized() * (end ? Mathf.Min(ZipSpeed, 5.5f) : ZipSpeed) + Vector3.Up * (jump ? 3f : 0f);
            return;
        }
        LineDistance = next;
        BarPoint = LinePoint;
        MoveHeld(dt, to, ref result);
    }

    private void ReleaseZip()
    {
        if (!IsOnZip) return;
        IsOnZip = false;
        _zipCooldown = 0.6f;
        _holdTime = 0.12f;
        _wasOnFloor = false;
        ZipEnded?.Invoke();
    }

    private void HoldPipe(PhysicsBody3D pipe, Vector3 point, Vector3 axis, float half, float radius, Vector3 facing, float time)
    {
        LineDirection = axis.Dot(facing) < 0f ? -axis : axis;
        Vector3 middle = PipeMiddle(pipe, point, axis);
        _lineStart = middle - LineDirection * half;
        _lineLength = half * 2f;
        LineDistance = (point - _lineStart).Dot(LineDirection);
        BarPoint = LinePoint;
        _pipeRadius = radius;
        _pipeUp = 0f;
        IsOnPipe = true;
        Hold(pipe);
        StartHold(time);
        PipeGrabbed?.Invoke();
    }

    private static Vector3 PipeMiddle(PhysicsBody3D pipe, Vector3 point, Vector3 axis)
    {
        foreach (var child in pipe.GetChildren())
            if (child is CollisionShape3D shape && (shape.GlobalPosition - point).Cross(axis).Length() < 0.05f) return shape.GlobalPosition;
        return point;
    }

    // From balancing on top to hanging underneath
    private bool TrySwingUnder(AgilityRow row, ref StepResult result)
    {
        if (!IsBalancing || BeamDirection == Vector3.Zero || !row.Has(Maneuver.BarSwing) || !Input.IsActionJustPressed(SlideAction)) return false;
        if (!FindBar(-0.05f, false, out var pipe, out Vector3 point, out Vector3 axis, out float half, out float radius) || !Fits(point + Vector3.Down * HangReach)) return false;
        Vector3 facing = Flat(-Body.GlobalBasis.Z);
        EndBalance();
        HoldPipe(pipe, point, axis, half, radius, facing, 0.45f);
        result.JumpConsumed = result.TookOver = true;
        result.Velocity = Vector3.Zero;
        return true;
    }

    private void StepPipe(float dt, Vector3 wishDir, ref StepResult result)
    {
        result.JumpConsumed = true;
        if (_pipeUp > 0f)
        {
            // Up round the side of it
            _pipeUp = Mathf.Min(1f, _pipeUp + dt / ScaleDuration(0.9f));
            Vector3 side = LineDirection.Cross(Vector3.Up).Normalized(), top = BarPoint + Vector3.Up * (_pipeRadius + 0.02f);
            Body.GlobalPosition = _pipeFrom.Lerp(top, Mathf.SmoothStep(0f, 1f, _pipeUp)) + side * 0.35f * Mathf.Sin(_pipeUp * Mathf.Pi);
            Body.Velocity = result.Velocity = Vector3.Zero;
            result.TookOver = true;
            if (_pipeUp < 1f) return;
            ReleasePipe();
            LetPass();
            _wasOnFloor = true;
            return;
        }

        float along = wishDir.Dot(LineDirection);
        if (Input.IsActionJustPressed(SlideAction))
        {
            ReleasePipe();
            Drop(LineDirection);
            result.Velocity = Vector3.Zero;
            return;
        }
        if (Input.IsActionJustPressed(JumpAction))
        {
            if (Mathf.Abs(along) < 0.3f && Fits(BarPoint + Vector3.Up * (_pipeRadius + 0.02f))) { _pipeUp = 0.001f; _pipeFrom = Body.GlobalPosition; }
            else
            {
                ReleasePipe();
                result.Velocity = Flat(LineDirection).Normalized() * (along < -0.3f ? -1f : 1f) * 3.5f * Row.MoveSpeed + Vector3.Up * 2.4f;
                return;
            }
        }
        else if (Mathf.Abs(along) > 0.3f)
        {
            float was = LineDistance;
            LineDistance = Mathf.Clamp(LineDistance + along * PipeSpeed / Row.ManeuverTime * (OneHanded ? 0.5f : 1f) * dt, 0.3f, _lineLength - 0.3f);
            if (!Fits(LinePoint + Vector3.Down * HangReach)) LineDistance = was;
            BarPoint = LinePoint;
        }
        MoveHeld(dt, BarPoint + Vector3.Down * HangReach, ref result);
    }

    private void ReleasePipe()
    {
        if (!IsOnPipe) return;
        IsOnPipe = false;
        _pipeUp = 0f;
        _holdTime = 0.12f;
        _barCooldown = 0.6f;
        _wasOnFloor = false;
        PipeReleased?.Invoke();
    }
}
