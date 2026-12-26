using System;
using Godot;

namespace ParkourMovement;

// Swinging on horizontal bars and climbing vertical poles. Any thin cylinder, capsule or box collision shape
// counts, so nothing needs marking up. The motor moves the body while it holds on.
//   Bar:  push the way it swings to build height, jump to let go and fly, slide to drop.
//   Pole: push toward it to climb, away to climb down, sideways to go round; jump leaps off, slide slides down.
public partial class ParkourMotor
{
    [ExportGroup("Bars and poles")]
    [Export] public float BarMaxThickness { get; set; } = 0.2f;
    [Export] public float BarGrabRadius { get; set; } = 0.45f;      // how close the hands must come
    [Export] public float SwingLength { get; set; } = 1.1f;         // bar to the middle of the body
    [Export] public float SwingPump { get; set; } = 2.4f;
    [Export] public float SwingMaxAngle { get; set; } = 95f;        // degrees from hanging straight down
    [Export] public float SwingReleaseUp { get; set; } = 1.4f;
    [Export] public bool GiantSwings { get; set; } = true;          // pushed hard enough, the swing goes right over the top
    [Export] public float GiantSwingLoss { get; set; } = 0.06f;     // drag on a body held out straight
    [Export] public float GiantSwingMax { get; set; } = 7.2f;       // radians a second at the bottom
    [Export] public float PoleClimbSpeed { get; set; } = 1.1f;
    [Export] public float PoleSlideSpeed { get; set; } = 3.5f;

    public event Action BarGrabbed;
    public event Action BarReleased;
    public event Action PoleGrabbed;
    public event Action PoleReleased;

    public bool IsOnBar { get; private set; }
    public bool IsOnPole { get; private set; }
    public bool IsHolding => IsOnBar || IsOnPole || IsOnZip || IsOnPipe;
    public Vector3 BarPoint { get; private set; }       // where the hands hold the bar, or the pole's axis at the feet
    public Vector3 BarAxis { get; private set; }
    public Vector3 SwingForward { get; private set; }   // the way the character faces
    public float SwingAngle { get; private set; }       // radians, positive in front
    public float PoleClimb { get; private set; }        // vertical speed on a pole

    private const float HalfBody = 0.9f;
    public bool IsGiantSwing => IsOnBar && _giant;       // held out straight and going all the way round
    public int GiantTurns { get; private set; }
    public event Action GiantTurned;

    private bool _giant;
    private float _swingSpeed, _barBlend, _barCooldown, _poleAngle, _poleSpin, _poleTop, _poleDistance;
    private bool _poleSlide;
    private Vector3 _poleWish;
    private Vector2 _poleMove;  // x: round it, y: up or down
    private Vector3 _barStart;
    private PhysicsBody3D _bar;
    private SphereShape3D _handShape;
    private PhysicsShapeQueryParameters3D _hands;

    private bool TryGrabBar(float dt, AgilityRow row, Vector3 velocity, Vector3 wishDir)
    {
        if (_barCooldown > 0f && (_barCooldown -= dt) <= 0f) LetPass();
        if (velocity.Y < -GrabMaxFallSpeed || wishDir.LengthSquared() < 0.01f) return false;
        if (row.Has(Maneuver.BarSwing) && FindBar(HangReach, false, out var bar, out Vector3 point, out Vector3 axis, out float half, out float radius))
        {
            Vector3 heading = Flat(velocity).Length() > 0.5f ? Flat(velocity).Normalized() : Flat(wishDir).Normalized();
            if (Mathf.Abs(heading.Dot(axis)) > 0.75f)
            {
                if (!Fits(point + Vector3.Down * HangReach)) return false;
                HoldPipe(bar, point, axis, half, radius, heading, 0.12f);
                return true;
            }
            Vector3 forward = Vector3.Up.Cross(axis).Normalized();
            float way = Flat(velocity).Length() > 0.5f ? velocity.Dot(forward) : -Body.GlobalBasis.Z.Dot(forward);
            SwingForward = way < 0f ? -forward : forward;
            GripBar(bar, point, axis, Body.GlobalPosition + Vector3.Up * HalfBody - point, velocity);
            return true;
        }
        if (row.Has(Maneuver.PoleClimb) && FindBar(1.2f, true, out bar, out point, out axis, out half, out radius))
        {
            Vector3 away = Flat(Body.GlobalPosition - point);
            if (away.LengthSquared() < 0.001f) away = Body.GlobalBasis.Z;
            if (wishDir.Dot(away) > 0.3f * away.Length()) return false; // moving off, not on
            _poleDistance = radius + 0.37f;
            _poleAngle = Mathf.Atan2(away.X, away.Z);
            Vector3 tangent = new(Mathf.Cos(_poleAngle), 0f, -Mathf.Sin(_poleAngle));
            _poleSpin = Mathf.Clamp(velocity.Dot(tangent) / _poleDistance, -8f, 8f); // momentum carries it round
            BarPoint = point with { Y = Body.GlobalPosition.Y };
            BarAxis = Vector3.Up;
            _poleTop = point.Y + half;
            _poleSlide = false;
            _poleWish = Vector3.Zero;
            IsOnPole = true;
            Hold(bar);
            PoleGrabbed?.Invoke();
            return true;
        }
        return false;
    }

