using System;
using Godot;

namespace ParkourMovement;

// Balancing on beams, rails and posts. Found from the geometry: any top narrower than BeamMaxWidth.
// The character is kept over the middle and leans; steering left or right pushes the lean. Walking, the lean grows until
// the player steers against it, slower the more agile they are. Standing still, rating 8 and above settles by itself.
public partial class ParkourMotor
{
    [ExportGroup("Balance")]
    [Export] public float BeamMaxWidth { get; set; } = 0.45f;

    [Export] public float LeanGrowth { get; set; } = 1f;        // how fast a lean grows at a walk, per second, at rating 8; under half that at 20, more at a run
    [Export] public float CounterPush { get; set; } = 3.6f;     // how hard steering against it pushes back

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
        // Where a beam meets a block the end of one can look like the side of the other: beside a beam there is nothing to stand on
        Vector3 beside = along.Cross(Vector3.Up) * (best * 0.5f + 0.15f);
        for (int side = -1; side <= 1; side += 2)
            if (Cast(center + beside * side + Vector3.Up * 0.14f, center + beside * side + Vector3.Down * 0.2f, out _, out _, out _)) return false;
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
        if (!post) push = Mathf.Sign(push) * Mathf.Max(Mathf.Abs(push) - 0.3f, 0f) / 0.7f; // walking a little off line isn't steering

        float c = Clumsiness, moving = Mathf.Min(Mathf.Abs(speed) / 0.5f, 1f), hurry = Mathf.Max(Mathf.Abs(speed) / 2f, 1f), skill = Mathf.Clamp((row.Rating - 8f) / 12f, 0f, 1f);
        float grows = Mathf.Lerp(Mathf.Lerp(-3f, LeanGrowth * (1f - 0.55f * skill) * hurry, moving), 1.35f, c);
        _leanTime += dt * (1f + Mathf.Abs(speed));
        float wobble = 0.6f * Mathf.Sin(_leanTime * 1.9f) + 0.4f * Mathf.Sin(_leanTime * 3.1f + 1f);
        _lean += (grows * _lean + (0.35f + c) * wobble + CounterPush * push) * dt;
        if (Mathf.Abs(_lean) >= 1f)
        {
            _tipDir = BeamSide * Mathf.Sign(_lean);
            _tipTimer = 0.25f;
            _balanceCooldown = 0.7f;
            _fallOnLanding = c > 0f;
            bool lost = c > 0f || push * _lean <= 0f; // otherwise they stepped off on purpose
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
