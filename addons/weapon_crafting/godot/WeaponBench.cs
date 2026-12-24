using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace WeaponCrafting;

public enum Station { Bench, Mat, Bind, Stump, Bow, Range }

// The workshop: a bench for wood and bows, a mat for stone, a place to bind, a stump and a range to test on.
// Drop the node in a scene. Everything a player can do is also a public method, so another game can drive it.
public partial class WeaponBench : Node3D
{
    [Export] public bool Sandbox = true;                 // undo and the target outline
    [Export] public string Folder = "user://weapons";
    [Signal] public delegate void WeaponFinishedEventHandler(string json);
    [Signal] public delegate void StruckEventHandler(string result);

    public Station At { get; private set; } = Station.Bench;
    public event Action<string> Heard;      // a sound for the host to play: "whittle", "wood_tear", "saw", "flake", "stone_snap", "peck", "bind", "bench_put", "stump", "handle_snap", "stretch", and for bows "bow_draw", "bow_shot", "arrow_nock", "stick_wood", "arrow_stone", "arrow_straw", "arrow_break"
    internal void Hear(string sound) => Heard?.Invoke(sound);
    public readonly List<Part> Parts = new();
    public readonly List<Weapon> Weapons = new();
    public Part Current { get; private set; }            // what is on the bench or mat
    public Weapon Held { get; private set; }
    public Part Handle, Head;                            // picked for binding
    public string WrapId = "leather";
    public string Message = "Take a blank from the shelf.";
    public bool Antler;                                  // antler tine for small careful flakes, hammerstone for the rest
    public double Angle = 24, Charge;                    // knapping
    public int Face { get; private set; } = 1;
    public int Side { get; private set; } = 1;
    public double Roll { get; private set; }
    public bool Outline = true;
    public BenchPad Pad;                                 // while a gamepad is used: the help line then names its buttons
    public Camera3D Camera { get; private set; }
    public Random Rng = new(7);
    private int _seed = 10;

    private static readonly Vector3 BenchTop = new(0, 0.90f, 0), MatTop = new(-2.1f, 0.03f, 0.15f), StumpTop = new(3.0f, 0.55f, 0);
    private MeshInstance3D _piece, _mark, _guide, _loose;
    private Node3D _shoulder, _chips;
    private MeshInstance3D _inHand;
    private BenchPanel _panel;
    private bool _dirty = true, _down;
    private double _dragFrom, _dragPhi, _peckWait, _swing = -1;
    private V3? _hover;
    private Tween _move;

    public override void _Ready()
    {
        Room();
        AddChild(_piece = new MeshInstance3D { Name = "Piece" });
        _piece.AddChild(_guide = new MeshInstance3D { Name = "Outline" });
        _piece.AddChild(_mark = new MeshInstance3D { Name = "Mark" });
        AddChild(_shoulder = new Node3D { Name = "Shoulder" });
        _shoulder.AddChild(_inHand = new MeshInstance3D { Name = "InHand" });
        AddChild(_chips = new Node3D { Name = "Chips" });
        AddChild(Camera = new Camera3D { Fov = 38, Near = 0.02f, Current = true });
        Stretchy();
        AddChild(_panel = new BenchPanel(this));
        Go(Station.Bench, true);
    }

