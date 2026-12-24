using System;
using Godot;

namespace ParkourWeapons;

// A blade or hammer with its own shape and numbers, such as a crafted one. Whoever makes it keeps these up to date as it wears.
public sealed class MadeWeapon
{
    public Mesh Mesh { get; set; }              // in the hand: the grip at the origin, -Z along it, the striking side down
    public float Swing { get; set; }            // damage
    public float Stab { get; set; }
    public float Throw { get; set; }
    public float Reach { get; set; }            // from the shoulder, metres
    public float Pace { get; set; } = 1f;       // times the usual length of a swing
    public Action<GodotObject> Struck { get; init; }    // each blow that lands, and on what
}

// One particular weapon. Familiarity belongs to it by its Id, not to every weapon like it.
public sealed class WeaponItem
{
    public string Id { get; init; }         // the kind alone for a character's own ("knife"), or with a mark for any other ("knife#3f2a")
    public string Name { get; init; }
    public Weapon Slot { get; init; }       // how it is held and used
    public bool Taken { get; internal set; }    // from an enemy
    public int Count { get; internal set; } = 1;    // knives: how many of it are in hand
    public int Rounds { get; internal set; }        // pistols
    public MadeWeapon Made { get; init; }           // null for a usual one

    private static string KindOf(Weapon slot) => slot switch { Weapon.Pistol => WeaponFamiliarity.Pistol, Weapon.Hammer => WeaponFamiliarity.Hammer, Weapon.Sword => WeaponFamiliarity.Sword, _ => WeaponFamiliarity.Knife };

    // What a character starts with
    public static WeaponItem Own(Weapon slot) => new() { Id = KindOf(slot), Name = slot.ToString(), Slot = slot };

    // One like no other, for an enemy to hold or to find lying about
    public static WeaponItem New(Weapon slot, string name = null) => new() { Id = $"{KindOf(slot)}#{Guid.NewGuid().ToString("N")[..8]}", Name = name ?? slot.ToString(), Slot = slot };
}
