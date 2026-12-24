using System;
using Godot;

namespace ParkourMovement;

// Low agility is unsteady: swaying, stumbling, falling over, weak jumps and fumbled climbs.
// Everything scales with AgilityRow.Clumsiness, which is 1 at rating 1 and gone at rating 8.
public partial class ParkourMotor
{
    [ExportGroup("Clumsiness")]
    [Export] public bool ClumsyMovement { get; set; } = true;
    [Export] public float StumblesPerSecond { get; set; } = 0.35f;  // at rating 1 and a full run
    [Export] public float SwayAngle { get; set; } = 25f;            // degrees off course at rating 1
    [Export] public float DownTime { get; set; } = 0.7f;            // seconds on the ground after a fall
    [Export] public float GetUpTime { get; set; } = 1.3f;

    public event Action Stumbled;
    public event Action<bool> Fell;     // true = onto the front, false = onto the back
    public event Action GettingUp;
    public event Action GotUp;
    public event Action JumpBotched;
    public event Action LedgeSlipped;

    public bool IsStumbling => _stumbleTimer > 0f;
    public Vector3 StumbleDirection => _stumbleDir;
    public bool IsFallen { get; private set; }
    public float Clumsiness => ClumsyMovement ? Row.Clumsiness : 0f;
    public float Sway { get; private set; }                         // -1..1, for leaning the model
    public RandomNumberGenerator Rng { get; } = new();              // seed it for repeatable behaviour

    private float _stumbleTimer;
    private float _steady;          // grace period before the next stumble
    private float _swayTime;
    private float _fallTimer;
    private bool _gettingUp;
    private bool _fallOnLanding;
    private float _mantleCooldown;
    private Vector3 _stumbleDir;
    private float _stumbleSpeed;

    // Pass the player's direction through this before using it, so a clumsy character drifts off course.
    public Vector3 Stagger(Vector3 wishDir) => IsBalancing ? wishDir : wishDir.Rotated(Vector3.Up, Mathf.DegToRad(SwayAngle) * Sway);

    // Multiply the jump speed by this once per jump: a clumsy character sometimes barely leaves the ground.
    public float JumpScale()
    {
        if (Rng.Randf() >= Clumsiness * 0.3f) return 1f;
        JumpBotched?.Invoke();
        return 0.55f;
    }

    private void UpdateClumsiness(float dt)
    {
        _swayTime += dt;
        Sway = Clumsiness * (Mathf.Sin(_swayTime * 1.7f) + 0.6f * Mathf.Sin(_swayTime * 2.9f + 1f)) / 1.6f;
        if (_steady > 0f) _steady -= dt;
        if (_mantleCooldown > 0f) _mantleCooldown -= dt;
    }

    // While running: random trips, more often when fast, and when reversing sharply.
    private void TryStumble(float dt, Vector3 velocity, Vector3 wishDir)
    {
        float c = Clumsiness;
        Vector3 flat = Flat(velocity);
        float speed = flat.Length();
        if (c <= 0f || _steady > 0f || speed < 2.5f) return;
        bool sprinting = speed > ScaleGroundSpeed(6f);
        bool reversing = wishDir.LengthSquared() > 0.01f && speed > 3f && flat.Normalized().Dot(wishDir.Normalized()) < -0.3f;
        if (reversing && Rng.Randf() < c * 0.6f) { Stumble(flat); return; }
        if (reversing) _steady = 0.6f;
        if (Rng.Randf() >= c * c * StumblesPerSecond * (sprinting ? 1.6f : 1f) * dt) return;
        if (Rng.Randf() < c * (sprinting ? 0.5f : 0.2f)) FallOver(true); else Stumble(flat);
    }

    private void Stumble(Vector3 heading)
    {
        _stumbleTimer = 0.55f;
        _steady = 1.6f;
        Pain(StumbleHurts, "stumble");
        _stumbleSpeed = Mathf.Min(Flat(Body.Velocity).Length(), ScaleGroundSpeed(4.5f));
        _stumbleDir = heading.LengthSquared() > 0.01f ? Flat(heading).Normalized() : Vector3.Zero;
        Stumbled?.Invoke();
    }

