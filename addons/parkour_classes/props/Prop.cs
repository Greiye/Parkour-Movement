using System;
using System.Collections.Generic;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// What the pause menu changes about every prop
public sealed class PropRules
{
    public bool Breakable = true, Glow = true;
    public float Toughness = 1f, Throw = 1f, Hurt = 1f, Pieces = 1f;
    public float Lie = 12f;         // seconds the pieces lie about
    public float Back = 30f;        // seconds until a new one stands where it stood. 0: never
}

// A thing to pick up, swing, throw, run into and break. Prop.Spawn puts one down anywhere.
// The big ones are on the world's layer, to climb and hide behind. The small are only on the one that weapons look at, so nobody trips over a bottle.
public partial class Prop : RigidBody3D, IDamageable
{
    public const string Group = "props";
    public const float Safe = 3.5f;         // m/s it can be stopped from without harm
    private const uint World = 1, Struck = 2;
    private const int MostPieces = 120;

    public static PropRules Rules { get; set; } = new();
    public static event Action<Prop, Vector3> AnyBroke;     // for sounds: which, and where

    public PropKind Kind { get; init; } = PropKind.Box;
    public float Health { get; private set; }
    public float Radius { get; private set; }               // about the middle, seen from above
    public Vector3 Extent { get; private set; }             // half its size
    public MeshInstance3D Skin { get; private set; }
    public Combatant Carrier { get; private set; }
    public Combatant Thrower { get; private set; }          // until it has hit something
    public bool IsBroken { get; private set; }
    public event Action<Prop> Broke;

    private static readonly Queue<Node3D> Lying = new();
    private Vector3 _last;
    private bool _ours = true;              // the speed was changed by a blow rather than by what it ran into
    private float _loose, _careful;         // seconds in which it was only put down

    public static Prop Spawn(Node parent, PropKind kind, Vector3 floor, float yaw = 0f)
    {
        var prop = new Prop { Kind = kind };
        prop.Position = floor + Vector3.Up * (kind.Mesh.GetAabb().Size.Y * 0.5f + 0.01f);
        prop.Rotation = new Vector3(0f, yaw, 0f);
        parent.AddChild(prop);
        return prop;
    }

    public override void _Ready()
    {
        AddToGroup(Group);
        SetMeta("surface", Kind.Surface);
        Extent = Kind.Mesh.GetAabb().Size * 0.5f;
        Radius = Mathf.Max(Extent.X, Extent.Z);
        (Mass, Health) = (Kind.Mass, Kind.Health);
        ContactMonitor = ContinuousCd = true;
        MaxContactsReported = 6;
        AngularDamp = 0.6f;
        PhysicsMaterialOverride = new PhysicsMaterial { Friction = 0.7f, Bounce = Kind.Surface == "glass" ? 0.05f : 0.15f };
        AddChild(Skin = new MeshInstance3D { Mesh = Kind.Mesh });
        foreach (var (shape, at) in Shapes()) AddChild(new CollisionShape3D { Shape = shape, Position = at });
        Collide(true);
    }

    private IEnumerable<(Shape3D, Vector3)> Shapes()
    {
        Vector3 e = Extent;
        switch (Kind.Form)
        {
            case PropForm.Box: yield return (new BoxShape3D { Size = e * 2f }, Vector3.Zero); break;
            case PropForm.Barrel: yield return (new CylinderShape3D { Radius = Radius, Height = e.Y * 2f }, Vector3.Zero); break;
            case PropForm.Table:
                yield return (new BoxShape3D { Size = new(e.X * 2f, 0.12f, e.Z * 2f) }, new(0f, e.Y - 0.06f, 0f));
                foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                    yield return (new BoxShape3D { Size = new(0.12f, e.Y * 2f - 0.12f, 0.12f) }, new(x * (e.X - 0.12f), -0.06f, z * (e.Z - 0.12f)));
                break;
            default: yield return (Kind.Mesh.CreateConvexShape(true, true), Vector3.Zero); break;
        }
    }

    private void Collide(bool on) => (CollisionLayer, CollisionMask) = on ? ((Kind.Solid ? World : 0u) | Struck, World | Struck | Combatant.FighterLayer) : (0u, 0u);

    // --- in someone's hands

    public bool CanLift => !Kind.Fixed && Carrier == null && !IsBroken;

    public void PickUp(Combatant by)
    {
        (Carrier, Thrower) = (by, null);
        Freeze = true;
        Collide(false);
    }

