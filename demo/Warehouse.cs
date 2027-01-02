using System;
using System.Collections.Generic;
using Godot;

// A warehouse hall round part of the test map: concrete floor, steel walls and roof, columns, trusses, skylights and
// hanging lamps. The node stands in the middle of the floor. Lit by its lamps and by the scene's sun, which the shell
// lets through as if by the skylights, so that everything still drops a shadow to judge jumps by.
[GlobalClass]
public partial class Warehouse : Node3D
{
    [Export] public Vector3 Size { get; set; } = new(40f, 14f, 40f);    // inside
    [Export] public bool OpenSouth { get; set; }                        // no wall on the +Z side, to join onto another hall
    [Export] public Vector3 NorthDoor { get; set; }                     // an opening in the -Z wall: x from, x to, height
    [Export] public bool Crates { get; set; }                           // stacked along the walls
    [Export] public CsgBox3D[] Floors { get; set; } = Array.Empty<CsgBox3D>();  // floors of the scene to give the same concrete

    private const float Thick = 0.5f, Bay = 8f;

    // Pictures of 64 pixels from tools/pixel_caves.py
    public static readonly ShaderMaterial Concrete = Surface("concrete", false, 64f, 0.72f);
    private static readonly ShaderMaterial Sheet = Surface("iron", true, 16f, 0.95f);
    private static readonly StandardMaterial3D Steel = new() { AlbedoColor = new(0.2f, 0.27f, 0.34f), Roughness = 0.6f };
    private static readonly StandardMaterial3D Yellow = new() { AlbedoColor = new(0.85f, 0.65f, 0.08f), Roughness = 0.8f };
    private static readonly StandardMaterial3D Shutter = new() { AlbedoColor = new(0.55f, 0.24f, 0.12f), Roughness = 0.6f };
    private static readonly StandardMaterial3D Wood = new() { AlbedoColor = new(0.52f, 0.38f, 0.22f), Roughness = 0.9f };
    private static readonly StandardMaterial3D Daylight = Glow(new(0.8f, 0.9f, 1f), 1.6f);
    private static readonly StandardMaterial3D Lamp = Glow(new(1f, 0.94f, 0.82f), 4f);

    private readonly Dictionary<Material, SurfaceTool> _looks = new();
    private float X => Size.X * 0.5f;
    private float Z => Size.Z * 0.5f;

    public override void _Ready()
    {
        foreach (var floor in Floors) floor.Material = Concrete;
        var ground = Body("stone");
        Solid(ground, Concrete, new(0f, -0.5f, 0f), new(Size.X, 1f, Size.Z));
        Shell(Body("metal"));
        Frame();
        AddChild(new AreaSound.SoundArea { Name = "HallSound", Size = Size, Sounds = () => SoundPlaces.Hall });
        Lamps();
        if (Crates) Stacks(Body("wood"));
        foreach (var (material, tool) in _looks)
            AddChild(new MeshInstance3D
            {
                Mesh = tool.Commit(), MaterialOverride = material,
                CastShadow = material == Wood ? GeometryInstance3D.ShadowCastingSetting.On : GeometryInstance3D.ShadowCastingSetting.Off,
            });
        _looks.Clear();
    }

    private void Shell(StaticBody3D body)
    {
        float h = Size.Y, out_ = Thick * 0.5f;
        Solid(body, Sheet, new(0f, h + out_, 0f), new(Size.X + 2f * Thick, Thick, Size.Z + 2f * Thick));
        foreach (float side in new[] { -1f, 1f }) Solid(body, Sheet, new(side * (X + out_), h * 0.5f, 0f), new(Thick, h, Size.Z + 2f * Thick));
        if (!OpenSouth) Solid(body, Sheet, new(0f, h * 0.5f, Z + out_), new(Size.X, h, Thick));
        var (from, to, high) = (NorthDoor.X, NorthDoor.Y, NorthDoor.Z);
        void North(float x0, float x1, float y0) { if (x1 - x0 > 0.01f && h - y0 > 0.01f) Solid(body, Sheet, new((x0 + x1) * 0.5f, (y0 + h) * 0.5f, -Z - out_), new(x1 - x0, h - y0, Thick)); }
        if (to <= from) { North(-X, X, 0f); return; }
        North(-X, from, 0f);
        North(from, to, high);
        North(to, X, 0f);
    }

