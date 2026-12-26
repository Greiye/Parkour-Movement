using System.Collections.Generic;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Switches and numbers for the flying moves, whoever makes them
public sealed class LuchaRules
{
    public static LuchaRules Now { get; set; } = new();

    public bool FindTarget { get; set; } = true;        // a dive leaves toward whoever is there, and drifts after them
    public bool MissHurts { get; set; } = true;         // nobody there: longer on the floor
    public float Damage { get; set; } = 1f;
    public float Reach { get; set; } = 1f;              // how far the dives carry
    public float Height { get; set; } = 1f;             // how high a springboard throws
    public float PerMetre { get; set; } = 0.15f;        // more damage for every metre come down
}

// A whole body thrown at somebody: it flies until it meets one of them or the floor, and lands on everyone there. A blow on the way
// stops it. Each flying move has one of its own.
public sealed class BodyFlight(ClassController host)
{
    public bool Going { get; private set; }

    private const float Longest = 6f, Contact = 0.55f, Drift = 3f;
    private static readonly float Gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

    private Strike _air, _blow, _landing;
    private readonly List<CollisionObject3D> _passed = [];
    private Combatant _at;
    private float _time, _top;

    private CharacterBody3D Body => host.Self.Body;

    private static float Fall(float up, float down) => Mathf.Max(0.15f, (up + Mathf.Sqrt(Mathf.Max(0f, up * up + 2f * Gravity * down))) / Gravity);

    // Leaves going up this fast, to come down there, and along the ground no faster than most. False where there is no room to take off
    public bool Begin(string clip, Vector3 to, float up, float most, Strike blow, Combatant at = null)
    {
        Vector3 here = Body.GlobalPosition, along = ((to with { Y = 0f }) / Fall(up, -to.Y)).LimitLength(most);
        float time = Mathf.Max(Fall(up, -to.Y), Fall(up, Below(here)));
        time = Mathf.Min(Mathf.Max(time, Fall(up, Below(here + along * time))) + 0.4f, Longest);
        if (!host.Motor.Launch(along + Vector3.Up * up, time)) return false;
        host.StayInCombat();
        (Going, _blow, _at, _time, _top) = (true, blow, at, 0f, here.Y);
        // Through them, and not onto their heads
        Unpass();
        foreach (var foe in host.Foes(12f)) if (foe.Body is { } body) { _passed.Add(body); Body.AddCollisionExceptionWith(body); }
        // Meant for nobody: it only keeps the body busy, shows the move and warns whoever is in the way
        host.Striker.Begin(new Strike(0f, 0f, blow.Damage, time, 0f) { Clip = clip, Moving = true, Whole = true, Only = host.Self });
        _air = host.Striker.Current;    // Begin rewrites the strike (tempo, familiarity), so keep the one it kept
        return true;
    }

    public void Stop() { Going = false; Unpass(); }

    private void Unpass()
    {
        foreach (var body in _passed) if (GodotObject.IsInstanceValid(body)) Body.RemoveCollisionExceptionWith(body);
        _passed.Clear();
    }

    // True on the frame it comes down
    public bool Tick(float dt)
    {
        if (!Going)
        {
            if (_passed.Count > 0 && !ReferenceEquals(host.Striker.Current, _landing)) Stop();
            return false;
        }
        if (!ReferenceEquals(host.Striker.Current, _air)) { Stop(); return false; }
        _time += dt;
        Vector3 here = Body.GlobalPosition;
        _top = Mathf.Max(_top, here.Y);
        if (_time < 0.08f) return false;
        if (LuchaRules.Now.FindTarget && _at is { IsAlive: true } && GodotObject.IsInstanceValid(_at))
        {
            // Clear of what it jumped off first, and then only what the way it is going would miss by
            float down = here.Y - _at.Body.GlobalPosition.Y;
            Vector3 miss = To(_at);
            if (Below(here - miss.Normalized() * 0.5f) > down - 0.4f) miss -= (Body.Velocity with { Y = 0f }) * Fall(Body.Velocity.Y, down - 0.8f);
            Body.MoveAndCollide(miss.LimitLength(Drift * dt));
        }
        float falling = -Body.Velocity.Y;
        if (!Meets() && !Body.IsOnFloor() && !(falling > 0f && Below(here) < falling * dt * 2f + 0.03f)) return false;
        Land();
        return true;
    }

    private Vector3 To(Combatant foe) => (foe.Body.GlobalPosition + (foe.Floored > 0f ? -foe.Facing * 0.75f : Vector3.Zero) - Body.GlobalPosition) with { Y = 0f };

    private bool Meets()
    {
        foreach (var foe in host.Foes(4f))
        {
            float above = Body.GlobalPosition.Y - foe.Body.GlobalPosition.Y;
            if (above > -1f && above < (foe.Floored > 0f ? 0.4f : 0.85f) && To(foe).Length() < Contact + foe.Radius) return true;
        }
        return false;
    }

    private float Below(Vector3 at) => Area.Ray(host.Self, at + Vector3.Up * 0.3f, at + Vector3.Down * 30f, out var floor, out _, out _) ? Mathf.Max(0f, at.Y - floor.Y) : 30f;

    private void Land()
    {
        Going = false;
        float fell = Mathf.Max(0f, _top - Body.GlobalPosition.Y - 1f);
        var blow = _blow with { Damage = Mathf.Round(_blow.Damage * LuchaRules.Now.Damage * (1f + LuchaRules.Now.PerMetre * fell)), WindUp = 0f, Arc = 7f, Clip = "body_land", Moving = true, Whole = true, };
        var under = host.Striker.Reached(blow);
        bool met = under.Count > 0;
        if (!met && LuchaRules.Now.MissHurts) blow = blow with { Recover = blow.Recover + 0.35f };
        // Flat on the front takes the speed out of the fall, so neither a roll nor a hurt follows
        host.Motor.Launch((Body.Velocity with { Y = 0f }) * 0.2f + Vector3.Down * 1.5f, 0.2f);
        host.Striker.Cancel();
        host.Striker.Begin(blow);
        _landing = host.Striker.Current;
        CombatFx.Ring(Body.GetParent(), Body.GlobalPosition + Vector3.Up * 0.05f, blow.Range, CombatFx.Gold, 0.25f);
        host.Sound(met ? "slam" : "body_fall", Body.GlobalPosition, met ? 0f : -2f, 1f);
        Crash(Body, blow.Damage * 6f);
        foreach (var foe in under) Crash(foe.Body, blow.Damage * 6f);
    }

    // Whatever breakable thing they lie or stand on takes the weight of two: through the table
    private void Crash(Node3D on, float damage)
    {
        Vector3 at = on.GlobalPosition;
        if (Area.Ray(host.Self, at + Vector3.Up * 0.1f, at + Vector3.Down * 0.35f, out var point, out _, out var what) && what is IDamageable thing and not CharacterBody3D) thing.TakeBlow(damage, point, Vector3.Down);
    }
}
