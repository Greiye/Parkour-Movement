using System.Linq;
using System.Collections.Generic;
using System;
using BuildingModule;
using Godot;

// The temple caves (Mike's four reference pictures, 2026-12-29): a flooded cavern under a hole in the
// roof with a temple cut into its end wall (Floor 1), rooted halls lit by torch and thin shafts (Floor 2),
// and an overgrown climb to daylight (Floor 3). Where things stand for the rules (artifact, traps, pickups,
// guardian, gold room) is unchanged from the greybox.
public partial class Chapter1
{
    private const float PoolY = -0.7f;                 // Floor 1 water; the bed is 0.6 m under it, so it is a wade
    private static readonly Color Daylight = new(0.80f, 0.93f, 0.86f), Fire = new(1f, 0.56f, 0.24f);
    private Node3D _upper, _lower;
    private Godot.Environment _upperAir, _lowerAir, _ascentAir;
    private Camera3D _caveCamera;
    private DirectionalLight3D _sunOff;

    public static bool LightEffects { get; set; } = true;       // about a third of what the caves cost to draw
    private bool _effects = true;

    private void BuildDungeon()
    {
        AddChild(_upper = new Node3D { Name = "Floor1Cavern" });
        AddChild(_lower = new Node3D { Name = "Floor2And3Halls" });
        BuildCavern(new CaveKit(_upper, GlobalPosition.Y + PoolY, 11));
        BuildHalls(new CaveKit(_lower, -1000f, 23));
        _upperAir = Air(new(0.14f, 0.20f, 0.22f), 0.75f, new(0.34f, 0.44f, 0.46f), 0.010f);
        _upperAir.SsrEnabled = true;                    // the temple in the pool
        _lowerAir = Air(new(0.15f, 0.165f, 0.16f), 1.35f, new(0.30f, 0.33f, 0.33f), 0.016f);
        _ascentAir = Air(new(0.15f, 0.20f, 0.16f), 1.5f, new(0.38f, 0.48f, 0.40f), 0.018f);
        (_upper.Visible, _lower.Visible) = (false, false);
    }

    // ---------- air: swapped on the camera, so the map's own sky and the tavern's night are never touched ----------
    private static Godot.Environment Air(Color ambient, float energy, Color fog, float density) => new()
    {
        BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new(0.004f, 0.007f, 0.009f),
        AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = ambient * 3f, AmbientLightEnergy = energy,
        ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
        TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapExposure = 1.15f, TonemapWhite = 6f,
        GlowEnabled = true, GlowIntensity = 0.5f, GlowBloom = 0.04f,
        SsaoEnabled = true, SsaoRadius = 1.6f, SsaoIntensity = 2.2f,
        VolumetricFogEnabled = true, VolumetricFogDensity = density, VolumetricFogAlbedo = fog, VolumetricFogAnisotropy = 0.35f,
        VolumetricFogLength = 70f, VolumetricFogAmbientInject = 0.10f, VolumetricFogEmission = fog * 0.012f,
    };

    private void CaveLook()
    {
        bool up = Now == Phase.Floor1, down = Now is Phase.Floor2 or Phase.Golem or Phase.Gold or Phase.Floor3;
        if (Now == Phase.Done) return;                 // the end cards are read over the last view
        (_upper.Visible, _lower.Visible) = (up, down);
        if (_effects != LightEffects)
        {
            _effects = LightEffects;
            foreach (var air in new[] { _upperAir, _lowerAir, _ascentAir }) air.VolumetricFogEnabled = air.SsaoEnabled = _effects;
            _upperAir.SsrEnabled = _effects;
        }
        if (!up && !down) { LeaveCave(); return; }
        if (_sunOff == null && GetParent().GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun) (_sunOff, sun.Visible) = (sun, false);
        var camera = GetViewport().GetCamera3D();
        if (camera != _caveCamera && IsInstanceValid(_caveCamera)) _caveCamera.Environment = null;
        _caveCamera = camera;
        if (camera != null) camera.Environment = up ? _upperAir : At.Z > 76f ? _ascentAir : _lowerAir;
    }

    private void LeaveCave()
    {
        if (IsInstanceValid(_caveCamera)) _caveCamera.Environment = null;
        if (IsInstanceValid(_sunOff)) _sunOff.Visible = true;
        (_caveCamera, _sunOff) = (null, null);
    }

    // ---------- shared pieces ----------
    // Flagstones over one flat collider, until some of them are broken: see StoneFloor
    private static void Paving(CaveKit kit, float x0, float x1, float z0, float z1, float y, float tile = 1.9f, float moss = 0.75f, float thick = 1f)
    {
        int nx = Mathf.Max(1, Mathf.RoundToInt((x1 - x0) / tile)), nz = Mathf.Max(1, Mathf.RoundToInt((z1 - z0) / tile));
        float w = (x1 - x0) / nx, d = (z1 - z0) / nz;
        var stones = kit.Apart(kit.Masonry, () =>
        {
            for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                    kit.Block(new(x0 + (i + 0.5f) * w, y - thick * 0.5f - kit.Rand(0f, 0.045f), z0 + (k + 0.5f) * d), new(w * 0.985f, thick, d * 0.985f), moss: moss, wear: 0.03f);
        });
        kit.Add(new StoneFloor(stones, kit.Masonry, kit.Rock, new(x0, y - thick, z0), new(x1 - x0, thick, z1 - z0), nx, nz));
    }

