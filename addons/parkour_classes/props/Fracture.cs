using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Breaks a mesh into pieces by cutting it in two over and over, after Destronoi by George Power (see THIRD_PARTY.md), in C#. Added here: loose parts
// such as a chair's legs come apart whole, the texture is kept, and hollow things break into boards with a thickness instead of solid lumps.
public static class Fracture
{
    public readonly record struct Shard(ArrayMesh Mesh, Vector3 Centre, Shape3D Shape, float Volume);

    private struct Corner { public Vector3 P, N; public Vector2 T; }
    private readonly record struct Tri(Corner A, Corner B, Corner C, bool Inside);

    private const float Grain = 0.0005f;    // corners closer than this are the same one

    // wall: how thick the boards of a hollow thing are, 0 for a solid one
    public static List<Shard> Break(Mesh mesh, int pieces, float wall, Material inside, ulong seed = 1)
    {
        var random = new RandomNumberGenerator { Seed = seed };
        var parts = Islands(Read(mesh));
        while (parts.Count < pieces)
        {
            int most = 0;
            for (int i = 1; i < parts.Count; i++) if (Size(parts[i]) > Size(parts[most])) most = i;
            var whole = parts[most];
            var box = Bounds(whole);
            // Across the longest way more often than not, and not quite through the middle
            Vector3 way = new Vector3(random.Randfn(), random.Randfn(), random.Randfn()).Normalized();
            way[(int)box.Size.MaxAxisIndex()] += way[(int)box.Size.MaxAxisIndex()] < 0f ? -0.9f : 0.9f;
            way = way.Normalized();
            Vector3 at = box.GetCenter() + box.Size * new Vector3(random.RandfRange(-0.15f, 0.15f), random.RandfRange(-0.15f, 0.15f), random.RandfRange(-0.15f, 0.15f));
            var (over, under) = Cut(whole, new Plane(way, at), wall);
            if (over.Count == 0 || under.Count == 0) break;
            parts.RemoveAt(most);
            parts.AddRange(wall > 0f ? [over] : Islands(over));
            parts.AddRange(wall > 0f ? [under] : Islands(under));
        }
        parts.Sort((a, b) => Size(b).CompareTo(Size(a)));
        var shards = new List<Shard>();
        for (int i = 0; i < Mathf.Min(parts.Count, pieces); i++) if (Made(parts[i], mesh.SurfaceGetMaterial(0), inside, wall) is { } shard) shards.Add(shard);
        return shards;
    }

