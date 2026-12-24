using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// Something left in the world that acts on whoever comes near: a trap, a ward, a burning patch, a healing circle.
// It springs once, unless Every says it goes on acting. With End set it is a line, such as a tripwire.
public partial class Placed : Node3D
{
    public const string Group = "placed";

    public Combatant Source { get; init; }
    public string Kind { get; init; } = "";
    public float Radius { get; init; } = 0.7f;
    public Vector3? End { get; init; }
    public float ArmTime { get; init; } = 0.4f;
    public float Life { get; init; } = 60f;
    public float Every { get; init; }                               // seconds between, for the lasting kind
    public bool ForAllies { get; init; }
    public Node3D Carrier { get; init; }                            // follows this
    public Action<Placed, Combatant> Sprung { get; init; }

    public Color Color { get; init; } = Colors.White;
    public bool Hum { get; init; } = true;                          // a ring on the ground that shows how far it reaches

    public bool IsArmed => _age >= ArmTime;
    public Vector3 Middle => End is { } end ? (GlobalPosition + end) * 0.5f : GlobalPosition;
    private readonly Dictionary<Combatant, float> _next = new();
    private float _age;

    public static Placed Put(Placed placed, Vector3 at, Node3D look, Vector3? up = null)
    {
        placed.Source.Body.GetParent().AddChild(placed);
        placed.AddToGroup(Group);
        placed.GlobalPosition = at;
        if (up is { } n && n.Dot(Vector3.Up) < 0.99f) placed.GlobalBasis = new Basis(new Quaternion(Vector3.Up, n.Normalized()));
        if (look != null) placed.AddChild(look);
        if (placed.Hum && placed.End == null)
        {
            placed.AddChild(CombatFx.Shape(new TorusMesh { InnerRadius = placed.Radius * 0.96f, OuterRadius = placed.Radius }, CombatFx.Glow(new Color(placed.Color, 0.7f)), Vector3.Up * 0.03f));
            if (placed.Every > 0f) placed.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = placed.Radius, BottomRadius = placed.Radius, Height = 0.02f, Rings = 0 }, CombatFx.Glow(new Color(placed.Color, 0.16f)), Vector3.Up * 0.02f));
        }
        if (placed.End is { } end)
        {
            var wire = CombatFx.Shape(new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.012f, Height = at.DistanceTo(end), RadialSegments = 4, Rings = 0 }, CombatFx.Glow(placed.Color));
            wire.TopLevel = true;
            placed.AddChild(wire);
            wire.GlobalTransform = CombatFx.Along(at, end);
        }
        return placed;
    }

    public static IEnumerable<Placed> Of(Combatant source) => source.GetTree().GetNodesInGroup(Group).OfType<Placed>().Where(p => p.Source == source && !p.IsQueuedForDeletion());

    // The oldest goes when there are more than this many
    public static void Limit(Combatant source, int most, string kind = null)
    {
        var all = Of(source).Where(p => kind == null || p.Kind == kind).ToList();
        for (int i = 0; i < all.Count - most; i++) all[i].QueueFree();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (!IsInstanceValid(Source) || !Source.IsInsideTree() || (_age += dt) > Life) { QueueFree(); return; }
        if (Carrier != null) { if (IsInstanceValid(Carrier) && Carrier.IsInsideTree()) GlobalPosition = Carrier.GlobalPosition; else { QueueFree(); return; } }
        if (!IsArmed) return;
        foreach (var someone in Near())
        {
            if (Every <= 0f) { Spring(someone); return; }
            if (_next.GetValueOrDefault(someone) > _age) continue;
            _next[someone] = _age + Every;
            Sprung?.Invoke(this, someone);
        }
    }

    // Set off by hand counts too. The nearest one in reach takes it.
    public void Spring(Combatant victim)
    {
        if (IsQueuedForDeletion()) return;
        QueueFree();
        CombatFx.Ring(GetParent(), GlobalPosition + Vector3.Up * 0.05f, Radius * 1.6f, Color);
        Sprung?.Invoke(this, victim);
    }

    public List<Combatant> Near(float extra = 0f)
        => End is not { } end ? Area.Within(Source, GlobalPosition + Vector3.Up * (Radius < 1.5f ? 0.5f : 0f), Radius + extra + (Radius < 1.5f ? 0.3f : 0.6f), ForAllies)
            : Area.Within(Source, Middle, GlobalPosition.DistanceTo(end) * 0.5f + 0.5f, ForAllies).Where(c =>
            {
                Vector3 feet = c.Body.GlobalPosition;
                var pair = Geometry3D.GetClosestPointsBetweenSegments(GlobalPosition, end, feet, feet + Vector3.Up * c.Height);
                return pair[0].DistanceTo(pair[1]) < c.Radius + 0.05f + extra;
            }).ToList();
}
