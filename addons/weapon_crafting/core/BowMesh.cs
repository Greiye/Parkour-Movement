using System;
using System.Collections.Generic;

namespace WeaponCrafting;

// The bow and its arrows. +Y up the bow, the arrow leaves towards -Z, and the origin is where the hand holds it.
// Every length has the same number of triangles.
public static class BowMesh
{
    private const int Rings = 6;
    private const double Rest = 0.35, Draw = 0.66;      // how far the limbs bend when strung, and how far back a full draw comes

    private static (double y, double z) At(Bow b, double bend, double s)
    {
        double a = bend * s;
        return (Bow.GripLength / 2 + b.Limb * s * (a < 1e-6 ? 1 : Math.Sin(a) / a), b.Limb * s * (a < 1e-6 ? 0 : (1 - Math.Cos(a)) / a));
    }

    // Where the string is held. It keeps its length, so the tips and the hand move together.
    private static double Nock(Bow b, double bend)
    {
        double half = At(b, Rest, 1).y; var (y, z) = At(b, bend, 1);
        return z + Math.Sqrt(Math.Max(0, half * half - y * y));
    }

    private static double Bend(Bow b, double draw)
    {
        double want = Nock(b, Rest) + (Draw - Nock(b, Rest)) * Math.Clamp(draw, 0, 1), lo = Rest, hi = 1.5;
        for (int i = 0; i < 24; i++) { double m = (lo + hi) / 2; if (Nock(b, m) < want) lo = m; else hi = m; }
        return lo;
    }

    public static double NockAt(Bow b, double draw) => Nock(b, Bend(b, draw));

    public static List<Tri> Build(Bow b, double draw = 0)
    {
        var t = new List<Tri>(200); double bend = Bend(b, draw), nock = Nock(b, bend);
        int raw = b.Wood.Raw, cut = b.Wood.Cut;
        foreach (int s in new[] { 1, -1 })
        {
            var rings = new V3[Rings][];
            for (int i = 0; i < Rings; i++)
            {
                double k = i / (Rings - 1.0), a = bend * k, w = 0.017 - 0.010 * k * k, d = 0.012 - 0.006 * k; var (y, z) = At(b, bend, k);
                double dy = -Math.Sin(a) * d, dz = Math.Cos(a) * d;
                rings[i] = new V3[] { new(w, s * (y + dy), z + dz), new(-w, s * (y + dy), z + dz), new(-w, s * (y - dy), z - dz), new(w, s * (y - dy), z - dz) };
            }
            for (int i = 0; i + 1 < Rings; i++) Tube(t, rings[i], rings[i + 1], s, k => k == 0 ? cut : k == 2 ? raw : GameMesh.Shade(cut, 0.86));
            Quad(t, rings[^1], s > 0, GameMesh.Shade(cut, 1.05));
            var tip = At(b, bend, 0.985); var hold = new V3(0, 0, nock); var end = new V3(0, s * tip.y, tip.z);
            Rod(t, end, hold, 0.0018, b.String.Colour);
        }
        // Grip
        bool bare = b.GripId == "bare"; double gw = bare ? 0.0165 : 0.0195, gd = bare ? 0.0155 : 0.0185, h = Bow.GripLength / 2;
        int bands = 3;
        for (int i = 0; i < bands; i++)
        {
            double y0 = -h + 2 * h * i / bands, y1 = -h + 2 * h * (i + 1) / bands, thin = 0.0012 * (bare ? 0 : 1);
            V3[] R(double y, double o) => new V3[] { new(gw - o, y, gd - o), new(-gw + o, y, gd - o), new(-gw + o, y, -gd + o), new(gw - o, y, -gd + o) };
            Tube(t, R(y0, thin * (i % 2)), R(y1, thin * (i % 2)), 1, k => GameMesh.Shade(bare ? raw : b.Grip.Colour, (i % 2 == 0 ? 1.12 : 0.9) * (k % 2 == 0 ? 1 : 0.88)));
        }
        V3[] End(double y) => new V3[] { new(gw, y, gd), new(-gw, y, gd), new(-gw, y, -gd), new(gw, y, -gd) };
        Quad(t, End(h), true, GameMesh.Shade(cut, 0.9)); Quad(t, End(-h), false, GameMesh.Shade(cut, 0.9));
        return t;
    }

    public const double ArrowLength = 0.74;