    private static void Rubble(CaveKit kit, Vector3 at, int count, float spread, float big = 0.9f)
    {
        for (int i = 0; i < count; i++)
        {
            float s = kit.Rand(0.25f, big);
            kit.Block(at + new Vector3(kit.Rand(-spread, spread), s * 0.25f, kit.Rand(-spread, spread)), new(s * kit.Rand(1f, 1.7f), s * 0.8f, s),
                turn: new(kit.Rand(-0.35f, 0.35f), kit.Rand(0f, Mathf.Tau), kit.Rand(-0.3f, 0.3f)), wear: s * 0.12f);
        }
    }

    // ---------- Floor 1: the flooded cavern ----------
    private void BuildCavern(CaveKit kit)
    {
        const float roof = 26f;
        kit.Sheet("CavernRock", 150, 60, (u, v) =>
        {
            float a = u * Mathf.Tau, t = v * Mathf.Pi * 0.5f, close = 1f - Mathf.Pow(Mathf.Cos(t * 0.985f), 0.62f);
            var dir = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
            var foot = new Vector3(dir.X * 24f, 0f, -12f + dir.Z * 26f);
            var rim = new Vector3(dir.X * 3.4f, 0f, -8f + dir.Z * 3.4f);
            var p = foot.Lerp(rim, Mathf.Clamp(close, 0f, 1f)) + Vector3.Up * (-2.5f + (roof + 2.5f) * Mathf.Sin(t));
            float rough = Mathf.Lerp(3.4f, 0.9f, close);
            return p + (dir + Vector3.Up * close * 0.6f) * (kit.Noise(new(p.X * 1.3f, p.Y * 0.4f, p.Z * 1.3f)) + 0.35f * kit.Noise(p * 4f)) * rough;
        }, new(0, 8, -12), moss: 0.55f, shade: p => p.Y > 20f ? 1.2f : 1f);

        kit.Block(new(0, -1.55f, -12), new(52, 0.5f, 56), kit.Rock, moss: 0.2f, wear: 0f, solid: true);
        Vector4 left = new(-7f, 5.9f, 6f, 0), right = new(7f, 5.9f, 6f, 0), side = new(17.5f, -1f, 7f, 0), roofFall = new(2.6f, 1.6f, 3f, 0);
        kit.Pool(new(0, PoolY, -12), new(52, 56), left, right, side, roofFall);

        Masonry(kit);
        // The way the delver came in, shut by rockfall.
        kit.Carving("rock_face_01.glb", new(-6.5f, -1.2f, -34.5f), new(0, 0.3f, 0), 2.1f, solid: true);
        kit.Carving("rock_face_02.glb", new(6.8f, -1.2f, -34.5f), new(0, -0.25f, 0), 2.8f, solid: true);
        for (int i = 0; i < 9; i++) kit.Boulder(new(kit.Rand(-4.5f, 4.5f), kit.Rand(0f, 2.6f), kit.Rand(-37f, -34f)), kit.Rand(1.8f, 3.6f));

        // Plank bridge: old rope and boards, some missing. One flat collider under it.
        kit.Solid(new(0, -0.1f, -19.6f), new(2.5f, 0.2f, 7.4f));
        for (int i = 0; i < 18; i++)
        {
            float z = -23f + i * 0.41f, sag = -0.05f * Mathf.Sin(i / 17f * Mathf.Pi);
            if (i is 5 or 12) continue;
            kit.Block(new(kit.Rand(-0.08f, 0.08f), sag - 0.04f, z), new(kit.Rand(2.2f, 2.6f), 0.09f, 0.33f), kit.Wood, moss: 0.35f, wear: 0.02f, turn: new(0, kit.Rand(-0.06f, 0.06f), kit.Rand(-0.02f, 0.02f)));
        }
        foreach (int s in new[] { -1, 1 })
        {
            kit.Block(new(s * 0.9f, -0.2f, -19.6f), new(0.14f, 0.16f, 7.4f), kit.Wood, moss: 0.4f, wear: 0.02f);
            foreach (float z in new[] { -23.1f, -16.1f }) kit.Block(new(s * 1.3f, 0.1f, z), new(0.17f, 2.4f, 0.17f), kit.Wood, moss: 0.5f, turn: new(0, 0, s * 0.05f));
            var rope = new Vector3[11];
            for (int i = 0; i < rope.Length; i++) rope[i] = new(s * 1.3f, 1.15f - 0.45f * Mathf.Sin(i / 10f * Mathf.Pi), -23.1f + i * 0.7f);
            kit.Tube(rope, 0.035f, 0.035f, kit.Wood, 0.2f, 4);
        }

        // The carved disc under the hole in the roof.
        kit.Solid(new(0, -0.75f, -8), new(15.2f, 1.5f, 6.4f)); kit.Solid(new(0, -0.75f, -8), new(15.2f, 1.5f, 6.4f), new(0, Mathf.Pi / 4, 0));
        kit.Solid(new(0, -0.75f, -8), new(15.2f, 1.5f, 6.4f), new(0, Mathf.Pi / 2, 0)); kit.Solid(new(0, -0.75f, -8), new(15.2f, 1.5f, 6.4f), new(0, -Mathf.Pi / 4, 0));
        for (int i = 0; i < 24; i++)
        {
            float a = Mathf.Tau * i / 24f;
            kit.Block(new(Mathf.Sin(a) * 7.05f, -0.78f, -8 + Mathf.Cos(a) * 7.05f), new(1.92f, 1.5f, 1.9f), turn: new(0, a, 0), moss: 0.9f, wear: 0.06f);
        }
        var carved = CaveKit.Shaded("medallion", CaveKit.Ruin);
        _upper.AddChild(new MeshInstance3D { Name = "CarvedDisc", Position = new(0, -0.24f, -8), Mesh = new CylinderMesh { TopRadius = 6.3f, BottomRadius = 6.3f, Height = 0.5f, RadialSegments = 48, Material = carved } });

        BuildTempleFront(kit);
        BuildWarmHouse(kit);

        // A giant face in the left wall, half taken back by the rock.
        kit.Carving("marble_bust_01.glb", new(-22.2f, -4.2f, -13f), new(0.05f, Mathf.Pi / 2 + 0.2f, 0.05f), 31f, kit.Masonry);
        kit.Shaft(new(-8f, 12f, -10f), new(-19f, 7f, -13f), 34f, new(0.62f, 0.82f, 0.86f), 5f, 0f, false);
        // Water: two from the temple's lion mouths, one over the right bank, a thread through the roof.
        kit.Fall(new(-7f, 9.7f, 6.7f), PoolY, 1.1f, Vector3.Forward);
        kit.Fall(new(7f, 9.7f, 6.7f), PoolY, 1.1f, Vector3.Forward);
        kit.Fall(new(19.5f, 13f, -1f), PoolY, 2.6f, Vector3.Left);
        kit.Fall(new(2.6f, roof - 1f, 0.6f - 7f + 8f), PoolY, 1.1f, Vector3.Forward, 0.4f);

        // Way out of the water: a fallen slab leaning on each platform, shallow enough to walk up.
        foreach (var (edge, z) in new[] { (7f, -26f), (-7f, -30f), (7.6f, -8f), (-7.6f, -5.5f), (3f, 1.2f), (-3f, 1.2f), (-6.6f, -19.5f) })
        {
            float s = Mathf.Sign(edge), lean = Mathf.Atan2(1.4f, 3.4f);
            var down = new Vector3(s * Mathf.Cos(lean), -Mathf.Sin(lean), 0f);
            var mid = new Vector3(edge - s * 0.03f, 0.015f, z) + down * 1.85f - new Vector3(s * Mathf.Sin(lean), Mathf.Cos(lean), 0f) * 0.25f;
            kit.Block(mid, new(3.7f, 0.5f, 2.2f), solid: true, moss: 1f, wear: 0.04f, turn: new(0f, 0f, -s * lean));
        }
        foreach (var at in new Vector3[] { new(-9, -1.3f, -24), new(12, -1.3f, -10), new(-12, -1.3f, -14), new(9, -1.3f, -30), new(-17, -1.3f, -30), new(16, -1.3f, -29), new(-9, -1.3f, 3), new(11, -1.3f, 3) }) Rubble(kit, at, 6, 2.2f, 1.7f);
        for (int i = 0; i < 26; i++)
        {
            float a = kit.Rand(0f, Mathf.Tau);
            if (Mathf.Sin(a) > 0.55f) continue;
            kit.Boulder(new(Mathf.Cos(a) * 21f, -1.6f, -12 + Mathf.Sin(a) * 23f), kit.Rand(2.2f, 5.5f));
        }

        // Growth: ferns on the banks, a fringe and vines at the hole, dripstone round it.
        for (int i = 0; i < 90; i++)
        {
            float a = kit.Rand(0f, Mathf.Tau), r = kit.Rand(3.1f, 4.6f);
            kit.Fern(new(Mathf.Cos(a) * r, roof + kit.Rand(-1.6f, 0.4f), -8 + Mathf.Sin(a) * r), 4f);
        }
        for (int i = 0; i < 26; i++)
        {
            float a = kit.Rand(0f, Mathf.Tau);
            kit.Hang(new(Mathf.Cos(a) * 3.5f, roof - 0.5f, -8 + Mathf.Sin(a) * 3.5f), kit.Rand(2f, 10f), 0.05f, kit.Wood, 0.12f, 1f);
        }
        foreach (var (x, y, z) in new[] { (-6.4f, 0f, -29f), (6.3f, 0f, -31f), (-6f, 0f, -21.2f), (-6.2f, 0f, -17.8f), (6.4f, 0f, -24f), (-14f, .4f, -7.6f), (-17f, .4f, -1f), (-10.5f, 2.4f, -8.6f), (10.6f, 1.95f, -20f), (-13.8f, 6.2f, -4.4f), (-3.6f, 0f, 3f), (3.7f, 0f, 3.3f), (-10f, 1.2f, 6f), (10f, 1.2f, 6f), (13f, 4.7f, -12f), (13.2f, 4.7f, -8f), (-8.6f, 8.9f, 7.6f), (4.5f, 8.9f, 7.8f), (-3f, 13.3f, 9f) })
            for (int i = 0; i < 4; i++) kit.Fern(new(x + kit.Rand(-0.6f, 0.6f), y, z + kit.Rand(-0.6f, 0.6f)));
        for (int i = 0; i < 46; i++)
        {
            float a = kit.Rand(0f, Mathf.Tau), r = kit.Rand(0.35f, 0.82f), up = Mathf.Sqrt(1f - r * r);
            kit.Stalactite(new(Mathf.Cos(a) * r * 23f, -2.5f + (roof + 1.5f) * Mathf.Pow(up, 0.8f), -11 + Mathf.Sin(a) * r * 25f), kit.Rand(1.6f, 5.5f), kit.Rand(0.35f, 1.1f));
        }

        // Light: daylight down the hole onto the disc, a cool wash on the temple, fire in the house.
        _upper.AddChild(new MeshInstance3D
        {
            Name = "Sky", Position = new(0, roof + 7f, -8), Mesh = new CylinderMesh { TopRadius = 9f, BottomRadius = 9f, Height = 0.1f, Material = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, AlbedoColor = new Color(0.75f, 0.95f, 0.72f) * 1.6f } }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
        });
        kit.Shaft(new(0.5f, roof + 6f, -10.5f), new(0, 0, -7.4f), 13f, Daylight, 26f, 5f);
        kit.Glow(new(0, roof - 1f, -8), new(0.7f, 1f, 0.6f), 3f, 9f, 0.2f);
        kit.Glow(new(0, 9f, -1.5f), new(0.45f, 0.70f, 0.78f), 3.2f, 20f, 0.25f);
        kit.Shaft(new(0, 5f, -9f), new(0, 8.5f, 8f), 48f, new(0.72f, 0.88f, 0.92f), 4.5f, 0f, false);
        kit.Glow(new(-13f, 7f, -14f), new(0.35f, 0.55f, 0.62f), 2.2f, 17f, 0.2f);
        kit.Glow(new(9f, 5f, -26f), new(0.35f, 0.55f, 0.62f), 1.8f, 18f, 0.2f);
        kit.Drift(new(0, 7f, -8), new(4.5f, 7f, 4.5f), 160, 9f, 0.05f, new(0.9f, 1f, 0.9f, 0.55f), 0.12f);
        CavernTrap(kit);
        if (SystemRegistry.IsOn("languages")) ElvenStone(kit);
        kit.Finish();

