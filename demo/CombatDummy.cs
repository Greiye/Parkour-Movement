using Godot;
using ParkourClasses;
using ParkourWeapons;

public enum DummyMode { Idle, Guard, Attack }

// Something to try the classes on: it stands there, blocks, or swings every two seconds.
public partial class CombatDummy : CharacterBody3D, IDamageable
{
    [Export] public DummyMode Mode { get; set; }
    [Export] public float AttackEvery { get; set; } = 2f;
    [Export] public float DownTime { get; set; } = 3f;

    public Combatant Combatant { get; } = new() { Team = 1 };
    public Striker Striker { get; } = new();

    private readonly float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private Node3D _model;
    private StandardMaterial3D _skin;
    private float _attackIn, _down;
    private Vector3 _home;

    public override void _Ready()
    {
        CollisionLayer = Combatant.FighterLayer;
        CollisionMask = 1 | Combatant.FighterLayer;
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f }, Position = Vector3.Up * 0.9f });
        AddChild(Combatant);
        AddChild(Striker);
        Striker.Fighter = Combatant;
        _attackIn = AttackEvery;
        _home = GlobalPosition;

        _skin = new StandardMaterial3D();
        AddChild(_model = new Node3D());
        _model.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.3f, Height = 1.8f, Material = _skin }, Position = Vector3.Up * 0.9f });
        // Shows which way it faces
        _model.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.12f, 0.12f, 0.35f), Material = _skin }, Position = new Vector3(0f, 1.5f, -0.35f) });

        Combatant.Died += () => { _down = DownTime; Striker.Cancel(); CollisionLayer = 0; };
    }

    public void TakeHit(float damage, Vector3 point, Vector3 direction)
        => Combatant.Take(new HitInfo { Damage = damage, Direction = new Vector3(direction.X, 0f, direction.Z).Normalized(), BackstabMult = 1.5f });

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (_down > 0f && (_down -= dt) <= 0f) { Combatant.Restore(); CollisionLayer = Combatant.FighterLayer; }
        bool able = Combatant.IsAlive && Combatant.Stunned <= 0f && Combatant.HeldBy == null;
        if (Mode == DummyMode.Guard) Combatant.Guarding = able;
        if (Mode == DummyMode.Attack && able) Attack(dt);
        Combatant.Tick(dt);
        Striker.Tick(dt);
        Show();

        if (Combatant.Carried) { Velocity = Vector3.Zero; return; }
        Vector3 push = Combatant.Push;
        Velocity = new Vector3(push.X, IsOnFloor() ? 0f : Velocity.Y - _gravity * dt, push.Z);
        MoveAndSlide();
        if (GlobalPosition.Y < -20f) { GlobalPosition = _home; Velocity = Vector3.Zero; } // thrown off the map
    }

    private void Attack(float dt)
    {
        if (Striker.IsBusy) return;
        Combatant foe = null;
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
            if (node is Combatant c && c.Team != Combatant.Team && c.IsAlive && c.GlobalPosition.DistanceTo(GlobalPosition) < (c.Hidden ? 1.5f : 6f)) foe = c;
        if (foe == null) return;
        Vector3 to = foe.GlobalPosition - GlobalPosition;
        Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-to.X, -to.Z), 2f * dt), 0f);
        if ((_attackIn -= dt) > 0f) return;
        _attackIn = AttackEvery;
        Striker.Begin(new Strike(1.45f, 1.6f, 10f, 0.5f, 0.3f));
    }

    private new void Show()
    {
        _model.Rotation = new Vector3(Combatant.IsAlive ? 0f : Mathf.Pi / 2f, 0f, 0f);
        _skin.AlbedoColor = !Combatant.IsAlive ? new Color(0.35f, 0.35f, 0.38f)
            : Combatant.Stunned > 0f ? new Color(0.95f, 0.85f, 0.3f)
            : Striker is { IsBusy: true, HasLanded: false } ? new Color(1f, 0.35f, 0.2f)
            : Combatant.Guarding ? new Color(0.35f, 0.55f, 0.9f) : new Color(0.75f, 0.6f, 0.5f);
    }
}
