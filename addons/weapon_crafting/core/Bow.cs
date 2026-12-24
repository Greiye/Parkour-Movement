using System;
using System.Collections.Generic;
using System.Text.Json.Nodes;

namespace WeaponCrafting;

// Speed, Hold and Quick are multipliers. Life is how many shots a string lasts. Dry is what rain leaves of its speed.
public sealed record BowString(string Id, string Name, double Speed, int Life, double Dry, int Colour);
public sealed record BowGrip(string Id, string Name, double Sway, double Hold, double Quick, double Mass, int Colour);

// Break chances are for a body, wood and stone
public sealed record ArrowKind(string Id, string Name, double Mass, double Damage, bool Sticks, double Stagger, double InBody, double InWood, double OnStone, int Colour);

public enum Stance { Standing, Crouched, Hanging }

// Quick and Full are damage, Speed is m/s at full draw, Hold is seconds at full draw before a fresh archer tires, Sway is degrees
public sealed record BowStats(double Mass, double Quick, double QuickTime, double Full, double DrawTime, double Speed, double Range, int Strength, double Hold, double Sway);

// A bow. The limbs are a preset part that stretches, the string and the grip are slots.
public sealed class Bow
{
    public static readonly Dictionary<string, BowString> Strings = new()
    {
        ["cord"] = new("cord", "Plant cord", 1.00, 120, 0.95, 0xb79a5b),
        ["sinew"] = new("sinew", "Sinew", 1.08, 260, 0.75, 0xe2d6bd),
    };
    public static readonly Dictionary<string, BowGrip> Grips = new()
    {
        ["bare"] = new("bare", "Bare wood", 1.0, 1.0, 1.0, 0, 0),
        ["leather"] = new("leather", "Leather wrap", 0.7, 1.25, 1.1, 0.04, 0x6e3f22),
    };
    public static readonly Dictionary<string, ArrowKind> Arrows = new()
    {
        ["broadhead"] = new("broadhead", "Broadhead", 0.030, 1.0, true, 0, 0.20, 0.30, 0.50, 0x3f444c),
        ["blunt"] = new("blunt", "Blunt", 0.038, 0.6, false, 1, 0.10, 0.15, 0.25, 0xc08a5a),
    };

    public const double MinPull = 0.90, MaxPull = 2.00, GripLength = 0.14;
    public string Id;
    public string Material { get; }
    public double Length { get; private set; }
    public Size Size { get; private set; }              // Short, Stick for the middle one, Staff for the longbow
    public string StringId { get; private set; } = "cord";
    public string GripId { get; private set; } = "bare";
    public int Shots;                                   // on this string
    public bool Broken => Shots >= String.Life;

    public BowString String => Strings[StringId];
    public BowGrip Grip => Grips[GripId];
    public Material Wood => Catalog.Materials[Material];
    public double Limb => (Length - GripLength) / 2;
    public string Kind => Size switch { Size.Short => "short bow", Size.Staff => "longbow", _ => "bow" };
    public string Name => Wood.Name + " " + Kind;

    public Bow(string id, string material, double length = 1.40) { Id = id; Material = Catalog.Materials[material].Id; Settle(length, null); }

    public static double Snap(double length) => Math.Round(Math.Clamp(Math.Round(length / Part.PullStep) * Part.PullStep, MinPull, MaxPull), 3);
    public void Pull(double length) => Settle(Snap(length), Size);

    private void Settle(double length, Size? was)
    {
        Length = Math.Clamp(length, MinPull, MaxPull);
        double up1 = was is null or Size.Short ? 1.20 : 1.10, up2 = was is Size.Staff ? 1.55 : 1.65;
        Size = Length >= up2 - 1e-6 ? Size.Staff : Length >= up1 - 1e-6 ? Size.Stick : Size.Short;
    }