    public void Release(Vector3 velocity, Combatant thrownBy = null)
    {
        if (Carrier?.Body is PhysicsBody3D body) Forgive(body);
        Carrier = null;
        Thrower = thrownBy;
        _careful = thrownBy == null && velocity.Length() < 2f ? 0.8f : 0f;
        Collide(true);
        Freeze = Sleeping = false;
        LinearVelocity = velocity;
        AngularVelocity = thrownBy == null ? Vector3.Zero : Vector3.Up.Cross(velocity.Normalized()) * (Kind.Heavy ? 2.5f : 9f);
        _ours = true;
    }

    // Doesn't knock over whoever just let go of it
    private void Forgive(PhysicsBody3D body)
    {
        AddCollisionExceptionWith(body);
        body.AddCollisionExceptionWith(this);
        GetTree().CreateTimer(0.4f, true, true).Timeout += () =>
        {
            if (!IsInstanceValid(this) || !IsInstanceValid(body)) return;
            RemoveCollisionExceptionWith(body);
            body.RemoveCollisionExceptionWith(this);
        };
    }

    // --- being hit. All of them answer 0: nobody was hurt, so there is nothing to learn from it

    public float TakeHit(float damage, Vector3 point, Vector3 direction) => Take(damage, point, direction);
    public float TakeBlow(float damage, Vector3 point, Vector3 direction) => Take(damage * 1.5f, point, direction);
    public float TakeCut(float damage, Vector3 point, Vector3 direction, Vector3 along) => Take(damage * 0.6f, point, direction);

    private float Take(float damage, Vector3 point, Vector3 way)
    {
        if (Carrier == null) Push(way * Mathf.Min(damage * 0.8f, Mass * 5f), point);
        Wear(damage, way * Mathf.Min(2f + damage * 0.12f, 6f), point);
        return 0f;
    }

    public void Push(Vector3 impulse, Vector3 at)
    {
        if (IsBroken || Freeze) return;
        _ours = true;
        Sleeping = false;
        ApplyImpulse(impulse, at - GlobalPosition);
    }

    // True if that was the end of it. push: m/s given to the pieces
    public bool Wear(float damage, Vector3 push = default, Vector3? at = null)
    {
        if (IsBroken || !Rules.Breakable || damage <= 0f) return false;
        Health -= damage / Mathf.Max(Rules.Toughness, 0.01f);
        if (Health > 0f) return false;
        Shatter(push, at ?? GlobalPosition);
        return true;
    }

    // Walked or run into, at this speed
    // The heavier, the slower it goes. Returns the push it took, in kg m/s
    public float Shove(Vector3 way, float speed)
    {
        if (Freeze || IsBroken) return 0f;
        float lacks = Mathf.Min(speed, 7f) * 0.6f * Mathf.Min(1f, Mathf.Sqrt(EasyMass / Mass)) - LinearVelocity.Dot(way);
        if (lacks <= 0f) return 0f;
        _ours = true;
        Sleeping = false;
        ApplyCentralImpulse(way * lacks * Mass);
        if (speed > HarmSpeed) Wear((speed - HarmSpeed) * 4f, way * speed * 0.5f);
        return lacks * Mass;
    }
    private const float EasyMass = 12f, HarmSpeed = 8f;      // up to this many kg is pushed along freely; running into it harms it from this speed

    // Along the floor at someone's shins, or if it is too heavy for that, half a metre
    public void Kick(Vector3 way, Combatant by)
    {
        if (Freeze || IsBroken) return;
        _ours = true;
        Sleeping = false;
        if (by.Body is PhysicsBody3D body && !Kind.Solid) Forgive(body);
        LinearVelocity = way * (Kind.Fixed ? 2.6f : 6.5f);
        AngularVelocity = Vector3.Zero;
        if (!Kind.Fixed) (_kicked, Thrower) = (1.2f, by);
    }
    private float _kicked;      // seconds left in which it is at the height of a shin

    // Into the legs: nothing to block, but a lifted foot lets it by
    private void Trip(Combatant person, Vector3 was)
    {
        var by = IsInstanceValid(Thrower) ? Thrower : null;
        (_kicked, Thrower) = (0f, null);
        if (by != null && by.Team == person.Team) return;
        person.Take(new HitInfo { Source = by, Direction = (was with { Y = 0f }).Normalized(), Damage = 3f * Rules.Hurt, Poise = 30f, Slow = 1f, Knockback = 0.5f, Unblockable = true, Height = StrikeHeight.Low, On = Wounds.Legs });
        LinearVelocity *= 0.3f;
        Knocked?.Invoke(this, GlobalPosition, was.Length());
    }

