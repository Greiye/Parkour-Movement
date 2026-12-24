using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace WeaponCrafting;

// .weapon.json: each part is its blank, its seed and the strokes made on it, so replaying them gives the same shape.
// "stats" is there for other games to read, and is worked out again on load.
public static class WeaponFile
{
    public const int Version = 2;       // 1 had no lengths, and every weapon had a head

    public static JsonObject Write(Part p) => new()
    {
        ["blank"] = p.Blank.ToString(), ["material"] = p.Material.Id, ["seed"] = p.Seed, ["length"] = p.Length, ["size"] = p.Size.ToString(), ["crack"] = Math.Round(p.Crack, 4), ["weapon"] = p.WeaponId,
        ["ops"] = new JsonArray(p.Ops.Select(o => (JsonNode)new JsonArray(o.Kind.ToString(), o.Y, o.Half, o.Phi, o.Depth, (int)o.Skin, o.Flat ? 1 : 0)).ToArray()),
        ["dull"] = new JsonArray(p.Dull.Select(d => (JsonNode)Math.Round(d, 3)).ToArray()),
    };

    public static Part ReadPart(JsonNode n)
    {
        string material = (string)n["material"]; var blank = Enum.Parse<Blank>((string)n["blank"]);
        if (!Catalog.Materials.ContainsKey(material)) throw new FormatException("Unknown material " + material);
        var p = new Part(blank, material, (int)n["seed"], blank == Blank.Billet ? (double?)n["length"] ?? 0 : 0) { Crack = (double)n["crack"], WeaponId = (string)n["weapon"] };
        var ops = n["ops"].AsArray();
        if (ops.Count > 5000) throw new FormatException("Too many strokes");
        foreach (var o in ops) p.Do(new(((string)o[0])[0], (double)o[1], (double)o[2], (double)o[3], (double)o[4], (Skin)(int)o[5], (int)o[6] == 1));
        if ((string)n["size"] is { } size) p.Size = Enum.Parse<Size>(size);
        var dull = n["dull"].AsArray();
        for (int i = 0; i < Math.Min(dull.Count, p.Dull.Length); i++) p.Dull[i] = Math.Clamp((double)dull[i], 0, 1);
        return p;
    }

    public static string Write(Weapon w)
    {
        var s = w.Measure();
        return new JsonObject
        {
            ["format"] = "weapon", ["version"] = Version, ["id"] = w.Id, ["name"] = w.Name, ["kind"] = w.Kind.ToString(), ["type"] = w.Form.Name, ["family"] = w.Form.Family, ["hands"] = w.Form.Hands,
            ["wrap"] = w.Wrap?.Id, ["tension"] = Math.Round(w.Tension, 4), ["slack"] = Math.Round(w.Slack, 4), ["hits"] = w.Hits, ["changes"] = w.Changes,
            ["snapped"] = w.Snapped, ["headOff"] = w.HeadOff, ["handle"] = Write(w.Handle), ["head"] = w.Head == null ? null : Write(w.Head),
            ["stats"] = new JsonObject
            {
                ["massKg"] = Math.Round(s.Mass, 4), ["balanceM"] = Math.Round(s.Balance, 4), ["lengthM"] = Math.Round(s.Length, 4), ["speedMs"] = Math.Round(s.Speed, 2),
                ["energyJ"] = Math.Round(s.Energy, 1), ["edgeDeg"] = Math.Round(s.EdgeAngle, 1), ["sharpness"] = Math.Round(s.Sharpness, 3),
                ["cut"] = Math.Round(s.Cut, 1), ["blunt"] = Math.Round(s.Blunt, 1), ["breakLoadN"] = Math.Round(s.BreakLoad),
                ["swingS"] = Math.Round(s.Time, 3), ["reachM"] = Math.Round(s.Reach, 3), ["strength"] = s.Strength, ["damage"] = Math.Round(s.Damage, 3),
            },
        }.ToJsonString(new JsonSerializerOptions { WriteIndented = false });
    }

    public static Weapon Read(string json)
    {
        var n = JsonNode.Parse(json);
        if ((string)n["format"] != "weapon" || (int)n["version"] > Version || (string)n["kind"] == "Bow") throw new FormatException("Not a weapon file this version can read");
        return Weapon.Restore(ReadPart(n["handle"]), n["head"] == null ? null : ReadPart(n["head"]), (string)n["id"], (string)n["name"], (string)n["wrap"], (double)n["tension"], (double)n["slack"],
            (int)n["hits"], (int)n["changes"], (bool)n["snapped"], (bool)n["headOff"]);
    }
}
