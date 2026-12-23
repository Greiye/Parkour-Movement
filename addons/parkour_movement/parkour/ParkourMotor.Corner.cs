using System;
using Godot;

namespace ParkourMovement;

// Corner swing: running along a wall and pressing jump while pushing toward it, just before it ends, hooks a hand on the
// corner and swings round it without losing speed.
// Squeezing: pushing into a gap narrower than the shoulders turns the body sideways and edges through.
public partial class ParkourMotor
{
    [ExportGroup("Corners and gaps")]
    [Export] public float CornerReach { get; set; } = 1.3f;         // how far before the corner it can be pressed
    [Export] public float SqueezeSpeed { get; set; } = 1.1f;
    [Export] public float SqueezeWidth { get; set; } = 0.38f;       // narrowest gap

    public event Action CornerSwung;
    public event Action SqueezeStarted;
    public event Action SqueezeEnded;

    public bool IsCornerSwinging { get; private set; }
    public Vector3 CornerPoint { get; private set; }                // where the hand holds
    public float CornerSide { get; private set; }                   // 1: the corner is on the right
    public bool IsSqueezing { get; private set; }
    public Vector3 SqueezeAxis { get; private set; }

    private float _cornerSpeed, _cornerRadius, _cornerTurned, _squeezeTime;
    private Vector3 _cornerDir, _squeezeCentre;
    private bool _squeezeInside;

    private bool TryStartCornerSwing(AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!row.Has(Maneuver.CornerSwing) || !JumpPressed) return false;
        Vector3 flat = Flat(result.Velocity), wish = Flat(wishDir), feet = Body.GlobalPosition + Vector3.Up * 1.3f;
        if (flat.Length() < LeapMinSpeed || wish.LengthSquared() < 0.01f) return false;
        // The wall being pushed toward, whichever side it is on
        Vector3 right = flat.Normalized().Cross(Vector3.Up), last = default, normal = default;
        if (!(Cast(feet, feet + right * 0.95f, out last, out normal, out _) && wish.Dot(normal) < 0f)
            && !(Cast(feet, feet - right * 0.95f, out last, out normal, out _) && wish.Dot(normal) < 0f)) return false;
        normal = Flat(normal).Normalized();
        Vector3 dir = Along(normal, flat);
        float side = dir.Cross(Vector3.Up).Dot(normal) < 0f ? 1f : -1f;
        if (dir.Dot(flat.Normalized()) < 0.6f || wish.Normalized().Dot(-normal) < 0.35f || Hit(feet, dir, CornerReach + 1f, out _)) return false;
        float to = 0f;
        while (Cast(feet + dir * (to + 0.05f), feet + dir * (to + 0.05f) - normal * 1.1f, out Vector3 next, out _, out _)) { last = next; if ((to += 0.05f) > CornerReach) return false; }
        // There has to be somewhere to go round there
        if (Hit(last + dir * 0.6f, -normal, 1.2f, out _)) return false;

