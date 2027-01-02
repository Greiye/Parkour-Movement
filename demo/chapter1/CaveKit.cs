using System;
using System.Collections.Generic;
using Godot;

// Building blocks for the temple caves: many stones gathered into one mesh per material, so a whole
// cavern is a handful of draw calls. Textures and models are Poly Haven (CC0), see cave/CREDITS.md.
public sealed class CaveKit
{
    private const string Dir = "res://demo/chapter1/cave/";
    private readonly Node3D _root;
    private readonly StaticBody3D _body;
    private readonly RandomNumberGenerator _rng = new();
    private readonly FastNoiseLite _noise = new() { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = 0.09f, FractalOctaves = 4 };
    private readonly Dictionary<Material, Bag> _bags = [];
    private readonly List<Transform3D> _ferns = [];

    public readonly ShaderMaterial Masonry, Rock, Wood, Water;

    private sealed class Bag { public readonly List<Vector3> V = [], N = []; public readonly List<Color> C = []; }

    // Blocks that are kept apart from the rest, so that some of them can be left out later
    public sealed class Stones
    {
        internal readonly List<Vector3> V = [], N = [];
        internal readonly List<Color> C = [];
        private const int Each = 36;        // corners a block is drawn with

        public Godot.Mesh Mesh(bool[] without, float[] shade)
        {
            if (without == null) return CaveKit.Mesh(V, N, C);
            var (v, n, c) = (new List<Vector3>(), new List<Vector3>(), new List<Color>());
            for (int i = 0; i < V.Count; i++)
            {
                if (without[i / Each]) continue;
                v.Add(V[i]); n.Add(N[i]); c.Add(C[i] with { R = C[i].R * shade[i / Each] });
            }
            return v.Count == 0 ? null : CaveKit.Mesh(v, n, c);
        }
    }

    public Stones Apart(Material mat, Action lay)
    {
        _bags.Remove(mat, out var rest);
        lay();
        var stones = new Stones();
        if (_bags.Remove(mat, out var bag)) { stones.V.AddRange(bag.V); stones.N.AddRange(bag.N); stones.C.AddRange(bag.C); }
        if (rest != null) _bags[mat] = rest;
        return stones;
    }

    public void Add(Node3D node) => _root.AddChild(node);

