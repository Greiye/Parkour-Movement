using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Whoever is within some distance of a point, and hitting all of them at once.
public static class Area
{
    public static List<Combatant> Within(Combatant self, Vector3 at, float radius, bool allies = false)
    {
        // By hand over the registry: this runs every physics frame for every placed trap or ward,
        // so no group scan and no LINQ iterators. Nearest first, ties keep registry order.
        var found = new List<Combatant>();
        var all = Combatant.All;
        for (int i = 0; i < all.Count; i++)
        {
            var c = all[i];
            if (!c.IsAlive || c.IsQueuedForDeletion() || (c.Team == self.Team) != allies) continue;
            float reach = radius + c.Radius, dist = Middle(c).DistanceSquaredTo(at);
            if (dist > reach * reach) continue;
            int j = found.Count;
            while (j > 0 && Middle(found[j - 1]).DistanceSquaredTo(at) > dist) j--;
            found.Insert(j, c);
        }
        return found;
    }

    public static Vector3 Middle(Combatant c) => c.Body.GlobalPosition + Vector3.Up * Mathf.Min(1f, c.Height * 0.55f);

    // Away from the centre, or the hit's own direction if it has one. Arc and facing leave out those to the side.
    public static List<Combatant> Hit(Combatant self, Vector3 at, float radius, HitInfo hit, float arc = 7f, Vector3 facing = default, Action<Combatant> each = null)
    {
        var struck = new List<Combatant>();
        Prop.Blast(self, at, radius, hit.Damage, arc, facing);
        foreach (var foe in Within(self, at, radius))
        {
            Vector3 out_ = (foe.Body.GlobalPosition - at) with { Y = 0f };
            if (arc < 6.2f && out_.LengthSquared() > 0.04f && facing.AngleTo(out_) > arc * 0.5f) continue;
            Vector3 way = hit.Direction != Vector3.Zero ? hit.Direction : out_.LengthSquared() > 0.01f ? out_.Normalized() : self.Facing;
            if (foe.Take(hit with { Source = self, Direction = way, On = hit.On ?? Wounds.All }) is not HitResult.Hit) continue;
            struck.Add(foe);
            each?.Invoke(foe);
        }
        return struck;
    }

    // The first solid thing between two points
    public static bool Ray(Combatant self, Vector3 from, Vector3 to, out Vector3 point, out Vector3 normal, out GodotObject what, uint mask = 1)
    {
        using var query = PhysicsRayQueryParameters3D.Create(from, to, mask, self.Own);
        using var hit = self.Body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        bool any = hit.Count > 0;
        (point, normal, what) = any ? (hit["position"].AsVector3(), hit["normal"].AsVector3(), hit["collider"].AsGodotObject()) : (to, Vector3.Up, null);
        return any;
    }

    // The floor under a point, looked for from a little above it
    public static Vector3 Floor(Combatant self, Vector3 at, float above = 1.2f, float below = 6f)
        => Ray(self, at + Vector3.Up * above, at + Vector3.Down * below, out var point, out _, out _) ? point : at;
}
