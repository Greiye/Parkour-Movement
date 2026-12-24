using System;
using System.Collections.Generic;
using System.Linq;

namespace WeaponCrafting;

public enum WeaponKind { Knife, Club, Hammer, Plain }     // what is on the end of the handle
public enum Hit { Fine, Loose, HeadOff, Snapped, Useless }

public sealed record Stats(double Mass, double Balance, double Length, double Speed, double Energy, double EdgeAngle, double Sharpness, double Cut, double Blunt, double BreakLoad,
    double Time, double Reach, int Strength, double Damage);    // seconds for a quarter turn, metres from the shoulder, the strength it asks for out of 20, and what a move's damage is multiplied by

// A handle, usually a head, and what ties them. The frame is the handle's own: +Y up the handle, and it strikes towards -Z.
public sealed class Weapon
{
    public string Id, Name;
    public Part Handle, Head;
    public Wrap Wrap;
    public double Tension, Slack;       // how tight it is, and how much stretch retightening has used up
    public int Hits, Changes;           // Changes counts swapped parts, for familiarity
    public bool Snapped, HeadOff;
    public WeaponKind Kind { get; }
    public Form Form => Forms.Get(Kind, Handle.Size);
    public bool HasHead => Head != null && !HeadOff;

    public const double GripHeight = 0.08, KnifeGrip = 0.055, Arm = 0.60, ArmInertia = 0.35;
    public double GripY => Handle.Ends.lo + (Kind == WeaponKind.Knife ? KnifeGrip : GripHeight);
    public double MaxTension => 1 - Slack;

    private Weapon(Part handle, Part head) { Handle = handle; Head = head; Kind = KindOf(head); }

    public static WeaponKind KindOf(Part head) => head?.Blank switch { null => WeaponKind.Plain, Blank.Flake => WeaponKind.Knife, Blank.ClubBlock => WeaponKind.Club, _ => WeaponKind.Hammer };

    // What stops these two going together, or null. Advice is what will make it work badly.
    public static string Refuses(Part handle, Part head)
    {
        if (handle?.Blank != Blank.Billet) return "Pick a handle first.";
        if (head == null || head.Blank == Blank.Billet) return "Pick a blade, club head or stone.";
        if (handle.Crack >= 1) return "That handle is broken.";
        var (lo, hi) = handle.Ends; double top = handle.Width(hi - 0.02);
        if (hi - lo < 0.08) return "The handle is too short to hold.";
        if (KindOf(head) == WeaponKind.Knife)
        {
            if (head.Ends.hi - head.Ends.lo < 0.045) return "The blade is too short to seat.";
            if (head.Width(head.Ends.lo + 0.015, Math.PI / 2) > top - 0.006) return "The blade is too thick for the split in this handle.";
        }
        if (KindOf(head) == WeaponKind.Club && handle.Thinnest(hi - 0.02) > head.Thinnest(head.WaistY) - 0.010) return "The handle is too thick for the socket in this club head. Whittle its top thinner.";
        return null;
    }

    public static string Advice(Part handle, Part head)
    {
        double len = handle.Ends.hi - handle.Ends.lo;
        var kind = KindOf(head);
        if (kind == WeaponKind.Knife && handle.Size == Size.Stick && len > 0.2) return "Long for a knife. Saw the handle to about 12 cm.";
        if (kind == WeaponKind.Hammer && head.Groove < 0.002) return "No groove, so the binding will slip. Peck a waist first.";
        if (kind == WeaponKind.Club && head.Groove < 0.002) return "No neck, so the binding will slip. Whittle one first.";
        return null;
    }

