using System;
using System.Collections.Generic;
using System.Linq;

namespace WeaponCrafting;

// Scoop: takes Depth off along direction Phi, deepest at Y and fading out at Half. Saw: drops everything past Y on the Side given by Phi's sign.
public readonly record struct Op(char Kind, double Y, double Half, double Phi, double Depth, Skin Skin, bool Flat);

public struct Edge { public double Angle, Rim, X, Z; public bool Any; }

// One shaped piece. Y runs along its length, X is its width and Z its thickness.
// It is a row of convex slices, so strokes stay local and hollows are possible.
public sealed class Part
{
    public Blank Blank { get; }
    public Material Material { get; }
    public int Seed { get; }
    public double Length { get; private set; }     // of the blank, before any saw cut
    public Size Size { get; internal set; }         // locked when a pull or a saw cut ends, never by wear
    public string WeaponId;             // the weapon it last belonged to
    public double Crack;                // 0 sound, 1 broken
    public readonly List<Op> Ops = new();
    private readonly List<(List<Face>[] faces, double[] dull, Size size)> _past = new();
    public Solid[] Slices { get; private set; }
    public double[] Dull { get; private set; }      // per slice, 0 fresh, 1 blunt
    public double Step => Length / Slices.Length;
    public int Grain => (Seed & 1) == 0 ? 1 : -1;   // the direction that shaves cleanly

    // length 0 is the blank as it comes. Only wooden billets pull to another length.
    public Part(Blank blank, string material, int seed, double length = 0)
    {
        Blank = blank; Material = Catalog.Materials[material]; Seed = seed;
        Make(length);
    }

    private void Make(double length)
    {
        Reshaped();
        var r = new Random(Seed);
        (Length, int n) = Blank switch
        {
            Blank.Billet when length > 0 => (Math.Clamp(length, MinPull, MaxPull), Math.Max(8, (int)Math.Round(Math.Clamp(length, MinPull, MaxPull) / 0.62 * 24))),
            Blank.Billet => (0.62, 24),
            Blank.ClubBlock => (0.20, 14),
            Blank.Flake => (0.105 + 0.03 * r.NextDouble(), 16),
            _ => (0.115 + 0.015 * r.NextDouble(), 13),
        };
        Slices = new Solid[n];
        Dull = new double[n];
        Rough();
        Size = Forms.Of(Length);
    }

    public const double MinPull = 0.20, MaxPull = 2.0, PullStep = 0.05;
    public static double Snap(double length) => Math.Round(Math.Clamp(Math.Round(length / PullStep) * PullStep, MinPull, MaxPull), 3);

    // Pulls the ends in or out. Strokes already on it move along in proportion, so the thickness stays.
    public void Pull(double length)
    {
        if (Blank != Blank.Billet) return;
        var (lo, hi) = Ends; var was = Size; var ops = Ops.ToArray();
        double k = length / (hi - lo), whole = Length * k;
        if (whole > MaxPull) { whole = MaxPull; k = whole / Length; }       // a sawn-off end still counts as part of the blank
        else if (whole < MinPull) { whole = MinPull; k = whole / Length; }
        Make(Math.Round(whole, 4)); Ops.Clear(); _past.Clear();
        foreach (var o in ops) Do(o with { Y = Math.Round(o.Y * k, 5), Half = Math.Round(o.Half * k, 5) });
        (lo, hi) = Ends; Size = Forms.Of(hi - lo, was);
    }

    // Measurements that are asked for many times between strokes. Every stroke clears them.
    private (double depth, double y)? _waist;
    private (double lo, double hi)? _ends;
    private (double v, V3 a, V3 b)? _mass;
    private readonly Dictionary<double, double> _thin = new();
    private void Reshaped() { _waist = null; _ends = null; _mass = null; _thin.Clear(); }

    private double Y0(int i) => -Length / 2 + i * Step;
    public double Mid(int i) => Y0(i) + Step / 2;
    public int SliceAt(double y) => Math.Clamp((int)Math.Floor((y + Length / 2) / Step), 0, Slices.Length - 1);

