using Godot;

namespace ParkourMovement;

// Plants the feet: on top of the block during a step up, dug in ahead during a skid, one after the other in a turn on the spot,
// and fitted to slopes, stairs and rubble the rest of the time. Ik is a second HandIK, given the leg bones.
public partial class StepFeet : Node
{
    public ParkourMotor Motor { get; set; }
    public HandIK Ik { get; set; }
    public PoseInertia Inertia { get; set; }                    // feet aren't planted while it is still joining two clips
    public float AnkleHeight { get; set; } = 0.1f;

    public static HandIK LegIk() => new() { Knees = true, LeftBones = new[] { "LeftUpLeg", "LeftLeg", "LeftFoot" }, RightBones = new[] { "RightUpLeg", "RightLeg", "RightFoot" } };

    [Export] public bool FitGround { get; set; } = true;
    [Export] public float FitRange { get; set; } = 0.4f;        // the most a foot is raised or lowered, metres

    public float HipDrop { get; private set; }  // lower the model by this, so the lower foot can reach
    public Vector3 Ahead { get; set; }          // and moved it, in the body's space, while the feet stay
    public float Dropped { get; set; }          // how far the host has lowered the model altogether, landings included

    [Export] public bool LockFeet { get; set; } = true;         // a foot that is down stays put until it lifts
    [Export] public float LockSlack { get; set; } = 0.3f;      // how far the body may leave it behind, metres
    public float ClimbPhase { get; set; } = -1f;                // set by the host while running up a wall: 0..1 through two steps

    private readonly Vector3[] _down = new Vector3[2], _behind = new Vector3[2], _was = new Vector3[2];
    private readonly float[] _hold = new float[2];
    private readonly bool[] _planted = new bool[2];

    public bool IsPlanted(int foot) => _planted[foot];

    // Which foot is further along the way the body is going
    public bool LeftAhead => (Ankle("LeftFoot") - Ankle("RightFoot")).Dot(Motor.Body.Velocity with { Y = 0f }) > 0f;

    // Holds each foot where it came down for as long as the animation keeps it on the ground
    private void Lock(float dt)
    {
        Vector3 v = Motor.Body.Velocity with { Y = 0f };
        bool on = LockFeet && CanFit && Inertia is not { IsSettled: false } && v.Length() > 0.6f && dt > 0f;
        for (int i = 0; i < 2; i++)
        {
            Vector3 ankle = Ankle(i == 0 ? "LeftFoot" : "RightFoot"), local = ankle - Motor.Body.GlobalPosition;
            float drift = (local - _was[i]).Dot(v) / Mathf.Max(v.Length() * dt, 0.0001f);    // speed over the body, along the way it goes
            _was[i] = local;
            // Easier to stay down than to come down, so a stride is one contact
            bool low = on && ankle.Y - Ik.GetSkeleton().GlobalPosition.Y < AnkleHeight + (_planted[i] ? 0.1f : 0.08f) && drift < (_planted[i] ? 0f : -0.15f * v.Length());
            if (low && !_planted[i] && _hold[i] < 0.3f) (_planted[i], _down[i]) = (true, ankle);
            else if (_planted[i] && (!low || (ankle - _down[i] with { Y = ankle.Y }).Length() > LockSlack)) (_planted[i], _behind[i]) = (false, (_down[i] - Ik.GetSkeleton().GlobalTransform * (i == 0 ? Ik.LeftWas : Ik.RightWas)) with { Y = 0f });
            _hold[i] = Mathf.MoveToward(_hold[i], _planted[i] ? 1f : 0f, dt * (_planted[i] ? 40f : 7f));
        }
    }

    // Once let go, a foot catches up with the animation from where it was beside the body, not from the spot on the ground, which is soon far behind
    private HandIK.Hand Held(int i)
    {
        if (_hold[i] <= 0f) return default;
        if (!_planted[i]) return new HandIK.Hand { Shift = _behind[i] * _hold[i] };
        return new HandIK.Hand { Target = _down[i] with { Y = Ankle(i == 0 ? "LeftFoot" : "RightFoot").Y }, Weight = _hold[i] };
    }

