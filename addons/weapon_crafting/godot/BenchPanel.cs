using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace WeaponCrafting;

// The shelf on the left, the live numbers on the right, one line of help at the bottom
public partial class BenchPanel : CanvasLayer
{
    private readonly WeaponBench _b;
    private Label _title, _numbers, _message, _help;
    private VBoxContainer _own;
    private Control _shelf; private StatBars _bars; private Button _finish; private VBoxContainer _slots;
    private readonly Dictionary<(string, string), Button> _fits = new();
    private ProgressBar _bar; private ColorRect _need;
    private string _ownKey = "";
    private readonly Dictionary<Station, Button> _tabs = new();

    public BenchPanel(WeaponBench b) => _b = b;
    public BenchPanel() { }

    public override void _Ready()
    {
        var root = new Control { MouseFilter = Control.MouseFilterEnum.Ignore }; root.SetAnchorsPreset(Control.LayoutPreset.FullRect); AddChild(root);
        root.Theme = new Theme { DefaultFontSize = 15 };
        var tabs = new HBoxContainer { Position = new(16, 14) }; root.AddChild(tabs);
        foreach (var (s, n) in new[] { (Station.Bench, "1  Bench"), (Station.Mat, "2  Mat"), (Station.Bind, "3  Bind"), (Station.Stump, "4  Stump"), (Station.Bow, "5  Bow"), (Station.Range, "6  Range") })
        {
            var t = Press(tabs, n, () => _b.Go(s)); t.ToggleMode = true; _tabs[s] = t;
        }

        var left = Panel(root, new(16, 60), new(212, 0)); _shelf = (Control)left.GetParent().GetParent();
        Say(left, "Shelf");
        foreach (var (n, blank, m) in new[] { ("Ash billet", Blank.Billet, "ash"), ("Hickory billet", Blank.Billet, "hickory"), ("Ash club block", Blank.ClubBlock, "ash"), ("Hickory club block", Blank.ClubBlock, "hickory"), ("Flint flake", Blank.Flake, "flint"), ("Granite cobble", Blank.Cobble, "granite") })
            Press(left, n, () => _b.Take(blank, m));
        var bows = new HBoxContainer(); left.AddChild(bows);
        foreach (var (n, m) in new[] { ("Ash bow", "ash"), ("Hickory bow", "hickory") }) Press(bows, n, () => _b.TakeBow(m));
        Say(left, "Binding");
        var wraps = new HBoxContainer(); left.AddChild(wraps); var group = new ButtonGroup();
        foreach (var w in Catalog.Wraps.Values) { var t = Press(wraps, w.Id == "cord" ? "Cord" : "Leather", () => _b.WrapId = w.Id); t.ToggleMode = true; t.ButtonGroup = group; t.ButtonPressed = w.Id == _b.WrapId; }
        Say(left, "Yours");
        _own = new VBoxContainer(); left.AddChild(_own);

        var right = Panel(root, new(-276, 60), new(260, 0)); ((Control)right.GetParent().GetParent()).SetAnchorsPreset(Control.LayoutPreset.TopRight, true);
        _title = Say(right, ""); right.AddChild(_bars = new StatBars { MouseFilter = Control.MouseFilterEnum.Ignore }); _numbers = Say(right, "", 0.92f);
        _finish = Press(right, "Finish without a head  (Enter)", () => _b.Finish());
        right.AddChild(_slots = new VBoxContainer());
        foreach (var (slot, all) in new[] { ("string", Bow.Strings.Values.Select(s => (s.Id, s.Name))), ("grip", Bow.Grips.Values.Select(g => (g.Id, g.Name))) })
        {
            Say(_slots, slot == "string" ? "String" : "Grip"); var row = new HBoxContainer(); _slots.AddChild(row);
            foreach (var (id, name) in all) { var t = Press(row, name, () => _b.FitBow(slot, id)); t.ToggleMode = true; _fits[(slot, id)] = t; }
        }
        _bar = new ProgressBar { CustomMinimumSize = new(0, 16), MaxValue = 1, Step = 0.001, ShowPercentage = false }; right.AddChild(_bar);
        _bar.AddChild(_need = new ColorRect { Color = new Color("7ddc7a"), Size = new(3, 16) });

        var foot = new PanelContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; foot.AddThemeStyleboxOverride("panel", Back()); root.AddChild(foot);
        foot.SetAnchorsPreset(Control.LayoutPreset.BottomWide); foot.OffsetLeft = 16; foot.OffsetRight = -16; foot.OffsetTop = -78; foot.OffsetBottom = -14;
        var lines = new VBoxContainer { MouseFilter = Control.MouseFilterEnum.Ignore }; foot.AddChild(lines);
        _message = Say(lines, ""); _message.AddThemeFontSizeOverride("font_size", 18); _help = Say(lines, "", 0.8f);
    }

