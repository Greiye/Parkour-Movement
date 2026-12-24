using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourMovement;

// A single point to hang from. normal points away from the wall.
public sealed record Handhold(Vector3 Point, Vector3 Normal);

// Ledge grabbing: hang, shimmy, climb up, jump to another ledge, jump off, drop.
//
// While on a ledge the motor moves the body (StepResult.TookOver). Directions come from wishDir,
// relative to the wall, so the player can look around freely.
public partial class ParkourMotor
{
    private enum LedgeState { None, Grabbing, Hanging, Jumping, Climbing, Lowering }

    [ExportGroup("Ledge")]
    [Export] public float HangReach { get; set; } = 1.9f;            // ledge height above the feet while hanging
    [Export] public float HangDistance { get; set; } = 0.4f;         // body axis to wall; keep above the capsule radius
    [Export] public float GrabWindow { get; set; } = 0.35f;          // how far below full reach a ledge can still be caught
    [Export] public float GrabMaxFallSpeed { get; set; } = 12f;
    [Export] public float ShimmySpeed { get; set; } = 0.9f;
    [Export] public float LedgeClimbBaseDuration { get; set; } = 1.1f;
    [Export] public float LedgeJumpBaseDuration { get; set; } = 0.45f;
    [Export] public StringName ClimbableGroup { get; set; } = "";    // if set, only colliders in this group can be grabbed

    public event Action LedgeGrabbed;
    public event Action LedgeJumped;
    public event Action LedgeLowered;
    public event Action LedgeClimbStarted;
    public event Action LedgeClimbEnded;
    public event Action LedgeReleased;      // dropped or jumped off

    public bool IsOnLedge => _ledge != LedgeState.None;
    public bool IsHanging => _ledge is LedgeState.Hanging or LedgeState.Grabbing;
    public bool IsLedgeJumping => _ledge == LedgeState.Jumping;
    public bool IsLowering => _ledge == LedgeState.Lowering;        // climbing down from the top to hang
    public bool IsLedgeClimbing => _ledge == LedgeState.Climbing;
    public Vector3 LedgePoint { get; private set; }     // point on the top edge in front of the body (the target, while jumping)
    public Vector3 LedgeNormal { get; private set; }    // points away from the wall
    public float ShimmyDirection { get; private set; }  // -1 left, 1 right, 0 still
    public float LedgeProgress { get; private set; }    // 0..1 through a grab, ledge jump or climb

    // Something to hang from that isn't a ledge, such as a knife stuck in a wall
    public Handhold HeldHandhold { get; private set; }
    private readonly List<Handhold> _handholds = new();

    // Holds anyone may hang from, such as an arrow in a wall. Taking one out of the list drops whoever hangs from it.
    public static readonly List<Handhold> SharedHandholds = new();
    private bool HoldIsGone => IsOnLedge && HeldHandhold != null && !_handholds.Contains(HeldHandhold) && !SharedHandholds.Contains(HeldHandhold);

    public Handhold AddHandhold(Vector3 point, Vector3 normal)
    {
        var hold = new Handhold(point, Flat(normal).Normalized());
        _handholds.Add(hold);
        return hold;
    }

    // Drops anyone hanging from it
    public void RemoveHandhold(Handhold hold)
    {
        _handholds.Remove(hold);
        if (HeldHandhold == hold) ReleaseLedge();
    }

    private bool TryGrabHandhold(Vector3 dir)
    {
        Vector3 hands = Body.GlobalPosition + Vector3.Up * HangReach;
        foreach (var hold in _handholds.Concat(SharedHandholds))
        {
            Vector3 to = hold.Point - hands;
            if (Flat(to).Length() > WallReach || to.Y > 0.15f || to.Y < -GrabWindow || dir.Dot(hold.Normal) > -0.5f) continue;
            Vector3 hang = HangPosition(hold.Point, hold.Normal);
            if (Fits(hang)) { CatchLedge(hold.Point, hold.Normal, hold); return true; }
        }
        return false;
    }

