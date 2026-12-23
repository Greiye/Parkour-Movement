using Godot;

namespace ParkourMovement;

// Plants the feet: on top of the block during a step up, dug in ahead during a skid, and one after the other in a turn on the spot. Ik is a second HandIK, given the leg bones.
public partial class StepFeet : Node
{
    public ParkourMotor Motor { get; set; }
    public HandIK Ik { get; set; }
    public float AnkleHeight { get; set; } = 0.1f;

    public static HandIK LegIk() => new() { LeftBones = new[] { "LeftUpLeg", "LeftLeg", "LeftFoot" }, RightBones = new[] { "RightUpLeg", "RightLeg", "RightFoot" } };

    private bool _left;
    private float _plant, _skid;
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

    private Vector3 Ankle(string name)
    {
        var sk = Ik.GetSkeleton();
        for (int i = 0; i < sk.GetBoneCount(); i++)
            if (sk.GetBoneName(i).EndsWith(name)) return sk.GlobalTransform * sk.GetBoneGlobalPose(i).Origin;
        return sk.GlobalPosition;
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

    public override void _Ready() => Motor.SteppedUp += () =>
    {
        // Whichever foot is already further forward leads
        var sk = Ik.GetSkeleton();
        Vector3 ahead = Motor.StepPoint - Motor.Body.GlobalPosition;
        float Reach(string name)
        {
            for (int i = 0; i < sk.GetBoneCount(); i++)
                if (sk.GetBoneName(i).EndsWith(name)) return (sk.GlobalTransform * sk.GetBoneGlobalPose(i).Origin).Dot(ahead);
            return 0f;
        }
        _left = Reach("LeftFoot") > Reach("RightFoot");
    };

    public override void _Process(double delta)
    {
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
            (Ik.Left, Ik.Right) = (Dug(0.5f, 0.12f), Dug(0.02f, -0.14f));
            return;
        }
        _skid = 0f;
        if (_turn < 1f)
        {
            _turn = Mathf.Min(_turn + (float)delta / _turnTime, 1f);
            float first = _turn / 0.55f, second = (_turn - 0.45f) / 0.55f;
            Ik.Left = Stepping(_leftFrom, "LeftFoot", _leftFirst ? first : second);
            Ik.Right = Stepping(_rightFrom, "RightFoot", _leftFirst ? second : first);
            return;
        }
        var foot = new HandIK.Hand { Target = Motor.StepPoint + Vector3.Up * AnkleHeight, Weight = weight };
        (Ik.Left, Ik.Right) = _left ? (foot, default) : (default(HandIK.Hand), foot);
    }
}
