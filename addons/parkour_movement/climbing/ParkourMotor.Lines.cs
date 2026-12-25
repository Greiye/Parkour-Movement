using System;
using Godot;

namespace ParkourMovement;

// Lines to climb hand over hand or slide down, and hanging along pipes. A thin bar jumped at along its length is hung from hand over hand; jumped at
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

    [Export] public float LineClimb { get; set; } = 8f;     // metres up a 45 degree line that a normal character's stamina lasts for. On the level it goes three times as far

    public bool IsOnZip { get; private set; }       // holding on to a line
    public bool IsZipping { get; private set; }     // and sliding down it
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
            if (wishDir.Dot(way) < 0f) TurnOnLine();    // facing the way it was jumped at
            (ZipSpeed, IsZipping, IsOnZip) = (0f, false, true);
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

    private void TurnOnLine() => (_lineStart, LineDirection, LineDistance) = (_lineStart + LineDirection * _lineLength, -LineDirection, _lineLength - LineDistance);

    // Hangs still until told otherwise. Pushing climbs along it, and the slide button lets it run
    private void StepZip(float dt, Vector3 wishDir, ref StepResult result)
    {
        if (IsZipping) { StepSlideDown(dt, ref result); return; }
        result.JumpConsumed = true;
        float along = wishDir.Dot(Flat(LineDirection).Normalized());
        if (JumpPressed)
        {
            ReleaseZip();
            result.Velocity = Flat(LineDirection).Normalized() * (along < -0.3f ? -1f : 1f) * 3.5f * Row.MoveSpeed + Vector3.Up * 2.4f;
            return;
        }
        if (Input.IsActionJustPressed(SlideAction))
        {
            if (Mathf.Abs(LineDirection.Y) < 0.03f) { ReleaseZip(); Drop(LineDirection); result.Velocity = Vector3.Zero; return; }     // nowhere to slide to
            if (LineDirection.Y > 0f) TurnOnLine();
            (IsZipping, ZipSpeed) = (true, 1.5f);
        }
        else if (Mathf.Abs(along) > 0.3f)
        {
            float up = LineDirection.Y * Mathf.Sign(along), steep = Mathf.Clamp(up / 0.707f, 0f, 1.4f), was = LineDistance;
            bool spent = UseStamina && Stamina <= 0f && up > -0.03f;       // out of breath there is only hanging on, or down
            if (!spent)
            {
                LineDistance = Mathf.Clamp(LineDistance + along * PipeSpeed / (Row.ManeuverTime * CadenceScale) * (1f - 0.35f * steep) * (OneHanded ? 0.5f : 1f) * dt, 0.3f, _lineLength - 0.3f);
                Vector3 feet = LinePoint + Vector3.Down * HangReach;
                if (up < 0f && Hit(feet + Vector3.Up * 0.3f, Vector3.Down, 0.35f, out _)) { ReleaseZip(); result.Velocity = Vector3.Zero; return; }     // the feet are down: stand
                if (!Fits(feet)) LineDistance = was;
                float gone = Mathf.Abs(LineDistance - was);
                if (gone > 0f) _lineWork = 0.15f;
                Tire(gone / LineClimb * 0.98f * Mathf.Lerp(1f / 3f, 1f, steep));
            }
        }
        _lineWork -= dt;
        BarPoint = LinePoint;
        MoveHeld(dt, BarPoint + Vector3.Down * HangReach, ref result);
    }

    // The arms are at work and there is breath for it: then it is the stamina that goes, not the grip
    private bool WorksAlongLine => IsOnZip && UseStamina && Stamina > 0f && (IsZipping || _lineWork > 0f);
    private float _lineWork;

    private void StepSlideDown(float dt, ref StepResult result)
    {
        result.JumpConsumed = true;
        bool jump = JumpPressed;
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
        IsOnZip = IsZipping = false;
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
        if (JumpPressed)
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
            LineDistance = Mathf.Clamp(LineDistance + along * PipeSpeed / (Row.ManeuverTime * CadenceScale) * (OneHanded ? 0.5f : 1f) * dt, 0.3f, _lineLength - 0.3f);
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