    // A fresh string starts its wear again
    public void Fit(string slot, string id)
    {
        if (slot == "string" && Strings.ContainsKey(id)) { if (id != StringId || Broken) Shots = 0; StringId = id; }
        else if (slot == "grip" && Grips.ContainsKey(id)) GripId = id;
        else throw new ArgumentException($"No {slot} called {id}");
    }

    // Only a short bow has room for a full draw when crouched or hanging
    public bool CanDraw(Stance s) => s == Stance.Standing || Size == Size.Short;

    // Straight lines through the three made lengths: 1.05, 1.425 and 1.80 m
    private double Along(double a, double b, double c)
    {
        double t = (Length - 1.05) / 0.375;
        return t < 1 ? a + (b - a) * t : b + (c - b) * (t - 1);
    }

    public BowStats Measure(bool wet = false)
    {
        double stiff = Material == "hickory" ? 1.06 : 1, pull = String.Speed * stiff * (wet ? String.Dry : 1);
        double speed = Along(44, 52, 59) * pull, full = Along(20, 26, 32) * pull;
        // Range on level ground from shoulder height, at 45 degrees, with no wind
        double v = speed * 0.7071, range = v * (v + Math.Sqrt(v * v + 2 * 9.8 * 1.5)) / 9.8;
        double wood = Wood.Density * (2 * Limb * 0.021 * 0.016 + GripLength * 0.034 * 0.028);
        int need = (int)Math.Round(Along(8, 11, 15) * stiff);
        return new(wood + Grip.Mass + 0.01, 8, 0.4 * Grip.Quick, full, Along(0.7, 0.9, 1.2), speed, range, need, Along(6, 4.5, 3) * Grip.Hold, 0.8 * Grip.Sway);
    }

    // Share of the full draw's speed and damage. A quick shot is drawn 0.35 of the way.
    public (double speed, double damage) Loose(double draw, ArrowKind arrow, bool wet = false)
    {
        var s = Measure(wet); double t = Math.Clamp(draw, 0, 1), k = Math.Clamp((t - 0.35) / 0.65, 0, 1);
        double heavy = Math.Sqrt(0.030 / arrow.Mass);
        return (s.Speed * (0.5 + 0.5 * t) * heavy, (s.Quick + (s.Full - s.Quick) * k) * arrow.Damage);
    }

    public string Write()
    {
        var s = Measure();
        return new JsonObject
        {
            ["format"] = "weapon", ["version"] = WeaponFile.Version, ["id"] = Id, ["name"] = Name, ["kind"] = "Bow", ["type"] = Kind, ["family"] = "Bows", ["hands"] = 2,
            ["material"] = Material, ["length"] = Length, ["size"] = Size.ToString(), ["string"] = StringId, ["grip"] = GripId, ["shots"] = Shots,
            ["stats"] = new JsonObject
            {
                ["massKg"] = Math.Round(s.Mass, 4), ["quickDamage"] = s.Quick, ["fullDamage"] = Math.Round(s.Full, 1), ["quickS"] = Math.Round(s.QuickTime, 3), ["drawS"] = Math.Round(s.DrawTime, 3),
                ["speedMs"] = Math.Round(s.Speed, 1), ["strength"] = s.Strength, ["holdS"] = Math.Round(s.Hold, 2), ["swayDeg"] = Math.Round(s.Sway, 2),
            },
        }.ToJsonString();
    }

    public static Bow Read(string json)
    {
        var n = JsonNode.Parse(json);
        if ((string)n["format"] != "weapon" || (string)n["kind"] != "Bow" || (int)n["version"] > WeaponFile.Version) throw new FormatException("Not a bow file this version can read");
        if (!Catalog.Materials.ContainsKey((string)n["material"])) throw new FormatException("Unknown material");
        var b = new Bow((string)n["id"], (string)n["material"], (double)n["length"]);
        b.Fit("string", (string)n["string"]); b.Fit("grip", (string)n["grip"]);
        b.Size = Enum.Parse<Size>((string)n["size"]); b.Shots = (int)n["shots"];
        return b;
    }
}
