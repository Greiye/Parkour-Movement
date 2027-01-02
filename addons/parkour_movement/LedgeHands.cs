using Godot;

namespace ParkourMovement;

// Plants the hands on the ledge while the motor hangs, stepping them one at a time during a shimmy,
// the right hand on the obstacle during a vault, and both on bars and poles.
public partial class LedgeHands : Node
{
    public ParkourMotor Motor { get; set; }
    public HandIK Ik { get; set; }
    public float HandSpacing { get; set; } = 0.19f;     // each hand from the body's centre line
    public float StepLength { get; set; } = 0.15f;
    public Vector2 WristOffset { get; set; } = new(0.01f, 0.04f); // out from the wall, up from the ledge

    public bool TouchWalls { get; set; } = true;        // a hand goes to a wall close by, when it has nothing else to do
    public bool HandsFree { get; set; } = true;         // set by the host: false while fighting or aiming
    public Vector3 Facing { get; set; }                 // set by the host: which way the body faces, world space
    public float TouchRange { get; set; } = 0.62f;      // from the shoulder

    // Whether that hand is on a wall in passing: 0 left, 1 right
    public bool IsTouching(int hand) => _touch[hand] > 0.5f;

    public float ShoulderGive { get; set; }             // how far a shoulder comes out on a climb over the edge, for arms shorter than the clip's
    public bool RightHandBusy { get; set; }             // holding a weapon up: vault with the left instead
    public float VaultHandSide { get; set; } = 0.35f;   // how far beside the body the vaulting hand lands

    private readonly Vector3[] _from = new Vector3[2], _to = new Vector3[2], _at = new Vector3[2];
    private readonly float[] _t = { 1f, 1f };
    private float _weight, _barWeight, _shake;
    private readonly float[] _poleHand = new float[2];
    private float _lineWas;
    private readonly float[] _touch = new float[2], _slide = { 1f, 1f };
    private readonly Vector3[] _palm = new Vector3[2], _palmFrom = new Vector3[2], _palmTo = new Vector3[2], _palmNormal = new Vector3[2];
    private PhysicsRayQueryParameters3D _ray;

    public override void _Ready()
    {
        Motor.LedgeGrabbed += () => { for (int i = 0; i < 2; i++) { _at[i] = _from[i] = _to[i] = Ideal(i); _t[i] = 1f; } };
        Motor.LedgeLowered += () => { for (int i = 0; i < 2; i++) { _at[i] = _from[i] = _to[i] = Ideal(i); _t[i] = 1f; } };
        Motor.MantleStarted += () => { for (int i = 0; i < 2; i++) { _at[i] = _from[i] = _to[i] = Ideal(i); _t[i] = 1f; } };
        Motor.LedgeJumped += () => { for (int i = 0; i < 2; i++) { _from[i] = _at[i]; _to[i] = Ideal(i); } };
    }

    private Vector3 Edge => Motor.IsMantling ? Motor.MantleEdge : Motor.LedgePoint;
    private Vector3 Normal => Motor.IsMantling ? Motor.MantleNormal : Motor.LedgeNormal;
    private Vector3 Right => Vector3.Up.Cross(Normal).Normalized();

    private Vector3 Ideal(int hand) => Edge + Right * (hand == 0 ? -1f : 1f) * (Motor.HeldHandhold != null ? 0.05f : HandSpacing)
        + Normal * (Motor.HeldHandhold != null ? 0.1f : WristOffset.X) + Vector3.Up * WristOffset.Y;

    public override void _Process(double delta)
    {
        Place((float)delta);
        Ik.Left = Eased(0, Ik.Left, (float)delta);
        Ik.Right = Eased(1, Ik.Right, (float)delta);
    }

    private readonly HandIK.Hand[] _last = new HandIK.Hand[2];