    // After a body has moved: what it walked into gives way. v: how fast it meant to go
    public static float RunInto(CharacterBody3D body, Vector3 v)
    {
        float pushed = 0f;
        for (int i = 0; i < body.GetSlideCollisionCount(); i++)
        {
            var hit = body.GetSlideCollision(i);
            for (int k = 0; k < hit.GetCollisionCount(); k++)
                if (hit.GetCollider(k) is Prop prop && hit.GetNormal(k) is { Y: < 0.5f } normal && (-normal with { Y = 0f }).Normalized() is var way && v.Dot(way) is > 0.5f and var speed) pushed += prop.Shove(way, speed);
        }
        return pushed;
    }

    public override void _IntegrateForces(PhysicsDirectBodyState3D state)
    {
        float speed = _last.Length(), change = (state.LinearVelocity - _last - state.TotalGravity * state.Step).Length();
        Vector3 was = _last;
        bool ours = _ours;
        (_last, _ours) = (state.LinearVelocity, false);
        if (ours || IsBroken || state.GetContactCount() == 0) return;
        for (int i = 0; i < state.GetContactCount(); i++)
            if (speed > (_kicked > 0f ? 1.5f : Safe) && _careful <= 0f && state.GetContactColliderObject(i) is Node node && PersonOf(node) is { } person && person != Thrower)
            {
                Callable.From(() => Hit(person, was)).CallDeferred();
                return;
            }
        if (change <= Safe || _careful > 0f) return;
        Vector3 at = state.GetContactColliderPosition(0);
        object other = state.GetContactColliderObject(0);
        Callable.From(() => Knock(change, was, at, other as Prop)).CallDeferred();
    }

    private static Combatant PersonOf(Node body)
    {
        foreach (var node in body.GetTree().GetNodesInGroup(Combatant.Group)) if (node is Combatant c && c.Body == body) return c;
        return null;
    }

    private void Knock(float change, Vector3 was, Vector3 at, Prop other)
    {
        Thrower = null;
        float harm = (change - Safe) * 5f;
        if (IsInstanceValid(other)) other.Wear(harm * Mathf.Min(1f, Mass / other.Mass), was * 0.3f, at);
        Knocked?.Invoke(this, at, change);
        Wear(harm, was * 0.35f, at);
    }

    public static event Action<Prop, Vector3, float> Knocked;       // for sounds: against what it ran into, and how hard

    private void Hit(Combatant person, Vector3 was)
    {
        if (IsBroken || !IsInstanceValid(person) || !person.IsAlive || _loose > 0f) return;
        _loose = 0.4f;
        if (_kicked > 0f) { Trip(person, was); return; }
        float hard = Mathf.Clamp(was.Length() / 12f, 0.2f, 1.2f);
        var source = IsInstanceValid(Thrower) ? Thrower : null;
        if (source == null || source.Team != person.Team)
            person.Take(new HitInfo
            {
                Source = source, Direction = (was with { Y = 0f }).Normalized(), Damage = Kind.Blow * hard * Rules.Hurt, Knockback = 2f + Mathf.Min(Kind.Heft, 25f) * 0.25f * hard, Stun = 0.35f * hard,
                Poise = 20f + Kind.Heft * 1.5f, Floor = Kind.Heavy && hard > 0.6f ? 1.4f : 0f, Ranged = true, At = GlobalPosition,
            });
        Knocked?.Invoke(this, GlobalPosition, was.Length());
        Thrower = null;
        Wear(Kind.Blow * 1.6f * hard, was * 0.35f);
    }

    public override void _PhysicsProcess(double delta) => (_loose, _careful, _kicked) = (_loose - (float)delta, _careful - (float)delta, _kicked - (float)delta);

    // --- the end