        if (_peeking) return Peeked(Maneuver.CornerSwing, last);
        IsCornerSwinging = true;
        CornerPoint = last;
        CornerSide = side;
        _cornerDir = dir;
        _cornerSpeed = flat.Length();
        _cornerRadius = Mathf.Max(Flat(Body.GlobalPosition - last).Dot(normal), 0.5f);
        _cornerTurned = 0f;
        WallNormal = normal;
        _dashTimer = 0f;
        result.JumpConsumed = true;
        CornerSwung?.Invoke();
        if (Beyond(Maneuver.CornerSwing)) { IsCornerSwinging = false; Fail(Maneuver.CornerSwing, FarBeyond(Maneuver.CornerSwing), result.Velocity, dir * -side * 3f, ref result); }
        return true;
    }

    private bool StepCornerSwing(float dt, Vector3 wishDir, ref StepResult result)
    {
        result.JumpConsumed = true;
        Vector3 from = Flat(Body.GlobalPosition - CornerPoint);
        if (_cornerTurned == 0f && from.Dot(_cornerDir) < 0f)
        {
            // Not there yet; a wall in the way stops it
            if (Body.IsOnWall() && _cornerDir.Dot(Body.GetWallNormal()) < -0.7f) { IsCornerSwinging = false; return false; }
            result.Velocity = _cornerDir * _cornerSpeed + WallNormal * (_cornerRadius - from.Dot(WallNormal)) * 6f + Vector3.Up * result.Velocity.Y;
            return true;
        }
        float turn = Mathf.Min(_cornerSpeed / _cornerRadius * dt, Mathf.Pi / 2f - _cornerTurned);
        _cornerTurned += turn;
        Vector3 heading = _cornerDir.Rotated(Vector3.Up, -CornerSide * _cornerTurned), wanted = WallNormal.Rotated(Vector3.Up, -CornerSide * _cornerTurned) * _cornerRadius;
        result.Velocity = heading * _cornerSpeed + (wanted - from) * 8f + Vector3.Up * result.Velocity.Y;
        Body.GlobalRotation -= new Vector3(0f, CornerSide * turn, 0f); // the view comes round too
        if (_cornerTurned < Mathf.Pi / 2f - 0.001f && !Body.IsOnWall()) return true;
        IsCornerSwinging = false;
        result.Velocity = heading * _cornerSpeed + Vector3.Up * result.Velocity.Y;
        return true;
    }

    private bool TryStartSqueeze(Vector3 wishDir)
    {
        if (Collider?.Shape is not CapsuleShape3D capsule || _standingShape != null || wishDir.LengthSquared() < 0.01f || !Body.IsOnWall() || Body.GetWallNormal().Dot(wishDir) > -0.3f) return false;
        Vector3 dir = Flat(wishDir).Normalized(), side = dir.Cross(Vector3.Up), chest = Body.GlobalPosition + Vector3.Up;
        foreach (float o in new[] { 0f, 0.1f, -0.1f, 0.2f, -0.2f, 0.3f, -0.3f })
        {
            Vector3 from = chest + side * o, at = from + dir * 0.6f;
            if (Hit(from, dir, 0.9f, out _) || !Cast(at, at + side * 0.8f, out Vector3 a, out Vector3 face, out _) || !Cast(at, at - side * 0.8f, out Vector3 b, out _, out _)) continue;
            // The gap runs along its walls, not necessarily the way it was entered
            face = Flat(face).Normalized();
            Vector3 axis = Along(face, dir);
            float width = Mathf.Abs((a - b).Dot(face));
            if (width >= SqueezeWidth && width < 0.75f && axis.Dot(dir) > 0.6f)
            {
                IsSqueezing = true;
                SqueezeAxis = axis;
                _squeezeCentre = (a + b) * 0.5f;
                _squeezeTime = 0f;
                _squeezeInside = false;
                (_standingShape, _standingShapePosition) = (capsule, Collider.Position);
                Collider.Shape = new CapsuleShape3D { Radius = SqueezeWidth * 0.5f - 0.02f, Height = capsule.Height };
                SqueezeStarted?.Invoke();
                return true;
            }
        }
        return false;
    }

    private bool StepSqueeze(float dt, Vector3 wishDir, ref StepResult result)
    {
        _squeezeTime += dt;
        bool fits = Fits(Body.GlobalPosition);
        _squeezeInside |= !fits;
        if (fits && (_squeezeInside || _squeezeTime > 0.8f || wishDir.Dot(SqueezeAxis) < 0f)) { EndSqueeze(); return false; }
        Vector3 off = Flat(_squeezeCentre - Body.GlobalPosition);
        off -= SqueezeAxis * off.Dot(SqueezeAxis);
        result.Velocity = SqueezeAxis * wishDir.Dot(SqueezeAxis) * ScaleGroundSpeed(SqueezeSpeed) + (off * 8f).LimitLength(1.5f) + Vector3.Up * result.Velocity.Y;
        result.JumpConsumed = true;
        return true;
    }

    private void EndSqueeze()
    {
        if (!IsSqueezing) return;
        IsSqueezing = false;
        RestoreCollider();
        SqueezeEnded?.Invoke();
    }
}
