using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace WeaponCrafting;

// A lane to shoot the bow from the bench: straw at 10 m, a dummy at 15, a post at 20 and a rock at 25
public partial class BowRange : Node3D
{
    public WeaponBench Bench;
    public ArrowFlock Arrows { get; private set; }
    public readonly Dictionary<string, int> Quiver = new() { ["broadhead"] = 12, ["blunt"] = 8 };
    public string ArrowId = "broadhead";
    public Stance Stance;
    public Vector3 Feet = new(0, 0, 1.5f);
    public float Yaw, Pitch;
    public double Stamina { get; private set; } = 1;
    public double Drawn { get; private set; }                // 0 to 1
    public bool Drawing { get; private set; }
    public bool Walking;                                     // set by the walk keys
    private readonly HashSet<Key> _keys = new();
    private bool _loose; private double _held, _clock, _kick; private float _eye = 1.6f, _ready, _zoom;
    private Node3D _hold; private MeshInstance3D _bow, _arrow; private readonly ArrayMesh[] _bent = new ArrayMesh[13]; private string _bentKey;
    private Label3D _pop; private Tween _popping; private Node3D _dummy; private CanvasLayer _sight;

    private const float Sighted = 10;
    private ArrowKind Kind => Bow.Arrows[ArrowId];
    private Bow It => Bench.Bow;

