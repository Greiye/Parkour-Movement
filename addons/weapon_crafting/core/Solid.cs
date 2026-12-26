using System;
using System.Collections.Generic;

namespace WeaponCrafting;

// Metres. No engine types in core/, so it can be tested and ported on its own.
public readonly record struct V3(double X, double Y, double Z)
{
    public static V3 operator +(V3 a, V3 b) => new(a.X + b.X, a.Y + b.Y, a.Z + b.Z);
    public static V3 operator -(V3 a, V3 b) => new(a.X - b.X, a.Y - b.Y, a.Z - b.Z);
    public static V3 operator *(V3 a, double k) => new(a.X * k, a.Y * k, a.Z * k);
    public static V3 operator -(V3 a) => new(-a.X, -a.Y, -a.Z);
    public double Dot(V3 b) => X * b.X + Y * b.Y + Z * b.Z;
    public V3 Cross(V3 b) => new(Y * b.Z - Z * b.Y, Z * b.X - X * b.Z, X * b.Y - Y * b.X);
    public double Length => Math.Sqrt(Dot(this));
    public V3 Unit { get { double l = Length; return l < 1e-15 ? this : this * (1 / l); } }
}

// What a facet looks like. Inside = the seam between two slices of one part.
public enum Skin : byte { Raw, Cut, Rough, Inside }

public sealed class Face
{
    public List<V3> P = new();
    public V3 N;
    public Skin Skin;
}

// A convex solid. Every tool stroke is one Cut.
public sealed class Solid
{
    public const double Eps = 1e-7;
    public List<Face> Faces = new();
    public bool Empty => Faces.Count == 0;

    public static Solid Box(V3 lo, V3 hi, Skin sides, Skin low, Skin high)
    {
        V3 A(int i) => new((i & 1) == 0 ? lo.X : hi.X, (i & 2) == 0 ? lo.Y : hi.Y, (i & 4) == 0 ? lo.Z : hi.Z);
        Face F(V3 n, Skin s, params int[] c)
        {
            var f = new Face { N = n, Skin = s };
            foreach (int i in c) f.P.Add(A(i));
            return f;
        }
        return new Solid
        {
            Faces =
            {
                F(new(1, 0, 0), sides, 1, 3, 7, 5), F(new(-1, 0, 0), sides, 0, 4, 6, 2),
                F(new(0, 1, 0), high, 2, 6, 7, 3), F(new(0, -1, 0), low, 0, 1, 5, 4),
                F(new(0, 0, 1), sides, 4, 5, 7, 6), F(new(0, 0, -1), sides, 0, 2, 3, 1),
            }
        };
    }