    // The pushing foot is flat on the wall, the other comes up clear of it
    private HandIK.Hand OnWall(string name, float phase)
    {
        Vector3 ankle = Ankle(name), wall = Motor.WallNormal;
        _ray ??= new PhysicsRayQueryParameters3D { Exclude = new Godot.Collections.Array<Rid> { Motor.Body.GetRid() } };
        (_ray.From, _ray.To, _ray.CollisionMask) = (ankle + wall * 0.8f, ankle - wall * 1f, Motor.WorldMask);
        using var hit = Motor.Body.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        if (hit.Count == 0) return default;
        float push = Mathf.SmoothStep(-0.2f, 0.4f, Mathf.Sin(phase * Mathf.Tau));
        return new HandIK.Hand { Target = hit["position"].AsVector3() + wall * Mathf.Lerp(0.22f, AnkleHeight, push), Weight = 1f };
    }

    private float _fitLeft, _fitRight, _push;
    private Quaternion _tiltLeft = Quaternion.Identity, _tiltRight = Quaternion.Identity;
    private Vector3 _pushFrom;
    private PhysicsRayQueryParameters3D _ray;

    private bool CanFit => FitGround && Motor.Body.IsOnFloor() && !(Motor.IsCrawling || Motor.IsSliding || Motor.IsRolling || Motor.IsFlipping || Motor.IsHandstanding || Motor.IsVaulting || Motor.IsRagdolling
        || Motor.IsFallen || Motor.IsBalancing || Motor.IsOnLedge || Motor.IsHolding || Motor.IsLimbClimbing || Motor.IsMantling || Motor.IsLunging || Motor.IsWallClimbing || Motor.IsWallRunning);

    // Height of the ground under a foot compared with the body's, and its slope
    private float Ground(Vector3 ankle, out Vector3 normal)
    {
        normal = Vector3.Up;
        Vector3 at = ankle with { Y = Motor.Body.GlobalPosition.Y };
        _ray ??= new PhysicsRayQueryParameters3D { Exclude = new Godot.Collections.Array<Rid> { Motor.Body.GetRid() } };
        (_ray.From, _ray.To, _ray.CollisionMask) = (at + Vector3.Up * (FitRange + 0.05f), at + Vector3.Down * FitRange, Motor.WorldMask);
        using var hit = Motor.Body.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        if (hit.Count == 0) return 0f; // over an edge: stays level
        Vector3 n = hit["normal"].AsVector3();
        if (n.Y < 0.6f) return 0f;
        normal = n;
        return hit["position"].AsVector3().Y - at.Y;
    }

    private void Fit(float dt)
    {
        bool on = CanFit;
        float left = 0f, right = 0f;
        Quaternion tiltLeft = Quaternion.Identity, tiltRight = Quaternion.Identity;
        if (on)
        {
            float Side(string name, out Quaternion tilt)
            {
                Vector3 ankle = Ankle(name);
                float off = Ground(ankle, out Vector3 normal), high = ankle.Y - Ik.GetSkeleton().GlobalPosition.Y;
                // A foot in the air points as the animation has it
                tilt = Quaternion.Identity.Slerp(new Quaternion(Vector3.Up, normal), 1f - Mathf.SmoothStep(0.14f, 0.3f, high));
                return off;
            }
            left = Side("LeftFoot", out tiltLeft);
            right = Side("RightFoot", out tiltRight);
        }
        float quick = 1f - Mathf.Exp(-(on ? 18f : 30f) * dt);
        (_fitLeft, _fitRight) = (Mathf.Lerp(_fitLeft, left, quick), Mathf.Lerp(_fitRight, right, quick));
        (_tiltLeft, _tiltRight) = (_tiltLeft.Slerp(tiltLeft, quick).Normalized(), _tiltRight.Slerp(tiltRight, quick).Normalized()); // rounding adds up, and Slerp then throws
        HipDrop = Mathf.Lerp(HipDrop, Mathf.Clamp(-Mathf.Min(left, right), 0f, FitRange), 1f - Mathf.Exp(-12f * dt));
        if (!on && HipDrop < 0.001f) HipDrop = 0f;
    }

