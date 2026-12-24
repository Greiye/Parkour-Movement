using System;
using System.Linq;

namespace WeaponCrafting;

// Scripted hands: the same tool calls a player makes, used by the tests and the clips
public static class Recipes
{
    // Shaves a square billet down to a round of the given radius
    public static void Round(Part p, double radius, double from, double to, double keen = 0.8, int sides = 8, Action each = null)
    {
        bool whole = to - from < 0.08;
        for (int pass = 0; pass < 14; pass++)
        {
            bool any = false;
            for (int k = 0; k < sides; k++)
            {
                double phi = (k + 0.5 * (pass % 2 == 0 ? 1 : 0)) * Math.Tau / sides;
                for (double c = whole ? (from + to) / 2 : from + 0.065; c < to + 0.06; c += 0.13)
                {
                    double mid = whole ? c : Math.Max(Math.Min(c, to - 0.065), from + 0.065), h = whole ? (to - from) / 2 : 0.085, y = mid - h, b = mid + h;
                    double over = Enumerable.Range(-3, 7).Max(i => p.Reach(mid + (h + 0.01) * 0.66 * i / 3, phi)) - radius;
                    if (over < 0.0006) continue;
                    double press = Math.Clamp((over - 0.0004) / 0.0032 / (0.4 + 0.6 * keen), 0, 1);
                    if (p.Grain > 0) Tools.Shave(p, y, b, phi, press, keen, out _); else Tools.Shave(p, b, y, phi, press, keen, out _);
                    any = true; each?.Invoke();
                }
            }
            if (!any) break;
        }
    }

    // Works both faces of both edges, moving along the blade
    public static void Edge(Part p, Random rng, int passes = 1, bool antler = true, Action each = null)
    {
        for (int n = 0; n < passes; n++)
            foreach (int side in new[] { 1, -1 })
                foreach (int face in new[] { 1, -1 })
                {
                    var (lo, hi) = p.Ends;
                    for (double y = lo + 0.008; y < hi - 0.004; y += 0.010)
                    {
                        double bite = 0.0022, need = Tools.Foresee(p, y, side, face, bite, 24, 0.2).Need;
                        Tools.Knap(p, y, side, face, bite, 24, need * 1.05, antler, rng); each?.Invoke();
                    }
                }
    }

    // Takes the outline in to the leaf shape, both faces in turn, then sharpens it
    public static void Leaf(Part p, Random rng)
    {
        for (int pass = 0; pass < 14; pass++)
        {
            bool any = false;
            foreach (int side in new[] { 1, -1 })
            {
                var (lo, hi) = p.Ends;
                for (double y = lo + 0.006; y < hi - 0.0015; y += 0.0075)
                {
                    double over = p.Reach(y, side > 0 ? 0 : Math.PI) - WeaponBench.Target(p, y).x;
                    if (over < 0.0012) continue;
                    double bite = Math.Min(0.0045, over * 0.8 + 0.001); int face = pass % 2 == 0 ? 1 : -1;
                    Tools.Knap(p, y, side, face, bite, 42, Tools.Foresee(p, y, side, face, bite, 42, 0.2).Need * 1.05, true, rng); any = true;
                }
            }
            if (!any) break;
        }
        Edge(p, rng, 2);
    }

    public static void Waist(Part p, double y, double depth, Action each = null)
    {
        double[] start = new double[12];
        for (int k = 0; k < 12; k++) start[k] = p.Reach(y, k * Math.Tau / 12);
        for (int pass = 0; pass < 12; pass++)
            for (int k = 0; k < 12; k++)
                if (start[k] - p.Reach(y, k * Math.Tau / 12) < depth) { Tools.Peck(p, y, k * Math.Tau / 12); each?.Invoke(); }
    }

    public static Part Handle(string wood, int seed, double length, double radius)
    {
        var p = new Part(Blank.Billet, wood, seed);
        var (lo, hi) = p.Ends;
        if (hi - lo - length > 0.005) Tools.Saw(p, lo + length);
        (lo, hi) = p.Ends;
        Round(p, radius, lo, hi);
        return p;
    }

    public static Part Blade(int seed) { var p = new Part(Blank.Flake, "flint", seed); Leaf(p, new Random(seed)); return p; }

    public static Part ClubHead(string wood, int seed)
    {
        var p = new Part(Blank.ClubBlock, wood, seed);
        Round(p, 0.026, p.Ends.lo + 0.024, p.Ends.lo + 0.070, sides: 10);
        Round(p, 0.036, p.Ends.lo, p.Ends.lo + 0.022, sides: 10);
        return p;
    }

    public static Part HammerHead(int seed) { var p = new Part(Blank.Cobble, "granite", seed); Waist(p, 0, 0.0045); return p; }
}