    // The blank as found, before any stroke
    private void Rough()
    {
        var r = new Random(Seed);
        double wide = Blank switch { Blank.Billet => 0.023, Blank.ClubBlock => 0.05, Blank.Flake => 0.029, _ => 0.035 };
        double deep = Blank switch { Blank.Flake => 0.0065, Blank.Cobble => 0.030, _ => wide };
        for (int i = 0; i < Slices.Length; i++)
            Slices[i] = Solid.Box(new(-wide * 1.2, Y0(i), -deep * 1.2), new(wide * 1.2, Y0(i) + Step, deep * 1.2), Skin.Raw,
                i == 0 ? Skin.Raw : Skin.Inside, i == Slices.Length - 1 ? Skin.Raw : Skin.Inside);
        int sides = Blank switch { Blank.Billet => 4, Blank.ClubBlock => 8, _ => 10 };
        double[] off = Enumerable.Range(0, sides).Select(_ => r.NextDouble() * 2 - 1).ToArray();
        double bend = r.NextDouble() * 6.28;

        double Radius(int k, double phi, double y)
        {
            double t = 2 * y / Length;
            double e = 1 / Math.Sqrt(Math.Pow(Math.Cos(phi) / wide, 2) + Math.Pow(Math.Sin(phi) / deep, 2));
            return Blank switch
            {
                Blank.Billet => wide,
                Blank.ClubBlock => wide * (1 + 0.04 * off[k]),
                _ => e * (1 + 0.07 * off[k]) * Math.Pow(Math.Max(0, 1 - Math.Pow(Math.Abs(t) * 0.97, 2.4)), 0.5),
            };
        }
        if (Blank == Blank.Flake)
        {
            // A struck flake: leaf-shaped, thick down the middle, with rough edges that already cut a little
            double Half(int s, double y)
            {
                double t = 2 * y / Length;
                double w = wide * (0.62 + 0.38 * Math.Cos(t * 1.45 + 0.25 * off[0])) * (1 + 0.06 * Math.Sin(y * 160 + bend + s));
                return Math.Abs(t) > 0.8 ? w * (1 - 1.6 * (Math.Abs(t) - 0.8)) : w;
            }
            for (int i = 0; i < Slices.Length; i++)
                foreach (int s in new[] { 1, -1 })
                {
                    double a = Half(s, Y0(i)), b = Half(s, Y0(i) + Step);
                    Slices[i].Cut(new(s * Step, a - b, 0), a * Step + (a - b) * Y0(i), Skin.Raw);
                    foreach (int z in new[] { 1, -1 })
                    {
                        double tilt = 0.62 + 0.10 * off[(z + 1) / 2 + s + 1];                 // steep, so the raw edge is poor
                        double da = a * Math.Sin(tilt) + 0.0012 * Math.Cos(tilt), db = b * Math.Sin(tilt) + 0.0012 * Math.Cos(tilt);
                        Slices[i].Cut(new(s * Math.Sin(tilt), (da - db) / Step, z * Math.Cos(tilt)), da + (da - db) / Step * Y0(i), Skin.Raw);
                    }
                    Slices[i].Cut(new(0.05 * off[i % sides], 0, s), deep * (0.86 + 0.14 * Math.Cos(2.4 * Mid(i) / Length)), Skin.Raw);
                }
            return;
        }
        for (int i = 0; i < Slices.Length; i++)
            for (int k = 0; k < sides; k++)
            {
                double phi = k * Math.Tau / sides + (sides > 4 ? 0.12 * off[k] : 0), a = Radius(k, phi, Y0(i)), b = Radius(k, phi, Y0(i) + Step);
                Slices[i].Cut(new(Math.Cos(phi) * Step, a - b, Math.Sin(phi) * Step), a * Step + (a - b) * Y0(i), Skin.Raw);
            }
    }

    // How far the slice reaches along (cos phi, sin phi) at height y, or null where nothing is left there
    private double? Reach(int i, double y, double cx, double cz)
    {
        double best = double.MinValue;
        foreach (var f in Slices[i].Faces) foreach (var p in f.P) if (Math.Abs(p.Y - y) < 1e-6) best = Math.Max(best, p.X * cx + p.Z * cz);
        return best == double.MinValue ? null : best;
    }

    public double Reach(double y, double phi)
    {
        int i = SliceAt(y);
        if (Slices[i].Empty) return 0;
        double cx = Math.Cos(phi), cz = Math.Sin(phi), t = (y - Y0(i)) / Step;
        double? a = Reach(i, Y0(i), cx, cz), b = Reach(i, Y0(i) + Step, cx, cz);
        return a is null ? b ?? 0 : b is null ? a.Value : a.Value + (b.Value - a.Value) * t;
    }

    public double Width(double y, double phi = 0) => Reach(y, phi) + Reach(y, phi + Math.PI);
    public double Thinnest(double y)
    {
        if (_thin.TryGetValue(y, out double d)) return d;
        double best = double.MaxValue;
        for (int k = 0; k < 8; k++) best = Math.Min(best, Width(y, k * Math.PI / 8));
        return _thin[y] = best;
    }