    // offset: the middle of the body from the hands
    private void GripBar(PhysicsBody3D bar, Vector3 point, Vector3 axis, Vector3 offset, Vector3 velocity)
    {
        BarAxis = axis;
        BarPoint = point;
        SwingAngle = Mathf.Clamp(Mathf.Atan2(offset.Dot(SwingForward), Mathf.Max(-offset.Y, 0.1f)), -1.2f, 1.2f);
        Vector3 tangent = SwingForward * Mathf.Cos(SwingAngle) + Vector3.Up * Mathf.Sin(SwingAngle);
        _swingSpeed = Mathf.Clamp(velocity.Dot(tangent), -5f, 5f) / SwingLength;
        IsOnBar = true;
        _giant = false;
        GiantTurns = 0;
        Hold(bar);
        BarGrabbed?.Invoke();
    }

    private void Hold(PhysicsBody3D bar)
    {
        LetPass();
        _bar = bar;
        Body.AddCollisionExceptionWith(bar);
        _barStart = Body.GlobalPosition;
        _barBlend = 0f;
        _dashTimer = _jumpLock = 0f;
        ResetAirCounters();
    }

    // The bar just let go of is ignored for a moment, then is solid again.
    private void LetPass()
    {
        if (IsInstanceValid(_bar)) Body.RemoveCollisionExceptionWith(_bar);
        _bar = null;
        _barCooldown = 0f;
    }

    // point: nearest place to hold, kept in from the ends (for a pole, its centre). half: half its length.
    private bool FindBar(float height, bool vertical, out PhysicsBody3D bar, out Vector3 point, out Vector3 axis, out float half, out float radius)
    {
        (bar, point, axis, half, radius) = (null, default, default, 0f, 0f);
        _handShape ??= new SphereShape3D();
        _hands ??= new PhysicsShapeQueryParameters3D { Shape = _handShape, Exclude = new Godot.Collections.Array<Rid> { Body.GetRid() } };
        Vector3 at = Body.GlobalPosition + Vector3.Up * height - Flat(Body.GlobalBasis.Z).Normalized() * 0.1f;
        _handShape.Radius = vertical ? BarGrabRadius + 0.1f : BarGrabRadius;
        _hands.Transform = new Transform3D(Basis.Identity, at);
        _hands.CollisionMask = WorldMask;
        var hits = Body.GetWorld3D().DirectSpaceState.IntersectShape(_hands, 8);
        foreach (var hit in hits)
        {
            if (bar != null) break;
            if (hit["collider"].AsGodotObject() is not PhysicsBody3D body || body == _bar) continue;
            if (body.ShapeOwnerGetOwner(body.ShapeFindOwner(hit["shape"].AsInt32())) is not CollisionShape3D shape) continue;
            if (!Thin(shape, out Vector3 dir, out float h, out float r) || (vertical ? Mathf.Abs(dir.Y) < 0.95f : Mathf.Abs(dir.Y) > 0.3f)) continue;
            Vector3 middle = shape.GlobalPosition;
            float along = Mathf.Clamp((at - middle).Dot(dir), -Mathf.Max(h - 0.3f, 0f), Mathf.Max(h - 0.3f, 0f));
            (bar, axis, half, radius) = (body, dir, h, r);
            point = vertical ? middle : middle + dir * along;
        }
        Free(hits);
        return bar != null;
    }