    private void CatchLedge(Vector3 edge, Vector3 normal, Handhold hold)
    {
        _dashTimer = _jumpLock = 0f;
        ResetAirCounters();
        MoveToLedge(LedgeState.Grabbing, edge, normal, 0.16f, hold);
        LedgeGrabbed?.Invoke();
    }

    private LedgeState _ledge;
    private float _ledgeDuration;
    private float _ledgeCooldown;
    private Vector3 _ledgeFrom;
    private Vector3 _ledgeTo;

    private Vector3 HangPosition(Vector3 edge, Vector3 normal) => edge + normal * HangDistance + Vector3.Down * HangReach;

    private bool TryGrabLedge(float dt, AgilityRow row, Vector3 velocity, Vector3 wishDir)
    {
        if (_ledgeCooldown > 0f) { _ledgeCooldown -= dt; return false; }
        if (!row.Has(Maneuver.LedgeGrab) || velocity.Y < -GrabMaxFallSpeed) return false;
        // On the way up too, as soon as the hands get there, unless the jump goes high enough to pull straight up onto the top
        if (velocity.Y > 1f && TryFindLedge(row, out _, RiseLeft(velocity))) return false;
        Vector3 dir = Flat(wishDir);
        if (dir.LengthSquared() < 0.01f) return false;
        dir = dir.Normalized();

        if (TryGrabHandhold(dir)) return true;

        // Look down onto ledge tops from above the hands, nearest first. Starting right overhead also
        // catches a ledge that juts out when jumping from underneath it.
        Vector3 feet = Body.GlobalPosition;
        float drop = Mathf.Max(-velocity.Y * dt, 0f);
        for (float d = 0f; d <= WallReach + 0.01f; d += 0.1f)
        {
            Vector3 from = feet + dir * d + Vector3.Up * (HangReach + 0.2f + drop);
            if (!HitPoint(from, Vector3.Down, GrabWindow + 0.2f + drop, out Vector3 top, out _)) continue;
            if (!HoldAt(top, -dir, out Vector3 edge, out Vector3 normal) || dir.Dot(normal) > -0.5f) continue;
            Vector3 hang = HangPosition(edge, normal);
            if (!Fits(hang) || Hit(hang + Vector3.Up * 0.1f, Vector3.Down, 0.3f, out _)) continue; // needs room to dangle

            CatchLedge(edge, normal, null);
            return true;
        }
        return false;
    }

    private void MoveToLedge(LedgeState state, Vector3 edge, Vector3 normal, float duration, Handhold hold)
    {
        HeldHandhold = hold;
        _ledge = state;
        _ledgeFrom = Body.GlobalPosition;
        _ledgeTo = HangPosition(edge, normal);
        _ledgeDuration = duration;
        LedgeProgress = 0f;
        ShimmyDirection = 0f;
        LedgePoint = edge;
        LedgeNormal = normal;
        Body.Velocity = Vector3.Zero;
    }

