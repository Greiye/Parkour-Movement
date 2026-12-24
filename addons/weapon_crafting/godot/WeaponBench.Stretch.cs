using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace WeaponCrafting;

// One line of the live numbers: how full its bar is now, how full it was before the change, what it says, and whether less is better
public readonly record struct StatRow(string Name, double Now, double Was, string Text, bool Less = false);

// Pulling handles and bows to length, weapons without a head, bows, and two-handed moves
public partial class WeaponBench
{
    [Signal] public delegate void BowFinishedEventHandler(string json);
    public IPractice Practice = new Practice();
    public Bow Bow { get; private set; }
    public readonly List<Bow> Bows = new();             // the ones worked on or shot
    public BowRange Range { get; private set; }

    private readonly MeshInstance3D[] _ends = new MeshInstance3D[2], _hands = new MeshInstance3D[2];
    private Label3D _tag;
    private int _pull, _turn = -1;                       // which end is being dragged, and which move comes next
    private Stats _wasStats; private BowStats _wasBow;  // before the pull or swap, for the bars

    private void Stretchy()
    {
        for (int i = 0; i < 2; i++)
        {
            AddChild(_ends[i] = new MeshInstance3D { Name = "End" + i, Visible = false, Mesh = new CylinderMesh { TopRadius = 0, BottomRadius = 0.034f, Height = 0.07f, RadialSegments = 6, Rings = 0 }, RotationDegrees = new(0, 0, i == 0 ? 90 : -90),
                MaterialOverride = new StandardMaterial3D { AlbedoColor = new Color("f08a3c"), ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded } });
            _hands[i] = Meshes.Box(_inHand, new(0.05f, 0.085f, 0.06f), Vector3.Zero, 0xc99a78); _hands[i].Name = "Hand" + i;
        }
        AddChild(_tag = new Label3D { Name = "Length", Visible = false, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FontSize = 64, PixelSize = 0.0011f, OutlineSize = 18, NoDepthTest = true });
        AddChild(Range = new BowRange { Name = "Range", Bench = this, Position = new(12, 0, 0) });
    }

    private void Leave(Station next)
    {
        _pull = 0;
        if (next == Station.Bow && Bow == null) TakeBow("ash", false);
        if (At == Station.Range && next != At) Range.Leave();
        if (next == Station.Range) { if (Bow == null) TakeBow("ash", false); Range.Enter(); }
        else Camera.Fov = 38;
    }

    // ---- To length ----
    private bool Uncut => Current is { Blank: Blank.Billet } p && p.Ops.Count == 0;
    public bool CanPull => At == Station.Bow ? Bow != null : At == Station.Bench && Current is { Blank: Blank.Billet } p && (p.Ops.Count == 0 || Sandbox);
    public double PullLength => At == Station.Bow ? Bow?.Length ?? 0 : Current == null ? 0 : Current.Ends.hi - Current.Ends.lo;

    // Both ends move alike, in 5 cm steps
    public bool PullTo(double length)
    {
        if (!CanPull) { if (At == Station.Bench && Current?.Blank == Blank.Billet) Message = "It is carved now, so it can only be sawn shorter."; return false; }
        if (At == Station.Bow)
        {
            length = Bow.Snap(length); if (Math.Abs(length - Bow.Length) < 1e-6) return false;
            if (_pull == 0) _wasBow = Bow.Measure();
            Bow.Pull(length); Hear("stretch"); Message = $"{length * 100:F0} cm. {Bow.Name}.";
            if (_pull == 0) Changed(Bow);
        }
        else
        {
            length = Part.Snap(length); if (Math.Abs(length - PullLength) < 1e-6) return false;
            if (_pull == 0) _wasStats = Weapon.Preview(Current, null).Measure();
            Current.Pull(length); Hear("stretch"); Message = $"{PullLength * 100:F0} cm. That makes a {Forms.Get(WeaponKind.Plain, Current.Size).Name}.";
            if (_pull == 0) Refit(Current);
        }
        _dirty = true;
        return true;
    }

    // Raw blanks and bows are seen whole, up to two metres. Carving leans in.
    private (Vector3, Vector3) Overlook()
    {
        float k = At == Station.Bow || Uncut ? 4.1f : (float)Math.Max(1, PullLength / 0.62), up = k > 3 ? 0.10f : 0;
        return (BenchTop + new Vector3(0, 0.55f, 0.62f) * k, BenchTop + new Vector3(0, up, 0.03f));
    }

    private Vector3 End(int side) => BenchTop + new Vector3(side * ((float)PullLength / 2 + 0.05f), 0.03f, At == Station.Bow ? BowTipZ : 0);
    private float BowTipZ => (float)(Bow.Limb * 0.17) + BowZ;
    private const float BowZ = -0.12f;

