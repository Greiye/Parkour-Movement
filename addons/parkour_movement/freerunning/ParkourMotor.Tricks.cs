using Godot;

namespace ParkourMovement;

// What can be added to a flip or linked into one: held straight, twisted, sprung off a vault box, or thrown from one bar to the next.
public partial class ParkourMotor
{
    [ExportGroup("Gymnastics")]
    [Export] public bool FlipShapes { get; set; } = true;           // holding the button straightens a flip; sideways adds a twist
    public bool FlipHeld { get; set; }                              // set by a host that has the flip on a button of its own
    public bool TuckHeld { get; set; }                              // likewise: a side aerial balled up, or straightened if it already is
    [Export] public float LayoutHold { get; set; } = 0.14f;         // seconds held before it counts
    [Export] public bool VaultSprings { get; set; } = true;         // handsprings over low obstacles, and flips pushed off a kong vault
    [Export] public float KongSpringUp { get; set; } = 3.6f;
    [Export] public bool ReleaseMoves { get; set; } = true;
    [Export] public float ReleaseReach { get; set; } = 4.2f;        // metres between the bars
    [Export] public float ReleaseTime { get; set; } = 0.85f;        // in the air between them

    public bool IsLayout { get; private set; }                      // the flip in the air is held out straight
    // Turned about the body's own length, in radians; a whole turn by the landing
    public float FlipTwist => _twistWay == 0f || !IsFlipping ? 0f : _twistWay * Mathf.Tau * Mathf.SmoothStep(_twistFrom, 0.9f, FlipProgress);
    public bool IsReleaseMove => IsFlipping && _nextBar != null;
    // How far a handspring over an obstacle has turned, in radians
    public float VaultTurn
    {
        get
        {
            float t = VaultProgress, on = (_vaultFront + _vaultBack) * 0.5f;
            return t < on ? Mathf.Pi * Mathf.Pow(t / on, 1.2f) : Mathf.Pi * (1f + Mathf.Clamp((t - on) / (0.96f - on), 0f, 1f));
        }
    }

    private float _twistWay, _twistFrom;
    private PhysicsBody3D _nextBar;
    private Vector3 _nextPoint, _nextAxis;

    private void ShapeFlip(AgilityRow row, Vector3 wishDir)
    {
        bool held = FlipHeld || Input.IsActionPressed(FlipAction) || IsFreerunning && Input.IsActionPressed(JumpAction);
        if (!FlipShapes || Flip is not (FlipKind.Back or FlipKind.Front or FlipKind.Flyaway)) return;
        IsLayout = held && _flipTime > LayoutHold && Row.Has(Maneuver.Layout) && Allows(Maneuver.Layout) && (IsLayout || FlipProgress < 0.5f) && FlipProgress < 0.72f; // the legs come in again to land on
        float side = wishDir.Dot(FlipFacing.Cross(Vector3.Up));
        if (_twistWay != 0f || !held || Mathf.Abs(side) < 0.5f || _flipTime < 0.08f || FlipProgress > 0.45f || !Row.Has(Maneuver.Twist) || !Allows(Maneuver.Twist)) return;
        (_twistWay, _twistFrom) = (-Mathf.Sign(side), FlipProgress);
    }

    // Flip pressed while the hands are on the box: they push, and the dive carries on into a flip
    private bool KongSpring(ref StepResult result)
    {
        if (Vault != VaultKind.Kong || !VaultSprings || !Row.Has(Maneuver.KongSpring) || !Allows(Maneuver.KongSpring)) return false;
        if (Input.IsActionJustPressed(FlipAction) || IsFreerunning && Input.IsActionJustPressed(JumpAction)) _vaultSpring = true;
        if (!_vaultSpring || VaultProgress < (_vaultFront + _vaultBack) * 0.5f || Hit(Body.GlobalPosition + Vector3.Up, Vector3.Up, 2f, out _)) return false;
        float drop = Mathf.Max(Body.GlobalPosition.Y - _vaultEnd.Y, 0f);
        Vector3 dir = VaultDirection;
        EndVault();
        ResetAirCounters();
        result.TookOver = false;
        StartFlip(FlipKind.KongSpring, dir * Mathf.Min(_vaultSpeed, GymnasticSpeed * Row.MoveSpeed), KongSpringUp, dir, false, ref result);
        _flipAirTime = (KongSpringUp + Mathf.Sqrt(KongSpringUp * KongSpringUp + 2f * Gravity * drop)) / Gravity;
        FlipStarted?.Invoke(Flip);
        return true;
    }
    private bool _vaultSpring;