    private void Room()
    {
        AddChild(new WorldEnvironment { Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new Color("aebcc2"), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new Color("c9d4dc"), AmbientLightEnergy = 0.42f } });
        AddChild(new DirectionalLight3D { RotationDegrees = new(-52, -38, 0), LightEnergy = 0.72f, LightColor = new Color("fff0d8"), ShadowEnabled = true, DirectionalShadowMaxDistance = 8 });
        Meshes.Box(this, new(9, 0.1f, 6), new(0, -0.05f, 0), 0x7c8a5c);
        // Bench: 1.5 x 0.8 m with the work surface at 0.9 m, the same as the workbench in BuildingModule
        for (int i = 0; i < 4; i++) Meshes.Box(this, new(1.5f, 0.06f, 0.195f), new(0, 0.87f, -0.3f + i * 0.2f), i % 2 == 0 ? 0x7a5a3a : 0x725335);
        foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 }) Meshes.Box(this, new(0.09f, 0.84f, 0.09f), new(x * 0.66f, 0.42f, z * 0.32f), 0x6d4f31);
        Meshes.Box(this, new(1.3f, 0.07f, 0.05f), new(0, 0.25f, -0.32f), 0x6d4f31);
        // Mat: hide on the ground with a stone anvil at its edge
        Meshes.Box(this, new(1.15f, 0.02f, 0.85f), new(-2.1f, 0.01f, 0.15f), 0xa8875a, 4);
        Meshes.Box(this, new(1.0f, 0.022f, 0.7f), new(-2.1f, 0.011f, 0.15f), 0xb99a6b, 4);
        Meshes.Log(this, 0.13f, 0.1f, new(-2.55f, 0.05f, -0.18f), 0x7f7d78, 7);
        // Stump
        Meshes.Log(this, 0.24f, 0.55f, new(3.0f, 0.275f, 0), 0x6b5138, 11);
        Meshes.Log(this, 0.215f, 0.004f, new(3.0f, 0.551f, 0), 0xc9a873, 11);
        // Shelf
        foreach (float y in new[] { 0.75f, 1.2f, 1.65f }) Meshes.Box(this, new(1.7f, 0.04f, 0.3f), new(0, y, -1.35f), 0x85613c);
        foreach (int x in new[] { -1, 1 }) Meshes.Box(this, new(0.05f, 1.8f, 0.3f), new(x * 0.85f, 0.9f, -1.35f), 0x6d4f31);
        for (int i = 0; i < 5; i++) Meshes.Box(this, new(0.62f, 0.046f, 0.046f), new(-0.35f + 0.02f * i, 1.245f + (i / 3) * 0.047f, -1.42f + (i % 3) * 0.06f), i % 2 == 0 ? 0x8a7355 : 0x6f5238, 2 * i - 3);
        for (int i = 0; i < 4; i++) Meshes.Log(this, 0.05f, 0.1f, new(0.35f + i * 0.12f, 1.27f, -1.35f), 0x8a7355, 8);
        for (int i = 0; i < 6; i++) Meshes.Box(this, new(0.12f, 0.05f, 0.09f), new(-0.6f + i * 0.21f, 0.795f, -1.35f), i % 2 == 0 ? 0x86827c : 0x6a6f75, i * 31);
    }

    // ---- Moving about ----
    public void Go(Station s, bool now = false)
    {
        Leave(s); At = s; _down = false; Charge = 0; _hover = null;
        // Closer for a knife than for a club
        double span = Handle != null && (Head != null || Handle.WeaponId != null) ? Weapon.Preview(Handle, Head).Measure().Length : 0.5; float near = (float)Math.Clamp(span * 2.2, 0.6, Math.Max(1.5, span * 1.75)), over = (float)Math.Max(0, span - 0.75);
        (Vector3 from, Vector3 to) = s switch
        {
            Station.Bench or Station.Bow => Overlook(),
            Station.Mat => (new Vector3(-2.1f, 0.25f, 0.29f), MatTop + new Vector3(0, 0.005f, 0.004f)),
            Station.Bind => (BenchTop + new Vector3(0.05f, 0.42f, 0.55f) * near + new Vector3(0.03f * near, 0, 0), BenchTop + new Vector3(0.03f * near, 0.02f, 0.01f)),
            _ => (StumpTop + new Vector3(0, 0.16f, 0.30f) + new Vector3(1.25f, 0.45f, 0.75f) * (Math.Clamp(near * 0.85f, 0.72f, 1.1f) + over * 0.95f), StumpTop + new Vector3(0, 0.15f + over * 0.1f, 0.34f + over * 0.45f)),
        };
        // Flakes are small, so the view leans in
        if (s == Station.Bench && Current?.Blank == Blank.ClubBlock) from = new(0, 1.16f, 0.27f);
        var aim = new Transform3D(Basis.Identity, from).LookingAt(to, Vector3.Up);
        _move?.Kill();
        if (s == Station.Range) { _dirty = true; return; }      // the archer carries the camera
        if (now || !IsInsideTree()) Camera.Transform = aim;
        else { _move = CreateTween().SetTrans(Tween.TransitionType.Cubic); _move.TweenProperty(Camera, "transform", aim, 0.6); }
        _dirty = true;
    }

    // ---- The shelf ----
    public Part Take(Blank blank, string material) => Pick(Add(new Part(blank, material, ++_seed)));
    public Part Add(Part p) { Parts.Add(p); return p; }

    public Part Pick(Part p)
    {
        if (Current != p) { _wasStats = null; Hear("bench_put"); }
        Current = p; Held = Weapons.FirstOrDefault(w => w.Head == p || w.Handle == p) ?? Held; Roll = 0; Face = Side = 1;
        if (p.Blank == Blank.Billet) Handle = p; else Head = p;
        Go(p.Material.Stone ? Station.Mat : Station.Bench);
        Message = p.Ops.Count > 0 ? "Back to work on it." : p.Blank switch
        {
            Blank.Billet => "Drag an end to pull it to length. Then shave it round, about 30 mm.",
            Blank.ClubBlock => "Whittle a neck near the left end, so the binding has something to hold.",
            Blank.Flake => "Work both faces of each edge. Small, firm strikes near the edge.",
            _ => "Tap a groove around the middle.",
        };
        return p;
    }

    public void Hold(Weapon w) { Held = w; Handle = w.Handle; Head = w.Head; Message = $"{w.Name} in hand."; Hear("bench_put"); Go(Station.Stump); }

    public void Drop(Part p) { Parts.Remove(p); if (Current == p) Current = null; if (Handle == p) Handle = null; if (Head == p) Head = null; _dirty = true; }

    // The sharpest thing you own does the whittling
    public double Keen => Parts.Where(p => p.Blank == Blank.Flake).Select(p => p.Sharpness).Concat(Weapons.Where(w => !w.HeadOff).Select(w => w.Measure().Sharpness)).DefaultIfEmpty(0).Max();

    // ---- Wood ----
    public double Pressure = 0.5;

    public double Stroke(double from, double to, double phi, double? pressure = null)
    {
        if (Current == null || Current.Material.Stone) return 0;
        double keen = Keen;
        if (keen < 0.03) { Message = "You need something sharp first. Take a flint flake."; return 0; }
        double off = Tools.Shave(Current, from, to, phi, pressure ?? Pressure, keen, out bool torn);
        if (off <= 0) return 0;
        if (Current.Ops.Count == 1) Go(At);     // the length is settled, so lean in to carve
        Hear(torn ? "wood_tear" : "whittle");
        Message = torn ? "Against the grain, so it tore. Stroke the other way." : $"A clean shaving, {off * Current.Material.Density * 1000:F1} g.";
        Chip(At == Station.Bench ? BenchTop : MatTop, Current.Material.Cut, 1, new((float)Math.Abs(to - from) * 0.35f, 0.0015f, 0.012f), (float)((from + to) / 2));
        _dirty = true;
        return off;
    }

    public bool SawAt(double y)
    {
        if (Current == null || Current.Material.Stone) return false;
        bool done = Tools.Saw(Current, y) > 0;
        if (done) { Hear("saw"); Message = $"Sawn to {(Current.Ends.hi - Current.Ends.lo) * 100:F0} cm."; _dirty = true; Refit(Current); }
        return done;
    }

    public void Turn(double by) { Roll = (Roll + by) % Math.Tau; _dirty = true; }

    // ---- Stone ----
    public void Flip() { Face = -Face; _dirty = true; }
    public void OtherEdge() { Side = -Side; _dirty = true; }

    public Strike Blow(double y, double bite, double force)
    {
        double was = Current.Mass;
        var s = Tools.Knap(Current, y, Side, Face, bite, Angle, force, Antler, Rng);
        double off = (was - Current.Mass) * 1000;
        Hear(s is Strike.Snap or Strike.Plunge ? "stone_snap" : s is Strike.Feather ? "flake" : "peck");
        Message = s switch
        {
            Strike.Feather => $"A clean flake, {off:F1} g.",
            Strike.Step => "Too soft. The flake broke off short and left a ledge.",
            Strike.Crush => "Too steep. The edge crushed.",
            Strike.Plunge => $"Too hard. It took {off:F1} g off the face.",
            _ => $"It snapped. {(Current.Ends.hi - Current.Ends.lo) * 1000:F0} mm is left.",
        };
        int n = s == Strike.Snap ? 4 : s == Strike.Plunge ? 3 : 1;
        Chip(MatTop, Current.Material.Cut, n, new(0.012f, 0.002f, 0.009f + 0.002f * n), (float)(y * Side * Face));
        _dirty = true;
        return s;
    }

    public double PeckAt(double y, double phi)
    {
        double off = Tools.Peck(Current, y, phi);
        Hear("peck");
        Message = $"Groove {Current.Groove * 1000:F1} mm deep. Aim for 4.";
        _dirty = true;
        return off;
    }

    public bool Undo() { bool ok = Sandbox && Current != null && Current.Undo(); if (ok) { Message = "Took back one stroke."; _dirty = true; Refit(Current); } return ok; }

    // ---- Binding ----
    public Weapon Bind(double pull)
    {
        var w = Weapon.Assemble(Handle, Head, WrapId, pull, () => Guid.NewGuid().ToString("N")[..12], out string why);
        if (w == null) { Message = why; return null; }
        Hear("bind");
        Parts.Remove(Handle); Parts.Remove(Head); Weapons.RemoveAll(o => o.Id == w.Id);
        Weapons.Add(w); Held = w; Current = null; Know(w);
        Message = $"{w.Name} bound. " + (pull < 0.6 ? "It is loose already, so pull harder next time." : Weapon.Advice(w.Handle, w.Head) ?? "Try it on the stump.");
        _dirty = true;
        EmitSignal(SignalName.WeaponFinished, WeaponFile.Write(w));
        return w;
    }

    public bool Retighten()
    {
        if (Held == null) return false;
        bool ok = Held.Retighten();
        if (ok) Hear("bind");
        Message = ok ? $"Tight again, to {Held.Tension * 100:F0}%. The {Held.Wrap.Name.ToLowerInvariant()} has stretched a little." : Held.HeadOff || Held.Snapped ? "Take it apart and bind it again." : Held.MaxTension < 0.5 ? "This binding is worn out. Take it apart and use a new one." : "It is as tight as it goes.";
        _dirty = true;
        return ok;
    }

    public void TakeApart()
    {
        if (Held == null) return;
        if (Held.Head == null) { Message = "There is nothing tied to it."; return; }
        var (h, d) = Held.TakeApart();
        Hear("bench_put");
        Weapons.Remove(Held);
        if (h.Crack < 1) { Parts.Add(h); Handle = h; } else Handle = null;
        Parts.Add(d); Head = d; Held = null;
        if (IsInstanceValid(_loose)) { _loose.QueueFree(); _loose = null; }
        Message = h.Crack < 1 ? "Apart. Both pieces are on the shelf." : "The broken handle is firewood. The head is on the shelf.";
        Go(Station.Bind);
    }

    // Puts the held weapon's head back on the mat or bench without untying it
    public void WorkHead() { if (Held != null && !Held.HeadOff && !(Held.Head == null && Held.Snapped)) { var w = Held; Pick(w.Head ?? w.Handle); Held = w; } }

    // ---- Using it ----
    public bool Swinging => _swing >= 0;
    public void Swing() { if (Held != null && _swing < 0 && At == Station.Stump) { _swing = 0; _turn++; } }

    private void Land()
    {
        var hit = Held.Strike(1); Practice.Earn(Held.Id, hit != Hit.Useless);
        Hear(hit is Hit.Snapped or Hit.HeadOff ? "handle_snap" : "stump");
        Message = hit switch
        {
            Hit.HeadOff => "The binding gave out and the head flew off.",
            Hit.Snapped => "The handle snapped at its thinnest place.",
            Hit.Loose => "The head is working loose. Tighten it soon.",
            Hit.Useless => "It is broken. Take it apart to save what is left.",
            _ when Held.Head == null => $"A solid {Doing.Name}.",
            _ => Held.Kind == WeaponKind.Knife && Held.Measure().Sharpness < 0.35 ? "The edge is dull. Flake it again on the mat." : "A solid hit.",
        };
        if (hit == Hit.HeadOff) Fly();
        else Chip(StumpTop, 0xd9b983, 2, new(0.02f, 0.004f, 0.008f), 0);
        EmitSignal(SignalName.Struck, hit.ToString());
        _dirty = true;
    }

    private void Fly()
    {
        AddChild(_loose = new MeshInstance3D { Mesh = Meshes.Bake(GameMesh.Build(Held.Head)), Name = "LooseHead" });
        Vector3 a = StumpTop + new Vector3(0, 0.06f, 0), b = new(3.3f, 0.06f, -0.75f);
        _loose.Position = a;
        var t = CreateTween().SetParallel();
        t.TweenMethod(Callable.From<float>(k => { if (IsInstanceValid(_loose)) _loose.Position = a.Lerp(b, k) + Vector3.Up * 0.55f * 4 * k * (1 - k); }), 0f, 1f, 0.8);
        t.TweenProperty(_loose, "rotation", new Vector3(7.4f, 2.1f, 1.57f), 0.8);
    }

    private void Chip(Vector3 around, int rgb, int count, Vector3 size, float x)
    {
        for (int i = 0; i < count; i++)
        {
            if (_chips.GetChildCount() > 90) _chips.GetChild(0).Free();
            float R() => (float)Rng.NextDouble();
            var c = Meshes.Box(_chips, size * (0.7f + 0.6f * R()), around + new Vector3(x, 0.03f, 0.02f), rgb);
            Vector3 a = c.Position, b = around + new Vector3(x + (R() - 0.5f) * 0.12f, 0.002f, 0.06f + R() * 0.09f);
            if (around == StumpTop) b = new Vector3(around.X + (R() - 0.5f) * 0.9f, 0.004f, 0.28f + R() * 0.4f);
            float h = 0.03f + 0.04f * R();
            var t = CreateTween().SetParallel();
            t.TweenMethod(Callable.From<float>(k => { if (IsInstanceValid(c)) c.Position = a.Lerp(b, k) + Vector3.Up * h * 4 * k * (1 - k); }), 0f, 1f, 0.35);
            t.TweenProperty(c, "rotation", new Vector3(0, R() * 6, 0), 0.35);
        }
    }

    // ---- Saving ----
    public string Save(Weapon w)
    {
        string path = Write(Folder, w);
        Message = path == null ? "Could not save the weapon file." : $"Saved {w.Name}.";
        return path;
    }

    // Null when it can't be written
    public static string Write(string folder, Weapon w) => Store(folder, w.Id + Ending, WeaponFile.Write(w));
    public const string Ending = ".weapon.json", BowEnding = ".bow.json";

    public static string Store(string folder, string name, string json)
    {
        DirAccess.MakeDirRecursiveAbsolute(folder);
        string path = $"{folder}/{name}";
        using var f = FileAccess.Open(path, FileAccess.ModeFlags.Write);
        if (f == null) return null;
        f.StoreString(json);
        return path;
    }

    public Weapon Load(string path)
    {
        try
        {
            string json = FileAccess.GetFileAsString(path);
            if ((string)System.Text.Json.Nodes.JsonNode.Parse(json)["kind"] == "Bow") { var b = WeaponCrafting.Bow.Read(json); Own(b); TakeBow(b, false); Message = $"Loaded {Bow.Name}."; return null; }
            var w = WeaponFile.Read(json);
            Weapons.RemoveAll(o => o.Id == w.Id); Weapons.Add(w); Know(w);
            Hold(w); Message = $"Loaded {w.Name}.";
            return w;
        }
        catch (Exception e) { Message = "Could not read that weapon file."; GD.PushWarning(path + ": " + e.Message); return null; }
    }

    public IEnumerable<string> Saved() => Newest(Folder, int.MaxValue);

    // The weapon files last written, newest first
    public static IEnumerable<string> Newest(string folder, int most, string ending = Ending) => DirAccess.DirExistsAbsolute(folder)
        ? DirAccess.GetFilesAt(folder).Where(f => f.EndsWith(ending)).Select(f => folder + "/" + f).OrderByDescending(FileAccess.GetModifiedTime).Take(most).ToArray() : [];

    // ---- Each frame ----
    public override void _Process(double dt)
    {
        if (_down && At == Station.Mat && Current?.Blank == Blank.Flake) Charge = Math.Min(1, Charge + dt * 0.55);
        if (_down && At == Station.Bind && !_bound) Charge = Math.Min(1, Charge + dt * 0.5);
        if (_down && At == Station.Mat && Current?.Blank == Blank.Cobble && (_peckWait -= dt) <= 0 && _hover is { } h) { _peckWait = 0.14; PeckAt(h.Y, Math.Atan2(h.Z, h.X)); }
        if (_swing >= 0)
        {
            double was = _swing; _swing += dt / SwingTime;
            if (was < 0.45 && _swing >= 0.45) Land();
            if (_swing >= 1) _swing = -1;
        }
        Pose(); Stretching(dt);
        if (_dirty) { _dirty = false; Redraw(); }
        Mark();
        _panel.Refresh();
    }

    private bool _bound;

    // Part space to world: along the bench, with the worked face showing
    private Transform3D Lie(Part p)
    {
        if (p.Blank == Blank.Flake)
        {
            var b = new Basis(new Vector3(0, 0, Side), new Vector3(Side * Face, 0, 0), new Vector3(0, Face, 0));
            return new(b, MatTop + new Vector3(0, 0.012f, 0) - b * new Vector3(0, (float)(p.Ends.lo + p.Ends.hi) / 2, 0));
        }
        float c = (float)Math.Cos(Roll), s = (float)Math.Sin(Roll);
        var r = new Basis(new Vector3(0, c, s), new Vector3(1, 0, 0), new Vector3(0, s, -c));
        double under = p.Reach((p.Ends.lo + p.Ends.hi) / 2, Roll + Math.PI);
        return new(r, (p.Material.Stone ? MatTop : BenchTop) + new Vector3(-(float)(p.Ends.lo + p.Ends.hi) / 2, (float)under, 0));
    }

    private void Redraw()
    {
        _piece.Visible = false; _inHand.Visible = false; _guide.Visible = false;
        if (At == Station.Range) return;
        if (At == Station.Bow) { LayBow(); return; }
        if (At == Station.Stump)
        {
            if (Held != null) { Grips(); _inHand.Mesh = Meshes.Bake(Held); _inHand.Visible = true; }
            return;
        }
        if (At == Station.Bind)
        {
            var w = Held != null && Weapons.Contains(Held) && (Handle == Held.Handle && Head == Held.Head) ? Held : null;
            _bound = w != null;
            if (w != null) { _piece.Mesh = Meshes.Bake(w); Lay(w); }
            else if (Handle != null && Head != null)
            {
                var pre = Weapon.Preview(Handle, Head); _piece.Mesh = Bare(pre); Lay(pre);
            }
            return;
        }
        if (Current == null) return;
        _piece.Mesh = Meshes.Bake(Current); _piece.Transform = Lie(Current); _piece.Visible = true;
        if (Outline && Sandbox && !Uncut) { _guide.Mesh = Guide(Current); _guide.Visible = true; }
    }

    private void Lay(Weapon w)
    {
        // On its side across the bench, head to the right, showing the side the straps cross on
        var b = new Basis(new Vector3(0, 0.94f, 0.34f), new Vector3(1, 0, 0), new Vector3(0, 0.34f, -0.94f));
        float mid = (float)(w.Handle.Ends.lo + w.Measure().Length / 2);
        _piece.Transform = new(b, BenchTop + new Vector3(-mid, 0.045f, 0)); _piece.Visible = true;
    }

    // Handle and head side by side, before they are tied
    private static ArrayMesh Bare(Weapon w)
    {
        var tris = GameMesh.Build(w.Head).Select(t => { V3 M(V3 v) => w.Place(v) + new V3(0, 0.05, 0); return new Tri(M(t.A), M(t.B), M(t.C), t.Rgb); }).ToList();
        tris.AddRange(GameMesh.Build(w.Handle));
        return Meshes.Bake(tris);
    }

    private void Pose()
    {
        if (At != Station.Stump || Held == null) return;
        if (Held.Form.Hands > 1) { PoseBoth(); return; }
        _inHand.Rotation = Vector3.Zero;
        double d = Held.HitY - Held.GripY + Weapon.Arm;
        _shoulder.Position = StumpTop + new Vector3(0, 0.08f, (float)d);
        double k = _swing < 0 ? 0 : _swing, rest = -1.2, down = -Math.PI / 2 - Math.Asin(Math.Min(0.4, 0.045 / d)), th;
        if (k <= 0) th = rest; else if (k < 0.25) th = Mathf.Lerp(rest, -0.75, Mathf.SmoothStep(0, 0.25, k)); else if (k < 0.45) th = Mathf.Lerp(-0.75, down, Math.Pow((k - 0.25) / 0.2, 2)); else if (k < 0.6) th = down; else th = Mathf.Lerp(down, rest, Mathf.SmoothStep(0.6, 1, k));
        _shoulder.Rotation = new((float)th, 0, 0);
        _inHand.Position = new(0, (float)(Weapon.Arm - Held.GripY), 0);
    }

    // ---- Marks ----
    private void Mark()
    {
        _mark.Visible = false;
        if (_hover is not { } h || Current == null || At is not (Station.Bench or Station.Mat)) return;
        var pts = new List<(Vector3, Color)>();
        void Line(V3 a, V3 b, Color c) { pts.Add((Meshes.G(a), c)); pts.Add((Meshes.G(b), c)); }
        if (Current.Blank == Blank.Flake)
        {
            double bite = Bite(h), edge = Current.Reach(h.Y, Side > 0 ? 0 : Math.PI);
            var f = Tools.Foresee(Current, h.Y, Side, Face, bite, Angle, _down ? Charge : 0);
            if (!_down) f = f with { Strike = Angle > 62 ? Strike.Crush : Strike.Feather };
            var c = f.Strike switch { Strike.Feather => new Color("7ddc7a"), Strike.Step => new Color("f0c94e"), _ => new Color("f0644e") };
            double half = (Antler ? 0.009 : 0.014) + bite * 0.6; V3 last = default; bool any = false;
            for (int i = -6; i <= 6; i++)
            {
                double t = i / 6.0, y = h.Y + t * half; if (y <= Current.Ends.lo || y >= Current.Ends.hi) continue;
                double x = (Current.Reach(y, Side > 0 ? 0 : Math.PI) - bite * 3.2 * (1 - t * t)) * Side;
                var p = new V3(x, y, Top(y, x) * Face); if (any) Line(last, p, c); last = p; any = true;
            }
        }
        else
        {
            double phi = Math.Atan2(h.Z, h.X), r = Current.Reach(h.Y, phi) + 0.0015; var c = new Color("f6f1dc");
            if (_down && !Current.Material.Stone)
            {
                bool good = Math.Sign(h.Y - _dragFrom) == Current.Grain; c = good ? new Color("7ddc7a") : new Color("f0c94e");
                for (int i = 0; i < 8; i++) { double y0 = _dragFrom + (h.Y - _dragFrom) * i / 8, y1 = _dragFrom + (h.Y - _dragFrom) * (i + 1) / 8; Line(On(y0, _dragPhi), On(y1, _dragPhi), c); }
            }
            else for (int i = 0; i < 6; i++) Line(On(h.Y, phi - 0.5 + i / 6.0), On(h.Y, phi - 0.5 + (i + 1) / 6.0), c);
        }
        if (pts.Count == 0) return;
        _mark.Mesh = Lines(pts); _mark.Visible = true;
    }

    private V3 On(double y, double phi) { double r = Current.Reach(y, phi) + 0.0012; return new(Math.Cos(phi) * r, y, Math.Sin(phi) * r); }

    private double Top(double y, double x)
    {
        double best = double.MaxValue;
        foreach (var f in Current.Slices[Current.SliceAt(y)].Faces) if (f.N.Z * Face > 0.05) best = Math.Min(best, (f.N.Dot(f.P[0]) - f.N.X * x - f.N.Y * y) / f.N.Z * Face);
        return best == double.MaxValue ? 0 : best + 0.0006;
    }

    private static readonly StandardMaterial3D Ink = new() { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, VertexColorUseAsAlbedo = true, VertexColorIsSrgb = true, NoDepthTest = false, Transparency = BaseMaterial3D.TransparencyEnum.Alpha };

    private static ArrayMesh Lines(List<(Vector3 p, Color c)> pts)
    {
        var arr = new Godot.Collections.Array(); arr.Resize((int)Mesh.ArrayType.Max);
        arr[(int)Mesh.ArrayType.Vertex] = pts.Select(x => x.p).ToArray(); arr[(int)Mesh.ArrayType.Color] = pts.Select(x => x.c).ToArray();
        var m = new ArrayMesh(); m.AddSurfaceFromArrays(Mesh.PrimitiveType.Lines, arr); m.SurfaceSetMaterial(0, Ink); return m;
    }

    // The outline to aim for, only a suggestion
    public static (double x, double z) Target(Part p, double y)
    {
        var (lo, hi) = p.Ends; double t = (y - lo) / Math.Max(0.01, hi - lo);
        switch (p.Blank)
        {
            case Blank.Billet: return (0.0155, 0.0155);
            case Blank.ClubBlock: double n = Math.Abs(y - (lo + 0.047)) < 0.024 ? 0.027 : y < lo + 0.047 ? 0.036 : 0.046; return (n, n);
            case Blank.Flake: double w = 0.024 * Math.Pow(Math.Max(0, Math.Sin(Math.PI * (0.22 + 0.78 * t))), 0.75); return (w, 0.004);
            default: double g = 0.0045 * Math.Max(0, 1 - Math.Abs(y) / 0.013); return (0.036 * Math.Sqrt(Math.Max(0, 1 - Math.Pow(2 * y / p.Length, 2))) - g, 0.031 * Math.Sqrt(Math.Max(0, 1 - Math.Pow(2 * y / p.Length, 2))) - g);
        }
    }

    private static ArrayMesh Guide(Part p)
    {
        var pts = new List<(Vector3, Color)>(); var c = new Color(0.35f, 0.85f, 1f, 0.75f);
        var (lo, hi) = p.Ends; int n = 24, sides = p.Blank == Blank.Flake ? 2 : 8;
        V3 At(double y, int k) { var (x, z) = Target(p, y); double a = k * Math.Tau / sides; return p.Blank == Blank.Flake ? new((k % 2 == 0 ? 1 : -1) * x, y, 0.0075) : new(Math.Cos(a) * x, y, Math.Sin(a) * z); }
        foreach (int flip in p.Blank == Blank.Flake ? new[] { 1, -1 } : new[] { 1 })
            for (int k = 0; k < sides; k++) for (int i = 0; i < n; i++)
            {
                V3 a = At(lo + (hi - lo) * i / n, k), b = At(lo + (hi - lo) * (i + 1) / n, k);
                pts.Add((Meshes.G(new(a.X, a.Y, a.Z * flip)), c)); pts.Add((Meshes.G(new(b.X, b.Y, b.Z * flip)), c));
            }
        if (sides > 2) foreach (double y in new[] { lo - 0.0005, hi + 0.0005 }) for (int k = 0; k < sides; k++) { pts.Add((Meshes.G(At(y, k)), c)); pts.Add((Meshes.G(At(y, (k + 1) % sides)), c)); }
        return Lines(pts);
    }

    // ---- Hands ----
    // The force that suits the blow under the cursor
    public double Need => At == Station.Mat && Current?.Blank == Blank.Flake && _hover is { } h ? Tools.Foresee(Current, h.Y, Side, Face, Bite(h), Angle, 0).Need : 0;
    private double Bite(V3 h) => Math.Clamp(Current.Reach(h.Y, Side > 0 ? 0 : Math.PI) - h.X * Side, 0.0012, 0.008);

    // Where the mouse touches the piece, in part space. Just off the near edge of a flake still counts.
    private V3? Touch(Vector2 mouse)
    {
        if (Current == null || At is not (Station.Bench or Station.Mat)) return null;
        var inv = Lie(Current).AffineInverse();
        V3 o = Meshes.V(inv * Camera.ProjectRayOrigin(mouse)), d = Meshes.V(inv.Basis * Camera.ProjectRayNormal(mouse));
        if (Current.Ray(o, d, out var p, out _, out _)) return Current.Blank == Blank.Flake && Current.Reach(p.Y, Side > 0 ? 0 : Math.PI) - p.X * Side > 0.014 ? null : p;
        if (Current.Blank == Blank.Flake && Math.Abs(d.Z) > 1e-6)
        {
            V3 q = o + d * (-o.Z / d.Z); var (lo, hi) = Current.Ends;
            if (q.Y > lo && q.Y < hi) { double off = q.X * Side - Current.Reach(q.Y, Side > 0 ? 0 : Math.PI); if (off > 0 && off < 0.006) return q; }
        }
        return null;
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (Pulling(e) || (At == Station.Range && Range.Handle(e))) return;
        switch (e)
        {
            case InputEventMouseMotion m:
                var t = Touch(m.Position);
                if (!(_down && t == null)) _hover = t;
                break;
            case InputEventMouseButton { ButtonIndex: MouseButton.Left } b: if (b.Pressed) Press(b.Position); else Release(); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelUp }: Wheel(1); break;
            case InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.WheelDown }: Wheel(-1); break;
            case InputEventKey { Pressed: true } k: Key(k.PhysicalKeycode, k.Echo); break;
        }
    }

    private void Wheel(int d) { if (At == Station.Mat) Angle = Math.Clamp(Angle + 3 * d, 12, 80); else Pressure = Math.Clamp(Pressure + 0.1 * d, 0.1, 1); }

    private void Press(Vector2 at)
    {
        _hover = Touch(at) ?? _hover; _down = true; Charge = 0; _peckWait = 0;
        if (At == Station.Stump) { Swing(); _down = false; }
        else if (At is Station.Bow) _down = false;
        else if (At == Station.Bench) { if (Touch(at) is { } h) { _dragFrom = h.Y; _dragPhi = Math.Atan2(h.Z, h.X); } else _down = false; }
        else if (At == Station.Mat && Touch(at) == null) _down = false;
    }

    private void Release()
    {
        if (!_down) return;
        _down = false;
        if (At == Station.Bench && _hover is { } h) Stroke(_dragFrom, h.Y, _dragPhi);
        else if (At == Station.Mat && Current?.Blank == Blank.Flake && _hover is { } f) Blow(f.Y, Bite(f), Charge);
        else if (At == Station.Bind && !_bound) Bind(Charge);
        Charge = 0;
    }

    private void Key(Key k, bool echo)
    {
        if (k == Godot.Key.Q) { Turn(-Math.PI / 8); return; }
        if (k == Godot.Key.E) { Turn(Math.PI / 8); return; }
        if (echo) return;
        switch (k)
        {
            case Godot.Key.Key1: Go(Station.Bench); break;
            case Godot.Key.Key2: Go(Station.Mat); break;
            case Godot.Key.Key3: Message = "Hold to pull the binding tight."; Go(Station.Bind); break;
            case Godot.Key.Key4: Go(Station.Stump); break;
            case Godot.Key.Key5: Go(Station.Bow); break;
            case Godot.Key.Key6: Go(Station.Range); break;
            case Godot.Key.Enter: Finish(); break;
            case Godot.Key.Minus: PullTo(PullLength - Part.PullStep); break;
            case Godot.Key.Equal: PullTo(PullLength + Part.PullStep); break;
            case Godot.Key.F: Flip(); break;
            case Godot.Key.R: if (At == Station.Stump) Retighten(); else OtherEdge(); break;
            case Godot.Key.T: Antler = !Antler; break;
            case Godot.Key.S: if (_hover is { } h && At == Station.Bench) SawAt(h.Y); break;
            case Godot.Key.G: Outline = !Outline; _dirty = true; break;
            case Godot.Key.Z: Undo(); break;
            case Godot.Key.X: if (At == Station.Stump) TakeApart(); break;
            case Godot.Key.H: if (At == Station.Stump) WorkHead(); break;
            case Godot.Key.F5: if (At is Station.Bow or Station.Range) SaveBow(); else if (Held != null) Save(Held); break;
        }
    }
}
