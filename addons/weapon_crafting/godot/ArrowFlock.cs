using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace WeaponCrafting;

// Every arrow in the world, moved with simple math and one ray a step each. There are no physics bodies.
// What an arrow hits says what it is made of with SetMeta("surface", "body", "wood", "stone", "straw" or "ground").
public partial class ArrowFlock : Node3D
{
    public const int Most = 20;
    public sealed class Arrow { public ArrowKind Kind; public MeshInstance3D Node; public Vector3 At, Speed; public double Damage; public bool Flying = true, Struck; public float Age; }

    public event Action<Arrow, Node3D, string, Vector3> Hit;     // the first thing it strikes: the arrow, the collider, the surface, where
    public event Action<Arrow> Broke;
    public readonly List<Arrow> All = new();                     // oldest first
    public Random Rng = new(3);
    public float Gravity = 9.8f;
    private static readonly Dictionary<string, ArrayMesh> _mesh = new();
    public static ArrayMesh Mesh(ArrowKind k) => _mesh.TryGetValue(k.Id, out var m) ? m : _mesh[k.Id] = Meshes.Bake(BowMesh.Arrow(k));

    // At is where the point starts
    public Arrow Fire(ArrowKind kind, Vector3 at, Vector3 speed, double damage)
    {
        All.RemoveAll(o => !IsInstanceValid(o.Node));            // whatever it was stuck in is gone
        while (All.Count >= Most) Remove(All.FirstOrDefault(o => !o.Flying) ?? All[0]);
        var a = new Arrow { Kind = kind, At = at, Speed = speed, Damage = damage, Node = new MeshInstance3D { Mesh = Mesh(kind), TopLevel = true } };
        AddChild(a.Node); All.Add(a); Place(a);
        return a;
    }

    public void Remove(Arrow a) { All.Remove(a); if (IsInstanceValid(a.Node)) a.Node.QueueFree(); }
    public void Clear() { foreach (var a in All.ToArray()) Remove(a); }

    // Takes back what lies or sticks within reach
    public List<ArrowKind> PickNear(Vector3 at, float reach)
    {
        All.RemoveAll(o => !IsInstanceValid(o.Node));
        var got = All.Where(a => !a.Flying && Middle(a).DistanceTo(at) < reach).ToList();
        foreach (var a in got) Remove(a);
        return got.Select(a => a.Kind).ToList();
    }
    private static Vector3 Middle(Arrow a) => a.Node.GlobalTransform * new Vector3(0, 0, (float)-BowMesh.ArrowLength / 2);

    private static void Place(Arrow a)
    {
        if (a.Speed.LengthSquared() < 1e-6f) return;
        Vector3 d = a.Speed.Normalized(); var b = Basis.LookingAt(d, Math.Abs(d.Y) > 0.99f ? Vector3.Right : Vector3.Up);
        a.Node.GlobalTransform = new(b, a.At - d * (float)BowMesh.ArrowLength);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (All.Count == 0) return;
        var space = GetWorld3D().DirectSpaceState; float dt = (float)delta;
        for (int i = All.Count - 1; i >= 0; i--)
        {
            var a = All[i];
            if (!a.Flying) continue;
            if ((a.Age += dt) > 8) { Remove(a); continue; }
            Vector3 from = a.At, to = from + a.Speed * dt + Vector3.Down * (Gravity * dt * dt / 2); a.Speed += Vector3.Down * Gravity * dt;
            var hit = space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to));
            if (hit.Count == 0) { a.At = to; Place(a); continue; }
            Strike(a, (Vector3)hit["position"], (Vector3)hit["normal"], hit["collider"].As<Node3D>());
        }
    }

    private void Strike(Arrow a, Vector3 at, Vector3 up, Node3D on)
    {
        string s = on != null && on.HasMeta("surface") ? (string)on.GetMeta("surface") : "ground"; bool first = !a.Struck; a.Struck = true;
        if (first)
        {
            Hit?.Invoke(a, on, s, at);
            double odds = s switch { "body" => a.Kind.InBody, "wood" => a.Kind.InWood, "stone" => a.Kind.OnStone, _ => 0 };
            if (Rng.NextDouble() < odds) { Remove(a); Broke?.Invoke(a); return; }
        }
        if (first && a.Kind.Sticks && s != "stone")
        {
            // It goes in, and moves with what it is in
            a.At = at + a.Speed.Normalized() * (s == "wood" ? 0.05f : 0.11f); Place(a); a.Flying = false; a.Speed = Vector3.Zero;
            if (on == null) return;
            var was = a.Node.GlobalTransform; a.Node.TopLevel = false; a.Node.Reparent(on); a.Node.GlobalTransform = was;
            return;
        }
        // It bounces, and lies down on the first level place it reaches slowly
        a.At = at + up * 0.012f; float into = a.Speed.Dot(up);
        if (up.Y > 0.7f && (!first || a.Speed.Length() < 4))
        {
            a.Speed = new(a.Speed.X, 0, a.Speed.Z); if (a.Speed.LengthSquared() < 0.01f) a.Speed = new(0, 0, -1);
            Place(a); a.Flying = false; a.Speed = Vector3.Zero; return;
        }
        a.Speed = (a.Speed - up * into * 1.6f) * (first ? 0.12f : 0.4f); Place(a);
    }
}