    // The nock is at the origin and the point is at -Z
    public static List<Tri> Arrow(ArrowKind a)
    {
        var t = new List<Tri>(48); double tip = -ArrowLength; V3 c = new(0, 0, tip);
        Rod(t, default, new(0, 0, tip + 0.05), 0.0045, 0xd8bb88);
        if (a.Sticks)
        {
            V3 l = new(-0.014, 0, tip + 0.045), r = new(0.014, 0, tip + 0.045), up = new(0, 0.005, tip + 0.042), dn = new(0, -0.005, tip + 0.042), back = new(0, 0, tip + 0.058);
            int d = GameMesh.Shade(a.Colour, 1.5);
            Out(t, c, up, r, a.Colour); Out(t, c, l, up, d); Out(t, c, r, dn, d); Out(t, c, dn, l, a.Colour);
            Out(t, back, r, up, d); Out(t, back, up, l, a.Colour); Out(t, back, dn, r, a.Colour); Out(t, back, l, dn, d);
        }
        else { Rod(t, new(0, 0, tip + 0.055), new(0, 0, tip), 0.013, a.Colour, 6, true); }
        for (int k = 0; k < 3; k++)
        {
            double g = Math.PI / 2 + k * Math.Tau / 3, x = Math.Cos(g), y = Math.Sin(g); int f = k == 0 ? 0xc65a3a : 0xe9e2d0;
            V3 p = new(x * 0.004, y * 0.004, -0.02), q = new(x * 0.004, y * 0.004, -0.12), m = new(x * 0.02, y * 0.02, -0.025);
            t.Add(new(p, q, m, f)); t.Add(new(p, m, q, f));
        }
        return t;
    }

    // Winds a triangle so that it faces away from the arrow's own middle
    private static void Out(List<Tri> t, V3 a, V3 b, V3 c, int rgb)
    {
        V3 m = (a + b + c) * (1 / 3.0), n = (b - a).Cross(c - a), inside = new(0, 0, -ArrowLength + 0.044);
        t.Add(n.Dot(m - inside) >= 0 ? new(a, b, c, rgb) : new(a, c, b, rgb));
    }

    private static void Tube(List<Tri> t, V3[] a, V3[] b, int s, Func<int, int> colour)
    {
        for (int k = 0; k < a.Length; k++)
        {
            int j = (k + 1) % a.Length, c = colour(k);
            V3 mid = default; foreach (var v in a) mid += v; foreach (var v in b) mid += v; mid *= 1.0 / (a.Length * 2);
            V3 n = (a[j] - a[k]).Cross(b[j] - a[k]);
            if (n.Dot((a[k] + a[j] + b[k] + b[j]) * 0.25 - mid) >= 0) { t.Add(new(a[k], a[j], b[j], c)); t.Add(new(a[k], b[j], b[k], c)); }
            else { t.Add(new(a[k], b[j], a[j], c)); t.Add(new(a[k], b[k], b[j], c)); }
        }
    }

    private static void Quad(List<Tri> t, V3[] r, bool up, int c)
    {
        V3 n = (r[1] - r[0]).Cross(r[2] - r[0]);
        if (n.Y >= 0 == up) { t.Add(new(r[0], r[1], r[2], c)); t.Add(new(r[0], r[2], r[3], c)); } else { t.Add(new(r[0], r[2], r[1], c)); t.Add(new(r[0], r[3], r[2], c)); }
    }

    private static void Rod(List<Tri> t, V3 a, V3 b, double r, int rgb, int sides = 3, bool caps = false)
    {
        V3 w = (b - a).Unit, u = (Math.Abs(w.Y) < 0.9 ? new V3(0, 1, 0) : new V3(1, 0, 0)).Cross(w).Unit, v = w.Cross(u);
        var p = new V3[sides]; var q = new V3[sides];
        for (int k = 0; k < sides; k++) { double g = k * Math.Tau / sides; V3 o = u * (Math.Cos(g) * r) + v * (Math.Sin(g) * r); p[k] = a + o; q[k] = b + o; }
        Tube(t, p, q, 1, k => GameMesh.Shade(rgb, k % 2 == 0 ? 1 : 0.84));
        if (!caps) return;
        for (int k = 1; k + 1 < sides; k++) { t.Add(new(p[0], p[k + 1], p[k], rgb)); t.Add(new(q[0], q[k], q[k + 1], GameMesh.Shade(rgb, 1.15))); }
    }
}