    private static StyleBoxFlat Back() => new() { BgColor = new Color(0.10f, 0.11f, 0.12f, 0.82f), CornerRadiusBottomLeft = 6, CornerRadiusBottomRight = 6, CornerRadiusTopLeft = 6, CornerRadiusTopRight = 6, ContentMarginLeft = 12, ContentMarginRight = 12, ContentMarginTop = 8, ContentMarginBottom = 8 };

    private static VBoxContainer Panel(Control root, Vector2 at, Vector2 size)
    {
        var p = new PanelContainer { Position = at, CustomMinimumSize = size }; p.AddThemeStyleboxOverride("panel", Back()); root.AddChild(p);
        var m = new MarginContainer(); p.AddChild(m); var v = new VBoxContainer(); m.AddChild(v); return v;
    }

    private static Label Say(Node to, string text, float bright = 1) { var l = new Label { Text = text, Modulate = new Color(bright, bright, bright), MouseFilter = Control.MouseFilterEnum.Ignore }; to.AddChild(l); return l; }

    private static Button Press(Node to, string text, Action act) { var b = new Button { Text = text, FocusMode = Control.FocusModeEnum.None, Alignment = HorizontalAlignment.Left }; b.Pressed += act; to.AddChild(b); return b; }

    private static string Called(Part p) => p.Blank switch { Blank.Billet => p.Material.Name + (p.Ops.Count > 0 ? " handle" : " billet"), Blank.ClubBlock => p.Material.Name + " club head", Blank.Flake => p.Material.Name + (p.Ops.Count > 0 ? " blade" : " flake"), _ => p.Material.Name + (p.Ops.Count > 0 ? " hammer head" : " cobble") };

