using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using Godot;

namespace BuildingModule;

// One box of a building. Color is its -x/-z side, Back its +x/+z side (they only differ on painted edge walls).
// Part names the piece it came from, "block" or "wall".
public sealed record BuildingBox(Transform3D At, Vector3 Size, Color Color, Color Back, string Surface, string Part);

// Furniture, baked to simple shapes: b box, c cylinder, s sphere, t torus.
public sealed record BuildingShape(char Shape, Transform3D At, float[] Dims, Color Color, bool Glows);

// A dungeon prop placed in the sandbox: real GLB model, see BuildingProps. At is its floor
// position and yaw; the model origin is floor-centre, as in the sandbox.
public sealed record BuildingProp(string Type, Transform3D At, BuildingPropDef Def);

// Gameplay data from the sandbox: entrance, loot, objective, station…
public sealed record BuildingMarker(string Kind, Vector3 Position, JsonElement Data)
{
    public string Text(string name, string otherwise = "") => Data.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : otherwise;
    public float Number(string name, float otherwise = 0f) => Data.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : otherwise;
}

// Reads what the BuildingModule sandbox exports (https://github.com/Greiye/BuildingModule), or a bare save from it.
// Adapted from Iron Sparrow's reader, src/world/grid/prefab.js, and placed the same way: footprint centred on
// x = z = 0, lowest point at y = 0, door side toward -Z.
public sealed class BuildingFile
{
    public string Name { get; private set; } = "building";
    public Vector3 Size { get; private set; }
    public List<BuildingBox> Solids { get; } = new();       // merged for collision, whatever their colour
    public List<BuildingBox> Visuals { get; } = new();      // merged by colour
    public List<BuildingBox> Cables { get; } = new();       // zip lines, along their own Z. Not solid: see Building.Cables
    public List<BuildingShape> Fittings { get; } = new();
    public List<BuildingBox> FittingSolids { get; } = new();
    public List<BuildingMarker> Markers { get; } = new();
    public List<BuildingProp> Props { get; } = new();
    public List<string> Skipped { get; } = new();           // pieces this reader doesn't know

    // Colours and footstep sounds of core/catalog.js MATERIALS
    private static readonly Dictionary<string, (string color, string surface)> Materials = new()
    {
        ["wood"] = ("#a87a46", "wood"), ["core"] = ("#6f4a2c", "wood"), ["stone"] = ("#9a9c95", "stone"), ["brick"] = ("#a85a3f", "stone"),
        ["plaster"] = ("#e4dccb", "stone"), ["thatch"] = ("#c9a75a", "grass"), ["marble"] = ("#e8eaec", "stone"), ["iron"] = ("#5d636b", "metal"),
    };

    // core/catalog.js PIECES. Rise and run are for slopes, which are 2 m wide, and for cables.
    private static readonly Dictionary<string, Vector3> Pieces = new()
    {
        ["floor"] = new(2f, 0.2f, 2f), ["floorS"] = new(1f, 0.2f, 1f), ["wall"] = new(2f, 2f, 0.2f), ["halfWall"] = new(2f, 1f, 0.2f),
        ["beam"] = new(2f, 0.2f, 0.2f), ["pole"] = new(0.2f, 2f, 0.2f), ["poleS"] = new(0.2f, 1f, 0.2f),
        ["bar"] = new(2f, 0.08f, 0.08f), ["climbPole"] = new(0.08f, 3f, 0.08f),
        ["balanceBeam"] = new(4f, 0.2f, 0.2f), ["pipe"] = new(4f, 0.12f, 0.12f), ["handhold"] = new(2f, 0.2f, 0.3f), ["log"] = new(2f, 0.8f, 0.8f), ["roundTower"] = new(4f, 3f, 4f),
    };
    private static readonly Dictionary<string, (float run, float rise)> Slopes = new() { ["roof26"] = (2f, 1f), ["roof45"] = (2f, 2f), ["stairs"] = (2f, 2f), [Cable] = (8f, 2f) };
    private const string Cable = "zipLine";
    private const float CableThickness = 0.04f;