    // Another bar the way the swing is going, near enough to fly to
    private bool FindNextBar(Vector3 way, out PhysicsBody3D bar, out Vector3 point, out Vector3 axis)
    {
        (bar, point, axis) = (null, default, default);
        var shape = new CylinderShape3D { Radius = 0.45f, Height = 2f };
        var query = new PhysicsShapeQueryParameters3D { Shape = shape, CollisionMask = WorldMask, Exclude = [Body.GetRid()] };
        if (IsInstanceValid(_bar)) query.Exclude = [Body.GetRid(), _bar.GetRid()];
        for (float d = 1.2f; d <= ReleaseReach && bar == null; d += 0.5f)
        {
            Vector3 at = BarPoint + way * d;
            query.Transform = new Transform3D(Basis.Identity, at);
            var hits = Body.GetWorld3D().DirectSpaceState.IntersectShape(query, 8);
            foreach (var hit in hits)
            {
                if (hit["collider"].AsGodotObject() is not PhysicsBody3D body || body.ShapeOwnerGetOwner(body.ShapeFindOwner(hit["shape"].AsInt32())) is not CollisionShape3D node) continue;
                if (!Thin(node, out Vector3 dir, out float half, out _) || Mathf.Abs(dir.Dot(BarAxis)) < 0.9f) continue;
                float along = (BarPoint - node.GlobalPosition).Dot(dir);
                if (Mathf.Abs(along) > half) continue;
                (bar, point, axis) = (body, node.GlobalPosition + dir * along, dir);
                break;
            }
            Free(hits);
        }
        return bar != null && Fits(point + Vector3.Down * HangReach);
    }

    // Lets go, flips once and meets the next bar with the hands
    private bool StartRelease(Vector3 wishDir, ref StepResult result)
    {
        Vector3 facing = SwingForward, way = facing * (_swingSpeed >= 0f ? 1f : -1f);
        if (!ReleaseMoves || wishDir.Dot(way) < -0.3f || !Row.Has(Maneuver.ReleaseMove) || !Allows(Maneuver.ReleaseMove) || !FindNextBar(way, out var bar, out Vector3 point, out Vector3 axis)) return false;
        bool back = _swingSpeed >= 0f;
        Vector3 fly = point + Vector3.Down * HangReach - Body.GlobalPosition;
        ReleaseBar();
        float up = fly.Y / ReleaseTime + 0.5f * Gravity * ReleaseTime;
        StartFlip(back ? FlipKind.Flyaway : FlipKind.Front, Flat(fly) / ReleaseTime, up, facing, false, ref result);
        FlipChain = 0;
        _flipAirTime = ReleaseTime;
        (_nextBar, _nextPoint, _nextAxis) = (bar, point, axis);
        FlipStarted?.Invoke(Flip);
        return true;
    }

    private bool CatchNextBar(ref StepResult result)
    {
        if (_nextBar == null || _flipTime < _flipAirTime - 0.06f) return false;
        var bar = _nextBar;
        EndFlip();
        if (!IsInstanceValid(bar) || Body.GlobalPosition.DistanceTo(_nextPoint + Vector3.Down * HangReach) > 0.9f) return false;
        SwingForward = FlipFacing;
        Vector3 offset = Body.GlobalPosition + Vector3.Up * HalfBody - _nextPoint;
        GripBar(bar, _nextPoint, _nextAxis, offset, result.Velocity);
        result.Velocity = Vector3.Zero;
        result.TookOver = true;
        return true;
    }
}