    // Moves the animated foot with the ground, and back down by what the hips have dropped
    private HandIK.Hand Fitted(HandIK.Hand foot, float fit, Quaternion tilt)
    {
        if (!Motor.Body.IsOnFloor()) return foot;
        foot.Shift += Vector3.Up * (fit + Dropped) - Motor.Body.GlobalBasis * Ahead;
        foot.Tilt = tilt.IsEqualApprox(Quaternion.Identity) ? null : tilt;
        return foot;
    }

    private bool _left;
    private float _plant, _skid, _climb;
    private float _turn = 1f, _turnTime;
    private bool _leftFirst;
    private Vector3 _leftFrom, _rightFrom;

    public bool IsTurning => _turn < 1f;

    // Steps the feet round over the given time, from where they are now to wherever the animation has them.
    public void Turn(float seconds, bool leftFirst)
    {
        (_leftFrom, _rightFrom) = (Ankle("LeftFoot"), Ankle("RightFoot"));
        (_turn, _turnTime, _leftFirst) = (0f, seconds, leftFirst);
    }

    public void StopTurn() => _turn = 1f;

    // Bone indices are resolved once: GetBoneName marshals a fresh string per bone,
    // and Ankle runs several times a frame, so the scan was ~17 KB/frame of strings.
    private Skeleton3D _ankleSkeleton;
    private int _leftFoot = -2, _rightFoot = -2;

    private int FootBone(Skeleton3D sk, string name)
    {
        if (!ReferenceEquals(_ankleSkeleton, sk)) { _ankleSkeleton = sk; _leftFoot = _rightFoot = -2; }
        ref int cached = ref name == "LeftFoot" ? ref _leftFoot : ref _rightFoot;
        if (cached == -2)
        {
            cached = -1;
            for (int i = 0; i < sk.GetBoneCount(); i++)
                if (sk.GetBoneName(i).EndsWith(name)) { cached = i; break; }
        }
        return cached;
    }

    private Vector3 Ankle(string name)
    {
        var sk = Ik.GetSkeleton();
        int bone = FootBone(sk, name);
        return bone >= 0 ? sk.GlobalTransform * sk.GetBoneGlobalPose(bone).Origin : sk.GlobalPosition;
    }

    private HandIK.Hand Stepping(Vector3 from, string name, float t)
    {
        t = Mathf.SmoothStep(0f, 1f, Mathf.Clamp(t, 0f, 1f));
        return new HandIK.Hand { Target = from.Lerp(Ankle(name), t) + Vector3.Up * 0.09f * Mathf.Sin(t * Mathf.Pi), Weight = 1f };
    }

    // A foot on the ground this far along the skid and to its left, level with the slope
    private HandIK.Hand Dug(float along, float side)
    {
        Vector3 off = Motor.SkidDirection * along + Vector3.Up.Cross(Motor.SkidDirection) * side, n = Motor.Body.GetFloorNormal();
        if (n.Y > 0.5f) off.Y = -(n.X * off.X + n.Z * off.Z) / n.Y;
        return new HandIK.Hand { Target = Motor.Body.GlobalPosition + off + Vector3.Up * AnkleHeight, Weight = _skid };
    }

    public override void _Ready()
    {
        Motor.SteppedUp += Lead;
        Motor.PushedOff += () => (_pushFrom, _push) = (Ankle("RightFoot"), 1f);
    }

    private void Lead()
    {
        // Whichever foot is already further forward leads
        Vector3 ahead = Motor.StepPoint - Motor.Body.GlobalPosition;
        float Reach(string name) => FootBone(Ik.GetSkeleton(), name) >= 0 ? Ankle(name).Dot(ahead) : 0f;
        _left = Reach("LeftFoot") > Reach("RightFoot");
    }