    // pull is how hard the binding was drawn, 0 to 1. Past the wrap's limit it breaks, and nothing is made.
    public static Weapon Assemble(Part handle, Part head, string wrap, double pull, Func<string> newId, out string why)
    {
        why = Refuses(handle, head);
        var w = Catalog.Wraps[wrap];
        if (why == null && pull > w.Snap) why = "The " + w.Name.ToLowerInvariant() + " snapped. Pull a little less.";
        if (why != null) return null;
        var made = new Weapon(handle, head) { Wrap = w, Tension = pull };
        // The same weapon carries on while at least one part of it does
        string a = handle.WeaponId, b = head.WeaponId;
        made.Id = b ?? a ?? newId();
        handle.WeaponId = head.WeaponId = made.Id;
        if ((a ?? b) != null && a != b) made.Changes++;
        made.Rename();
        return made;
    }

    // A handle on its own: a club stick, a long club or a staff
    public static Weapon Plain(Part handle, Func<string> newId, out string why)
    {
        why = handle?.Blank != Blank.Billet ? "Pick a handle first." : handle.Crack >= 1 ? "That handle is broken." : handle.Ends.hi - handle.Ends.lo < 0.2 ? "Too short to fight with. Put a blade on it." : null;
        if (why != null) return null;
        var made = new Weapon(handle, null) { Tension = 1, Id = handle.WeaponId ??= newId() };
        made.Rename();
        return made;
    }

    // Named after what it is now. Call it again after a pull or a saw cut.
    public void Rename() => Name = (Head ?? Handle).Material.Name + " " + Form.Name;

    // ---- Where the head sits ----
    public double Overlap => Kind switch { WeaponKind.Plain => 0, WeaponKind.Knife => 0.3 * (Head.Ends.hi - Head.Ends.lo), WeaponKind.Club => 0.05, _ => 0.045 };
    public double Seat => Kind switch
    {
        WeaponKind.Hammer => Handle.Ends.hi - 0.045,
        _ => Handle.Ends.hi - Overlap - Head.Ends.lo,
    };
    // A loose head leans before it goes
    public double Lean => Math.Max(0, 0.6 - Tension) * 0.45;

    public V3 Place(V3 p, bool point = true)
    {
        V3 q = Kind switch
        {
            WeaponKind.Knife => new(p.Z, p.Y, -p.X),
            WeaponKind.Hammer => new(p.X, -p.Z, p.Y - (point ? Head.WaistY : 0)),
            _ => p,
        };
        if (!point) return q;
        q += new V3(0, Seat, 0);
        double py = Handle.Ends.hi - Overlap * 0.5, c = Math.Cos(Lean), s = Math.Sin(Lean), y = q.Y - py;
        return new(q.X, py + y * c - q.Z * s, y * s + q.Z * c);
    }

    // ---- Numbers ----
    public (double y, double load) Weakest
    {
        get
        {
            double best = double.MaxValue, at = GripY, hit = HitY, top = Handle.Ends.hi; var now = (Handle, Handle.Ops.Count, Handle.Length, hit);
            if (_weakFor == now) return _weak;
            for (double y = at + 0.02; y < top - 0.015; y += Handle.Step / 2)
            {
                // A blow at the head bends the handle most at the hand and least at the head
                double reach = Math.Max(0.03, hit - y), d = Handle.Thinnest(y), load = Handle.Material.Bend * Math.PI * d * d * d / 32 / reach;
                if (load < best) { best = load; at = y; }
            }
            _weakFor = now; return _weak = (at, best);
        }
    }
    private (Part, int, double, double) _weakFor; private (double, double) _weak;

    public double HitY => HeadOff ? Handle.Ends.hi : Kind switch
    {
        WeaponKind.Plain => Handle.Ends.hi - 0.06,
        WeaponKind.Hammer => Seat,
        WeaponKind.Knife => Handle.Ends.hi + (Head.Ends.hi - Head.Ends.lo) * 0.35,
        _ => Seat + (Head.Ends.lo + Head.Ends.hi) / 2 + 0.02,
    };

