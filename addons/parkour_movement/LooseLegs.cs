using Godot;

namespace ParkourMovement;

// Gives the legs weight while hanging. Knees and ankles are weights on the end of the thighs and shins, pulled toward the
// animation. On a ledge the muscles hold them: they swing once after a catch and trail a shimmy to balance it, then hang
// still. From a bar, zip line or pipe they hang looser and swing on.
// Add it under the Skeleton3D of a Mixamo-style humanoid facing +Z, after any leg IK, and set Motor.
public partial class LooseLegs : SkeletonModifier3D
{
    public ParkourMotor Motor { get; set; }
    public float Stiffness { get; set; } = 40f;         // at agility 8; fitter legs are held steadier
    public float Damping { get; set; } = 2.4f;
    public float RestBend { get; set; } = 20f;          // the most the knees are bent hanging still, degrees; the clips tuck them up more
    public float MaxBend { get; set; } = 70f;           // however hard they swing
    public float LedgeStiffness { get; set; } = 150f;
    public float LedgeDamping { get; set; } = 13f;
    public float LedgeMaxBend { get; set; } = 38f;
    public float WallGap { get; set; } = 0.09f;         // how close a knee or ankle gets to a wall

    // How far the feet are from where the animation would have them, metres
    public float Swing { get; private set; }

    private sealed class Leg
    {
        public int Thigh, Shin, Foot;
        public Vector3 Knee, Ankle, KneeSpeed, AnkleSpeed;          // world space
        public Vector3 Hip, KneeGoal, AnkleGoal;                    // where the animation had them last frame
    }

    private readonly Leg[] _legs = new Leg[2];
    private float _weight;
    private bool _ready;
    private PhysicsRayQueryParameters3D _ray;

