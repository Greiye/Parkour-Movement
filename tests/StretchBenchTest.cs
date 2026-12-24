using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace WeaponCrafting;

// Pulls, finishes, saws and shoots through real mouse and key events
public partial class StretchBenchTest : Node
{
    private WeaponBench _b; private int _bad;
    private void Check(bool ok, string what) { if (!ok) _bad++; GD.Print((ok ? "ok    " : "FAIL  ") + what); }
    private async Task Wait(int frames) { for (int i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private void Mouse(Vector2 at, bool? down = null)
    {
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        if (down is { } d) GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = d }, true);
    }
    private void Button(bool down) => GetViewport().PushInput(new InputEventMouseButton { Position = new(640, 360), GlobalPosition = new(640, 360), ButtonIndex = MouseButton.Left, Pressed = down }, true);
    private void Tap(Key k) { foreach (bool d in new[] { true, false }) GetViewport().PushInput(new InputEventKey { PhysicalKeycode = k, Pressed = d }); }
    private Vector2 Eye(Vector3 p) => _b.Camera.UnprojectPosition(p);

    public override async void _Ready()
    {
        // Without a window the view is 64 pixels across
        GetWindow().ContentScaleSize = new(1152, 648); GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        try { AddChild(_b = new WeaponBench { Folder = "user://test_stretch" }); await Wait(3); await Wood(); await Bows(); await Shooting(); }
        catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    // Takes hold of the right end and lets go at a length
    private void Drag(double to, float z = 0)
    {
        Mouse(Eye(new((float)_b.PullLength / 2 + 0.05f, 0.93f, z)), true);
        for (int i = 1; i <= 10; i++) Mouse(Eye(new((float)Mathf.Lerp(_b.PullLength, to, i / 10.0) / 2 + 0.05f, 0.93f, z)));
        Mouse(Eye(new((float)to / 2 + 0.05f, 0.93f, z)), false);
    }

    private async Task Wood()
    {
        _b.Add(Recipes.Blade(11)); var wood = _b.Take(Blank.Billet, "ash"); await Wait(50);
        Drag(1.8); Check(Math.Abs(wood.Length - 1.8) < 1e-6 && wood.Size == Size.Staff, "dragged the end out: " + _b.Message);
        var rows = _b.Rows(); Check(rows.Count == 7 && rows.All(r => r.Text.Contains('>')) && rows[0].Now > rows[0].Was && rows[1].Now < rows[1].Was, "bars show before and after: " + string.Join("; ", rows.Select(r => r.Name + " " + r.Text)));
        Drag(0.2); Check(Math.Abs(wood.Length - 0.2) < 1e-6, "and pushed it in: " + _b.Message); Tap(Key.Equal); Check(Math.Abs(wood.Length - 0.25) < 1e-6, "a key moves it 5 cm");
        Drag(1.6); await Wait(2); int n = wood.Ops.Count; float s = wood.Grain;
        Mouse(Eye(new(-0.3f * s, 0.945f, 0)), true); Mouse(Eye(new(0.3f * s, 0.945f, 0)), false); Check(wood.Ops.Count == n + 1 && _b.Message.StartsWith("A clean"), "then shaved it: " + _b.Message);
        _b.Sandbox = false; double was = wood.Length; Tap(Key.Equal); Check(!_b.CanPull && wood.Length == was, _b.Message); _b.Sandbox = true; Check(_b.CanPull, "the sandbox lets go of that rule"); Tap(Key.Z);
        Recipes.Round(wood, 0.015, wood.Ends.lo, wood.Ends.hi); Tap(Key.Enter); await Wait(50);
        var w = _b.Held; Check(_b.At == Station.Stump && w?.Name == "Ash staff" && w.Form.Hands == 2, "finished without a head: " + _b.Message);
        var moves = new System.Collections.Generic.List<string>();
        for (int i = 0; i < 6; i++) { Button(true); Button(false); moves.Add(_b.Doing.Name); while (_b.Swinging) await Wait(1); }
        Check(string.Join(",", moves) == "spin,thrust,sweep,spin,thrust,sweep" && w.Hits == 6, "six clicks: " + string.Join(", ", moves));
        double level = 0; for (int i = 0; i < 60; i++) _b.Practice.Earn(w.Id, true); level = _b.Practice.Level(w.Id); Check(level > 0.1, $"practised to {level:P0}");
        Tap(Key.H); await Wait(60); Check(_b.At == Station.Bench && _b.Current == w.Handle, "back on the bench");
        double lo = wood.Ends.lo, mid = (wood.Ends.lo + wood.Ends.hi) / 2; bool sawn = _b.SawAt(lo + 1.0); double now = _b.Practice.Level(w.Id);
        Check(sawn && w.Name == "Ash long club" && now < level && now > level * 0.3, _b.Message);
        Tap(Key.Z); Check(w.Name == "Ash staff" && Math.Abs(_b.Practice.Level(w.Id) - level) < 1e-4, "undo: " + _b.Message);
        string f = _b.Save(w); var back = _b.Load(f); Check(back.Name == "Ash staff" && back.Head == null && _b.At == Station.Stump, _b.Message); DirAccess.RemoveAbsolute(f); await Wait(5);
        Tap(Key.X); Check(_b.Weapons.Contains(back), _b.Message);
        // A club head on a long handle, still tied with the mouse
        var h = _b.Take(Blank.Billet, "ash"); await Wait(50); Drag(1.0); Recipes.Round(h, 0.0155, h.Ends.lo, h.Ends.hi); _b.Pick(_b.Add(Recipes.ClubHead("hickory", 5))); Tap(Key.Key3); await Wait(50);
        Mouse(new(640, 420), true); while (_b.Charge < 0.88) await Wait(1); Mouse(new(640, 420), false); Check(_b.Weapons.Any(o => o.Name == "Hickory great club"), _b.Message);
        Tap(Key.Key4); await Wait(50); Button(true); Button(false); Check(_b.Swinging, "swung in two hands: " + _b.Doing.Name); while (_b.Swinging) await Wait(1);
    }

    private async Task Bows()
    {
        Tap(Key.Key5); await Wait(50); var b = _b.Bow; Check(b != null && _b.CanPull, _b.Message);
        float z = (float)(b.Limb * 0.17) - 0.12f; Drag(1.8, z); Check(Math.Abs(b.Length - 1.8) < 0.051 && b.Kind == "longbow", "dragged a limb tip: " + _b.Message);
        for (int i = 0; i < 60; i++) _b.Practice.Earn(b.Id, true); double level = _b.Practice.Level(b.Id);
        _b.FitBow("string", "sinew"); Check(Math.Abs(level - _b.Practice.Level(b.Id) - 0.05) < 0.002, _b.Message); _b.FitBow("grip", "leather"); Check(_b.Practice.Level(b.Id) < level - 0.09, _b.Message);
        var rows = _b.Rows(); Check(rows.Count == 8 && rows[5].Now > rows[5].Was && rows[6].Now < rows[6].Was, "bars show the swap: " + string.Join("; ", rows.Where(r => r.Text.Contains('>')).Select(r => r.Name + " " + r.Text)));
        string f = _b.SaveBow(); _b.TakeBow("hickory"); Check(_b.Bow != b, "another bow"); _b.Load(f); Check(_b.Bow.Id == b.Id && _b.Bow.Write() == b.Write(), _b.Message); DirAccess.RemoveAbsolute(f); await Wait(2);
    }

    private void Aim(Vector3 at) { var r = _b.Range; Vector3 d = at - (r.Feet + new Vector3(0, r.Stance == Stance.Standing ? 1.55f : 1.0f, 0)); r.Yaw = Mathf.Atan2(-d.X, -d.Z); r.Pitch = Mathf.Atan2(d.Y, new Vector2(d.X, d.Z).Length()); }
    private async Task Shot(double draw) { Button(true); while (_b.Range.Drawing && _b.Range.Drawn < draw) await Wait(1); Button(false); while (_b.Range.Drawing) await Wait(1); for (int i = 0; i < 400 && _b.Range.Arrows.All.Any(a => a.Flying); i++) await Wait(1); }

    private async Task Shooting()
    {
        _b.TakeBow("ash"); _b.PullTo(1.05); Tap(Key.Key6); await Wait(3); var r = _b.Range; r.Arrows.Rng = new(1); Check(_b.At == Station.Range, _b.Message);
        Aim(new(-1.3f, 1.05f, -10)); await Shot(1); var a = r.Arrows.All.LastOrDefault();
        Check(a is { Flying: false } && _b.Message.StartsWith("Into the straw") && a.Node.GetParent() is StaticBody3D && Math.Abs(a.Node.GlobalTransform.Origin.Z + 10 + 0.15 - 0.74) < 0.35, "a full draw sticks in the straw: " + _b.Message);
        double gap = r.ToLocal(a.At).DistanceTo(new(-1.3f, 0.95f, -9.85f)); Check(gap < 0.45, $"{gap * 100:F0} cm from the middle at 10 m");
        double hurt = 0; r.Arrows.Hit += (x, _, on, _) => { if (on == "body") hurt = x.Damage; };
        Aim(new(1.2f, 1.35f, -15)); await Shot(1); Check(Math.Abs(hurt - 20) < 0.5, "full draw: " + _b.Message); hurt = 0; Aim(new(1.2f, 1.65f, -15)); Button(true); await Wait(1); Button(false); while (r.Drawing) await Wait(1); for (int i = 0; i < 200 && r.Arrows.All.Any(x => x.Flying); i++) await Wait(1); Check(Math.Abs(hurt - 8) < 0.5, "a tap: " + _b.Message);
        Tap(Key.T); Aim(new(1.2f, 1.35f, -15)); hurt = 0; await Shot(1); var blunt = r.Arrows.All.LastOrDefault(x => x.Kind.Id == "blunt"); Check(Math.Abs(hurt - 12) < 0.5 && (blunt == null || blunt.Node.GetParent() == r.Arrows), "a blunt hits and falls: " + _b.Message);
        // Room to draw
        Tap(Key.C); Button(true); await Wait(80); Check(r.Drawn >= 1, "a short bow draws fully when crouched"); Button(false); await Wait(3);
        Tap(Key.Key5); await Wait(3); _b.PullTo(1.8); Tap(Key.Key6); await Wait(3); Button(true); await Wait(100); Check(r.Drawn < 0.36, $"a longbow only {r.Drawn:P0} of the way"); Button(false); await Wait(3); Tap(Key.C);
        Button(true); for (int i = 0; i < 700 && r.Drawing; i++) await Wait(1); Check(!r.Drawing && r.Stamina < 0.1, "held until tired: " + _b.Message); Button(false); await Wait(200);
        // Picking up, and never more than twenty
        int before = r.Quiver["broadhead"]; r.Arrows.Clear(); for (int i = 0; i < 26; i++) r.Arrows.Fire(Bow.Arrows["broadhead"], r.ToGlobal(new(-2 + i * 0.15f, 1, -3)), new(0, -4, -9), 5);
        Check(r.Arrows.All.Count == ArrowFlock.Most, "26 loosed, 20 kept"); await Wait(90); Check(r.Arrows.All.All(x => !x.Flying), "all in the ground");
        r.Feet = new(-1, 0, -5); Tap(Key.F); int got = r.Quiver["broadhead"] - before; Check(got > 3 && r.Arrows.All.Count == 20 - got, _b.Message);
        // Break chances, on a wall of each kind
        r.Arrows.Clear(); int broke = 0; r.Arrows.Broke += _ => broke++;
        for (int k = 0; k < 20; k++) { for (int i = 0; i < 20; i++) r.Arrows.Fire(Bow.Arrows["broadhead"], r.ToGlobal(new(1.2f, 1.15f, -14)), new(0, 0, -40), 5); await Wait(6); r.Arrows.Clear(); }
        Check(broke is > 50 and < 110, $"{broke} of 400 broke in a body, about 1 in 5");
        Tap(Key.Key1); await Wait(3); Check(Input.MouseMode == Input.MouseModeEnum.Visible && _b.At == Station.Bench, "back at the bench with the mouse free");
    }
}
