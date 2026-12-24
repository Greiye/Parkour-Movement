using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace WeaponCrafting;

// Core shapes to Godot meshes: flat shaded, coloured per vertex, one material for everything
public static class Meshes
{
    public static readonly StandardMaterial3D Paint = new() { VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, Roughness = 0.85f };

    public static Vector3 G(V3 v) => new((float)v.X, (float)v.Y, (float)v.Z);
    public static V3 V(Vector3 v) => new(v.X, v.Y, v.Z);
    public static Color Rgb(int c) => Color.Color8((byte)(c >> 16), (byte)(c >> 8), (byte)c);

    public static ArrayMesh Bake(IEnumerable<Tri> tris)
    {
        var p = new List<Vector3>(); var n = new List<Vector3>(); var c = new List<Color>();
        foreach (var t in tris)
        {
            // Godot's front faces wind clockwise
            Vector3 a = G(t.A), b = G(t.C), d = G(t.B), up = G((t.B - t.A).Cross(t.C - t.A).Unit); var col = Rgb(t.Rgb);
            p.Add(a); p.Add(b); p.Add(d); for (int i = 0; i < 3; i++) { n.Add(up); c.Add(col); }
        }
        var m = new ArrayMesh();
        if (p.Count == 0) return m;
        var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = p.ToArray(); arr[(int)Mesh.ArrayType.Normal] = n.ToArray(); arr[(int)Mesh.ArrayType.Color] = c.ToArray();
        m.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, arr);
        m.SurfaceSetMaterial(0, Paint);
        return m;
    }

    // Every facet of a part, for the bench and the mat
    public static ArrayMesh Bake(Part part)
    {
        var tris = new List<Tri>();
        foreach (var (f, i) in part.Visible())
        {
            int rgb = GameMesh.Colour(part, f.Skin);
            // Facets differ a little so each cut reads. A blunt edge goes pale.
            double tone = 1 + (part.Material.Stone ? 0.16 : 0.07) * Math.Sin(f.N.X * 7 + f.N.Z * 11 + f.N.Y * 5) - (part.Material.Stone ? 0 : 0.05 * Math.Abs(f.N.Z));
            rgb = GameMesh.Shade(rgb, tone);
            for (int k = 1; k + 1 < f.P.Count; k++) tris.Add(new(f.P[0], f.P[k], f.P[k + 1], rgb));
        }
        return Bake(tris);
    }

    public static ArrayMesh Bake(Weapon w) => Bake(GameMesh.Build(w));

    // As a hand in a game holds it: the grip at the origin, -Z along the handle, +Y away from the striking side
    public static ArrayMesh InHand(Weapon w)
    {
        V3 Turn(V3 p) => new(p.X, p.Z, w.GripY - p.Y);
        return Bake(GameMesh.Build(w).Select(t => new Tri(Turn(t.A), Turn(t.B), Turn(t.C), t.Rgb)));
    }

    public static MeshInstance3D Box(Node parent, Vector3 size, Vector3 at, int rgb, float tilt = 0)
    {
        var m = new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, RotationDegrees = new(0, tilt, 0), MaterialOverride = new StandardMaterial3D { AlbedoColor = Rgb(rgb), Roughness = 0.9f } };
        parent.AddChild(m);
        return m;
    }

    public static MeshInstance3D Log(Node parent, float r, float h, Vector3 at, int rgb, int sides = 9)
    {
        var m = new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = r * 0.96f, BottomRadius = r, Height = h, RadialSegments = sides, Rings = 0 }, Position = at, MaterialOverride = new StandardMaterial3D { AlbedoColor = Rgb(rgb), Roughness = 0.95f } };
        parent.AddChild(m);
        return m;
    }
}
