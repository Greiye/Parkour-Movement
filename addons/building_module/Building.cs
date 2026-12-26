using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace BuildingModule;

// A building made in the BuildingModule sandbox, with collision ready for parkour. Set File, or call Load or Show.
// The node's origin is the middle of the footprint at ground level, with the door side toward -Z.
[GlobalClass]
public partial class Building : Node3D
{
    [Export(PropertyHint.File, "*.json")] public string File { get; set; } = "";
    [Export(PropertyHint.Layers3DPhysics)] public uint Layer { get; set; } = 1;
    [Export] public bool Furniture { get; set; } = true;
    // Dungeon props as real GLB models; off draws placeholder boxes instead (A/B benchmark,
    // any-device fallback). Either way props keep their box collision.
    [Export] public bool PropModels { get; set; } = true;

    public BuildingFile Data { get; private set; }

    // Both ends of every zip line, in this node's space. They are only drawn here: hang your own ride on them
    public IEnumerable<(Vector3 From, Vector3 To)> Cables => Data.Cables.Select(c => (c.At * new Vector3(0f, 0f, c.Size.Z * -0.5f), c.At * new Vector3(0f, 0f, c.Size.Z * 0.5f)));

    public override void _Ready()
    {
        if (File != "" && Data == null) Load(File);
    }

    // Any path: res://, user:// or one on disk. Leaves what is there alone if the file can't be read.
    public bool Load(string path)
    {
        try
        {
            string text = FileAccess.GetFileAsString(path);
            if (text == "") throw new FormatException($"Can't read it ({FileAccess.GetOpenError()})");
            Show(BuildingFile.Parse(text));
            return true;
        }
        catch (Exception e)
        {
            GD.PushError($"Building {path}: {e.Message}");
            return false;
        }
    }

    public void Show(BuildingFile data)
    {
        foreach (var child in GetChildren()) { RemoveChild(child); child.QueueFree(); }
        Data = data;
        if (data.Skipped.Count > 0) GD.PushWarning($"Building {data.Name}: left out unknown pieces {string.Join(", ", data.Skipped)}");

        var bodies = new Dictionary<string, StaticBody3D>();
        foreach (var box in data.Solids)
        {
            // Bars and poles are bodies of their own: whoever holds one passes through that body, and only that one
            bool held = BuildingFile.IsHeld(box.Part);
            string key = held ? $"{box.Part}{bodies.Count}" : box.Surface;
            if (!bodies.TryGetValue(key, out var body)) bodies[key] = body = AddBody(box.Surface);
            AddBox(body, box);
        }
        if (Furniture && data.FittingSolids.Count > 0)
        {
            var body = AddBody("wood");
            foreach (var box in data.FittingSolids) AddBox(body, box);
        }
        if (Furniture && data.Props.Count > 0) DrawProps(data);
        Draw(data);
    }

    // One load per model file, shared by every instance and building: clones of a PackedScene
    // share mesh resources, so a room of barrels costs one barrel of memory.
    private static readonly Dictionary<string, PackedScene> PropScenes = new();

    private static PackedScene PropScene(BuildingPropDef def)
    {
        if (!PropScenes.TryGetValue(def.Path, out var scene))
        {
            scene = ResourceLoader.Exists(def.Path) ? GD.Load<PackedScene>(def.Path) : null;
            if (scene == null) GD.PushWarning($"Building prop model missing: {def.Path} (placeholder box instead)");
            PropScenes[def.Path] = scene;
        }
        return scene;
    }

