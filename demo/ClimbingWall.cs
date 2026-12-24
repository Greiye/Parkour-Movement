using Godot;

// A wall of coloured holds for limb climbing: green ones are good, red ones barely there. The front faces +Z.
public partial class ClimbingWall : StaticBody3D
{
    [Export] public Vector2 Size { get; set; } = new(10f, 5.5f);
    [Export] public float Thickness { get; set; } = 1.6f;       // room to stand on top
    [Export] public ulong Seed { get; set; } = 7;

    public override void _Ready()
    {
        Vector3 size = new(Size.X, Size.Y, Thickness), middle = new(0f, Size.Y / 2f, -Thickness / 2f);
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = middle });
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.52f, 0.55f) } }, Position = middle });

        // One hold near each point of a grid, so there is always something in reach. The right side has fewer good ones.
        var random = new RandomNumberGenerator { Seed = Seed };
        for (float y = 0.35f; y < Size.Y - 0.2f; y += 0.42f)
            for (float x = -Size.X / 2f + 0.4f; x < Size.X / 2f - 0.3f; x += 0.45f)
            {
                float hard = Mathf.InverseLerp(-Size.X / 2f, Size.X / 2f, x);
                if (random.Randf() < 0.15f + 0.35f * hard) continue;
                float quality = Mathf.Clamp(random.RandfRange(0.75f, 1f) - 0.55f * hard * random.Randf(), 0.35f, 1f), radius = Mathf.Lerp(0.035f, 0.075f, quality);
                var hold = new MeshInstance3D
                {
                    Mesh = new SphereMesh { Radius = radius, Height = radius * 1.5f, RadialSegments = 12, Rings = 6, Material = new StandardMaterial3D { AlbedoColor = new Color(0.8f, 0.25f, 0.2f).Lerp(new Color(0.3f, 0.7f, 0.35f), quality) } },
                    Position = new Vector3(x + random.RandfRange(-0.12f, 0.12f), y + random.RandfRange(-0.1f, 0.1f), 0.02f),
                };
                hold.SetMeta("quality", quality);
                hold.AddToGroup("climb_hold");
                AddChild(hold);
            }
    }
}
