using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

public enum PropForm { Hull, Box, Barrel, Table }

// A sort of thing that stands about: how it looks, what it weighs and how much it takes. The models are KayKit's (CC0), but for the bottle, the crate and the barrel.
public sealed record PropKind(string Name, string Model, Vector3 Size, float Mass, float Health)
{
    public PropForm Form { get; init; }
    public float Heft { get => _heft > 0f ? _heft : Mass; init => _heft = value; }       // how heavy it is as a weapon, swung or thrown. Its mass if left out
    private readonly float _heft;
    public bool Heavy { get; init; }                // carried in front in both hands, and only thrown
    public bool Fixed { get; init; }                // too much to lift. It can still be pushed and broken
    public bool Solid { get; init; }                // big enough to bump into, climb and hide behind
    public string Surface { get; init; } = "wood";  // for sounds, as elsewhere
    public string Breaks { get; init; } = "hammer_wood";
    public Color Inside { get; init; } = new(0.78f, 0.58f, 0.36f);
    public float Wall { get; init; }                // metres of board round a hollow one
    public Color Tint { get; init; } = Colors.White; // over the model's own colours
    public int Pieces { get; init; } = 10;
    public float Blow { get; init; } = 12f;         // damage swung, and thrown hard
    public float Length { get; init; } = 0.5f;      // metres it adds to the arm
    public Vector3 Grip { get; init; }              // where the hand goes, in halves of the size from the middle
    public float Up { get; init; } = 1f;            // 1: held by the top, so it points out bottom first. -1: held by the bottom

    private static readonly Color Oak = new(0.62f, 0.72f, 0.62f);

    public static readonly PropKind
        Bottle = new("bottle", null, new(0.1f, 0.34f, 0.1f), 1f, 1f) { Form = PropForm.Barrel, Surface = "glass", Breaks = "glass_break", Inside = new(0.35f, 0.7f, 0.45f, 0.75f), Wall = 0.004f, Pieces = 9, Blow = 14f, Length = 0.2f, Grip = new(0f, 0.55f, 0f) },
        Stool = new("stool", "chair_stool_wood", new(0.42f, 0f, 0f), 6f, 70f) { Heft = 4f, Tint = Oak, Blow = 16f, Length = 0.4f, Grip = new(0f, -0.6f, 0f), Up = -1f },
        Chair = new("chair", "chair_A_wood", new(0f, 0.95f, 0f), 9f, 80f) { Heft = 5f, Tint = Oak, Pieces = 12, Blow = 18f, Length = 0.7f, Grip = new(0f, 0.55f, -0.75f) },
        Box = new("box", "Box_A", new(0f, 0.45f, 0f), 12f, 50f) { Heft = 7f, Tint = new(0.72f, 0.54f, 0.36f), Form = PropForm.Box, Heavy = true, Wall = 0.015f, Blow = 18f },
        Crate = new("crate", null, new(0.85f, 0.85f, 0.85f), 45f, 140f) { Heft = 22f, Form = PropForm.Box, Heavy = true, Solid = true, Pieces = 24, Blow = 30f },
        Barrel = new("barrel", null, new(0.72f, 0.92f, 0.72f), 60f, 150f) { Heft = 26f, Form = PropForm.Barrel, Heavy = true, Solid = true, Pieces = 24, Blow = 34f },
        Table = new("table", "table_medium", new(1.7f, 0f, 0f), 55f, 160f) { Heft = 35f, Tint = Oak, Form = PropForm.Table, Fixed = true, Solid = true, Pieces = 14 },
        Cabinet = new("cabinet", "cabinet_small", new(0f, 1f, 0f), 75f, 180f) { Heft = 40f, Tint = Oak, Form = PropForm.Box, Fixed = true, Solid = true, Wall = 0.025f, Pieces = 14 };

    public static readonly PropKind[] All = [Bottle, Stool, Chair, Box, Crate, Barrel, Table, Cabinet];

    private static readonly Dictionary<string, Mesh> Meshes = new();
    private static readonly Dictionary<(string, int), List<Fracture.Shard>> Broken = new();

