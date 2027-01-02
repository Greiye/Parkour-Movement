using System.Collections.Generic;
using Godot;

// How the temple climb looks: a stone city gone back to the forest. Towers, trees, ivy, broken lanterns, a pool and mist.
// Built from the caves' stones and textures (CaveKit). Only looks and scenery to the sides: the way up is in DelveIntro.cs.
public partial class DelveIntro
{
    private CaveKit _ruin;                              // set while the climb is being built: boxes come out as worn stone
    private readonly List<Transform3D> _sprays = new(), _ivy = new();
    private Godot.Environment _mist;
    private Camera3D _mistCamera;
    private DirectionalLight3D _light;
    private (Basis Way, float Energy, Color Colour, float Beam) _lightWas;

    private void Overgrow(CaveKit kit)
    {
        // Two streets' worth of towers, with the temple door in the gap between the last two
        Tower(kit, new(19f, 0f, 219f), 11f, 12f, 27f);
        Tower(kit, new(20f, 0f, 243f), 12f, 14f, 38f);
        Tower(kit, new(-20f, 0f, 246f), 11f, 14f, 31f);
        Tower(kit, new(-34f, 0f, 224f), 11f, 12f, 40f);
        Tower(kit, new(-17f, 0f, 281f), 13f, 13f, 46f);
        Tower(kit, new(17f, 0f, 283f), 13f, 13f, 39f);
        Tower(kit, new(35f, 0f, 262f), 12f, 12f, 48f);
        Tower(kit, new(33f, 0f, 201f), 10f, 10f, 21f);

        // Trees where nobody has to walk: beside the way, on the ledges of the towers, over the temple
        foreach (var (x, y, z, high) in new[]
        {
            (11.6f, 0f, 208f, 11f), (-12.2f, 0f, 217f, 15f), (12.6f, 0f, 230f, 17f), (-13f, 0f, 235f, 18f), (-32f, 0f, 208f, 13f), (24f, 0f, 205f, 14f),
            (-11.5f, 0f, 256f, 21f), (12f, 0f, 256f, 22f), (-7.4f, 18.6f, 265f, 8f), (6.6f, 18.6f, 265f, 7f), (15.5f, 15.6f, 214.5f, 8f), (-16f, 17.8f, 240.5f, 9f),
        }) Tree(kit, new(x, y, z), high);

        // Ivy down the walls to the sides of the holds, never over them
        foreach (float side in new[] { -1f, 1f })
        {
            Ivy(new(side * 7.6f, 5.75f, 213.95f), 2.4f, 4.2f, Vector3.Forward);
            for (int i = 0; i < 5; i++) Ivy(new(side * 9.05f, 5.5f, 217f + i * 3.9f), 2.6f, 2.6f + i % 3, new(side, 0f, 0f));
            Ivy(new(side * 9.05f, 11f, 238f), 4f, 6.5f, new(side, 0f, 0f));
            Ivy(new(side * 6.4f, 18.6f, 264.45f), 3.4f, 4.4f, Vector3.Forward);
            Ivy(new(side * 7f, 12.6f, 255.9f), 3f, 1.5f, Vector3.Forward);
        }
        // Over the top of the first wall, short enough to leave every hold in sight
        for (int i = 0; i < 6; i++) Ivy(new(-4.4f + i * 1.8f, 5.95f, 213.9f), 1.1f, 0.3f, Vector3.Forward);
        Ivy(new(20f, 14.5f, 235.8f), 9f, 9f, Vector3.Forward);
        Ivy(new(19f, 14.6f, 212.8f), 8f, 10f, Vector3.Forward);
        Ivy(new(-34f, 21.5f, 217.8f), 9f, 15f, Vector3.Forward);
        Ivy(new(-20f, 16.8f, 238.8f), 8f, 10f, Vector3.Forward);
        Ivy(new(-8.1f, 11f, 234.05f), 1.7f, 4.6f, Vector3.Forward);
        Ivy(new(7.4f, 11f, 234.5f), 3f, 2f, Vector3.Forward);
        Ivy(new(7.4f, 8.9f, 229.95f), 2.8f, 3f, Vector3.Forward);
        Ivy(new(13.4f, 16f, 218f), 7f, 9f, Vector3.Left);
        Ivy(new(-14.4f, 18f, 246f), 8f, 11f, Vector3.Right);

        // Vines hanging free from the lintel, and roots over the edges
        for (int i = 0; i < 7; i++) kit.Hang(new(-7.5f + i * 2.5f, 17.4f, 264.2f), 1.2f + i * 5 % 7 * 0.45f, 0.035f, kit.Wood, 0.12f, 0.9f, 0.8f);
        foreach (var (x, y, z) in new[] { (-8.2f, 5.6f, 213.9f), (6.9f, 5.6f, 213.9f), (8.3f, 5.6f, 226.4f), (-6.2f, 11f, 240.9f), (5.6f, 11f, 240.9f) })
            kit.Root(new(x, y, z), Vector3.Forward, Mathf.Min(y * 0.85f, 5.2f), 0.1f);

        // Low growth along every foot
        for (int i = 0; i < 90; i++)
        {
            float side = i % 2 == 0 ? -1f : 1f, z = 197f + i * 0.75f;
            if (side < 0f && z < 212f) continue;            // the pool
            kit.Fern(new(side * kit.Rand(9.6f, 13.5f), 0f, z), 3.2f);
            if (i < 40) kit.Fern(new(side * kit.Rand(5.5f, 9.5f), 0f, 197f + i * 0.4f), 2f);
            if (i % 3 == 0) Bush(kit, new(side * kit.Rand(10f, 13f), 0.3f, z + 0.7f), kit.Rand(1.2f, 2.1f));
        }
        foreach (var at in new Vector3[] { new(-8.3f, 5.5f, 219f), new(8.4f, 5.5f, 220.4f), new(-8.4f, 5.5f, 229.3f), new(-8.3f, 11f, 238.4f), new(8.3f, 11f, 236.6f), new(-6.4f, 12.6f, 257f), new(6.3f, 12.6f, 263f), new(-6.8f, 0f, 213.2f), new(8.3f, 0f, 213.2f) })
            for (int i = 0; i < 3; i++) kit.Fern(at + new Vector3(kit.Rand(-0.4f, 0.4f), 0f, kit.Rand(-0.6f, 0.6f)), 2.2f);
        foreach (var (x, z, size) in new[] { (-9.4f, 212.4f, 1.1f), (10.4f, 211.6f, 1.5f), (-9.8f, 203f, 0.8f), (-29f, 200f, 1.6f), (-20f, 211.6f, 1.3f), (10.6f, 224f, 1.4f), (-10.8f, 228f, 1.2f), (11.4f, 200.5f, 0.9f) })
            kit.Boulder(new(x, size * 0.15f, z), size);
        // A column that came down across the bank
        kit.Block(new(-14.5f, 0.55f, 213.6f), new(8.5f, 1f, 1f), moss: 1f, wear: 0.09f, turn: new(0.1f, 0.35f, 0.07f), solid: true);
        kit.Pool(new(-20f, -0.2f, 204f), new(20f, 14f));

        Lantern(kit, new(6.9f, 0f, 204.5f), 0.1f, true);
        Lantern(kit, new(-8.6f, 0f, 209.6f), -0.32f, false);
        Lantern(kit, new(8.2f, 5.5f, 217.6f), -0.16f, true);
        Lantern(kit, new(-8.3f, 11f, 236.6f), 0.14f, true);
        Lantern(kit, new(10.6f, 0f, 236f), 0.5f, false);

        // Light through the gaps in the leaves, and the haze it shows up in
        Color pale = new(0.78f, 0.93f, 0.9f);
        kit.Shaft(new(-11f, 27f, 204f), new(-1f, 1f, 213f), 13f, pale, 9f, 5f);
        kit.Shaft(new(12f, 32f, 222f), new(-1f, 6f, 231f), 12f, pale, 9f, 5f);
        kit.Shaft(new(0f, 40f, 290f), new(0f, 14f, 258f), 17f, pale, 6f, 3.2f, false);
        kit.Drift(new(0f, 0.8f, 206f), new(20f, 0.4f, 9f), 34, 11f, 6f, new(0.6f, 0.74f, 0.75f, 0.05f), 0.12f);
        kit.Drift(new(0f, 6f, 226f), new(9f, 3f, 9f), 60, 9f, 0.035f, new(0.95f, 1f, 0.85f, 0.7f), 0.1f);

        foreach (var (cards, offset) in new[] { (_sprays, 0f), (_ivy, 0.5f) }) AddChild(Leaves(cards, offset));
    }