    public Stats Measure()
    {
        Handle.MassProps(out double m, out var c, out var s);
        double my = m * c.Y, iy = s.Y + s.Z, top = Handle.Ends.hi;
        if (HasHead)
        {
            Head.MassProps(out double hm, out var hc, out var hs);
            if (Kind == WeaponKind.Club)
            {
                // The socket is drilled out of the head
                double d = Handle.Thinnest(top - 0.02), gone = Math.PI * d * d / 4 * Overlap * Head.Material.Density;
                double y = Head.Ends.lo + Overlap / 2;
                hc = (hc * hm - new V3(0, y * gone, 0)) * (1 / (hm - gone)); hs -= new V3(0, y * y * gone, 0); hm -= gone;
            }
            V3 second = Kind switch { WeaponKind.Knife => new(hs.Z, hs.Y, hs.X), WeaponKind.Hammer => new(hs.X, hs.Z, hs.Y), _ => hs };
            V3 q = Place(hc, false); double off = Seat, zoff = Kind == WeaponKind.Hammer ? -Head.WaistY : 0;
            m += hm; my += hm * (q.Y + off);
            iy += second.Y + 2 * off * q.Y * hm + off * off * hm + second.Z + 2 * zoff * q.Z * hm + zoff * zoff * hm;
            double wm = 0.012; m += wm; my += wm * (top - Overlap / 2); iy += wm * Math.Pow(top - Overlap / 2, 2);
        }
        // Swing from the shoulder: the same effort moves a light, hand-heavy weapon faster
        double pivot = GripY - Arm, inertia = iy - 2 * pivot * my + pivot * pivot * m;
        double effort = Kind == WeaponKind.Knife ? 60 : 120, spin = Math.Sqrt(2 * effort / (ArmInertia + inertia)), speed = spin * (HitY - pivot);
        double energy = 0.5 * inertia * spin * spin, sharp = HasHead ? Head.Sharpness : 0;
        double hold = Snapped ? 0.35 : !HasHead ? 1 : 0.55 + 0.45 * Math.Clamp(Tension / 0.6, 0, 1);
        double cut = Kind == WeaponKind.Knife ? 42 * sharp * Math.Min(1.3, speed / 12) * hold : 0;
        double blunt = Kind == WeaponKind.Knife ? 4 : energy * (HeadOff ? 0.25 : Kind == WeaponKind.Hammer ? 0.62 : 0.45) * hold * (1 - 0.3 * (Head?.RoughLoss ?? 0));
        // A plain stick at 80 cm is 1. A head sets its own level, at the length each is usually made.
        double usual = Kind switch { WeaponKind.Plain => 56, WeaponKind.Knife => 7, WeaponKind.Club => 95, _ => 77 }, level = Kind switch { WeaponKind.Club => 1.1, WeaponKind.Hammer => 1.3, _ => 1 };
        double damage = level * hold * Math.Clamp(Math.Pow(energy / usual, 0.3), 0.6, 1.35);
        // What it takes to hold it out level, shared between the hands
        double lift = m * 9.8 * Math.Max(0, my / m - GripY) / (Form.Hands > 1 ? 2 : 1);
        return new(m, my / m - GripY, Math.Max(top, HasHead ? HeadTop : top) - Handle.Ends.lo, speed, energy, HasHead ? Head.EdgeAngle : 180, sharp, cut, blunt, Weakest.load,
            Math.PI / 2 / spin, HitY - pivot, (int)Math.Round(Math.Clamp(4 + 1.2 * lift, 1, 20)), damage);
    }

    private double HeadTop => Kind == WeaponKind.Hammer ? Seat + Head.Width(Head.WaistY, Math.PI / 2) / 2 : Seat + Head.Ends.hi;

    // How well the head is held apart from tension: a neck, a groove or a snug split
    public double Fit => Kind == WeaponKind.Knife
        ? Math.Clamp(Handle.Width(Handle.Ends.hi - 0.01, Math.PI / 2) / Math.Max(0.01, Head.Width(Head.Ends.lo + 0.02)) * 1.3, 0.35, 1)
        : Math.Clamp(Head.Groove / 0.004, 0.2, 1);

