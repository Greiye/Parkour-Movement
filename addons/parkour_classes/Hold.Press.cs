using System;
using Godot;

namespace ParkourClasses;

// What the holder has someone up against
public enum Against { None, Wall, Edge }

// Leaning on whoever is held: against a wall by the collar, out over a drop, as a shield, shaken until they give in, or face first into a table.
public partial class Hold
{
    [Export] public float ShakeTime { get; set; } = 2.4f;           // until they give in: sooner on a wall, twice as soon over a drop
    [Export] public float EdgeDrop { get; set; } = 2.2f;            // deep enough to hang someone over

    public Against Pressed { get; private set; }
    public Against Near { get; private set; }                       // what pinning them now would press them against
    public bool Shielding { get; set; }                             // held from behind, and blows from ahead are theirs
    public bool Shaking { get; set; }
    public float Fear { get; private set; }                         // at 1 they lose their weapon, or give up without one
    public Vector3? Grip { get; private set; }                      // their collar, where it isn't at arm's length
    public float FreeHand { get; set; }                             // seconds in which the right hand has let go of them

    public event Action<Against> Pinned;
    public event Action<Combatant> Cracked;

    private const float SmashTime = 0.6f, SmashAt = 0.7f, StepUp = 0.9f;       // the last is how far the holder walks them to it

    private Vector3 _spot, _into;       // on the wall or the lip, and the way there from the holder
    private float _press, _smashTilt;
    private bool _gaveUp, _smashed, _onTop;

    private void Unpress()
    {
        (Pressed, Near, Grip, Shielding, Shaking, _gaveUp) = (Against.None, Against.None, null, false, false, false);
        (Fear, FreeHand, _press) = (0f, 0f, 0f);
        Fighter.Cover = null;
    }

    // True while it decides where they are, or once they are gone
    private bool Pressing(Vector3 ahead, float dt)
    {
        FreeHand = Mathf.Max(0f, FreeHand - dt);
        Fighter.Cover = Shielding && Behind ? Victim : null;
        if (Part != BodyPart.Torso || Behind) { Near = Against.None; return false; }
        if (Frightened(dt)) return true;
        if (Pressed == Against.None)
        {
            Near = LookFor(ahead);
            if (!Pinning || _gaveUp || Near == Against.None) return false;
            (Pressed, _press) = (Near, 0f);
            Pinned?.Invoke(Pressed);
        }
        bool edge = Pressed == Against.Edge, on = Pinning && !_gaveUp;
        _press = Mathf.MoveToward(_press, on ? 1f : 0f, dt / (edge ? 0.45f : 0.2f));
        if (!on && _press <= 0f) { (Pressed, Grip) = (Against.None, null); return false; }

        float t = Mathf.SmoothStep(0f, 1f, _press), shake = Shaking ? Mathf.Sin(HeldFor * 26f) : 0f;
        float apart = edge ? Mathf.Lerp(Rest, 0.78f, t) : Rest * 0.9f, back = edge ? Mathf.Lerp(1.15f, 0.42f, t) : Victim.Radius + 0.02f + apart;
        Fighter.Body.MoveAndCollide(Flat(_spot - _into * back - Fighter.Body.GlobalPosition).LimitLength(4f * dt));
        Stand(_into, false);
        Victim.Body.MoveAndCollide(_into * apart);
        (_where, _pull, _tip, _tipping, Victim.Lean) = (Flat(Victim.Body.GlobalPosition), Vector3.Zero, Vector3.Zero, Vector3.Zero, Vector3.Zero);

        // Up on their toes against a wall. Over a drop they hang back from the fist in their collar
        Vector3 feet = Victim.Body.GlobalPosition + _into * (edge ? 0f : 0.16f) + Vector3.Up * (edge ? -0.3f : 0.1f) * t;
        Show(Tilted(feet + _into * shake * 0.05f, -_into, _into, (edge ? 0.3f * t : 0f) + shake * 0.13f), dt);
        Grip = Victim.HeldPose * new Vector3(0f, 1.42f, 0.14f);
        return true;
    }

