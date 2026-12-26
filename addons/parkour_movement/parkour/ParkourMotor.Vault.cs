using System;
using Godot;

namespace ParkourMovement;

// Vaulting: jump while running at a low, thin obstacle carries the body over it without losing speed.
// With AutoVault on, the Default mode does it without the jump.
// Picked to suit the approach: a foot on top when slow, both hands and a dive when fast at something big, sideways when
// coming in at an angle. Free-running turns them into a front flip, or a spin at an angle.
public enum VaultKind { Speed, Step, Kong, Lazy, Flip, Spin, Handspring }

public partial class ParkourMotor
{
    [ExportGroup("Vault")]
    [Export] public float VaultMinSpeed { get; set; } = 1.5f;
    [Export] public float VaultMinHeight { get; set; } = 0.4f;
    [Export] public float VaultMaxDepth { get; set; } = 1.2f;       // thicker obstacles are jumped or mantled instead
    [Export] public float VaultBaseDuration { get; set; } = 0.6f;   // shortest, before agility

    [Export] public bool AutoVault { get; set; }              // off: a vault always takes a press
    [Export] public int AutoVaultRating { get; set; } = 1;          // from this agility, and once vaulting is unlocked, running at an obstacle is enough
    [Export] public float AutoVaultSpeed { get; set; } = 3.5f;

    public event Action VaultStarted;
    public event Action VaultEnded;

    public bool IsVaulting { get; private set; }
    public VaultKind Vault { get; private set; }
    public bool IsVaultFlip => Vault == VaultKind.Flip;
    public float VaultSide { get; private set; } = 1f;              // the hand that goes down: 1 right, -1 left
    [Export] public float KongSpeed { get; set; } = 6f;
    public float VaultDuration => _vaultDuration;
    public float VaultProgress => Mathf.Clamp(_vaultTime / _vaultDuration, 0f, 1f);
    public Vector3 VaultDirection { get; private set; }
    public Vector3 VaultHandPoint { get; private set; }             // on top of the obstacle, in line with the body

    private Vector3 _vaultStart, _vaultEnd;
    private float _vaultTime, _vaultDuration = 1f, _vaultSpeed, _vaultPeak;
    private float _vaultFront, _vaultBack;                          // progress at which the obstacle's faces are reached
    private bool _vaultTrips;

    private bool TryStartVault(float dt, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!row.Has(Maneuver.Vault)) return false;
        Vector3 flat = Flat(result.Velocity);
        float speed = flat.Length();
        // Free-running keeps the choice of a flip, so it still waits for the button
        bool auto = AutoVault && row.Rating >= AutoVaultRating && Mode == LocomotionMode.Default && speed > AutoVaultSpeed && Flat(wishDir).Dot(flat.Normalized()) > 0.7f;
        // Free-running, the flip button goes over it on the hands
        bool spring = VaultSprings && IsFreerunning && !JumpPressed && Input.IsActionJustPressed(FlipAction) && Row.Has(Maneuver.Handspring) && Allows(Maneuver.Handspring);
        if (!auto && !spring && !JumpPressed) return false;
        if (speed < VaultMinSpeed || wishDir.Dot(flat) <= 0f) return false;
        Vector3 dir = flat.Normalized(), feet = Body.GlobalPosition;
        if (!FindVault(row, feet, dir, 0.6f + speed * 0.15f, out float front, out float back, out float height, out Vector3 landing)) return false;

