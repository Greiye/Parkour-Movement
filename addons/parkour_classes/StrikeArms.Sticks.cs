using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Both arms while there is a stick in each: held ready, crossed to block, and swung. A stick stands up out of the fist rather than along
// the forearm, so the wrist is turned for where the stick should point.
public partial class StrikeArms
{
    public const float StickTilt = 35f;     // degrees between the hand and the stick in it. KitProps holds it to this
    private readonly (Vector3 At, Vector3 Way)[] _stick = new (Vector3, Vector3)[2];    // arm's lengths from the shoulder, and which way it points: right, up, ahead
    private float _sticks;
    private bool _backhand;
    private Strike _swung;

    // True while the sticks have the arms
    private bool PoseSticks(float dt)
    {
        bool out_ = Classes.InCombat && Classes.Disarmed <= 0f && !Classes.Sword.Drawn && Classes.Self is { IsAlive: true, HeldBy: null } && Classes.Kit.Prop == KitProp.Sticks;
        var strike = Classes.Striker.Current is { Weapon: ParkourWeapons.WeaponFamiliarity.Sticks } s ? s : null;
        bool up = out_ && !Classes.Motor.IsRolling && (Classes.KitHasButtons || strike is { Moving: true });
        if (_sticks <= 0f && !up) return false;
        _sticks = Mathf.MoveToward(_sticks, up ? 1f : 0f, dt * 8f);
        if (strike != null && !ReferenceEquals(strike, _swung)) _backhand = !_backhand && Classes.Kit.InHand is StickFighterKit { Tempo: > 2 };
        _swung = strike;

        Vector3 ahead = Classes.Self.Facing, right = ahead.Cross(Vector3.Up);
        for (int side = 0; side < 2; side++)
        {
            var (at, way) = strike != null ? Swing(strike, side) : Rest(side);
            // A swing is followed exactly, the way back to rest is eased
            float ease = strike != null ? 1f - Mathf.Exp(-45f * dt) : 1f - Mathf.Exp(-16f * dt);
            if (_stick[side].Way == Vector3.Zero) _stick[side] = (at, way);
            _stick[side] = (_stick[side].At.Lerp(at, ease), _stick[side].Way.Lerp(way, ease).Normalized());
            Vector3 World(Vector3 v) => right * v.X * (side == 0 ? -1f : 1f) + Vector3.Up * v.Y + ahead * v.Z;     // out to that hand's own side
            Set(side, Gripping(Shoulder(side) + World(_stick[side].At) * _arm, World(_stick[side].Way).Normalized(), ahead));
        }
        return true;
    }

    private HandIK.Hand Gripping(Vector3 at, Vector3 way, Vector3 ahead)
    {
        Vector3 thumb = Vector3.Up - ahead * 0.25f;
        thumb = (thumb - way * way.Dot(thumb)).Normalized();
        float tilt = Mathf.DegToRad(StickTilt);
        return new HandIK.Hand { Target = at, Weight = _sticks, AimWeight = _sticks, Aim = way * Mathf.Cos(tilt) - thumb * Mathf.Sin(tilt), Up = way * Mathf.Sin(tilt) + thumb * Mathf.Cos(tilt) };
    }

    // x is out to the side, y up, z ahead
    private (Vector3, Vector3) Rest(int side)
    {
        if (Classes.Self.Guarding || Classes.Self.Parrying > 0f) return (new(-0.12f, 0.02f + side * 0.08f, 0.62f + side * 0.06f), new Vector3(-0.75f, 0.65f, 0.15f));
        return side == 0 ? (new(-0.02f, -0.18f, 0.6f), new Vector3(-0.15f, 0.8f, 0.45f)) : (new(0.12f, -0.12f, 0.42f), new Vector3(0.05f, 0.85f, 0.3f));
    }