    // Applies a stroke and remembers it. Returns the volume that came off.
    public double Do(Op op)
    {
        // Faces are never changed once made, so keeping the lists is enough to step back
        var faces = new List<Face>[Slices.Length];
        for (int i = 0; i < Slices.Length; i++) faces[i] = Slices[i].Faces;
        _past.Add((faces, (double[])Dull.Clone(), Size));
        if (_past.Count > 200) _past.RemoveAt(0);
        double before = Volume;
        Apply(op);
        Reshaped();
        Ops.Add(op);
        if (op.Kind == 's') { var (lo, hi) = Ends; Size = Forms.Of(hi - lo, Size); }
        return before - Volume;
    }

    private void Apply(Op op)
    {
        if (op.Kind == 's')
        {
            int side = op.Phi < 0 ? -1 : 1;
            for (int i = 0; i < Slices.Length; i++)
                if (!Slices[i].Empty) Slices[i].Cut(new(0, side, 0), side * op.Y, op.Skin);
        }
        else
        {
            double cx = Math.Cos(op.Phi), cz = Math.Sin(op.Phi);
            double Fade(double y)
            {
                double t = Math.Abs(y - op.Y) / op.Half;
                if (t >= 1) return 0;
                return op.Flat ? Math.Min(1, (1 - t) / 0.35) : 1 - t * t;
            }
            // A long blade rides on the high spots, so a shaving stroke works from a straight line laid along the piece
            bool laid = false; double layMr = 0, layK = 0, layMy = 0, layHigh = 0;
            double Lay(double y) => layMr + layK * (y - layMy) + layHigh;
            if (op.Flat)
            {
                var pts = _pts; pts.Clear();
                for (int i = 0; i <= Slices.Length; i++) if (Fade(Y0(i)) > 0.9 && (i < Slices.Length ? Reach(i, Y0(i), cx, cz) : Reach(i - 1, Y0(i), cx, cz)) is { } q) pts.Add((Y0(i), q));
                if (pts.Count > 1)
                {
                    double sy = 0, sr = 0;
                    foreach (var q in pts) { sy += q.y; sr += q.r; }
                    double my = sy / pts.Count, mr = sr / pts.Count, num = 0, den = 0;
                    foreach (var q in pts) { num += (q.y - my) * (q.r - mr); den += (q.y - my) * (q.y - my); }
                    double k = 0.3 * num / den;   // mostly level, so bumps go first
                    double high = double.MinValue;
                    foreach (var q in pts) high = Math.Max(high, q.r - mr - k * (q.y - my));
                    laid = true; layMr = mr; layK = k; layMy = my; layHigh = high;
                }
            }
            // Both ends of each slice are measured before anything is cut, so neighbours meet without a gap
            if (_plan == null || _plan.Length != Slices.Length) _plan = new (V3 n, double d)?[Slices.Length];
            var plan = _plan;
            Array.Clear(plan, 0, plan.Length);
            for (int i = 0; i < Slices.Length; i++)
            {
                double y0 = Y0(i), y1 = y0 + Step, fa = Fade(y0), fb = Fade(y1);
                if (Slices[i].Empty || fa + fb <= 0) continue;
                double? ra = Reach(i, y0, cx, cz), rb = Reach(i, y1, cx, cz);
                // Where the stroke fades out it follows the surface, but never dips under the line
                double At(double y, double fade, double r) => !laid ? r - op.Depth * fade : fade > 0.9 ? Lay(y) - op.Depth * fade : Math.Max(r - op.Depth * fade, Lay(y) - op.Depth);
                double a = At(y0, fa, ra ?? rb ?? 0), b = At(y1, fb, rb ?? ra ?? 0);
                double k = (a - b) / Step;
                plan[i] = (new(cx, k, cz), a + k * y0);
            }
            for (int i = 0; i < Slices.Length; i++) if (plan[i] is { } p) Slices[i].Cut(p.n, p.d, op.Skin);
        }
        Sever();
    }

    // Scratch buffers reused between strokes (Apply/Sever never re-enter)
    private (V3 n, double d)?[] _plan;
    private readonly List<(double y, double r)> _pts = new();
    private double[] _vol;