    // A hand never lets go all at once, whatever ended the hold: it comes away with the body over a tenth of a second
    private HandIK.Hand Eased(int hand, HandIK.Hand now, float dt)
    {
        Vector3 body = Motor.Body.GlobalPosition;
        var was = _last[hand];
        float least = was.Weight - 9f * dt;
        if (now.Weight < least && !Motor.IsRagdolling)
        {
            (Vector3 target, float share) = (now.Target, now.Weight / least);
            now = was with { Target = body + was.Target, Weight = least, AimWeight = Mathf.Min(was.AimWeight, least) };
            if (share > 0f) now.Target = now.Target.Lerp(target, share);
        }
        _last[hand] = now with { Target = now.Target - body };
        return now;
    }

    private void Place(float dt)
    {
        float goal = Motor.IsMantling ? 1f - Mathf.SmoothStep(0.45f, 0.7f, Motor.MantleProgress) : Motor.IsLedgeClimbing ? 1f - Mathf.SmoothStep(0.56f, 0.7f, Motor.LedgeProgress) : Motor.IsLowering ? Mathf.SmoothStep(0.3f, 0.44f, Motor.LedgeProgress) : Motor.IsOnLedge ? 1f : 0f;
        _weight = Mathf.MoveToward(_weight, goal, dt * (Motor.IsMantling ? 16f : 9f));

        if (Motor.IsLedgeJumping)
        {
            // The hands lead the body to the next ledge
            for (int i = 0; i < 2; i++) { _at[i] = _from[i].Lerp(_to[i], Mathf.SmoothStep(0.1f, 0.8f, Motor.LedgeProgress)); _t[i] = 1f; }
        }
        else if (Motor.IsHanging) StepHands(dt);

        if (Motor.IsLimbClimbing)
        {
            _barWeight = Mathf.MoveToward(_barWeight, 1f, dt * 7f);
            Vector3 wall = Motor.ClimbNormal, right = Vector3.Up.Cross(wall);
            float shake = 0.012f * Mathf.Clamp(1f - Motor.Grip / 0.3f, 0f, 1f) * Mathf.Sin((_shake += dt) * 57f);
            HandIK.Hand On(int limb, float side)
            {
                var hand = HandIK.Palm(Motor.Limbs[limb].Point + wall * 0.05f + Vector3.Up * (shake - 0.06f), _barWeight, Vector3.Up - wall * 0.35f, -wall, side > 0f);
                hand.Joint = right * side * 0.6f + Vector3.Down * 0.7f + wall * 0.35f;
                hand.Reach = 0.1f;
                return hand;
            }
            (Ik.Left, Ik.Right) = (On(0, -1f), On(1, 1f));
            return;
        }
        if (Motor.IsOnZip || Motor.IsOnPipe)
        {
            // In line along it: still on a zip line, hand over hand along a pipe
            _barWeight = Mathf.MoveToward(_barWeight, Motor.IsClimbingPipe ? 0f : 1f, dt * 10f);
            for (int i = 0; i < 2; i++)
            {
                float goalAt = Motor.IsZipping ? (i == 0 ? 0.14f : -0.1f) : Mathf.Floor((Motor.LineDistance - i * 0.22f) / 0.44f + 0.5f) * 0.44f + i * 0.22f - Motor.LineDistance;
                float held = _poleHand[i] - (Motor.LineDistance - _lineWas);
                _poleHand[i] = _barWeight < 0.2f || Motor.IsZipping ? goalAt : Mathf.MoveToward(held, goalAt, dt * 3f);
            }
            _lineWas = Motor.LineDistance;
            Ik.Left = new HandIK.Hand { Target = Motor.BarPoint + Motor.LineDirection * _poleHand[0], Weight = _barWeight };
            Ik.Right = new HandIK.Hand { Target = Motor.BarPoint + Motor.LineDirection * _poleHand[1], Weight = _barWeight };
            return;
        }
        if (Motor.IsCornerSwinging)
        {
            _barWeight = Mathf.MoveToward(_barWeight, 1f, dt * 9f);
            var hook = new HandIK.Hand { Target = Motor.CornerPoint, Weight = _barWeight };
            (Ik.Left, Ik.Right) = Motor.CornerSide > 0f ? (default(HandIK.Hand), hook) : (hook, default);
            return;
        }
        if (Motor.IsRoping)
        {
            // Along the line, the right hand above the left. Pulled in, the right alone leads
            _barWeight = Mathf.MoveToward(_barWeight, 1f, dt * 9f);
            Vector3 chest = Motor.Body.GlobalPosition + Vector3.Up * 1.3f, way = (Motor.RopeAnchor - chest).Normalized();
            Ik.Right = new HandIK.Hand { Target = chest + way * 0.68f, Weight = _barWeight };
            Ik.Left = Motor.IsRopeSwinging ? new HandIK.Hand { Target = chest + way * 0.5f, Weight = _barWeight } : default;
            return;
        }
        if (Motor.IsOnBar)
        {
            Vector3 right = Motor.SwingForward.Cross(Vector3.Up) * HandSpacing;
            _barWeight = Mathf.MoveToward(_barWeight, 1f, dt * 10f);
            Ik.Left = new HandIK.Hand { Target = Motor.BarPoint - right, Weight = _barWeight };
            Ik.Right = new HandIK.Hand { Target = Motor.BarPoint + right, Weight = _barWeight };
            return;
        }
        if (Motor.IsOnPole)
        {
            // Hand over hand: each holds still on the pole until the body has moved past its reach
            _barWeight = Mathf.MoveToward(_barWeight, 1f, dt * 10f);
            float reach = Motor.BarPoint.Y + 1.7f;
            for (int i = 0; i < 2; i++)
            {
                float y = Mathf.Floor((reach - i * 0.25f) / 0.5f) * 0.5f + i * 0.25f;
                if (_barWeight < 0.2f) _poleHand[i] = y;
                _poleHand[i] = Mathf.MoveToward(_poleHand[i], y, dt * 4f);
            }
            Vector3 near = -Motor.SwingForward * 0.05f;
            Ik.Left = new HandIK.Hand { Target = Motor.BarPoint with { Y = _poleHand[0] } + near, Weight = _barWeight };
            Ik.Right = new HandIK.Hand { Target = Motor.BarPoint with { Y = _poleHand[1] } + near, Weight = _barWeight };
            return;
        }
        _barWeight = 0f;

        _climb = Mathf.MoveToward(_climb, Motor.IsWallClimbing && ClimbPhase >= 0f ? 1f : 0f, dt * 9f);
        if (Motor.IsWallClimbing && ClimbPhase >= 0f)
        {
            (Ik.Left, Ik.Right) = (Climbing(0), RightHandBusy ? default : Climbing(1));
            return;
        }
        if (Motor.IsBracing)
        {
            // Both palms on the wall, taking the weight, then pushing off
            float t = Motor.BraceProgress, on = Mathf.SmoothStep(0f, 0.15f, t) * (1f - Mathf.SmoothStep(0.7f, 1f, t));
            Vector3 apart = Vector3.Up.Cross(Motor.BraceNormal) * 0.2f, palm = Motor.BracePoint + Motor.BraceNormal * 0.07f;
            Ik.Left = new HandIK.Hand { Target = palm - apart, Weight = on };
            Ik.Right = RightHandBusy ? default : new HandIK.Hand { Target = palm + apart, Weight = on };
            return;
        }
        if (Motor.IsVaulting)
        {
            Vector3 side = Motor.VaultDirection.Cross(Vector3.Up);
            bool left = RightHandBusy || Motor.VaultSide < 0f;
            float hold = Mathf.SmoothStep(0.05f, 0.25f, Motor.VaultProgress) * (1f - Mathf.SmoothStep(0.55f, 0.75f, Motor.VaultProgress));
            if (Motor.Vault == VaultKind.Speed)
            {
                // Down ahead of the body, flat on the top, and it stays there until the body has gone by
                hold = Mathf.SmoothStep(0.12f, 0.32f, Motor.VaultProgress) * (1f - Mathf.SmoothStep(0.62f, 0.8f, Motor.VaultProgress));
                Vector3 fingers = (Motor.VaultDirection + side * (left ? -0.6f : 0.6f)).Normalized();
                var flat = HandIK.Palm(Motor.VaultHandPoint + side * (left ? -VaultHandSide : VaultHandSide) + Vector3.Up * 0.05f, hold, fingers, Vector3.Down, !left);
                flat.Joint = side * (left ? -0.4f : 0.4f) - Motor.VaultDirection + Vector3.Up * 0.2f;     // the elbow gives backward, not into the wall
                (Ik.Left, Ik.Right) = left ? (flat, default) : (default(HandIK.Hand), flat);
                return;
            }
            var plant = new HandIK.Hand { Target = Motor.VaultHandPoint + side * (left ? -VaultHandSide : VaultHandSide) + Vector3.Up * 0.05f, Weight = Motor.IsVaultFlip ? 0f : hold };
            if (Motor.Vault is VaultKind.Kong or VaultKind.Handspring)
            {
                Vector3 apart = side * 0.2f, on = Motor.VaultHandPoint + Vector3.Up * 0.05f;
                if (Motor.Vault == VaultKind.Handspring) plant.Weight = Mathf.SmoothStep(1.5f, 2.3f, Motor.VaultTurn) * (1f - Mathf.SmoothStep(3.6f, 4.2f, Motor.VaultTurn));
                (Ik.Left, Ik.Right) = (plant with { Target = on - apart }, RightHandBusy ? default : plant with { Target = on + apart });
                return;
            }
            (Ik.Left, Ik.Right) = left ? (plant, default) : (default(HandIK.Hand), plant);
            return;
        }

        if (Motor.IsFlipping && Motor.Flip == FlipKind.WallSpin)
        {
            // Upside down and facing the wall, so left and right are swapped
            Vector3 side = Motor.WallNormal.Cross(Vector3.Up) * HandSpacing;
            float hold = Mathf.SmoothStep(0.15f, 0.35f, Motor.FlipProgress) * (1f - Mathf.SmoothStep(0.6f, 0.8f, Motor.FlipProgress));
            Ik.Left = new HandIK.Hand { Target = Motor.SpinHandPoint - side, Weight = hold };
            Ik.Right = new HandIK.Hand { Target = Motor.SpinHandPoint + side, Weight = hold };
            return;
        }

        if (Motor.IsHandstanding || Motor.IsOverHands || Motor.IsFlipping && Motor.Flip == FlipKind.Handspring)
        {
            HandIK.Hand On(int hand)
            {
                Vector3 fingers = Motor.HandFingers;
                var pose = HandIK.Palm(Motor.HandPoint(hand) + Vector3.Up * 0.05f - fingers * 0.05f, Motor.HandHold(hand), fingers, Vector3.Down, hand == 1);
                pose.Reach = 0.1f;
                return pose;
            }
            (Ik.Left, Ik.Right) = (On(0), On(1));
            return;
        }

        // Failing hands tremble
        _shake += dt;
        float tremble = Motor.IsHanging ? 0.012f * Mathf.Clamp(1f - Motor.Grip / 0.3f, 0f, 1f) : 0f;
        (Ik.Left, Ik.Right) = (Gripping(0, tremble * Mathf.Sin(_shake * 61f)), Gripping(1, tremble * Mathf.Sin(_shake * 53f)));
        for (int i = 0; i < 2; i++) Touch(i, dt);
    }

