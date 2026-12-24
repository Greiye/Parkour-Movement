using System;
using System.Collections.Generic;
using System.Linq;

namespace WeaponCrafting;

public readonly record struct Tri(V3 A, V3 B, V3 C, int Rgb);

// The finished weapon as one small mesh: the full-detail parts are resampled into a few rings each.
public static class GameMesh
{
    private sealed record Ring(double Y, V3[] P);

    public static List<Tri> Build(Weapon w)
    {
        var t = new List<Tri>(300);
        Handle(w, t);
        if (w.HasHead) { Loft(t, Fewer(HeadRings(w.Head), w.Kind == WeaponKind.Knife ? 9 : w.Kind == WeaponKind.Club ? 7 : 5), (r, k) => Colour(w.Head, r, k), w.Place); Binding(w, t); }
        return t;
    }

    // A part on its own, as it lies on the ground after it comes off
    public static List<Tri> Build(Part p)
    {
        var t = new List<Tri>();
        Loft(t, Fewer(HeadRings(p), 9), (r, k) => Colour(p, r, k), v => v);
        return t;
    }

    public static int Shade(int rgb, double k)
    {
        int F(int s) => (int)Math.Clamp(((rgb >> s) & 255) * k, 0, 255) << s;
        return F(16) | F(8) | F(0);
    }

    public static int Colour(Part p, Skin s) => s switch
    {
        Skin.Raw => p.Material.Raw,
        Skin.Rough => p.Material.Stone ? Shade(p.Material.Raw, 0.72) : Shade(p.Material.Cut, 0.72),
        _ => p.Material.Cut,
    };

    // The colour of the face you would touch from that side
    private static int Colour(Part p, V3 a, V3 b)
    {
        V3 m = (a + b) * 0.5; int i = p.SliceAt(m.Y); if (p.Slices[i].Empty) return p.Material.Cut;
        Face near = null; double best = double.MaxValue;
        foreach (var f in p.Slices[i].Faces) { if (f.Skin == Skin.Inside) continue; double d = Math.Abs(f.N.Dot(m - f.P[0])); if (d < best) { best = d; near = f; } }
        int c = near == null ? p.Material.Cut : Colour(p, near.Skin);
        return Shade(c, 1 + 0.10 * Math.Sin(m.X * 900 + m.Y * 70 + m.Z * 500));
    }

    private static List<double> Heights(Part p) { var (a, b) = p.Span; var (lo, hi) = p.Ends; return Enumerable.Range(a, b - a + 2).Select(i => Math.Clamp(-p.Length / 2 + i * p.Step, lo, hi)).Distinct().ToList(); }

    private static List<Ring> HeadRings(Part p) => Heights(p).Select(y => new Ring(y, p.Blank == Blank.Flake ? BladeRing(p, y) : RoundRing(p, y, 8))).ToList();

    private static V3 Middle(Part p, double y)
    {
        double x = (p.Reach(y, 0) - p.Reach(y, Math.PI)) / 2, z = (p.Reach(y, Math.PI / 2) - p.Reach(y, -Math.PI / 2)) / 2;
        return new(x, y, z);
    }

    // Where a ray from the middle leaves the part
    private static double Out(Part p, double y, V3 o, double phi)
    {
        var dir = new V3(Math.Cos(phi), 0, Math.Sin(phi)); double best = double.MaxValue;
        foreach (double e in new[] { -1e-5, 1e-5 })
        {
            var s = p.Slices[p.SliceAt(y + e)]; if (s.Empty) continue;
            double far = double.MaxValue;
            foreach (var f in s.Faces) { double k = f.N.Dot(dir); if (k > 1e-6 && Math.Abs(f.N.Y) < 0.95) far = Math.Min(far, f.N.Dot(f.P[0] - o) / k); }
            best = Math.Min(best, Math.Max(0.0003, far));
        }
        return best == double.MaxValue ? 0.0003 : best;
    }

