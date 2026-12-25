using System;
using System.Collections.Generic;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// Anything shot or cast that flies: arrows, bolts, cards. It is stepped along a line, so nothing is too fast to hit.
public partial class Projectile : Node3D
{
    public Combatant Source { get; init; }
    public Vector3 Velocity { get; set; }
    public float Gravity { get; init; }
    public HitInfo Hit { get; set; } = new();
    public float Thickness { get; init; } = 0.12f;
    public int Pierces { get; set; }                        // goes on through this many
    public float Life { get; init; } = 3f;
    public bool Sticks { get; init; }                       // stays in the wall, for its owner to remove
    public Combatant Homing { get; init; }
    public BodyZone? HomesOn { get; init; }         // the middle of them, without
    public float Turn { get; init; } = 3f;                  // radians per second, when homing
    public Color? Trail { get; init; }

    public Action<Projectile, Combatant, HitResult> Struck { get; init; }
    public Action<Projectile, Vector3, Vector3, GodotObject> Landed { get; init; }     // on something solid: where, its normal, what
    public Action<Projectile> Spent { get; init; }                                     // ran out of time

    public bool IsStuck { get; private set; }
    private readonly HashSet<Combatant> _done = new();
    private float _age;

    // Pass a projectile set up with everything but its place
    public static Projectile Fire(Projectile shot, Vector3 from, Node3D look)
    {
        shot.Source.Body.GetParent().AddChild(shot);
        shot.GlobalPosition = from;
        if (look != null) shot.AddChild(look);
        if (shot.Trail is { } color)
        {
            var sparks = CombatFx.Sparks(color, 24, 0.3f, 0.1f);
            shot.AddChild(sparks);
            sparks.Emitting = true;
        }
        shot.Point();
        return shot;
    }

    private void Point()
    {
        if (Velocity.LengthSquared() > 0.01f) LookAt(GlobalPosition + Velocity, Mathf.Abs(Velocity.Normalized().Y) > 0.99f ? Vector3.Right : Vector3.Up);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (IsStuck) return;
        float dt = (float)delta;
        if (!IsInstanceValid(Source) || !Source.IsInsideTree()) { QueueFree(); return; }
        if ((_age += dt) > Life) { Spent?.Invoke(this); QueueFree(); return; }
        if (IsInstanceValid(Homing) && Homing.IsAlive && Homing.IsInsideTree())
        {
            Vector3 way = Velocity.Normalized(), to = ((HomesOn is { } part ? Homing.PointOn(part) : Area.Middle(Homing)) - GlobalPosition).Normalized();
            float angle = way.AngleTo(to);
            if (angle > 0.001f) Velocity = way.Slerp(to, Mathf.Min(1f, Turn * dt / angle)).Normalized() * Velocity.Length();
        }
        Velocity += Vector3.Down * Gravity * dt;
        Vector3 from = GlobalPosition, end = from + Velocity * dt;
        bool wall = Area.Ray(Source, from, end, out Vector3 point, out Vector3 normal, out var what);

        while (Nearest(Source, _done, Thickness, from, point, out Vector3 at) is { } foe)
        {
            _done.Add(foe);
            var result = foe.Take(Hit with { Source = Source, Direction = (Velocity with { Y = 0f }).Normalized(), Ranged = true, At = Hit.On == null ? at : null });
            if (result == HitResult.None) continue;
            if (IsInstanceValid(this) && !IsQueuedForDeletion()) Struck?.Invoke(this, foe, result);
            if (result == HitResult.Evaded && (foe.Invulnerable > 0f || foe.HeadOffLine)) continue;     // it passes them by
            if (Pierces-- > 0) continue;
            QueueFree();
            return;
        }
        GlobalPosition = point;
        Point();
        if (!wall) return;
        if (what is IDamageable thing && what is not Combatant) thing.TakeHit(Hit.Damage, point, Velocity.Normalized());
        IsStuck = true;
        Landed?.Invoke(this, point, normal, what);
        if (!Sticks) QueueFree();
        else if (what is Node3D moving and not StaticBody3D && !IsQueuedForDeletion()) Reparent(moving);
    }

    // The nearest one the line passes through, who hasn't been hit yet
    internal static Combatant Nearest(Combatant source, HashSet<Combatant> done, float thickness, Vector3 from, Vector3 to, out Vector3 at)
    {
        at = to;
        Combatant best = null;
        float nearest = float.MaxValue;
        var all = Combatant.All;   // the registry, not a group scan: this runs every physics frame a shot flies
        for (int i = 0; i < all.Count; i++)
        {
            var other = all[i];
            if (other == source || other.Team == source.Team || !other.IsAlive || done.Contains(other)) continue;
            Vector3 feet = other.Body.GlobalPosition;
            float tall = other.Floored > 0f ? 0.5f : other.Height;
            var pair = Geometry3D.GetClosestPointsBetweenSegments(from, to, feet + Vector3.Up * 0.15f, feet + Vector3.Up * Mathf.Max(0.2f, tall - 0.1f));
            float along = from.DistanceSquaredTo(pair[0]);
            if (pair[0].DistanceTo(pair[1]) > thickness + other.Radius || along >= nearest) continue;
            (best, nearest, at) = (other, along, pair[0]);
        }
        return best;
    }
}
