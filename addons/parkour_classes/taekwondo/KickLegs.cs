using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Draws a steered leg where it really is (ClassController.Limb), over whatever the body is doing: the hips turn and tip into the kick, the
// other foot stays down, and the leg goes to its pose. Add it to the Skeleton3D before any HandIK. Ik is the one with the leg bones.
public partial class KickLegs : SkeletonModifier3D
{
    public ClassController Classes { get; set; }
    public HandIK Ik { get; init; }
    public Func<Vector3> Offset { get; init; } = () => Vector3.Zero;    // of the model from the body

    public bool Shown => _up > 0f;
    public Vector3 Ankle { get; private set; }                          // where the leg was sent, world space

    private readonly int[] _thigh = new int[2], _foot = new int[2];
    private int _hips, _spine, _head;
    private int _side = 1;                                              // 0 is the left
    private float _up, _turn, _lean, _rise, _in, _real;
    private Quaternion _hipsTurn = Quaternion.Identity, _chestTurn = Quaternion.Identity;      // of a captured kick, for the right leg

    // A front kick meets them with the knee still bent and the leg is pulled back at once. The drawn one goes on through them until it is straight, as the
    // athlete's does, and then follows the real one again
    private const float Straight = 0.8f, SwingTakes = 0.2f, Stays = 0.09f, Goes = 0.2f;      // of the swing, then seconds: a swing, from the hit until it lets go, until it is back
    private float _since = Goes, _met;
    private Vector2 _thrown;
    private bool _hit;
    private bool Driving => _since < Goes;

