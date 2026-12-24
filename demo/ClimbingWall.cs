using System.Collections.Generic;
using Godot;

// A wall to climb limb by limb. The front faces +Z. Three routes side by side, easy to hard, joined low down and near the top:
//   left    big holds with a ledge every few moves
//   middle  thin ledges and a crack across it, round a bare panel that can't be climbed
//   right   small, poor holds with gaps, and one good ledge halfway to rest on
// Green is good to hold, red barely there. Everything is one mesh of boxes, drawn in one go.
public partial class ClimbingWall : StaticBody3D
{
    [Export] public Vector2 Size { get; set; } = new(10f, 5.5f);
    [Export] public float Thickness { get; set; } = 1.6f;       // room to stand on top
    [Export] public ulong Seed { get; set; } = 7;

    private readonly List<(Transform3D At, Color Colour)> _boxes = new();

    public override void _Ready()
    {
        Vector3 size = new(Size.X, Size.Y, Thickness), middle = new(0f, Size.Y / 2f, -Thickness / 2f);
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size }, Position = middle });
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.52f, 0.55f) } }, Position = middle });

        var random = new RandomNumberGenerator { Seed = Seed };
        float left = -Size.X / 2f, top = Size.Y - 0.25f, a = left + 0.34f * Size.X, b = left + 0.64f * Size.X;

        int row = 0;
        for (float y = 0.35f; y < top; y += 0.42f, row++)
        {
            // Left: a ledge every third row, big holds between
            if (row % 3 == 2) Ledge(left + 0.3f, a - 0.15f, y, 0.9f, 0.09f);
            else for (float x = left + 0.4f; x < a; x += 0.45f) Hold(x + random.RandfRange(-0.1f, 0.1f), y + random.RandfRange(-0.08f, 0.08f), random.RandfRange(0.8f, 1f), random);

            // Middle: thin ledges, staggered, with nothing on the panel at its left
            bool panel = y is > 2f and < 3.3f;
            float from = panel ? a + 1.5f : a + (row % 2 == 0 ? 0.15f : 0.45f);
            Ledge(from, b - (row % 2 == 0 ? 0.3f : 0.1f), y, 0.6f, 0.035f);

            // Right: crimps
            if (row == 6) Ledge(b + 0.3f, -left - 0.3f, y, 1f, 0.1f);
            else for (float x = b + 0.35f; x < -left - 0.2f; x += 0.42f)
                if (random.Randf() > 0.15f) Hold(x + random.RandfRange(-0.09f, 0.09f), y + random.RandfRange(-0.08f, 0.08f), random.RandfRange(0.35f, 0.6f), random);
        }
        // The crack goes up past the panel, and the joins let one route lead into the next
        for (float t = 0f; t <= 1f; t += 0.07f) Grip(new Vector3(Mathf.Lerp(a + 1.45f, b + 0.1f, t), Mathf.Lerp(1.75f, 3.7f, t), 0f), 0.7f, new Vector3(0.13f, 0.03f, 0.012f), new Color(0.12f, 0.12f, 0.13f), 0.85f);
        foreach (float y in new[] { 1.2f, 3.95f }) { Ledge(a - 0.2f, a + 0.5f, y, 0.8f, 0.06f); Ledge(b - 0.2f, b + 0.5f, y, 0.8f, 0.06f); }

        var boxes = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseColors = true, Mesh = new BoxMesh { Size = Vector3.One, Material = new StandardMaterial3D { VertexColorUseAsAlbedo = true } }, InstanceCount = _boxes.Count };
        for (int i = 0; i < _boxes.Count; i++) { boxes.SetInstanceTransform(i, _boxes[i].At); boxes.SetInstanceColor(i, _boxes[i].Colour); }
        AddChild(new MultiMeshInstance3D { Multimesh = boxes });
    }

    private static Color Shade(float quality) => new Color(0.8f, 0.25f, 0.2f).Lerp(new Color(0.3f, 0.7f, 0.35f), quality);

    private void Hold(float x, float y, float quality, RandomNumberGenerator random)
    {
        float width = Mathf.Lerp(0.05f, 0.14f, quality);
        Grip(new Vector3(x, y, 0f), quality, new Vector3(width, width * 0.6f, width * 0.55f), Shade(quality), random.RandfRange(-0.4f, 0.4f));
    }

    private void Ledge(float from, float to, float y, float quality, float depth)
    {
        _boxes.Add((new Transform3D(Basis.FromScale(new Vector3(to - from, 0.04f, depth)), new Vector3((from + to) / 2f, y, depth / 2f)), Shade(quality)));
        int holds = Mathf.CeilToInt((to - from) / 0.15f);
        for (int i = 0; i <= holds; i++) Marker(new Vector3(Mathf.Lerp(from + 0.05f, to - 0.05f, (float)i / holds), y, 0.02f), quality);
    }

    private void Grip(Vector3 at, float quality, Vector3 size, Color colour, float turn)
    {
        _boxes.Add((new Transform3D(new Basis(Vector3.Back, turn) * Basis.FromScale(size), at + Vector3.Back * size.Z / 2f), colour));
        Marker(at + Vector3.Back * 0.02f, quality);
    }

    private void Marker(Vector3 at, float quality)
    {
        var hold = new Marker3D { Position = at };
        hold.SetMeta("quality", quality);
        hold.AddToGroup("climb_hold");
        AddChild(hold);
    }
}
