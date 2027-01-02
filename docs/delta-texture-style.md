# Delta texture style — Artheria: Delver (test slice, 2026-12-26)

Reference: *Delta* (Steam 3714420) trailer. Method copied, art original:
chunky low-res textures, flat colour zones, baked grime, emissive route
strips, depth fog. Sci-fi panels translated to medieval: stone, wood,
moss, rust, canvas, glowing runes.

## Hard numbers
- One atlas: `demo/textures/delta_atlas.png`, 512x512, 8x8 grid, 64px tiles
  (drawn 32x32, upscaled x2 nearest). ~63 KB. Budget: <1 MB all env textures.
- Texel density: one tile per 2 m, pixels of 6 cm, enforced by
  world-space projection in the shader — box size never stretches texels.
- Filtering: nearest + mipmaps. No smoothing, ever.
- Albedo only. No normal, roughness, metalness, or AO maps. Roughness 0.95,
  specular disabled, lambert diffuse.
- One shared shader (`addons/building_module/DeltaTextures.cs`,
  namespace BuildingModule; `demo/DeltaTextures.cs` forwards), materials cached by
  (tile, tint, emissive). Vertex colour multiplies albedo.
- Colour: muted base palette (stone #6b6f66, wood #7a5836, moss #4a683a),
  saturation reserved for emissive route strips (cyan #40e6d6 floor 1,
  amber #ffb040 floor 2, red = danger). Brightness comes from the original
  flat colour via grey tint = clamp(lum(colour)/lum(tile), 0.3, 1.7).
- Fog: depth fog on training grounds, 30 m -> 95 m, #9eb3c7.
- No dither (2027-01-02: it flickered). Patches of four shades go over each tile, in its own pixels.
- Tiles are flat shapes in six shades, cool when dark and warm when light (`ramp`), never loose dots.
- Optional later: 0.5x render scale, pixelated upscale. Not in this slice.
- Building module: `Building.Draw` + placeholder props route through
  `DeltaTextures.Paint/Mat`, so tavern shell and exported buildings are
  textured with no host wiring. GLB prop models keep their own palettes, in steps (`tools/step_palettes.py`).
- Fallback: `DELTA_TEXTURES=0` env var = old flat paint. Translucent
  telegraphs always stay flat. Textured GLB props are untouched.

## Tile index (row-major, 0-31; 32-63 are tinted variants)
0 stone_block, 1 cracked_stone, 2 cave_rock, 3 cobble_floor,
4 wood_planks, 5 wood_dark, 6 bark, 7 dirt, 8 moss_ground, 9 grass,
10 plaster, 11 roof_tile, 12 brick, 13 metal_grate, 14 rust_metal,
15 iron_plate, 16 gold, 17 rune_stone, 18 emissive_cyan,
19 emissive_amber, 20 emissive_red, 21 cloth_red, 22 canvas, 23 sand,
24 snow, 25 water_teal, 26 lava, 27 bone, 28 leather, 29 thatch,
30 stone_dark, 31 marble.

The caves, the yard and the town have pictures of their own: `tools/pixel_caves.py`, `tools/pixel_tiles.py`, `tools/town/pixel_sheets.py`.

## Rules for other models / future assets
1. New env texture = new tile in `tools/make_delta_atlas.py`, regenerate,
   never a standalone texture file. Atlas stays 512x512 until proven full.
2. New geometry: low-poly boxes/prisms, hard edges, no bevels; UVs ignored
   (world projection), so any mesh works if normals are sane.
3. `DeltaTextures.Paint(colour)` for greybox, `DeltaTextures.Mat(tile, tint,
   emissive)` for explicit surfaces. Do not create StandardMaterial3D for
   environment geometry.
4. Emissive = route/danger language only, not decoration everywhere.
5. Web budget: env draw calls target <50/area (merge static geometry when
   an area exceeds it), textures <1 MB total, no per-frame allocation.
   Note: Godot C# still blocks web export; a browser slice reuses this
   atlas + spec in GDScript/Three.js.