    // Storeys of piers with dark openings between, each set back from the one below, some of it fallen away
    private static void Tower(CaveKit kit, Vector3 foot, float wide, float deep, float high)
    {
        kit.Solid(foot + Vector3.Up * high / 2f, new(wide, high, deep));
        float from = foot.Y;
        foreach (float share in new[] { 0.55f, 0.3f, 0.15f })
        {
            float tall = high * share, top = from + tall;
            kit.Block(new(foot.X, from + tall / 2f, foot.Z), new(wide - 1.3f, tall, deep - 1.3f), moss: 0.3f, shade: 0.2f);
            foreach (bool front in new[] { true, false })
                foreach (float side in new[] { -1f, 1f })
                {
                    float run = front ? wide : deep, off = side * ((front ? deep : wide) / 2f - 0.4f);
                    Vector3 On(float along, float y, float back = 0f) => foot with { Y = y } + (front ? new Vector3(along, 0f, off - side * back) : new Vector3(off - side * back, 0f, along));
                    Vector3 Size(float along, float y, float depth) => front ? new(along, y, depth) : new(depth, y, along);
                    int piers = Mathf.RoundToInt(run / 2.5f), floors = Mathf.Max(1, Mathf.RoundToInt(tall / 4f));
                    float each = tall / floors;
                    for (int f = 0; f < floors; f++)
                    {
                        for (int p = 0; p <= piers; p++)
                            if (kit.Rand(0f, 1f) > 0.07f) kit.Block(On(Mathf.Lerp(-run / 2f + 0.45f, run / 2f - 0.45f, p / (float)piers), from + each * (f + 0.5f)), Size(0.85f, each * 0.99f, 0.8f), moss: 1f, wear: 0.05f);
                        if (kit.Rand(0f, 1f) > 0.12f) kit.Block(On(0f, from + each * f + 0.45f, 0.2f), Size(run - 0.6f, 0.9f, 0.6f), moss: 1f, wear: 0.07f, shade: 0.8f);
                        for (int p = 0; p < piers; p++)      // a sill, a bar, or nothing left
                            if (kit.Rand(0f, 1f) > 0.45f) kit.Block(On(Mathf.Lerp(-run / 2f + 0.45f, run / 2f - 0.45f, (p + 0.5f) / piers), from + each * f + each * 0.62f, 0.3f), Size(run / piers, 0.16f, 0.2f), moss: 0.6f, turn: new(0f, 0f, front ? kit.Rand(-0.12f, 0.12f) : 0f), shade: 0.5f);
                    }
                }
            kit.Block(new(foot.X, top - 0.35f, foot.Z), new(wide + 0.9f, 0.6f, deep + 0.9f), moss: 1f, wear: 0.12f);
            kit.Block(new(foot.X, top + 0.15f, foot.Z), new(wide + 0.3f, 0.5f, deep + 0.3f), moss: 1f, wear: 0.1f);
            (from, wide, deep) = (top, wide - 2.6f, deep - 2.6f);
        }
    }