    private static V3[] RoundRing(Part p, double y, int n)
    {
        var o = Middle(p, y);
        return Enumerable.Range(0, n).Select(k => { double a = k * Math.Tau / n, r = Out(p, y, o, a); return o + new V3(Math.Cos(a) * r, 0, Math.Sin(a) * r); }).ToArray();
    }

    // Two edge points and a pair of crests on each face
    private static V3[] BladeRing(Part p, double y)
    {
        double a = p.Reach(y, 0), b = -p.Reach(y, Math.PI), m = (a + b) / 2, h = (a - b) / 2;
        V3 Up(double x, int s) => new(x, y, s * Out(p, y, new(x, y, 0), s * Math.PI / 2));
        V3 Rim(double x) { V3 u = Up(x * 0.96 + m * 0.04, 1), d = Up(x * 0.96 + m * 0.04, -1); return new(x, y, (u.Z + d.Z) / 2); }
        return new[] { Rim(a), Up(m + h * 0.4, 1), Up(m - h * 0.4, 1), Rim(b), Up(m - h * 0.4, -1), Up(m + h * 0.4, -1) };
    }

    // Drops the ring that is missed least until few enough are left
    private static List<Ring> Fewer(List<Ring> r, int keep)
    {
        r = r.ToList();
        while (r.Count > 2)
        {
            double least = double.MaxValue; int at = -1;
            for (int i = 1; i < r.Count - 1; i++)
            {
                double t = (r[i].Y - r[i - 1].Y) / (r[i + 1].Y - r[i - 1].Y), e = 0;
                for (int k = 0; k < r[i].P.Length; k++) e = Math.Max(e, (r[i - 1].P[k] * (1 - t) + r[i + 1].P[k] * t - r[i].P[k]).Length);
                if (e < least) { least = e; at = i; }
            }
            if (r.Count <= keep && least > 0.0006) break;
            r.RemoveAt(at);
        }
        return r;
    }

    private static void Loft(List<Tri> t, List<Ring> r, Func<V3, V3, int> colour, Func<V3, bool, V3> place) => Loft(t, r, colour, v => place(v, true));

    private static void Loft(List<Tri> t, List<Ring> r, Func<V3, V3, int> colour, Func<V3, V3> place, bool bottom = true, int endColour = -1)
    {
        if (r.Count < 2) return;
        int n = r[0].P.Length;
        for (int i = 0; i + 1 < r.Count; i++)
            for (int k = 0; k < n; k++)
            {
                V3 a = r[i].P[k], b = r[i].P[(k + 1) % n], c = r[i + 1].P[(k + 1) % n], d = r[i + 1].P[k];
                int rgb = colour((a + b) * 0.5, (c + d) * 0.5);
                Put(t, place(a), place(c), place(b), rgb); Put(t, place(a), place(d), place(c), rgb);
            }
        foreach (int e in bottom ? new[] { 0, r.Count - 1 } : new[] { r.Count - 1 })
            for (int k = 1; k + 1 < n; k++)
            {
                V3 a = place(r[e].P[0]), b = place(r[e].P[k]), c = place(r[e].P[k + 1]);
                int rgb = endColour >= 0 ? endColour : Shade(colour(r[e].P[0], r[e].P[k]), 1.12);
                if (e == 0) Put(t, a, b, c, rgb); else Put(t, a, c, b, rgb);
            }
    }

    private static void Put(List<Tri> t, V3 a, V3 b, V3 c, int rgb) { if ((b - a).Cross(c - a).Length > 1e-11) t.Add(new(a, b, c, rgb)); }

    // ---- Handle ----
    // Half the thickness of what sits in the split at that height
    private static double Gap(Weapon w) => !w.HasHead ? 0.0015 : w.Kind == WeaponKind.Hammer ? w.Head.Width(w.Head.WaistY) * 0.42 : w.Head.Width(w.Head.Ends.lo + w.Overlap * 0.6, Math.PI / 2) * 0.42;

    private static double SplitFrom(Weapon w) => w.Kind is WeaponKind.Club or WeaponKind.Plain ? double.MaxValue : w.Handle.Ends.hi - (w.Kind == WeaponKind.Hammer ? 0.105 : w.Overlap + 0.008);