    public override void _Ready()
    {
        Meshes.Box(this, new(6, 0.1f, 34), new(0, -0.05f, -13), 0x7c8a5c); Solid(this, "ground", new(60, 1, 80), new(0, -0.5f, -13));
        for (int i = 1; i <= 5; i++) Meshes.Box(this, new(0.9f, 0.012f, 0.05f), new(-2.4f, 0.004f, -5 * i), 0xd9d3bf);
        Meshes.Box(this, new(2.2f, 0.02f, 0.06f), new(0, 0.005f, 0.6f), 0xd9d3bf);
        // Straw butt with painted rings
        var straw = Solid(this, "straw", new(1.3f, 1.3f, 0.3f), new(-1.3f, 0.95f, -10)); Meshes.Box(straw, new(1.3f, 1.3f, 0.3f), default, 0xcdb06a);
        foreach (var (r, c, z) in new[] { (0.52f, 0xefe8d6, 0.151f), (0.34f, 0x3f6f9a, 0.156f), (0.16f, 0xc6452f, 0.161f) }) { var d = Meshes.Log(straw, r, 0.012f, new(0, 0, z), c, 16); d.RotationDegrees = new(90, 0, 0); }
        foreach (int x in new[] { -1, 1 }) Meshes.Box(this, new(0.08f, 1.7f, 0.08f), new(-1.3f + x * 0.55f, 0.6f, -10.2f), 0x6d4f31);
        // Dummy
        AddChild(_dummy = new Node3D { Position = new(1.2f, 0, -15) });
        var body = Solid(_dummy, "body", new(0.46f, 0.72f, 0.26f), new(0, 1.15f, 0)); Meshes.Box(body, new(0.46f, 0.72f, 0.26f), default, 0x9a7a52);
        var head = Solid(_dummy, "body", new(0.24f, 0.28f, 0.24f), new(0, 1.68f, 0)); Meshes.Box(head, new(0.24f, 0.28f, 0.24f), default, 0xb08d62);
        Meshes.Box(_dummy, new(1.2f, 0.1f, 0.1f), new(0, 1.36f, 0), 0x6d4f31); Meshes.Box(_dummy, new(0.1f, 0.9f, 0.1f), new(0, 0.42f, 0), 0x6d4f31);
        // Post and rock
        var post = Solid(this, "wood", new(0.5f, 2.4f, 0.5f), new(-0.9f, 1.2f, -20)); Meshes.Log(post, 0.29f, 2.4f, default, 0x6b5138, 9);
        var rock = Solid(this, "stone", new(1.5f, 1.1f, 1.0f), new(1.6f, 0.5f, -25)); rock.AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.85f, Height = 1.3f, RadialSegments = 8, Rings = 4 }, MaterialOverride = new StandardMaterial3D { AlbedoColor = Meshes.Rgb(0x86827c), Roughness = 0.95f } });
        Meshes.Box(this, new(6, 2.6f, 0.2f), new(0, 1.3f, -30), 0x8f7a55); Solid(this, "straw", new(6, 2.6f, 0.2f), new(0, 1.3f, -30));

        AddChild(Arrows = new ArrowFlock { Name = "Arrows" });
        Arrows.Hit += Landed; Arrows.Broke += _ => { Bench.Message += " The arrow broke."; Bench.Hear("arrow_break"); };
        AddChild(_hold = new Node3D { Name = "Held", Visible = false }); _hold.AddChild(_bow = new MeshInstance3D()); _hold.AddChild(_arrow = new MeshInstance3D());
        foreach (var m in new[] { _bow, _arrow }) m.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
        AddChild(_pop = new Label3D { Visible = false, TopLevel = true, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, FixedSize = true, PixelSize = 0.0011f, FontSize = 44, OutlineSize = 12, NoDepthTest = true });
        AddChild(_sight = new CanvasLayer { Visible = false, Layer = 0 });
        foreach (var (px, c) in new[] { (8, new Color(0, 0, 0, 0.6f)), (4, Colors.White) }) { var dot = new ColorRect { Color = c, MouseFilter = Control.MouseFilterEnum.Ignore }; _sight.AddChild(dot); dot.SetAnchorsPreset(Control.LayoutPreset.Center); dot.OffsetLeft = dot.OffsetTop = -px / 2; dot.OffsetRight = dot.OffsetBottom = px / 2; }
    }

    private static StaticBody3D Solid(Node to, string surface, Vector3 size, Vector3 at)
    {
        var b = new StaticBody3D { Position = at }; b.SetMeta("surface", surface); b.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } }); to.AddChild(b); return b;
    }

    public void Enter()
    {
        _hold.Visible = _sight.Visible = true; Drop(); Input.MouseMode = Input.MouseModeEnum.Captured;
        Bench.Camera.Fov = 62; Bench.Message = $"{It.Name}. Hold to draw, let go to loose. A tap is a quick shot.";
    }

    public void Leave() { _hold.Visible = _sight.Visible = false; Drop(); _keys.Clear(); Input.MouseMode = Input.MouseModeEnum.Visible; Bench.Keep(); }
    public override void _ExitTree() { if (Input.MouseMode == Input.MouseModeEnum.Captured) Input.MouseMode = Input.MouseModeEnum.Visible; }
    private void Drop() { Drawing = _loose = false; Drawn = _held = 0; }

    public bool Handle(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion m: Yaw -= m.Relative.X * 0.0022f; Pitch = Math.Clamp(Pitch - m.Relative.Y * 0.0022f, -1.2f, 1.2f); return true;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b: if (b.Pressed) StartDraw(); else Release(); return true;
            case InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }: if (Drawing) { Drop(); Bench.Message = "Eased the string back."; } return true;
            case InputEventMouseButton: return true;
            case InputEventKey k:
                switch (k.PhysicalKeycode)
                {
                    case Key.W or Key.A or Key.S or Key.D: if (k.Pressed) _keys.Add(k.PhysicalKeycode); else _keys.Remove(k.PhysicalKeycode); return true;
                    case Key.C: if (k.Pressed && !k.Echo) { Stance = Stance == Stance.Standing ? Stance.Crouched : Stance.Standing; Bench.Message = Stance == Stance.Standing ? "Standing." : It.CanDraw(Stance) ? "Crouched. A short bow still draws all the way." : $"Crouched. A {It.Kind} only has room for a quick shot."; } return true;
                    case Key.T: if (k.Pressed && !k.Echo) { ArrowId = ArrowId == "broadhead" ? "blunt" : "broadhead"; Bench.Message = $"{Kind.Name}, {Quiver[ArrowId]} left."; } return true;
                    case Key.F: if (k.Pressed && !k.Echo) PickUp(); return true;
                    case Key.R: if (k.Pressed && !k.Echo && Bench.Sandbox) { Quiver["broadhead"] = 12; Quiver["blunt"] = 8; Arrows.Clear(); Bench.Message = "A fresh quiver."; } return true;
                }
                return false;
        }
        return false;
    }

    public bool StartDraw()
    {
        if (It.Broken) { Bench.Message = "The string has worn through. Fit a new one at the bow bench."; return false; }
        if (Quiver[ArrowId] <= 0) { Bench.Message = $"No {Kind.Name.ToLowerInvariant()} arrows left. Walk up to one and press F."; return false; }
        if (Drawing) return false;
        Bench.Hear("bow_draw");
        Drawing = true; _loose = false; _held = 0; return true;
    }
    public void Release() { if (Drawing) _loose = true; }

    public int PickUp()
    {
        var got = Arrows.PickNear(ToGlobal(Feet + new Vector3(0, 0.9f, 0)), 1.9f);
        foreach (var k in got) Quiver[k.Id]++;
        if (got.Count > 0) Bench.Hear("arrow_nock");
        Bench.Message = got.Count == 0 ? "No arrows in reach." : $"Picked up {got.Count}. {Quiver["broadhead"]} broadhead, {Quiver["blunt"]} blunt.";
        return got.Count;
    }

    public override void _Process(double dt)
    {
        if (Bench == null || Bench.At != Station.Range || It == null) return;
        _clock += dt; _kick = Math.Max(0, _kick - dt * 2.2);
        var s = It.Measure();
        // Walking
        Vector3 go = new((_keys.Contains(Key.D) ? 1 : 0) - (_keys.Contains(Key.A) ? 1 : 0), 0, (_keys.Contains(Key.S) ? 1 : 0) - (_keys.Contains(Key.W) ? 1 : 0)); Walking = go != Vector3.Zero;
        if (Walking) { Feet += go.Normalized().Rotated(Vector3.Up, Yaw) * (float)dt * (Stance == Stance.Standing ? 3.4f : 1.6f); Feet = new(Math.Clamp(Feet.X, -2.8f, 2.8f), 0, Math.Clamp(Feet.Z, -28, 3)); }
        _eye = Mathf.MoveToward(_eye, Stance == Stance.Standing ? 1.6f : 1.05f, (float)dt * 3);
        // Drawing: a quick shot first, then on to a full draw if there is room for one
        if (Drawing)
        {
            double before = Drawn, full = It.CanDraw(Stance) ? 1 : 0.35; _held += dt;
            _kick = 0; Drawn = Math.Min(full, _held < s.QuickTime ? 0.35 * _held / s.QuickTime : 0.35 + 0.65 * (_held - s.QuickTime) / (s.DrawTime - s.QuickTime));
            if (_loose) Drawn = Math.Min(Drawn, Math.Max(0.35, before));
            if (_loose && _held >= s.QuickTime) Shoot();
            else if (Drawn >= 1) { Stamina -= dt / s.Hold; if (Stamina <= 0) { Stamina = 0; Drop(); Bench.Message = "Too tired to hold it. The string went back."; } }
        }
        else { Drawn = Math.Max(0, Drawn - dt * 12); Stamina = Math.Min(1, Stamina + dt / 3); }
        // Sway grows as the arm tires and shrinks as the bow gets familiar
        float sway = (float)(Mathf.DegToRad(s.Sway) * Drawn * (1.4 - 0.8 * Bench.Practice.Level(It.Id)) * (1 + 2 * (1 - Stamina)) * (Walking ? 2.5 : 1));
        float t = (float)_clock; var look = new Basis(Vector3.Up, Yaw + sway * (Mathf.Sin(t * 1.7f) + 0.5f * Mathf.Sin(t * 4.1f)) * 0.66f) * new Basis(Vector3.Right, Pitch + sway * (Mathf.Sin(t * 2.3f + 1) + 0.5f * Mathf.Sin(t * 3.7f)) * 0.66f);
        Bench.Camera.GlobalTransform = new(look, ToGlobal(Feet + new Vector3(0, _eye, 0)));
        // The bow comes up and the eye narrows as it is drawn
        _ready = Mathf.MoveToward(_ready, Drawing || _kick > 0 ? 1 : 0, (float)dt * 5); Bench.Camera.Fov = Mathf.Lerp(60, 34, Mathf.SmoothStep(0, 1, _zoom = Mathf.MoveToward(_zoom, Drawing || _kick > 0 ? (float)Math.Max(Drawn, _kick) : 0, (float)dt * 2.5f)));
        // Bow in hand. The bent shapes are kept, so drawing builds nothing after the first time.
        string key = $"{It.Id}{It.Length}{It.StringId}{It.GripId}"; if (key != _bentKey) { _bentKey = key; Array.Clear(_bent); }
        int n = (int)Math.Round(Drawn * 12); _bow.Mesh = _bent[n] ??= Meshes.Bake(BowMesh.Build(It, n / 12.0));
        _hold.GlobalTransform = Bench.Camera.GlobalTransform * new Transform3D(Basis.FromEuler(new Vector3(0, 0, -0.30f)), new Vector3(0.36f, -0.30f, -0.80f).Lerp(new(0.15f, -0.13f, -0.80f), _ready) + new Vector3(0, 0, (float)_kick * 0.03f));
        _arrow.Visible = Quiver[ArrowId] > 0 && _kick <= 0 && !It.Broken; _arrow.Mesh = ArrowFlock.Mesh(Kind); _arrow.Position = new(0.012f, 0.012f, (float)BowMesh.NockAt(It, n / 12.0));
        Bench.Showing(Drawn);
    }

    private void Shoot()
    {
        var (speed, damage) = It.Loose(Drawn, Kind); var c = Bench.Camera.GlobalTransform; Vector3 ahead = -c.Basis.Z, from = c.Origin + ahead * 0.35f - c.Basis.Y * 0.05f;
        Arrows.Fire(Kind, from, ahead * (float)speed + Vector3.Up * (Arrows.Gravity * Sighted / (float)speed / 2), damage);     // on the dot at ten metres
        Bench.Hear("bow_shot");
        Quiver[ArrowId]--; It.Shots++; Stamina = Math.Max(0, Stamina - 0.06); _kick = 1; Drawing = _loose = false; _held = 0; Drawn = 0;
        if (It.Broken) Bench.Message = "The string wore through on that shot.";
    }

    private void Landed(ArrowFlock.Arrow a, Node3D on, string surface, Vector3 at)
    {
        Bench.Hear(surface switch { "wood" when a.Kind.Sticks => "stick_wood", "body" or "straw" => "arrow_straw", _ => "arrow_stone" });
        bool good = surface is "body" or "straw" or "wood"; Bench.Practice.Earn(It.Id, good);
        float far = at.DistanceTo(ToGlobal(Feet + new Vector3(0, _eye, 0)));
        Bench.Message = surface switch { "body" => $"Hit the dummy for {a.Damage:F0} at {far:F0} m.", "straw" => $"Into the straw at {far:F0} m.", "wood" => a.Kind.Sticks ? $"Stuck in the post at {far:F0} m." : "It bounced off the post.", "stone" => "It glanced off the rock.", _ => $"In the ground at {far:F0} m." };
        if (surface != "body") return;
        _pop.Text = $"{a.Damage:F0}" + (a.Kind.Stagger > 0 ? "  staggered" : ""); _pop.GlobalPosition = at + new Vector3(0, 0.25f, 0); _pop.Visible = true;
        _popping?.Kill(); _popping = CreateTween(); float lean = a.Kind.Stagger > 0 ? 0.5f : 0.12f; Vector3 up = at + new Vector3(0, 0.75f, 0);
        _popping.TweenProperty(_dummy, "rotation:x", -lean, 0.07); _popping.Parallel().TweenProperty(_pop, "global_position", up, 0.8);
        _popping.TweenProperty(_dummy, "rotation:x", 0, 0.5).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out); _popping.TweenCallback(Callable.From(() => _pop.Visible = false));
    }
}