    // Everything here is out of reach or flat against a wall, so it is only for looks
    private void Frame()
    {
        float h = Size.Y;
        int bays = Mathf.Max(1, Mathf.RoundToInt(Size.X / Bay)), across = Mathf.Max(1, Mathf.RoundToInt(Size.Z / Bay));
        float bay = Size.X / bays, step = Size.Z / across;
        for (int i = 0; i <= bays; i++)
        {
            // Trusses run from the south wall to the north one
            float x = Mathf.Clamp(-X + i * bay, -X + 0.15f, X - 0.15f);
            Look(Steel, new(x, h - 0.15f, 0f), new(0.25f, 0.3f, Size.Z));
            Look(Steel, new(x, h - 1.4f, 0f), new(0.2f, 0.2f, Size.Z));
            int webs = across * 4;
            float web = Size.Z / webs;
            for (int j = 0; j < webs; j++)
            {
                float lean = Mathf.Atan2(web, 1.1f) * (j % 2 == 0 ? 1f : -1f);
                Look(Steel, new(x, h - 0.8f, -Z + (j + 0.5f) * web), new(0.1f, new Vector2(web, 1.1f).Length(), 0.1f), new Basis(Vector3.Right, lean));
            }
            if (!OpenSouth) Look(Steel, new(x, h * 0.5f, Z - 0.06f), new(0.4f, h, 0.12f));
            bool doorway = x > NorthDoor.X - 0.3f && x < NorthDoor.Y + 0.3f;
            float foot = doorway ? NorthDoor.Z : 0f;
            Look(Steel, new(x, (h + foot) * 0.5f, -Z + 0.06f), new(0.4f, h - foot, 0.12f));
            if (i == bays) continue;
            // Skylights between them, and a loading door in every third bay of the south wall
            for (int j = 0; j < across; j++) Look(Daylight, new(x + bay * 0.5f, h - 0.02f, -Z + (j + 0.5f) * step), new(1.6f, 0.04f, step * 0.6f));
            if (!OpenSouth && i % 3 == 1) Door(new(-X + (i + 0.5f) * bay, 0f, Z - 0.05f));
        }
        for (int j = 1; j < across; j++)
            foreach (float side in new[] { -1f, 1f }) Look(Steel, new(side * (X - 0.06f), h * 0.5f, -Z + j * step), new(0.12f, h, 0.4f));

        // A painted line round the floor
        foreach (float side in new[] { -1f, 1f })
        {
            Look(Yellow, new(side * (X - 1.9f), 0.004f, 0f), new(0.12f, 0.008f, Size.Z - 3.8f));
            if (side < 0f ? NorthDoor.Y <= NorthDoor.X : !OpenSouth) Look(Yellow, new(0f, 0.004f, side * (Z - 1.9f)), new(Size.X - 3.8f, 0.008f, 0.12f));
        }
    }

    private void Door(Vector3 at)
    {
        for (int i = 0; i < 15; i++) Look(Shutter, at + new Vector3(0f, 0.15f + i * 0.3f, 0f), new(4f, 0.26f, 0.08f));
        foreach (float side in new[] { -1f, 1f }) Look(Yellow, at + new Vector3(side * 2.1f, 2.3f, 0f), new(0.2f, 4.6f, 0.1f));
        Look(Yellow, at + new Vector3(0f, 4.6f, 0f), new(4.4f, 0.2f, 0.1f));
    }