    // True once they have given up, and are let go of
    private bool Frightened(float dt)
    {
        if (!Shaking || !Pinning || _gaveUp) Fear = Mathf.Max(0f, Fear - 0.25f * dt);
        else
        {
            float worse = Pressed switch { Against.Edge => 2f, Against.Wall => 1.4f, _ => 1f } * (Fighter.Cows(Victim) ? 2f : 1f) * (2f - Victim.Health / Victim.MaxHealth);
            Fear += dt / ShakeTime * Fighter.Stats.ThrowPower * (0.6f + 0.04f * Fighter.Stats.Charisma) * worse;
            Jolt(3f * dt);
            if (Pressed == Against.None) _tipping += _toward * Mathf.Sin(HeldFor * 26f) * 70f * dt;
            if (Fear >= 1f)
            {
                Fear = 0.4f;        // the weapon goes first, and with it some of the nerve
                if (Victim.Armed) Cracked?.Invoke(Victim); else _gaveUp = true;
            }
        }
        if (!_gaveUp || Pressed == Against.Edge) return false;      // back over the floor first
        var victim = Victim;
        Release();
        (victim.Yielded, victim.Guarding) = (10f, false);
        Cracked?.Invoke(victim);
        return true;
    }

    private void LetThemFall()
    {
        var body = Victim;
        LetGo(true);
        EndFlight();
        _power = Fighter.Stats.ThrowPower;
        (_thrown, _flight, _flown, _flightTime, _from) = (body, _into * 1.2f, 0f, 0f, body.Body.GlobalPosition.Y);
        body.Stunned = Mathf.Max(body.Stunned, 0.6f);
    }

    private Against LookFor(Vector3 ahead)
    {
        if (!Fighter.Body.IsOnFloor()) return Against.None;
        Vector3 at = Fighter.Body.GlobalPosition, chest = at + Vector3.Up * 1.1f;
        if (Ray(chest, ahead * (Rest + Victim.Radius + StepUp)) is { } hit)
        {
            if (Mathf.Abs(hit.Normal.Y) > 0.5f) return Against.None;
            (_spot, _into) = (hit.At, -Flat(hit.Normal).Normalized());
            return Against.Wall;
        }
        for (float s = 0.3f; s < 1.1f + StepUp; s += 0.15f)
        {
            if (Ray(at + ahead * s + Vector3.Up * 0.4f, Vector3.Down * (0.4f + EdgeDrop)) != null) continue;
            (_spot, _into) = (at + ahead * (s - 0.08f), ahead);
            return Against.Edge;
        }
        return Against.None;
    }

    // Anything solid but people
    private (Vector3 At, Vector3 Normal, GodotObject What)? Ray(Vector3 from, Vector3 by)
    {
        using var query = PhysicsRayQueryParameters3D.Create(from, from + by, 1, IsInstanceValid(Victim.Body) ? [Fighter.Body.GetRid(), Victim.Body.GetRid()] : [Fighter.Body.GetRid()]);
        using var hit = Fighter.Body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0 || FighterOf(hit["collider"].AsGodotObject()) != null ? null : (hit["position"].AsVector3(), hit["normal"].AsVector3(), hit["collider"].AsGodotObject());
    }

    // Feet here, facing that way, and tipped over them towards a side
    private static Transform3D Tilted(Vector3 feet, Vector3 face, Vector3 side, float tilt)
        => new(new Basis(Vector3.Up.Cross(side).Normalized(), tilt) * new Basis(Vector3.Up.Cross(face), Vector3.Up, face), feet);