    // ---- Use ----
    // One blow. hardness is 1 for a stump, lower for something softer.
    public Hit Strike(double hardness)
    {
        if (Snapped || HeadOff) return Hit.Useless;
        var s = Measure();
        Hits++;
        // Hitting force follows energy at the head. A knife slices, so it takes far less.
        double force = 3.2 * s.Energy * (Kind switch { WeaponKind.Knife => 0.12, WeaponKind.Plain => 0.5, _ => 1 }) * hardness;
        double lever = HitY - Weakest.y;
        force *= Math.Sqrt(0.6 / Math.Max(0.6, lever));     // a long handle gives, which softens the blow
        if (Kind != WeaponKind.Plain) Tension = Math.Max(0, Tension - Wrap.Loosens * Math.Max(0.0015, 0.0011 * force / 40) / (Fit * Wrap.Grip));
        Handle.Crack = Math.Min(1, Handle.Crack + 0.05 * Math.Pow(force / Weakest.load, 4));
        if (Kind == WeaponKind.Knife)
        {
            var (a, b) = Head.Span;
            for (int i = a + (b - a) / 3; i <= b; i++)
            {
                double angle = Math.Min(Head.EdgeAt(i, 1).Angle, Head.EdgeAt(i, -1).Angle);
                Head.Dull[i] = Math.Min(1, Head.Dull[i] + 0.022 * hardness * Math.Clamp(50 / Math.Max(15, angle), 0.6, 2.5));
            }
        }
        else if (Head != null && Hits % (Head.Material.Stone ? 9 : 14) == 0)
        {
            // A real chip off the striking end or side
            var r = new Random(Head.Seed * 31 + Hits);
            var (lo, hi) = Head.Ends;
            double y = Kind == WeaponKind.Hammer ? (Head.WaistY > (lo + hi) / 2 ? hi : lo) + (Head.WaistY > (lo + hi) / 2 ? -0.012 : 0.012) : lo + (hi - lo) * (0.55 + 0.35 * r.NextDouble());
            Head.Do(new('c', Math.Round(y, 5), 0.016, Math.Round(r.NextDouble() * 6.28, 4), Head.Material.Stone ? 0.003 : 0.0018, Skin.Rough, false));
        }
        if (Handle.Crack >= 1) { Snapped = true; return Hit.Snapped; }
        if (Kind != WeaponKind.Plain && Tension < 0.15) { HeadOff = true; return Hit.HeadOff; }
        return Tension < 0.6 ? Hit.Loose : Hit.Fine;
    }

    // ---- Repair ----
    public bool Retighten()
    {
        if (Wrap == null || Snapped || HeadOff || Tension > MaxTension - 0.02) return false;
        Slack += Wrap.Stretch;
        if (MaxTension < 0.45) { Slack = Math.Min(Slack, 0.55); return false; }
        Tension = Math.Max(Tension, MaxTension);
        return true;
    }

    // Takes it apart. The parts remember which weapon they were.
    public (Part handle, Part head) TakeApart()
    {
        if (Snapped) Handle.Crack = 1;
        return (Handle, Head);
    }

    internal static Weapon Restore(Part handle, Part head, string id, string name, string wrap, double tension, double slack, int hits, int changes, bool snapped, bool headOff)
        => new(handle, head) { Id = id, Name = name, Wrap = wrap == null ? null : Catalog.Wraps[wrap], Tension = tension, Slack = slack, Hits = hits, Changes = changes, Snapped = snapped, HeadOff = headOff };

    // The numbers these two would have together, without tying them
    public static Weapon Preview(Part handle, Part head) => new(handle, head) { Wrap = Catalog.Wraps["leather"], Tension = 0.9 };

    // Points of familiarity to take off after a repair: none for sharpening or tightening, 5 for each swapped part
    public int FamiliarityLoss => Changes * 5;
}