    public override void _Ready()
    {
        var sk = GetSkeleton();
        int Bone(string ending)
        {
            for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(ending)) return i;
            GD.PushWarning($"LooseLegs: no bone ending in {ending}");
            return -1;
        }
        string[] sides = { "Left", "Right" };
        for (int i = 0; i < 2; i++) _legs[i] = new Leg { Thigh = Bone(sides[i] + "UpLeg"), Shin = Bone(sides[i] + "Leg"), Foot = Bone(sides[i] + "Foot") };
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        if (dt <= 0f || _legs[0].Foot < 0 || _legs[1].Foot < 0) return;
        bool loose = Motor.IsHanging || Motor.IsLedgeJumping || Motor.IsOnBar || Motor.IsOnZip || (Motor.IsOnPipe && !Motor.IsClimbingPipe);
        _weight = Mathf.MoveToward(_weight, loose ? 1f : 0f, dt * (loose ? 12f : 5f));
        var sk = GetSkeleton();
        Transform3D world = sk.GlobalTransform, local = world.AffineInverse();
        Swing = 0f;
        foreach (var leg in _legs)
        {
            Vector3 hip = world * sk.GetBoneGlobalPose(leg.Thigh).Origin, knee = world * sk.GetBoneGlobalPose(leg.Shin).Origin, ankle = world * sk.GetBoneGlobalPose(leg.Foot).Origin;
            bool jumped = !_ready || hip.DistanceTo(leg.Hip) > 1f;  // a respawn
            if (_weight <= 0f || jumped)
            {
                // Follow the animation, so the legs carry their speed into a catch
                leg.KneeSpeed = jumped ? Vector3.Zero : ((knee - leg.KneeGoal) / dt).LimitLength(6f);
                leg.AnkleSpeed = jumped ? Vector3.Zero : ((ankle - leg.AnkleGoal) / dt).LimitLength(6f);
                (leg.Knee, leg.Ankle) = (knee, ankle);
                (leg.Hip, leg.KneeGoal, leg.AnkleGoal) = (hip, knee, ankle);
            }
            else
            {
                Vector3 ahead = world.Basis.Z.Normalized();
                Vector3 loosely = ankle;
                ankle = knee + Unbent(knee - hip, ankle - knee, ahead, RestBend);
                Simulate(leg, hip, knee, ankle, dt, ahead);
                Swing = Mathf.Max(Swing, leg.Ankle.DistanceTo(ankle) * _weight);
                Pose(sk, leg, local * knee.Lerp(leg.Knee, _weight), local * loosely.Lerp(leg.Ankle, _weight));
                (leg.Hip, leg.KneeGoal, leg.AnkleGoal) = (hip, knee, ankle);
            }
        }
        _ready = true;
    }

    private void Simulate(Leg leg, Vector3 hip, Vector3 knee, Vector3 ankle, float dt, Vector3 ahead)
    {
        float thigh = hip.DistanceTo(knee), shin = knee.DistanceTo(ankle);
        bool held = Motor.IsOnLedge;
        float damping = held ? LedgeDamping : Damping, bendy = held ? LedgeMaxBend : MaxBend;
        float pull = (held ? LedgeStiffness : Stiffness) * Mathf.Lerp(0.6f, 1.5f, Motor.Row.Rating / 20f);
        bool wall = FindWall(leg.Knee, out Vector3 kneeWall, out Vector3 kneeOut), footWall = FindWall(leg.Ankle, out Vector3 ankleWall, out Vector3 ankleOut);
        int steps = Mathf.CeilToInt(dt * 120f);
        float h = dt / steps;
        for (int i = 1; i <= steps; i++)
        {
            float t = (float)i / steps;
            Vector3 top = leg.Hip.Lerp(hip, t), wasKnee = leg.Knee, wasAnkle = leg.Ankle;
            leg.KneeSpeed += ((leg.KneeGoal.Lerp(knee, t) - leg.Knee) * pull - leg.KneeSpeed * damping) * h;
            leg.AnkleSpeed += ((leg.AnkleGoal.Lerp(ankle, t) - leg.Ankle) * pull - leg.AnkleSpeed * damping) * h;
            leg.Knee += leg.KneeSpeed * h;
            leg.Ankle += leg.AnkleSpeed * h;
            if (wall) leg.Knee = Outside(leg.Knee, kneeWall, kneeOut);
            leg.Knee = top + (leg.Knee - top).Normalized() * thigh;
            if (footWall) leg.Ankle = Outside(leg.Ankle, ankleWall, ankleOut);
            // A knee only bends backward
            Vector3 along = (leg.Knee - top).Normalized(), front = ahead - along * ahead.Dot(along), lower = leg.Ankle - leg.Knee;
            if (front.LengthSquared() > 0.01f)
            {
                front = front.Normalized();
                lower -= front * Mathf.Max(lower.Dot(front), 0f);
            }
            leg.Ankle = leg.Knee + Unbent(along, lower, ahead, bendy).Normalized() * shin;
            Vector3 kneeSpeed = (leg.Knee - wasKnee) / h, ankleSpeed = (leg.Ankle - wasAnkle) / h;
            leg.KneeSpeed = wall ? Still(kneeSpeed, leg.KneeSpeed, kneeOut) : kneeSpeed;
            leg.AnkleSpeed = footWall ? Still(ankleSpeed, leg.AnkleSpeed, ankleOut) : ankleSpeed;
        }
    }

    // Being moved out of a wall doesn't throw the leg back off it
    private static Vector3 Still(Vector3 speed, Vector3 before, Vector3 normal)
        => speed - normal * Mathf.Max(0f, speed.Dot(normal) - Mathf.Max(before.Dot(normal), 0.3f));

    // The shin turned back toward the line of the thigh until the knee is bent no more than this
    private static Vector3 Unbent(Vector3 thigh, Vector3 shin, Vector3 ahead, float degrees)
    {
        float bend = thigh.AngleTo(shin), most = Mathf.DegToRad(degrees);
        if (bend <= most) return shin;
        Vector3 along = thigh.Normalized(), back = shin - along * shin.Dot(along);
        if (back.LengthSquared() < 1e-6f) back = -(ahead - along * ahead.Dot(along));
        return (along * Mathf.Cos(most) + back.Normalized() * Mathf.Sin(most)) * shin.Length();
    }

    private Vector3 Outside(Vector3 at, Vector3 wall, Vector3 normal) => at + normal * Mathf.Max(0f, WallGap - (at - wall).Dot(normal));

    // The wall in front of a joint, which may be further in than the ledge itself, or missing
    private bool FindWall(Vector3 joint, out Vector3 point, out Vector3 normal)
    {
        (point, normal) = (default, default);
        if (!Motor.IsOnLedge) return false;
        _ray ??= new PhysicsRayQueryParameters3D { Exclude = new Godot.Collections.Array<Rid> { Motor.Body.GetRid() } };
        (_ray.From, _ray.To, _ray.CollisionMask) = (joint + Motor.LedgeNormal * 0.5f, joint - Motor.LedgeNormal * 0.4f, Motor.WorldMask);
        using var hit = Motor.Body.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        if (hit.Count == 0) return false;
        (point, normal) = (hit["position"].AsVector3(), hit["normal"].AsVector3());
        return true;
    }

    private static void Pose(Skeleton3D sk, Leg leg, Vector3 knee, Vector3 ankle)
    {
        Transform3D upper = sk.GetBoneGlobalPose(leg.Thigh), lower = sk.GetBoneGlobalPose(leg.Shin);
        Vector3 foot = sk.GetBoneGlobalPose(leg.Foot).Origin, hip = upper.Origin;
        upper.Basis = new Basis(new Quaternion((lower.Origin - hip).Normalized(), (knee - hip).Normalized())) * upper.Basis;
        lower.Basis = new Basis(new Quaternion((foot - lower.Origin).Normalized(), (ankle - knee).Normalized())) * lower.Basis;
        lower.Origin = hip + (knee - hip).Normalized() * hip.DistanceTo(lower.Origin);
        sk.SetBoneGlobalPose(leg.Thigh, upper);
        sk.SetBoneGlobalPose(leg.Shin, lower);
    }
}