    private void StepLedge(float dt, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        result.Velocity = Vector3.Zero;
        result.JumpConsumed = true;
        result.TookOver = true;
        Body.Velocity = Vector3.Zero;

        if (_ledge != LedgeState.Hanging)
        {
            LedgeProgress = Mathf.Min(1f, LedgeProgress + dt / Mathf.Max(_ledgeDuration, 0.01f));
            Body.GlobalPosition = _ledge == LedgeState.Climbing ? ClimbPath(_ledgeFrom, _ledgeTo, LedgeProgress)
                : _ledge == LedgeState.Lowering ? ClimbPath(_ledgeTo, _ledgeFrom, 1f - LedgeProgress) : LedgePath();
            if (LedgeProgress < 1f) return;
            if (_ledge == LedgeState.Climbing)
            {
                _ledge = LedgeState.None;
                Body.Velocity = result.Velocity = ClimbExit();
                _wasOnFloor = true;
                ResetAirCounters();
                LedgeClimbEnded?.Invoke();
                if (_pressUp) { result.TookOver = false; StartHandstand(-LedgeNormal, ref result); }
                _pressUp = false;
            }
            else _ledge = LedgeState.Hanging;
            return;
        }

        Vector3 right = Vector3.Up.Cross(LedgeNormal).Normalized(); // the character's right when facing the wall
        Vector3 wish = Flat(wishDir);
        float side = wish.Dot(right), away = wish.Dot(LedgeNormal);
        ShimmyDirection = 0f;

        if (Input.IsActionJustPressed(SlideAction)) { ReleaseLedge(); Drop(-LedgeNormal); return; }
        if (Input.IsActionJustPressed(FlipAction) && AttemptRow().Has(Maneuver.Handstand) && TryClimbLedge()) { _pressUp = true; return; } // up onto the edge and into a handstand
        if (JumpPressed)
        {
            if (away > 0.5f)
            {
                ReleaseLedge();
                result.TookOver = false;
                if (IsFreerunning && row.Has(Maneuver.Backflip))
                {
                    if (Beyond(Maneuver.Backflip)) { FailFlip(FlipKind.Back, LedgeNormal * 2f, WallFlipUp, -LedgeNormal, ref result); return; }
                    _lastKickNormal = _lastRunNormal = LedgeNormal;
                    StartFlip(FlipKind.Back, LedgeNormal * WallFlipOut * row.MoveSpeed, WallFlipUp, -LedgeNormal, true, ref result);
                    FlipStarted?.Invoke(Flip);
                    return;
                }
                StartWallJump(LedgeNormal, LimitAngle(LedgeNormal, wish.Normalized()) * WallKickOut, WallKickUp, ref result);
            }
            else if (Mathf.Abs(side) > 0.6f) TryLedgeJump(row, right * Mathf.Sign(side), ref result);
            else if (!TryClimbLedge() && !TryLedgeJump(row, Vector3.Up, ref result) && HeldHandhold != null)
            {
                // Nothing in reach above: spring up off the handhold
                ReleaseLedge();
                result.TookOver = false;
                result.Velocity = Vector3.Up * WallKickUp;
            }
            return;
        }
        if (Mathf.Abs(side) > 0.5f && HeldHandhold == null) Shimmy(dt, right * Mathf.Sign(side), Mathf.Sign(side));
    }

    private void Shimmy(float dt, Vector3 dir, float sign)
    {
        float step = ShimmySpeed / (Row.ManeuverTime * CadenceScale) * (OneHanded ? 0.5f : 1f) * dt;
        // The leading hand needs ledge too, so check ahead of the body as well as under it
        if (!EdgeAt(LedgePoint + dir * (step + 0.22f), LedgeNormal, out _, out _)) return;
        if (!EdgeAt(LedgePoint + dir * step, LedgeNormal, out Vector3 edge, out Vector3 normal)) return;
        Vector3 hang = HangPosition(edge, normal);
        if (!Fits(hang)) return;
        LedgePoint = edge;
        LedgeNormal = normal;
        Body.GlobalPosition = hang;
        ShimmyDirection = sign;
    }

    [Export] public float DropDownMaxSpeed { get; set; } = 6f;      // faster than this, slide goes off the edge instead

