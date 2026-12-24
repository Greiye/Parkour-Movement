using System;
using Godot;

namespace ParkourClasses;

// One set of numbers for a summoned fighter or a machine
public sealed record AllyStats(string Name, float Health, float Damage, float Range, float Every, float Speed, Color Paint)
{
    public float Size { get; init; } = 1f;
    public float Weight { get; init; } = 1f;
    public float Life { get; init; } = 18f;         // seconds
    public float Knockback { get; init; } = 2f;
    public float Poise { get; init; } = 8f;
    public float Stun { get; init; }
    public float Slow { get; init; }
    public bool Shoots { get; init; }
    public bool Flies { get; init; }                // at head height, over whatever is in the way
    public bool Holds { get; init; }                // stays where it was put
    public float Heals { get; init; }               // allies near it, each time it would strike
}

// Fights beside whoever called it: goes for the nearest foe, and otherwise keeps close to its owner.
public partial class Ally : CharacterBody3D
{
    public AllyStats Stats { get; init; }
    public Combatant Owner_ { get; init; }
    public Combatant Combatant { get; } = new();
    public Striker Striker { get; } = new();
    public Action<Combatant> OnHit { get; set; }

    private const float Sight = 14f, Leash = 18f, Beside = 2.4f;
    private float _wait = 0.6f, _age, _bob, _lunge;
    private Node3D _look;
    private Label3D _name;

    public static Ally Call(Combatant owner, AllyStats stats, Vector3 at)
    {
        var ally = new Ally { Stats = stats, Owner_ = owner, Position = at };
        owner.Body.GetParent().AddChild(ally);
        ally.GlobalPosition = at;
        CombatFx.Ring(ally.GetParent(), at + Vector3.Up * 0.05f, 1.2f, stats.Paint);
        CombatFx.Burst(ally.GetParent(), at + Vector3.Up, stats.Paint, 30);
        return ally;
    }