        if (_peeking) return Peeked(Maneuver.Vault, feet + dir * (front + 0.1f) + Vector3.Up * height);
        IsVaulting = true;
        Cast(feet + Vector3.Up * 0.35f, feet + Vector3.Up * 0.35f + dir * (front + 0.5f), out _, out Vector3 face, out _);
        face = Flat(face).Normalized();
        bool angled = dir.Dot(-face) < 0.92f;
        VaultSide = angled && dir.Cross(Vector3.Up).Dot(-face) < 0f ? -1f : 1f;
        // Through a window: a dive, whatever the speed
        bool window = Hit(feet + dir * (front + back) * 0.5f + Vector3.Up * (height + 0.1f), Vector3.Up, 1.6f, out _);
        if (spring && (window || angled || !Clear(feet, dir, front, back, height))) { IsVaulting = false; return false; }
        Vault = spring ? VaultKind.Handspring : window ? VaultKind.Kong : IsFreerunning && angled && !Beyond(Maneuver.RoundOff) ? VaultKind.Spin
            : IsFreerunning && !Beyond(Maneuver.FrontFlip) && !Hit(feet + Vector3.Up * (height + 0.5f), dir + Vector3.Up, 2.2f, out _) ? VaultKind.Flip
            : angled ? VaultKind.Lazy
            : speed < 3.5f ? VaultKind.Step
            : speed > KongSpeed && row.Rating >= AgilityTable.Normal + 1 && (height > 0.7f || back - front > 0.5f) ? VaultKind.Kong : VaultKind.Speed;
        VaultDirection = dir;
        VaultHandPoint = feet + dir * (front + Mathf.Min(0.2f, (back - front) * 0.5f)) + Vector3.Up * height;
        _vaultStart = feet;
        _vaultEnd = landing;
        float length = Flat(landing - feet).Length();
        _vaultFront = Mathf.Max(front - 0.2f, 0.1f) / length;
        _vaultBack = Mathf.Min(back + 0.1f, length - 0.1f) / length;
        _vaultPeak = feet.Y + height + (IsVaultFlip ? 0.35f : 0.05f);
        _vaultSpeed = speed;
        _vaultTime = 0f;
        _vaultDuration = Mathf.Max(length / speed, ScaleDuration(VaultBaseDuration) * (IsVaultFlip ? 1.4f : spring ? 1.5f : 1f));
        _vaultSpring = false;
        _vaultTrips = Rng.Randf() < Clumsiness * 0.4f;
        _dashTimer = 0f;
        VaultStarted?.Invoke();
        StepVault(dt, ref result);
        return true;
    }

    // Room above it for a body upside down on its hands
    private bool Clear(Vector3 feet, Vector3 dir, float front, float back, float height) => !Hit(feet + dir * (front + back) * 0.5f + Vector3.Up * (height + 0.1f), Vector3.Up, 2f, out _);

    // front/back: distance to the obstacle's near and far faces. height: its top above the feet.
    private bool FindVault(AgilityRow row, Vector3 feet, Vector3 dir, float reach, out float front, out float back, out float height, out Vector3 landing)
    {
        front = back = height = 0f;
        landing = default;
        if (!Cast(feet + Vector3.Up * 0.35f, feet + Vector3.Up * 0.35f + dir * reach, out Vector3 face, out Vector3 normal, out _)) return false;
        if (normal.Y is < -0.3f or > 0.7f || dir.Dot(Flat(normal).Normalized()) > -0.6f) return false; // sloping and rounded faces count, ramps don't
        front = Flat(face - feet).Length();

        // Walk along the top until it drops away
        float maxH = row.VaultHeight, scan = maxH + 0.3f;
        for (float s = front + 0.05f; ; s += 0.1f)
        {
            if (s > front + VaultMaxDepth) return false;
            if (!Cast(feet + dir * s + Vector3.Up * scan, feet + dir * s, out Vector3 top, out _, out _)) { back = s; break; }
            float h = top.Y - feet.Y;
            if (height > 0f && h < height - 0.3f) { back = s; break; }
            height = Mathf.Max(height, h);
            if (height > maxH) return false;
        }
        if (height < VaultMinHeight) return false;

        Vector3 over = Vector3.Up * (height + 0.6f);    // room for a tucked body above it
        if (Hit(feet + over, dir, back + 0.7f, out _)) return false;
        landing = feet + dir * (back + 0.6f);
        // Lands on the ground beyond, or drops off from take-off height if it is further down
        if (Cast(landing + Vector3.Up * scan, landing - Vector3.Up * 0.6f, out Vector3 ground, out _, out _)) landing.Y = ground.Y + 0.02f;
        return landing.Y < feet.Y + height - 0.2f && Fits(landing);
    }

    private void StepVault(float dt, ref StepResult result)
    {
        _vaultTime += dt;
        float t = VaultProgress;
        Vector3 at = _vaultStart.Lerp(_vaultEnd, t);
        at.Y = t < _vaultFront ? Mathf.Lerp(_vaultStart.Y, _vaultPeak, Mathf.SmoothStep(0f, 1f, t / _vaultFront))
            : t < _vaultBack ? _vaultPeak
            : Mathf.Lerp(_vaultPeak, _vaultEnd.Y, Mathf.SmoothStep(0f, 1f, (t - _vaultBack) / (1f - _vaultBack)));
        Body.GlobalPosition = at;
        Body.Velocity = result.Velocity = VaultDirection * _vaultSpeed;     // run on at the same speed
        result.TookOver = true;
        if (KongSpring(ref result)) return;
        if (t < 1f) return;

        EndVault();
        _wasOnFloor = true;
        ResetAirCounters();
        if (_vaultTrips) FallOver(true);
    }

    private void EndVault()
    {
        if (!IsVaulting) return;
        IsVaulting = false;
        VaultEnded?.Invoke();
    }
}
