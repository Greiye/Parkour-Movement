using System;
using Godot;

namespace ParkourMovement;

// When a fall goes beyond saving, a ParkourRagdoll (if there is one) takes the body over until it has come to rest.
public partial class ParkourMotor
{
    [ExportGroup("Ragdoll")]
    [Export] public StringName RagdollAction { get; set; } = "ragdoll";     // hold to go limp, let go to recover; optional
    [Export] public float RagdollFallSpeed { get; set; } = 12.5f;           // about an 8 m drop, at rating 8
    [Export] public float RagdollFallSpeedPerRating { get; set; } = 0.4f;

    [Export] public float ProneRest { get; set; } = 0.45f;                  // seconds lying on the front before anything else
    [Export] public bool RagdollEndsProne { get; set; } = true;             // stays down, prone, until told to get up; otherwise gets up unasked unless slide or prone is held

    public bool StayDown { get; set; }                                      // set by the host: limp until told otherwise, as when out cold

    public bool IsPronedOut { get; private set; }                            // that moment

    public event Action RagdollStarted;
    public event Action RagdollEnded;
    public event Action RagdollRecovered;                                    // back on their feet, or in control in the air

    public ParkourRagdoll Ragdoll { get; set; }
    public bool IsRagdolling { get; private set; }
    public Vector3 RagdollWish { get; private set; }        // held direction in the body's own space: x right, z back
    public Vector3 GetUpFacing { get; private set; }

    internal bool RagdollHeld { get; private set; }         // stays down for as long as this is held
    internal bool RagdollReleased { get; private set; }     // wants to recover as soon as possible

    private (int kicks, int dashes, int runs, Vector3 kick, Vector3 run) _airUsed;

    private void TrackRagdollButton()
    {
        bool held = StayDown || (InputMap.HasAction(RagdollAction) && Input.IsActionPressed(RagdollAction));
        if (held) RagdollReleased = false;
        else if (RagdollHeld) RagdollReleased = true;
        RagdollHeld = held;
    }

    // spin: radians per second in world space. The body keeps its velocity.
    public void StartRagdoll(Vector3 spin)
    {
        if (Ragdoll == null || IsRagdolling || IsFallen || Collider == null) return;
        Vector3 velocity = Body.Velocity;
        if (IsDashing || IsLunging) velocity = Flat(velocity).LimitLength(Mathf.Max(_dashKeep, DashExitSpeed)) + Vector3.Up * velocity.Y; // the push goes with the legs
        var used = (_wallKicksUsed, _airDashesUsed, _wallRunsUsed, _lastKickNormal, _lastRunNormal);
        float grip = Grip;
        CancelAll();
        Grip = grip;
        _airUsed = used;
        RagdollHeld = RagdollReleased = false;
        IsRagdolling = true;
        _knockHurt = 0f;
        Collider.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
        Ragdoll.Launch(velocity, spin);
        RagdollStarted?.Invoke();
    }

    private bool CheckRagdoll(Vector3 velocity, bool onFloor)
    {
        if (Ragdoll == null || IsRagdolling || IsFallen) return false;
        bool asked = InputMap.HasAction(RagdollAction) && Input.IsActionJustPressed(RagdollAction);
        bool tooFast = !onFloor && FallsTooFast(velocity);
        if (!asked && !tooFast) return false;
        Vector3 heading = Flat(velocity).Length() > 1f ? Flat(velocity).Normalized() : Flat(-Body.GlobalBasis.Z).Normalized();
        Body.Velocity = velocity;
        StartRagdoll(Vector3.Up.Cross(heading) * (asked ? 4f : 1.5f)); // tips over forward
        RagdollHeld = asked;
        return IsRagdolling;
    }

    internal bool FallsTooFast(Vector3 velocity) =>
        velocity.Y < -(RagdollFallSpeed + RagdollFallSpeedPerRating * (Row.Rating - AgilityTable.Normal));

    // Hands control back while still moving: in the air, on their feet, or rolling out of a tumble.
    internal bool RecoverRagdoll(Vector3 feet, Vector3 velocity, Vector3 facing, bool roll)
    {
        if (!Fits(feet)) return false;
        Body.GlobalPosition = feet;
        StopRagdoll();
        GetUpFacing = facing;
        Body.Velocity = velocity;
        AirFacing = !roll && Flat(velocity).Length() > 1.5f ? Flat(velocity).Normalized() : facing;
        _wasOnFloor = Body.IsOnFloor();
        (_wallKicksUsed, _airDashesUsed, _wallRunsUsed, _lastKickNormal, _lastRunNormal) = _airUsed; // going limp doesn't refresh them
        RagdollRecovered?.Invoke();
        if (roll) TryStartRoll(velocity, Body.GlobalBasis * RagdollWish, Row);
        return true;
    }

    // Called by the ragdoll once it lies still. Gets up at feet, if there is room to stand.
    internal bool EndRagdoll(Vector3 feet, Vector3 facing, bool onFront)
    {
        if (!Fits(feet)) return false;
        Body.GlobalPosition = feet;
        StopRagdoll();
        GetUpFacing = facing;
        IsFallen = true;
        _fallTimer = 0.6f + DownTime - ProneRest;
        _gettingUp = false;
        IsPronedOut = true;
        _onBack = !onFront;
        LoseMomentum(1f);
        Fell?.Invoke(onFront);
        return true;
    }

    private void StopRagdoll()
    {
        if (!IsRagdolling) return;
        IsRagdolling = false;
        Collider.SetDeferred(CollisionShape3D.PropertyName.Disabled, false);
        Body.Velocity = Vector3.Zero;
        _wasOnFloor = true;
        RagdollEnded?.Invoke();
    }
}
