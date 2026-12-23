using System;
using Godot;

namespace ParkourMovement;

// Balancing on beams, rails and posts. Found from the geometry: any top narrower than BeamMaxWidth.
// The character is kept over the middle and leans; steering left or right pushes the lean. At rating 8 and
// above it rights itself, so holding sideways just steps off. Below that it topples unless the player counters it.
public partial class ParkourMotor
{
    [ExportGroup("Balance")]
    [Export] public float BeamMaxWidth { get; set; } = 0.45f;

    public event Action BalanceStarted;
    public event Action BalanceEnded;
    public event Action BalanceLost;

    public bool IsBalancing { get; private set; }
    public Vector3 BeamDirection { get; private set; }  // along the beam; zero on a post
    public float Lean => _lean;                         // -1..1; it falls at either end. Positive is toward BeamSide
    public Vector3 BeamSide { get; private set; }

    private float _lean, _leanTime, _balanceCooldown, _tipTimer;
    private Vector3 _tipDir;

    // Finds the side faces of whatever is underfoot by looking inward just below the top.
    private bool FindBeam(out Vector3 along, out Vector3 center)
    {
        along = center = default;
        Vector3 foot = Body.GlobalPosition + Vector3.Down * 0.04f;
        float best = BeamMaxWidth;
        int narrow = 0;
        for (int i = 0; i < 4; i++)
        {
            Vector3 axis = Vector3.Right.Rotated(Vector3.Up, i * Mathf.Pi / 4f);
            if (!Cast(foot + axis * 0.7f, foot, out Vector3 a, out Vector3 normal, out _) || !Cast(foot - axis * 0.7f, foot, out Vector3 b, out _, out _)) continue;
            if (a.DistanceTo(b) > BeamMaxWidth * 1.42f) continue;
            narrow++;
            float width = Mathf.Abs((a - b).Dot(normal));
            if (width > best + 0.001f) continue;
            best = width;
            along = Vector3.Up.Cross(Flat(normal)).Normalized();
            center = (a + b) * 0.5f;
        }
        if (along == Vector3.Zero) return false;
        if (narrow == 4 || (Cast(foot + along * 0.7f, foot, out _, out _, out _) && Cast(foot - along * 0.7f, foot, out _, out _, out _))) along = Vector3.Zero; // a post
        return true;
    }

    // Returns true while balance controls the velocity.
    private bool StepBalance(float dt, bool onFloor, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (_balanceCooldown > 0f) _balanceCooldown -= dt;
        if (_tipTimer > 0f)
        {
            _tipTimer -= dt;
            result.Velocity = _tipDir * 1.8f + Vector3.Up * result.Velocity.Y;
            result.JumpConsumed = true;
            return true;
        }
        if (!onFloor || !Allows(MoveSet.Parkour) || _balanceCooldown > 0f || !FindBeam(out Vector3 along, out Vector3 center)) { EndBalance(); return false; }

        if (!IsBalancing)
        {
            IsBalancing = true;
            _lean = 0f;
            _leanTime = Rng.Randf() * 10f;
            BalanceStarted?.Invoke();
        }
        bool post = along == Vector3.Zero;
        if (along.Dot(BeamDirection) < 0f) along = -along; // keep the same sense from frame to frame, or the lean would switch sides
        BeamDirection = along;
        if (!post) BeamSide = along.Cross(Vector3.Up);
        else if (wishDir.LengthSquared() > 0.01f) BeamSide = Flat(wishDir).Normalized();
        else if (BeamSide == Vector3.Zero) BeamSide = Flat(Body.GlobalBasis.X).Normalized();

        float limit = ScaleBalance(row), speed = post ? 0f : Mathf.Clamp(result.Velocity.Dot(along), -limit, limit);
        float push = wishDir.Dot(BeamSide);
        if (!post && Mathf.Abs(push) < 0.6f) push *= Clumsiness;    // walking a little off line is forgiven once steady

        float c = Clumsiness;
        _leanTime += dt * (1f + Mathf.Abs(speed));
        float wobble = 0.6f * Mathf.Sin(_leanTime * 1.9f) + 0.4f * Mathf.Sin(_leanTime * 3.1f + 1f);
        _lean += (Mathf.Lerp(-3f, 1.35f, c) * _lean + (0.35f + c) * wobble + 4f * push) * dt;
        if (Mathf.Abs(_lean) >= 1f)
        {
            _tipDir = BeamSide * Mathf.Sign(_lean);
            _tipTimer = 0.25f;
            _balanceCooldown = 0.7f;
            _fallOnLanding = c > 0f;
            bool lost = c > 0f;
            EndBalance();
            if (lost) { LoseMomentum(1f); BalanceLost?.Invoke(); }
            return true;
        }

        Vector3 pull = Flat(center - Body.GlobalPosition);
        if (!post) pull -= along * pull.Dot(along);
        result.Velocity = along * speed + pull * 6f + Vector3.Up * result.Velocity.Y;
        return true; // jumping is left to the host
    }

    private static float ScaleBalance(AgilityRow row) => row.BalanceSpeed;

    private void EndBalance()
    {
        if (!IsBalancing) return;
        IsBalancing = false;
        _lean = 0f;
        BalanceEnded?.Invoke();
    }
}