    public static BuildingFile Parse(string json)
    {
        using var doc = JsonDocument.Parse(json);
        JsonElement root = doc.RootElement, world = root;
        string format = Text(root, "format");
        bool wrapped = format == "iron-sparrow-building";
        if (wrapped && !root.TryGetProperty("world", out world) || Text(world, "format") != "build-world") throw new FormatException("Not a building file or a BuildingModule save");
        if (world.TryGetProperty("version", out var version) && version.GetInt32() > 3) throw new FormatException($"build-world version {version} is newer than this reader (3)");

        var file = new BuildingFile();
        if (wrapped && Text(root, "name") is { Length: > 0 } name) file.Name = name;
        file.ReadBoxes(world);
        if (file.Solids.Count == 0) throw new FormatException("The building file has no blocks, walls or pieces");
        if (wrapped && root.TryGetProperty("fittings", out var fittings)) file.ReadFittings(fittings);
        file.ReadProps(world);
        foreach (var m in Rows(world, "markers"))
            if (m.ValueKind == JsonValueKind.Object) file.Markers.Add(new(Text(m, "kind"), new(Number(m, "x"), Number(m, "y"), Number(m, "z")), m.Clone()));
        file.Settle(wrapped ? Text(root, "front") : "-z");
        return file;
    }

    private void ReadBoxes(JsonElement world)
    {
        float cell = Number(world, "cell", 0.5f), thin = Number(world, "thin", 0.15f);
        var mats = new List<string>();
        foreach (var m in Rows(world, "mats")) mats.Add(m.GetString());
        (string color, string surface) Material(JsonElement row, int at) => Materials.GetValueOrDefault(row[at].GetInt32() is var mi && mi >= 0 && mi < mats.Count ? mats[mi] ?? "" : "", ("#9a9c95", "stone"));
        string Paint(JsonElement row, int at, string plain) => row.GetArrayLength() > at && row[at].ValueKind == JsonValueKind.String ? row[at].GetString() : plain;

        // Cells go in once by surface for collision and once by colour for looks
        var solid = new Groups();
        var looks = new Groups();
        foreach (var row in Rows(world, "cells"))
        {
            var (color, surface) = Material(row, 3);
            var at = new Vector3I(row[0].GetInt32(), row[1].GetInt32(), row[2].GetInt32());
            solid.Add(("", "", surface, -1), at);
            color = Paint(row, 4, color);
            looks.Add((color, color, surface, -1), at);
        }
        // Edge walls: axis 0 runs along x, axis 1 along z. Turned so that they always run along the first coordinate.
        foreach (var row in Rows(world, "walls"))
        {
            var (color, surface) = Material(row, 4);
            int axis = row[3].GetInt32(), x = row[0].GetInt32(), z = row[2].GetInt32();
            var at = new Vector3I(axis == 0 ? x : z, row[1].GetInt32(), axis == 0 ? z : x);
            solid.Add(("", "", surface, axis), at);
            looks.Add((Paint(row, 5, color), Paint(row, 6, color), surface, axis), at);
        }
        foreach (var (groups, into) in new[] { (solid, Solids), (looks, Visuals) })
            foreach (var ((color, back, surface, axis), cells) in groups)
                foreach (var (from, count) in Merge(cells, axis < 0))
                {
                    Vector3 size = (Vector3)count * cell, middle = (Vector3)from * cell + size * 0.5f;
                    if (axis >= 0) (size.Z, middle.Z) = (thin, from.Z * cell);
                    if (axis == 1) (size, middle) = (new(size.Z, size.Y, size.X), new(middle.Z, middle.Y, middle.X));
                    into.Add(new(new(Basis.Identity, middle), size, Html(color), Html(back), surface, axis < 0 ? "block" : "wall"));
                }

        foreach (var row in Rows(world, "pieces"))
        {
            string id = row[1].GetString();
            var (color, surface) = Material(row, 2);
            var basis = new Basis(Vector3.Up, row.GetArrayLength() > 6 ? row[6].GetSingle() : 0f);
            if (Slopes.TryGetValue(id, out var slope))
                basis *= new Basis(Vector3.Right, -Mathf.Atan2(slope.rise, slope.run));
            else if (!Pieces.ContainsKey(id)) { Skipped.Add(id); continue; }
            Vector3 size = Pieces.TryGetValue(id, out var box) ? box : new(2f, 0.2f, new Vector2(slope.run, slope.rise).Length());
            if (id == Cable) size = size with { X = CableThickness, Y = CableThickness };
            var piece = new BuildingBox(new(basis, new(row[3].GetSingle(), row[4].GetSingle(), row[5].GetSingle())), size, Html(color), Html(color), surface, id);
            (id == Cable ? Cables : Solids).Add(piece);
            Visuals.Add(piece);
        }
        while (JoinThin(Solids) || JoinThin(Cables)) { }
    }