    private void Tree(CaveKit kit, Vector3 foot, float high)
    {
        var trunk = new Vector3[6];
        var bend = Vector3.Zero;
        for (int i = 0; i < trunk.Length; i++)
        {
            trunk[i] = foot + bend + Vector3.Up * (high * 0.8f * i / 5f - 0.3f);
            bend += new Vector3(kit.Rand(-1f, 1f), 0f, kit.Rand(-1f, 1f)) * high * 0.045f;
        }
        kit.Tube(trunk, high * 0.028f, high * 0.01f, kit.Wood, 0.7f, 7, 0.75f);
        for (int i = 0; i < 3; i++)       // where it holds on to the ground
        {
            float way = i * 2.1f + high;
            var out_ = new Vector3(Mathf.Cos(way), 0f, Mathf.Sin(way));
            kit.Tube([foot + Vector3.Up * high * 0.07f, foot + out_ * high * 0.05f + Vector3.Up * 0.12f, foot + out_ * high * 0.1f + Vector3.Down * 0.15f], high * 0.014f, high * 0.005f, kit.Wood, 0.9f, 5, 0.7f);
        }
        for (int i = 0; i < 13; i++)
        {
            float t = 2f + i / 12f * 3f, way = i * 2.4f + high;
            int k = Mathf.Min((int)t, 4);
            Vector3 from = trunk[k].Lerp(trunk[k + 1], t - k), out_ = new(Mathf.Cos(way), kit.Rand(0.25f, 0.7f), Mathf.Sin(way));
            float reach = high * Mathf.Lerp(0.36f, 0.17f, i / 12f);
            Vector3 middle = from + out_ * reach * 0.5f, end = from + out_ * reach + Vector3.Up * reach * 0.15f;
            kit.Tube([from, middle, end], high * 0.009f, high * 0.003f, kit.Wood, 0.5f, 4, 0.7f);
            for (int c = 0; c < 20; c++)
                Spray(kit, middle.Lerp(end, kit.Rand(0.2f, 1.25f)) + new Vector3(kit.Rand(-1f, 1f), kit.Rand(-0.5f, 0.6f), kit.Rand(-1f, 1f)) * high * 0.08f, 0.35f + high * kit.Rand(0.045f, 0.08f));
        }
    }