    private void Lamps()
    {
        int nx = Mathf.Max(1, Mathf.RoundToInt(Size.X / 14f)), nz = Mathf.Max(1, Mathf.RoundToInt(Size.Z / 14f));
        float y = Size.Y - 2.6f;
        for (int i = 0; i < nx; i++)
            for (int j = 0; j < nz; j++)
            {
                Vector3 at = new(-X + (i + 0.5f) * Size.X / nx, y, -Z + (j + 0.5f) * Size.Z / nz);
                Look(Steel, at + Vector3.Up * 1.45f, new(0.04f, 2.3f, 0.04f));
                Tool(Steel).AppendFrom(new CylinderMesh { TopRadius = 0.14f, BottomRadius = 0.42f, Height = 0.36f, RadialSegments = 16, Rings = 0 }, 0, new(Basis.Identity, at + Vector3.Up * 0.18f));
                Tool(Lamp).AppendFrom(new CylinderMesh { TopRadius = 0.36f, BottomRadius = 0.36f, Height = 0.04f, RadialSegments = 16, Rings = 0 }, 0, new(Basis.Identity, at + Vector3.Down * 0.02f));
                AddChild(new OmniLight3D
                {
                    Position = at + Vector3.Down * 0.5f, LightColor = new(1f, 0.93f, 0.82f), LightEnergy = 1.5f, OmniRange = Size.Y + 10f, OmniAttenuation = 0.9f,
                    LightSpecular = 0.3f, DistanceFadeEnabled = true, DistanceFadeBegin = 90f, DistanceFadeLength = 30f,
                });
            }
    }

    // Wooden crates against the side walls, one to three high: something to climb in passing
    private void Stacks(StaticBody3D body)
    {
        const float side = 1.2f;
        for (int i = 0; (i + 1) * 11f < Size.Z; i++)
            foreach (float wall in new[] { -1f, 1f })
            {
                int kind = (i * 2 + (wall > 0f ? 1 : 0)) % 5;
                for (int k = 0; k < 3; k++)
                    for (int up = 0; up < 1 + (kind + k) % 3; up++)
                    {
                        Vector3 at = new(wall * (X - 0.15f - side * 0.5f), (up + 0.5f) * side, -Z + 6f + i * 11f + k * (side + 0.02f));
                        Solid(body, Wood, at, new(side, side, side));
                        foreach (float edge in new[] { -1f, 1f }) Look(Steel, at + new Vector3(0f, 0f, edge * 0.4f), new(side + 0.01f, side + 0.01f, 0.06f));
                    }
            }
    }

    private StaticBody3D Body(string surface)
    {
        var body = new StaticBody3D { CollisionMask = 0 };
        body.SetMeta("surface", surface);   // for footsteps
        AddChild(body);
        return body;
    }

    private void Solid(StaticBody3D body, Material material, Vector3 at, Vector3 size)
    {
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = at });
        Look(material, at, size);
    }

    private void Look(Material material, Vector3 at, Vector3 size, Basis? turn = null) => Tool(material).AppendFrom(new BoxMesh { Size = size }, 0, new(turn ?? Basis.Identity, at));

    private SurfaceTool Tool(Material material) => _looks.TryGetValue(material, out var tool) ? tool : _looks[material] = new SurfaceTool();

    private static StandardMaterial3D Glow(Color color, float energy) => new() { AlbedoColor = color, EmissionEnabled = true, Emission = color, EmissionEnergyMultiplier = energy };

    // Laid on by world position, so it runs on from one box to the next without a seam
    private static ShaderMaterial Surface(string picture, bool upright, float course, float tint)
    {
        var mat = new ShaderMaterial { Shader = GD.Load<Shader>("res://demo/textures/pixel_tile.gdshader") };
        mat.SetShaderParameter("picture", GD.Load<Texture2D>($"res://demo/textures/{picture}_px.png"));
        mat.SetShaderParameter("noise", GD.Load<Texture2D>("res://demo/textures/ground_noise.png"));
        mat.SetShaderParameter("upright", upright);
        mat.SetShaderParameter("course", course);
        mat.SetShaderParameter("tint", Vector3.One * tint);
        return mat;
    }
}
