using System;

namespace ParkourWeapons;

// One particular weapon. Familiarity belongs to it by its Id, not to every weapon like it.
public sealed class WeaponItem
{
    public string Id { get; init; }         // the kind alone for a character's own ("knife"), or with a mark for any other ("knife#3f2a")
    public string Name { get; init; }
    public Weapon Slot { get; init; }       // how it is held and used
    public bool Taken { get; internal set; }    // from an enemy
    public int Count { get; internal set; } = 1;    // knives: how many of it are in hand
    public int Rounds { get; internal set; }        // pistols

    private static string KindOf(Weapon slot) => slot switch { Weapon.Pistol => WeaponFamiliarity.Pistol, Weapon.Hammer => WeaponFamiliarity.Hammer, _ => WeaponFamiliarity.Knife };

    // What a character starts with
    public static WeaponItem Own(Weapon slot) => new() { Id = KindOf(slot), Name = slot.ToString(), Slot = slot };

    // One like no other, for an enemy to hold or to find lying about
    public static WeaponItem New(Weapon slot, string name = null) => new() { Id = $"{KindOf(slot)}#{Guid.NewGuid().ToString("N")[..8]}", Name = name ?? slot.ToString(), Slot = slot };
}