    private void Bush(CaveKit kit, Vector3 at, float size) { for (int i = 0; i < 8; i++) Spray(kit, at + new Vector3(kit.Rand(-0.5f, 0.5f), kit.Rand(-0.1f, 0.35f), kit.Rand(-0.5f, 0.5f)) * size, size * kit.Rand(0.6f, 0.95f)); }

    private void Spray(CaveKit kit, Vector3 at, float size) =>
        _sprays.Add(new Transform3D(Basis.FromEuler(new(kit.Rand(-1.1f, 1.1f), kit.Rand(0f, Mathf.Tau), kit.Rand(0f, Mathf.Tau))).Scaled(Vector3.One * size), at));

    // From the top edge down, thinning out; way is out of the wall
    private void Ivy(Vector3 top, float wide, float length, Vector3 way)
    {
        var kit = _ruin;
        var across = Vector3.Up.Cross(way);
        for (float y = 0f; y < length; y += 0.32f)
            for (float x = -wide / 2f; x < wide / 2f; x += 0.42f)
            {
                if (kit.Rand(0f, 1f) < y / length * 0.85f) continue;
                var tilt = new Basis(across, kit.Rand(-0.35f, 0.05f)) * new Basis(way, kit.Rand(-0.35f, 0.35f)) * new Basis(across, Vector3.Up, way);
                _ivy.Add(new Transform3D(tilt.Scaled(Vector3.One * kit.Rand(0.65f, 1.05f)), top + across * (x + kit.Rand(-0.2f, 0.2f)) + Vector3.Down * (y + kit.Rand(0f, 0.2f)) + way * kit.Rand(0.05f, 0.2f)));
            }
    }