    // Something to put a face into: the top of a table, a rail or a car, or else a wall
    private (Vector3 At, bool Top, GodotObject What)? Hard(Vector3 ahead)
    {
        Vector3 at = Fighter.Body.GlobalPosition;
        for (float s = 0.6f; s < 0.9f + StepUp; s += 0.05f)
            if (Ray(at + ahead * s + Vector3.Up * 1.35f, Vector3.Down * 0.9f) is { Normal.Y: > 0.7f } top) return (top.At, true, top.What);
        return Ray(at + Vector3.Up * 1.35f, ahead * (0.9f + StepUp)) is { } wall && Mathf.Abs(wall.Normal.Y) < 0.5f ? (wall.At, false, wall.What) : null;
    }

    public bool CanSmash => Victim != null && Move == HoldMove.Front && Part == BodyPart.Head && Hard(Fighter.Facing) != null;

    public bool Smash()
    {
        if (!CanSmash || Hard(Fighter.Facing) is not { } hard) return false;
        (_spot, _onTop, _into, _smashed) = (hard.At, hard.Top, Fighter.Facing, false);
        return Begin(HoldMove.FaceSmash);
    }

    // Turned round by the scruff, back, and down. Bent double the face is 0.62 ahead of the feet and 1 up; standing, a head's height up
    private void Smashing(float dt)
    {
        float t = MoveProgress, down = Mathf.Clamp((t - 0.4f) / (SmashAt - 0.4f), 0f, 1f);
        if (t < SmashAt) Fighter.Body.MoveAndCollide(_into * Mathf.Clamp(Flat(_spot - Fighter.Body.GlobalPosition).Length() - 1.2f, 0f, 2.5f * dt));
        Vector3 floor = Fighter.Body.GlobalPosition;
        float high = _spot.Y - floor.Y, reach;
        if (_onTop)
        {
            float slope = Mathf.Asin(Mathf.Clamp((high + 0.03f) / 1.18f, -1f, 1f));
            (_smashTilt, reach) = (1.02f - slope, 1.18f * Mathf.Cos(slope));
        }
        else (_smashTilt, reach) = (0.32f, 0.62f);
        float feet = Mathf.Max(0.35f, Flat(_spot - floor).Length() - reach);
        Stand(_into, true);
        Victim.Body.MoveAndCollide(_into * feet);
        Victim.HeldPose = Tilted(floor + _into * feet, _into, _into, Mathf.Lerp(-0.3f * Mathf.SmoothStep(0f, 0.4f, t), _smashTilt, down * down));
        Victim.HeldPoseWeight = Mathf.Min(1f, _moveTime / 0.14f);
        if (t >= SmashAt && !_smashed)
        {
            _smashed = true;
            if (Ray(_spot - _into * 0.1f + Vector3.Up * 0.3f, (_into + Vector3.Down) * 0.6f) is { What: RigidBody3D prop } && !Prop.Rammed(prop, 40f, _spot, (_into + Vector3.Down * 0.5f).Normalized()) && prop is not Prop)
                prop.ApplyImpulse((_into + Vector3.Down * 0.5f) * 40f, _spot - prop.GlobalPosition);
            var victim = Victim;
            Hurt(victim, 22f, 1.1f, _into, on: [BodyZone.Head]);
            victim.Unbalance(50f, 0f);
            Landed?.Invoke(Landing.Slam);
        }
        if (t < 1f || Victim == null) return;
        var done = Victim;
        Release();
        (done.Floored, done.FaceDown) = (1.6f, false);
    }

    // From overhead onto the shoulders, sat up facing the holder, then flat on the back
    private Transform3D Bomb(Vector3 ahead, Vector3 floor, Transform3D end, float t)
    {
        Transform3D sat = Tilted(floor + ahead * 0.3f + Vector3.Up * (1.72f - Hips), -ahead, ahead, 0.12f);
        if (t < 0.45f) return Arc(Lying(floor + Vector3.Up * 2.02f, -ahead.Cross(Vector3.Up)), sat, Mathf.SmoothStep(0f, 0.4f, t), 0.1f);
        float down = (t - 0.45f) / 0.55f;
        return Arc(sat, end, down * down, 0.25f);
    }
}
