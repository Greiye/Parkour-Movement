using System;
using System.Linq;

namespace WeaponCrafting;

public enum Strike { Feather, Step, Plunge, Snap, Crush }

public readonly record struct Forecast(Strike Strike, double Need, double EdgeAngle);

// The rules for each hand tool. Each turns what the player did into one Op.
public static class Tools
{
    // ---- Flint ----
    // side: which edge (+1 or -1). face: which face is up. bite: how far in from the edge the blow lands, m. angle: degrees from flat. force: 0 to 1.
    public static Forecast Foresee(Part p, double y, int side, int face, double bite, double angle, double force)
    {
        int i = p.SliceAt(y);
        double thick = p.Width(y, Math.PI / 2) * 1000, mm = bite * 1000;
        double need = 0.08 + mm * 0.05 + thick * 0.012;
        double r = force / need, wide = p.Width(y);
        Strike s = angle > 62 ? Strike.Crush
            : r < 0.65 ? Strike.Step
            : r <= 1.5 ? Strike.Feather
            : r > 2.1 && wide < 0.058 ? Strike.Snap : Strike.Plunge;
        return new(s, need, p.EdgeAt(i, side).Angle);
    }

    public static Strike Knap(Part p, double y, int side, int face, double bite, double angle, double force, bool antler, Random rng)
    {
        double slip = antler ? 0.25 : 1;
        y += (rng.NextDouble() - 0.5) * 0.006 * slip;
        bite = Math.Clamp(bite + (rng.NextDouble() - 0.5) * 0.0012 * slip, 0.0004, 0.010);
        angle += (rng.NextDouble() - 0.5) * 7 * slip;
        if (antler) force = Math.Min(force, 0.5);
        var what = Foresee(p, y, side, face, bite, angle, force).Strike;
        double half = (antler ? 0.009 : 0.014) + bite * 0.6;
        var skin = Skin.Cut;
        switch (what)
        {
            case Strike.Step: bite *= 0.35; angle += 30; half *= 0.7; skin = Skin.Rough; break;
            case Strike.Crush: bite *= 0.5; angle = 80; half *= 0.6; skin = Skin.Rough; break;
            case Strike.Plunge: bite *= 1.7; angle -= 6; half *= 1.4; break;
            case Strike.Snap:
                var (lo, hi) = p.Ends;
                p.Do(new('s', y, 0, y > (lo + hi) / 2 ? 1 : -1, 0, Skin.Rough, false));
                return what;
        }
        double a = Math.Clamp(angle, 12, 85) * Math.PI / 180;
        // The blow's plane passes through the edge, set in by the bite
        double phi = Math.Atan2(face * Math.Cos(a), side * Math.Sin(a));
        double edge = p.Reach(y, side > 0 ? 0 : Math.PI), mid = EdgeHeight(p, y, side) * face;
        double depth = p.Reach(y, phi) - ((edge - bite) * Math.Sin(a) + mid * Math.Cos(a));
        if (depth <= 0.00005) return what;
        p.Do(new('c', y, half, phi, Math.Round(depth, 7), skin, false));
        for (int i = 0; i < p.Slices.Length; i++)
        {
            double t = Math.Abs(p.Mid(i) - y) / half;
            if (t >= 1) continue;
            p.Dull[i] = what is Strike.Feather or Strike.Plunge ? p.Dull[i] * t * t : Math.Min(1, p.Dull[i] + 0.25);
        }
        if (what == Strike.Feather) p.Crack = Math.Max(0, p.Crack - 0.03);
        return what;
    }

    private static double EdgeHeight(Part p, double y, int side)
    {
        double x = double.MinValue, z = 0; int n = 0;
        foreach (var f in p.Slices[p.SliceAt(y)].Faces) foreach (var v in f.P)
        {
            if (v.X * side > x + 1e-5) { x = v.X * side; z = v.Z; n = 1; }
            else if (v.X * side > x - 1e-5) { z += v.Z; n++; }
        }
        return n > 0 ? z / n : 0;
    }

    // ---- Wood ----
    // from, to: where along the piece the stroke started and ended. pressure: 0 to 1. keen: how sharp the cutting tool is.
    // Returns the shaving's volume. torn is true when the stroke ran against the grain.
    public static double Shave(Part p, double from, double to, double phi, double pressure, double keen, out bool torn)
    {
        torn = Math.Sign(to - from) != p.Grain;
        double depth = 0.0004 + 0.0032 * pressure * (0.4 + 0.6 * Math.Clamp(keen, 0, 1)), half = Math.Abs(to - from) / 2;
        if (half < 0.008) return 0;
        if (torn) { depth *= 1.9; half *= 0.7; }
        return p.Do(new('c', Math.Round((from + to) / 2, 5), Math.Round(half + 0.01, 5), Math.Round(phi, 4), Math.Round(depth, 6), torn ? Skin.Rough : Skin.Cut, true));
    }

    // Keeps the grip end, unless the cut only trims it
    public static double Saw(Part p, double y)
    {
        var (lo, hi) = p.Ends;
        if (y < lo + 0.004 || y > hi - 0.004) return 0;
        return p.Do(new('s', Math.Round(y, 5), 0, y > lo + (hi - lo) * 0.1 ? 1 : -1, 0, Skin.Cut, false));
    }

    // ---- Stone ----
    // One tap of a hammerstone wears a shallow dish
    public static double Peck(Part p, double y, double phi) => p.Do(new('c', Math.Round(y, 5), 0.013, Math.Round(phi, 4), 0.0011, Skin.Rough, false));
}