    private void DrawProps(BuildingFile data)
    {
        var body = AddBody("wood");
        foreach (var prop in data.Props)
        {
            var size = new Vector3(prop.Def.FootX * BuildingProps.Cell, prop.Def.Height, prop.Def.FootZ * BuildingProps.Cell);
            AddBox(body, new(prop.At.TranslatedLocal(new(0f, size.Y * 0.5f, 0f)), size, Colors.White, Colors.White, "wood", prop.Type));
            PackedScene scene = PropModels ? PropScene(prop.Def) : null;
            if (scene?.Instantiate() is Node3D model)
            {
                model.Transform = prop.At * new Transform3D(Basis.FromScale(Vector3.One * prop.Def.Scale), Vector3.Zero);
                AddChild(model);
            }
            else
                AddChild(new MeshInstance3D
                {
                    Mesh = new BoxMesh { Size = size },
                    MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("#7a5232"), Roughness = 0.9f },
                    Transform = prop.At.TranslatedLocal(new(0f, size.Y * 0.5f, 0f)),
                });
        }
    }

    private StaticBody3D AddBody(string surface)
    {
        var body = new StaticBody3D { CollisionLayer = Layer, CollisionMask = 0 };
        body.SetMeta("surface", surface);   // for footsteps
        AddChild(body);
        return body;
    }

    private static void AddBox(StaticBody3D body, BuildingBox box)
    {
        int axis = BuildingFile.RoundAxis(box.Part);
        body.AddChild(axis < 0
            ? new CollisionShape3D { Shape = new BoxShape3D { Size = box.Size }, Transform = box.At }
            : new CollisionShape3D { Shape = new CylinderShape3D { Radius = box.Size.Z * 0.5f, Height = box.Size[axis] }, Transform = Upright(box, axis) });
    }

    // Cylinders stand along Y; this lays one along the part's own axis
    private static Transform3D Upright(BuildingBox box, int axis) => axis == 0 ? box.At.RotatedLocal(Vector3.Back, Mathf.Pi / 2f) : box.At;

    // One mesh for each colour
    private void Draw(BuildingFile data)
    {
        var meshes = new Dictionary<(Color, bool), SurfaceTool>();
        void Add(Mesh mesh, Transform3D at, Color color, bool glows = false)
        {
            if (!meshes.TryGetValue((color, glows), out var tool)) meshes[(color, glows)] = tool = new SurfaceTool();
            tool.AppendFrom(mesh, 0, at);
        }
        void Box(Vector3 size, Transform3D at, Color color) => Add(new BoxMesh { Size = size }, at, color);

        foreach (var box in data.Visuals)
        {
            int axis = BuildingFile.RoundAxis(box.Part);
            if (box.Part == "stairs") Treads(box, Box);
            else if (axis >= 0)
                Add(new CylinderMesh { TopRadius = box.Size.Z * 0.5f, BottomRadius = box.Size.Z * 0.5f, Height = box.Size[axis], RadialSegments = box.Size.Z > 2f ? 48 : 16, Rings = 1 }, Upright(box, axis), box.Color);
            else if (box.Color == box.Back) Box(box.Size, box.At, box.Color);
            else
            {
                // Painted differently on each side: two halves
                bool alongX = box.Size.X > box.Size.Z;
                Vector3 half = alongX ? box.Size with { Z = box.Size.Z * 0.5f } : box.Size with { X = box.Size.X * 0.5f };
                Vector3 off = alongX ? new(0f, 0f, half.Z * 0.5f) : new(half.X * 0.5f, 0f, 0f);
                Box(half, box.At.TranslatedLocal(-off), box.Color);
                Box(half, box.At.TranslatedLocal(off), box.Back);
            }
        }
        if (Furniture)
            foreach (var f in data.Fittings)
                Add(f.Shape switch
                {
                    'b' => new BoxMesh { Size = new(f.Dims[0], f.Dims[1], f.Dims[2]) },
                    'c' => new CylinderMesh { TopRadius = f.Dims[0], BottomRadius = f.Dims[1], Height = f.Dims[2], RadialSegments = 16, Rings = 0 },
                    's' => new SphereMesh { Radius = f.Dims[0], Height = f.Dims[0] * 2f, RadialSegments = 12, Rings = 6 },
                    _ => new TorusMesh { InnerRadius = f.Dims[0] - f.Dims[1], OuterRadius = f.Dims[0] + f.Dims[1], Rings = 16, RingSegments = 8 },
                }, f.Shape == 't' ? f.At.RotatedLocal(Vector3.Right, Mathf.Pi / 2f) : f.At, f.Color, f.Glows);

        foreach (var ((color, glows), tool) in meshes)
            AddChild(new MeshInstance3D
            {
                Mesh = tool.Commit(),
                MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.9f, EmissionEnabled = glows, Emission = color },
            });
    }

    // The slope is what you walk on; the steps are only for show, drawn level with it
    private static void Treads(BuildingBox box, Action<Vector3, Transform3D, Color> draw)
    {
        const int steps = 8;
        const float side = 2f, rise = side / steps;
        var flat = new Transform3D(box.At.Basis * new Basis(Vector3.Right, Mathf.Pi / 4f), box.At.Origin);
        for (int i = 0; i < steps; i++)
            draw(new(box.Size.X * 0.92f, 0.08f, rise + 0.04f), flat.TranslatedLocal(new(0f, -side * 0.5f + (i + 1) * rise, -side * 0.5f + (i + 0.5f) * rise)), box.Color);
        foreach (float x in new[] { -1f, 1f })
            draw(new(0.12f, 0.28f, box.Size.Z), box.At.TranslatedLocal(new(x * (box.Size.X * 0.5f - 0.06f), -0.06f, 0f)), box.Color);
    }
}
