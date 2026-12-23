using System;
using Godot;

namespace ParkourMovement;

// Cat leap: a running jump across a gap too wide to land on the far top catches its edge with the hands.
// Tic-tac: jumping while running at a wall at a slant takes one step on it and springs off, higher than a plain jump.
public partial class ParkourMotor
{
    [ExportGroup("Leaps")]
    [Export] public float CatLeapUp { get; set; } = 4.6f;
    [Export] public float LeapMinSpeed { get; set; } = 3.5f;
    [Export] public float TicTacUp { get; set; } = 4.9f;
    [Export] public float TicTacOut { get; set; } = 3.4f;

    public event Action CatLeaped;
    public event Action TicTacked;      // the foot pushes off the wall

    public bool IsCatLeaping { get; private set; }
    public bool IsTicTac { get; private set; }              // stepping onto the wall
    public Vector3 TicTacPoint { get; private set; }        // where the foot goes

    private Vector3 _leapEdge, _leapNormal, _ticNormal, _ticDir;
    private float _leapTime, _leapAir, _ticTime, _ticSpeed;
    private bool _leapTurns;

    private bool TryStartCatLeap(AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!row.Has(Maneuver.CatLeap) || !JumpPressed) return false;
        Vector3 flat = Flat(result.Velocity);
        float speed = flat.Length();
        if (speed < LeapMinSpeed || wishDir.Dot(flat) <= 0f) return false;
        foreach (float degrees in new[] { 0f, 8f, -8f })
        {
            Vector3 dir = flat.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(degrees));
            if (!FindCatch(dir, speed * 1.1f, CatLeapUp, true, out Vector3 edge, out Vector3 normal, out float air)) continue;
            if (_peeking) return Peeked(Maneuver.CatLeap, edge);
            Leap(edge, normal, air, CatLeapUp, false, ref result);
            CatLeaped?.Invoke();
            return true;
        }
        return false;
    }

    private void Leap(Vector3 edge, Vector3 normal, float air, float up, bool turns, ref StepResult result)
    {
        (_leapEdge, _leapNormal, _leapAir, _leapTurns) = (edge, normal, air, turns);
        _leapTime = 0f;
        IsCatLeaping = true;
        _dashTimer = _jumpLock = 0f;
        result.Velocity = Flat(HangPosition(edge, normal) - Body.GlobalPosition) / air + Vector3.Up * up;
        result.JumpConsumed = true;
    }

    // The nearest edge along dir that a jump with this much rise brings the hands to on the way down.
    // gap: only across a drop, and only if the top itself is out of reach.
    private bool FindCatch(Vector3 dir, float fastest, float up, bool gap, out Vector3 edge, out Vector3 normal, out float air)
    {
        (edge, normal, air) = (default, default, 0f);
        Vector3 feet = Body.GlobalPosition;
        float high = HangReach + up * up / (2f * Gravity);
        bool dropped = false;
        for (float s = 0.6f; s < fastest * 1.3f; s += 0.2f)
        {
            if (!HitPoint(feet + dir * s + Vector3.Up * high, Vector3.Down, high + 1f, out Vector3 top, out _)) { dropped = true; continue; }
            float h = top.Y - feet.Y;
            if (gap && !dropped) { if (h < 0.3f) continue; return false; }
            if (h < (gap ? -0.6f : 1.5f) || !HoldAt(top, -dir, out edge, out normal) || dir.Dot(normal) > -0.6f) continue;
            Vector3 hang = HangPosition(edge, normal);
            float drop = up * up - 2f * Gravity * (hang.Y - feet.Y), dist = Flat(hang - feet).Length();
            if (drop < 0f) continue;
            air = (up + Mathf.Sqrt(drop)) / Gravity;
            if (dist / air > fastest) return false;
            float over = up * up - 2f * Gravity * h;
            if (gap && over > 0f && (dist + HangDistance + 0.3f) * Gravity / (up + Mathf.Sqrt(over)) < fastest * 0.95f) return false; // lands on top
            if (dist / air < 1.2f || !Fits(hang) || Hit(feet + Vector3.Up * 1.5f, Flat(hang - feet).Normalized(), dist - 0.4f, out _)) continue;
            return true;
        }
        return false;
    }

    // Returns true while the leap controls the velocity.
    private bool StepCatLeap(float dt, bool onFloor, ref StepResult result)
    {
        _leapTime += dt;
        if ((onFloor && _leapTime > 0.1f) || _leapTime > _leapAir + 0.25f || Input.IsActionJustPressed(DashAction)) { IsCatLeaping = false; return false; }
        Vector3 to = HangPosition(_leapEdge, _leapNormal) - Body.GlobalPosition;
        float left = _leapAir - _leapTime;
        if (left <= dt * 1.5f)
        {
            IsCatLeaping = false;
            var move = _leapTurns ? Maneuver.TicTac : Maneuver.CatLeap;
            if (FarBeyond(move))
            {
                Fail(move, true, _leapNormal * 1.5f, Vector3.Up.Cross(_leapNormal) * 2f, ref result); // hits the wall and misses the hold
                return true;
            }
            if (Beyond(move) && LimitedGrip) Grip *= 0.5f;
            CatchLedge(_leapEdge, _leapNormal, null);
            result.Velocity = Vector3.Zero;
            result.JumpConsumed = result.TookOver = true;
            return true;
        }
        Vector3 v = (Flat(to) / left).LimitLength(12f);
        result.Velocity = new Vector3(v.X, result.Velocity.Y, v.Z);
        result.JumpConsumed = true;
        if (_leapTurns && TurnBodyOnWallKick) TurnBody(v, 14f, dt);
        return true;
    }

    private void TurnBody(Vector3 toward, float rate, float dt)
    {
        Vector3 rot = Body.GlobalRotation;
        rot.Y = Mathf.LerpAngle(rot.Y, Mathf.Atan2(-toward.X, -toward.Z), 1f - Mathf.Exp(-rate * dt));
        Body.GlobalRotation = rot;
    }

    private bool TryStartTicTac(AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!row.Has(Maneuver.TicTac) || !JumpPressed) return false;
        Vector3 flat = Flat(result.Velocity);
        float speed = flat.Length();
        if (speed < LeapMinSpeed || wishDir.Dot(flat) <= 0f) return false;
        Vector3 dir = flat.Normalized(), feet = Body.GlobalPosition;
        float reach = 0.55f + speed * 0.14f;
        if (!Hit(feet + Vector3.Up * 1.5f, dir, reach, out Vector3 normal) || !Cast(feet + Vector3.Up * 0.8f, feet + Vector3.Up * 0.8f + dir * reach, out Vector3 point, out _, out _)) return false;
        normal = Flat(normal).Normalized();
        if (dir.Dot(normal) is > -0.35f or < -0.8f) return false; // along it is a wall-run, straight at it a wall climb
        if (_peeking) return Peeked(Maneuver.TicTac, point);
        IsTicTac = true;
        _ticTime = 0f;
        (_ticNormal, _ticDir, _ticSpeed) = (normal, dir, speed);
        TicTacPoint = point + normal * 0.05f;
        _dashTimer = 0f;
        result.Velocity = dir * speed + Vector3.Up * 3.6f;
        result.JumpConsumed = true;
        return true;
    }

    private bool StepTicTac(float dt, ref StepResult result)
    {
        _ticTime += dt;
        result.JumpConsumed = true;
        if (_ticTime < 0.3f && !(_ticTime > 0.05f && Body.IsOnWall()))
        {
            result.Velocity = _ticDir * _ticSpeed + Vector3.Up * result.Velocity.Y;
            return true;
        }
        IsTicTac = false;
        if (!Hit(Body.GlobalPosition + Vector3.Up * ChestHeight, -_ticNormal, 1f, out _)) return false; // ran past its end
        Vector3 along = _ticDir - _ticNormal * _ticDir.Dot(_ticNormal), way = along * _ticSpeed * 0.8f + _ticNormal * TicTacOut;
        TicTacked?.Invoke();
        if (Beyond(Maneuver.TicTac))
        {
            StartWallJump(_ticNormal, way, TicTacUp * 0.6f, ref result);
            Fail(Maneuver.TicTac, FarBeyond(Maneuver.TicTac), result.Velocity, Vector3.Up.Cross(_ticNormal) * 2f, ref result);
            return true;
        }
        StartWallJump(_ticNormal, way, TicTacUp, ref result);
        // Aim for a ledge if there is one that way
        foreach (float degrees in new[] { 0f, 12f, -12f, 25f, -25f })
            if (FindCatch(way.Normalized().Rotated(Vector3.Up, Mathf.DegToRad(degrees)), way.Length() * 1.15f, TicTacUp, false, out Vector3 edge, out Vector3 normal, out float air))
            {
                Leap(edge, normal, air, TicTacUp, true, ref result);
                break;
            }
        return true;
    }
}