    private bool Thin(CollisionShape3D node, out Vector3 dir, out float half, out float radius)
    {
        Basis b = node.GlobalBasis;
        (dir, half, radius) = (b.Y.Normalized(), 0f, 0f);
        float length;
        switch (node.Shape)
        {
            case CylinderShape3D c: (length, radius) = (c.Height, c.Radius); break;
            case CapsuleShape3D c: (length, radius) = (c.Height, c.Radius); break;
            case BoxShape3D box:
                Vector3 s = box.Size;
                int longest = (int)s.MaxAxisIndex();
                length = s[longest];
                dir = b[longest].Normalized();
                s[longest] = 0f;
                radius = s[(int)s.MaxAxisIndex()] * 0.5f;
                break;
            default: return false;
        }
        half = length * 0.5f;
        return radius * 2f <= BarMaxThickness && length > 0.8f;
    }

    private void StepBar(float dt, Vector3 wishDir, ref StepResult result)
    {
        result.JumpConsumed = true;
        Vector3 tangent = SwingForward * Mathf.Cos(SwingAngle) + Vector3.Up * Mathf.Sin(SwingAngle);
        bool jump = JumpPressed;
        if (Input.IsActionJustPressed(FlipAction) && AttemptRow().Has(Maneuver.Flyaway) || FreerunJump && Row.Has(Maneuver.Flyaway)) { if (!StartRelease(wishDir, ref result)) StartFlyaway(tangent, ref result); return; }
        if (jump || Input.IsActionJustPressed(SlideAction))
        {
            ReleaseBar();
            if (!jump) Drop(SwingForward);
            result.Velocity = jump ? tangent * _swingSpeed * SwingLength + Vector3.Up * SwingReleaseUp : Vector3.Zero;
            return;
        }

        float push = wishDir.Dot(SwingForward);
        bool over = GiantSwings && Row.Has(Maneuver.GiantSwing) && Allows(Maneuver.GiantSwing);
        float accel = -Gravity / (SwingLength * 1.15f) * Mathf.Sin(SwingAngle) - (over ? GiantSwingLoss : 0.2f) * _swingSpeed;
        if (Mathf.Abs(push) > 0.3f && push * _swingSpeed >= 0f) accel += Mathf.Sign(push) * SwingPump * Row.MoveSpeed * (over ? 1.35f : 1f);
        _swingSpeed += accel * dt;
        float next = SwingAngle + _swingSpeed * dt, max = Mathf.DegToRad(SwingMaxAngle);
        if (over)
        {
            _swingSpeed = Mathf.Clamp(_swingSpeed, -GiantSwingMax, GiantSwingMax);
            if (Mathf.Abs(next) > 1.9f) _giant = true;
            else if (Mathf.Abs(next) < 0.4f && Mathf.Abs(_swingSpeed) < 4.6f) _giant = false;   // too slow to get over again
            if (Mathf.Abs(next) > Mathf.Pi) { next -= Mathf.Tau * Mathf.Sign(next); GiantTurns++; Tire(0.03f); GiantTurned?.Invoke(); }
        }
        else if (Mathf.Abs(next) > max) { next = Mathf.Clamp(next, -max, max); _swingSpeed = 0f; }
        if (!Fits(SwingPosition(next))) { _swingSpeed *= -0.3f; next = SwingAngle; } // feet meet a wall
        SwingAngle = next;
        MoveHeld(dt, SwingPosition(next), ref result);
    }

    // Lets go into a flip that carries on the way the swing was turning: backward off the front of it, forward off the back
    private void StartFlyaway(Vector3 tangent, ref StepResult result)
    {
        Vector3 facing = SwingForward, off = tangent * _swingSpeed * SwingLength;
        bool back = _swingSpeed >= 0f;
        ReleaseBar();
        float up = Mathf.Clamp(off.Y + SwingReleaseUp + 1f, 3f, 5.5f);
        StartFlip(back ? FlipKind.Flyaway : FlipKind.Front, Flat(off).LimitLength(GymnasticSpeed), up, facing, false, ref result);
        if (!IsFlipping) return;
        FlipChain = 0;
        FlipStarted?.Invoke(Flip);
    }

