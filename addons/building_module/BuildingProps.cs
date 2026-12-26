using System.Collections.Generic;

namespace BuildingModule;

// Dungeon props: low-poly GLB decor from the BuildingModule sandbox (Furnish -> Dungeon).
// The sandbox export does not embed decor definitions, so the table is mirrored here;
// BuildingModule's core/props.js is the source of truth — keep the two in step.
// Footprint is in 0.5 m cells and Height in metres, both after the 0.5 render scale
// (KayKit props are authored for 4 m dungeon walls, roughly 2x this game's furniture).
// Models are KayKit Dungeon Remastered 1.0, CC0 — https://kaykit.itch.io
public sealed record BuildingPropDef(string Model, int FootX, int FootZ, float Height, float Scale)
{
    public string Path => BuildingProps.ModelDir + Model;
}

public static class BuildingProps
{
    public const string ModelDir = "res://addons/building_module/props/";
    public const float Cell = 0.5f;

    public static readonly IReadOnlyDictionary<string, BuildingPropDef> Defs = new Dictionary<string, BuildingPropDef>
    {
        ["propChest"] = new("kaykit-chest.glb", 2, 2, 0.65f, 0.5f),
        ["propBarrel"] = new("kaykit-barrel_small.glb", 1, 1, 0.51f, 0.5f),
        ["propCrate"] = new("kaykit-box_large.glb", 2, 2, 0.75f, 0.5f),
        ["propTrunk"] = new("kaykit-trunk_medium_B.glb", 1, 1, 0.36f, 0.5f),
        ["propTableLong"] = new("kaykit-table_long.glb", 2, 4, 0.5f, 0.5f),
        ["propChair"] = new("kaykit-chair.glb", 1, 1, 0.61f, 0.5f),
        ["propShelf"] = new("kaykit-shelf_large.glb", 2, 1, 0.23f, 0.5f),
        ["propBed"] = new("kaykit-bed_decorated.glb", 3, 4, 0.85f, 0.5f),
        ["propKeg"] = new("kaykit-keg.glb", 2, 2, 1.03f, 0.5f),
        ["propCoinStack"] = new("kaykit-coin_stack_large.glb", 2, 2, 0.58f, 0.5f),
        ["propStool"] = new("kaykit-stool.glb", 1, 1, 0.25f, 0.5f),
        ["propCandles"] = new("kaykit-candle_triple.glb", 1, 1, 0.44f, 0.5f),
    };

    public static bool TryGet(string type, out BuildingPropDef def) => Defs.TryGetValue(type, out def);
}