    private static double Open(Weapon w, double y)
    {
        double from = SplitFrom(w), top = w.Handle.Ends.hi, k = Math.Clamp((y - from) / ((w.Kind == WeaponKind.Hammer ? 0.032 : 0.012)), 0, 1);
        double shut = w.Kind == WeaponKind.Hammer ? 1 - 0.35 * Math.Clamp((y - (top - 0.022)) / 0.022, 0, 1) : 1;
        return Gap(w) * k * shut;
    }

    private static void Handle(Weapon w, List<Tri> t)
    {
        var p = w.Handle; int c(V3 a, V3 b) => Colour(p, a, b);
        double from = SplitFrom(w), snapAt = w.Snapped ? w.Weakest.y : double.MaxValue, top = p.Ends.hi;
        var ys = Heights(p);
        var low = ys.Where(y => y < Math.Min(from, top) - 0.002).Append(Math.Min(from, top)).Select(y => new Ring(y, RoundRing(p, y, 8))).ToList();
        var few = Fewer(low, 5);
        if (!w.Snapped) Loft(t, few, c, v => v);
        else
        {
            // Two jagged halves, the upper one hanging
            var a = Fewer(low.Where(r => r.Y < snapAt).ToList(), 4); var b = Fewer(low.Where(r => r.Y >= snapAt).ToList(), 3);
            V3 Jag(V3 v, double s, double y) => Math.Abs(v.Y - y) < 1e-9 ? v + new V3(0, s * (0.006 + 0.012 * Math.Abs(Math.Sin(v.X * 400 + v.Z * 260))), 0) : v;
            if (a.Count > 1) Loft(t, a, c, v => Jag(v, 1, a[^1].Y));
            int first = t.Count;
            if (b.Count > 1) Loft(t, b, c, v => Jag(v, -1, b[0].Y));
        }
        if (from > top) return;
        foreach (int s in new[] { 1, -1 })
        {
            var hs = w.Kind == WeaponKind.Hammer ? new[] { from, from + 0.032, top - 0.022, top } : new[] { from, from + 0.012, top };
            var rings = hs.Select(y =>
            {
                var o = Middle(p, y);
                double open = Open(w, y), thin = w.Kind == WeaponKind.Hammer && y > from + 0.001 ? 0.62 : 1;
                return new Ring(y, Enumerable.Range(0, 5).Select(k =>
                {
                    double a = (s > 0 ? 0 : Math.PI) + (k - 2) * Math.PI / 4, r = Out(p, y, o, a);
                    return new V3(o.X + s * open + Math.Cos(a) * r * thin, y, o.Z + Math.Sin(a) * r);
                }).ToArray());
            }).ToList();
            int bare = Shade(p.Material.Cut, 1.05);
            Loft(t, rings, (a, b) => { var back = new V3(a.X - s * Open(w, a.Y), a.Y, a.Z); var up = new V3(b.X - s * Open(w, b.Y), b.Y, b.Z); return Colour(p, back, up); }, v => v, false, bare);
        }
    }

