using Godot;

namespace ParkourMovement;

// Turns the head, then the neck and chest, toward what the character is looking at, and makes them breathe.
// Add it to the Skeleton3D before any HandIK, so the hands are placed on the turned body.
public partial class UpperBody : SkeletonModifier3D
{
    public ParkourMotor Motor { get; set; }
    public Vector3 ViewDirection { get; set; }      // set by the host: where the camera looks
    public float Attention { get; set; } = 1f;      // set by the host, 0..1: 0 while aiming or in first person
    public bool WatchObstacles { get; set; } = true;    // glances up at the wall or ledge ahead

    public float Square { get; set; }               // set by the host: turns the chest this far round over the hips, radians

    public float Yaw { get; private set; }          // how far the head is turned now, radians
    public float Pitch { get; private set; }        // up is positive
    public float Breath { get; private set; }       // -1..1

    // Extra stoop while moving tired, radians: none up to exertion 0.6, up to 0.10 at exertion 1,
    // scaled in with speed (full from 1 m/s) and gone when still, where the hands-on-knees stoop takes over.
    public static float MovingSlump(float exertion, float speed) =>
        0.10f * Mathf.Clamp((exertion - 0.6f) / 0.4f, 0f, 1f) * Mathf.Clamp(speed, 0f, 1f);

    private readonly int[] _bones = new int[4];     // lower chest, upper chest, neck, head
    private float _weight, _breathTime, _look, _puff, _square;
    private Vector3? _interest;
    private PhysicsRayQueryParameters3D _ray;

    public override void _Ready()
    {
        var sk = GetSkeleton();
        string[] names = { "Spine1", "Spine2", "Neck", "Head" };
        for (int n = 0; n < 4; n++)
        {
            _bones[n] = -1;
            for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(names[n])) { _bones[n] = i; break; }
        }
    }

    private bool Free => !(Motor.IsRagdolling || Motor.IsFallen || Motor.IsFlipping || Motor.IsHandstanding || Motor.IsRolling || Motor.IsVaulting || Motor.IsMantling || Motor.IsLedgeClimbing || Motor.IsCrawling || Motor.IsSteppingUp);

    public override void _PhysicsProcess(double delta)
    {
        if ((_look -= (float)delta) > 0f) return;
        _look = 0.1f;
        _interest = WatchObstacles ? Ahead() : null;
    }

    // The top edge of something tall that the character is moving toward
    private Vector3? Ahead()
    {
        Vector3 v = Motor.Body.Velocity with { Y = 0f }, feet = Motor.Body.GlobalPosition;
        if (v.Length() < 2f || !Free) return null;
        Vector3 dir = v.Normalized(), chest = feet + Vector3.Up * 1f;
        if (Cast(chest, chest + dir * 3.5f) is not { } wall || wall.Normal.Y > 0.5f) return null;
        Vector3 over = wall.Point + dir * 0.15f;
        return Cast(over with { Y = feet.Y + 4.5f }, over with { Y = feet.Y + 1.2f })?.Point;
    }

    private (Vector3 Point, Vector3 Normal)? Cast(Vector3 from, Vector3 to)
    {
        _ray ??= new PhysicsRayQueryParameters3D { Exclude = new Godot.Collections.Array<Rid> { Motor.Body.GetRid() } };
        (_ray.From, _ray.To, _ray.CollisionMask) = (from, to, Motor.WorldMask);
        using var hit = Motor.Body.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        return hit.Count == 0 ? null : (hit["position"].AsVector3(), hit["normal"].AsVector3());
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (System.Array.IndexOf(_bones, -1) >= 0) return;
        float dt = (float)delta;
        var sk = GetSkeleton();
        Quaternion world = sk.GlobalBasis.GetRotationQuaternion();
        Vector3 facing = world * Vector3.Back, eyes = sk.GlobalTransform * sk.GetBoneGlobalPose(_bones[3]).Origin; // the model faces +Z
        Vector3 to = _interest is { } point ? point - eyes : ViewDirection;

        float yaw = 0f, pitch = 0f;
        Vector3 flat = to with { Y = 0f }, ahead = facing with { Y = 0f };
        bool look = Free && Attention > 0f && flat.Length() > 0.05f && ahead.Length() > 0.3f;
        if (look)
        {
            yaw = ahead.SignedAngleTo(flat, Vector3.Up);
            pitch = Mathf.Atan2(to.Y, flat.Length());
            if (Mathf.Abs(yaw) > 1.9f) (yaw, pitch) = (0f, 0f); // that is behind: face front instead of straining
            yaw = Mathf.Clamp(yaw, -1.15f, 1.15f);
            pitch = Mathf.Clamp(pitch, -0.6f, 0.6f);
        }
        float quick = 1f - Mathf.Exp(-7f * dt);
        (Yaw, Pitch) = (Mathf.Lerp(Yaw, yaw, quick), Mathf.Lerp(Pitch, pitch, quick));
        _weight = Mathf.MoveToward(_weight, look ? Attention : 0f, dt * 4f);

        // Deeper and faster the more tired they are
        float tired = Free ? Mathf.SmoothStep(0.25f, 1f, Motor.Exertion) : 0f;
        _puff = Mathf.Lerp(_puff, tired, 1f - Mathf.Exp(-2f * dt));
        _breathTime += dt * Mathf.Lerp(0.25f, 0.95f, _puff);
        Breath = Mathf.Sin(_breathTime * Mathf.Tau);
        float speed = (Motor.Body.Velocity with { Y = 0f }).Length();
        float still = 1f - Mathf.Clamp(speed / 3f, 0f, 1f), heave = Breath * Mathf.Lerp(0.008f, 0.075f, _puff);
        // hands-on-knees tired when standing, plus a slump that stays while moving tired
        float stoop = 0.22f * _puff * still + (Free ? MovingSlump(Motor.Exertion, speed) : 0f);

        Vector3 right = Vector3.Up.Cross(facing).Normalized(); // turning about it by a positive angle nods down
        if (right == Vector3.Zero) return;
        _square = Mathf.Lerp(_square, Free ? Square : 0f, 1f - Mathf.Exp(-12f * dt));
        for (int n = 0; n < 2 && Mathf.Abs(_square) > 0.001f; n++)
        {
            Transform3D pose = sk.GetBoneGlobalPose(_bones[n]);
            pose.Basis = new Basis(world.Inverse() * new Quaternion(Vector3.Up, _square * 0.5f) * world) * pose.Basis;
            sk.SetBoneGlobalPose(_bones[n], pose);
        }
        float[] share = { 0.08f, 0.14f, 0.3f, 0.48f };
        for (int n = 0; n < 4; n++)
        {
            float part = share[n] * _weight;
            float nod = -Pitch * part + (n < 2 ? stoop * 0.5f - heave * 0.5f : n == 3 ? heave * 0.6f - stoop * 0.6f : 0f);
            Quaternion turn = new Quaternion(Vector3.Up, Yaw * part) * new Quaternion(right, nod);
            Transform3D pose = sk.GetBoneGlobalPose(_bones[n]);
            pose.Basis = new Basis(world.Inverse() * turn * world) * pose.Basis;
            sk.SetBoneGlobalPose(_bones[n], pose);
        }
    }
}