    public void Refresh()
    {
        if (_title == null) return;
        foreach (var (s, t) in _tabs) t.SetPressedNoSignal(_b.At == s);
        string key = string.Join('|', _b.Parts.Select(p => p.Seed + Called(p) + (p == _b.Handle || p == _b.Head))) + "/" + string.Join('|', _b.Weapons.Select(w => w.Id + w.Name + (w == _b.Held))) + (_b.At == Station.Bow ? "/" + string.Join('|', _b.Bows.Select(b => b.Id + b.Name + (b == _b.Bow))) : "");
        if (key != _ownKey)
        {
            _ownKey = key;
            foreach (var c in _own.GetChildren()) c.QueueFree();
            if (_b.At == Station.Bow) { foreach (var b in _b.Bows.TakeLast(8)) Press(_own, (b == _b.Bow ? "> " : "   ") + b.Name, () => _b.TakeBow(b)); }
            else foreach (var w in _b.Weapons) Press(_own, (w == _b.Held ? "> " : "   ") + w.Name, () => _b.Hold(w));
            if (_b.At != Station.Bow) foreach (var p in _b.Parts.TakeLast(Math.Max(2, 8 - _b.Weapons.Count))) Press(_own, (p == _b.Handle || p == _b.Head ? "> " : "   ") + Called(p), () => _b.Pick(p));
        }
        _message.Text = _b.Message; _shelf.Visible = _b.At != Station.Range;
        bool weapon = _b.At is Station.Stump or Station.Bind;
        var show = _b.At == Station.Stump ? _b.Held : _b.Handle != null && _b.Head != null && Weapon.Refuses(_b.Handle, _b.Head) == null ? (_b.Held?.Handle == _b.Handle && _b.Held?.Head == _b.Head ? _b.Held : Weapon.Preview(_b.Handle, _b.Head)) : null;
        bool bow = _b.At is Station.Bow or Station.Range; var it = _b.Bow;
        _bars.Show(_b.Rows()); _slots.Visible = _b.At == Station.Bow && it != null; _finish.Visible = _b.At == Station.Bench && _b.Current?.Blank == Blank.Billet && _b.Held?.Handle != _b.Current;
        if (_slots.Visible) foreach (var ((slot, id), t) in _fits) t.SetPressedNoSignal(id == (slot == "string" ? it.StringId : it.GripId));
        if (bow && it != null)
        {
            _title.Text = $"{it.Name}, {it.Length * 100:F0} cm"; int left = it.String.Life - it.Shots; double level = _b.Practice.Level(it.Id);
            _numbers.Text = $"Familiarity  {level * 100:F0}%\nString  {(it.Broken ? "worn through" : $"{left} shots left")}" + (_b.At == Station.Range ? $"\nStamina  {_b.Range.Stamina * 100:F0}%\n\n{(_b.Range.ArrowId == "broadhead" ? "> " : "   ")}Broadhead  {_b.Range.Quiver["broadhead"]}\n{(_b.Range.ArrowId == "blunt" ? "> " : "   ")}Blunt  {_b.Range.Quiver["blunt"]}" : $"\nStanding only  {(it.CanDraw(Stance.Crouched) ? "no" : "yes, for a full draw")}");
        }
        else if (weapon) { _title.Text = show == null ? "Nothing to bind yet" : show.Name ?? "Together, these make"; _numbers.Text = show == null ? (_b.At == Station.Bind ? Weapon.Refuses(_b.Handle, _b.Head) ?? "" : "Bind a weapon first.") : Numbers(show, show.Name != null) + (show.Id == null ? "" : $"\nFamiliarity  {_b.Practice.Level(show.Id) * 100:F0}%"); }
        else if (_b.Current is { } p)
        {
            _title.Text = Called(p);
            _numbers.Text = Numbers(p) + (show == null ? "" : "\n\nWith your " + Called(p == _b.Handle ? _b.Head : _b.Handle).ToLowerInvariant() + "\n" + Short(show));
        }
        else { _title.Text = "Empty"; _numbers.Text = "Take a blank from the shelf."; }

        _bar.Visible = _b.At is Station.Bind or Station.Range || (_b.At == Station.Mat && _b.Current?.Blank == Blank.Flake);
        _bar.Value = _b.Charge;
        double want = _b.At == Station.Bind ? Catalog.Wraps[_b.WrapId].Snap : _b.Need;
        _need.Visible = _bar.Visible && _b.At != Station.Range && want > 0 && _b.Sandbox; _need.Position = new((float)(want * _bar.Size.X), 0);
        _need.Color = _b.At == Station.Bind ? new Color("f0644e") : new Color("7ddc7a");
        _help.Text = _b.Pad != null ? _b.Pad.Help(_b) : _b.At switch
        {
            Station.Bench when _b.CanPull && _b.Current.Ops.Count == 0 => $"Drag an end, or - and =, to pull it from 20 cm to 2 m.  Then drag along the wood to shave.  Enter: finish it as a {Forms.Get(WeaponKind.Plain, _b.Current.Size).Name}.",
            Station.Bow => "Drag a limb tip, or - and =, to pull the bow.  Swap the string and grip on the right.  F5: save.  6: shoot it.",
            Station.Range => "Hold to draw, let go to loose, tap for a quick shot.  WASD: walk.  C: crouch.  T: arrow.  F: pick up.  R: refill.  1 to 5: back to the benches.",
            Station.Bench => $"Drag along the wood to shave ({(_b.Current?.Grain == -1 ? "right to left" : "left to right")} follows the grain).  Wheel: pressure {_b.Pressure * 100:F0}%.  Q/E: roll.  S: saw at the cursor.  Z: undo.  G: outline.",
            Station.Mat when _b.Current?.Blank == Blank.Cobble => "Hold on the stone to tap a groove.  Q/E: roll.  Z: undo.  G: outline.",
            Station.Mat => $"Hold near the edge to draw back, release to strike.  Wheel: angle {_b.Angle:F0} deg.  T: {(_b.Antler ? "antler tine" : "hammerstone")}.  F: turn over.  R: other edge.  Z: undo.",
            Station.Bind => "Hold to pull the binding tight, release to tie. Past the red mark it snaps.",
            Station.Stump when _b.Held is { Head: null } => "Click to strike. Each click is the next move.  H: back to the bench to saw it.  F5: save.",
            _ => "Click to strike.  R: tighten.  H: rework the head.  X: take apart.  F5: save.",
        };
    }