    // Anything no longer joined to the largest run is gone, and so are slivers
    private void Sever()
    {
        if (_vol == null || _vol.Length != Slices.Length) _vol = new double[Slices.Length];
        var vol = _vol;
        for (int i = 0; i < Slices.Length; i++) { double v = 0; V3 a = default, b = default; Slices[i].AddMass(ref v, ref a, ref b); vol[i] = v; }
        for (int i = 0; i < vol.Length; i++) if (vol[i] < 2e-9) { vol[i] = 0; Slices[i].Faces = new(); }
        // Stone worked too thin in the middle breaks there
        double most = double.MinValue;
        foreach (double v in vol) most = Math.Max(most, v);
        if (Material.Stone)
            for (int i = 1; i < vol.Length - 1; i++) if (vol[i] < most * 0.1 && vol[i - 1] > vol[i] && vol[i + 1] > vol[i]) { vol[i] = 0; Slices[i].Faces = new(); }
        int bestAt = 0, bestLen = 0; double best = -1;
        for (int i = 0; i < vol.Length;)
        {
            int j = i; double sum = 0;
            while (j < vol.Length && vol[j] > 0) sum += vol[j++];
            if (sum > best) { best = sum; bestAt = i; bestLen = j - i; }
            i = j + 1;
        }
        for (int i = 0; i < vol.Length; i++) if (i < bestAt || i >= bestAt + bestLen) Slices[i].Faces = new();
    }

    public bool Undo()
    {
        if (_past.Count == 0) return false;
        var (faces, dull, size) = _past[^1];
        _past.RemoveAt(_past.Count - 1);
        Ops.RemoveAt(Ops.Count - 1); Size = size;
        for (int i = 0; i < Slices.Length; i++) { Slices[i].Faces = faces[i]; Dull[i] = dull[i]; }
        Reshaped();
        return true;
    }

    public (int first, int last) Span
    {
        get
        {
            int a = -1, b = -1;
            for (int i = 0; i < Slices.Length; i++) if (!Slices[i].Empty) { if (a < 0) a = i; b = i; }
            return a < 0 ? (0, -1) : (a, b);
        }
    }

    public (double lo, double hi) Ends
    {
        get
        {
            if (_ends is { } known) return known;
            double lo = double.MaxValue, hi = double.MinValue;
            foreach (var s in Slices) if (!s.Empty) { lo = Math.Min(lo, s.Low); hi = Math.Max(hi, s.High); }
            _ends = lo > hi ? (0, 0) : (lo, hi);
            return _ends.Value;
        }
    }

    private (double v, V3 a, V3 b) Moments()
    {
        if (_mass is { } known) return known;
        double v = 0; V3 a = default, b = default;
        foreach (var s in Slices) s.AddMass(ref v, ref a, ref b);
        _mass = (v, a, b);
        return (v, a, b);
    }

    public double Volume => Moments().v;
    public double Mass => Volume * Material.Density;

    public void MassProps(out double kg, out V3 centre, out V3 second)
    {
        var (v, a, b) = Moments();
        kg = v * Material.Density; centre = v > 0 ? a * (1 / v) : default; second = b * Material.Density;
    }

    // The edge on one side of a slice: the angle between its two faces, and the height of any flat rim left between them
    public Edge EdgeAt(int i, int side)
    {
        var e = new Edge { Angle = 180 };
        if (i < 0 || i >= Slices.Length || Slices[i].Empty) return e;
        double y = Mid(i), x = double.MinValue;
        foreach (var f in Slices[i].Faces) foreach (var p in f.P) x = Math.Max(x, p.X * side);
        Face up = null, down = null; double bu = -1, bd = -1;
        foreach (var f in Slices[i].Faces)
        {
            if (f.Skin == Skin.Inside || f.N.X * side < 0.05 || Math.Abs(f.N.Y) > 0.95) continue;
            double zLo = double.MaxValue, zHi = double.MinValue, reach = double.MinValue;
            foreach (var p in f.P) { zLo = Math.Min(zLo, p.Z); zHi = Math.Max(zHi, p.Z); reach = Math.Max(reach, p.X * side); }
            if (Math.Abs(f.N.Z) < 0.2) { e.Rim = Math.Max(e.Rim, zHi - zLo); continue; }
            if (f.N.Z > 0 && reach > bu) { bu = reach; up = f; }
            if (f.N.Z < 0 && reach > bd) { bd = reach; down = f; }
        }
        e.X = x * side; e.Any = up != null && down != null;
        if (e.Any) e.Angle = 180 - Math.Acos(Math.Clamp(up.N.Dot(down.N), -1, 1)) * 180 / Math.PI;
        return e;
    }

