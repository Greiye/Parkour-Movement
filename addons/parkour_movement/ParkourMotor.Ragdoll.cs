using System;
using Godot;

namespace ParkourMovement;

// When a fall goes beyond saving, a ParkourRagdoll (if there is one) takes the body over until it has come to rest.
public partial class ParkourMotor
{
    [ExportGroup("Ragdoll")]
    [Export] public StringName RagdollAction { get; set; } = "ragdoll";     // let go on purpose; optional
    [Export] public float RagdollFallSpeed { get; set; } = 12.5f;           // about an 8 m drop, at rating 8
    [Export] public float RagdollFallSpeedPerRating { get; set; } = 0.4f;

    public event Action RagdollStarted;
    public event Action RagdollEnded;

    public ParkourRagdoll Ragdoll { get; set; }
    public bool IsRagdolling { get; private set; }
    public Vector3 RagdollWish { get; private set; }        // held direction in the body's own space: x right, z back
    public Vector3 GetUpFacing { get; private set; }

    // spin: radians per second in world space. The body keeps its velocity.
    public void StartRagdoll(Vector3 spin)
    {
        if (Ragdoll == null || IsRagdolling || IsFallen || Collider == null) return;
        Vector3 velocity = Body.Velocity;
        CancelAll();
        IsRagdolling = true;
        Collider.SetDeferred(CollisionShape3D.PropertyName.Disabled, true);
        Ragdoll.Launch(velocity, spin);
        RagdollStarted?.Invoke();
    }

    private bool CheckRagdoll(Vector3 velocity, bool onFloor)
    {
        if (Ragdoll == null || IsRagdolling || IsFallen) return false;
        bool asked = InputMap.HasAction(RagdollAction) && Input.IsActionJustPressed(RagdollAction);
        bool tooFast = !onFloor && velocity.Y < -(RagdollFallSpeed + RagdollFallSpeedPerRating * (Row.Rating - AgilityTable.Normal));
        if (!asked && !tooFast) return false;
        Vector3 heading = Flat(velocity).Length() > 1f ? Flat(velocity).Normalized() : Flat(-Body.GlobalBasis.Z).Normalized();
        Body.Velocity = velocity;
        StartRagdoll(Vector3.Up.Cross(heading) * (asked ? 4f : 1.5f)); // tips over forward
        return IsRagdolling;
    }

    // Called by the ragdoll once it lies still. Gets up at feet, if there is room to stand.
    internal bool EndRagdoll(Vector3 feet, Vector3 facing, bool onFront)
    {
        if (!Fits(feet)) return false;
        Body.GlobalPosition = feet;
        StopRagdoll();
        GetUpFacing = facing;
        IsFallen = _gettingUp = true;
        _fallTimer = 0.6f + DownTime;
        LoseMomentum(1f);
        Fell?.Invoke(onFront);
        GettingUp?.Invoke();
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
