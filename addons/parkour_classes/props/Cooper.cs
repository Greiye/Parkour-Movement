using Godot;

namespace ParkourClasses;

// Crates and barrels made plank by plank, so that they come apart into planks, staves and hoops. The free ones found were a single skin.
public static class Cooper
{
    private const float Gap = 0.004f;       // between planks, so that each is a piece of its own
    private const int Staves = 12;

    public static Mesh Crate(float size)
    {
        var tool = Begin();
        float h = size * 0.5f, beam = 0.075f, thick = 0.03f, inner = size - 2f * (beam + Gap), at = h - beam * 0.6f;
        const int planks = 4;
        for (int side = 0; side < 6; side++)
        {
            var turn = side < 4 ? new Basis(Vector3.Up, side * Mathf.Pi * 0.5f) : new Basis(Vector3.Right, side == 4 ? Mathf.Pi * 0.5f : -Mathf.Pi * 0.5f);
            float wide = inner / planks;
            for (int i = 0; i < planks; i++) Box(tool, new(turn, turn * new Vector3(0f, -inner * 0.5f + (i + 0.5f) * wide, at)), new(inner, wide - Gap, thick), (side + i) % 3);
        }
        for (int x = -1; x <= 1; x += 2)
            for (int y = -1; y <= 1; y += 2)
            {
                float a = x * (h - beam * 0.5f), b = y * (h - beam * 0.5f);
                Box(tool, new(Basis.Identity, new(a, 0f, b)), new(beam, size, beam), 3);
                Box(tool, new(Basis.Identity, new(0f, a, b)), new(inner, beam, beam), 3);
                Box(tool, new(Basis.Identity, new(a, b, 0f)), new(beam, beam, inner), 3);
            }
        return End(tool);
    }

    public static Mesh Barrel(float wide, float high)
    {
        var tool = Begin();
        const int rings = 6;
        const float thick = 0.03f;
        float R(float y) => wide * 0.5f * (0.8f + 0.17f * Mathf.Cos(y / high * Mathf.Pi));     // y from the middle
        Vector3 On(float turn, float y, float r) => new(Mathf.Cos(turn) * r, y, Mathf.Sin(turn) * r);
        for (int s = 0; s < Staves; s++)
        {
            float from = s * Mathf.Tau / Staves + 0.006f, to = (s + 1) * Mathf.Tau / Staves - 0.006f;
            for (int k = 0; k < rings; k++)
            {
                float y0 = (k / (float)rings - 0.5f) * high, y1 = ((k + 1) / (float)rings - 0.5f) * high;
                Block(tool, s % 3, On(from, y0, R(y0) - thick), On(to, y0, R(y0) - thick), On(to, y0, R(y0)), On(from, y0, R(y0)), On(from, y1, R(y1) - thick), On(to, y1, R(y1) - thick), On(to, y1, R(y1)), On(from, y1, R(y1)));
            }
        }
        // Lids, each a few boards cut to the round
        for (int end = -1; end <= 1; end += 2)
        {
            float y = end * (high * 0.5f - 0.05f), r = R(high * 0.5f) - thick - 0.012f, board = 2f * r / 4f;
            for (int i = 0; i < 4; i++)
            {
                float x0 = -r + i * board + Gap, x1 = -r + (i + 1) * board - Gap, z0 = Mathf.Sqrt(Mathf.Max(0.002f, r * r - x0 * x0)), z1 = Mathf.Sqrt(Mathf.Max(0.002f, r * r - x1 * x1));
                Vector3 up = Vector3.Up * 0.024f;
                Vector3 a = new(x0, y - 0.012f, -z0), b = new(x1, y - 0.012f, -z1), c = new(x1, y - 0.012f, z1), d = new(x0, y - 0.012f, z0);
                Block(tool, i % 3, a, b, c, d, a + up, b + up, c + up, d + up);
            }
        }
        foreach (float share in new[] { -0.44f, -0.2f, 0.2f, 0.44f })
        {
            float y0 = share * high - 0.022f, y1 = share * high + 0.022f;
            for (int s = 0; s < Staves; s++)
            {
                float from = s * Mathf.Tau / Staves, to = (s + 1) * Mathf.Tau / Staves, r0 = R(y0) + 0.002f, r1 = R(y1) + 0.002f, t = 0.008f;
                Block(tool, 4, On(from, y0, r0), On(to, y0, r0), On(to, y0, r0 + t), On(from, y0, r0 + t), On(from, y1, r1), On(to, y1, r1), On(to, y1, r1 + t), On(from, y1, r1 + t));
            }
        }
        return End(tool);
    }

    private static SurfaceTool Begin() { var tool = new SurfaceTool(); tool.Begin(Mesh.PrimitiveType.Triangles); return tool; }

    private static Mesh End(SurfaceTool tool)
    {
        tool.Index();
        var mesh = tool.Commit();
        mesh.SurfaceSetMaterial(0, Wood());
        return mesh;
    }

    private static void Box(SurfaceTool tool, Transform3D at, Vector3 size, int shade)
    {
        Vector3 h = size * 0.5f;
        Vector3 P(float x, float y, float z) => at * new Vector3(x * h.X, y * h.Y, z * h.Z);
        Block(tool, shade, P(-1, -1, -1), P(1, -1, -1), P(1, -1, 1), P(-1, -1, 1), P(-1, 1, -1), P(1, 1, -1), P(1, 1, 1), P(-1, 1, 1));
    }

    // Four corners below and the four above them, either way round
    private static void Block(SurfaceTool tool, int shade, params Vector3[] c)
    {
        Vector3 middle = Vector3.Zero;
        foreach (var p in c) middle += p / 8f;
        tool.SetUV(new Vector2((shade + 0.5f) / Shades.Length, 0.5f));
        foreach (var (i, j, k, l) in new[] { (0, 1, 2, 3), (4, 5, 6, 7), (0, 1, 5, 4), (1, 2, 6, 5), (2, 3, 7, 6), (3, 0, 4, 7) })
        {
            Vector3 a = c[i], b = c[j], d = c[k], e = c[l], n = (d - a).Cross(e - b).Normalized();
            if (n.Dot((a + b + d + e) * 0.25f - middle) < 0f) (b, e, n) = (e, b, -n);
            tool.SetNormal(n);
            foreach (var p in new[] { a, d, b, a, e, d }) tool.AddVertex(p);     // clockwise from outside, as Godot wants it
        }
    }

    private static readonly Color[] Shades = [new(0.55f, 0.38f, 0.22f), new(0.48f, 0.32f, 0.18f), new(0.6f, 0.43f, 0.26f), new(0.38f, 0.25f, 0.14f), new(0.2f, 0.2f, 0.22f)];

    private static StandardMaterial3D Wood()
    {
        var image = Image.CreateEmpty(Shades.Length, 1, false, Image.Format.Rgb8);
        for (int i = 0; i < Shades.Length; i++) image.SetPixel(i, 0, Shades[i]);
        return new StandardMaterial3D { AlbedoTexture = ImageTexture.CreateFromImage(image), TextureFilter = BaseMaterial3D.TextureFilterEnum.Nearest, Roughness = 0.85f };
    }
}
