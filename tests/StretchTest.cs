using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using Godot;

namespace WeaponCrafting;

// Pulling to length, headless weapons, bows and what a change costs in familiarity
public partial class StretchTest : Node
{
    private int _bad, _n;
    private void Check(bool ok, string what) { if (!ok) _bad++; GD.Print((ok ? "ok    " : "FAIL  ") + what); }
    private void Near(double got, double want, double tol, string what) => Check(Math.Abs(got - want) <= tol, $"{what}: {got:G5}, expected {want:G5}");
    private string Id() => "s" + ++_n;

    public override void _Ready()
    {
        // -- lengths, or any other names, runs only those
        var only = OS.GetCmdlineUserArgs(); var clock = Stopwatch.StartNew();
        var all = new Dictionary<string, Action> { ["lengths"] = Lengths, ["edges"] = Edges, ["old"] = Old, ["breaking"] = Breaking, ["bows"] = Bows, ["familiar"] = Familiar };
        try { foreach (var (name, part) in all) if (only.Length == 0 || only.Contains(name)) { clock.Restart(); part(); GD.Print($"      {name}: {clock.Elapsed.TotalSeconds:F1} s"); } }
        catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    private static Part Pole(double length, double radius = 0.015, int seed = 2, string wood = "ash")
    {
        var p = new Part(Blank.Billet, wood, seed); p.Pull(length); Recipes.Round(p, radius, p.Ends.lo, p.Ends.hi); return p;
    }

    private void Lengths()
    {
        Near(Part.Snap(0.62), 0.60, 1e-9, "a pull snaps to 5 cm"); Near(Part.Snap(5), 2.0, 1e-9, "and stops at 2 m"); Near(Part.Snap(0), 0.20, 1e-9, "and at 20 cm");
        var last = new Stats(0, 0, 0, 0, 0, 0, 0, 0, 0, 1e9, 0, 0, 0, 0); int worst = 0; bool same = true, orderly = true; double slow = 0;
        for (int i = 4; i <= 40; i++)
        {
            double len = i * 0.05; var h = Pole(len); var w = Weapon.Plain(h, Id, out string why);
            if (w == null) { Check(false, $"{len:F2} m: {why}"); continue; }
            var clock = Stopwatch.StartNew(); var s = w.Measure(); slow = Math.Max(slow, clock.Elapsed.TotalMilliseconds);
            if (i is 8 or 16 or 24 or 36) GD.Print($"      {len * 100:F0} cm {w.Name}: {s.Mass:F2} kg, {s.Energy:F0} J, swing {s.Time * 1000:F0} ms, reach {s.Reach:F2} m, strength {s.Strength}, damage {s.Damage:F2}, breaks at {s.BreakLoad:F0} N");
            var tris = GameMesh.Build(w); worst = Math.Max(worst, tris.Count);
            string json = WeaponFile.Write(w); var back = WeaponFile.Read(json); var t = back.Measure();
            same &= Math.Abs(t.Mass - s.Mass) < 1e-9 && Math.Abs(t.Length - s.Length) < 1e-9 && back.Form == w.Form | back.Form.Name == w.Form.Name && back.Handle.Size == h.Size && WeaponFile.Write(back) == json && Math.Abs(s.Length - len) < 1e-6;
            orderly &= s.Mass > last.Mass && s.Energy > last.Energy && s.Time > last.Time && s.Reach > last.Reach && s.BreakLoad < last.BreakLoad * 1.1 && s.Strength >= last.Strength - (w.Form.Hands > 1 ? 3 : 0);
            last = s;
        }
        Check(same, "all 37 lengths save and load the same"); Check(orderly, "longer is heavier, hits harder, reaches further, swings slower and snaps sooner, at every step");
        Check(worst < 300, $"at most {worst} triangles at any length"); GD.Print($"      slowest measure {slow:F1} ms");
        foreach (var (len, want) in new[] { (0.40, 0.8), (0.80, 1.0), (1.20, 1.1), (1.80, 1.2) }) Near(Weapon.Plain(Pole(len), Id, out _).Measure().Damage, want, 0.06, $"damage at {len * 100:F0} cm");
        // Carved first, pulled after, as in the sandbox
        var c = Pole(0.6); double thick = c.Thinnest(0), kg = c.Mass; int strokes = c.Ops.Count; c.Pull(1.8);
        Near(c.Thinnest(0), thick, 0.002, "pulling a carved handle keeps its thickness"); Near(c.Mass / kg, 3, 0.15, "and three times the length weighs three times as much"); Check(c.Ops.Count == strokes, "with the same strokes");
    }

    private void Edges()
    {
        var p = new Part(Blank.Billet, "ash", 3); var seen = new List<string>();
        void To(double l) { p.Pull(l); string n = Forms.Get(WeaponKind.Plain, p.Size).Name; if (seen.Count == 0 || seen[^1] != n) seen.Add(n); }
        for (int i = 4; i <= 40; i++) To(i * 0.05); for (int i = 40; i >= 4; i--) To(i * 0.05);
        Check(string.Join(",", seen) == "short stick,club stick,long club,staff,long club,club stick,short stick", "up and down: " + string.Join(", ", seen));
        p.Pull(1.4); int flips = 0; var was = p.Size; for (int i = 0; i < 40; i++) { p.Pull(i % 2 == 0 ? 1.35 : 1.4); if (p.Size != was) { flips++; was = p.Size; } }
        Check(flips == 0, "shaking it between 135 and 140 cm never changes the type");
        p.Pull(1.3); Check(p.Size == Size.Staff, "130 is still a staff"); p.Pull(1.25); Check(p.Size == Size.Long, "125 is a long club"); p.Pull(1.35); Check(p.Size == Size.Long, "and 135 stays one on the way up");
        // The same length can be either, so the file has to remember which
        var a = Pole(1.35); var b = Pole(1.4); b.Pull(1.35); var wa = Weapon.Plain(a, Id, out _); var wb = Weapon.Plain(b, Id, out _);
        Check(wa.Form.Name == "long club" && wb.Form.Name == "staff" && WeaponFile.Read(WeaponFile.Write(wa)).Form.Name == "long club" && WeaponFile.Read(WeaponFile.Write(wb)).Form.Name == "staff", "two 135 cm poles keep their own type through a save");
        var s = Pole(1.5); double top = s.Ends.lo + 1.1; Tools.Saw(s, top); Check(s.Size == Size.Long, "a staff sawn to 110 cm is a long club"); s.Undo(); Check(s.Size == Size.Staff, "undo makes it a staff again");
        var spear = Weapon.Assemble(Pole(1.6, 0.0135), Recipes.Blade(11), "leather", 0.92, Id, out string why); Check(spear?.Name == "Flint spear", "a blade on a staff: " + (spear?.Name ?? why));
        var great = Weapon.Assemble(Pole(1.0, 0.0155), Recipes.ClubHead("hickory", 5), "leather", 0.92, Id, out why); Check(great?.Name == "Hickory great club" && GameMesh.Build(great).Count < 300, "a club head on a long handle: " + (great?.Name ?? why));
        var maul = Weapon.Assemble(Pole(0.9, 0.0155), Recipes.HammerHead(5), "leather", 0.92, Id, out why); Check(maul?.Name == "Granite long hammer", "a stone on a long handle: " + (maul?.Name ?? why));
        foreach (var w in new[] { spear, great, maul }) { var r = WeaponFile.Read(WeaponFile.Write(w)); Check(r.Name == w.Name && Math.Abs(r.Measure().Mass - w.Measure().Mass) < 1e-9, w.Name + " saves and loads"); }
    }

    // Files written by the first version, before lengths
    private void Old()
    {
        foreach (string f in DirAccess.GetFilesAt("res://tests/v1").Where(f => f.EndsWith(".json")))
        {
            string json = FileAccess.GetFileAsString("res://tests/v1/" + f); var n = System.Text.Json.Nodes.JsonNode.Parse(json); var w = WeaponFile.Read(json); var s = w.Measure();
            Check((int)n["version"] == 1 && w.Name == (string)n["name"] && Math.Abs(s.Mass - (double)n["stats"]["massKg"]) < 1e-4 && Math.Abs(s.Length - (double)n["stats"]["lengthM"]) < 1e-4 && Math.Abs(s.Blunt - (double)n["stats"]["blunt"]) < 0.1 && Math.Abs(s.Cut - (double)n["stats"]["cut"]) < 0.1,
                $"version 1 {w.Name} loads with the same numbers, as a {w.Form.Name}");
            string again = WeaponFile.Write(w); Check(WeaponFile.Write(WeaponFile.Read(again)) == again, "and saves in the new form");
        }
    }

    private void Breaking()
    {
        int Blows(double len, double r) { var w = Weapon.Plain(Pole(len, r), Id, out _); int n = 0; string name = w.Form.Name; while (n < 5000 && w.Strike(1) != Hit.Snapped) n++; if (w.Form.Name != name) Check(false, "the type changed in use"); return n; }
        int stick = Blows(0.6, 0.015), staff = Blows(1.8, 0.015), thick = Blows(1.8, 0.018);
        Check(stick > staff && thick > staff * 1.5 && staff > 60, $"blows before it snaps: 60 cm {stick}{(stick >= 5000 ? "+" : "")}, 180 cm {staff}, 180 cm and 36 mm thick {thick}{(thick >= 5000 ? "+" : "")}");
        var broke = Weapon.Plain(Pole(1.8), Id, out _); while (broke.Strike(1) != Hit.Snapped) { }
        Check(GameMesh.Build(broke).Count > 20 && broke.Strike(1) == Hit.Useless, "a snapped staff draws in two halves and is useless");
    }

    private void Bows()
    {
        BowStats last = null; int tris = -1; bool same = true, orderly = true, flat = true;
        for (int i = 18; i <= 40; i++)
        {
            var b = new Bow(Id(), "ash", i * 0.05); var s = b.Measure(); int n = BowMesh.Build(b, 0).Count; if (tris < 0) tris = n; flat &= n == tris && BowMesh.Build(b, 1).Count == tris;
            string json = b.Write(); var r = Bow.Read(json); same &= r.Write() == json && r.Measure() == s;
            if (last != null) orderly &= s.Full > last.Full && s.DrawTime > last.DrawTime && s.Speed > last.Speed && s.Range > last.Range && s.Strength >= last.Strength && s.Mass > last.Mass && s.Hold < last.Hold;
            last = s;
        }
        Check(same, "all 23 bow lengths save and load the same"); Check(orderly, "longer limbs hit harder and reach further, and cost draw time, strength and weight");
        Check(flat && tris < 300, $"a bow is {tris} triangles at every length and draw");
        foreach (var (len, kind, full, time) in new[] { (1.05, "short bow", 20.0, 0.7), (1.425, "bow", 26.0, 0.9), (1.80, "longbow", 32.0, 1.2) })
        {
            var b = new Bow(Id(), "ash", len); var s = b.Measure(); Check(b.Kind == kind, $"{len * 100:F0} cm is a {b.Kind}, {s.Speed:F0} m/s, reaches {s.Range:F0} m, strength {s.Strength}, full draw holds the string {BowMesh.NockAt(b, 1) * 100:F0} cm back"); Near(s.Full, full, 0.01, "full draw damage"); Near(s.DrawTime, time, 1e-6, "draw time");
        }
        var shorty = new Bow(Id(), "ash", 1.05); var tall = new Bow(Id(), "ash", 1.80);
        Check(shorty.CanDraw(Stance.Hanging) && !tall.CanDraw(Stance.Crouched) && tall.CanDraw(Stance.Standing), "only the short bow draws crouched or hanging");
        shorty.Pull(1.2); int flips = 0; var was = shorty.Size; for (int i = 0; i < 40; i++) { shorty.Pull(i % 2 == 0 ? 1.15 : 1.2); if (shorty.Size != was) { flips++; was = shorty.Size; } } Check(flips == 0 && shorty.Kind == "bow", "its type doesn't flicker either");
        var held = new Bow(Id(), "ash", 1.4); var plain = held.Measure(); held.Fit("string", "sinew"); var fast = held.Measure(); held.Fit("grip", "leather"); var soft = held.Measure();
        Check(fast.Speed > plain.Speed && held.Measure(true).Speed < plain.Speed * 0.95, "sinew shoots faster dry and slower wet"); Check(soft.Sway < fast.Sway && soft.Hold > fast.Hold && soft.QuickTime > fast.QuickTime && soft.Mass > fast.Mass, "leather steadies the hold and slows the quick shot");
        var quick = held.Loose(0.2, Bow.Arrows["broadhead"]); var full2 = held.Loose(1, Bow.Arrows["broadhead"]); Near(quick.damage, 8, 1e-6, "a quick shot does 8"); Check(full2.speed > quick.speed && full2.damage > 25, $"a full draw does {full2.damage:F0}");
        Check(Bow.Arrows.Values.All(a => BowMesh.Arrow(a).Count < 60), "arrows are " + string.Join(" and ", Bow.Arrows.Values.Select(a => BowMesh.Arrow(a).Count)) + " triangles");
        try { WeaponFile.Read(held.Write()); Check(false, "a bow is not a handle"); } catch (FormatException) { Check(true, "the melee reader turns a bow away"); }
    }

    private static Dictionary<string, string> Slots(string a, string b) => new() { ["one"] = a, ["two"] = b };

    private void Familiar()
    {
        var p = new Practice(); p.Fit("a", "staff", "Staffs", 0.80, Slots("x", "y")); p.Rules.SetLevel(p.KeyOf("a"), 0.8f);
        Near(p.Level("a"), 0.8, 1e-4, "practised");
        p.Fit("a", "staff", "Staffs", 0.72, Slots("x", "y")); double cut = p.Level("a"); Near(cut, 0.75, 1e-3, "sawing off a tenth of the weight costs 5 points");
        for (int i = 0; i < 40; i++) p.Earn("a", true); Check(p.Level("a") > 0.8, $"and use brings it back, to {p.Level("a"):P0}");
        p.Rules.SetLevel(p.KeyOf("a"), 0.8f); p.Fit("a", "long club", "Bludgeons", 0.5, Slots("x", "y")); Near(p.Level("a"), 0.4, 1e-3, "cutting a staff down to a club keeps half");
        p.Fit("b", "bow", "Bows", 0.5, Slots("cord", "bare")); p.Rules.SetLevel(p.KeyOf("b"), 0.8f);
        p.Fit("b", "bow", "Bows", 0.5, Slots("sinew", "bare")); Near(p.Level("b"), 0.75, 1e-3, "a new string costs 5 points"); p.Fit("b", "bow", "Bows", 0.5, Slots("cord", "bare")); Near(p.Level("b"), 0.8, 1e-3, "putting the old one back returns them");
        p.Fit("b", "longbow", "Bows", 0.8, Slots("cord", "leather")); Near(p.Level("b"), 0.8 - 0.15 - 0.05, 1e-3, "far longer limbs cost 15 at most, and a new grip 5");
    }
}