    private static MultiMeshInstance3D Leaves(List<Transform3D> cards, float offset)
    {
        var multi = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new QuadMesh(), InstanceCount = cards.Count };
        for (int i = 0; i < cards.Count; i++) multi.SetInstanceTransform(i, cards[i]);
        return new MultiMeshInstance3D
        {
            Name = "Leaves", Multimesh = multi,
            MaterialOverride = new StandardMaterial3D
            {
                AlbedoTexture = CaveKit.Tex("leaves.png"), TextureFilter = BaseMaterial3D.TextureFilterEnum.NearestWithMipmaps, Uv1Scale = new(0.5f, 1f, 1f), Uv1Offset = new(offset, 0f, 0f), AlbedoColor = new(0.72f, 0.86f, 0.7f),
                Transparency = BaseMaterial3D.TransparencyEnum.AlphaScissor, AlphaScissorThreshold = 0.35f, CullMode = BaseMaterial3D.CullModeEnum.Disabled,
                Roughness = 0.85f, BacklightEnabled = true, Backlight = new(0.22f, 0.3f, 0.12f),
            },
        };
    }

    // An iron post with a hook and a cage on it, out of true since the city fell. A few still burn, to show the way
    private static void Lantern(CaveKit kit, Vector3 foot, float lean, bool lit)
    {
        Vector3 up = new Vector3(Mathf.Sin(lean), Mathf.Cos(lean), 0f), head = foot + up * 3.3f;
        float in_ = foot.X > 0f ? -1f : 1f;
        void Bar(float thick, params Vector3[] path) => kit.Tube(path, thick, thick * 0.8f, kit.Rock, 0.35f, 5, 0.3f);
        kit.Block(foot + Vector3.Up * 0.15f, new(0.5f, 0.36f, 0.5f), moss: 1f);
        Bar(0.055f, foot, foot + up * 1.7f, head);
        Vector3 hook = head + new Vector3(in_ * 0.75f, 0.12f, 0f), cage = hook + Vector3.Down * 0.62f;
        Bar(0.03f, head + Vector3.Down * 0.25f, head + new Vector3(in_ * 0.4f, 0.22f, 0f), hook);
        Bar(0.012f, hook, cage + Vector3.Up * 0.26f);
        foreach (float x in new[] { -0.13f, 0.13f }) foreach (float z in new[] { -0.13f, 0.13f }) Bar(0.014f, cage + new Vector3(x, 0.22f, z), cage + new Vector3(x * 0.8f, -0.2f, z * 0.8f));
        foreach (float y in new[] { 0.23f, -0.21f }) kit.Block(cage + Vector3.Up * y, new(0.36f, 0.05f, 0.36f), kit.Rock, 0.3f, 0.01f, shade: 0.3f);
        kit.Hang(hook, 1.3f, 0.02f, kit.Wood, 0.08f, 0.9f);
        if (!lit) return;
        kit.Lit(cage + Vector3.Down * 0.08f, new(0.09f, 0.14f, 0.09f), Lamplight, 3f);
        kit.Glow(cage, Lamplight, 1.6f, 6.5f);
    }

    // ---------- air: on the camera, as in the caves, so the map's own sky stays as it was ----------
    private void MistLook()
    {
        if (Now != Beat.Climb) { LeaveMist(); return; }
        _mist ??= new Godot.Environment
        {
            BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new(0.2f, 0.31f, 0.345f),
            AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new(0.42f, 0.55f, 0.56f), AmbientLightEnergy = 0.4f,
            ReflectedLightSource = Godot.Environment.ReflectionSource.Disabled,
            TonemapMode = Godot.Environment.ToneMapper.Aces, TonemapExposure = 1.15f, TonemapWhite = 6f,
            GlowEnabled = true, GlowIntensity = 0.5f, GlowBloom = 0.05f, SsaoRadius = 1.4f, SsaoIntensity = 2.4f,
            FogEnabled = true, FogLightColor = new(0.2f, 0.31f, 0.345f), FogDensity = 0.011f, FogSkyAffect = 0f,
            VolumetricFogDensity = 0.008f, VolumetricFogAlbedo = new(0.62f, 0.76f, 0.76f), VolumetricFogAnisotropy = 0.4f, VolumetricFogLength = 80f, VolumetricFogAmbientInject = 0.1f,
        };
        _mist.VolumetricFogEnabled = _mist.SsaoEnabled = Chapter1.LightEffects;
        if (_light == null && GetParent().GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun)
        {
            (_light, _lightWas) = (sun, (sun.Basis, sun.LightEnergy, sun.LightColor, sun.LightVolumetricFogEnergy));
            // Low across the walls: the holds are found by the shadows under them, not by a colour
            sun.Basis = Basis.LookingAt(new Vector3(0.5f, -0.74f, 0.45f).Normalized(), Vector3.Up);
            (sun.LightEnergy, sun.LightColor, sun.LightVolumetricFogEnergy) = (1.6f, new(0.95f, 0.95f, 0.84f), 2f);
        }
        var camera = GetViewport().GetCamera3D();
        if (camera != _mistCamera) ClearCamera();
        _mistCamera = camera;
        if (camera != null) camera.Environment = _mist;
    }

    private void ClearCamera() { if (IsInstanceValid(_mistCamera) && _mistCamera.Environment == _mist) _mistCamera.Environment = null; }

    private void LeaveMist()
    {
        ClearCamera();
        _mistCamera = null;
        if (IsInstanceValid(_light)) (_light.Basis, _light.LightEnergy, _light.LightColor, _light.LightVolumetricFogEnergy) = _lightWas;
        _light = null;
    }
}