    // Laid over the edge, fingers in along the top and palm down on it
    private HandIK.Hand Gripping(int hand, float shake)
    {
        if (_weight <= 0f) return new HandIK.Hand { Target = _at[hand] };
        var pose = HandIK.Palm(_at[hand] + Vector3.Up * shake, _weight, (-Normal + Vector3.Up * 0.15f).Normalized(), (Vector3.Down - Normal * 0.15f).Normalized(), hand == 1);
        if (Motor.IsLedgeClimbing || Motor.IsLowering) pose.Reach = ShoulderGive;
        return pose;
    }

    public float ClimbPhase { get; set; } = -1f;    // set by the host while running up a wall: 0..1 through two steps
    private float _climb;
    private readonly bool[] _pressing = new bool[2];

    // Running up a wall: each palm presses while the opposite foot pushes, stays where it is as the body goes past, then goes up for the next
    private HandIK.Hand Climbing(int hand)
    {
        Vector3 wall = Motor.WallNormal, right = Vector3.Up.Cross(wall);
        float t = Mathf.PosMod(ClimbPhase + (hand == 1 ? 0f : 0.5f), 1f), lift = Mathf.Clamp((t - 0.5f) / 0.5f, 0f, 1f);
        Vector3 from = Motor.Body.GlobalPosition + Vector3.Up * 1.65f + right * (hand == 0 ? -0.2f : 0.2f);
        _ray ??= new PhysicsRayQueryParameters3D { Exclude = new Godot.Collections.Array<Rid> { Motor.Body.GetRid() } };
        (_ray.From, _ray.To, _ray.CollisionMask) = (from + wall * 0.2f, from - wall * 1f, Motor.WorldMask);
        using var hit = Motor.Body.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        Vector3 next = hit.Count > 0 ? hit[RayHit.Position].AsVector3() : _palm[hand] with { Y = from.Y };
        if (hit.Count == 0 && _climb <= 0.2f) return default; // over the top already
        bool pressing = t < 0.5f;
        if (_climb <= 0.2f || (pressing && !_pressing[hand])) _palm[hand] = next;
        _pressing[hand] = pressing;
        _palm[hand].Y = Mathf.Max(_palm[hand].Y, Motor.Body.GlobalPosition.Y + 1.15f); // left behind by a fast climb, it slides
        Vector3 at = pressing ? _palm[hand] : _palm[hand].Lerp(next, Mathf.SmoothStep(0f, 1f, lift)) + wall * 0.1f * Mathf.Sin(lift * Mathf.Pi);
        var pose = HandIK.Palm(at + wall * 0.045f, _climb, Vector3.Up, -wall, hand == 1);
        pose.Reach = 0.1f;
        pose.Joint = Vector3.Down + right * (hand == 0 ? -0.5f : 0.5f) + wall * 0.3f;
        return pose;
    }