    // What hands close round; each needs a body of its own
    public static bool IsHeld(string part) => part is "beam" or "balanceBeam" or "pole" or "poleS" or "bar" or "pipe" or "climbPole";

    // The axis of parts that are cylinders, or -1
    public static int RoundAxis(string part) => part switch { "bar" or "pipe" or "log" => 0, "climbPole" or "roundTower" => 1, _ => -1 };

    // Poles, bars and cables placed end to end are one long one to whoever holds them
    private static bool JoinThin(List<BuildingBox> parts)
    {
        static bool Thin(BuildingBox box) => box.Part == Cable || IsHeld(box.Part);
        for (int i = 0; i < parts.Count; i++)
            for (int j = i + 1; Thin(parts[i]) && j < parts.Count; j++)
            {
                BuildingBox a = parts[i], b = parts[j];
                if (!Thin(b)) continue;
                int axis = (int)a.Size.MaxAxisIndex();
                Vector3 along = a.At.Basis[axis], gap = b.At.Origin - a.At.Origin;
                float length = a.Size[axis] + b.Size[axis], side = Mathf.Sign(gap.Dot(along));
                if ((int)b.Size.MaxAxisIndex() != axis || !Mathf.IsEqualApprox(a.Size[(axis + 1) % 3], b.Size[(axis + 1) % 3])
                    || Mathf.Abs(b.At.Basis[axis].Dot(along)) < 0.999f || gap.DistanceTo(along * side * length * 0.5f) > 0.02f) continue;
                Vector3 size = a.Size;
                size[axis] = length;
                parts[i] = a with { Size = size, At = a.At with { Origin = a.At.Origin + along * side * b.Size[axis] * 0.5f } };
                parts.RemoveAt(j);
                return true;
            }
        return false;
    }

    // Dungeon props ride in the save's decor rows; ordinary furniture is already baked into
    // fittings, so only prop types are picked up here. A prop this reader doesn't know is
    // named in Skipped like any unknown piece; other decor is left to the fittings bake.
    private void ReadProps(JsonElement world)
    {
        foreach (var d in Rows(world, "decor"))
        {
            if (d.ValueKind != JsonValueKind.Object) continue;
            string type = Text(d, "type");
            if (!type.StartsWith("prop")) continue;
            if (!BuildingProps.TryGet(type, out var def)) { Skipped.Add(type); continue; }
            Vector3 pos = d.TryGetProperty("pos", out var p) && p.ValueKind == JsonValueKind.Object
                ? new(Number(p, "x"), Number(p, "y"), Number(p, "z")) : Vector3.Zero;
            Props.Add(new(type, new(new Basis(Vector3.Up, Number(d, "yaw")), pos), def));
        }
    }

    private void ReadFittings(JsonElement fittings)
    {
        var colors = new List<Color>();
        foreach (var c in Rows(fittings, "colors")) colors.Add(Html(c.GetString()));
        // Parts that change with the power are drawn as baked, except for what one state hides: the lever of a switch
        // stands at "off", and shutter doors are rolled up so that no way in is closed for good
        var hidden = new HashSet<int>();
        foreach (var row in Rows(fittings, "live"))
            if (row[2].GetInt32() == 2 || row[2].GetInt32() == 1 && row[4].GetInt32() < 0) hidden.Add(row[0].GetInt32());
        int index = -1;
        foreach (var row in Rows(fittings, "parts"))
        {
            index++;
            string shape = row[0].GetString();
            float[] v = Floats(row, 3);
            int dims = shape switch { "b" or "c" => 3, "s" => 1, "t" => 2, _ => -1 };
            if (hidden.Contains(index) || v.Length != 7 + dims) continue;
            var at = new Transform3D(new Basis(new Quaternion(v[3], v[4], v[5], v[6]).Normalized()), new(v[0], v[1], v[2]));
            Fittings.Add(new(shape[0], at, v[7..], row[1].GetInt32() is var ci && ci >= 0 && ci < colors.Count ? colors[ci] : default, row[2].GetInt32() != 0));
        }
        foreach (var row in Rows(fittings, "solids"))
        {
            float[] v = Floats(row, 0);
            if (v.Length == 7) FittingSolids.Add(new(new(new Basis(Vector3.Up, v[6]), new(v[0], v[1], v[2])), new(v[3], v[4], v[5]), Colors.White, Colors.White, "wood", "furniture"));
        }
    }