    // Slide at an edge while pushing over it: turns round and climbs down to hang from it
    private bool TryDropDown(AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!Input.IsActionJustPressed(SlideAction) || Beyond(Maneuver.LedgeGrab) || wishDir.LengthSquared() < 0.01f || Flat(result.Velocity).Length() > DropDownMaxSpeed * row.MoveSpeed) return false;
        Vector3 dir = Flat(wishDir).Normalized(), feet = Body.GlobalPosition;
        for (float d = 0.1f; d < 0.95f; d += 0.1f)
        {
            if (Hit(feet + dir * d + Vector3.Up * 0.2f, Vector3.Down, HangReach + 0.5f, out _)) continue;
            if (!HoldAt(feet + dir * (d - 0.1f), dir, out Vector3 edge, out Vector3 normal) || !Fits(HangPosition(edge, normal))) return false;
            MoveToLedge(LedgeState.Lowering, edge, normal, ScaleDuration(LedgeClimbBaseDuration * 0.9f), null);
            result.Velocity = Vector3.Zero;
            result.JumpConsumed = result.TookOver = true;
            LedgeLowered?.Invoke();
            return true;
        }
        return false;
    }

    private bool _pressUp;

    private bool TryClimbLedge()
    {
        _pressUp = false;
        Vector3 stand = LedgePoint - LedgeNormal * 0.3f;
        if (!HitPoint(stand + Vector3.Up * 0.3f, Vector3.Down, 0.5f, out Vector3 floor, out _)) return false;
        // The overlap test can miss a wall that passes right through the body's centre, so look for one directly
        foreach (float height in new[] { 0.3f, 1f, 1.6f })
            if (Hit(LedgePoint + LedgeNormal * 0.1f + Vector3.Up * height, -LedgeNormal, 0.7f, out _)) return false;
        floor += Vector3.Up * 0.02f;
        if (!Fits(floor)) return false;
        if (_peeking) return Peeked(Maneuver.LedgeGrab, LedgePoint);
        _ledge = LedgeState.Climbing;
        HeldHandhold = null;
        _ledgeFrom = Body.GlobalPosition;
        _ledgeTo = floor;
        _ledgeDuration = ScaleDuration(LedgeClimbBaseDuration);
        LedgeProgress = 0f;
        LedgeClimbStarted?.Invoke();
        return true;
    }

    // Best other ledge in the wanted direction (up, or sideways along the wall).
    private bool TryLedgeJump(AgilityRow row, Vector3 dir, ref StepResult result)
    {
        if (!row.Has(Maneuver.LedgeJump)) return false;
        bool up = dir.Y > 0.5f;
        float reach = row.LedgeJumpReach;
        Vector3 right = Vector3.Up.Cross(LedgeNormal).Normalized();
        Vector3 bestEdge = default, bestNormal = default;
        Handhold bestHold = null;
        float best = float.MaxValue;

        for (float s = -reach; s <= reach + 0.01f; s += 0.2f)
        {
            if (up ? Mathf.Abs(s) > 0.65f : (right * s).Dot(dir) < 0.5f) continue;
            foreach (float depth in new[] { 0.06f, -0.12f, 0.3f }) // ledges flush with, in front of, and behind this one
            {
                Vector3 from = LedgePoint + right * s - LedgeNormal * depth + Vector3.Up * (reach + 0.1f);
                float bottom = LedgePoint.Y + (up ? 0.4f : -0.8f);
                // Stacked ledges: keep looking below each one found
                for (int i = 0; i < 6 && from.Y > bottom && HitPoint(from, Vector3.Down, from.Y - bottom, out Vector3 top, out _); i++)
                {
                    from = top + Vector3.Down * 0.02f;
                    Vector3 move = top - LedgePoint;
                    if (move.Length() > reach) continue;
                    float cost = move.Length() + 1.5f * (move - dir * move.Dot(dir)).Length();
                    if (cost >= best || !HoldAt(top, LedgeNormal, out Vector3 edge, out Vector3 normal)) continue;
                    if (!up && SameLedge(edge)) continue;
                    Vector3 hang = HangPosition(edge, normal);
                    if (!Fits(hang) || !ClearPath(Body.GlobalPosition, hang)) continue;
                    (best, bestEdge, bestNormal) = (cost, edge, normal);
                }
            }
        }
        foreach (var hold in _handholds.Concat(SharedHandholds))
        {
            Vector3 move = hold.Point - LedgePoint;
            float along = move.Dot(dir), cost = move.Length() + 1.5f * (move - dir * along).Length();
            if (hold == HeldHandhold || move.Length() > reach || along < 0.6f * move.Length() || cost >= best || hold.Normal.Dot(LedgeNormal) < 0.5f) continue;
            Vector3 hang = HangPosition(hold.Point, hold.Normal);
            if (!Fits(hang) || !ClearPath(Body.GlobalPosition, hang)) continue;
            (best, bestEdge, bestNormal, bestHold) = (cost, hold.Point, hold.Normal, hold);
        }
        if (best == float.MaxValue) return false;
        if (_peeking) return Peeked(Maneuver.LedgeJump, bestEdge);
        Vector3 leap = bestEdge - LedgePoint;
        if (FarBeyond(Maneuver.LedgeJump))
        {
            // Lunges for it and misses
            Vector3 wall = LedgeNormal;
            ReleaseLedge();
            Fail(Maneuver.LedgeJump, true, leap.Normalized() * 2.5f + wall, Vector3.Up.Cross(wall) * 1.5f, ref result);
            return true;
        }
        if (Beyond(Maneuver.LedgeJump) && LimitedGrip) Grip *= 0.5f; // only just makes it
        _magicLeap = leap.Length() > RealLedgeJump;
        MoveToLedge(LedgeState.Jumping, bestEdge, bestNormal, ScaleDuration(LedgeJumpBaseDuration), bestHold);
        LedgeJumped?.Invoke();
        if (_magicLeap) Burst(leap);
        return true;
    }

    // Reachable by shimmying, so not worth a jump.
    private bool SameLedge(Vector3 edge)
    {
        Vector3 move = edge - LedgePoint;
        if (Mathf.Abs(move.Y) > 0.05f) return false;
        int steps = Mathf.CeilToInt(move.Length() / 0.2f);
        for (int i = 1; i < steps; i++)
            if (!EdgeAt(LedgePoint + move * i / steps, LedgeNormal, out _, out _)) return false;
        return true;
    }

    private bool ClearPath(Vector3 from, Vector3 to)
    {
        Vector3 chest = Vector3.Up * 1f, move = to - from;
        return !Hit(from + chest, move.Normalized(), move.Length(), out _);
    }

    // Letting go falls straight down, facing the wall. Steering waits for the ground or the next move.
    public bool IsDropping { get; private set; }
    private Vector3 _dropFacing;

    private void Drop(Vector3 facing)
    {
        IsDropping = true;
        _dropFacing = Flat(facing).Normalized();
    }

    private void KeepDropping(bool onFloor, ref StepResult result)
    {
        if (!IsDropping) return;
        if (onFloor || IsFlipping || IsWallJumping || IsWallRunning || IsDashing || IsFallen) { IsDropping = false; return; }
        result.Velocity = new Vector3(0f, result.Velocity.Y, 0f);
        AirFacing = _dropFacing;
    }

    private void ReleaseLedge()
    {
        if (_ledge == LedgeState.None) return;
        _ledge = LedgeState.None;
        HeldHandhold = null;
        ShimmyDirection = 0f;
        _ledgeCooldown = 0.35f; // don't catch the same ledge again at once
        _wasOnFloor = false;
        LedgeReleased?.Invoke();
    }

    private Vector3 LedgePath()
    {
        float t = LedgeProgress;
        float ease = t * t * (3f - 2f * t);
        Vector3 p = _ledgeFrom.Lerp(_ledgeTo, ease);
        return _ledge == LedgeState.Jumping ? p + LedgeNormal * 0.12f * Mathf.Sin(t * Mathf.Pi) : p;
    }

    // Rise first, then move over the ledge. tools/retarget.py takes the same path out of climb clips.
    private static Vector3 ClimbPath(Vector3 from, Vector3 to, float t)
    {
        float rise = Mathf.Clamp(t / 0.6f, 0f, 1f);
        float over = Mathf.Clamp((t - 0.4f) / 0.6f, 0f, 1f);
        rise = rise * rise * (3f - 2f * rise);
        over = over * over * (3f - 2f * over);
        return new Vector3(Mathf.Lerp(from.X, to.X, over), Mathf.Lerp(from.Y, to.Y, rise), Mathf.Lerp(from.Z, to.Z, over));
    }

    // An edge with room for both hands, shifted along the ledge if the point is too near its end.
    private bool HoldAt(Vector3 near, Vector3 outward, out Vector3 edge, out Vector3 normal)
    {
        if (!EdgeAt(near, outward, out Vector3 first, out normal)) { edge = default; return false; }
        Vector3 right = Vector3.Up.Cross(normal).Normalized();
        foreach (float shift in new[] { 0f, 0.12f, -0.12f, 0.24f, -0.24f })
        {
            Vector3 point = first + right * shift;
            if (EdgeAt(point, normal, out edge, out _) && EdgeAt(point + right * 0.22f, normal, out _, out _)
                && EdgeAt(point - right * 0.22f, normal, out _, out _)) return true;
        }
        edge = default;
        return false;
    }

    // Finds the exact top edge near a point: the wall face just below it, then the flat top just behind that face.
    private bool EdgeAt(Vector3 near, Vector3 outward, out Vector3 edge, out Vector3 normal)
    {
        edge = normal = default;
        Vector3 n = Flat(outward).Normalized();
        if (!HitPoint(near + n * 0.6f + Vector3.Down * 0.05f, -n, 1.1f, out Vector3 face, out Vector3 faceNormal)) return false;
        if (Mathf.Abs(faceNormal.Y) > 0.3f || faceNormal.Dot(n) < 0.5f) return false;
        normal = Flat(faceNormal).Normalized();
        if (!HitPoint(face - normal * 0.06f + Vector3.Up * 0.2f, Vector3.Down, 0.35f, out Vector3 top, out Vector3 topNormal)) return false;
        if (topNormal.Y < 0.8f) return false;
        edge = new Vector3(face.X, top.Y, face.Z);
        return true;
    }

    // Ray that respects ClimbableGroup.
    private bool HitPoint(Vector3 from, Vector3 dir, float length, out Vector3 point, out Vector3 normal)
    {
        if (!Cast(from, from + dir * length, out point, out normal, out GodotObject collider)) return false;
        return ClimbableGroup.IsEmpty || (collider is Node node && node.IsInGroup(ClimbableGroup));
    }

    private PhysicsRayQueryParameters3D _ray;
    private PhysicsShapeQueryParameters3D _fit;
    private CapsuleShape3D _fitShape;

    // Query objects are reused, since several casts can run every frame.
    private bool Cast(Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal, out GodotObject collider)
    {
        _ray ??= new PhysicsRayQueryParameters3D { Exclude = new Godot.Collections.Array<Rid> { Body.GetRid() } };
        (_ray.From, _ray.To, _ray.CollisionMask) = (from, to, WorldMask);
        using var hit = Body.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        point = normal = default;
        collider = null;
        if (hit.Count == 0) return false;
        point = hit["position"].AsVector3();
        normal = hit["normal"].AsVector3();
        collider = hit["collider"].AsGodotObject();
        return true;
    }

    // Room for the body with its feet at this position, standing unless a height is given.
    private bool Fits(Vector3 feet, float lowered = 0f)
    {
        var capsule = (_standingShape ?? Collider?.Shape) as CapsuleShape3D;
        Vector3 center = _standingShape != null ? _standingShapePosition : Collider?.Position ?? Vector3.Up * 0.9f;
        if (lowered > 0f) center = Vector3.Up * lowered * 0.5f;
        // Slightly slimmer and raised, so walls and floor the body is touching don't count
        float height = (lowered > 0f ? lowered : capsule?.Height ?? 1.8f) - 0.1f;
        _fitShape ??= new CapsuleShape3D();
        _fit ??= new PhysicsShapeQueryParameters3D { Shape = _fitShape, Exclude = new Godot.Collections.Array<Rid> { Body.GetRid() } };
        _fitShape.Radius = Mathf.Min((capsule?.Radius ?? 0.35f) - 0.03f, height * 0.5f);
        _fitShape.Height = height;
        _fit.Transform = new Transform3D(Body.GlobalBasis, feet + Body.GlobalBasis * (center + Vector3.Up * 0.05f));
        _fit.CollisionMask = WorldMask;
        var overlaps = Body.GetWorld3D().DirectSpaceState.IntersectShape(_fit, 1);
        bool free = overlaps.Count == 0;
        Free(overlaps);
        return free;
    }

    // Query results are released at once rather than left to the garbage collector
    private static void Free(Godot.Collections.Array<Godot.Collections.Dictionary> hits)
    {
        foreach (var hit in hits) hit.Dispose();
        ((Godot.Collections.Array)hits).Dispose();
    }
}
