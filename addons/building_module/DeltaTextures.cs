using System.Collections.Generic;
using Godot;

// Delta-style texture slice (Michael, 2026-12-26): one 512x512 atlas,
// 64 tiles of 64px, each drawn at 32px: pixels of 6 cm
// on any box size (world-space projection in the shader,
// no UV stretching), albedo only, no normal/roughness maps.
// Spec: docs/delta-texture-style.md. Atlas: tools/make_delta_atlas.py.
// Core lives in building_module (no demo/ types, per module contract);
// demo/DeltaTextures.cs is a thin forwarding wrapper for old callers.
// Default ON; DELTA_TEXTURES=0 (or a missing atlas) falls back to flat paint.
namespace BuildingModule;

public static class DeltaTextures
{
    public enum Tile
    {
        StoneBlock, CrackedStone, CaveRock, CobbleFloor, WoodPlanks, WoodDark, Bark, Dirt,
        MossGround, Grass, Plaster, RoofTile, Brick, MetalGrate, RustMetal, IronPlate,
        Gold, RuneStone, EmissiveCyan, EmissiveAmber, EmissiveRed, ClothRed, Canvas, Sand,
        Snow, WaterTeal, Lava, Bone, Leather, Thatch, StoneDark, Marble,
    }

    // Average tile luminance (printed by tools/make_delta_atlas.py); Paint
    // scales brightness by original/tile so dark stays dark, bright glows.
    private static readonly float[] Lum =
    [
        0.388f, 0.346f, 0.276f, 0.306f, 0.338f, 0.239f, 0.216f, 0.318f,
        0.346f, 0.443f, 0.645f, 0.332f, 0.332f, 0.279f, 0.303f, 0.386f,
        0.544f, 0.321f, 0.261f, 0.253f, 0.168f, 0.250f, 0.587f, 0.682f,
        0.887f, 0.372f, 0.221f, 0.764f, 0.316f, 0.456f, 0.226f, 0.768f,
    ];

    public static bool Enabled => OS.GetEnvironment("DELTA_TEXTURES") != "0";

    private static Texture2D _atlas;
    private static Shader _shader;
    private static readonly Dictionary<(int, uint, bool), Material> Cache = new();

    private static bool Load()
    {
        if (_atlas != null) return true;
        foreach (var path in new[] { "res://addons/building_module/textures/delta_atlas.png", "res://demo/textures/delta_atlas.png" })
            if (ResourceLoader.Exists(path)) { _atlas = GD.Load<Texture2D>(path); break; }
        if (_atlas == null) return false;
        _shader = new Shader
        {
            Code = """
                shader_type spatial;
                render_mode diffuse_lambert, specular_disabled;
                uniform sampler2D atlas : filter_nearest_mipmap, repeat_disable;
                uniform vec2 tile = vec2(0.0);
                uniform vec4 tint : source_color = vec4(1.0);
                uniform float emission_strength = 0.0;
                varying vec3 wp;
                varying vec3 wn;
                void vertex() {
                    wp = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
                    wn = normalize((MODEL_MATRIX * vec4(NORMAL, 0.0)).xyz);
                }
                float chance(vec2 at) { return fract(sin(dot(at, vec2(12.9898, 78.233))) * 43758.5453); }
                void fragment() {
                    vec3 an = abs(wn);
                    vec2 p = (an.y > an.x && an.y > an.z) ? wp.xz
                           : (an.x > an.z ? vec2(wp.z, -wp.y) : vec2(wp.x, -wp.y)); // pictures start at the top
                    vec2 cell = fract(p * 0.5); // one 64px tile per 2 m
                    vec3 tex = textureGrad(atlas, (tile + cell) / 8.0, dFdx(p) / 16.0, dFdy(p) / 16.0).rgb; // no line where the tile starts again
                    // patches of light and dark over it, in its own pixels, so that it does not look tiled
                    vec2 at = floor(p * 16.0) / 16.0 * 0.7, c = floor(at), f = smoothstep(0.0, 1.0, at - c);
                    float worn = mix(mix(chance(c), chance(c + vec2(1.0, 0.0)), f.x), mix(chance(c + vec2(0.0, 1.0)), chance(c + vec2(1.0)), f.x), f.y);
                    tex *= 0.9 + 0.07 * floor(worn * 4.0);
                    ALBEDO = tex * tint.rgb * COLOR.rgb;
                    ROUGHNESS = 0.95;
                    EMISSION = tex * tint.rgb * emission_strength;
                }
                """,
        };
        return true;
    }