    // Standing or walking by a wall, the near hand rests on it, and is moved along a hand's reach at a time
    private void Touch(int hand, float dt)
    {
        Vector3 v = Motor.Body.Velocity with { Y = 0f }, facing = Facing with { Y = 0f };
        bool free = TouchWalls && HandsFree && _weight <= 0f && !(hand == 1 && RightHandBusy) && facing != Vector3.Zero && Motor.Body.IsOnFloor() && Motor.FreeToAct
            && !Motor.IsSkidding && v.Length() < Motor.ScaleGroundSpeed(4f);
        Vector3 point = default, normal = default;
        if (free) free = WallBy(hand, facing.Normalized(), out point, out normal);
        _touch[hand] = Mathf.MoveToward(_touch[hand], free ? 1f : 0f, dt * (free ? 4.5f : 6f));
        if (_touch[hand] <= 0f) { _slide[hand] = 1f; return; }
        if (!free) _palm[hand] += Motor.Body.Velocity * dt; // let go: comes along with the body, however fast that leaves
        if (free)
        {
            Vector3 lead = v * 0.12f;
            if (_touch[hand] <= dt * 4.6f) _palm[hand] = _palmTo[hand] = point;
            else if (_slide[hand] >= 1f && _palm[hand].DistanceTo(point) > 0.24f) (_palmFrom[hand], _palmTo[hand], _slide[hand]) = (_palm[hand], point + lead - normal * lead.Dot(normal), 0f);
            _palmNormal[hand] = normal;
        }
        if (_slide[hand] < 1f)
        {
            _slide[hand] = Mathf.Min(1f, _slide[hand] + dt / 0.24f);
            _palm[hand] = _palmFrom[hand].Lerp(_palmTo[hand], Mathf.SmoothStep(0f, 1f, _slide[hand])) + _palmNormal[hand] * 0.06f * Mathf.Sin(_slide[hand] * Mathf.Pi);
        }
        Vector3 wall = _palmNormal[hand], along = facing.Normalized() - wall * facing.Normalized().Dot(wall);
        float weight = Mathf.SmoothStep(0f, 1f, _touch[hand]);
        var pose = HandIK.Palm(_palm[hand] + wall * 0.045f, weight, (Vector3.Up + along * 0.7f).Normalized(), -wall, hand == 1);
        pose.Joint = Vector3.Down + wall * 0.3f - facing.Normalized() * 0.3f;
        if (_weight > 0f)
        {
            // Off the wall and onto the edge in one reach
            Vector3 edge = (hand == 0 ? Ik.Left : Ik.Right).Target;
            (pose.Target, pose.Weight, pose.AimWeight) = (pose.Target.Lerp(edge, _weight), Mathf.Lerp(weight, 1f, _weight), weight * (1f - _weight));
        }
        if (hand == 0) Ik.Left = pose; else Ik.Right = pose;
    }