    // 1 is as keen as this edge can be, 0 does not cut
    public double Keen(int i, int side)
    {
        var e = EdgeAt(i, side);
        if (!e.Any) return 0;
        return Math.Clamp((100 - e.Angle) / 50, 0, 1) * Math.Clamp(1.2 - e.Rim / 0.0025, 0, 1) * (1 - Dull[i]);
    }

    // The better side, averaged over the front 70% of the length (the rest goes into the handle)
    public double Sharpness
    {
        get
        {
            if (!Material.Stone || Blank == Blank.Cobble) return 0;
            var (a, b) = Span;
            int from = a + (int)Math.Ceiling((b - a + 1) * 0.3);
            if (b < from) return 0;
            return new[] { 1, -1 }.Max(s => Enumerable.Range(from, b - from + 1).Average(i => Keen(i, s)));
        }
    }

    public double EdgeAngle
    {
        get
        {
            var (a, b) = Span;
            var all = new[] { 1, -1 }.SelectMany(s => Enumerable.Range(a, Math.Max(0, b - a + 1)).Select(i => EdgeAt(i, s))).Where(e => e.Any).Select(e => e.Angle).ToArray();
            return all.Length == 0 ? 180 : all.Average();
        }
    }

    // The waist: how deep it is compared with the thickest place on each side of it, and where
    private (double depth, double y) Waist()
    {
        if (_waist is { } known) return known;
        var (lo, hi) = Ends; int n = Math.Max(4, (int)((hi - lo) / Step * 2));
        double At(int i) => lo + (hi - lo) * i / n;
        var w = new double[n + 1];
        for (int i = 1; i < n; i++) w[i] = Thinnest(At(i));
        // Prefix/suffix maxima instead of slicing w[..i] / w[(i+1)..] (two arrays per i)
        var pre = new double[n + 1]; var suf = new double[n + 2];
        for (int i = 0; i <= n; i++) pre[i] = i == 0 ? w[0] : Math.Max(pre[i - 1], w[i]);
        for (int i = n; i >= 0; i--) suf[i] = i == n ? w[n] : Math.Max(suf[i + 1], w[i]);
        double best = 0, y = (lo + hi) / 2;
        for (int i = 2; i < n - 1; i++)
        {
            double g = (Math.Min(pre[i - 1], suf[i + 1]) - w[i]) / 2;
            if (g > best + 1e-5) { best = g; if (g > 0.0004) y = At(i); }
        }
        _waist = (best, y);
        return (best, y);
    }

    public double Groove => Waist().depth;
    public double WaistY => Waist().y;

    public double RoughLoss => Math.Clamp(RoughShare - 0.15, 0, 1);

    public double RoughShare
    {
        get
        {
            double all = 0, rough = 0;
            foreach (var s in Slices) foreach (var f in s.Faces)
            {
                if (f.Skin == Skin.Inside) continue;
                V3 c = default; for (int i = 1; i < f.P.Count - 1; i++) c += (f.P[i] - f.P[0]).Cross(f.P[i + 1] - f.P[0]);
                double area = c.Length / 2; all += area; if (f.Skin == Skin.Rough) rough += area;
            }
            return all > 0 ? rough / all : 0;
        }
    }

    public bool Ray(V3 o, V3 dir, out V3 point, out int slice, out Face face)
    {
        double best = double.MaxValue; point = default; slice = -1; face = null;
        for (int i = 0; i < Slices.Length; i++)
            if (!Slices[i].Empty && Slices[i].Ray(o, dir, out double t, out var f) && t < best) { best = t; slice = i; face = f; }
        if (slice >= 0) point = o + dir * best;
        return slice >= 0;
    }

    // Seams are drawn only where one slice stands proud of its neighbour
    public IEnumerable<(Face face, int slice)> Visible()
    {
        for (int i = 0; i < Slices.Length; i++)
            foreach (var f in Slices[i].Faces)
            {
                if (f.Skin == Skin.Inside)
                {
                    int j = i + (f.N.Y > 0 ? 1 : -1);
                    if (j >= 0 && j < Slices.Length && !Slices[j].Empty && !Slices[j].Faces.TrueForAll(g => g.Skin == Skin.Inside && Math.Abs(g.N.Y) > 0.9))
                    {
                        bool covered = true;
                        foreach (var p in f.P)
                            foreach (var g in Slices[j].Faces)
                                if (Math.Abs(g.N.Y) < 0.999 && g.N.Dot(p - g.P[0]) > 0.00012) { covered = false; break; }
                        if (covered) continue;
                    }
                }
                yield return (f, i);
            }
    }

    public int Triangles => Visible().Sum(v => v.face.P.Count - 2);
}