    // ---- Binding ----
    private static void Binding(Weapon w, List<Tri> t)
    {
        double top = w.Handle.Ends.hi, loose = 1 + 0.35 * Math.Max(0, 0.7 - w.Tension), th = w.Wrap.Thick;
        int col = w.Wrap.Colour;
        void Band(double y0, double y1, int bands, Func<double, V3[]> around)
        {
            for (int b = 0; b < bands; b++)
            {
                double a = y0 + (y1 - y0) * b / bands, z = y0 + (y1 - y0) * (b + 1) / bands, m = (a + z) / 2;
                V3[] lo = around(a), mid = around(m), hi = around(z); int n = lo.Length;
                V3 Fat(V3 v, V3 o, double k) { var d = new V3(v.X - o.X, 0, v.Z - o.Z); double l = d.Length; return l < 1e-9 ? v : v + d * (k * loose / l); }
                V3 Mid(V3[] r) { V3 s = default; foreach (var v in r) s += v; return s * (1.0 / r.Length); }
                V3 ol = Mid(lo), om = Mid(mid), oh = Mid(hi);
                for (int k = 0; k < n; k++)
                {
                    int j = (k + 1) % n;
                    // Each turn climbs a little, so it reads as wound
                    double up = 0.0012 * Math.Sin(k * Math.Tau / n), uj = 0.0012 * Math.Sin(j * Math.Tau / n);
                    V3 a0 = Fat(lo[k], ol, 0.0003) + new V3(0, up, 0), a1 = Fat(lo[j], ol, 0.0003) + new V3(0, uj, 0), m0 = Fat(mid[k], om, th) + new V3(0, up, 0), m1 = Fat(mid[j], om, th) + new V3(0, uj, 0), c0 = Fat(hi[k], oh, 0.0003) + new V3(0, up, 0), c1 = Fat(hi[j], oh, 0.0003) + new V3(0, uj, 0);
                    int under = Shade(col, 0.72), over = Shade(col, 1.08);
                    Put(t, a0, m1, a1, under); Put(t, a0, m0, m1, under); Put(t, m0, c1, m1, over); Put(t, m0, c0, c1, over);
                }
            }
        }
        // Six points around everything that is bound at height y
        V3[] Around(double y, bool blade)
        {
            var p = w.Handle; double yy = Math.Min(y, top), open = w.Kind == WeaponKind.Club ? 0 : Open(w, yy);
            var o = Middle(p, yy);
            double hx = Out(p, yy, o, 0) + open, hz = Out(p, yy, o, Math.PI / 2);
            if (blade) { double by = Math.Clamp(y - w.Seat, w.Head.Ends.lo, w.Head.Ends.hi); double wz = Math.Max(w.Head.Reach(by, 0), w.Head.Reach(by, Math.PI)); hz = Math.Max(hz, wz); }
            return Enumerable.Range(0, 6).Select(k => { double a = k * Math.Tau / 6; double x = Math.Cos(a) * hx * (k % 3 == 0 ? 1 : 1.35), z = Math.Sin(a) * hz * 1.1; return new V3(o.X + x, y, o.Z + z); }).ToArray();
        }
        switch (w.Kind)
        {
            case WeaponKind.Knife: Band(top - w.Overlap - 0.004, top - 0.001, 3, y => Around(y, true)); break;
            case WeaponKind.Club:
                double neck = w.Head.WaistY;
                Band(neck - 0.018 + w.Seat, neck + 0.018 + w.Seat, 3, y => Enumerable.Range(0, 6).Select(k => { var o = Middle(w.Head, y - w.Seat); double a = k * Math.Tau / 6, r = Out(w.Head, y - w.Seat, o, a) * 1.06; return w.Place(o + new V3(Math.Cos(a) * r, 0, Math.Sin(a) * r)); }).ToArray());
                break;
            default:
                double stone = w.Head.Width(w.Head.WaistY, Math.PI / 2) / 2;
                Band(w.Seat - stone - 0.020, w.Seat - stone - 0.001, 2, y => Around(y, false));
                // Two straps crossing over the waist on each side
                foreach (int s in new[] { 1, -1 }) foreach (int d in new[] { 1, -1 })
                {
                    double x = s * (Open(w, w.Seat) + Out(w.Handle, w.Seat, Middle(w.Handle, w.Seat), 0) * 0.62 + 0.0012), h = stone * 0.95, z = 0.021, wd = 0.0065;
                    V3 a = new(x * 0.93, w.Seat - h, -d * z), b = new(x * 0.93, w.Seat + h, d * z), m = new(x + s * 0.0015, w.Seat, 0), side = new(0, 0, wd);
                    void Strip(V3 p, V3 q) { V3 p0 = p - side, p1 = p + side, q0 = q - side, q1 = q + side; int c = Shade(col, d > 0 ? 1.05 : 0.85); if (s > 0) { Put(t, p0, q1, p1, c); Put(t, p0, q0, q1, c); } else { Put(t, p0, p1, q1, c); Put(t, p0, q1, q0, c); } }
                    Strip(a, m); Strip(m, b);
                }
                break;
        }
    }
}
