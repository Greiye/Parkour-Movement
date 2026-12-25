using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Headless test of the enemies that fight back.
// Run: godot --headless --fixed-fps 60 --path . res://tests/enemy_test.tscn -- --part=1   (1 to 5, or none for all; --class=Monk for one class in part 4)
public partial class EnemyTest : Node
{
    private static readonly Vector3 Open = new(50f, 0.05f, 36f);    // empty floor, facing -Z

    private DemoPlayer _player;
    private int _failures;
    private bool _trace;
    private Combatant Self => _player.Classes.Self;
    private EnemyTuning Tuning => _player.FoeTuning;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.Enemies = false;
        int part = 0;
        string only = null;
        foreach (var arg in OS.GetCmdlineUserArgs()) { if (arg == "--trace") _trace = true; if (arg.StartsWith("--part=")) part = arg[7..].ToInt(); if (arg.StartsWith("--class=")) only = arg[8..]; }
        try
        {
            if (part is 0 or 1) { await Notices(); await Suspects(); await Learns(); await Chases(); }
            if (part is 0 or 2) { await Switches(); await Spawning(); await Menu(); }
            if (part is 0 or 3) { await Turns(); await Defends(); await GivesUp(); }
            if (part == 5) await Cost();
            if (part is 0 or 4) foreach (var name in DemoPlayer.ClassNames) if (name != "None" && (only == null || only == name)) await Fights(name);
            if (part is 0 or 5) await FightsWithProps();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Notices()
    {
        var foe = await One("Fighter", 10f, away: true);
        await Frames(120);
        Check("Behind its back, unnoticed", foe.Brain.Foe == null, foe.Brain.Doing);
        Self.Hidden = true;
        foe = await One("Fighter", 5f);
        Self.Hidden = true;
        await Frames(60);
        Check("Hidden, unnoticed", foe.Brain.Foe == null, foe.Brain.Doing);
        Self.Hidden = false;
        await Frames(60);
        Check("In plain sight, noticed", foe.Brain.Foe == Self && foe.Classes.InCombat, foe.Brain.Doing);
        foe = await One("Fighter", 12f, away: true);
        foe.Combatant.Take(new HitInfo { Source = Self, Damage = 1f, Direction = Vector3.Forward });
        Check("Struck from behind, it knows by whom", foe.Brain.Foe == Self, foe.Brain.Doing);
    }

    // With the AI base joined on: by ear only, it goes to look but isn't sure
    private async Task Suspects()
    {
        Tuning.Attack = false;
        var heard = new System.Collections.Generic.List<string>();
        var foe = await One("Fighter", 6f, away: true);
        var brain = foe.Brain;
        var mind = foe.Squad.Mind;
        // Footsteps as strong as a runner's, from behind
        for (int i = 0; i < 60 && brain.Foe == null; i++)
        {
            mind.Group.Senses.Report(mind.IdOf(brain), "noise", new System.Collections.Generic.Dictionary<string, double> { ["hearing"] = 0.8 }, new System.Text.Json.Nodes.JsonObject { ["x"] = Open.X + 3f, ["y"] = 0f, ["z"] = Open.Z - 6f }, mind.Group.Now);
            await Frames(1);
            if (!heard.Contains(brain.Doing)) heard.Add(brain.Doing);
        }
        Check("A noise makes it look, not fight", heard.Contains("looking into it") && brain.Foe == null, string.Join(", ", heard));
        Check("It says so", brain.Said != "", brain.Said);
        Self.Hidden = true;     // or it sees the player on its way back
        int frames = await Until(() => brain.Doing == "waiting", 900);
        Self.Hidden = false;
        Check("Finding nothing, it goes home", brain.Doing == "waiting" && foe.GlobalPosition.DistanceTo(Open + Vector3.Forward * 6f) < 1f, $"{brain.Doing} after {frames / 60f:0.0} s");
        Tuning.Mind = false;
        foe = await One("Fighter", 5f);
        await Frames(60);
        Check("Switched off, it notices as before", foe.Squad.Mind == null && foe.Brain.Foe == Self, foe.Brain.Doing);
        Tuning.Mind = Tuning.Attack = true;
    }

    private async Task Learns()
    {
        Tuning.Attack = false;
        var foe = await One("Fighter", 1.4f);
        await Until(() => foe.Classes.InCombat, 60);
        var (brain, mind) = (foe.Brain, foe.Squad.Mind);
        float known = 0f, first = 0f, other = 0f;
        async Task<float> Blow(Strike strike)
        {
            _player.Classes.Striker.Begin(strike);
            await Frames(3);
            float read = mind.Reads(brain, Self);
            await Until(() => !_player.Classes.Striker.IsBusy, 90);
            await Frames(20);       // a new blow, not the same one seen twice
            return read;
        }
        var jab = new Strike(1.2f, 1.6f, 1f, 0.3f, 0.2f);
        first = await Blow(jab);
        for (int i = 0; i < 6; i++) known = await Blow(jab);
        other = await Blow(jab with { Left = true });
        Check("Reads a blow used over and over, and not another", first == 1f && known > 1f && other == 1f, $"{first}, {known}, {other}");
        float before = mind.Pull(brain, Self);
        foe.Combatant.Take(new HitInfo { Source = Self, Damage = 1f, Direction = Vector3.Forward });
        Check("Bears whoever hurt it a grudge", mind.Pull(brain, Self) > before, $"{before:0.0} to {mind.Pull(brain, Self):0.0} m");
        Tuning.Attack = true;
    }

    private async Task Chases()
    {
        Tuning.Attack = false;
        var foe = await One("Fighter", 14f);
        int frames = await Until(() => Far(foe) < 5.5f, 300);
        Check("Runs over", Far(foe) < 5.5f, $"{Far(foe):0.0} m after {frames / 60f:0.0} s");
        await Frames(120);
        Check("Keeps its distance between attacks", Far(foe) is > 1.6f and < 5.5f, $"{Far(foe):0.0} m");
        float walked = 0f;
        for (int i = 0; i < 120; i++) { Vector3 was = foe.GlobalPosition; await Frames(1); walked += was.DistanceTo(foe.GlobalPosition); }
        Check("Circles meanwhile", walked > 1.2f, $"{walked:0.0} m walked in 2 s");
        Tuning.Chase = false;
        foe = await One("Fighter", 10f);
        await Frames(180);
        Check("Chasing off, it stays put", foe.Brain.Foe == Self && Far(foe) > 9.5f, $"{Far(foe):0.0} m, {foe.Brain.Doing}");
        Tuning.Chase = Tuning.Attack = true;
        // Something in the way, too high to hop
        foe = await One("Fighter", 10f);
        var wall = new StaticBody3D { Position = Open + new Vector3(0f, 1.5f, -5f) };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(3f, 3f, 0.4f) } });
        _player.GetParent().AddChild(wall);
        foe.Brain.Notice(Self);
        frames = await Until(() => Far(foe) < 2.5f, 600);
        Check("Finds its way round a wall", Far(foe) < 2.5f, $"{Far(foe):0.0} m after {frames / 60f:0.0} s");
        wall.QueueFree();
        var low = new StaticBody3D { Position = Open + new Vector3(0f, 0.35f, -5f) };
        low.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(16f, 0.7f, 0.4f) } });
        _player.GetParent().AddChild(low);
        foe = await One("Fighter", 10f);
        frames = await Until(() => Far(foe) < 2.5f, 600);
        Check("Hops over a low one", Far(foe) < 2.5f, $"{Far(foe):0.0} m after {frames / 60f:0.0} s");
        low.QueueFree();
    }

    private async Task Switches()
    {
        Tuning.Attack = false;
        var foe = await One("Boxer", 2f);
        float health = Self.Health;
        await Frames(240);
        Check("Attacking off, no blow lands", Self.Health == health && !foe.Striker.IsBusy, $"{health - Self.Health:0} damage");
        Tuning.Attack = true;
        Tuning.Health = 2f;
        await Frames(2);
        Check("Health slider", Mathf.IsEqualApprox(foe.Combatant.MaxHealth, foe.Classes.Kit.Definition.Health * 2f), $"{foe.Combatant.MaxHealth:0}");
        Tuning.Health = 1f;
        async Task<float> Blow(float share)
        {
            Tuning.Damage = share;
            await Frames(2);
            health = Self.Health;
            Self.Take(new HitInfo { Source = foe.Combatant, Damage = 20f, Direction = Vector3.Back });
            return health - Self.Health;
        }
        float full = await Blow(1f), half = await Blow(0.5f), none = await Blow(0f);
        Check("Damage slider", full == 20f && half == 10f && none == 0f, $"{full}, {half}, {none}");
        Tuning.Damage = 1f;

        foe = await One("Fighter", 9f, away: true);
        Input.ActionPress("fighter_light");
        await Frames(3);
        Input.ActionRelease("fighter_light");
        Check("The player's buttons are not theirs", !foe.Striker.IsBusy, "");
    }

    private async Task Spawning()
    {
        await Clear();
        _player.FoeKind = "Monk";
        _player.FoeCount = 3;
        _player.FoesOn = true;
        await Frames(5);
        Check("As many as asked for, of that class", _player.Foes.Count == 3 && _player.Foes.All(f => f.Classes.Kit is MonkKit), $"{_player.Foes.Count}");
        var model = _player.Foes[0];
        Color Dye(string piece) => ((StandardMaterial3D)((MeshInstance3D)model.FindChildren(piece, "MeshInstance3D", true, false)[0]).GetSurfaceOverrideMaterial(0)).AlbedoColor;
        Color coat = Dye("body_Cube"), pants = Dye("leg_hi_l*");
        static bool Is(Color a, Color b) => new Vector3(a.R - b.R, a.G - b.G, a.B - b.B).Length() < 0.02f;
        Check("Its class's shirt, and red pants", Is(coat, new MonkKit().Definition.Shirt) && Is(pants, ClassEnemy.RedPants), $"{coat} over {pants}");
        _player.FoesOn = false;
        await Frames(3);
        Check("And gone again", _player.Foes.Count == 0 && !_player.GetParent().GetChildren().OfType<ClassEnemy>().Any(), "");
        _player.FoeKind = DemoPlayer.AnyClass;
    }

    // The pause menu's own controls, all of them, both ways
    private async Task Menu()
    {
        var menu = _player.GetParent().GetNode<PauseMenu>("PauseMenu");
        menu.Open();
        CheckButton Button(string text) => menu.FindChildren("*", "CheckButton", true, false).Cast<CheckButton>().Single(b => b.Text == text);
        Button("Chase").ButtonPressed = false;
        Button("Take turns").ButtonPressed = false;
        Check("Switches in the menu", !Tuning.Chase && !Tuning.TakeTurns, "");
        Label Said(string start) => Button("Fighting enemies").GetParent().FindChildren("*", "Label", true, false).Cast<Label>().Single(l => l.Text.StartsWith(start));
        var slider = Said("Damage:").GetParent().FindChildren("*", "HSlider", true, false).Cast<HSlider>().Single();
        slider.Value = 150;
        Check("Sliders in the menu", Mathf.IsEqualApprox(Tuning.Damage, 1.5f) && Said("Damage:").Text == "Damage: 150%", Said("Damage:").Text);
        Button("Fighting enemies").ButtonPressed = true;
        await Frames(1);
        Check("And the enemies themselves", _player.Foes.Count == _player.FoeCount, $"{_player.Foes.Count}");
        menu.Close();
        (Tuning.Chase, Tuning.TakeTurns, Tuning.Damage) = (true, true, 1f);
        await Frames(2);
    }

    // What eight of them cost, beside none
    private async Task Cost()
    {
        await Clear();
        await Stand();
        async Task<double> Time() { var watch = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 600; i++) { await Frames(1); Self.Health = Self.MaxHealth; } return watch.Elapsed.TotalMilliseconds / 600; }
        await Frames(120);
        double none = await Time();
        _player.FoeCount = 8;
        _player.FoesOn = true;
        await Frames(120);
        double eight = await Time();
        Check("Eight fit in a frame", eight - none < 8.0, $"{none:0.00} ms without, {eight:0.00} ms with");
    }

    private async Task Turns()
    {
        await Clear();
        await Stand();
        var squad = new EnemySquad(Tuning);
        var foes = Enumerable.Range(0, 5).Select(i => _player.AddFoe("Fighter", Open + new Vector3(i * 2f - 4f, 0f, -7f), squad)).ToList();
        int most = 0, had = 0;
        float closest = 100f;
        for (int i = 0; i < 900; i++)
        {
            await Frames(1);
            most = Mathf.Max(most, foes.Count(f => f.Brain.HasTurn));
            if (i > 120) for (int a = 0; a < 5; a++) for (int b = 0; b < a; b++) closest = Mathf.Min(closest, foes[a].GlobalPosition.DistanceTo(foes[b].GlobalPosition));
            foreach (var foe in foes) if (foe.Brain.HasTurn) had |= 1 << foes.IndexOf(foe);
        }
        Check("Two at a time", most == 2, $"{most} at most");
        Check("Others get their turn", System.Numerics.BitOperations.PopCount((uint)had) >= 3, $"{System.Numerics.BitOperations.PopCount((uint)had)} of 5 in 15 s");
        Check("Not inside one another", closest > 0.6f, $"{closest:0.00} m");
        Tuning.TakeTurns = false;
        await Frames(120);
        Check("Turns off, all at once", foes.Count(f => f.Brain.HasTurn) == 5, "");
        Tuning.TakeTurns = true;
    }

    private async Task Defends()
    {
        Tuning.Attack = false;
        _player.Classes.Use(new FighterKit());
        async Task<(int Turned, int Landed)> Turned(float chance, bool block, bool dodge)
        {
            (Tuning.BlockChance, Tuning.Block, Tuning.Dodge, Tuning.Reaction) = (chance, block, dodge, 0f);
            var foe = await One("Fighter", 1.4f);
            await Until(() => foe.Classes.InCombat, 60);
            int turned = 0, landed = 0;
            foe.Combatant.Struck += (_, result, damage) => { if (result is HitResult.Blocked or HitResult.Evaded) turned++; else if (damage > 0f) landed++; };
            for (int i = 0; i < 12; i++)
            {
                foe.Combatant.Restore();
                Vector3 to = (foe.GlobalPosition - _player.GlobalPosition) with { Y = 0f };
                _player.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
                _player.Classes.Striker.Begin(new Strike(3.3f, 1.6f, 10f, 0.35f, 0.3f));
                await Frames(50);
            }
            return (turned, landed);
        }
        var none = await Turned(0f, true, true);
        var blocks = await Turned(1f, true, false);
        var dodges = await Turned(1f, false, true);
        var off = await Turned(1f, false, false);
        Check("Blocks what it sees coming", blocks.Turned >= 9, $"{blocks}");
        Check("Dodges with blocking off", dodges.Landed <= 4, $"{dodges}");
        Check("Neither at no chance, nor switched off", none.Turned == 0 && off.Turned == 0 && none.Landed >= 5 && off.Landed >= 5, $"{none}, {off}");
        var fooled = await One("Boxer", 1.4f);
        fooled.Combatant.Fool(0.6f);
        await Frames(6);
        bool covers = fooled.Combatant.Guarding;
        await Until(() => fooled.Combatant.Fooled <= 0f, 60);
        await Frames(3);
        Check("Covers up against a feint, and only then", covers && !fooled.Combatant.Guarding, $"{covers}");
        (Tuning.BlockChance, Tuning.Block, Tuning.Dodge, Tuning.Reaction, Tuning.Attack) = (0.4f, true, true, 0.25f, true);
    }

    private async Task GivesUp()
    {
        var foe = await One("Boxer", 3f);
        await Until(() => foe.Brain.Foe != null, 60);
        Vector3 home = Open + new Vector3(0f, 0f, -3f);
        _player.GlobalPosition = new Vector3(50f, 0.05f, -20f);     // the length of the hall away
        await Until(() => foe.Brain.Foe == null, 900);
        Check("Loses someone too far off", foe.Brain.Foe == null && !foe.Classes.InCombat, foe.Brain.Doing);
        await Until(() => foe.GlobalPosition.DistanceTo(home) < 1f, 900);
        Check("And goes back", foe.GlobalPosition.DistanceTo(home) < 1f, $"{foe.GlobalPosition.DistanceTo(home):0.0} m from home");
        // A fight that drifts past the leash goes on, for as long as they stay close
        _player.GlobalPosition = Open + new Vector3(0f, 0f, -1f);
        await Until(() => foe.Brain.Foe != null, 120);
        foe.GlobalPosition = new Vector3(50f, 0.05f, -9f);
        _player.GlobalPosition = new Vector3(50f, 0.05f, -11f);
        await Frames(60);
        Check("Does not walk off mid-fight", foe.Brain.Foe == Self && home.DistanceTo(_player.GlobalPosition) > 32f, $"{home.DistanceTo(_player.GlobalPosition):0.0} m from home, {foe.Brain.Doing}");
        _player.GlobalPosition = Open;
        foe.DownTime = 1f;
        foe.Combatant.Suffer(10000f);
        await Frames(120);
        Check("Gets up again", foe.Combatant.IsAlive, "");
        Tuning.GetUp = false;
        foe.Combatant.Suffer(10000f);
        await Frames(120);
        Check("Or stays down", !foe.Combatant.IsAlive, "");
        Tuning.GetUp = true;
    }

    // Every class finds its way to the player and hurts them, with what it is meant to use
    private async Task Fights(string name)
    {
        var foe = await One(name, 9f);
        Tuning.Damage = 1f;
        foe.Combatant.Resting = true;
        float lost = 0f, nearest = 100f, farthest = 0f;
        int blows = 0, helpers = 0;
        Self.Struck += Count;
        void Count(HitInfo hit, HitResult result, float damage) { if (damage > 0f) { blows++; lost += damage; } }
        for (int i = 0; i < 1500; i++)
        {
            await Frames(1);
            Self.Health = Self.MaxHealth;
            if (_trace && i % 20 == 0) GD.Print($"{i / 60f:0.0} {Far(foe):0.0} m {foe.Brain.Doing} {foe.Classes.Kit.Status} act {foe.Classes.CanAct} blows {blows}");
            nearest = Mathf.Min(nearest, Far(foe));
            if (i > 300) farthest = Mathf.Max(farthest, Far(foe));
            helpers = Mathf.Max(helpers, _player.GetParent().GetChildren().OfType<Ally>().Count());
        }
        Self.Struck -= Count;
        Check($"{name} fights", blows >= 4 && foe.Brain.Foe == Self, $"{blows} blows, {lost:0} damage in 25 s, from {nearest:0.0} to {farthest:0.0} m{(helpers > 0 ? $", {helpers} helpers" : "")}");
    }

    // Chairs and bottles all round: a Brawler takes one up and uses it
    private async Task FightsWithProps()
    {
        var foe = await One("Brawler", 5f);
        Tuning.Damage = 1f;
        for (int i = 0; i < 16; i++) Prop.Spawn(_player.GetParent(), i % 2 == 0 ? PropKind.Chair : PropKind.Bottle, Open + Vector3.Forward.Rotated(Vector3.Up, Mathf.Tau * i / 16f) * 3f);
        int taken = 0, thrown = 0, swung = 0;
        foe.Classes.Props.Taken += _ => taken++;
        foe.Classes.Props.Thrown += _ => thrown++;
        foe.Classes.Striker.Started += s => { if (s.Whole && s.Damage > 0f && foe.Classes.Props.Held != null) swung++; };
        for (int i = 0; i < 3000 && (taken < 2 || swung + thrown < 2); i++)       // which move it picks is chance
        {
            await Frames(1);
            Self.Health = Self.MaxHealth;
            if (_player.GlobalPosition.DistanceTo(Open) > 1.5f) _player.GlobalPosition = Open;      // knocked out of the ring, away from the props
        }
        Check("A Brawler fights with props", taken >= 1 && swung + thrown >= 2, $"{taken} taken, {swung} swung, {thrown} thrown");
        foreach (var node in GetTree().GetNodesInGroup(Prop.Group)) if (node is Prop p && p.GlobalPosition.DistanceTo(Open) < 14f) p.QueueFree();
    }

    private float Far(ClassEnemy foe) => foe.GlobalPosition.DistanceTo(_player.GlobalPosition);

    private async Task Clear()
    {
        _player.FoesOn = true;
        _player.FoesOn = false;
        foreach (var ally in _player.GetParent().GetChildren().OfType<Ally>()) ally.QueueFree();
        await Frames(3);
    }

    private async Task Stand()
    {
        _player.GoTo(Open, 0f, 10);
        Self.MaxHealth = Self.Health = 10000f;
        await Frames(3);
    }

    // One of this class so far ahead of the player, facing them or away
    private async Task<ClassEnemy> One(string name, float far, bool away = false)
    {
        await Clear();
        await Stand();
        var foe = _player.AddFoe(name, Open + new Vector3(0f, 0f, -far), new EnemySquad(Tuning), away ? 0f : Mathf.Pi);
        await Frames(2);
        return foe;
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<int> Until(Func<bool> done, int most) { int i = 0; for (; i < most && !done(); i++) await Frames(1); return i; }

    private void Check(string what, bool ok, string detail)
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}{(detail == "" ? "" : $": {detail}")}");
        if (!ok) _failures++;
    }
}