    public override void _Ready()
    {
        CollisionLayer = Combatant.FighterLayer;
        CollisionMask = 1;
        float tall = (Stats.Flies ? 0.6f : 1.8f) * Stats.Size;
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f * Stats.Size, Height = tall }, Position = Vector3.Up * tall * 0.5f });
        (Combatant.Team, Combatant.MaxHealth, Combatant.Weight, Combatant.Height) = (Owner_.Team, Stats.Health, Stats.Weight, tall);
        AddChild(Combatant);
        AddChild(Striker);
        Striker.Fighter = Combatant;
        Striker.HeightReach = 1.8f;
        Striker.Aim = _ => Wounds.Any();
        AddChild(_look = Stats.Flies ? Drone() : Figure());
        _look.Scale = Vector3.One * Stats.Size;
        AddChild(_name = new Label3D { Text = Stats.Name, Position = Vector3.Up * (tall + 0.3f), Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, PixelSize = 0.004f, FontSize = 40, OutlineSize = 12, Modulate = Stats.Paint });
        Combatant.Died += Leave;
    }

    private void Leave()
    {
        CombatFx.Burst(GetParent(), GlobalPosition + Vector3.Up, Stats.Paint, 30);
        QueueFree();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (!IsInstanceValid(Owner_) || !Owner_.IsInsideTree() || (_age += dt) > Stats.Life) { Leave(); return; }
        Combatant.Tick(dt);
        Striker.Tick(dt);
        _wait -= dt;
        bool able = Combatant.Stunned <= 0f && Combatant.HeldBy == null;
        Vector3 walk = able ? Think(dt) : Vector3.Zero;
        float up = Velocity.Y - 9.8f * dt;
        if (Stats.Flies)
        {
            float want = Area.Floor(Combatant, GlobalPosition).Y + 1.9f;
            up = Mathf.Clamp((want - GlobalPosition.Y) * 4f, -4f, 4f);
        }
        else if (IsOnFloor()) up = walk != Vector3.Zero && IsOnWall() ? 6f : 0f;     // hops over what is in its way
        Velocity = walk + Combatant.Push + Vector3.Up * up;
        if (!Combatant.Carried) MoveAndSlide();
        if (GlobalPosition.Y < -20f) QueueFree();

        _bob += dt * (3f + walk.Length() * 2.5f);
        _lunge = Mathf.MoveToward(_lunge, Striker is { IsBusy: true, HasLanded: false } ? -0.12f : Striker.IsBusy ? 0.35f : 0f, dt * 4f);
        _look.Position = new Vector3(0f, Mathf.Abs(Mathf.Sin(_bob)) * 0.05f, -_lunge);
        _look.Rotation = new Vector3(-_lunge * 0.6f, 0f, Mathf.Sin(_bob) * 0.04f);
    }

    private Vector3 Think(float dt)
    {
        Combatant foe = null;
        foreach (var c in Area.Within(Combatant, GlobalPosition + Vector3.Up, Sight))
            if (!c.Hidden && (Stats.Holds || c.Body.GlobalPosition.DistanceTo(Owner_.Body.GlobalPosition) < Leash)) { foe = c; break; }
        if (Stats.Heals > 0f && _wait <= 0f)
        {
            _wait = Stats.Every;
            foreach (var friend in Area.Within(Combatant, GlobalPosition + Vector3.Up, 5f, true)) friend.Heal(Stats.Heals);
            CombatFx.Ring(GetParent(), GlobalPosition + Vector3.Up * 0.05f, 5f, CombatFx.Life, 0.6f);
        }
        Vector3 to = ((foe ?? Owner_).Body.GlobalPosition - GlobalPosition) with { Y = 0f };
        float far = to.Length(), near = foe == null ? Beside : Stats.Shoots ? Stats.Range * 0.75f : Stats.Range * 0.8f;
        if (to.LengthSquared() > 0.01f) Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-to.X, -to.Z), 8f * dt), 0f);
        if (foe != null && far < Stats.Range + foe.Radius && _wait <= 0f && !Striker.IsBusy && Stats.Damage > 0f) Attack(foe);
        if (Stats.Holds || Striker.IsBusy || far <= near) return Vector3.Zero;
        return to.Normalized() * Stats.Speed * Combatant.Pace * (foe == null ? Mathf.Clamp(far - near, 0f, 1f) : 1f);
    }

    private void Attack(Combatant foe)
    {
        _wait = Stats.Every;
        if (!Stats.Shoots)
        {
            Striker.Begin(new Strike(Stats.Range, 1.8f, Stats.Damage, 0.3f, 0.3f) { Knockback = Stats.Knockback, Poise = Stats.Poise, Stun = Stats.Stun, Slow = Stats.Slow, OnHit = OnHit });
            return;
        }
        Vector3 from = GlobalPosition + Vector3.Up * (Stats.Flies ? 0.3f : 1.3f) * Stats.Size + Combatant.Facing * 0.5f;
        Projectile.Fire(new Projectile
        {
            Source = Combatant, Velocity = (Area.Middle(foe) - from).Normalized() * 20f, Trail = Stats.Paint, Life = 1.5f,
            Hit = new HitInfo { Damage = Stats.Damage, Knockback = Stats.Knockback, Poise = Stats.Poise, Slow = Stats.Slow, Stun = Stats.Stun }, Struck = (_, who, result) => { if (result == HitResult.Hit) OnHit?.Invoke(who); },
        }, from, CombatFx.Ball(Stats.Paint, 0.07f));
    }

    private Node3D Figure()
    {
        var root = new Node3D();
        var plate = CombatFx.Matt(Stats.Paint.Darkened(0.35f), 0.4f);
        var light = CombatFx.Glow(Stats.Paint);
        void Box(Vector3 size, Vector3 at, Material paint) => root.AddChild(CombatFx.Shape(new BoxMesh { Size = size }, paint, at));
        Box(new(0.5f, 0.6f, 0.28f), new(0f, 1.18f, 0f), plate);
        Box(new(0.26f, 0.28f, 0.26f), new(0f, 1.66f, 0f), plate);
        Box(new(0.2f, 0.05f, 0.02f), new(0f, 1.68f, -0.135f), light);
        Box(new(0.16f, 0.16f, 0.02f), new(0f, 1.25f, -0.145f), light);
        foreach (float side in new[] { -1f, 1f })
        {
            Box(new(0.18f, 0.8f, 0.2f), new(side * 0.15f, 0.42f, 0f), plate);
            Box(new(0.15f, 0.55f, 0.17f), new(side * 0.35f, 1.15f, -0.08f), plate);
        }
        if (!Stats.Shoots && Stats.Damage > 0f) Box(new(0.05f, 0.05f, 0.9f), new(0.36f, 0.95f, -0.5f), light);
        return root;
    }

    private Node3D Drone()
    {
        var root = new Node3D();
        root.AddChild(CombatFx.Shape(new SphereMesh { Radius = 0.18f, Height = 0.36f, RadialSegments = 10, Rings = 5 }, CombatFx.Matt(Stats.Paint.Darkened(0.4f), 0.6f), Vector3.Up * 0.3f));
        root.AddChild(CombatFx.Shape(new SphereMesh { Radius = 0.07f, Height = 0.14f, RadialSegments = 8, Rings = 4 }, CombatFx.Glow(Stats.Paint), new Vector3(0f, 0.3f, -0.15f)));
        root.AddChild(CombatFx.Shape(new TorusMesh { InnerRadius = 0.3f, OuterRadius = 0.34f }, CombatFx.Glow(new Color(Stats.Paint, 0.7f)), Vector3.Up * 0.3f));
        return root;
    }
}