    // The nearest wall beside or ahead of a shoulder. Straight ahead only one hand goes up.
    private bool WallBy(int hand, Vector3 facing, out Vector3 point, out Vector3 normal)
    {
        (point, normal) = (default, default);
        Vector3 out_ = facing.Cross(Vector3.Up) * (hand == 0 ? -1f : 1f);
        Vector3 shoulder = Motor.Body.GlobalPosition + Vector3.Up * (Motor.IsCrouching ? 0.75f : 1.32f) + out_ * 0.16f;
        float nearest = float.MaxValue;
        foreach (Vector3 way in new[] { out_ + facing * 0.45f, out_ * 0.35f + facing, facing })
        {
            if (hand == 0 && way == facing) continue;
            _ray ??= new PhysicsRayQueryParameters3D { Exclude = new Godot.Collections.Array<Rid> { Motor.Body.GetRid() } };
            (_ray.From, _ray.To, _ray.CollisionMask) = (shoulder, shoulder + way.Normalized() * TouchRange, Motor.WorldMask);
            using var hit = Motor.Body.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
            if (hit.Count == 0) continue;
            Vector3 at = hit[RayHit.Position].AsVector3(), n = hit[RayHit.Normal].AsVector3();
            if (Mathf.Abs(n.Y) > 0.3f || at.DistanceTo(shoulder) >= nearest) continue;
            (point, normal, nearest) = (at, n, at.DistanceTo(shoulder));
        }
        return nearest < float.MaxValue;
    }

    private void StepHands(float dt)
    {
        if (_t[0] >= 1f && _t[1] >= 1f)
        {
            float e0 = _at[0].DistanceTo(Ideal(0)), e1 = _at[1].DistanceTo(Ideal(1));
            int hand = e0 > e1 ? 0 : 1;
            float limit = Motor.ShimmyDirection != 0f ? StepLength * 0.6f : 0.03f;
            if (Mathf.Max(e0, e1) > limit)
            {
                _from[hand] = _at[hand];
                _to[hand] = Ideal(hand) + Right * Motor.ShimmyDirection * StepLength;
                _t[hand] = 0f;
            }
        }
        for (int i = 0; i < 2; i++)
        {
            if (_t[i] >= 1f) continue;
            _t[i] = Mathf.Min(1f, _t[i] + dt / Motor.ScaleDuration(0.16f));
            _at[i] = _from[i].Lerp(_to[i], _t[i]) + Vector3.Up * 0.07f * Mathf.Sin(_t[i] * Mathf.Pi);
        }
    }
}