    public void Shatter(Vector3 push, Vector3 at)
    {
        if (IsBroken) return;
        IsBroken = true;
        Transform3D place = (Carrier != null ? Skin.GlobalTransform : GlobalTransform).Orthonormalized();
        foreach (var child in GetChildren()) if (child is ThrownKnife knife) knife.ShakeLoose();
        var into = GetParent();
        float whole = 0f;
        var shards = Kind.Shards(Mathf.Max(2, Mathf.RoundToInt(Kind.Pieces * Rules.Pieces)));
        foreach (var shard in shards) whole += shard.Volume;
        foreach (var shard in shards)
        {
            Vector3 out_ = place.Basis * shard.Centre, from = place * shard.Centre;
            var piece = new RigidBody3D
            {
                CollisionLayer = 0, CollisionMask = World, Mass = Mathf.Max(0.05f, Mass * shard.Volume / whole), Transform = new Transform3D(place.Basis, from),
                LinearVelocity = LinearVelocity * 0.6f + push * (0.6f + 0.8f * GD.Randf()) + out_.Normalized() * (0.6f + 1.6f * GD.Randf()) + Vector3.Up * GD.Randf(),
                AngularVelocity = new Vector3(GD.Randf() - 0.5f, GD.Randf() - 0.5f, GD.Randf() - 0.5f) * 14f,
            };
            var skin = new MeshInstance3D { Mesh = shard.Mesh };
            piece.AddChild(skin);
            piece.AddChild(new CollisionShape3D { Shape = shard.Shape });
            into.AddChild(piece);
            Lying.Enqueue(piece);
            var gone = piece.CreateTween();
            gone.TweenProperty(skin, "scale", Vector3.One * 0.01f, 0.5f).SetDelay(Mathf.Max(0.1f, Rules.Lie * (0.85f + 0.3f * GD.Randf())));
            gone.TweenCallback(Callable.From(piece.QueueFree));
        }
        while (Lying.Count > MostPieces && Lying.TryDequeue(out var old)) if (IsInstanceValid(old)) old.QueueFree();
        AnyBroke?.Invoke(this, at);
        Broke?.Invoke(this);
        if (IsInstanceValid(Skin)) Skin.Visible = false;
        RemoveFromGroup(Group);
        QueueFree();
    }

    // --- what else reaches them

    // A blow with the hands, a foot or a weapon, along with whoever it lands on
    public static void Swept(Combatant fighter, Strike strike)
    {
        if (strike.Cry || strike.Only != null) return;
        Vector3 from = fighter.Body.GlobalPosition;
        foreach (var node in fighter.GetTree().GetNodesInGroup(Group))
        {
            if (node is not Prop { Carrier: null, IsBroken: false } prop) continue;
            Vector3 at = prop.GlobalPosition;
            if (at.Y - prop.Extent.Y > from.Y + 2.1f || at.Y + prop.Extent.Y < from.Y || !CombatRules.InReach(from, fighter.Facing, strike.Range, strike.Arc, at, prop.Radius)) continue;
            Vector3 way = ((at - from) with { Y = 0f }).Normalized();
            // Not through a wall
            if (Area.Ray(fighter, from + Vector3.Up * 1.1f, at, out Vector3 point, out _, out var what) && what != prop && what is not Prop && what is not CharacterBody3D) continue;
            if (what != prop) point = at - way * prop.Radius;
            if (strike.Blade) prop.TakeCut(strike.Damage, point, way, Vector3.Down); else prop.TakeBlow(strike.Damage, point, way);
            Knocked?.Invoke(prop, point, 6f);
        }
    }

    // An explosion, a shock wave or a spell
    public static void Blast(Combatant self, Vector3 at, float radius, float damage, float arc = 7f, Vector3 facing = default)
    {
        foreach (var node in self.GetTree().GetNodesInGroup(Group))
        {
            if (node is not Prop { Carrier: null, IsBroken: false } prop || prop.GlobalPosition.DistanceTo(at) > radius + prop.Radius) continue;
            Vector3 way = prop.GlobalPosition - at;
            if (arc < 6.2f && facing.AngleTo(way with { Y = 0f }) > arc * 0.5f) continue;
            prop.TakeBlow(Mathf.Max(damage, 4f), prop.GlobalPosition, (way.Normalized() + Vector3.Up * 0.4f).Normalized());
        }
    }

    // Someone's body, or a part of it, driven into something. True if it was a prop and broke
    public static bool Rammed(GodotObject what, float damage, Vector3 at, Vector3 way)
    {
        if (what is not Prop prop) return false;
        prop.Push(way * Mathf.Min(damage * 2f, prop.Mass * 5f), at);
        return prop.Wear(damage, way * 3f, at) || prop.IsBroken;
    }
}
