using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Threading.Tasks;
using BuildingModule;
using Godot;
using ParkourClasses;
using WeaponCrafting;

// Headless performance profile: where does frame time actually go?
// Run: godot --headless --fixed-fps 60 --path . res://tests/perf_test.tscn
// Options after -- : --frames=600 (timed frames per scenario), --only=idle,parkour,enemies,allies,campaign,crafting,building
//
// Each scenario warms up, then times every physics frame with a wall clock and
// prints one PERF line: avg/p95/max ms per frame, managed allocation per frame,
// GC collections, and Godot's own process/physics monitors. Headless means no
// rendering cost is measured, and --fixed-fps makes delta artificial, so the
// wall-clock ms/frame is the metric. Absolute numbers depend on the machine;
// compare scenarios against each other, and branch against branch on one machine.
public partial class PerfTest : Node
{
    private static readonly Vector3 Open = new(50f, 0.05f, 36f);    // empty floor, as in EnemyTest

    private Node3D _map;
    private DemoPlayer _player;
    private int _failures;
    private int _frames = 600;
    private HashSet<string> _only;

    private Combatant Self => _player.Classes.Self;

    public override async void _Ready()
    {
        foreach (var arg in OS.GetCmdlineUserArgs())
        {
            if (arg.StartsWith("--frames=")) _frames = Math.Max(60, arg[9..].ToInt());
            if (arg.StartsWith("--only=")) _only = arg[7..].Split(',').ToHashSet();
        }
        GD.Print($"PERF machine: {OS.GetName()} {OS.GetProcessorName()} x{OS.GetProcessorCount()}, Godot {Engine.GetVersionInfo()["string"]}, timed frames per scenario {_frames}");
        GD.Print("PERF columns: scenario | avg ms | median ms | p95 ms | max ms | alloc KB/frame | GC gen0/1/2 | nodes | objects | draw calls | static MB");
        if (Wants("idle")) await Measure("empty scene (harness baseline)", 60, _frames);
        _map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_map);
        _player = _map.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.Enemies = false;
        try
        {
            if (Wants("idle")) await Idle();
            if (Wants("parkour")) await Parkour();
            if (Wants("enemies")) await Enemies();
            if (Wants("allies")) await Allies();
            if (Wants("campaign")) await Campaign();
            if (Wants("crafting")) Crafting();
            if (Wants("building")) await BuildingLoad();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private bool Wants(string name) => _only == null || _only.Contains(name);

    // ---- scenarios ----

    private async Task Idle()
    {
        await Clear();
        await Stand();
        await Measure("idle player", 120, _frames);
        _player.SetPhysicsProcess(false);
        _player.SetProcess(false);
        await Measure("idle, player process off", 60, _frames);
        _player.SetPhysicsProcess(true);
        _player.SetProcess(true);
    }

    // Sprint the length of the hall and back, jumping, sliding, dashing and
    // flipping on a fixed script, at a high agility rating so every maneuver
    // layer is live. Teleports back to the start when it reaches the far end.
    private async Task Parkour()
    {
        await Clear();
        _player.GoTo(Open, 0f, 16);
        Self.MaxHealth = Self.Health = 10000f;
        await Frames(3);
        int tick = 0;
        void Script()
        {
            tick++;
            if (_player.GlobalPosition.Z < -30f || _player.GlobalPosition.Y < -2f)
            {
                _player.GlobalPosition = Open;
                _player.Velocity = Vector3.Zero;
                _player.Motor.CancelAll();
            }
            Input.ActionPress("forward");
            Input.ActionPress("sprint");
            Tap(tick % 150 == 60, "jump");
            Tap(tick % 150 == 100, "dash");
            Tap(tick % 300 == 200, "flip");
            if (tick % 300 == 250) Input.ActionPress("slide");
            if (tick % 300 == 275) Input.ActionRelease("slide");
        }
        await Measure("parkour scripted (agility 16)", 180, _frames, Script);
        foreach (var a in new[] { "forward", "sprint", "jump", "dash", "flip", "slide" }) Input.ActionRelease(a);
    }

    private async Task Enemies()
    {
        await Clear();
        await Stand();
        _player.FoeCount = 8;
        _player.FoesOn = true;
        await Measure("8 fighting enemies", 180, _frames, KeepAlive);
        _player.FoesOn = false;
    }

    private async Task Allies()
    {
        await Clear();
        await Stand();
        _player.FoeCount = 4;
        _player.FoesOn = true;
        _player.AllyCount = 4;
        _player.AlliesOn = true;
        await Measure("4 allies + 4 enemies", 180, _frames, KeepAlive);
        _player.AlliesOn = false;
        _player.FoesOn = false;
    }

    private async Task Campaign()
    {
        await Clear();
        _player.UseClass("Fighter");
        var stations = _map.GetNode<TestStations>("Stations");
        stations.Go(Array.FindIndex(TestStations.All, s => s.Title == TavernCampaign.Title));
        var game = _map.GetNode<TavernCampaign>("TavernCampaign");
        await Frames(20);
        // Walk into the back room to start the waves, as CampaignTest does
        Self.Invulnerable = 1000f;
        _player.GlobalPosition = TavernCampaign.Site + new Vector3(0f, 0.1f, -3f);
        for (int i = 0; i < 1200 && !(game.Wave >= 1 && game.Left > 0); i++)
        {
            Input.ActionPress("forward");
            await Frames(1);
        }
        Input.ActionRelease("forward");
        if (game.Left <= 0)
        {
            GD.Print("PERF SKIP tavern campaign wave: wave never started headless");
            return;
        }
        _player.GlobalPosition = TavernCampaign.Site + new Vector3(0f, 0.1f, 4f);
        await Measure($"tavern campaign wave ({game.Left} foes)", 180, _frames, KeepAlive);
    }

    // Pure C# core, timed directly: one full handle rounding (many shave ops),
    // one blade, and the mass/measure pass a finished weapon needs.
    private void Crafting()
    {
        void Time(string name, int reps, Action op)
        {
            op(); // warm up the JIT
            long alloc0 = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            for (int i = 0; i < reps; i++) op();
            watch.Stop();
            double ms = watch.Elapsed.TotalMilliseconds / reps;
            double kb = (GC.GetAllocatedBytesForCurrentThread() - alloc0) / 1024.0 / reps;
            GD.Print($"PERF {name} | {ms:0.000} ms/op | alloc {kb:0.0} KB/op | {reps} reps");
            Check($"{name} under 500 ms/op", ms < 500.0, $"{ms:0.000} ms/op");
        }
        Time("crafting: round a handle", 20, () =>
        {
            var p = new Part(Blank.Billet, "ash", 2);
            Recipes.Round(p, 0.015, p.Ends.lo, p.Ends.hi);
        });
        Time("crafting: flake a blade", 20, () => Recipes.Blade(11));
        Time("crafting: 400 random solid cuts", 20, () =>
        {
            var s = Solid.Box(new V3(0, 0, 0), new V3(2, 3, 4), WeaponCrafting.Skin.Raw, WeaponCrafting.Skin.Raw, WeaponCrafting.Skin.Raw);
            var r = new Random(4);
            for (int i = 0; i < 400; i++)
            {
                var n = new V3(r.NextDouble() - .5, r.NextDouble() - .5, r.NextDouble() - .5).Unit;
                s.Cut(n, n.Dot(new V3(1, 1.5, 2)) + 0.8 + r.NextDouble(), WeaponCrafting.Skin.Cut);
            }
        });
    }

    private async Task BuildingLoad()
    {
        foreach (string file in new[] { "res://demo/buildings/tavern.building.json", "res://demo/buildings/parkour-yard.building.json" })
        {
            string name = file.GetFile();
            // Parse only (no nodes): the data half
            string text = FileAccess.GetFileAsString(file);
            if (text == "") { GD.Print($"PERF SKIP building {name}: cannot read"); continue; }
            BuildingFile.Parse(text);
            long alloc0 = GC.GetAllocatedBytesForCurrentThread();
            var watch = Stopwatch.StartNew();
            const int reps = 20;
            BuildingFile data = null;
            for (int i = 0; i < reps; i++) data = BuildingFile.Parse(text);
            watch.Stop();
            GD.Print($"PERF building parse {name} ({text.Length / 1024} KB, {data.Solids.Count} solids, {data.Visuals.Count} visuals) | {watch.Elapsed.TotalMilliseconds / reps:0.00} ms/op | alloc {(GC.GetAllocatedBytesForCurrentThread() - alloc0) / 1024.0 / reps:0.0} KB/op");
            // Full load: parse + build nodes/collision, then free
            var holder = new Node3D();
            AddChild(holder);
            watch.Restart();
            var building = new Building();
            holder.AddChild(building);
            bool ok = building.Load(file);
            watch.Stop();
            int nodes = CountNodes(holder);
            GD.Print($"PERF building load+build {name} | {watch.Elapsed.TotalMilliseconds:0.0} ms once | {nodes} nodes | ok {ok}");
            Check($"building {name} loads", ok, $"{watch.Elapsed.TotalMilliseconds:0.0} ms");
            holder.QueueFree();
            await Frames(3);
        }
    }

    // ---- measuring ----

    private async Task Measure(string name, int warmup, int frames, Action perFrame = null)
    {
        for (int i = 0; i < warmup; i++) { perFrame?.Invoke(); await Frames(1); }
        var times = new double[frames];
        long alloc0 = GC.GetAllocatedBytesForCurrentThread();
        int gc0 = GC.CollectionCount(0), gc1 = GC.CollectionCount(1), gc2 = GC.CollectionCount(2);
        long last = Stopwatch.GetTimestamp();
        for (int i = 0; i < frames; i++)
        {
            perFrame?.Invoke();
            await Frames(1);
            long now = Stopwatch.GetTimestamp();
            times[i] = (now - last) * 1000.0 / Stopwatch.Frequency;
            last = now;
        }
        double allocKb = (GC.GetAllocatedBytesForCurrentThread() - alloc0) / 1024.0 / frames;
        Array.Sort(times);
        double avg = times.Average(), median = times[frames / 2], p95 = times[(int)(frames * 0.95)], max = times[^1];
        GD.Print($"PERF {name} | avg {avg:0.00} ms | median {median:0.00} ms | p95 {p95:0.00} ms | max {max:0.00} ms | alloc {allocKb:0.0} KB/frame | GC {GC.CollectionCount(0) - gc0}/{GC.CollectionCount(1) - gc1}/{GC.CollectionCount(2) - gc2} | nodes {Performance.GetMonitor(Performance.Monitor.ObjectNodeCount):0} | objects {Performance.GetMonitor(Performance.Monitor.ObjectCount):0} | draw calls {Performance.GetMonitor(Performance.Monitor.RenderTotalDrawCallsInFrame):0} | static {Performance.GetMonitor(Performance.Monitor.MemoryStatic) / 1048576.0:0.0} MB");
        Check($"{name} averages under two 60 fps frames", avg < 33.4, $"{avg:0.00} ms/frame headless on this machine (shared CPU: compare scenarios, not absolutes)");
    }

    private void KeepAlive() => Self.Health = Self.MaxHealth;

    private static void Tap(bool when, string action)
    {
        if (when) Input.ActionPress(action);
        else if (Input.IsActionPressed(action)) Input.ActionRelease(action);
    }

    private async Task Clear()
    {
        _player.FoesOn = true;
        _player.FoesOn = false;
        _player.AlliesOn = true;
        _player.AlliesOn = false;
        foreach (var a in new[] { "forward", "sprint", "jump", "dash", "flip", "slide" }) Input.ActionRelease(a);
        await Frames(3);
    }

    private async Task Stand()
    {
        _player.GoTo(Open, 0f, 10);
        Self.MaxHealth = Self.Health = 10000f;
        await Frames(3);
    }

    private static int CountNodes(Node root)
    {
        int count = 1;
        foreach (var child in root.GetChildren()) count += CountNodes(child);
        return count;
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool ok, string detail)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}{(detail == "" ? "" : $": {detail}")}");
        if (!ok) _failures++;
    }
}