    // Centres the building, puts it on the ground and turns the door side to -Z
    private void Settle(string front)
    {
        Aabb? all = null;
        foreach (var b in Solids)
        {
            Aabb box = b.At * new Aabb(b.Size * -0.5f, b.Size);
            all = all?.Merge(box) ?? box;
        }
        Aabb bounds = all.Value;
        float turn = front switch { "+x" => Mathf.Pi / 2f, "+z" => Mathf.Pi, "-x" => -Mathf.Pi / 2f, _ => 0f };
        Vector3 middle = bounds.GetCenter();
        var move = new Transform3D(new Basis(Vector3.Up, turn), Vector3.Zero) * new Transform3D(Basis.Identity, new(-middle.X, -bounds.Position.Y, -middle.Z));
        Size = turn == 0f || front == "+z" ? bounds.Size : new(bounds.Size.Z, bounds.Size.Y, bounds.Size.X);
        foreach (var list in new[] { Solids, Cables, Visuals, FittingSolids })
            for (int i = 0; i < list.Count; i++) list[i] = list[i] with { At = move * list[i].At };
        for (int i = 0; i < Fittings.Count; i++) Fittings[i] = Fittings[i] with { At = move * Fittings[i].At };
        for (int i = 0; i < Markers.Count; i++) Markers[i] = Markers[i] with { Position = move * Markers[i].Position };
        for (int i = 0; i < Props.Count; i++) Props[i] = Props[i] with { At = move * Props[i].At };
    }

    // Joins neighbouring cells into as few boxes as a simple sweep finds. Walls only join along and up, never sideways.
    private static IEnumerable<(Vector3I from, Vector3I count)> Merge(HashSet<Vector3I> cells, bool sideways)
    {
        var left = new HashSet<Vector3I>(cells);
        var sorted = new Vector3I[cells.Count];
        cells.CopyTo(sorted);
        Array.Sort(sorted, static (a, b) => a.Y != b.Y ? a.Y.CompareTo(b.Y) : a.Z != b.Z ? a.Z.CompareTo(b.Z) : a.X.CompareTo(b.X));
        foreach (var at in sorted)
        {
            if (!left.Contains(at)) continue;
            var n = Vector3I.One;
            bool Free(Vector3I from, Vector3I size)
            {
                for (int x = 0; x < size.X; x++) for (int y = 0; y < size.Y; y++) for (int z = 0; z < size.Z; z++)
                    if (!left.Contains(from + new Vector3I(x, y, z))) return false;
                return true;
            }
            while (left.Contains(at + new Vector3I(n.X, 0, 0))) n.X++;
            while (sideways && Free(at + new Vector3I(0, 0, n.Z), n with { Z = 1 })) n.Z++;
            while (Free(at + new Vector3I(0, n.Y, 0), n with { Y = 1 })) n.Y++;
            for (int x = 0; x < n.X; x++) for (int y = 0; y < n.Y; y++) for (int z = 0; z < n.Z; z++) left.Remove(at + new Vector3I(x, y, z));
            yield return (at, n);
        }
    }

    private sealed class Groups : Dictionary<(string color, string back, string surface, int axis), HashSet<Vector3I>>
    {
        public void Add((string, string, string, int) key, Vector3I cell)
        {
            if (!TryGetValue(key, out var set)) this[key] = set = new();
            set.Add(cell);
        }
    }

    // The same handful of paint colours repeat for every box; parse each once
    private static readonly Dictionary<string, Color> HtmlCache = new();
    private static Color Html(string text)
    {
        text ??= "";
        if (!HtmlCache.TryGetValue(text, out var color)) HtmlCache[text] = color = Color.FromString(text, new Color(0.6f, 0.6f, 0.6f));
        return color;
    }
    private static float[] Floats(JsonElement row, int skip)
    {
        int n = row.GetArrayLength() - skip;
        if (n <= 0) return Array.Empty<float>();
        var v = new float[n];
        for (int i = 0; i < n; i++) v[i] = row[skip + i].GetSingle();
        return v;
    }
    private static string Text(JsonElement e, string name) => e.ValueKind == JsonValueKind.Object && e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : "";
    private static float Number(JsonElement e, string name, float otherwise = 0f) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number ? v.GetSingle() : otherwise;
    private static IEnumerable<JsonElement> Rows(JsonElement e, string name) => e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Array ? v.EnumerateArray() : Enumerable.Empty<JsonElement>();
}
