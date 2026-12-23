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
    public Vector2 WristOffset { get; set; } = new(0.03f, 0.03f); // out from the wall, up from the ledge

    public bool RightHandBusy { get; set; }             // holding a weapon up: vault with the left instead
    public float VaultHandSide { get; set; } = 0.35f;   // how far beside the body the vaulting hand lands

    private readonly Vector3[] _from = new Vector3[2], _to = new Vector3[2], _at = new Vector3[2];
    private readonly float[] _t = { 1f, 1f };
    private float _weight, _barWeight, _shake;
    private readonly float[] _poleHand = new float[2];

    public override void _Ready()
    {
        Motor.LedgeGrabbed += () => { for (int i = 0; i < 2; i++) { _at[i] = _from[i] = _to[i] = Ideal(i); _t[i] = 1f; } };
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
        float dt = (float)delta;
        float goal = Motor.IsMantling ? 1f - Mathf.SmoothStep(0.45f, 0.7f, Motor.MantleProgress) : Motor.IsLedgeClimbing ? Mathf.Clamp(1f - Motor.LedgeProgress / 0.3f, 0f, 1f) : Motor.IsOnLedge ? 1f : 0f;
        _weight = Mathf.MoveToward(_weight, goal, dt * (Motor.IsMantling ? 16f : 9f));

        if (Motor.IsLedgeJumping)
        {
            // The hands lead the body to the next ledge
            for (int i = 0; i < 2; i++) { _at[i] = _from[i].Lerp(_to[i], Mathf.SmoothStep(0.1f, 0.8f, Motor.LedgeProgress)); _t[i] = 1f; }
        }
        else if (Motor.IsHanging) StepHands(dt);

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

        if (Motor.IsVaulting)
        {
            Vector3 side = Motor.VaultDirection.Cross(Vector3.Up);
            float hold = Mathf.SmoothStep(0.05f, 0.25f, Motor.VaultProgress) * (1f - Mathf.SmoothStep(0.55f, 0.75f, Motor.VaultProgress));
            var plant = new HandIK.Hand { Target = Motor.VaultHandPoint + side * (RightHandBusy ? -VaultHandSide : VaultHandSide) + Vector3.Up * 0.05f, Weight = Motor.IsVaultFlip ? 0f : hold };
            (Ik.Left, Ik.Right) = RightHandBusy ? (plant, default) : (default(HandIK.Hand), plant);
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

        // Failing hands tremble
        _shake += dt;
        float tremble = Motor.IsHanging ? 0.012f * Mathf.Clamp(1f - Motor.Grip / 0.3f, 0f, 1f) : 0f;
        Ik.Left = new HandIK.Hand { Target = _at[0] + Vector3.Up * tremble * Mathf.Sin(_shake * 61f), Weight = _weight };
        Ik.Right = new HandIK.Hand { Target = _at[1] + Vector3.Up * tremble * Mathf.Sin(_shake * 53f), Weight = _weight };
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