    private (Vector3, Vector3) Swing(Strike strike, int side)
    {
        float time = Classes.Striker.Progress * (strike.WindUp + strike.Recover);
        float swing = strike.WindUp > 0f ? Mathf.Clamp(time / strike.WindUp, 0f, 1f) : 1f, after = Mathf.Clamp((time - strike.WindUp) / Mathf.Max(strike.Recover, 0.01f), 0f, 1f);
        bool both = strike.Whole, low = strike.On == Wounds.Legs;
        if (!both && side != (strike.Left ? 0 : 1)) return Rest(side);
        (Vector3 At, Vector3 Way) from, hit, past;
        if (strike.Arc >= 6.2f && strike.Only == null)
        {
            // Crossed at the chest, then flung wide
            from = (new(-0.45f, 0.05f, 0.45f), new(-0.9f, 0.2f, 0.2f));
            hit = (new(0.45f, 0.05f, 0.8f), new(0.5f, 0.05f, 0.85f));
            past = (new(0.9f, 0.05f, 0.05f), new(0.85f, 0.05f, -0.5f));
        }
        else if (both && strike.Unblockable)
        {
            // The weapon hand between the two: one stick over it, one under, and round
            from = (new(0.25f, side == 0 ? -0.35f : 0.35f, 0.4f), new(0.3f, side == 0 ? -0.2f : 0.9f, 0.4f));
            hit = (new(-0.1f, side == 0 ? -0.1f : 0.1f, 0.8f), new(-0.5f, side == 0 ? 0.3f : -0.3f, 0.8f));
            past = (new(side == 0 ? 0.6f : -0.4f, side == 0 ? 0.45f : -0.45f, 0.5f), new(side == 0 ? 0.7f : -0.8f, side == 0 ? 0.6f : -0.5f, 0.2f));
        }
        else if (both)
        {
            from = (new(0.1f, 0.75f, -0.05f), new(0.1f, 0.6f, -0.75f));
            hit = (new(-0.08f, 0.05f, 0.88f), new(-0.05f, 0.1f, 1f));
            past = (new(-0.05f, -0.45f, 0.65f), new(-0.1f, -0.6f, 0.75f));
        }
        else if (low)
        {
            from = (new(0.55f, 0.1f, 0.15f), new(0.7f, 0.5f, -0.4f));
            hit = (new(0f, -0.62f, 0.68f), new(-0.05f, -0.6f, 0.8f));
            past = (new(-0.5f, -0.55f, 0.45f), new(-0.85f, -0.3f, 0.3f));
        }
        else if (_backhand)
        {
            from = (new(-0.55f, 0.2f, 0.3f), new(-0.8f, 0.55f, -0.2f));
            hit = (new(-0.05f, 0f, 0.9f), new(0f, 0.15f, 1f));
            past = (new(0.6f, -0.15f, 0.55f), new(0.9f, 0f, 0.35f));
        }
        else
        {
            from = (new(0.5f, 0.45f, 0.05f), new(0.5f, 0.65f, -0.55f));
            hit = (new(-0.05f, 0.02f, 0.9f), new(-0.05f, 0.2f, 1f));
            past = (new(-0.6f, -0.3f, 0.5f), new(-0.9f, -0.25f, 0.3f));
        }
        // A third of the wind-up goes back, the rest comes through
        float s = Mathf.SmoothStep(0.33f, 1f, swing), p = Mathf.SmoothStep(0f, 0.55f, after);
        Vector3 at = after > 0f ? hit.At.Lerp(past.At, p) : from.At.Lerp(hit.At, s), way = after > 0f ? hit.Way.Normalized().Slerp(past.Way.Normalized(), p) : from.Way.Normalized().Slerp(hit.Way.Normalized(), s);
        if (after <= 0.6f) return (at, way);
        var (home, held) = Rest(side);
        float back = Mathf.SmoothStep(0.6f, 1f, after);
        return (at.Lerp(home, back), way.Normalized().Slerp(held.Normalized(), back));
    }
}
