using System;
using Godot;

namespace ParkourClasses;

// Someone on their feet in the holder's hands, or dragged by the ankles: a weight on a spring, so they trail behind, swing round and whip.
public partial class Hold
{
    [Export] public float YankTime { get; set; } = 0.35f;           // how long the arms pull
    [Export] public float YankDamage { get; set; } = 12f;           // into a wall at a normal pull, more the faster they go

    public event Action<Vector3> Yanked;

    // How easily they are thrown about: the holder's strength against their weight. 1 is a normal pair
    public float Haul => Victim == null ? 1f : Mathf.Clamp(Fighter.Stats.ThrowPower / Victim.Weight, 0.35f, 1.7f);
    public bool CanYank => Victim != null && Move == HoldMove.Front && Ground == GroundPosition.None && !Pinning && _yanked < 0.12f && HeldFor > 0.15f;

    // Where they are from the holder, and how much further than arms usually keep them
    public Vector3 Toward => Faces ?? (Victim != null && Move == HoldMove.Front && _where != null ? _toward : Fighter.Facing);
    public float Stretch { get; private set; }

    private const float BumpSpeed = 2.5f;       // slower than this into a wall is only a touch

    private Vector3? _where;                    // on the ground, and none while a move places them
    private Vector3 _toward, _pull, _way, _tip, _tipping;
    private float _yanked, _live, _stumbling;   // seconds left of the pull, in which a wall hurts, and of finding their feet

    private float Rest => Fighter.Radius + Victim.Radius - 0.15f + Reach;

    public bool Yank(Vector3 way)
    {
        if (!CanYank) return false;
        _way = Flat(way).Normalized();
        (_yanked, _live) = (YankTime, YankTime + 0.15f);
        _pull += _way * 3f * Haul;
        Jolt(0.8f);
        Yanked?.Invoke(_way);
        return true;
    }

    private static Vector3 Flat(Vector3 v) => v with { Y = 0f };

    private void Drag(Vector3 ahead, float dt)
    {
        Vector3 from = Flat(Fighter.Body.GlobalPosition), was = _where ?? from + ahead * Rest, off = was - from;
        float haul = Haul, rest = Rest;
        (_yanked, _live, _stumbling) = (Mathf.Max(0f, _yanked - dt), Mathf.Max(0f, _live - dt), Mathf.Max(0f, _stumbling - dt));
        _toward = off.LengthSquared() > 0.001f ? off.Normalized() : ahead;

        // Pulled round the holder, never through
        bool yanked = _yanked > 0f;
        Vector3 goal = _toward.Rotated(Vector3.Up, Mathf.Clamp(_toward.SignedAngleTo(yanked ? _way : ahead, Vector3.Up), -1.4f, 1.4f)) * (yanked ? rest + 0.3f * haul : rest);
        float stiff = 110f * haul;
        _pull += ((goal - off) * stiff - _pull * (yanked ? 0.7f : 1.6f) * Mathf.Sqrt(stiff)) * dt;
        Vector3 next = off + _pull * dt;
        if (next.LengthSquared() < 0.001f) next = _toward * rest;
        next = next.Normalized() * Mathf.Clamp(next.Length(), rest * 0.85f, Mathf.Max(rest + 0.32f * haul, off.Length() - 3f * dt));

        // Moved out from where the owner stands, which is always clear, so they never end up inside a wall
        _toward = next.Normalized();
        Stand(_toward, Behind);
        var hit = Victim.Body.MoveAndCollide(next);
        Vector3 now = Flat(Victim.Body.GlobalPosition), into = _pull;
        (_where, _pull, Stretch) = (now, ((now - was) / dt).LimitLength(12f), (now - from).Length() - rest);
        if (hit != null && hit.GetNormal().Y < 0.5f && _live > 0f && -into.Dot(hit.GetNormal()) is > BumpSpeed and var speed) { Bump(hit, speed); if (Victim == null) return; }

        // Pressed between the holder and a wall: the holder gives way
        if (rest * 0.85f - (now - from).Length() is > 0.01f and var squeezed) Fighter.Body.MoveAndCollide(_toward * -Mathf.Min(squeezed, 4f * dt));

        if (_pull.Length() > 1f) _stumbling = 0.25f;
        if (Part == BodyPart.Ankles) { Show(ByTheAnkles(_toward, AnkleTilt), dt); return; }
        Victim.HeldPoseWeight = Mathf.MoveToward(Victim.HeldPoseWeight, 0f, dt * 6f);
        // The chest goes first, and carries on when the feet have stopped
        _tipping += (((_pull * 0.055f).LimitLength(0.45f) - _tip) * 180f - _tipping * 9f) * dt;
        Victim.Lean = _tip = (_tip + _tipping * dt).LimitLength(0.6f);
    }

    // Yanked into a wall, a thing or a person
    private void Bump(KinematicCollision3D hit, float speed)
    {
        Vector3 off = Flat(hit.GetNormal()).Normalized();
        float force = Mathf.Clamp(speed / 5f, 0.4f, 1.8f);
        var (victim, other) = (Victim, FighterOf(hit.GetCollider()));
        (_yanked, _live, _stumbling) = (0f, 0f, 0.6f);
        _pull = off * speed * 0.3f;
        _tipping += off * 5f * force;
        Jolt(1.5f * force);
        HeldFor = Mathf.Max(0.3f, HeldFor - 1f);
        Hurt(victim, YankDamage * force * (other == null ? 1f : 0.7f), 0f, -off);
        victim.Unbalance(45f * force, 0.7f);
        if (other != null)
        {
            Hurt(other, YankDamage * force * 0.7f, 0.6f, -off, 6f * force);
            other.Unbalance(45f * force, 0f);
        }
        else if (hit.GetCollider() is Prop thing) Prop.Rammed(thing, 6f * speed, hit.GetPosition(), -off);
        else if (hit.GetCollider() is RigidBody3D prop) prop.ApplyImpulse(-off * speed * 6f * victim.Weight, hit.GetPosition() - prop.GlobalPosition);
        Landed?.Invoke(other == null ? Landing.Splat : Landing.Crash);
        if (!victim.IsAlive) Release();
    }
}
