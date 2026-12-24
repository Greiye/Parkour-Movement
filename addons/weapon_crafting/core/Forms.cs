using System;

namespace WeaponCrafting;

public enum Size { Short, Stick, Long, Staff }

// What a weapon counts as. Damage and time are against the character's own move.
public sealed record Move(string Name, double Damage, double Time);
public sealed record Form(string Name, string Family, int Hands, Move[] Moves);

// The length of the handle picks the class of weapon. What is on its end picks the rest.
public static class Forms
{
    // Longer than Up steps up a class. It only steps back below Down, so it can't flicker at the edge.
    private static readonly (double Up, double Down)[] Edges = { (0.30, 0.27), (0.75, 0.70), (1.40, 1.30) };

    public static Size Of(double length, Size? was = null)
    {
        int at = 0;
        for (int i = 0; i < Edges.Length; i++)
            if (length >= (was is { } w && (int)w > i ? Edges[i].Down : Edges[i].Up) - 1e-6) at = i + 1;
        return (Size)at;
    }

    private static readonly Move Swing = new("swing", 1, 1), Overhead = new("overhead", 1.15, 1.2), Both = new("two-handed swing", 1.25, 1.3),
        Spin = new("spin", 0.9, 0.8), Thrust = new("thrust", 1, 0.7), Sweep = new("sweep", 1.1, 1.2), Slash = new("slash", 1, 1), Stab = new("stab", 1.1, 0.9);

    public static Form Get(WeaponKind kind, Size size) => (kind, size) switch
    {
        (WeaponKind.Plain, Size.Short) => new("short stick", "Bludgeons", 1, new[] { Swing }),
        (WeaponKind.Plain, Size.Stick) => new("club stick", "Bludgeons", 1, new[] { Swing, Overhead }),
        (WeaponKind.Plain, Size.Long) => new("long club", "Bludgeons", 2, new[] { Swing, Both }),
        (WeaponKind.Plain, _) => new("staff", "Staffs", 2, new[] { Spin, Thrust, Sweep }),
        (WeaponKind.Knife, Size.Staff) => new("spear", "Staffs", 2, new[] { Thrust, Sweep }),
        (WeaponKind.Knife, Size.Long) => new("short spear", "Blades", 2, new[] { Thrust, Slash }),
        (WeaponKind.Knife, _) => new("knife", "Blades", 1, new[] { Slash, Stab }),
        (WeaponKind.Club, Size.Staff) => new("headed staff", "Staffs", 2, new[] { Sweep, Both }),
        (WeaponKind.Club, Size.Long) => new("great club", "Bludgeons", 2, new[] { Both, Overhead }),
        (WeaponKind.Club, _) => new("club", "Bludgeons", 1, new[] { Overhead, Swing }),
        (_, Size.Staff) => new("pole hammer", "Staffs", 2, new[] { Both, Thrust }),
        (_, Size.Long) => new("long hammer", "Bludgeons", 2, new[] { Both, Overhead }),
        _ => new("hammer", "Bludgeons", 1, new[] { Overhead, Swing }),
    };
}
