using System.Collections.Generic;

namespace WeaponCrafting;

// Density kg/m3. Bend is the load at which it breaks, Pa. Colour is 0xRRGGBB for raw and freshly cut faces.
public sealed record Material(string Id, string Name, bool Stone, double Density, double Bend, int Raw, int Cut);

// Grip is how hard it holds. Loosens is how fast hits undo it. Stretch is what each retightening uses up. Snap is the pull that breaks it.
public sealed record Wrap(string Id, string Name, double Grip, double Loosens, double Stretch, double Snap, double Thick, int Colour);

public enum Blank { Billet, ClubBlock, Flake, Cobble }

// Plain data. Add your own rows.
public static class Catalog
{
    public static readonly Dictionary<string, Material> Materials = new()
    {
        ["ash"] = new("ash", "Ash", false, 600, 103e6, 0x8a7355, 0xe0c493),
        ["hickory"] = new("hickory", "Hickory", false, 720, 139e6, 0x6f5238, 0xc08a5a),
        ["flint"] = new("flint", "Flint", true, 2600, 60e6, 0xb9b3a2, 0x3f444c),
        ["granite"] = new("granite", "Granite", true, 2700, 20e6, 0x86827c, 0xaaa49a),
    };

    public static readonly Dictionary<string, Wrap> Wraps = new()
    {
        ["cord"] = new("cord", "Plant cord", 0.85, 1.5, 0.14, 0.88, 0.0022, 0xb79a5b),
        ["leather"] = new("leather", "Leather strap", 1.0, 1.0, 0.08, 0.96, 0.0028, 0x6e3f22),
    };
}
