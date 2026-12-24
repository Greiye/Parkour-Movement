using Godot;
using ParkourMovement;

// How a body goes over in the motor's flips: the clip its limbs follow, and how far round it is. For anyone with a motor.
public static class FlipPose
{
    public static (string Clip, float From, float To, float Blend) Of(ParkourMotor motor, bool tucked = false)
    {
        string side = motor.Flip is FlipKind.CartLeft or FlipKind.SideLeft ? "_left" : "_right";
        return motor.Flip switch
        {
            FlipKind.Front => ("backflip", 1.12f, 0f, 0.08f),    // reversed; from the very last frame it wouldn't play
            FlipKind.Back => ("backflip", 0f, 1.15f, 0.08f),
            FlipKind.Flyaway => ("backflip", 0.1f, 1.15f, 0.15f),
            FlipKind.RoundOff => ("round_off", 0f, 0.99f, 0.08f),
            FlipKind.WallSpin => ("wall_spin", 0f, 0.99f, 0.08f),
            FlipKind.CartLeft or FlipKind.CartRight => ((motor.IsCartwheelKick ? "cartwheel_kick" : !motor.OnOneHand ? "cartwheel" : motor.HandSide == (motor.Flip == FlipKind.CartRight) ? "cartwheel_near" : "cartwheel_far") + side, 0f, 0.99f, 0.12f),
            FlipKind.Webster => ("webster", 0f, 0.99f, 0.12f),
            FlipKind.Handspring => ("handspring", 0f, 0.99f, 0.12f),
            FlipKind.KongSpring => ("handspring", 0.2f, 0.99f, 0.2f),
            FlipKind.KipUp => ("kip_up", 0f, 0.99f, 0.08f),
            _ => ((tucked ? "side_aerial_tuck" : "side_aerial") + side, 0f, 0.99f, 0.08f),
        };
    }

    // The same body, turned over about the hips. The clips of straight front and back flips turn by themselves
    public static Transform3D Turned(ParkourMotor motor, Transform3D body)
    {
        if (!motor.IsFlipping || motor.Flip is FlipKind.Front or FlipKind.Back or FlipKind.Flyaway or FlipKind.KipUp or FlipKind.WallSpin) return body;
        float t = motor.FlipProgress, turn = motor.Flip switch { FlipKind.SideLeft or FlipKind.SideRight => Mathf.Tau * t * t * (3f - 2f * t), FlipKind.RoundOff => Mathf.Tau * t, _ => motor.GymTurn };
        Vector3 heading = motor.Flip switch { FlipKind.SideLeft => -motor.FlipFacing.Cross(Vector3.Up), FlipKind.SideRight => motor.FlipFacing.Cross(Vector3.Up), _ => motor.GymHeading };
        var over = new Basis(Vector3.Up.Cross(heading).Normalized(), turn) * new Basis(Vector3.Up, Mathf.Atan2(motor.FlipFacing.X, motor.FlipFacing.Z));
        return new(over, body.Origin + (Vector3.Up - over.Y) * 0.95f);
    }
}