    public CaveKit(Node3D root, float waterY, ulong seed)
    {
        (_root, _rng.Seed, _noise.Seed) = (root, seed, (int)seed);
        root.AddChild(_body = new StaticBody3D { Name = "Stone" });
        Masonry = Stone(Ruin, 64f, 16f, new(1.05f, 1.03f, 0.95f), waterY);
        Rock = Stone(Tex("crag_px.png"), 128f, 0f, new(1.0f, 1.0f, 0.97f), waterY);
        Wood = Stone(GD.Load<Texture2D>("res://demo/textures/planks_px.png"), 64f, 0f, new(0.5f, 0.5f, 0.45f), waterY);
        Water = Shaded("water");
        Water.SetShaderParameter("ripple_tex", new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, AsNormalMap = true, BumpStrength = 6f, Noise = new FastNoiseLite { Frequency = 0.02f, Seed = 3 } });
    }

    // Out in the open: moss on the upright faces as well
    public CaveKit Overgrown()
    {
        foreach (var mat in new[] { Masonry, Rock, Wood }) mat.SetShaderParameter("overgrown", 0.17f);
        return this;
    }

    public static ShaderMaterial Shaded(string shader) => new() { Shader = GD.Load<Shader>($"{Dir}{shader}.gdshader") };

    // One of the stone shaders (stone, giant, medallion) with its picture
    public static ShaderMaterial Shaded(string shader, Texture2D picture)
    {
        var mat = Shaded(shader);
        mat.SetShaderParameter("picture", picture);
        mat.SetShaderParameter("noise", GD.Load<Texture2D>("res://demo/textures/ground_noise.png"));
        return mat;
    }

    public static Texture2D Ruin => Tex("ruin_px.png");
    public static Texture2D Tex(string name) => GD.Load<Texture2D>(Dir + name);

    private static ShaderMaterial Stone(Texture2D picture, float side, float course, Vector3 tint, float waterY)
    {
        var mat = Shaded("stone", picture);
        mat.SetShaderParameter("side", side);
        mat.SetShaderParameter("course", course);
        mat.SetShaderParameter("tint", tint);
        mat.SetShaderParameter("water_y", waterY);
        return mat;
    }

    public float Rand(float from, float to) => _rng.RandfRange(from, to);
    public float Noise(Vector3 at) => _noise.GetNoise3Dv(at);

    // ---------- solid shapes ----------
    private Bag For(Material mat) => _bags.TryGetValue(mat, out var bag) ? bag : _bags[mat] = new Bag();

    private static void Tri(Bag bag, Vector3 a, Vector3 b, Vector3 c, Vector3 outward, Color color)
    {
        var n = (b - a).Cross(c - a);
        if (n.LengthSquared() < 1e-9f) return;
        bool ccw = n.Dot(outward) > 0f;       // Godot shows the clockwise side
        n = (ccw ? n : -n).Normalized();
        bag.V.Add(a); bag.V.Add(ccw ? c : b); bag.V.Add(ccw ? b : c);
        for (int i = 0; i < 3; i++) { bag.N.Add(n); bag.C.Add(color); }
    }

    public void Solid(Vector3 at, Vector3 size, Vector3 rotation = default) =>
        _body.AddChild(new CollisionShape3D { Position = at, Rotation = rotation, Shape = new BoxShape3D { Size = size } });

    // A worn block: corners knocked about, so nothing is quite square.
    public void Block(Vector3 at, Vector3 size, Material mat = null, float moss = 0.6f, float wear = 0.05f, Vector3 turn = default, bool solid = false, float shade = 1f)
    {
        var bag = For(mat ?? Masonry);
        var basis = Basis.FromEuler(turn);
        var c = new Vector3[8];
        for (int i = 0; i < 8; i++)
        {
            var corner = new Vector3((i & 1) == 0 ? -0.5f : 0.5f, (i & 2) == 0 ? -0.5f : 0.5f, (i & 4) == 0 ? -0.5f : 0.5f) * size;
            corner += new Vector3(Rand(-wear, wear), Rand(-wear, wear), Rand(-wear, wear));
            c[i] = at + basis * corner;
        }
        var color = new Color(shade * Rand(0.82f, 1.12f), moss, 0f);
        void Face(int a, int b, int d, int e, Vector3 o) { Tri(bag, c[a], c[b], c[d], basis * o, color); Tri(bag, c[a], c[d], c[e], basis * o, color); }
        Face(0, 1, 3, 2, Vector3.Forward); Face(4, 5, 7, 6, Vector3.Back);
        Face(0, 2, 6, 4, Vector3.Left); Face(1, 3, 7, 5, Vector3.Right);
        Face(0, 1, 5, 4, Vector3.Down); Face(2, 3, 7, 6, Vector3.Up);
        if (solid) Solid(at, size, turn);
    }

    public void Pillar(Vector3 foot, float width, float height, float moss = 0.6f, bool solid = true)
    {
        Block(foot + Vector3.Up * 0.2f, new(width * 1.45f, 0.4f, width * 1.45f), moss: moss);
        int drums = Mathf.Max(1, Mathf.RoundToInt(height / 1.3f));
        float each = (height - 0.75f) / drums;
        for (int i = 0; i < drums; i++)
            Block(foot + new Vector3(Rand(-0.04f, 0.04f), 0.4f + each * (i + 0.5f), Rand(-0.04f, 0.04f)), new(width, each * 0.985f, width), moss: moss, turn: new(0f, Rand(-0.04f, 0.04f), 0f));
        Block(foot + Vector3.Up * (height - 0.18f), new(width * 1.4f, 0.36f, width * 1.4f), moss: moss);
        if (solid) Solid(foot + Vector3.Up * height * 0.5f, new(width * 1.1f, height, width * 1.1f));
    }

    // Roots, vines and rope: a bent tube through the points.
    public void Tube(IReadOnlyList<Vector3> path, float from, float to, Material mat, float moss = 0.3f, int sides = 5, float shade = 1f)
    {
        if (from > 0.06f) path = Smooth(path);          // thick ones would show their corners
        var bag = For(mat);
        for (int i = 0; i + 1 < path.Count; i++)
        {
            var dir = (path[i + 1] - path[i]).Normalized();
            var x = (Mathf.Abs(dir.Y) > 0.9f ? Vector3.Right : Vector3.Up).Cross(dir).Normalized();
            var y = dir.Cross(x);
            float r0 = Mathf.Lerp(from, to, i / (path.Count - 1f)), r1 = Mathf.Lerp(from, to, (i + 1) / (path.Count - 1f));
            for (int s = 0; s < sides; s++)
            {
                float a0 = Mathf.Tau * s / sides, a1 = Mathf.Tau * (s + 1) / sides;
                Vector3 d0 = x * Mathf.Cos(a0) + y * Mathf.Sin(a0), d1 = x * Mathf.Cos(a1) + y * Mathf.Sin(a1), o = d0 + d1;
                Tri(bag, path[i] + d0 * r0, path[i] + d1 * r0, path[i + 1] + d1 * r1, o, new(shade, moss, 0f));
                Tri(bag, path[i] + d0 * r0, path[i + 1] + d1 * r1, path[i + 1] + d0 * r1, o, new(shade, moss, 0f));
            }
        }
    }

    private static List<Vector3> Smooth(IReadOnlyList<Vector3> p)
    {
        var fine = new List<Vector3>();
        for (int i = 0; i + 1 < p.Count; i++)
            for (int k = 0; k < 3; k++)
                fine.Add(p[i].CubicInterpolate(p[i + 1], p[Math.Max(i - 1, 0)], p[Math.Min(i + 2, p.Count - 1)], k / 3f));
        fine.Add(p[^1]);
        return fine;
    }

    // A hanging root or vine: falls from a point, wandering, thinner toward the tip.
    public void Hang(Vector3 from, float length, float thick, Material mat, float wander = 0.25f, float moss = 0.4f, float shade = 1f)
    {
        int steps = Mathf.Max(3, (int)(length / 0.7f));
        var path = new Vector3[steps + 1];
        var off = Vector3.Zero;
        for (int i = 0; i <= steps; i++)
        {
            path[i] = from + off + Vector3.Down * length * i / steps;
            off += new Vector3(Rand(-wander, wander), 0f, Rand(-wander, wander));
        }
        Tube(path, thick, thick * 0.25f, mat, moss, 4, shade);
    }

    // A root out of the rock at a wall (side is the way into the room), over the edge and down.
    public void Root(Vector3 from, Vector3 side, float length, float thick, float moss = 0.5f, float shade = 0.8f)
    {
        int steps = Mathf.Max(3, (int)(length / 0.6f));
        var path = new Vector3[steps + 3];
        path[0] = from - side * 2.4f + Vector3.Up * 1.0f;
        path[1] = from - side * 0.7f + Vector3.Up * 0.55f;
        var off = Vector3.Zero;
        for (int i = 0; i <= steps; i++)
        {
            path[i + 2] = from + off + Vector3.Down * length * i / steps;
            off += new Vector3(Rand(-0.13f, 0.13f), 0f, Rand(-0.13f, 0.13f));
        }
        Tube(path, thick, thick * 0.3f, Wood, moss, 5, shade);
    }

    public void Stalactite(Vector3 from, float length, float width)
    {
        const int sides = 7, rings = 5;
        var bag = For(Rock);
        var pts = new Vector3[rings + 1, sides];
        for (int r = 0; r <= rings; r++)
            for (int s = 0; s < sides; s++)
            {
                float t = r / (float)rings, a = Mathf.Tau * s / sides;
                float w = width * Mathf.Pow(1f - t, 1.6f) * Rand(0.7f, 1.2f) + 0.02f;
                pts[r, s] = from + new Vector3(Mathf.Cos(a) * w, -length * t + (r == 0 ? 1.2f : 0f), Mathf.Sin(a) * w);
            }
        for (int r = 0; r < rings; r++)
            for (int s = 0; s < sides; s++)
            {
                int q = (s + 1) % sides;
                var o = pts[r, s] + pts[r, q] - 2f * from; o.Y = 0f;
                Tri(bag, pts[r, s], pts[r, q], pts[r + 1, q], o, new(0.8f, 0.2f, 0f));
                Tri(bag, pts[r, s], pts[r + 1, q], pts[r + 1, s], o, new(0.8f, 0.2f, 0f));
            }
    }

    // Cave wall as one smooth sheet: point(u, v) for u, v in 0..1; skip leaves openings. Seen from inside, solid from both sides.
    public void Sheet(string name, int wide, int high, Func<float, float, Vector3> point, Vector3 inside, Func<Vector3, bool> skip = null, float moss = 0.5f, Func<Vector3, float> shade = null)
    {
        var p = new Vector3[wide + 1, high + 1];
        for (int i = 0; i <= wide; i++) for (int j = 0; j <= high; j++) p[i, j] = point(i / (float)wide, j / (float)high);
        var (v, n, c, index) = (new List<Vector3>(), new List<Vector3>(), new List<Color>(), new List<int>());
        for (int i = 0; i <= wide; i++)
            for (int j = 0; j <= high; j++)
            {
                var du = p[Math.Min(i + 1, wide), j] - p[Math.Max(i - 1, 0), j];
                var dv = p[i, Math.Min(j + 1, high)] - p[i, Math.Max(j - 1, 0)];
                v.Add(p[i, j]); n.Add(du.Cross(dv).Normalized());
                c.Add(new Color(shade?.Invoke(p[i, j]) ?? 1f, moss, 0f));
            }
        int mid = wide / 2 * (high + 1) + high / 2;
        bool flip = n[mid].Dot(inside - v[mid]) < 0f;
        if (flip) for (int i = 0; i < n.Count; i++) n[i] = -n[i];
        var faces = new List<Vector3>();
        for (int i = 0; i < wide; i++)
            for (int j = 0; j < high; j++)
            {
                if (skip != null && skip((p[i, j] + p[i + 1, j + 1]) * 0.5f)) continue;
                int a = i * (high + 1) + j, b = a + high + 1;
                foreach (int k in flip ? new[] { a, b + 1, a + 1, a, b, b + 1 } : new[] { a, a + 1, b + 1, a, b + 1, b }) { index.Add(k); faces.Add(v[k]); }
            }
        _root.AddChild(new MeshInstance3D { Name = name, Mesh = Mesh(v, n, c, index), MaterialOverride = Rock, CastShadow = GeometryInstance3D.ShadowCastingSetting.DoubleSided });
        _body.AddChild(new CollisionShape3D { Shape = new ConcavePolygonShape3D { Data = [.. faces], BackfaceCollision = true } });
    }

    private static ArrayMesh Mesh(List<Vector3> v, List<Vector3> n, List<Color> c, List<int> index = null)
    {
        var arrays = new Godot.Collections.Array();
        arrays.Resize((int)Godot.Mesh.ArrayType.Max);
        arrays[(int)Godot.Mesh.ArrayType.Vertex] = v.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.Normal] = n.ToArray();
        arrays[(int)Godot.Mesh.ArrayType.Color] = c.ToArray();
        if (index != null) arrays[(int)Godot.Mesh.ArrayType.Index] = index.ToArray();
        var mesh = new ArrayMesh();
        mesh.AddSurfaceFromArrays(Godot.Mesh.PrimitiveType.Triangles, arrays);
        return mesh;
    }

    // ---------- models ----------
    private static MeshInstance3D FirstMesh(Node node)
    {
        if (node is MeshInstance3D found) return found;
        foreach (var child in node.GetChildren()) if (FirstMesh(child) is { } hit) return hit;
        return null;
    }

    private static Godot.Mesh Model(string file)
    {
        var scene = GD.Load<PackedScene>(Dir + file).Instantiate();
        var mesh = FirstMesh(scene).Mesh;
        scene.Free();
        return mesh;
    }

    public void Carving(string file, Vector3 at, Vector3 rotation, float scale, Material mat = null, bool solid = false)
    {
        var mesh = Model(file);
        var node = new MeshInstance3D { Mesh = mesh, Position = at, Rotation = rotation, Scale = Vector3.One * scale, MaterialOverride = mat ?? Rock };
        _root.AddChild(node);
        if (!solid) return;
        var shape = mesh.CreateConvexShape();
        shape.Points = Array.ConvertAll(shape.Points, q => q * scale);
        _body.AddChild(new CollisionShape3D { Position = at, Rotation = rotation, Shape = shape });
    }

    public void Boulder(Vector3 at, float size, bool solid = true)
    {
        var (file, unit) = _rng.RandiRange(0, 2) switch { 0 => ("moon_rock_01.glb", 0.21f), 1 => ("rock_07.glb", 0.32f), _ => ("rock_09.glb", 0.14f) };
        Carving(file, at, new(Rand(-0.25f, 0.25f), Rand(0f, Mathf.Tau), Rand(-0.25f, 0.25f)), size / unit, solid: solid);
    }

    public void Fern(Vector3 at, float scale = 2.4f) =>
        _ferns.Add(new Transform3D(Basis.FromEuler(new(Rand(-0.25f, 0.25f), Rand(0f, Mathf.Tau), Rand(-0.25f, 0.25f))).Scaled(Vector3.One * scale * Rand(0.7f, 1.25f)), at));

    // ---------- water, light ----------
    public void Pool(Vector3 at, Vector2 size, params Vector4[] falls)
    {
        // The shader works in world space; the chapter's site offset is added here.
        var origin = _root.GlobalPosition;
        var list = new Vector4[4];
        for (int i = 0; i < 4; i++) list[i] = i < falls.Length ? falls[i] + new Vector4(origin.X, origin.Z, 0f, 0f) : new(9999f, 9999f, 0.01f, 0f);
        Water.SetShaderParameter("falls", list);
        _root.AddChild(new MeshInstance3D { Name = "Water", Position = at, Mesh = new PlaneMesh { Size = size, Material = Water }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private static readonly Lazy<Texture2D> Puff = new(() => new GradientTexture2D
    {
        Width = 64, Height = 64, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new(0.5f, 0.5f), FillTo = new(0.5f, 0f),
        Gradient = new Gradient { Offsets = [0f, 1f], Colors = [Colors.White, new Color(1f, 1f, 1f, 0f)] },
    });

    public void Fall(Vector3 top, float bottom, float width, Vector3 outward, float body = 1f)
    {
        float drop = top.Y - bottom;
        var mat = Shaded("waterfall");
        mat.SetShaderParameter("noise_tex", new NoiseTexture2D { Width = 256, Height = 256, Seamless = true, Noise = new FastNoiseLite { Frequency = 0.03f, Seed = 9 } });
        mat.SetShaderParameter("drop", drop);
        mat.SetShaderParameter("body", body);
        var side = outward.Cross(Vector3.Up).Normalized();
        for (int layer = 0; layer < 2; layer++)
        {
            var st = new SurfaceTool();
            st.Begin(Godot.Mesh.PrimitiveType.Triangles);
            const int steps = 12;
            for (int i = 0; i <= steps; i++)
            {
                float t = i / (float)steps, w = width * (0.5f + 0.18f * t) * (layer == 0 ? 1f : 0.72f);
                var mid = top + Vector3.Down * drop * t + outward * (Mathf.Sqrt(t) * 0.9f + layer * 0.16f);
                foreach (int s in new[] { -1, 1 })
                {
                    st.SetNormal(outward); st.SetUV(new(s * 0.5f + 0.5f, t)); st.AddVertex(mid + side * s * w);
                }
                if (i == 0) continue;
                int a = i * 2 - 2;
                foreach (int k in new[] { a, a + 1, a + 2, a + 1, a + 3, a + 2 }) st.AddIndex(k);
            }
            _root.AddChild(new MeshInstance3D { Mesh = st.Commit(), MaterialOverride = mat, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        }
        Drift(new Vector3(top.X, bottom + 0.3f, top.Z) + outward * 0.9f, new(width * 0.7f, 0.1f, width * 0.7f), 26, 2.6f, 1.6f, new(0.75f, 0.92f, 0.95f, 0.10f), 0.55f);
    }

    // Soft specks: mist when big, dust in a light shaft when small.
    public void Drift(Vector3 at, Vector3 spread, int count, float life, float size, Color color, float rise)
    {
        var quad = new QuadMesh
        {
            Size = Vector2.One * size,
            Material = new StandardMaterial3D
            {
                Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles, VertexColorUseAsAlbedo = true, AlbedoTexture = Puff.Value,
                ProximityFadeEnabled = size > 0.5f, ProximityFadeDistance = 0.8f,
            },
        };
        var fade = new GradientTexture1D { Gradient = new Gradient { Offsets = [0f, 0.3f, 1f], Colors = [color with { A = 0f }, color, color with { A = 0f }] } };
        _root.AddChild(new GpuParticles3D
        {
            Position = at, Amount = count, Lifetime = life, Preprocess = life, DrawPass1 = quad, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(-spread - Vector3.One * 3f, spread * 2f + Vector3.One * 6f),
            ProcessMaterial = new ParticleProcessMaterial
            {
                EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box, EmissionBoxExtents = spread, Direction = Vector3.Up, Spread = 60f,
                InitialVelocityMin = rise * 0.4f, InitialVelocityMax = rise, Gravity = Vector3.Zero, ColorRamp = fade, ScaleMin = 0.6f, ScaleMax = 1.3f,
            },
        });
    }

    // Daylight through a hole: a spot whose beam shows in the volumetric fog.
    public SpotLight3D Shaft(Vector3 from, Vector3 to, float angle, Color color, float energy, float beam, bool shadow = true)
    {
        var light = new SpotLight3D
        {
            Position = from, LightColor = color, LightEnergy = energy, SpotAngle = angle, SpotAngleAttenuation = 0.6f, SpotAttenuation = 0.35f,
            SpotRange = from.DistanceTo(to) * 1.5f, LightVolumetricFogEnergy = beam, ShadowEnabled = shadow, ShadowBlur = 1.5f,
        };
        _root.AddChild(light);
        light.Basis = Basis.LookingAt((to - from).Normalized(), Mathf.Abs((to - from).Normalized().Y) > 0.95f ? Vector3.Forward : Vector3.Up);
        return light;
    }

    public void Glow(Vector3 at, Color color, float energy, float range, float beam = 1f) =>
        _root.AddChild(new OmniLight3D { Position = at, LightColor = color, LightEnergy = energy, OmniRange = range, ShadowEnabled = false, LightVolumetricFogEnergy = beam });

    public void Lit(Vector3 at, Vector3 size, Color color, float energy, Vector3 turn = default) =>
        _root.AddChild(new MeshInstance3D
        {
            Position = at, Rotation = turn, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new BoxMesh { Size = size, Material = new StandardMaterial3D { AlbedoColor = color, EmissionEnabled = true, Emission = color, EmissionEnergyMultiplier = energy } },
        });

    // Gathered stones and ferns become real nodes.
    public void Finish()
    {
        foreach (var (mat, bag) in _bags)
            _root.AddChild(new MeshInstance3D { Mesh = Mesh(bag.V, bag.N, bag.C), MaterialOverride = mat });
        _bags.Clear();
        if (_ferns.Count == 0) return;
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = Model("fern.glb"), InstanceCount = _ferns.Count };
        for (int i = 0; i < _ferns.Count; i++) multi.SetInstanceTransform(i, _ferns[i]);
        _root.AddChild(new MultiMeshInstance3D
        {
            Name = "Ferns", Multimesh = multi, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = Tex("fern_diff.png"), TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps, AlbedoColor = new(0.75f, 0.95f, 0.7f), Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = 0.4f,
                CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.8f, BacklightEnabled = true, Backlight = new(0.18f, 0.26f, 0.08f),
            },
        });
    }
}
