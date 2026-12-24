using Godot;

namespace ParkourClasses;

// Jerking about whoever is held: a flick of the right stick, or of the mouse with its middle button held. Pushed slowly, the stick turns the camera as ever.
public partial class GrapplerKit
{
    private const string Jerking = "grap_jerk";
    private const float FlickTime = 0.13f, FlickSweep = 45f, JerkCost = 6f;      // seconds from the middle to the edge, and pixels

    private float _pushing, _ours;      // how long the stick has been on its way out, and how long the camera leaves it alone
    private bool _spent;                // back to the middle before the next
    private Vector2 _sweep;

    public override bool ClaimsFlick => Holding;
    public override bool TakesLook => Host.Pad == null && Holding && (_ours > 0f || Input.IsActionPressed(Jerking));

    private void Flicks(float dt)
    {
        _ours = Mathf.Max(0f, _ours - dt);
        _sweep *= Mathf.Exp(-12f * dt);
        Vector2 stick = Host.LookStick;
        if (stick.Length() < 0.3f) { (_pushing, _spent) = (0f, false); return; }
        _pushing += dt;
        if (_spent || stick.Length() < 0.85f) return;
        _spent = true;
        if (_pushing <= FlickTime && Jerk(stick)) _ours = 0.35f;
    }

    public override void Swept(Vector2 by)
    {
        if (!Holding || !Hold.CanYank) { _sweep = Vector2.Zero; return; }
        if ((_sweep += by).Length() < FlickSweep) return;
        Jerk(_sweep);
        _sweep = Vector2.Zero;
    }

    // As seen from behind: up is away
    private bool Jerk(Vector2 flick)
    {
        if (!Hold.CanYank || _slamIn > 0f || !Self.Spend(JerkCost)) return false;
        Vector3 ahead = Self.Facing, way = (ahead.Cross(Vector3.Up) * flick.X - ahead * flick.Y).Normalized();
        Host.Motor.TryDodgeStep(way, 0.8f * Hold.Haul, 0.22f);
        return Hold.Yank(way);
    }

    // Who the grab button would take hold of this moment, and by what. Null when it would close on nothing
    public (Combatant Foe, BodyPart Part)? Grabbable
    {
        get
        {
            if (Holding || _elbow || !Host.CanAct || Self.Guarding) return null;
            if (High) return InGrasp(Grab, AimedPart);
            if (_dodged > 0f) return InGrasp(RockBottom, BodyPart.Torso);
            if (Host.Running && Self.Body.IsOnFloor()) return Self.CanSpend(TackleCost) ? InGrasp(RunningTackle, BodyPart.Torso) : null;
            if (Downed() is { } down) return (down, AimedPart == BodyPart.Ankles ? BodyPart.Ankles : BodyPart.Torso);
            return InGrasp(Grab, AimedPart);
        }
    }

    private (Combatant, BodyPart)? InGrasp(Strike strike, BodyPart part)
    {
        foreach (var foe in Striker.Reached(strike)) if (foe.Invulnerable <= strike.WindUp && Hold.CanTake(foe)) return (foe, part);
        return null;
    }
}