    public override void _Process(double delta)
    {
        Ik.Floor = Motor.Body.IsOnFloor() && !(Motor.IsRagdolling || Motor.IsOnLedge || Motor.IsHolding || Motor.IsLimbClimbing || Motor.IsMantling || Motor.IsVaulting
            || Motor.IsFlipping || Motor.IsHandstanding || Motor.IsWallClimbing || Motor.IsWallRunning) ? 0.07f : 0f;
        Fit((float)delta);
        Lock((float)delta);
        _climb = Mathf.MoveToward(_climb, Motor.IsLimbClimbing ? 1f : 0f, (float)delta * 6f);
        if (Motor.IsLimbClimbing)
        {
            Vector3 right = Vector3.Up.Cross(Motor.ClimbNormal);
            HandIK.Hand On(int limb, float side) => new()
            {
                Target = Motor.Limbs[limb].Point + Motor.ClimbNormal * 0.13f + Vector3.Up * 0.05f, Weight = _climb,
                Joint = right * side * 0.8f + Motor.ClimbNormal * 0.35f + Vector3.Up * 0.4f, // knees out to the sides, clear of the wall
            };
            (Ik.Left, Ik.Right) = (On(2, -1f), On(3, 1f));
            return;
        }
        if (ClimbPhase >= 0f && Motor.IsWallClimbing)
        {
            (Ik.Left, Ik.Right) = (OnWall("LeftFoot", ClimbPhase + 0.05f), OnWall("RightFoot", ClimbPhase + 0.55f));
            return;
        }
        float t = Motor.StepProgress;
        float weight = Motor.IsSteppingUp && Motor.IsHighStep ? Mathf.SmoothStep(0.05f, 0.35f, t) * (1f - Mathf.SmoothStep(0.8f, 1f, t)) : 0f;
        if (Motor.IsTicTac || (Motor.IsVaulting && Motor.Vault == VaultKind.Step))
        {
            // One foot on the wall, or on top of the obstacle
            float v = Motor.VaultProgress;
            _plant = Mathf.MoveToward(_plant, Motor.IsTicTac || v is > 0.1f and < 0.6f ? 1f : 0f, (float)delta * 9f);
            Ik.Left = new HandIK.Hand { Target = Motor.IsTicTac ? Motor.TicTacPoint : Motor.VaultHandPoint + Vector3.Up * AnkleHeight, Weight = _plant };
            Ik.Right = default;
            return;
        }
        _plant = 0f;
        _skid = Mathf.MoveToward(_skid, Motor.IsSkidding && Motor.SkidProgress < 0.8f ? 1f : 0f, (float)delta * 9f);
        if (_skid > 0f && Motor.Body.IsOnFloor() && !Motor.IsSteppingUp)
        {
            _turn = 1f;
            (Ik.Left, Ik.Right) = (Dug(0.4f, 0.12f), Dug(-0.14f, -0.14f));
            return;
        }
        _skid = 0f;
        if (_turn < 1f)
        {
            _turn = Mathf.Min(_turn + (float)delta / _turnTime, 1f);
            float first = _turn / 0.55f, second = (_turn - 0.45f) / 0.55f;
            Ik.Left = Fitted(Stepping(_leftFrom, "LeftFoot", _leftFirst ? first : second), _fitLeft, _tiltLeft);
            Ik.Right = Fitted(Stepping(_rightFrom, "RightFoot", _leftFirst ? second : first), _fitRight, _tiltRight);
            return;
        }
        if (_push > 0f && weight <= 0f)
        {
            // The back foot stays down a moment and shoves off
            float gone = (Motor.Body.GlobalPosition - _pushFrom).Length();
            _push = Motor.IsStarting && Motor.Body.IsOnFloor() ? Mathf.Min(_push, 1f - Mathf.SmoothStep(0.25f, 0.55f, gone)) : Mathf.MoveToward(_push, 0f, (float)delta * 10f);
            Ik.Left = Fitted(default, _fitLeft, _tiltLeft);
            Ik.Right = Fitted(new HandIK.Hand { Target = _pushFrom, Weight = _push }, _fitRight, _tiltRight);
            return;
        }
        if (weight <= 0f)
        {
            (Ik.Left, Ik.Right) = (Fitted(Held(0), _fitLeft, _tiltLeft), Fitted(Held(1), _fitRight, _tiltRight));
            return;
        }
        var foot = new HandIK.Hand { Target = Motor.StepPoint + Vector3.Up * AnkleHeight, Weight = weight };
        (Ik.Left, Ik.Right) = _left ? (foot, default) : (default(HandIK.Hand), foot);
    }
}
