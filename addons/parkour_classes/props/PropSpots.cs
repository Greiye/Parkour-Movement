using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Keeps places where props stand, and puts a new one there some time after the last was broken or carried off.
//   spots.Add(PropKind.Chair, floor, yaw);
//   spots.Scatter(PropKind.All, 12, area, seed);     // at random, for a level that makes itself
public partial class PropSpots : Node3D
{
    private sealed class Spot { public PropKind Kind; public Vector3 At; public float Yaw, Gone; public Prop Prop; }

    private readonly List<Spot> _spots = new();
    private bool _on = true;

    // Off clears them all away
    public bool On
    {
        get => _on;
        set { if (_on == value) return; _on = value; if (value) Restock(); else foreach (var spot in _spots) Clear(spot); }
    }

    public int Count => _spots.Count;

    public IEnumerable<Prop> Standing { get { foreach (var spot in _spots) if (IsInstanceValid(spot.Prop) && !spot.Prop.IsBroken) yield return spot.Prop; } }

    // floor: in the world. Several may stand on one another if they are added from the bottom up
    public Prop Add(PropKind kind, Vector3 floor, float yaw = 0f)
    {
        var spot = new Spot { Kind = kind, At = floor, Yaw = yaw };
        _spots.Add(spot);
        if (_on) Stock(spot);
        return spot.Prop;
    }

    // Anywhere in a box that the floor reaches, clear of walls, of each other and of anything else that stands there. Fewer if it is full. The world must have had a physics step.
    public List<Prop> Scatter(IReadOnlyList<PropKind> kinds, int count, Aabb area, ulong seed)
    {
        var random = new RandomNumberGenerator { Seed = seed };
        var placed = new List<Prop>();
        var taken = new List<(Vector3 At, float Radius)>();
        var space = GetWorld3D().DirectSpaceState;
        for (int tries = 0; tries < count * 12 && placed.Count < count; tries++)
        {
            var kind = kinds[random.RandiRange(0, kinds.Count - 1)];
            Vector3 size = kind.Mesh.GetAabb().Size, at = area.Position + area.Size * new Vector3(random.Randf(), 1f, random.Randf());
            using var down = PhysicsRayQueryParameters3D.Create(at, at + Vector3.Down * (area.Size.Y + 0.2f), 1);
            using var hit = space.IntersectRay(down);
            if (hit.Count == 0 || hit["normal"].AsVector3().Y < 0.95f) continue;
            at = hit["position"].AsVector3();
            float radius = new Vector2(size.X, size.Z).Length() * 0.5f;
            if (taken.Exists(t => t.At.DistanceTo(at) < t.Radius + radius + 0.15f)) continue;
            using var room = new PhysicsShapeQueryParameters3D { Shape = new CylinderShape3D { Radius = radius, Height = size.Y }, Transform = new Transform3D(Basis.Identity, at + Vector3.Up * (size.Y * 0.5f + 0.08f)), CollisionMask = 1 | 2 | Combatant.FighterLayer };
            if (space.IntersectShape(room, 1).Count > 0) continue;
            taken.Add((at, radius));
            placed.Add(Add(kind, at, random.RandfRange(0f, Mathf.Tau)));
        }
        return placed;
    }

    // Everything back as it was
    public void Restock()
    {
        foreach (var spot in _spots) Clear(spot);
        if (_on) foreach (var spot in _spots) Stock(spot);
    }

    // Only the ones that are gone, or not where they belong
    public void Mend()
    {
        if (!_on) return;
        foreach (var spot in _spots)
            if (!IsInstanceValid(spot.Prop) || spot.Prop.IsBroken || spot.Prop.Health < spot.Kind.Health || spot.Prop.GlobalPosition.DistanceTo(spot.At + Vector3.Up * spot.Prop.Extent.Y) > 0.3f) { Clear(spot); Stock(spot); }
    }

    // Forgets the places too
    public void Empty() { foreach (var spot in _spots) Clear(spot); _spots.Clear(); }

    private static void Clear(Spot spot)
    {
        if (IsInstanceValid(spot.Prop) && spot.Prop.Carrier == null) spot.Prop.QueueFree();
        (spot.Prop, spot.Gone) = (null, 0f);
    }

    private void Stock(Spot spot) => (spot.Prop, spot.Gone) = (Prop.Spawn(this, spot.Kind, ToLocal(spot.At), spot.Yaw - GlobalRotation.Y), 0f);

    public override void _PhysicsProcess(double delta)
    {
        if (!_on || Prop.Rules.Back <= 0f) return;
        foreach (var spot in _spots)
        {
            if (IsInstanceValid(spot.Prop) && !spot.Prop.IsBroken) continue;
            spot.Gone += (float)delta;
            if (spot.Gone >= Prop.Rules.Back && !Crowded(spot)) Stock(spot);
        }
    }

    // Not while someone, or another prop, is where it goes
    private bool Crowded(Spot spot)
    {
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group)) if (node is Combatant c && c.Body.GlobalPosition.DistanceTo(spot.At) < 2f) return true;
        // A little smaller than it is, as it may stand against another or on it
        Vector3 size = spot.Kind.Mesh.GetAabb().Size;
        using var room = new PhysicsShapeQueryParameters3D { Shape = new BoxShape3D { Size = size * 0.85f }, Transform = new Transform3D(new Basis(Vector3.Up, spot.Yaw), spot.At + Vector3.Up * (size.Y * 0.5f + 0.02f)), CollisionMask = 1 | 2 | Combatant.FighterLayer };
        return GetWorld3D().DirectSpaceState.IntersectShape(room, 1).Count > 0;
    }
}