    private Vector3 SwingPosition(float angle) =>
        BarPoint + (SwingForward * Mathf.Sin(angle) + Vector3.Down * Mathf.Cos(angle)) * SwingLength + Vector3.Down * HalfBody;

    private void StepPole(float dt, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        result.JumpConsumed = true;
        Vector3 away = new(Mathf.Sin(_poleAngle), 0f, Mathf.Cos(_poleAngle));
        if (JumpPressed)
        {
            Vector3 dir = wishDir.LengthSquared() > 0.01f && wishDir.Dot(away) > -0.3f ? Flat(wishDir).Normalized() : away;
            ReleasePole();
            StartWallJump(away, dir * WallKickOut, WallKickUp, ref result);
            return;
        }
        if (Input.IsActionJustPressed(SlideAction)) _poleSlide = true;

        // Forward is up and back is down, wherever the view is from. Sideways goes round the way it looks on the screen, and
        // which way round that is is settled when it is first pushed, so holding it keeps going round
        Vector3 pushed = wishDir.LengthSquared() < 0.01f ? Vector3.Zero : (Body.GlobalBasis.Inverse() * wishDir).Normalized();
        if (pushed == Vector3.Zero) _poleWish = Vector3.Zero;
        else if (_poleWish == Vector3.Zero || _poleWish.Dot(pushed) < 0.7f)
        {
            _poleWish = pushed;
            float across = wishDir.Normalized().Dot(new Vector3(away.Z, 0f, -away.X));
            if (Mathf.Abs(across) < 0.2f) across = pushed.X;     // seen from the side, either way round looks the same
            _poleMove = Mathf.Abs(pushed.Z) >= Mathf.Abs(pushed.X) ? new Vector2(0f, -Mathf.Sign(pushed.Z)) : new Vector2(Mathf.Sign(across), 0f);
        }
        Vector2 move = _poleWish == Vector3.Zero ? Vector2.Zero : _poleMove;
        if (move.Y > 0f) _poleSlide = false;
        PoleClimb = _poleSlide ? -PoleSlideSpeed : move.Y * PoleClimbSpeed / (row.ManeuverTime * CadenceScale);
        _poleSpin *= Mathf.Exp(-1.8f * dt);
        float turn = _poleSpin + move.X * 2f;

        float angle = _poleAngle + turn * dt;
        float y = Mathf.Min(BarPoint.Y + PoleClimb * dt, _poleTop - 1.6f);
        Vector3 to = new Vector3(BarPoint.X + Mathf.Sin(angle) * _poleDistance, y, BarPoint.Z + Mathf.Cos(angle) * _poleDistance);
        if (PoleClimb < 0f && Hit(to + Vector3.Up * 0.3f, Vector3.Down, 0.35f, out _))
        {
            ReleasePole(); // reached the ground
            result.Velocity = Vector3.Zero;
            return;
        }
        if (!Fits(to)) { _poleSpin *= -0.3f; PoleClimb = 0f; MoveHeld(dt, Body.GlobalPosition, ref result); return; }
        _poleAngle = angle;
        BarPoint = BarPoint with { Y = y };
        SwingForward = -new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle));
        MoveHeld(dt, to, ref result);
    }

    // Eases from where the bar was caught onto the path of the hold
    private void MoveHeld(float dt, Vector3 to, ref StepResult result)
    {
        _barBlend = Mathf.Min(1f, _barBlend + dt / _holdTime);
        Body.GlobalPosition = _barStart.Lerp(to, _barBlend);
        Body.Velocity = result.Velocity = Vector3.Zero;
        result.TookOver = true;
    }

    private void ReleaseBar()
    {
        if (!IsOnBar) return;
        IsOnBar = false;
        _barCooldown = 0.6f;
        _wasOnFloor = false;
        BarReleased?.Invoke();
    }

    private void ReleasePole()
    {
        if (!IsOnPole) return;
        IsOnPole = false;
        PoleClimb = 0f;
        _barCooldown = 0.6f;
        _wasOnFloor = false;
        PoleReleased?.Invoke();
    }
}
