using System;
using System.Collections.Generic;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// A shield in the air. It glances from one foe to the next and off walls, then flies back to the hand that threw it.
public partial class ThrownShield : Node3D
{
    private enum Flight { Out, Back, Down }

    public const float Speed = 18f, HomeSpeed = 21f, Reach = 18f;
    private const float NextFoe = 8f, BounceReach = 9f, Thickness = 0.28f, CatchAt = 0.8f, PickUpAt = 1.2f, SlideTime = 1.2f, Overdue = 4f;

    public Combatant Thrower { get; init; }
    public Func<Vector3> Hand { get; init; }                // where it comes home to
    public Action<string, Vector3, float, float> Sound { get; init; }
    public HitInfo Hit { get; init; } = new();              // on the way out. On the way back it does half as much
    public Action Caught { get; init; }

    public bool IsReturning => _flight == Flight.Back;
    public bool IsDown => _flight == Flight.Down;
    public int Struck { get; private set; }                 // foes so far

    private readonly HashSet<Combatant> _done = new();
    private Flight _flight;
    private Vector3 _velocity;
    private float _left = Reach, _time;
    private int _bounces;
    private Node3D _look;

    public static ThrownShield Throw(ThrownShield shield, Vector3 from, Vector3 way)
    {
        shield._velocity = way * Speed;
        shield._bounces = ShieldRules.Bounces;
        shield.Thrower.Body.GetParent().AddChild(shield);
        shield.GlobalPosition = from;
        shield.AddChild(shield._look = ShieldOnArm.Make());
        shield._look.RotationDegrees = new(-90f, 0f, 0f);
        var sparks = CombatFx.Sparks(CombatFx.Wind, 24, 0.3f, 0.1f);
        shield.AddChild(sparks);
        sparks.Emitting = true;
        return shield;
    }

    // Back to the hand from wherever it is
    public void Call()
    {
        (_flight, _time) = (Flight.Back, 0f);
        _done.Clear();
    }

    private void Turn()
    {
        if (ShieldRules.ComesBack) Call();
        else (_flight, _time, _velocity) = (Flight.Down, 0f, _velocity * 0.15f);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsInstanceValid(Thrower) || !Thrower.IsInsideTree()) { QueueFree(); return; }
        float dt = (float)delta;
        _time += dt;
        if (!Thrower.IsAlive && _flight != Flight.Down) (_flight, _velocity) = (Flight.Down, Vector3.Zero);
        switch (_flight)
        {
            case Flight.Out: Out(dt); break;
            case Flight.Back: Back(dt); break;
            default: Down(dt); break;
        }
        if (_flight != Flight.Down) _look.Rotate(Vector3.Up, dt * 22f);
    }

    private void Out(float dt)
    {
        Vector3 from = GlobalPosition, end = from + _velocity * dt;
        bool wall = Area.Ray(Thrower, from, end + _velocity.Normalized() * 0.2f, out var point, out var normal, out var what);
        Vector3 to = wall ? point : end;
        if (Strike(from, to, Hit) is { } foe)
        {
            GlobalPosition = foe;
            Glance(foe, false);
            return;
        }
        if (wall)
        {
            if (what is IDamageable thing && what is not Combatant) thing.TakeHit(Hit.Damage, point, _velocity.Normalized());
            GlobalPosition = point + normal * 0.22f;
            _velocity = _velocity.Bounce(normal);
            Glance(point, true);
            return;
        }
        GlobalPosition = end;
        if ((_left -= _velocity.Length() * dt) <= 0f) Turn();
    }

    // Off whatever it hit: at the next foe in sight, or on the way a wall sends it, or home
    private void Glance(Vector3 at, bool wall)
    {
        CombatFx.Burst(GetParent(), at, CombatFx.Steel, 16);
        Sound?.Invoke("ring", at, -4f, 1.3f);
        if (_bounces-- <= 0) { Turn(); return; }
        foreach (var next in Area.Within(Thrower, GlobalPosition, NextFoe))
        {
            Vector3 middle = Area.Middle(next);
            if (_done.Contains(next) || Area.Ray(Thrower, GlobalPosition, middle, out _, out _, out _)) continue;
            (_velocity, _left) = ((middle - GlobalPosition).Normalized() * Speed, NextFoe + 2f);
            return;
        }
        if (wall) _left = Mathf.Min(_left, BounceReach);
        else Turn();
    }

    // Slides round what is in the way, and after a while stops minding it
    private void Back(float dt)
    {
        Vector3 from = GlobalPosition, to = Hand() - from;
        if (to.Length() < CatchAt + HomeSpeed * dt || _time > Overdue) { Caught?.Invoke(); QueueFree(); return; }
        _velocity = _velocity.Lerp(to.Normalized() * HomeSpeed, 1f - Mathf.Exp(-9f * dt));
        if (_time > 0.5f) _velocity = to.Normalized() * _velocity.Length();     // no circling round the hand
        Vector3 end = from + _velocity * dt;
        if (_time < SlideTime && Area.Ray(Thrower, from, end + _velocity.Normalized() * 0.2f, out var point, out var normal, out _))
        {
            _velocity = _velocity.Slide(normal) + normal * 2f + Vector3.Up * 3f;
            end = point + normal * 0.22f;
        }
        while (Strike(from, end, Hit with { Damage = Hit.Damage * 0.5f, Poise = Hit.Poise * 0.5f }) is { } at)
        {
            CombatFx.Burst(GetParent(), at, CombatFx.Steel, 12);
            Sound?.Invoke("ring", at, -7f, 1.5f);
        }
        GlobalPosition = end;
    }

    // On the ground, to be walked over
    private void Down(float dt)
    {
        _look.Rotation = new(-Mathf.Pi * 0.5f, _look.Rotation.Y, 0f);
        _velocity += Vector3.Down * 14f * dt;
        Vector3 end = GlobalPosition + _velocity * dt;
        if (Area.Ray(Thrower, GlobalPosition, end + Vector3.Down * 0.05f, out var point, out var normal, out _))
        {
            if (_velocity.Y < -2f) Sound?.Invoke("clang", point, -8f, 0.8f);
            (end, _velocity) = (point + normal * 0.05f, normal.Y > 0.5f ? Vector3.Zero : _velocity.Slide(normal));
        }
        GlobalPosition = end;
        if (!Thrower.IsAlive) return;
        if (ShieldRules.ComesBack || _time > 6f && _velocity.Length() > 15f) Call();
        else if (GlobalPosition.DistanceTo(Thrower.Body.GlobalPosition) < PickUpAt) { Caught?.Invoke(); QueueFree(); }
    }

    // Hits the first foe on this line, once each way. Where, or null
    private Vector3? Strike(Vector3 from, Vector3 to, HitInfo hit)
    {
        while (Projectile.Nearest(Thrower, _done, Thickness, from, to, out Vector3 at) is { } foe)
        {
            _done.Add(foe);
            bool passed = foe.Invulnerable > 0f;
            var result = foe.Take(hit with { Source = Thrower, Direction = (_velocity with { Y = 0f }).Normalized(), Ranged = true, Returns = true, At = at });
            if (result == HitResult.None || passed) continue;
            if (result == HitResult.Hit) Sound?.Invoke("punch", at, -2f, 0.8f);
            Struck++;
            return at;
        }
        return null;
    }
}