    private void StepStumble(float dt, ref StepResult result)
    {
        _stumbleTimer -= dt;
        // Catching steps: the speed they had runs out as they find their feet
        _stumbleSpeed = Mathf.Lerp(_stumbleSpeed, ScaleGroundSpeed(1.5f), 1f - Mathf.Exp(-6f * dt));
        Vector3 v = _stumbleDir * _stumbleSpeed;
        result.Velocity = new Vector3(v.X, result.Velocity.Y, v.Z);
        result.JumpConsumed = true;
    }

    // Knocks the character down; they lie there, then get up. Call it from your own code too, e.g. when hit.
    public void FallOver(bool forward)
    {
        if (IsRagdolling || IsFallen || IsMantling || IsVaulting || IsOnLedge || IsOnBar || IsOnPole) return;
        EndSlide();
        EndCrouch();
        EndBalance();
        _riseTimer = 0f;
        IsPrecisionJumping = IsSteppingUp = false;
        EndRoll();
        EndFlip();
        EndWallClimb();
        EndWallRun();
        _stumbleTimer = _dashTimer = _jumpLock = 0f;
        _fallOnLanding = false;
        IsFallen = true;
        _gettingUp = false;
        _fallTimer = 0f;
        _onBack = !forward;
        Fell?.Invoke(forward);
        Pain(FallHurts, "fall");
    }

    private void StepFallen(float dt, bool onFloor, ref StepResult result)
    {
        if (onFloor) _fallTimer += dt;
        float keep = Mathf.Exp(-(onFloor ? 5f : 0.5f) * dt);
        Vector3 v = Body.Velocity;
        result.Velocity = new Vector3(v.X * keep, result.Velocity.Y, v.Z * keep);
        result.JumpConsumed = true;
        if (CanKipUp && Input.IsActionJustPressed(JumpAction)) { StartKipUp(ref result); return; }
        const float drop = 0.6f; // time taken to hit the ground
        if (IsPronedOut && !_gettingUp && onFloor && (Input.IsActionPressed(SlideAction) || PronePressed() || (RagdollEndsProne && _fallTimer >= drop + DownTime)))
        {
            // Stays down: ordinary prone from here
            IsFallen = IsPronedOut = false;
            GotUp?.Invoke();
            StartCrouch(true, ref result);
            return;
        }
        if (!_gettingUp && _fallTimer >= drop + DownTime) { _gettingUp = true; IsPronedOut = false; GettingUp?.Invoke(); }
        if (_fallTimer >= drop + DownTime + GetUpTime) StandUp();
    }

    private void StandUp()
    {
        if (!IsFallen) return;
        IsFallen = _gettingUp = IsPronedOut = false;
        _steady = 2f;
        GotUp?.Invoke();
    }

    // Returns true if a clumsy landing replaces the normal one.
    private bool ClumsyLanding(Vector3 velocity)
    {
        float c = Clumsiness;
        bool slipped = _fallOnLanding;
        _fallOnLanding = false;
        if (c <= 0f) return false;
        if (slipped || _lastFallSpeed > 6f + 8f * (1f - c)) { FallOver(!slipped && Flat(velocity).Length() > 2f); return true; }
        if (_lastFallSpeed > 4f && Rng.Randf() < c * 0.6f) { Stumble(velocity); return true; }
        return false;
    }

    // A clumsy climber fumbles some mantles and drops back.
    private bool FumbleMantle(ref StepResult result)
    {
        if (Rng.Randf() >= Clumsiness * 0.5f) return false;
        _mantleCooldown = 0.8f;
        _ledgeCooldown = 0.8f;
        _fallOnLanding = true;
        result.Velocity = Flat(Body.GlobalBasis.Z).Normalized() * 2f;
        LedgeSlipped?.Invoke();
        return true;
    }

    // A move that didn't quite come off costs a few steps on landing
    private bool StumbleIfDue(Vector3 velocity)
    {
        if (!_stumbleOnLanding) return false;
        _stumbleOnLanding = false;
        Stumble(velocity);
        return true;
    }
}