        Prop("ruin-pedestal.glb", new(0, 0, -5));
        _artifact = Prop("floor2-artifact.glb", new(0, 1.1f, -5));
        AddChild(new OmniLight3D { Position = new(0, 2.5f, -5), LightColor = new(0.2f, 0.9f, 0.85f), OmniRange = 8f, LightEnergy = 1.2f });
        Label("The treasure (it hums like a battery)", new(2.6f, 1.6f, -3.4f), new(0.6f, 1f, 0.95f));
    }

    // A standing stone on the disc, on the left of the way to the artifact, with elven cut into its face (language/Elven.cs)
    private void ElvenStone(CaveKit kit)
    {
        Vector3 at = new(-3.6f, 0f, -8.6f), turn = new(0f, 0.42f, 0f);
        kit.Block(at + Vector3.Up * 0.12f, new(2.3f, 0.3f, 1f), solid: true, moss: 0.9f, turn: turn, wear: 0.05f);
        kit.Block(at + Vector3.Up * 1.45f, new(1.9f, 2.5f, 0.36f), solid: true, moss: 0.35f, turn: turn, wear: 0.02f);
        var page = new SubViewport { Name = "ElvenWriting", Size = new(640, 832), TransparentBg = true, Disable3D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Once };
        var ink = new Control { Size = page.Size };
        ink.Draw += () => ElvenScript.DrawLines(ink, new Rect2(24f, 16f, 592f, 800f), [.. Elven.TempleStone.Select(l => l.Line)], Colors.White);
        page.AddChild(ink);
        _upper.AddChild(page);
        var basis = Basis.FromEuler(turn);
        _upper.AddChild(new MeshInstance3D
        {
            Name = "ElvenStone", Transform = new(basis * new Basis(Vector3.Up, Mathf.Pi), at + Vector3.Up * 1.5f - basis.Z * 0.2f), Mesh = new QuadMesh { Size = new(1.6f, 2.08f) }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoColor = new(0.55f, 0.95f, 0.75f), AlbedoTexture = page.GetTexture(), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            },
        });
        Use("ElvenStoneRead", at - basis.Z * 0.5f, () => "Read the stone", 2.6f, () => Now == Phase.Floor1 && !IsInstanceValid(Reading), () => Reading = LanguageCornerPanel.Read(this, Player, Elven.TempleStone));
    }
    public LanguageCornerPanel Reading { get; private set; }

    private void BuildTempleFront(CaveKit kit)
    {
        // Two lion mouths, each on a slab over the first tier, and a bust before the third.
        foreach (int s in new[] { -1, 1 })
        {
            kit.Block(new(s * 7f, 9.35f, 7.7f), new(1.7f, 0.5f, 2.2f), moss: 1f);
            kit.Carving("lion_head.glb", new(s * 7f, 9.4f, 7.5f), new(0.1f, Mathf.Pi, 0), 3.6f, kit.Masonry);
        }
        kit.Carving("marble_bust_01.glb", new(0, 13.1f, 10.6f), new(0, Mathf.Pi, 0), 6.5f, kit.Masonry);
        for (int i = 0; i < 16; i++) kit.Hang(new(kit.Rand(-12f, 12f), 9.1f, 7.0f), kit.Rand(1f, 4.5f), 0.045f, kit.Wood, 0.1f, 1f);
    }

    // Everything built in the first room but the bridge and the house: landing, walkway, steps, columns, gate and
    // temple front. Laid out in Artheria: Architect (scene "temple"), drawn here in this cave's own stone.
    private static void Masonry(CaveKit kit)
    {
        const float walk = 1.3f;        // the walkway's height in the file
        var file = BuildingFile.Parse(FileAccess.GetFileAsString("res://demo/chapter1/drowned-temple.building.json"));
        var home = Transform3D.Identity.Translated(Vector3.Down * walk) * file.Settled.AffineInverse();
        // What one walks on at the walkway's height can be broken, flagstone by flagstone
        bool Paved(BuildingBox box) => box.Part.StartsWith("ruinPaving") && Mathf.Abs((home * box.At).Origin.Y + box.Size.Y * 0.5f) < 0.05f;
        var floors = new List<List<BuildingBox>>();
        foreach (var box in file.Solids.Where(Paved))
        {
            if (floors.Find(f => f[0].Size == box.Size && f.Any(b => b.At.Origin.DistanceTo(box.At.Origin) < box.Size.X * 1.1f)) is { } floor) floor.Add(box);
            else floors.Add([box]);
        }
        foreach (var floor in floors)
        {
            Vector3 size = floor[0].Size;
            var spots = floor.Select(b => (home * b.At).Origin).OrderBy(o => Mathf.RoundToInt(o.X * 4f)).ThenBy(o => o.Z).ToList();
            Vector3 low = spots[0] - size * 0.5f, all = spots[^1] + size * 0.5f - low;
            var stones = kit.Apart(kit.Masonry, () => { foreach (var o in spots) kit.Block(o + Vector3.Down * kit.Rand(0f, 0.045f), size with { X = size.X * 0.985f, Z = size.Z * 0.985f }, moss: 0.75f, wear: 0.03f); });
            kit.Add(new StoneFloor(stones, kit.Masonry, kit.Rock, low, all, Mathf.RoundToInt(all.X / size.X), Mathf.RoundToInt(all.Z / size.Z)));
        }
        foreach (var box in file.Solids)
        {
            if (Paved(box)) continue;
            var at = home * box.At;
            kit.Solid(at.Origin, box.Size, at.Basis.GetEuler());
        }
        foreach (var box in file.Visuals)
        {
            if (box.Material == "iron" || Paved(box)) continue;       // bars inside the walls, and floors that are drawn above
            var at = home * box.At;
            Vector3 size = box.Size, turn = at.Basis.GetEuler();
            bool dark = box.Color.Luminance < 0.2f, wall = box.Part == "block";
            // Flat and low things have gathered the most moss
            float moss = dark ? 0f : wall ? (at.Origin.Y < 1.2f ? 0.8f : 0.28f) : size.Y < 0.55f || box.Part.StartsWith("ruinPaving") ? 0.75f : 0.3f;
            // Long walls are laid from stones of about 2.7 m, so that no two are the same shade
            int nx = wall ? Mathf.CeilToInt(size.X / 2.7f) : 1, nz = wall ? Mathf.CeilToInt(size.Z / 2.7f) : 1;
            var each = new Vector3(size.X / nx, size.Y, size.Z / nz);
            for (int i = 0; i < nx; i++)
                for (int k = 0; k < nz; k++)
                    kit.Block(at * new Vector3((i + 0.5f) * each.X - size.X * 0.5f, 0f, (k + 0.5f) * each.Z - size.Z * 0.5f), each,
                        dark ? kit.Rock : null, moss, dark || wall ? 0.01f : 0.03f, turn, shade: dark ? 0.05f : 1f);
        }
    }

    // The lived-in ruin on the right bank: firelight in a dead temple.
    private void BuildWarmHouse(CaveKit kit)
    {
        kit.Block(new(17f, -0.5f, -12f), new(7.4f, 1.9f, 13f), solid: true, moss: 0.8f);
        // Front wall with two openings, seen from the disc.
        foreach (var (z, w) in new[] { (-17.2f, 1.6f), (-12.2f, 2.6f), (-7.2f, 2f) }) kit.Block(new(15f, 2.2f, z), new(1f, 3.6f, w), solid: true, moss: 0.4f);
        foreach (float z in new[] { -15f, -9.5f }) kit.Block(new(15f, 0.85f, z), new(1f, 0.9f, 2.9f), solid: true, moss: 0.5f);
        kit.Block(new(17.2f, 4.3f, -12f), new(5.8f, 0.6f, 12.6f), solid: true, moss: 0.9f);
        kit.Block(new(17.6f, 4.8f, -12f), new(4.8f, 0.5f, 11.4f), moss: 0.9f); kit.Block(new(18f, 5.3f, -12f), new(3.8f, 0.6f, 9.6f), moss: 0.9f, wear: 0.15f);
        for (int i = 0; i < 6; i++) kit.Pillar(new(14.1f, 0.45f, -17.6f + i * 2.2f), 0.45f, 3.6f, 0.4f, false);
        kit.Lit(new(16.6f, 1.2f, -9.5f), new(0.5f, 0.35f, 0.7f), new(1f, 0.42f, 0.1f), 3f);
        kit.Glow(new(15.8f, 2.2f, -9.5f), Fire, 5f, 8f, 1.5f); kit.Glow(new(16.2f, 2.2f, -15f), Fire, 3f, 7f, 1.2f);
        kit.Glow(new(12.6f, 2.4f, -9.5f), Fire, 2.2f, 8f, 1.2f);
    }

    // ---------- Floor 2: rooted halls; Floor 3: the climb ----------
    private static float FloorAt(float z) => z < 74f ? -12f : Mathf.Min(0f, -12f + (z - 74f) / 4.5f * 1.5f);

    private void BuildHalls(CaveKit kit)
    {
        kit.Sheet("HallRock", 190, 34, (u, v) =>
        {
            float z = 2.4f + u * 119f, a = v * Mathf.Pi, floor = FloorAt(z);
            float wide = Mathf.Lerp(7.9f, 10.2f, Mathf.SmoothStep(74f, 80f, z)), high = Mathf.Lerp(Mathf.Lerp(8f, 14.5f, Mathf.SmoothStep(18f, 52f, z)), 11f, Mathf.SmoothStep(72f, 84f, z));
            float under = z > 74f ? 3f : 0.6f;
            float x = -Mathf.Sign(Mathf.Cos(a)) * Mathf.Pow(Mathf.Abs(Mathf.Cos(a)), 0.45f), y = Mathf.Pow(Mathf.Max(0f, Mathf.Sin(a)), 0.6f);   // sin(pi) lands a hair under zero, and a root of that is no number
            var p = new Vector3(x * wide, floor - under + y * (high + under), z);
            float bump = Mathf.Abs(kit.Noise(p * 1.4f)) * 1.7f + 0.3f * Mathf.Abs(kit.Noise(p * 5f));   // only ever outward: the way through never narrows
            return p + new Vector3(x, y * 0.6f, 0f) * bump * Mathf.Lerp(0.5f, 1f, y);
        }, new(0, -8, 62), p =>
            (p.X > 5f && p.Z is > 59.6f and < 68.4f && p.Y < -5.4f)                          // gold room opening
            || (p.Y > -5f && new Vector2(p.X - 0.8f, p.Z - 27f).Length() < 1.3f)
            || (p.Y > -1f && new Vector2(p.X, p.Z - 63.5f).Length() < 2.7f)
            || (p.Y > 5f && new Vector2(p.X, p.Z - 111f).Length() < 4f), moss: 0.45f);
        kit.Block(new(0, -8f, 2.6f), new(19f, 10f, 1.4f), kit.Rock, solid: true, wear: 0.3f);

        // Floor 2 hall: paving, and temple walling broken down to the rock.
        BuildAreas(kit);
        kit.Solid(new(-8, -9, 39), new(1, 7, 72));
        kit.Solid(new(8, -9, 31.5f), new(1, 7, 57)); kit.Solid(new(8, -9, 71.5f), new(1, 7, 7));
        foreach (int s in new[] { -1, 1 })
            for (float z = 4.2f; z < 74f; z += 2.4f)
            {
                if (s > 0 && z is > 58.6f and < 69.4f) continue;
                float tall = 3.4f + 1.9f * kit.Noise(new(s * 40f, 0, z * 1.8f)) + kit.Rand(-0.3f, 0.3f);
                if (kit.Rand(0f, 1f) < 0.12f) tall *= 0.45f;
                kit.Block(new(s * 7.95f, -12f + tall * 0.5f, z), new(0.9f, tall, 2.36f), moss: 0.55f, wear: 0.05f);
                if ((int)(z / 2.4f) % 3 == 0 && tall > 2.6f)
                {
                    kit.Block(new(s * 7.5f, -12f + tall * 0.5f, z + 1.2f), new(0.5f, tall, 0.7f), moss: 0.5f);
                    kit.Block(new(s * 7.45f, -12f + tall, z + 1.2f), new(0.75f, 0.4f, 1.1f), moss: 0.9f);
                }
                else if (tall > 3.2f) kit.Block(new(s * 7.55f, -11.9f + tall, z), new(0.5f, 0.35f, 2.4f), moss: 1f);
                // Roots over the walling, some out across the floor.
                for (int i = 0; i < 4; i++) { float up = tall + kit.Rand(-0.2f, 1f); kit.Root(new(s * kit.Rand(7.1f, 7.4f), -12f + up, z + kit.Rand(-1.1f, 1.1f)), new(-s, 0, 0), up * kit.Rand(0.4f, 1f), kit.Rand(0.03f, 0.13f)); }
                if (kit.Rand(0f, 1f) < 0.35f)
                {
                    var path = new Vector3[7];
                    for (int i = 0; i < 7; i++) path[i] = new(s * (7.4f - i * kit.Rand(0.3f, 0.42f)), -12f + Mathf.Max(0.02f, 2.4f - i * 0.75f), z + Mathf.Sin(i * 1.3f + z) * 0.5f);
                    kit.Tube(path, 0.17f, 0.04f, kit.Wood, 0.6f, 5, 0.8f);
                }
                if (kit.Rand(0f, 1f) < 0.6f) for (int i = 0; i < 3; i++) kit.Fern(new(s * kit.Rand(6.5f, 7.3f), -12f, z + kit.Rand(-0.8f, 0.8f)), 2.6f);
            }
        foreach (var at in new Vector3[] { new(6.4f, -12, 7), new(-6.4f, -12, 17), new(6.5f, -12, 22.5f), new(-6.5f, -12, 34.5f), new(6.5f, -12, 40.5f), new(-6.5f, -12, 52), new(6.4f, -12, 55), new(-6.3f, -12, 71) }) Rubble(kit, at, 7, 0.9f, 0.85f);
        for (float z = 8f; z < 72f; z += 2.3f) kit.Stalactite(new(kit.Rand(-5.5f, 5.5f), Mathf.Lerp(-4.6f, 1f, Mathf.SmoothStep(18f, 52f, z)), z), kit.Rand(0.8f, 2.4f), kit.Rand(0.25f, 0.6f));

        // What is down the first pit, monsters and torches. The traps that work are in Chapter1.Traps.cs.
        Prop("floor2-spike-pit.glb", new(0, -16.9f, 16));
        Prop("floor2-dart-wall.glb", new(6.5f, -12, 32), -Mathf.Pi / 2);
        if (!SystemRegistry.IsOn("monsters"))
        {
            Prop("monster-sentinel.glb", new(-5, -12, 34)); Prop("monster-mushnub.glb", new(4, -12, 28)); Prop("monster-bat.glb", new(0, -9.5f, 38), 0f, BatSize);
        }
        Prop("floor2-torch-lit.glb", new(-7, -11, 12)); Prop("floor2-torch-lit.glb", new(7, -11, 44));
        foreach (Vector3 torch in new Vector3[] { new(-7f, -9.5f, 12f), new(7f, -9.5f, 44f), new(16.6f, 1.2f, -9.5f) }) AddChild(SoundPlaces.Burning(torch, -7f, 12f));
        kit.Glow(new(0, -8, 38), new(0.9f, 0.66f, 0.42f), 1.1f, 15f, 0.2f);

        // Guardian's hall: daylight falls on it.
        AddChild(Guardian = new Giant { Name = "Guardian", Player = Player, Position = new(0, -12, 65), Rotation = new(0, Mathf.Pi, 0), Path = [new(-1.8f, -12, 60), new(1.8f, -12, 60.5f), new(1.8f, -12, 67), new(-1.8f, -12, 67.5f)], Bounds = new(-2.5f, 58.5f, 5f, 10f) });
        Guardian.Broke += CoreBroke;
        Guardian.Slammed += GuardianSlam;
        Guardian.Changed += GuardianDoes;
        Label("Temple guardian: climb it, break its three cores", new(5.2f, -10.4f, 52.5f), new(1f, 0.85f, 0.5f));
        foreach (var (x, z) in new[] { (-5.6f, 55f), (5.6f, 55f), (-5.6f, 73f), (5.6f, 73f) }) kit.Pillar(new(x, -12, z), 0.9f, 6.4f);

        // Gold room: a shut chamber, not a ledge over nothing.
        Paving(kit, 7.8f, 20, 56, 72, -12f, 2f, 0.4f);
        foreach (var (at, size) in new[] { (new Vector3(20.4f, -8.6f, 64), new Vector3(1.2f, 7.6f, 17.6f)), (new(14.4f, -8.6f, 55.6f), new(12.6f, 7.6f, 1.2f)), (new(14.4f, -8.6f, 72.4f), new(12.6f, 7.6f, 1.2f)), (new(14.6f, -4.9f, 64), new(13f, 1f, 17.6f)) })
            kit.Block(at, size, solid: true, moss: 0.3f);
        foreach (float z in new[] { 58f, 70f }) kit.Pillar(new(11.5f, -12, z), 0.9f, 6.6f);
        Prop("floor2-gold-large.glb", new(15, -12, 64)); Prop("floor2-gold-small.glb", new(12, -12, 60));
        _goldWall = new Node3D { Name = "GoldWall", Position = new(8.5f, -9, 64) };
        AddChild(_goldWall);
        new CaveKitWall(_goldWall, kit.Masonry);
        _goldGlow = new OmniLight3D { Position = new(9.5f, -9.5f, 64), LightColor = new(1f, 0.8f, 0.25f), OmniRange = 9f, LightEnergy = 0f };
        AddChild(_goldGlow);

        BuildAscent(kit);

        kit.Lit(new(0.8f, 1.2f, 27f), new(4.5f, 0.1f, 4.5f), new(0.85f, 0.95f, 0.95f), 1.6f);
        kit.Lit(new(0f, 5f, 63.5f), new(8f, 0.1f, 8f), new(0.9f, 0.95f, 0.8f), 1.6f);
        kit.Shaft(new(2.6f, 3f, 25.4f), new(-0.6f, -12f, 28.4f), 6f, new(0.85f, 0.92f, 0.95f), 30f, 16f, false);
        kit.Shaft(new(1.5f, 10f, 60f), new(0, -11f, 64.4f), 11f, new(0.95f, 0.93f, 0.82f), 26f, 11f);
        kit.Drift(new(0.4f, -8f, 27), new(1.2f, 3.5f, 1.2f), 40, 8f, 0.04f, new(1f, 1f, 0.9f, 0.5f), 0.1f);
        kit.Drift(new(0.4f, -6f, 63.5f), new(2.6f, 5f, 2.6f), 80, 8f, 0.045f, new(1f, 1f, 0.9f, 0.5f), 0.1f);
        GalleryTrap(kit);
        AscentTrap(kit);
        kit.Finish();
    }

    public const float FootOfStairs = 74f, StepHigh = 0.2f, StepDeep = 0.6f;
    public const int Steps = 60;

    private void BuildAscent(CaveKit kit)
    {
        // Steps to walk up at a run, z 74..110, y -12 -> 0. What the feet are on is a slope through the middle of them
        for (int i = 0; i < Steps; i++)
        {
            float z = FootOfStairs + (i + 0.5f) * StepDeep, top = Ground + (i + 1) * StepHigh;
            for (int k = 0; k < 5; k++) kit.Block(new((k - 2) * 2.4f, top - 0.5f, z), new(2.36f, 1f, StepDeep), moss: 0.4f + 0.12f * Mathf.Abs(k - 2), wear: 0.025f);
        }
        float rise = Steps * StepHigh, run = Steps * StepDeep, slope = Mathf.Atan2(rise, run);
        kit.Solid(new Vector3(0f, Ground + rise / 2f, FootOfStairs + run / 2f - 0.15f) - new Vector3(0f, Mathf.Cos(slope), -Mathf.Sin(slope)) * 0.5f, new(12f, 1f, Mathf.Sqrt(rise * rise + run * run)), new(-slope, 0f, 0f));
        for (int i = 0; i < 24; i++)
        {
            float z = 74.75f + i * 1.5f, y = FloorAt(z);
            foreach (int s in new[] { -1, 1 })
            {
                kit.Block(new(s * 8.9f, y - 1.4f, z), new(6f, 2.2f, 1.6f), kit.Rock, moss: 0.9f, wear: 0.15f, solid: true);   // banks: no gap down the side
                if (i % 3 == 1) Rubble(kit, new(s * 7.8f, y - 0.35f, z), 5, 0.9f, 1.3f);
                kit.Fern(new(s * kit.Rand(6.2f, 7.5f), y - 0.3f, z + kit.Rand(-0.6f, 0.6f)), 3.2f);
                for (int k = 0; k < 2; k++) kit.Root(new(s * kit.Rand(8.6f, 9.4f), y + kit.Rand(3f, 7f), z + kit.Rand(-0.7f, 0.7f)), new(-s, 0, 0), kit.Rand(2f, 6.5f), kit.Rand(0.03f, 0.15f), 0.9f);
            }
            if (i % 6 == 4) kit.Pillar(new(-6.9f, y - 0.6f, z), 0.9f, kit.Rand(2f, 5f));
        }
        Paving(kit, -7, 7, 110, 118, 0f, 2f, 1f, 2f);
        foreach (int s in new[] { -1, 1 }) kit.Block(new(s * 9.4f, -1f, 114.5f), new(5f, 2.2f, 12f), kit.Rock, moss: 0.9f, wear: 0.25f, solid: true);
        kit.Block(new(0, 4f, 121.4f), new(24f, 14f, 1.6f), kit.Rock, solid: true, wear: 0.4f, moss: 1f);
        for (int i = 0; i < 3; i++)
        {
            float z = 82 + i * 10, y = FloorAt(z);      // on a level with the stairs outside it
            Prop("floor2-gold-small.glb", new(7.4f, y, z));
            kit.Block(new(7.6f, y - 0.5f, z), new(3.4f, 1f, 3.6f), solid: true, moss: 0.8f);
            var door = new Node3D { Name = "Seal" + i, Position = new(6.1f, y + 2f, z), Visible = false };
            var b = new StaticBody3D();
            b.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(0.6f, 4, 4) } });
            b.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(0.6f, 4, 4) }, MaterialOverride = kit.Masonry });
            door.AddChild(b);
            AddChild(door);
            _sealDoors.Add(door);
        }
        Label("Way out — grab loot, beat the collapse", new(3.5f, 2.5f, 112), new(0.7f, 1f, 0.7f));
        // Daylight at the top.
        for (int i = 0; i < 60; i++) { float a = kit.Rand(0f, Mathf.Tau); kit.Fern(new(Mathf.Cos(a) * 4.2f, 10.8f + kit.Rand(-0.8f, 0.6f), 111 + Mathf.Sin(a) * 4.2f), 4f); }
        for (int i = 0; i < 18; i++) { float a = kit.Rand(0f, Mathf.Tau); kit.Hang(new(Mathf.Cos(a) * 3.8f, 10.8f, 111 + Mathf.Sin(a) * 3.8f), kit.Rand(1.5f, 7f), 0.05f, kit.Wood, 0.12f, 1f); }
        kit.Lit(new(0, 15f, 111), new(14, 0.1f, 14), new(0.75f, 0.95f, 0.72f), 1.4f);
        kit.Shaft(new(0, 14.5f, 113.5f), new(0, 0, 109f), 24f, Daylight, 24f, 12f);
        kit.Glow(new(0, -3f, 96f), new(0.5f, 0.72f, 0.58f), 4f, 20f, 0.2f); kit.Glow(new(0, -7f, 82f), new(0.45f, 0.62f, 0.55f), 3f, 16f, 0.2f);
        kit.Drift(new(0, 4f, 110f), new(4f, 4f, 4f), 90, 8f, 0.05f, new(0.9f, 1f, 0.9f, 0.5f), 0.12f);
    }

    // The wall that lies: one slab that goes when the guardian falls.
    private readonly struct CaveKitWall
    {
        public CaveKitWall(Node3D root, Material stone)
        {
            var body = new StaticBody3D();
            body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(1, 7, 8.8f) } });
            body.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(1, 7, 8.8f) }, MaterialOverride = stone });
            root.AddChild(body);
        }
    }
}
