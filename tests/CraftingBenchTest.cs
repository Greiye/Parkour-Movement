using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

namespace WeaponCrafting;

// Plays the bench through real mouse and key events
public partial class CraftingBenchTest : Node
{
    private WeaponBench _b; private int _bad;
    private void Check(bool ok, string what) { if (!ok) _bad++; GD.Print((ok ? "ok    " : "FAIL  ") + what); }
    private async Task Wait(int frames) { for (int i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
    private void Mouse(Vector2 at, bool? down = null)
    {
        GetViewport().PushInput(new InputEventMouseMotion { Position = at, GlobalPosition = at }, true);
        if (down is { } d) GetViewport().PushInput(new InputEventMouseButton { Position = at, GlobalPosition = at, ButtonIndex = MouseButton.Left, Pressed = d }, true);
    }
    private void Tap(Key k) => GetViewport().PushInput(new InputEventKey { PhysicalKeycode = k, Pressed = true });
    private Vector2 Eye(Vector3 p) => _b.Camera.UnprojectPosition(p);

    public override async void _Ready()
    {
        // Without a window the view is 64 pixels across. Give it the game's own size
        GetWindow().ContentScaleSize = new(1152, 648); GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        try { await Play(); } catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    private async Task Play()
    {
        AddChild(_b = new WeaponBench { Folder = "user://test_weapons" }); await Wait(3);
        var wood = _b.Take(Blank.Billet, "ash"); await Wait(50);
        Mouse(Eye(new(-0.1f, 0.945f, 0)), true); Mouse(Eye(new(0.1f, 0.945f, 0))); Mouse(Eye(new(0.1f, 0.945f, 0)), false);
        Check(wood.Ops.Count == 0 && _b.Message.Contains("sharp"), "no shaving without something sharp: " + _b.Message);
        var flake = _b.Take(Blank.Flake, "flint"); await Wait(50);

        // Knap with the mouse: hold until the mark, then let go
        double mass = flake.Mass; int n = flake.Ops.Count;
        double edge = flake.Reach(0.01, 0);
        var at = Eye(new Vector3(-2.1f + 0.01f, 0.042f, 0.15f + (float)edge - 0.002f));
        Mouse(at); await Wait(2);
        Check(_b.Need > 0.05, $"hovering the edge shows the force needed ({_b.Need:F2})");
        Mouse(at, true); while (_b.Charge < _b.Need) await Wait(1); Mouse(at, false); await Wait(2);
        Check(flake.Ops.Count == n + 1 && flake.Mass < mass && _b.Message.StartsWith("A clean flake"), "held and released: " + _b.Message);
        Tap(Key.Z); Check(flake.Ops.Count == n && flake.Mass == mass, "undo puts the flake back");
        Mouse(at, true); await Wait(1); Mouse(at, false); Check(_b.Message.StartsWith("Too soft"), "a light tap: " + _b.Message);

        // Shave with the mouse
        _b.Pick(wood); await Wait(50);
        double w0 = wood.Mass; bool right = wood.Grain > 0;
        Vector2 a = Eye(new(right ? -0.1f : 0.1f, 0.945f, 0)), c = Eye(new(right ? 0.1f : -0.1f, 0.945f, 0));
        Mouse(a, true); Mouse(c); Mouse(c, false);
        Check(wood.Mass < w0 && _b.Message.StartsWith("A clean shaving"), "dragged along the wood: " + _b.Message);
        Mouse(c, true); Mouse(a); Mouse(a, false); Check(_b.Message.StartsWith("Against"), "dragged the other way: " + _b.Message);
        Mouse(Eye(new(-0.19f, 0.945f, 0))); Tap(Key.S); Check(Math.Abs(wood.Ends.hi - wood.Ends.lo - 0.12) < 0.02, _b.Message);

        // Bind, use, repair
        Recipes.Round(wood, 0.0135, wood.Ends.lo, wood.Ends.hi); Recipes.Edge(flake, new Random(2), 2);
        Tap(Key.Key3); await Wait(50);
        var mid = GetViewport().GetVisibleRect().Size * new Vector2(0.5f, 0.583f);
        Mouse(mid, true); while (_b.Charge < 0.99) await Wait(1); Mouse(mid, false); Check(_b.Weapons.Count == 0 && _b.Message.Contains("snapped"), "pulled too hard: " + _b.Message);
        Mouse(mid, true); while (_b.Charge < 0.9) await Wait(1); Mouse(mid, false); Check(_b.Weapons.Count == 1, "tied: " + _b.Message);
        var knife = _b.Weapons[0];
        Tap(Key.Key4); await Wait(50);
        double keen = knife.Measure().Sharpness;
        for (int i = 0; i < 6; i++) { Mouse(mid, true); Mouse(mid, false); while (_b.Swinging) await Wait(1); }
        Check(knife.Hits == 6 && knife.Measure().Sharpness < keen, $"six blows dull it: {keen:F2} to {knife.Measure().Sharpness:F2}");
        Tap(Key.F5); string file = _b.Saved().FirstOrDefault(f => f.Contains(knife.Id)); Check(file != null, _b.Message);
        var back = _b.Load(file); Check(back != null && back.Hits == 6 && Math.Abs(back.Measure().Mass - knife.Measure().Mass) < 1e-9, _b.Message);
        Tap(Key.H); await Wait(50); Check(_b.At == Station.Mat && _b.Current == back.Head, "the head goes back to the mat");
        double was = back.Measure().Sharpness; Recipes.Edge(back.Head, new Random(5)); Check(back.Measure().Sharpness > was, "and comes back sharp");
        _b.Hold(back); await Wait(50); Tap(Key.X); await Wait(2);
        Check(_b.Weapons.Count == 0 && _b.Parts.Count == 2, _b.Message);
        DirAccess.RemoveAbsolute(file);
        await Wait(60);
    }
}
