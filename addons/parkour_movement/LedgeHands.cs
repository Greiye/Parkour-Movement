using Godot;

namespace ParkourMovement;

// Plants the hands on the ledge while the motor hangs, stepping them one at a time during a shimmy,
// and the right hand on the obstacle during a vault.
public partial class LedgeHands : Node
{
    public ParkourMotor Motor { get; set; }
    public HandIK Ik { get; set; }
    public float HandSpacing { get; set; } = 0.19f;     // each hand from the body's centre line
    public float StepLength { get; set; } = 0.15f;
    public Vector2 WristOffset { get; set; } = new(0.03f, 0.03f); // out from the wall, up from the ledge

    public float VaultHandSide { get; set; } = 0.35f;   // how far beside the body the vaulting hand lands

    private readonly Vector3[] _from = new Vector3[2], _to = new Vector3[2], _at = new Vector3[2];
    private readonly float[] _t = { 1f, 1f };
    private float _weight;

    public override void _Ready()
    {
        Motor.LedgeGrabbed += () => { for (int i = 0; i < 2; i++) { _at[i] = _from[i] = _to[i] = Ideal(i); _t[i] = 1f; } };
        Motor.LedgeJumped += () => { for (int i = 0; i < 2; i++) { _from[i] = _at[i]; _to[i] = Ideal(i); } };
    }

    private Vector3 Right => Vector3.Up.Cross(Motor.LedgeNormal).Normalized();

    private Vector3 Ideal(int hand) => Motor.LedgePoint + Right * (hand == 0 ? -HandSpacing : HandSpacing)
        + Motor.LedgeNormal * WristOffset.X + Vector3.Up * WristOffset.Y;

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        float goal = Motor.IsLedgeClimbing ? Mathf.Clamp(1f - Motor.LedgeProgress / 0.3f, 0f, 1f) : Motor.IsOnLedge ? 1f : 0f;
        _weight = Mathf.MoveToward(_weight, goal, dt * 9f);

        if (Motor.IsLedgeJumping)
        {
            // The hands lead the body to the next ledge
            for (int i = 0; i < 2; i++) { _at[i] = _from[i].Lerp(_to[i], Mathf.SmoothStep(0.1f, 0.8f, Motor.LedgeProgress)); _t[i] = 1f; }
        }
        else if (Motor.IsHanging) StepHands(dt);

        if (Motor.IsVaulting)
        {
            Vector3 side = Motor.VaultDirection.Cross(Vector3.Up);
            float hold = Mathf.SmoothStep(0.05f, 0.25f, Motor.VaultProgress) * (1f - Mathf.SmoothStep(0.55f, 0.75f, Motor.VaultProgress));
            Ik.Left = default;
            Ik.Right = new HandIK.Hand { Target = Motor.VaultHandPoint + side * VaultHandSide + Vector3.Up * 0.05f, Weight = Motor.IsVaultFlip ? 0f : hold };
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

        Ik.Left = new HandIK.Hand { Target = _at[0], Weight = _weight };
        Ik.Right = new HandIK.Hand { Target = _at[1], Weight = _weight };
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
            _t[i] = Mathf.Min(1f, _t[i] + dt / (0.16f * Motor.Row.ManeuverTime));
            _at[i] = _from[i].Lerp(_to[i], _t[i]) + Vector3.Up * 0.07f * Mathf.Sin(_t[i] * Mathf.Pi);
        }
    }
}
