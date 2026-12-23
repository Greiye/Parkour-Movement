using Godot;

namespace ParkourMovement;

// Plants the leading foot on top of the block during a step up. Ik is a second HandIK, given the leg bones.
public partial class StepFeet : Node
{
    public ParkourMotor Motor { get; set; }
    public HandIK Ik { get; set; }
    public float AnkleHeight { get; set; } = 0.1f;

    public static HandIK LegIk() => new() { LeftBones = new[] { "LeftUpLeg", "LeftLeg", "LeftFoot" }, RightBones = new[] { "RightUpLeg", "RightLeg", "RightFoot" } };

    private bool _left;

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
        var foot = new HandIK.Hand { Target = Motor.StepPoint + Vector3.Up * AnkleHeight, Weight = weight };
        (Ik.Left, Ik.Right) = _left ? (foot, default) : (default(HandIK.Hand), foot);
    }
}