    public static Material Mat(Tile tile, Color tint, bool emissive = false)
    {
        if (!Enabled || !Load())
            return new StandardMaterial3D { AlbedoColor = tint, Roughness = 0.95f };
        var key = ((int)tile, tint.ToRgba32(), emissive);
        if (Cache.TryGetValue(key, out var hit)) return hit;
        var mat = new ShaderMaterial { Shader = _shader };
        mat.SetShaderParameter("atlas", _atlas);
        mat.SetShaderParameter("tile", new Vector2((int)tile % 8, (int)tile / 8));
        mat.SetShaderParameter("tint", tint);
        mat.SetShaderParameter("emission_strength", emissive ? 1.6f : 0f);
        return Cache[key] = mat;
    }

    // Drop-in replacement for the old flat Paint(Color): picks a tile by hue
    // family, keeps the original brightness via a grey tint.
    public static Material Paint(Color c)
    {
        if (!Enabled || c.A < 0.99f || !Load()) // translucent telegraphs stay flat
            return new StandardMaterial3D { AlbedoColor = c, Roughness = 0.95f, Transparency = c.A < 0.99f ? BaseMaterial3D.TransparencyEnum.Alpha : BaseMaterial3D.TransparencyEnum.Disabled };
        float lum = 0.2126f * c.R + 0.7152f * c.G + 0.0722f * c.B;
        float sat = Mathf.Max(c.R, Mathf.Max(c.G, c.B)) - Mathf.Min(c.R, Mathf.Min(c.G, c.B));
        Tile tile;
        bool emissive = false;
        if (sat > 0.35f && (lum > 0.62f || (c.R > 0.93f && c.G < 0.5f))) // fire / lamp / window glow, not orange paint
        {
            tile = c.G > c.R ? Tile.EmissiveCyan : Tile.EmissiveAmber;
            emissive = true;
        }
        else if (c.G > c.R * 1.25f && c.G > c.B * 1.25f) tile = lum > 0.3f ? Tile.Grass : Tile.MossGround;
        else if (c.B > c.R * 1.3f && c.B > c.G * 1.15f) tile = Tile.WaterTeal;
        else if (c.R > c.B * 1.6f && c.G > c.R * 0.72f && lum > 0.45f) tile = c.B < c.R * 0.41f ? Tile.Gold : Tile.Thatch;
        else if (c.R > c.G * 2.2f && c.R > c.B * 1.7f) tile = Tile.ClothRed;
        else if (c.R > c.B * 1.45f && c.R >= c.G) tile = lum < 0.22f ? Tile.WoodDark : Tile.WoodPlanks; // browns/orange
        else if (lum < 0.14f) tile = Tile.CaveRock;
        else if (lum < 0.24f) tile = Tile.StoneDark;
        else if (lum > 0.72f) tile = c.R > c.B * 1.08f ? Tile.Plaster : Tile.Marble;
        else tile = Tile.StoneBlock;
        float scale = Mathf.Clamp(lum / Lum[(int)tile], 0.3f, 1.3f);
        return Mat(tile, new Color(scale, scale, scale), emissive);
    }

    // Restyle flat-coloured environment geometry in place (training grounds
    // CSG course). Textured materials (GLB props, warehouse) are left alone.
    public static int Restyle(Node root)
    {
        int changed = 0;
        void Walk(Node n)
        {
            if (n is CsgShape3D csg && csg.Get("material").AsGodotObject() is StandardMaterial3D flat && flat.AlbedoTexture == null)
            {
                csg.MaterialOverride = Paint(flat.AlbedoColor);
                changed++;
            }
            else if (n is MeshInstance3D mesh && mesh.Mesh?.SurfaceGetMaterial(0) is StandardMaterial3D m
                     && m.AlbedoTexture == null && !m.EmissionEnabled)
            {
                mesh.MaterialOverride = Paint(m.AlbedoColor);
                changed++;
            }
            foreach (var child in n.GetChildren()) Walk(child);
        }
        Walk(root);
        return changed;
    }

    // Cheap depth fog: hides far greybox, sells the Delta mood, one setting.
    public static void Fog(Node sceneRoot, Color color, float begin = 30f, float end = 95f)
    {
        if (!Enabled) return;
        var world = sceneRoot.GetNodeOrNull<WorldEnvironment>("WorldEnvironment");
        if (world?.Environment == null) return;
        var env = (Godot.Environment)world.Environment.Duplicate();
        env.FogEnabled = true;
        env.FogMode = Godot.Environment.FogModeEnum.Depth;
        env.FogLightColor = color;
        env.FogDepthBegin = begin;
        env.FogDepthEnd = end;
        world.Environment = env;
    }
}