    // Keeps the side where n·p <= d. True when material came off.
    public bool Cut(V3 n, double d, Skin skin)
    {
        double len = n.Length;
        n *= 1 / len; d /= len;
        double lo = double.MaxValue, hi = double.MinValue;
        foreach (var f in Faces) foreach (var p in f.P) { double h = n.Dot(p) - d; lo = Math.Min(lo, h); hi = Math.Max(hi, h); }
        if (hi <= Eps * 10) return false;
        if (lo >= -Eps * 10) { Faces = new(); return true; }

        var kept = new List<Face>(Faces.Count + 1);
        var rim = new List<V3>();
        foreach (var f in Faces)
        {
            // A face the plane misses entirely is kept as the same object: faces are
            // never changed once made (undo snapshots hold them), so sharing is safe
            // and skips a Face + List + backing array per untouched face per stroke.
            bool touched = false;
            for (int i = 0; i < f.P.Count; i++)
            {
                double da = n.Dot(f.P[i]) - d;
                if (da > Eps) { touched = true; break; }
                if (Math.Abs(da) <= Eps) rim.Add(f.P[i]);
            }
            if (!touched)
            {
                if (f.P.Count > 2) kept.Add(f);
                continue;
            }
            // Rim points from the scan above belong to the clipped path too, but the
            // scan stopped at the first cut point, so rebuild this face's rim share:
            // drop what the scan added for this face and let the clip loop re-add it.
            // (Scan added only points before the first da > Eps, in order.)
            int scanAdded = 0;
            for (int i = 0; i < f.P.Count; i++)
            {
                double da = n.Dot(f.P[i]) - d;
                if (da > Eps) break;
                if (Math.Abs(da) <= Eps) scanAdded++;
            }
            if (scanAdded > 0) rim.RemoveRange(rim.Count - scanAdded, scanAdded);
            var g = new Face { N = f.N, Skin = f.Skin, P = new List<V3>(f.P.Count + 1) };
            for (int i = 0; i < f.P.Count; i++)
            {
                V3 a = f.P[i], b = f.P[(i + 1) % f.P.Count];
                double da = n.Dot(a) - d, db = n.Dot(b) - d;
                if (da <= Eps) g.P.Add(a);
                if (Math.Abs(da) <= Eps) rim.Add(a);
                else if ((da < 0) != (db < 0) && Math.Abs(db) > Eps) { V3 p = a + (b - a) * (da / (da - db)); g.P.Add(p); rim.Add(p); }
            }
            Tidy(g.P);
            if (g.P.Count > 2) kept.Add(g);
        }
        V3 c = default;
        foreach (var p in rim) c += p;
        if (rim.Count > 2)
        {
            c *= 1.0 / rim.Count;
            V3 u = (Math.Abs(n.Y) < 0.9 ? new V3(0, 1, 0) : new V3(1, 0, 0)).Cross(n).Unit, v = n.Cross(u);
            rim.Sort((a, b) => Math.Atan2((a - c).Dot(v), (a - c).Dot(u)).CompareTo(Math.Atan2((b - c).Dot(v), (b - c).Dot(u))));
            Tidy(rim);
            if (rim.Count > 2) kept.Add(new Face { N = n, Skin = skin, P = rim });
        }
        Faces = kept;
        return true;
    }

    private static void Tidy(List<V3> p)
    {
        for (int i = p.Count - 1; i >= 0 && p.Count > 1; i--)
            if ((p[i] - p[(i + 1) % p.Count]).Length < 1e-7) p.RemoveAt(i);
    }

    // Volume, volume-weighted centre, and the second moments of x, y and z about the origin
    public void AddMass(ref double vol, ref V3 first, ref V3 second) { Know(); vol += _vol; first += _first; second += _second; }
    public double Low { get { Know(); return _low; } }
    public double High { get { Know(); return _high; } }

    // A cut makes a new list of faces, so the sums hold until the list is another one
    private List<Face> _known; private double _vol, _low, _high; private V3 _first, _second;
    private void Know()
    {
        if (ReferenceEquals(_known, Faces)) return;
        _known = Faces; double vol = 0; V3 first = default, second = default; _low = double.MaxValue; _high = double.MinValue;
        foreach (var f in Faces) foreach (var p in f.P) { _low = Math.Min(_low, p.Y); _high = Math.Max(_high, p.Y); }
        foreach (var f in Faces)
            for (int i = 1; i < f.P.Count - 1; i++)
            {
                V3 a = f.P[0], b = f.P[i], c = f.P[i + 1];
                double v = a.Dot(b.Cross(c)) / 6;
                vol += v;
                first += (a + b + c) * (v / 4);
                static double Q(double a, double b, double c) => a * a + b * b + c * c + a * b + b * c + a * c;
                second += new V3(Q(a.X, b.X, c.X), Q(a.Y, b.Y, c.Y), Q(a.Z, b.Z, c.Z)) * (v / 10);
            }
        _vol = vol; _first = first; _second = second;
    }

    public bool Ray(V3 o, V3 dir, out double t, out Face hit)
    {
        double near = 0, far = double.MaxValue;
        hit = null; t = 0;
        foreach (var f in Faces)
        {
            double h = f.N.Dot(f.P[0] - o), s = f.N.Dot(dir);
            if (Math.Abs(s) < 1e-12) { if (h < 0) return false; continue; }
            double k = h / s;
            if (s < 0) { if (k > near) { near = k; hit = f; } } else far = Math.Min(far, k);
        }
        t = near;
        return hit != null && near <= far;
    }
}
