using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// A practice post with a pole for a sword. It turns to whoever is near and swings from every side in turn, always the same order.
public partial class SwordRig : CharacterBody3D
{
    public Combatant Combatant { get; } = new() { Team = 1, MaxHealth = 1000f, Weight = 1.5f };
    public Sword Sword { get; } = new() { Parries = false, Catches = false, Damage = 10f, ThrustDamage = 8f, Knockback = 0.4f, WindUpTime = 0.2f, SwingTime = 0.26f };
    public SwordDrill Drill { get; }

    private Node3D _pole;
    private MeshInstance3D _arm, _lamp;
    private StandardMaterial3D _light;

    public SwordRig() => Drill = new SwordDrill { Sword = Sword, InTurn = true, Guards = false, Every = 1.2f };

    public override void _Ready()
    {
        SetMeta("surface", "wood");
        (CollisionLayer, CollisionMask) = (Combatant.FighterLayer, 1);
        AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.25f, Height = 1.9f }, Position = Vector3.Up * 0.95f });
        AddChild(Combatant);
        Sword.Fighter = Combatant;
        Combatant.Sword = Sword;
        AddChild(Sword);
        Combatant.Restore();
        Sword.Drawn = true;

        Material wood = CombatFx.Matt(new(0.36f, 0.22f, 0.12f)), pale = CombatFx.Matt(new(0.72f, 0.54f, 0.32f)), iron = CombatFx.Matt(new(0.35f, 0.36f, 0.4f), 0.7f);
        AddChild(CombatFx.Shape(new BoxMesh { Size = new(0.9f, 0.1f, 0.9f) }, wood, Vector3.Up * 0.05f));
        AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.09f, BottomRadius = 0.12f, Height = 1.9f, RadialSegments = 8, Rings = 0 }, wood, Vector3.Up * 0.95f));
        AddChild(CombatFx.Shape(new BoxMesh { Size = new(0.26f, 0.2f, 0.26f) }, iron, Vector3.Up * 1.4f));
        AddChild(_arm = CombatFx.Shape(new BoxMesh { Size = new(0.05f, 0.05f, 1f) }, iron));
        AddChild(_lamp = CombatFx.Shape(new SphereMesh { Radius = 0.09f, Height = 0.18f, RadialSegments = 8, Rings = 4 }, _light = CombatFx.Glow(Colors.White)));
        AddChild(_pole = new Node3D());
        _pole.AddChild(CombatFx.Shape(new BoxMesh { Size = new(0.045f, 0.045f, BladePose.Tip + 0.1f) }, pale, Vector3.Forward * (BladePose.Tip - 0.1f) * 0.5f));
        _pole.AddChild(CombatFx.Shape(new BoxMesh { Size = new(0.16f, 0.16f, 0.04f) }, iron, Vector3.Forward * BladePose.Guard));
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        var foe = GetTree().GetNodesInGroup(Combatant.Group).OfType<Combatant>().Where(c => c.Team != Combatant.Team && c.IsAlive).MinBy(c => c.Body.GlobalPosition.DistanceTo(GlobalPosition));
        if (foe != null && foe.Body.GlobalPosition.DistanceTo(GlobalPosition) < 5f && Combatant.Stunned <= 0f && Sword.State != SwordState.Swing)
        {
            Vector3 to = foe.Body.GlobalPosition - GlobalPosition;
            Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-to.X, -to.Z), 3f * dt), 0f);
        }
        Drill.Tick(dt, foe);
        Combatant.Tick(dt);
        Sword.Tick(dt);
        if (Combatant.Health < Combatant.MaxHealth * 0.3f) Combatant.Restore();
    }

    public override void _Process(double delta)
    {
        _pole.Transform = Sword.WasPose.InterpolateWith(Sword.Pose, (float)Engine.GetPhysicsInterpolationFraction());
        Vector3 from = Vector3.Up * 1.4f, grip = _pole.Position, way = grip - from;
        _arm.Transform = new Transform3D(Basis.LookingAt(way.Normalized(), Mathf.Abs(way.Normalized().Y) > 0.98f ? Vector3.Right : Vector3.Up).ScaledLocal(new Vector3(1f, 1f, way.Length())), from + way * 0.5f);
        // The lamp shows the side the next one comes from
        _lamp.Position = Vector3.Up * 2f + (Drill.Coming is { } side ? new Vector3(side.X, side.Y, 0f) * 0.28f : Vector3.Zero);
        _light.AlbedoColor = Combatant.Exposed > 0f ? CombatFx.Life : Drill.Coming != null ? CombatFx.Fire : new Color(0.5f, 0.5f, 0.5f);
    }
}
