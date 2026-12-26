using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Headless test of the allies who fight beside the player.
// Run: godot --headless --fixed-fps 60 --path . res://tests/ally_test.tscn -- --part=1   (1 to 6, or none for all; --class=Monk for one class in part 4)
public partial class AllyTest : Node
{
    private static readonly Vector3 Open = new(50f, 0.05f, 36f);    // empty floor, facing -Z

    private DemoPlayer _player;
    private int _failures;
    private Combatant Self => _player.Classes.Self;
    private AllyTuning Tuning => _player.AllyTuning;
    private ClassAlly First => _player.Allies[0];

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.Enemies = false;
        int part = 0;
        string only = null;
        foreach (var arg in OS.GetCmdlineUserArgs()) { if (arg.StartsWith("--part=")) part = arg[7..].ToInt(); if (arg.StartsWith("--class=")) only = arg[8..]; }
        try
        {
            if (part is 0 or 1) { await Follows(); await CatchesUp(); await MakesWay(); }
            if (part is 0 or 2) { await Sides(); await Targets(); await Falls(); }
            if (part is 0 or 3) await Menu();
            if (part is 0 or 4) foreach (var name in DemoPlayer.ClassNames) if (name != "None" && (only == null || only == name)) await Fights(name);
            if (part == 5) await Cost();
            if (part is 0 or 6) await InTheTavern();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Follows()
    {
        await With("Fighter", 3);
        Check("As many as asked for, beside the player", _player.Allies.Count == 3 && _player.Allies.All(a => Far(a) < 3f), string.Join(", ", _player.Allies.Select(a => $"{Far(a):0.0} m")));
        float farthest = 0f;
        Input.ActionPress("forward");
        for (int i = 0; i < 240; i++) { await Frames(1); farthest = Mathf.Max(farthest, _player.Allies.Max(Far)); }
        Input.ActionRelease("forward");
        float gone = _player.GlobalPosition.DistanceTo(Open);
        await Frames(120);
        Check("They come along", gone > 8f && farthest < 9f && _player.Allies.All(a => Far(a) < Tuning.Distance + 1.6f), $"{gone:0.0} m walked, {farthest:0.0} m behind at most, then {_player.Allies.Max(Far):0.0} m");
        float walked = 0f;
        for (int i = 0; i < 120; i++) { var was = First.GlobalPosition; _player.RotateY(0.05f); await Frames(1); walked += was.DistanceTo(First.GlobalPosition); }
        Check("Turning round doesn't send them running", walked < 0.5f, $"{walked:0.00} m");
        Tuning.Follow = false;
        await Frames(2);
        var spot = First.GlobalPosition;
        _player.GlobalPosition = Open;
        await Frames(240);
        Check("Told to hold, they stay", First.GlobalPosition.DistanceTo(spot) < 0.8f, $"{First.GlobalPosition.DistanceTo(spot):0.0} m off, {First.Brain.Doing}");
        Tuning.Follow = true;
        await Until(() => Far(First) < 4f, 480);
        Check("And come when told to", Far(First) < 4f, $"{Far(First):0.0} m");
    }

    private async Task CatchesUp()
    {
        await With("Fighter", 2);
        _player.GlobalPosition = new Vector3(50f, 0.05f, -20f);
        int frames = await Until(() => _player.Allies.All(a => Far(a) < 4f), 60);
        Check("Left far behind, they appear", _player.Allies.All(a => Far(a) < 4f), $"after {frames} frames");
        // On top of something too high to hop onto
        var block = Block(new Vector3(8f, 3f, 8f), Open + Vector3.Up * 1.5f);
        _player.GlobalPosition = Open + Vector3.Up * 3.1f;
        foreach (var ally in _player.Allies) ally.GlobalPosition = Open + new Vector3(0f, 0f, 7f);
        Tuning.KeepUp = false;
        await Frames(300);
        bool below = _player.Allies.All(a => a.GlobalPosition.Y < 1f);
        Tuning.KeepUp = true;
        await Until(() => _player.Allies.All(a => a.GlobalPosition.Y > 2.5f), 400);
        Check("Cut off below, they turn up on top, if allowed", below && _player.Allies.All(a => a.GlobalPosition.Y > 2.5f), string.Join(", ", _player.Allies.Select(a => $"{a.GlobalPosition.Y:0.0}")));
        block.QueueFree();
    }

    private async Task MakesWay()
    {
        async Task<float> Walk()
        {
            await With("Fighter", 1);
            Tuning.Distance = 6f;       // no wish of its own to move
            First.GlobalPosition = Open + new Vector3(0f, 0f, -1.2f);
            Input.ActionPress("forward");
            await Frames(50);
            Input.ActionRelease("forward");
            Tuning.Distance = 2.5f;
            return Open.Z - _player.GlobalPosition.Z;
        }
        float through = await Walk();
        Check("The player walks right through", through > 2f, $"{through:0.0} m");
        var foe = await Enemy("Fighter", 5f, still: true);
        await With("Fighter", 1, clear: false);
        Tuning.Attack = false;
        _player.Classes.Use(new FighterKit());
        _player.Classes.Engage(foe.Combatant);
        First.GlobalPosition = Open + new Vector3(0.05f, 0f, -2.5f);
        await Frames(90);
        float Off() => Mathf.Abs(First.GlobalPosition.X - Open.X);
        Check("And isn't stood in front of", Off() > 0.7f || Far(First) > 4.5f, $"{Off():0.0} m to the side, {First.Brain.Doing}");
        Tuning.Attack = true;
        _player.Classes.Use(null);
    }

    private async Task Sides()
    {
        var foe = await Enemy("Fighter", 6f);
        await With("Fighter", 1, clear: false);
        float mine = First.Combatant.Health, own = Self.Health;
        First.Combatant.Take(new HitInfo { Source = Self, Damage = 20f, Direction = Vector3.Forward });
        Self.Take(new HitInfo { Source = First.Combatant, Damage = 20f, Direction = Vector3.Forward });
        First.TakeHit(20f, First.GlobalPosition, Vector3.Forward);
        Check("Neither can hurt the other", First.Combatant.Health == mine && Self.Health == own);
        Check("Not something to lock on to", _player.Classes.Foes(20f).All(f => f != First.Combatant));
        First.GlobalPosition = Open + new Vector3(0f, 0f, -3f);
        await Until(() => foe.Combatant.Health < foe.Combatant.MaxHealth, 600);
        Check("They fight the enemies", foe.Combatant.Health < foe.Combatant.MaxHealth, $"{foe.Combatant.Health:0} left");
        await Until(() => foe.Brain.Foe == First.Combatant, 300);
        Check("Who fight back", foe.Brain.Foe == First.Combatant, foe.Brain.Doing);
        Tuning.DrawFire = false;
        await Frames(120);
        Check("Unless they are told to leave them alone", foe.Brain.Foe != First.Combatant);
        Tuning.DrawFire = true;
        StandardMaterial3D Worn(string piece) => (StandardMaterial3D)((MeshInstance3D)First.FindChildren(piece, "MeshInstance3D", true, false)[0]).GetSurfaceOverrideMaterial(0);
        Color coat = Worn("body_Cube").AlbedoColor, shirt = new FighterKit().Definition.Shirt;
        Check("In their class's shirt, without the red pants", new Vector3(coat.R - shirt.R, coat.G - shirt.G, coat.B - shirt.B).Length() < 0.02f && Worn("leg_hi_l*") == null, $"{coat}");
    }

    private async Task Targets()
    {
        async Task<Combatant> Picks(AllyTarget how, bool locked)
        {
            var near = await Enemy("Fighter", 3f, still: true, side: -4f);
            var far = await Enemy("Fighter", 9f, still: true, side: 3f, clear: false);
            await With("Fighter", 1, clear: false);
            Tuning.Target = how;
            First.GlobalPosition = far.GlobalPosition + new Vector3(1.5f, 0f, 2f);
            if (locked) { _player.Classes.Use(new FighterKit()); _player.Classes.Engage(far.Combatant); First.GlobalPosition = near.GlobalPosition + new Vector3(0f, 0f, 2f); }
            await Frames(60);
            var picked = First.Brain.Foe;
            _player.Classes.Use(null);
            return picked == near.Combatant ? near.Combatant : picked == far.Combatant ? null : Self;      // null is the far one
        }
        Check("Whoever the player fights", await Picks(AllyTarget.Yours, true) == null);
        Check("Whoever is nearest to the player", await Picks(AllyTarget.NearYou, false) is { } a && a != Self);
        Check("Whoever is nearest to them", await Picks(AllyTarget.NearThem, false) == null);
        Tuning.Target = AllyTarget.Yours;

        var foe = await Enemy("Fighter", 6f, still: true);
        await With("Fighter", 1, clear: false);
        Tuning.StartFights = false;
        await Frames(180);
        bool waited = First.Brain.Foe == null;
        foe.Combatant.Take(new HitInfo { Source = Self, Damage = 5f, Direction = Vector3.Forward });
        await Frames(30);
        Check("Not starting fights, they wait for the first blow", waited && First.Brain.Foe == foe.Combatant);
        Tuning.StartFights = true;
        foe.Combatant.Yielded = 5f;
        await Frames(30);
        Check("Whoever gives up is left alone", First.Brain.Foe == null);

        await With("Fighter", 1);
        var dummy = new CombatDummy { Position = Open + new Vector3(0f, 0f, -5f) };
        _player.GetParent().AddChild(dummy);
        Tuning.Practice = false;
        await Frames(120);
        waited = First.Brain.Foe == null;
        Tuning.Practice = true;
        await Frames(60);
        Check("Practice enemies only if wanted", waited && First.Brain.Foe == dummy.Combatant);
        dummy.QueueFree();

        foe = await Enemy("Fighter", 12f, still: true);
        await With("Fighter", 1, clear: false);
        Tuning.Range = 8f;
        await Frames(120);
        bool left = First.Brain.Foe == null;
        Tuning.Range = 14f;
        await Frames(60);
        Check("Only so far from the player", left && First.Brain.Foe == foe.Combatant);
        _player.GlobalPosition = new Vector3(50f, 0.05f, -5f);
        await Frames(360);
        Check("And they break off when the player leaves", First.Brain.Foe != foe.Combatant && Far(First) < 6f, $"{Far(First):0.0} m, {First.Brain.Doing}, on {First.Brain.Foe?.Body.GetPath()} {First.Brain.Foe?.Body.GlobalPosition}");
    }

    private async Task Falls()
    {
        await With("Boxer", 1);
        Tuning.DownTime = 1f;
        await Frames(2);
        First.Combatant.Suffer(9999f);
        await Frames(30);
        bool down = !First.Combatant.IsAlive;
        await Frames(60);
        Check("Down, and up again after as long as set", down && First.Combatant.IsAlive);
        Tuning.GetUp = false;
        First.Combatant.Suffer(9999f);
        await Frames(120);
        Check("Or not at all", !First.Combatant.IsAlive);
        Tuning.CanFall = false;
        await Frames(5);
        bool back = First.Combatant.IsAlive;
        for (int i = 0; i < 20; i++) { First.Combatant.Suffer(50f); await Frames(1); }
        Check("Or never beaten", back && First.Combatant.IsAlive, $"{First.Combatant.Health:0}");
        (Tuning.GetUp, Tuning.CanFall, Tuning.DownTime) = (true, true, 8f);
        _player.AlliesOn = false;
        await Frames(3);
        Check("Switched off, gone", !_player.GetParent().GetChildren().OfType<ClassAlly>().Any());
    }

    // Every control on the page changes something of its own
    private async Task Menu()
    {
        await With("Fighter", 1);
        var menu = _player.GetParent().GetNode<PauseMenu>("PauseMenu");
        menu.Open();
        string State() => string.Join(" ", typeof(AllyTuning).GetProperties().Where(p => p.CanWrite && p.Name is not (nameof(EnemyTuning.Mind) or nameof(EnemyTuning.Tough) or nameof(EnemyTuning.HealChance) or nameof(EnemyTuning.LearnRepeats))).Select(p => $"{p.Name}={p.GetValue(Tuning)}")) + $" On={_player.AlliesOn} Count={_player.AllyCount} Kind={_player.AllyKind}";
        var page = menu.FindChildren("*", "CheckButton", true, false).Cast<CheckButton>().Single(b => b.Text == "Allies").GetParent();
        var dead = "";
        var touched = new System.Collections.Generic.HashSet<string>();
        int controls = 0;
        void Try(string name, Action change, Action back)
        {
            string was = State();
            change();
            var now = State().Split(' ').Except(was.Split(' ')).ToArray();
            back();
            controls++;
            if (now.Length != 1 || State() != was || !touched.Add(now[0].Split('=')[0])) dead += $" {name} ({string.Join(", ", now)})";
        }
        foreach (var button in page.FindChildren("*", "CheckButton", true, false).Cast<CheckButton>()) { bool was = button.ButtonPressed; Try(button.Text, () => button.ButtonPressed = !was, () => button.ButtonPressed = was); }
        foreach (var slider in page.FindChildren("*", "HSlider", true, false).Cast<HSlider>()) { double was = slider.Value; Try(((Label)slider.GetParent().GetChild(0)).Text, () => slider.Value = was + slider.Step, () => slider.Value = was); }
        foreach (var choice in page.FindChildren("*", "OptionButton", true, false).Cast<OptionButton>())
        {
            int was = choice.Selected;
            void Pick(int i) { choice.Select(i); choice.EmitSignal(OptionButton.SignalName.ItemSelected, i); }
            Try(((Label)choice.GetParent().GetChild(0)).Text, () => Pick(was == 0 ? 1 : 0), () => Pick(was));
        }
        int settings = State().Split(' ').Length;
        Check("Every switch, slider and choice changes its own setting", dead == "" && controls == settings, $"{controls} controls, {settings} settings{dead}");
        menu.Close();
        await Frames(3);
        var stations = _player.GetParent().GetNode<TestStations>("Stations");
        _player.AlliesOn = false;
        stations.Go(Array.FindIndex(TestStations.All, s => s.Title == "Allies beside you"));
        await Frames(3);
        Check("The station has both", _player.AlliesOn && _player.FoesOn && _player.Allies.All(a => Far(a) < 3f));
    }

    // Every class finds its way to an enemy and hurts them
    private async Task Fights(string name)
    {
        var foe = await Enemy("Generalist", 7f, still: true);
        foe.Combatant.MaxHealth = foe.Combatant.Health = 100000f;
        await With(name, 1, clear: false);
        Tuning.Damage = 1f;
        float lost = 0f;
        int blows = 0;
        foe.Combatant.Struck += (_, _, damage) => { if (damage > 0f) { blows++; lost += damage; } };
        for (int i = 0; i < 1500; i++) { await Frames(1); foe.Combatant.Health = foe.Combatant.MaxHealth; }
        Check($"{name} fights", blows >= 4, $"{blows} blows, {lost:0} damage in 25 s, {Far(First):0.0} m from the player");
        Tuning.Damage = 0.5f;
    }

    // What six of them and eight enemies cost, beside none
    private async Task Cost()
    {
        await Clear();
        async Task<double> Time() { var watch = System.Diagnostics.Stopwatch.StartNew(); for (int i = 0; i < 600; i++) { await Frames(1); Self.Health = Self.MaxHealth; } return watch.Elapsed.TotalMilliseconds / 600; }
        await Frames(60);
        double none = await Time();
        (_player.AllyCount, _player.FoeCount) = (6, 8);
        _player.AlliesOn = _player.FoesOn = true;
        await Frames(60);
        double all = await Time();
        Check("Six and eight fit in a frame", all - none < 12.0, $"{none:0.00} ms without, {all:0.00} ms with");
    }

    private float Far(Node3D who) => who.GlobalPosition.DistanceTo(_player.GlobalPosition);

    // The campaign: past the shut door, against a wave, and no trouble with the guests
    private async Task InTheTavern()
    {
        await Clear();
        _player.GoTo(TavernCampaign.Start, Mathf.Pi, 10);
        var game = TavernCampaign.Open(_player);
        await Frames(20);
        await With("Fighter", 2, false);
        var guests = game.GetChildren().OfType<CombatDummy>().Where(d => d is not ClassEnemy).ToArray();
        _player.GlobalPosition = TavernCampaign.Site + new Vector3(0f, 0.1f, -12f);
        await Frames(240);
        Check("They leave the guests alone", guests.Length > 0 && guests.All(g => g.Combatant.Health == g.Combatant.MaxHealth) && _player.Allies.All(a => a.Brain.Foe == null), $"{guests.Length} guests, {First.Brain.Doing}");
        Self.Invulnerable = 1000f;
        _player.GlobalPosition = TavernCampaign.Site + new Vector3(0f, 0.1f, 2f);
        int frames = await Until(() => game.Left > 0, 400);
        var foes = game.Foes.ToArray();
        bool In(ClassAlly a) => a.GlobalPosition.Z - TavernCampaign.Site.Z > -6f;
        await Until(() => _player.Allies.All(In), 600);
        Check("They get in though the door has shut", frames < 400 && _player.Allies.All(In), string.Join(", ", _player.Allies.Select(a => $"{a.GlobalPosition.Z - TavernCampaign.Site.Z:0.0}")));
        await Until(() => foes.Any(f => f.Combatant.Health < f.Combatant.MaxHealth), 900);
        Check("And fight the wave", foes.Any(f => f.Combatant.Health < f.Combatant.MaxHealth), string.Join(", ", foes.Select(f => $"{f.Kind} {f.Combatant.Health:0}/{f.Combatant.MaxHealth:0}")));
        Tuning.DrawFire = false;
        await Until(() => foes.All(f => f.Brain.Foe?.Body is not ClassAlly), 120);
        await Frames(60);
        Check("The switch keeps the wave off them", foes.All(f => f.Brain.Foe?.Body is not ClassAlly));
        Tuning.DrawFire = true;
    }

    private StaticBody3D Block(Vector3 size, Vector3 at)
    {
        var block = new StaticBody3D { Position = at };
        block.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        _player.GetParent().AddChild(block);
        return block;
    }

    private async Task Clear()
    {
        _player.AlliesOn = false;
        _player.FoesOn = true;
        _player.FoesOn = false;
        foreach (var ally in _player.GetParent().GetChildren().OfType<Ally>()) ally.QueueFree();
        _player.GoTo(Open, 0f, 10);
        Self.MaxHealth = Self.Health = 10000f;
        await Frames(3);
    }

    private async Task With(string kind, int count, bool clear = true)
    {
        if (clear) await Clear();
        _player.AlliesOn = false;
        (_player.AllyKind, _player.AllyCount) = (kind, count);
        _player.AlliesOn = true;
        await Frames(2);
    }

    // An enemy so far ahead of the player. A still one only stands there
    private async Task<ClassEnemy> Enemy(string kind, float far, bool still = false, float side = 0f, bool clear = true)
    {
        if (clear) await Clear();
        var tuning = new EnemyTuning { Attack = !still, Chase = !still, Block = !still, Dodge = !still };
        var foe = _player.AddFoe(kind, Open + new Vector3(side, 0f, -far), new EnemySquad(tuning) { Spares = c => still || (!Tuning.DrawFire && c.Body is ClassAlly) });
        await Frames(2);
        return foe;
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<int> Until(Func<bool> done, int most) { int i = 0; for (; i < most && !done(); i++) await Frames(1); return i; }

    private void Check(string what, bool ok, string detail = "")
    {
        GD.Print($"{(ok ? "ok  " : "FAIL")} {what}{(detail == "" ? "" : $": {detail}")}");
        if (!ok) _failures++;
    }
}
