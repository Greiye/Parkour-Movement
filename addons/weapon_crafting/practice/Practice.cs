using System;
using System.Collections.Generic;
using ParkourWeapons;

namespace WeaponCrafting;

// What the bench tells the game about a weapon in the hands. A game can plug in its own.
public interface IPractice
{
    // Call when a weapon is made, and again after every change to it. parts holds what sits in each slot.
    void Fit(string id, string kind, string family, double kg, IReadOnlyDictionary<string, string> parts);
    void Earn(string id, bool hit);
    double Level(string id);
}

// Uses Parkour-Movement's rules, in its WeaponFamiliarity.cs. Give it the character's own, or it starts with none.
public sealed class Practice(WeaponFamiliarity rules = null) : IPractice
{
    public readonly WeaponFamiliarity Rules = rules ?? new();
    public static readonly HashSet<string> Heavy = ["great club", "long hammer", "headed staff", "pole hammer"];     // learned faster by the strong
    public const float XpPerUse = 12;
    private readonly Dictionary<string, (string Key, string Family)> _known = new();
    private readonly Dictionary<string, (string Key, float Xp, float Kg, Dictionary<string, string> Parts, float Given)> _before = new();

    public string KeyOf(string id) => _known.GetValueOrDefault(id).Key;

    public void Fit(string id, string kind, string family, double kg, IReadOnlyDictionary<string, string> parts)
    {
        string key = kind + "#" + id; var was = _known.GetValueOrDefault(id);
        WeaponFamiliarity.Families[kind] = Enum.Parse<WeaponFamily>(family); if (Heavy.Contains(kind)) WeaponFamiliarity.Heavy.Add(kind);
        if (was.Key != null && was.Key != key && _before.GetValueOrDefault(id) is { Key: not null } b && b.Key == key && Rules.Xp.GetValueOrDefault(was.Key) == b.Given)
        {
            // Changed back before it was used, so nothing was lost
            Rules.Xp[key] = b.Xp; Rules.UsedToWeight[key] = b.Kg; foreach (var (slot, part) in b.Parts) Rules.UsedToParts[(key, slot)] = part;
            Rules.Xp.Remove(was.Key); _before.Remove(id);
        }
        else if (was.Key != null && was.Key != key)
        {
            var had = new Dictionary<string, string>(); foreach (string slot in parts.Keys) if (Rules.UsedToParts.TryGetValue((was.Key, slot), out string p)) had[slot] = p;
            float xp = Rules.Xp.GetValueOrDefault(was.Key), kgWas = Rules.UsedToWeight[was.Key];
            // It is another kind of weapon now. In the same family all of it carries over, in another one half does.
            Rules.Xp[key] = was.Family == family ? Rules.Xp.GetValueOrDefault(was.Key) : WeaponFamiliarity.XpFor(Rules.Learned(was.Key) * WeaponFamiliarity.CarryOver);
            if (was.Family == family)
            {
                Rules.UsedToWeight[key] = Rules.UsedToWeight[was.Key];
                foreach (string slot in parts.Keys) if (Rules.UsedToParts.TryGetValue((was.Key, slot), out string old)) Rules.UsedToParts[(key, slot)] = old;
            }
            else
            {
                Rules.UsedToWeight[key] = (float)kg;
                foreach (var (slot, part) in parts) Rules.UsedToParts[(key, slot)] = part;
            }
            Rules.Xp.Remove(was.Key); _before[id] = (was.Key, xp, kgWas, had, Rules.Xp[key]);
        }
        _known[id] = (key, family);
        Rules.SetWeight(key, (float)kg);
        foreach (var (slot, part) in parts) Rules.SetPart(key, slot, part);
        if (was.Key == null) Rules.Drawn(key);
    }

    public void Earn(string id, bool hit) => Rules.Earn(KeyOf(id), XpPerUse, hit);
    public double Level(string id) => Rules.Level(KeyOf(id));
}