    private static List<Tri> Read(Mesh mesh)
    {
        var tris = new List<Tri>();
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arrays = mesh.SurfaceGetArrays(s);
            Vector3[] points = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array(), normals = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
            Vector2[] uvs = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
            int[] index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            Corner At(int i) { int k = index.Length > 0 ? index[i] : i; return new Corner { P = points[k], N = normals[k], T = uvs.Length > 0 ? uvs[k] : default }; }
            for (int i = 0; i + 2 < (index.Length > 0 ? index.Length : points.Length); i += 3) tris.Add(new(At(i), At(i + 1), At(i + 2), false));
        }
        return tris;
    }

    private static Vector3I Key(Vector3 p) => new(Mathf.RoundToInt(p.X / Grain), Mathf.RoundToInt(p.Y / Grain), Mathf.RoundToInt(p.Z / Grain));

    private static Aabb Bounds(List<Tri> tris)
    {
        var box = new Aabb(tris[0].A.P, Vector3.Zero);
        foreach (var t in tris) box = box.Expand(t.A.P).Expand(t.B.P).Expand(t.C.P);
        return box;
    }

    private static float Size(List<Tri> tris) { var size = Bounds(tris).Size; return (size.X + 0.01f) * (size.Y + 0.01f) * (size.Z + 0.01f); }

    // What hangs together, by shared corners
    private static List<List<Tri>> Islands(List<Tri> tris)
    {
        var root = new Dictionary<Vector3I, Vector3I>();
        Vector3I Find(Vector3I k) { while (root.TryGetValue(k, out var up) && up != k) k = up; return k; }
        foreach (var t in tris)
        {
            Vector3I a = Find(Key(t.A.P)), b = Find(Key(t.B.P)), c = Find(Key(t.C.P));
            root[a] = root[b] = root[c] = a;
        }
        var found = new Dictionary<Vector3I, List<Tri>>();
        foreach (var t in tris)
        {
            var k = Find(Key(t.A.P));
            if (!found.TryGetValue(k, out var list)) found[k] = list = new();
            list.Add(t);
        }
        return new(found.Values);
    }

    private static (List<Tri> Over, List<Tri> Under) Cut(List<Tri> tris, Plane plane, float wall)
    {
        List<Tri> over = new(), under = new();
        var rim = new List<(Corner From, Corner To)>();
        foreach (var t in tris)
        {
            Corner[] c = [t.A, t.B, t.C];
            float[] d = [plane.DistanceTo(t.A.P), plane.DistanceTo(t.B.P), plane.DistanceTo(t.C.P)];
            for (int i = 0; i < 3; i++) if (Mathf.Abs(d[i]) < Grain) d[i] = Grain;       // never quite on it
            if (d[0] > 0f && d[1] > 0f && d[2] > 0f) { over.Add(t); continue; }
            if (d[0] < 0f && d[1] < 0f && d[2] < 0f) { under.Add(t); continue; }
            // One corner is alone on its side
            int lone = (d[0] > 0f) == (d[1] > 0f) ? 2 : (d[1] > 0f) == (d[2] > 0f) ? 0 : 1, n = (lone + 1) % 3, m = (lone + 2) % 3;
            Corner p = Between(c[lone], c[n], d[lone] / (d[lone] - d[n])), q = Between(c[lone], c[m], d[lone] / (d[lone] - d[m]));
            var (one, two) = d[lone] > 0f ? (over, under) : (under, over);
            one.Add(new(c[lone], p, q, t.Inside));
            two.Add(new(p, c[n], c[m], t.Inside));
            two.Add(new(p, c[m], q, t.Inside));
            if (!t.Inside || wall <= 0f) rim.Add((p, q));
        }
        if (wall > 0f) foreach (var (p, q) in rim)
        {
            // The edge of the board
            Corner pin = p with { P = p.P - p.N * wall }, qin = q with { P = q.P - q.N * wall };
            foreach (var (side, normal) in new[] { (over, -plane.Normal), (under, plane.Normal) }) { Face(side, p, q, qin, normal); Face(side, p, qin, pin, normal); }
        }
        else foreach (var loop in Loops(rim))
        {
            var middle = new Corner();
            foreach (var c in loop) { middle.P += c.P / loop.Count; middle.T += c.T / loop.Count; }
            for (int i = 0; i < loop.Count; i++)
                foreach (var (side, normal) in new[] { (over, -plane.Normal), (under, plane.Normal) }) Face(side, middle, loop[i], loop[(i + 1) % loop.Count], normal);
        }
        return (over, under);
    }

    private static Corner Between(Corner a, Corner b, float t) => new() { P = a.P.Lerp(b.P, t), N = a.N.Lerp(b.N, t).Normalized(), T = a.T.Lerp(b.T, t) };

    // Godot's front is clockwise
    private static void Face(List<Tri> to, Corner a, Corner b, Corner c, Vector3 normal)
    {
        a.N = b.N = c.N = normal;
        Vector3 across = (b.P - a.P).Cross(c.P - a.P);
        if (across.LengthSquared() < 1e-14f) return;
        to.Add(across.Dot(normal) > 0f ? new(a, c, b, true) : new(a, b, c, true));
    }

    private static List<List<Corner>> Loops(List<(Corner From, Corner To)> cuts)
    {
        var next = new Dictionary<Vector3I, List<int>>();
        for (int i = 0; i < cuts.Count; i++)
            foreach (var end in new[] { cuts[i].From, cuts[i].To })
            {
                if (!next.TryGetValue(Key(end.P), out var list)) next[Key(end.P)] = list = new();
                list.Add(i);
            }
        var loops = new List<List<Corner>>();
        var used = new bool[cuts.Count];
        for (int i = 0; i < cuts.Count; i++)
        {
            if (used[i]) continue;
            used[i] = true;
            var loop = new List<Corner> { cuts[i].From, cuts[i].To };
            for (int guard = 0; guard < cuts.Count; guard++)
            {
                var end = Key(loop[^1].P);
                int k = next[end].FindIndex(j => !used[j]);
                if (k < 0) break;
                k = next[end][k];
                used[k] = true;
                loop.Add(Key(cuts[k].From.P) == end ? cuts[k].To : cuts[k].From);
            }
            if (Key(loop[^1].P) == Key(loop[0].P)) loop.RemoveAt(loop.Count - 1);
            if (loop.Count >= 3) loops.Add(loop);
        }
        return loops;
    }

    private static Shard? Made(List<Tri> tris, Material skin, Material inside, float wall)
    {
        var box = Bounds(tris);
        if (box.Size.Length() < 0.02f) return null;
        Vector3 centre = box.GetCenter();
        SurfaceTool outer = new(), inner = new();
        outer.Begin(Mesh.PrimitiveType.Triangles);
        inner.Begin(Mesh.PrimitiveType.Triangles);
        int outers = 0, inners = 0;
        var points = new List<Vector3>();
        void Put(SurfaceTool tool, Corner c, Vector3 normal) { tool.SetNormal(normal); tool.SetUV(c.T); tool.AddVertex(c.P - centre); points.Add(c.P - centre); }
        foreach (var t in tris)
        {
            var tool = t.Inside ? inner : outer;
            if (t.Inside) inners++; else outers++;
            Put(tool, t.A, t.A.N); Put(tool, t.B, t.B.N); Put(tool, t.C, t.C.N);
            if (t.Inside || wall <= 0f) continue;
            // The back of the board
            inners++;
            foreach (var c in new[] { t.A, t.C, t.B }) Put(inner, c with { P = c.P - c.N * wall }, -c.N);
        }
        var mesh = new ArrayMesh();
        if (outers > 0) { outer.Commit(mesh); mesh.SurfaceSetMaterial(0, skin); }
        if (inners > 0) { inner.Commit(mesh); mesh.SurfaceSetMaterial(mesh.GetSurfaceCount() - 1, inside); }
        // A box round it is steadier than a hull where it is thin
        Shape3D shape = new BoxShape3D { Size = box.Size.Max(new Vector3(0.02f, 0.02f, 0.02f)) };
        if (box.Size[(int)box.Size.MinAxisIndex()] > 0.04f && mesh.CreateConvexShape(true, true) is { } hull && hull.Points.Length >= 4) shape = hull;
        return new(mesh, centre, shape, box.Size.X * box.Size.Y * box.Size.Z);
    }
}
