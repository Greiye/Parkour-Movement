using System;
using Godot;

namespace ParkourMovement;

// What the jump button would do right now. It runs the moves' own start checks up to the point where they would begin, so the
// answer is always what a press really does.
public partial class ParkourMotor
{
    public readonly record struct NextMove(Maneuver Move, Vector3 Point, bool Sure);   // Sure: within the character's agility

    private bool _peeking;
    private NextMove _peeked;

    // The wish direction from the last Step, for hosts that poll Peek()
    public Vector3 WishDirection => _wish;

    private bool Peeked(Maneuver move, Vector3 point) { _peeked = new NextMove(move, point, !Beyond(move)); return true; }

    // Null when a press would be a plain jump, or nothing. Call it from physics; a few times a second is enough.
    public NextMove? Peek()
    {
        if ((InMove && !IsOnLedge && !IsPrecisionLanding) || IsDashing || IsFreerunning) return null;
        _peeking = true;
        try { return FindNext() ? _peeked : null; }
        finally { _peeking = false; }
    }

    private bool FindNext()
    {
        var row = AttemptRow();
        var result = new StepResult { Velocity = Body.Velocity };
        Vector3 wish = _wish;
        if (IsOnLedge)
        {
            if (!IsHanging) return false;
            Vector3 right = Vector3.Up.Cross(LedgeNormal).Normalized();
            float side = Flat(wish).Dot(right);
            if (Flat(wish).Dot(LedgeNormal) > 0.5f) return false;
            return Mathf.Abs(side) > 0.6f ? TryLedgeJump(row, right * Mathf.Sign(side), ref result) : TryClimbLedge() || TryLedgeJump(row, Vector3.Up, ref result);
        }
        if (!Body.IsOnFloor())
            return !IsWallRunning && !IsWallClimbing && row.Has(Maneuver.WallKick) && _contactTimer > 0f && _wallKicksUsed < row.WallKicks && _contactNormal.Dot(_lastKickNormal) < 0.7f
                && Peeked(Maneuver.WallKick, Body.GlobalPosition + Vector3.Up * 0.9f - _contactNormal * 0.35f);
        return TryStartCornerSwing(row, wish, ref result) || TryStartVault(0f, row, wish, ref result) || TryStartPrecision(row, wish, ref result) || TryStartTicTac(row, wish, ref result)
            || TryStartCatLeap(row, wish, ref result) || LedgeAhead(row) || TryStartWallClimb(true, row, wish, ref result); // steps up a wall end on a ledge in reach
    }

    // A top, too high to simply jump onto, that a jump straight ahead brings within reach of a mantle or the hands
    private bool LedgeAhead(AgilityRow row)
    {
        bool mantle = row.Has(Maneuver.Mantle), grab = row.Has(Maneuver.LedgeGrab);
        if (!mantle && !grab) return false;
        Vector3 feet = Body.GlobalPosition, dir = Flat(-Body.GlobalBasis.Z).Normalized(), from = feet + Vector3.Up * 0.5f;
        if (!Cast(from, from + dir * 1.1f, out Vector3 wall, out Vector3 normal, out _) || Mathf.Abs(normal.Y) > 0.3f || dir.Dot(normal) > -0.6f) return false;
        const float jump = 1.15f; // how much a plain jump lifts them, with a little to spare
        float most = jump + Mathf.Max(mantle ? row.MantleMaxHeight : 0f, grab ? HangReach : 0f);
        Vector3 over = wall + dir * 0.15f;
        if (!Cast(over with { Y = feet.Y + most }, over with { Y = feet.Y + 1.2f }, out Vector3 top, out Vector3 up, out _) || up.Y < 0.7f) return false;
        if (Hit(top + Vector3.Up * 0.05f, Vector3.Up, 1.2f, out _) || Hit(feet + Vector3.Up * 1.7f, Vector3.Up, 0.6f, out _)) return false;
        return Peeked(mantle && top.Y - feet.Y <= jump + row.MantleMaxHeight && !Beyond(Maneuver.Mantle) || !grab ? Maneuver.Mantle : Maneuver.LedgeGrab, top with { X = wall.X, Z = wall.Z });
    }
}