    // Its middle is at the origin. A size of 0 follows from the others
    public Mesh Mesh
    {
        get
        {
            if (!Meshes.TryGetValue(Name, out var mesh)) Meshes[Name] = mesh = Model != null ? Read() : this == Crate ? Cooper.Crate(Size.X) : this == Barrel ? Cooper.Barrel(Size.X, Size.Y) : Blown();
            return mesh;
        }
    }

    public List<Fracture.Shard> Shards(int pieces)
    {
        if (!Broken.TryGetValue((Name, pieces), out var shards)) Broken[(Name, pieces)] = shards = Fracture.Break(Mesh, pieces, Wall, Lining(), (ulong)Name.Length * 7 + 3);
        return shards;
    }

    // Lets go of the meshes, for the host to call when it closes
    public static void Forget() { Meshes.Clear(); Broken.Clear(); }

    private StandardMaterial3D Lining() => new()
    {
        AlbedoColor = Inside, Roughness = Inside.A < 1f ? 0.1f : 0.9f,
        Transparency = Inside.A < 1f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled,
    };

    private Mesh Read()
    {
        var scene = GD.Load<PackedScene>($"res://addons/parkour_classes/props/models/{Model}.gltf").Instantiate();
        var part = scene as MeshInstance3D ?? (MeshInstance3D)scene.FindChildren("*", "MeshInstance3D", true, false)[0];
        var source = part.Mesh;
        Aabb box = source.GetAabb();
        float scale = Size.X > 0f ? Size.X / box.Size.X : Size.Y / box.Size.Y;
        var tool = new SurfaceTool();
        tool.AppendFrom(source, 0, new Transform3D(Basis.FromScale(Vector3.One * scale), -box.GetCenter() * scale));
        var mesh = tool.Commit();
        var paint = (StandardMaterial3D)source.SurfaceGetMaterial(0).Duplicate();
        paint.AlbedoColor *= Tint;
        mesh.SurfaceSetMaterial(0, paint);
        scene.Free();
        return mesh;
    }

    // Turned on a lathe: height and radius from the foot up, in shares of the size
    private Mesh Blown()
    {
        (float Y, float R)[] line = [(0f, 0f), (0f, 0.92f), (0.03f, 1f), (0.55f, 1f), (0.66f, 0.8f), (0.74f, 0.42f), (0.93f, 0.34f), (0.94f, 0.42f), (1f, 0.42f), (1f, 0f)];
        const int sides = 14;
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        Vector3 On(int i, int s) => new(Mathf.Cos(s * Mathf.Tau / sides) * line[i].R * Size.X * 0.5f, (line[i].Y - 0.5f) * Size.Y, Mathf.Sin(s * Mathf.Tau / sides) * line[i].R * Size.X * 0.5f);
        for (int i = 0; i + 1 < line.Length; i++)
            for (int s = 0; s < sides; s++)
            {
                Vector3[] quad = [On(i, s), On(i, s + 1), On(i + 1, s + 1), On(i, s), On(i + 1, s + 1), On(i + 1, s)];
                Vector2 rise = new((line[i + 1].Y - line[i].Y) * Size.Y, (line[i].R - line[i + 1].R) * Size.X * 0.5f);
                for (int k = 0; k < 6; k++)
                {
                    float turn = (s + (k is 1 or 2 or 4 ? 1 : 0)) * Mathf.Tau / sides;
                    tool.SetNormal(new Vector3(Mathf.Cos(turn) * rise.X, rise.Y, Mathf.Sin(turn) * rise.X).Normalized());
                    tool.SetUV(Vector2.Zero);
                    tool.AddVertex(quad[k]);
                }
            }
        var mesh = tool.Commit();
        mesh.SurfaceSetMaterial(0, new StandardMaterial3D { AlbedoColor = Inside with { A = 0.7f }, Roughness = 0.08f, Metallic = 0.1f, Transparency = BaseMaterial3D.TransparencyEnum.Alpha });
        return mesh;
    }
}