    private static string Numbers(Part p)
    {
        string s = $"Mass  {p.Mass * 1000:F0} g\nLength  {(p.Ends.hi - p.Ends.lo) * 100:F1} cm";
        double mid = (p.Ends.lo + p.Ends.hi) / 2;
        if (p.Blank == Blank.Flake) s += $"\nWidth  {p.Width(mid) * 1000:F0} mm\nThickness  {p.Width(mid, Math.PI / 2) * 1000:F1} mm\nEdge angle  {p.EdgeAngle:F0} deg\nSharpness  {p.Sharpness * 100:F0}%";
        else if (p.Blank == Blank.Billet) s += $"\nThickness  {p.Thinnest(mid) * 1000:F0} to {Enumerable.Range(0, 8).Max(k => p.Width(mid, k * Math.PI / 8)) * 1000:F0} mm" + (p.Crack > 0.05 ? $"\nCracked  {p.Crack * 100:F0}%" : "");
        else s += $"\n{(p.Blank == Blank.Cobble ? "Groove" : "Neck")}  {p.Groove * 1000:F1} mm deep";
        return s;
    }

    private static string Short(Weapon w) { var s = w.Measure(); return $"Mass  {s.Mass * 1000:F0} g\nBalance  {s.Balance * 100:F0} cm above the grip\nSwing  {s.Speed:F1} m/s"; }

    private static string Numbers(Weapon w, bool made)
    {
        var s = w.Measure();
        string t = $"{w.Form.Name}, {(w.Form.Hands == 1 ? "one hand" : "two hands")}\n{string.Join(", ", w.Form.Moves.Select(m => m.Name))}\nLength  {s.Length * 100:F0} cm, reach {s.Reach:F2} m\nStrength  {s.Strength}\n" + Short(w) + (w.Kind == WeaponKind.Knife ? $"\nEdge angle  {s.EdgeAngle:F0} deg\nSharpness  {s.Sharpness * 100:F0}%\nCut damage  {s.Cut:F0}" : $"\nEnergy  {s.Energy:F0} J\nBlunt damage  {s.Blunt:F0}") + $"\nHandle breaks at  {s.BreakLoad:F0} N";
        if (made) t += (w.Head == null ? "\n" : $"\n\nBinding  {w.Tension * 100:F0}%, {w.Wrap.Name.ToLowerInvariant()}") + $"\nHandle  {(w.Snapped ? "snapped" : $"{(1 - w.Handle.Crack) * 100:F0}% sound")}\nBlows  {w.Hits}" + (w.Changes > 0 ? $"\nParts replaced  {w.Changes}" : "");
        return t;
    }
}