    public override void _Ready()
    {
        var sk = GetSkeleton();
        int Bone(string ending) { for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(ending)) return i; return -1; }
        (_hips, _spine, _head) = (Bone("Hips"), Bone("Spine1"), Bone("Head"));
        (_thigh[0], _thigh[1], _foot[0], _foot[1]) = (Bone("LeftUpLeg"), Bone("RightUpLeg"), Bone("LeftFoot"), Bone("RightFoot"));
    }

    private static bool Raised(Sword leg) => leg is { Drawn: true, Able: true } && (leg.IsBusy || leg.Spot.Length() > 0.05f);

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (Classes == null) return;
        float dt = (float)delta;
        bool on = Classes.LimbsOut && Classes.Limb.Kind.Path is KickPath && (Raised(Classes.Limb) || Raised(Classes.OffLimb));
        if (on && _up <= 0.3f) _side = Raised(Classes.OffLimb) && !Classes.Limb.IsBusy ? 0 : 1;
        var leg = Classes.LimbOn(_side == 0);
        _up = Mathf.MoveToward(_up, on && Raised(leg) ? 1f : 0f, dt * 9f);
        bool out_ = on && leg.State is SwordState.Swing or SwordState.Bounce || (leg.State == SwordState.Recover && leg.Drawn);
        if (KickPath.Captured && on && !_hit && leg.Landed is { } met && KickPath.KindFrom(leg.From) == LegKick.Front) (_since, _met, _thrown) = (0f, met, leg.From);
        else if (Driving) _since = !on || leg.State is SwordState.WindUp or SwordState.Swing ? Goes : _since + dt;
        float through = Driving ? Mathf.Max(_met, Mathf.Min(Straight, _met + _since / SwingTakes)) : leg.Through, drive = Driving ? 1f - Mathf.SmoothStep(Stays, Goes, _since) : 0f;
        _hit = leg.Landed != null;
        Vector2 from = Driving ? _thrown : leg.From;
        float height = KickPath.Height(from), high = Mathf.SmoothStep(0.9f, 1.5f, height);
        var kind = KickPath.KindFrom(from);
        float quick = 1f - Mathf.Exp(-16f * dt);
        _turn = Mathf.Lerp(_turn, !out_ ? 0f : kind == LegKick.Round ? 0.95f : kind == LegKick.Front ? 0.3f : 0.15f, quick);
        _lean = Mathf.Lerp(_lean, !on ? 0f : out_ ? 0.12f + 0.38f * high : 0.06f, quick);
        _rise = Mathf.Lerp(_rise, out_ ? 0.15f + 0.3f * high : 0f, quick);
        _in = Mathf.Lerp(_in, out_ ? 0.13f : 0f, quick);
        // A captured kick brings the turn of the whole body with it
        bool real = KickPath.Captured && KickCapture.Has(kind) && (out_ || (on && leg.State == SwordState.WindUp));
        bool moves = real && (Driving || leg.State != SwordState.Recover);
        if (moves)
        {
            var (hips, chest) = KickCapture.Body(kind, height, through);
            float follow = _real <= 0f || leg.State != SwordState.WindUp ? 1f : 1f - Mathf.Exp(-30f * dt);
            (_hipsTurn, _chestTurn) = (_hipsTurn.Slerp(hips, follow), _chestTurn.Slerp(chest, follow));
        }
        _real = Mathf.MoveToward(_real, moves ? 1f : 0f, dt * (moves ? 9f : 4f));
        if (_up <= 0f || _hips < 0) return;

        var sk = GetSkeleton();
        var body = Classes.Self.Body;
        float mirror = _side == 0 ? -1f : 1f, weight = Mathf.SmoothStep(0f, 1f, _up);
        Vector3 ahead = Classes.Self.Facing, right = ahead.Cross(Vector3.Up);
        Vector3 At(int bone) => sk.GlobalTransform * sk.GetBoneGlobalPose(bone).Origin;
        Vector3 stands = At(_foot[1 - _side]), under = body.GlobalPosition + Offset() - right * 0.05f * mirror;
        bool ground = body is not CharacterBody3D c || c.IsOnFloor();
        float sole = under.Y + (sk.GlobalTransform.Basis * sk.GetBoneGlobalRest(_foot[1 - _side]).Origin).Y;       // the ankle of a foot flat on the ground
        float whole = Mathf.SmoothStep(0f, 1f, _real) * weight;
        under += ahead * KickCapture.StepsAhead(kind) * whole;
        stands = stands.Lerp(under with { Y = ground ? sole : stands.Y }, 0.7f * weight);      // all the weight is on it
        if (ground) stands.Y = Mathf.Lerp(stands.Y, sole, weight);

        Quaternion world = sk.GlobalBasis.GetRotationQuaternion();
        // Turned from how the bone rests, standing square to them
        void Whole(int bone, Quaternion turn, float share)
        {
            if (bone < 0 || share <= 0f) return;
            Quaternion way = body.GlobalBasis.GetRotationQuaternion() * (_side == 0 ? new Quaternion(turn.X, -turn.Y, -turn.Z, turn.W) : turn) * body.GlobalBasis.GetRotationQuaternion().Inverse();
            Transform3D pose = sk.GetBoneGlobalPose(bone);
            var to = (world.Inverse() * way * world * sk.GetBoneGlobalRest(bone).Basis.GetRotationQuaternion()).Normalized();
            pose.Basis = new Basis(pose.Basis.GetRotationQuaternion().Slerp(to, share)).Scaled(pose.Basis.Scale);
            sk.SetBoneGlobalPose(bone, pose);
        }
        void Bend(int bone, float turn, float lean, float rise, Vector3 by)
        {
            if (bone < 0) return;
            Quaternion all = new Quaternion(Vector3.Up, turn * mirror * weight) * new Quaternion(ahead, -rise * mirror * weight) * new Quaternion(right, lean * weight);
            Transform3D pose = sk.GetBoneGlobalPose(bone);
            pose.Basis = new Basis(world.Inverse() * all * world) * pose.Basis;
            pose.Origin += sk.GlobalTransform.AffineInverse().Basis * by;
            sk.SetBoneGlobalPose(bone, pose);
        }
        float made = 1f - whole;
        Bend(_hips, _turn * made, _lean * 0.6f * made, _rise * made, ahead * _in * weight * made);
        Bend(_spine, _turn * -0.55f * made, _lean * 0.4f * made, _rise * -0.6f * made, Vector3.Zero);
        Bend(_head, _turn * -0.4f * made, -_lean * 0.8f * made, _rise * -0.3f * made, Vector3.Zero);
        var frame = new Transform3D(body.GlobalBasis.Orthonormalized(), body.GlobalPosition + Offset());
        var driven = KickPath.Leg.Strike(from, through);
        Vector3 Foot(Transform3D shin) => shin.Origin - shin.Basis.Z * KickPath.Shin;
        Vector3 gives = drive > 0f ? Vector3.Back * Mathf.Max(0f, Foot(KickPath.Leg.Strike(from, _met)).Z - Foot(driven).Z) * 0.5f * drive : Vector3.Zero;      // the hips give half of it, the foe the rest
        if (whole > 0f)
        {
            Whole(_hips, _hipsTurn, whole);
            Vector3 joint = KickCapture.Leg(kind, height, leg.State == SwordState.WindUp ? 0f : through).Hip + gives;
            Bend(_hips, 0f, 0f, 0f, (frame * (joint * new Vector3(mirror, 1f, 1f)) - At(_thigh[_side])) * whole);
            Whole(_spine, _chestTurn, whole);
            Whole(_head, Quaternion.Identity.Slerp(_chestTurn, 0.25f), whole * 0.8f);      // eyes on them
        }

        var pose = leg.WasPose.InterpolateWith(leg.Pose, (float)Engine.GetPhysicsInterpolationFraction());
        if (drive > 0f) pose = pose.InterpolateWith(driven.Translated(gives), drive);
        Vector3 flip = new(mirror, 1f, 1f), knee = frame * (pose.Origin * flip), way = frame.Basis * (-pose.Basis.Z * flip), hip = At(_thigh[_side]);
        Ankle = knee + way * KickPath.Shin;
        // Legs shorter than the kick's own: the hips go the rest of the way with it
        float less = KickPath.Foot * (1f - sk.MotionScale);
        if (less > 0f) { Bend(_hips, 0f, 0f, 0f, (Ankle - hip).Normalized() * less); hip = At(_thigh[_side]); }

        // Toes to the front of the shin, which is the way the thigh leads. With the leg straight there is no telling, so the kick says
        Vector3 leads = (knee - hip).Normalized(), front = leads - way * leads.Dot(way) + (kind == LegKick.Round && out_ ? right * -mirror : Vector3.Up + ahead * 0.3f) * 0.3f;
        front = (front - way * front.Dot(way)).Normalized();
        float point = Mathf.DegToRad(kind == LegKick.Axe && leg.IsBusy ? 0f : 40f);
        var kicks = new HandIK.Hand
        {
            Target = Ankle, Weight = weight, Joint = leads, Reach = 0.06f, AimWeight = weight,
            Aim = way * Mathf.Cos(point) - front * Mathf.Sin(point), Up = front * Mathf.Cos(point) + way * Mathf.Sin(point),
        };
        // Flat on the ground, toes turned out with the hips
        var holds = new HandIK.Hand { Target = stands, Weight = 1f, Reach = 0.03f };
        Vector3 toes = new Quaternion(Vector3.Up, (0.35f + _turn * 0.9f) * mirror) * ahead;
        if (ground) (holds.Aim, holds.Up, holds.AimWeight) = (Vector3.Down, toes, weight);
        (Ik.Left, Ik.Right) = _side == 0 ? (kicks, holds) : (holds, kicks);
    }
}