    // An end stays in the hand when the cursor crosses the panels
    public override void _Input(InputEvent e) { if (_pull != 0 && e is InputEventMouse && Pulling(e)) GetViewport().SetInputAsHandled(); }

    private bool Pulling(InputEvent e)
    {
        if (At is not (Station.Bench or Station.Bow)) return false;
        switch (e)
        {
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: true } b when CanPull:
                foreach (int s in new[] { -1, 1 }) if (Camera.UnprojectPosition(End(s)).DistanceTo(b.Position) < 26)
                {
                    _pull = s; _hover = null; if (At == Station.Bow) _wasBow = Bow.Measure(); else _wasStats = Weapon.Preview(Current, null).Measure();
                    return true;
                }
                return false;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left, Pressed: false } when _pull != 0:
                _pull = 0; if (At == Station.Bow) Changed(Bow); else { Refit(Current); if (!Uncut) Go(At); }
                return true;
            case InputEventMouseMotion m when _pull != 0:
                Vector3 o = Camera.ProjectRayOrigin(m.Position), d = Camera.ProjectRayNormal(m.Position), at = End(_pull);
                if (d.Y < -0.01f) PullTo(2 * (_pull * (o.X + d.X * (at.Y - o.Y) / d.Y) - 0.05));
                return true;
            case InputEventMouseButton { Pressed: true, ShiftPressed: true, ButtonIndex: MouseButton.WheelUp }: PullTo(PullLength + Part.PullStep); return true;
            case InputEventMouseButton { Pressed: true, ShiftPressed: true, ButtonIndex: MouseButton.WheelDown }: PullTo(PullLength - Part.PullStep); return true;
        }
        return false;
    }

    private void Stretching(double dt)
    {
        bool can = CanPull;
        for (int i = 0; i < 2; i++) { _ends[i].Visible = can; if (can) { _ends[i].Position = End(i * 2 - 1); _ends[i].Scale = Vector3.One * (_pull == i * 2 - 1 ? 1.35f : 1); } }
        _tag.Visible = can && (_pull != 0 || At == Station.Bow || Uncut);
        if (!_tag.Visible) return;
        _tag.Text = $"{PullLength * 100:F0} cm   {(At == Station.Bow ? Bow.Kind : Forms.Get(WeaponKind.Plain, Current.Size).Name)}";
        _tag.Position = BenchTop + new Vector3(0, 0.34f, -0.05f);
    }

    // ---- The numbers, before and after ----
    private (object, int, double, object, object, object) _rowsFor; private List<StatRow> _rows = new();
    public List<StatRow> Rows()
    {
        // Asked for every frame, worked out only after a change
        var now = At switch { Station.Bow => (Bow, 0, Bow?.Length ?? 0, _wasBow, Bow?.StringId, (object)Bow?.GripId), Station.Bench => (Current, Current?.Ops.Count ?? 0, PullLength, _wasStats, null, null), _ => ((object)null, 0, 0.0, (object)null, (object)null, (object)null) };
        if (now.Equals(_rowsFor)) return _rows;
        _rowsFor = now; return _rows = Work();
    }

    private List<StatRow> Work()
    {
        var rows = new List<StatRow>();
        if (At == Station.Bow && Bow != null)
        {
            BowStats s = Bow.Measure(), w = _wasBow ?? s;
            void Add(string n, Func<BowStats, double> f, double most, Func<BowStats, string> say) => rows.Add(new(n, f(s) / most, f(w) / most, say(w) == say(s) ? say(s) : say(w) + " > " + say(s), n is "Draw time" or "Strength" or "Sway" or "Weight"));
            Add("Full draw", x => x.Full, 40, x => $"{x.Full:F0} dmg"); Add("Quick shot", x => x.Quick / x.QuickTime, 40, x => $"{x.Quick:F0} in {x.QuickTime:F2} s"); Add("Draw time", x => x.DrawTime, 1.5, x => $"{x.DrawTime:F2} s");
            Add("Arrow", x => x.Speed, 75, x => $"{x.Speed:F0} m/s"); Add("Strength", x => x.Strength, 20, x => $"{x.Strength}"); Add("Steady for", x => x.Hold, 9, x => $"{x.Hold:F1} s"); Add("Sway", x => x.Sway, 1, x => $"{x.Sway:F2} deg"); Add("Weight", x => x.Mass, 0.9, x => $"{x.Mass * 1000:F0} g");
        }
        else if (At == Station.Bench && Current is { Blank: Blank.Billet } p)
        {
            Stats s = Weapon.Preview(p, null).Measure(), w = _wasStats ?? s;
            void Add(string n, Func<Stats, double> f, double most, Func<Stats, string> say) => rows.Add(new(n, f(s) / most, f(w) / most, say(w) == say(s) ? say(s) : say(w) + " > " + say(s), n is "Strength" or "Weight"));
            Add("Weight", x => x.Mass, 2.6, x => $"{x.Mass:F2} kg"); Add("Speed", x => 0.05 / x.Time, 1, x => $"{x.Time * 1000:F0} ms"); Add("Reach", x => x.Reach, 2.6, x => $"{x.Reach:F2} m"); Add("Force", x => x.Energy, 130, x => $"{x.Energy:F0} J");
            Add("Damage", x => x.Damage, 1.4, x => $"x{x.Damage:F2}"); Add("Strength", x => x.Strength, 20, x => $"{x.Strength}"); Add("Toughness", x => Math.Sqrt(x.BreakLoad / 6000), 1, x => $"{x.BreakLoad:F0} N");
        }
        return rows;
    }

    // ---- Without a head ----
    public Weapon Finish()
    {
        if (Handle?.WeaponId != null && Weapons.FirstOrDefault(o => o.Handle == Handle) is { } old) { Hold(old); return old; }
        var w = Weapon.Plain(Handle, () => Guid.NewGuid().ToString("N")[..12], out string why);
        if (w == null) { Message = why; return null; }
        Parts.Remove(Handle); Weapons.RemoveAll(o => o.Id == w.Id); Weapons.Add(w); Current = null; Head = null; Know(w); _turn = -1;
        Hold(w); Message = $"{w.Name}, in {(w.Form.Hands == 1 ? "one hand" : "two hands")}. Moves: {string.Join(", ", w.Form.Moves.Select(m => m.Name))}.";
        EmitSignal(SignalName.WeaponFinished, WeaponFile.Write(w));
        return w;
    }

    // Tells the hands what this weapon is now
    private void Know(Weapon w) => Tell(Practice, w);
    public static void Tell(IPractice to, Weapon w) => to.Fit(w.Id, w.Form.Name, w.Form.Family, w.Measure().Mass, new Dictionary<string, string> { ["handle"] = w.Handle.Material.Id + w.Handle.Seed, ["head"] = w.Head == null ? "none" : w.Head.Material.Id + w.Head.Seed });

    // A part of a finished weapon was sawn or pulled, so its name, moves and feel may be new
    private void Refit(Part p)
    {
        if (Weapons.FirstOrDefault(o => o.Handle == p || o.Head == p) is not { } w) return;
        double had = Practice.Level(w.Id); string was = w.Name; w.Rename(); Know(w); double left = Practice.Level(w.Id);
        if (was != w.Name || had - left > 0.005) Message += $" {(was != w.Name ? $"It is a {w.Form.Name} now. " : " ")}Familiarity {had * 100:F0}% to {left * 100:F0}%.";
        EmitSignal(SignalName.WeaponFinished, WeaponFile.Write(w));
    }

    // ---- Bows ----
    public Bow TakeBow(string material, bool go = true) { TakeBow(new Bow(Guid.NewGuid().ToString("N")[..12], material), go); return Bow; }

    public void TakeBow(Bow b, bool go = true)
    {
        Bow = b; _wasBow = null; Know(b); Message = "Drag a limb tip to pull the bow longer or shorter. Swap the string and the grip on the right.";
        if (go) Go(Station.Bow);
    }

    public void FitBow(string slot, string id)
    {
        if (Bow == null || (slot == "string" ? Bow.StringId == id && !Bow.Broken : Bow.GripId == id)) return;
        _wasBow = Bow.Measure(); double had = Practice.Level(Bow.Id); Bow.Fit(slot, id); Changed(Bow); Hear(slot == "string" ? "bind" : "bench_put"); double left = Practice.Level(Bow.Id);
        Message = $"{(slot == "string" ? Bow.String.Name : Bow.Grip.Name)} fitted." + (Math.Abs(had - left) > 0.005 ? $" Familiarity {had * 100:F0}% to {left * 100:F0}%." : ""); _dirty = true;
    }

    private void Know(Bow b) => Practice.Fit(b.Id, b.Kind, "Bows", b.Measure().Mass, new Dictionary<string, string> { ["limbs"] = b.Material, ["string"] = b.StringId, ["grip"] = b.GripId });
    private void Changed(Bow b) { Know(b); Own(b); EmitSignal(SignalName.BowFinished, b.Write()); }
    private void Own(Bow b) { if (!Bows.Contains(b)) { Bows.RemoveAll(o => o.Id == b.Id); Bows.Add(b); } }

    // Writes the bow out again when its string has worn
    public void Keep() { if (Bow == null || Bow.Shots == 0) return; Own(Bow); EmitSignal(SignalName.BowFinished, Bow.Write()); }
    public void Showing(double drawn) { Charge = drawn; _panel.Refresh(); }

    private void LayBow()
    {
        if (Bow == null) return;
        // The curve faces up, with the string towards you
        _piece.Mesh = Meshes.Bake(BowMesh.Build(Bow)); _piece.Visible = true;
        _piece.Transform = new(new Basis(new Vector3(0, -1, 0), new Vector3(1, 0, 0), new Vector3(0, 0, 1)), BenchTop + new Vector3(0, 0.022f, BowZ));
    }

    public string SaveBow()
    {
        if (Bow == null) return null;
        Own(Bow); string path = Store(Folder, Bow.Id + BowEnding, Bow.Write());
        Message = path == null ? "Could not save the bow." : $"Saved {Bow.Name}."; return path;
    }

    // ---- Moves ----
    public Move Doing => Held == null ? null : Held.Form.Moves[Math.Max(0, _turn) % Held.Form.Moves.Length];
    private double SwingTime => 0.55 * (Held.Head != null && Held.Form.Hands == 1 ? 1 : Math.Clamp(Held.Measure().Time / 0.085, 0.8, 1.7) * Doing.Time);

    private void Grips()
    {
        for (int i = 0; i < 2; i++) _hands[i].Visible = i < Held.Form.Hands;
        double y = Held.GripY; _hands[0].Position = new(0, (float)y, 0); _hands[1].Position = new(0, (float)y + 0.16f, 0);
    }

    // Two hands. The weapon is placed by a point on it and the way it points, blended between a guard, a wind-up and the hit.
    private void PoseBoth()
    {
        double lo = Held.Handle.Ends.lo, len = Held.Measure().Length, k = Math.Max(0, _swing); string move = Doing.Name;
        double wind = Mathf.SmoothStep(0, 0.25, k) * (1 - Mathf.SmoothStep(0.25, 0.3, k)), go = k < 0.25 ? 0 : k < 0.45 ? Math.Pow((k - 0.25) / 0.2, 1.6) : k < 0.6 ? 1 : 1 - Mathf.SmoothStep(0.6, 1, k);
        _shoulder.Transform = Transform3D.Identity;
        double hold = lo + len * (move == "spin" ? 0.5 : move == "thrust" ? 0.42 : move == "sweep" ? 0.30 : 0.16), gap = move == "spin" ? 0.18 : move == "thrust" ? len * 0.16 : move == "sweep" ? len * 0.13 : 0.09;
        if (Held.Handle.Size != Size.Staff) { hold = Held.GripY + 0.09; gap = 0.085; }
        double ahead = lo + len - hold; Vector3 top = StumpTop + new Vector3(0, 0.03f, 0.05f), side = StumpTop + new Vector3(0.05f, -0.12f, 0.24f);
        // pitch above level, and yaw to the right
        double pitch, yaw = 0; Vector3 target; double back = 0;
        switch (move)
        {
            case "spin": pitch = Mathf.Lerp(0.75, -0.30, go) + (k is > 0.05 and < 0.45 ? Math.Tau * Mathf.SmoothStep(0.05, 0.45, k) : 0); target = top; break;
            case "thrust": pitch = Mathf.Lerp(0.10, -0.10, go); target = side + new Vector3(-0.05f, 0.05f, 0); back = 0.45 * (1 - go) + 0.12 * wind; break;
            case "sweep": pitch = Mathf.Lerp(0.18, -0.05, go); yaw = Mathf.Lerp(1.1, 0, go) + 0.5 * wind; target = side; break;
            case "slash" or "swing": pitch = Mathf.Lerp(0.5, -0.18, go) + 0.3 * wind; yaw = 0.7 * (1 - go); target = top; break;
            default: pitch = Mathf.Lerp(0.55, -0.16, go) + 0.9 * wind; target = top; break;
        }
        // Where the hands stand is fixed by the hit, so only the weapon turns
        double hitPitch = move switch { "spin" => -0.30, "thrust" => -0.10, "sweep" => -0.05, "slash" or "swing" => -0.18, _ => -0.16 };
        Vector3 Way(double p, double y) => new((float)(Math.Sin(y) * Math.Cos(p)), (float)Math.Sin(p), (float)(-Math.Cos(y) * Math.Cos(p)));
        Vector3 hands = target - Way(hitPitch, 0) * (float)ahead + new Vector3(0, 0, (float)back), u = Way(pitch, yaw);
        // +Y along the weapon and -Z the way it falls
        Vector3 x = new((float)Math.Cos(yaw), 0, (float)Math.Sin(yaw)); var b = new Basis(x, u, x.Cross(u));
        _inHand.Transform = new(b, hands - b * new Vector3(0, (float)hold, 0));
        _hands[0].Position = new(0, (float)(hold - gap), 0); _hands[1].Position = new(0, (float)(hold + gap), 0);
    }
}
