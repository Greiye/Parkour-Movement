using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The Duelist's moves through its own buttons, alone and against a swordsman who does as told, and an enemy of the class.
// Run: godot --headless --fixed-fps 60 --path . res://tests/duelist_test.tscn
public partial class DuelistTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private const string Steer = ClassController.SteerAction, Swing = ClassController.SwingAction, Draw = ClassController.SwordAction;
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;
    private readonly List<BladeMeeting> _met = new();

    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;
    private ClassKit Kit => Classes.Kit;
    private Combatant Self => Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private Sword Mine => Classes.Sword;
    private Sword Theirs => _foe.Sword;
    private float Dealt => 100f - Foe.Health;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        Motor.ClumsyMovement = false;
        _player.BodyParts = false;
        _player.Enemies = false;
        Mine.Met += (kind, _, _) => _met.Add(kind);
        try
        {
            await Alone();
            await Lunges();
            await Beats();
            await Feints();
            await Ripostes();
            await Moving();
            await BareHands();
            await Tuning();
            await Enemy();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Alone()
    {
        await Ready(null);
        Check("Ready to fight is sword in hand", Mine.Drawn && Classes.SwordTakes(PadSlot.LT) && Classes.SwordTakes(PadSlot.X), "");
        foreach (string move in new[] { Swing, "duel_lunge", "duel_beat", "duel_feint", "duel_riposte" })
        {
            await Ready(null);
            await Tap(move);
            bool busy = await Until(() => Mine.State == SwordState.WindUp, 3);
            Check($"{move} with nobody there", busy, $"{Mine.State}");
            await Frames(50);
        }
        await Ready(null);
        Lean(1f, 0f);
        await Frames(30);
        float from = _player.GlobalPosition.X;
        Input.ActionPress("right");
        await Tap("duel_step");
        await Frames(6);
        bool up = Mine.Steering && Mine.Spot.X > 0.5f;
        await Frames(12);
        Free();
        Check("It steps with the blade still up", up && Mathf.Abs(_player.GlobalPosition.X - from) > 1.2f, $"steering {up}, {_player.GlobalPosition.X - from} m");
    }

    private async Task Lunges()
    {
        await Ready(2.9f);
        Bare();
        await Tap(Swing);
        await Frames(50);
        float swing = Dealt;
        await Ready(2.9f);
        Bare();
        await Tap("duel_lunge");
        await Frames(50);
        Check("A lunge reaches who a swing can't", swing <= 0f && Dealt > 10f, $"swing {swing}, lunge {Dealt}");
        float apart = _foe.GlobalPosition.DistanceTo(_player.GlobalPosition);
        Check("And stops short of them", apart > 0.8f, $"{apart} m");
    }

    private async Task Beats()
    {
        // On guard square in the way, which stops a plain cut
        await Guarded(new(-1f, 0f));
        Lean(1f, 0f);
        await Frames(35);
        await Tap("duel_beat");
        await Until(() => Foe.Exposed > 0f, 40);
        Check("A beat knocks a guard aside", _met.Contains(BladeMeeting.Beat) && Foe.Exposed > 0f && Foe.Health >= 100f && Foe.Armed, $"{string.Join(' ', _met)}, exposed {Foe.Exposed}");
        Check("And opens a riposte", Kit.Counter == PadSlot.RT && Kit.Label(PadSlot.RT) == "Riposte" && Kit.Label(PadSlot.B) == "Disarm", $"{Kit.Label(PadSlot.RT)}, {Kit.Label(PadSlot.B)}");
        await Until(() => Mine.CanCut, 40);
        await Tap("duel_beat");
        await Until(() => !Foe.Armed, 50);
        Check("Another disarms them", !Foe.Armed && !Theirs.Drawn && Mine.Drawn, $"armed {Foe.Armed}");
        Free();
        DuelistKit.Rules.Disarms = false;
        await Guarded(new(-1f, 0f));
        Foe.Exposed = 3f;
        await Tap("duel_beat");
        await Frames(50);
        Check("Not with disarms switched off", Foe.Armed && Theirs.Drawn, $"armed {Foe.Armed}");
        DuelistKit.Rules = new();
        Free();
    }

    private async Task Feints()
    {
        await Guarded(new(-1f, 0f));
        Lean(1f, 0f);
        await Frames(35);
        await Tap("duel_feint");
        await Frames(2);
        bool shown = Foe != null && Self.BlowIn > 0f;
        await Until(() => Mine.State == SwordState.Recover, 40);
        Check("A feint shows a cut and lands none, with the blade across", shown && Mine.Spot.X < -0.5f && Foe.Health >= 100f && _met.Count == 0, $"seen {shown}, at {Mine.Spot}, {Foe.Health}");
        Free();
        await Until(() => Mine.CanCut, 20);
        await Tap(Swing);
        await Frames(45);
        Check("The cut from the other side gets past", Dealt > 10f, $"{Dealt}");
        await Guarded(new(-1f, 0f));
        Lean(1f, 0f);
        await Frames(35);
        await Tap(Swing);
        await Frames(3);
        await Tap("duel_feint");
        await Frames(4);
        Check("It calls off a swing begun", Mine.State is SwordState.Recover or SwordState.Ready && Foe.Health >= 100f && Mine.Spot.X < 0f, $"{Mine.State}, {Mine.Spot}");
        Free();
    }

    private async Task Ripostes()
    {
        await Ready(1.35f);
        Bare();
        await Tap("duel_riposte");
        await Frames(45);
        float plain = Dealt;
        Check("RT alone is a plain cut", plain > 10f, $"{plain}");

        // Their cut stopped on the blade, then RT
        await Ready(1.35f);
        Lean(-1f, 0f);
        (Theirs.Steering, Theirs.Steer) = (true, new(1f, 0f));
        await Frames(35);
        Theirs.Swing();
        bool open = await Until(() => Kit.Counter != null, 60);
        await Until(() => Mine.CanCut, 20);
        await Tap("duel_riposte");
        int took = 0;
        while (Dealt <= 0f && took++ < 60) await Frames(1);
        Check("A blow stopped opens a riposte, quicker and harder", open && Self.Health >= Self.MaxHealth && Dealt > plain * 1.4f && took < 22, $"open {open}, {plain} then {Dealt}, after {took} frames");
        Check("One for each", Kit.Counter == null, "");
        Free();

        // How much easier the parry is than anyone else's
        async Task<int> Parried(string name)
        {
            int good = 0;
            for (int late = 0; late <= 18; late += 2)
            {
                await Ready(1.35f, name);
                Lean(0.5f, 0f);
                (Theirs.Steering, Theirs.Steer) = (true, new(1f, 0f));
                await Frames(35);
                _met.Clear();
                Theirs.Swing();
                await Frames(late);
                Lean(-1f, 0f);
                await Until(() => Theirs.State == SwordState.Swing, 40);
                await Until(() => Theirs.State != SwordState.Swing, 60);
                if (_met.Contains(BladeMeeting.Parry)) good++;
                Free();
            }
            return good;
        }
        int mine = await Parried("Duelist"), theirs = await Parried("Fighter");
        Check("It parries over a longer time than a Fighter", mine > theirs, $"{mine} moments of 10 against {theirs}");
    }

    private async Task Moving()
    {
        foreach (bool drawn in new[] { true, false })
        {
            await Ready(7f);
            Bare();
            if (!drawn) { await Tap(Draw); await Frames(3); }
            Input.ActionPress("forward");
            Input.ActionPress("sprint");
            float Far() => _player.GlobalPosition.DistanceTo(_foe.GlobalPosition);
            await Until(() => Far() < 4.5f, 120);
            await Tap("duel_step");
            await Until(() => Far() < 2.4f, 60);
            bool slides = Motor.IsSliding;
            string label = Kit.Label(PadSlot.RT);
            await Tap("duel_riposte");
            await Frames(30);
            Free();
            Check($"RT in a slide, sword {(drawn ? "out" : "away")}: {label}", slides && Dealt > 5f && label == (drawn ? "Running slash" : "Flying kick"), $"slides {slides}, {Dealt}");
        }
        _player.UseClass("Duelist");
        await Ready(null);
        Input.ActionPress("forward");
        Input.ActionPress("sprint");
        await Frames(20);
        await Tap("duel_step");
        await Frames(6);
        bool sliding = Motor.IsSliding;
        await Tap("duel_steer");
        await Frames(2);
        bool up = Self.Parrying > 0f;
        var result = Self.Take(new HitInfo { Source = null, Damage = 10f, Direction = Vector3.Back });
        Check("LT in a slide deflects", sliding && up && result == HitResult.Evaded && Self.Health >= Self.MaxHealth, $"slides {sliding}, {result}");
        Check("And opens a riposte", Kit.Counter == PadSlot.RT, "");
        Free();
    }

    private async Task BareHands()
    {
        await Ready(1.2f);
        Theirs.Steering = false;
        await Tap(Draw);
        await Frames(5);
        Check("The sword can be put away", !Mine.Drawn && Classes.InCombat && Kit.Label(PadSlot.X) == "Punch", Kit.Label(PadSlot.X));
        await Tap("duel_cut");
        await Frames(25);
        float punch = Dealt;
        await Tap("duel_lunge");
        await Frames(40);
        Check("Then X punches and Y kicks", punch > 0f && Dealt > punch, $"{punch}, {Dealt}");
        await Ready(1.2f);
        await Tap(Draw);
        await Frames(5);
        await Tap("duel_beat");
        await Frames(20);
        bool kept = Foe.Armed;
        Foe.Exposed = 1f;
        await Tap("duel_beat");
        await Frames(5);
        Check("B takes the sword of someone open, and only then", kept && !Foe.Armed && Mine.Drawn, $"kept {kept}, armed {Foe.Armed}, mine {Mine.Drawn}");
        await Ready(1.2f);
        await Tap(Draw);
        await Frames(5);
        await Tap("duel_riposte");
        await Frames(5);
        Check("RT draws it again", Mine.Drawn, "");
    }

    // What it does to the shared sword goes when the class does
    private async Task Tuning()
    {
        _player.UseClass("Fighter");
        await Frames(2);
        var was = (Mine.Quickness, Mine.ParryTime, Mine.Thickness, Mine.HiltReach, Mine.CatchTime);
        _player.UseClass("Duelist");
        Classes.ToggleSword();
        await Frames(3);
        bool other = Mine.Quickness > was.Quickness && Mine.ParryTime > was.ParryTime && Mine.CatchTime > was.CatchTime;
        _player.UseClass("Fighter");
        await Frames(3);
        Check("Another class gets the sword as it was", other && was == (Mine.Quickness, Mine.ParryTime, Mine.Thickness, Mine.HiltReach, Mine.CatchTime), $"changed {other}");
        await Tap("fighter_light");
        await Frames(3);
        Check("And its own weapon", !Mine.Drawn, "");
        Classes.StandDown();
    }

    private async Task Enemy()
    {
        await Clear();
        _player.UseClass("Fighter");
        Classes.StandDown();
        var squad = new EnemySquad(_player.FoeTuning);
        var foe = _player.AddFoe("Duelist", Open + Vector3.Forward * 8f, squad);
        await Place(Open);
        var its = foe.Classes.Sword;
        // The player's own buttons do nothing to it
        foe.Classes.Engage(null);
        await Frames(5);
        foreach (string a in new[] { Steer, Swing, "look_right" }) Input.ActionPress(a);
        await Frames(4);
        Check("An enemy's sword doesn't hear the player's pad", its.Drawn && !its.Steering && !its.IsBusy, $"drawn {its.Drawn}, {its.State}");
        Free();
        var states = new HashSet<SwordState>();
        bool steered = false;
        float least = Self.Health;
        for (int i = 0; i < 1500; i++)
        {
            await Frames(1);
            states.Add(its.State);
            steered |= its.Steering && its.Spot.Length() > 0.5f;
            least = Mathf.Min(least, Self.Health);
            if (Self.Health < 40f) Self.Restore();
            if (i % 40 == 0) await Tap("fighter_light");
        }
        Check("It comes and cuts", states.Contains(SwordState.Swing) && steered && least < Self.MaxHealth, $"{string.Join(' ', states)}, health down to {least}");
        // On guard for every blow it sees coming, and each one thrown straight at it: in the fight above both are chance
        var tuning = _player.FoeTuning;
        var was = (tuning.Attack, tuning.Dodge, tuning.BlockChance, tuning.Reaction);
        (tuning.Attack, tuning.Dodge, tuning.BlockChance, tuning.Reaction) = (false, false, 1f, 0f);
        int guards = 0;
        for (int i = 0; i < 10; i++)
        {
            // Its answer to the last one over first: it can't guard in the middle of a cut
            await Until(() => foe.Classes.CanAct && its.CanCut && foe.Brain.Doing is not ("blocking" or "attacking") && !Classes.Striker.IsBusy, 150);
            foe.Combatant.Restore();
            Self.Restore();
            Vector3 to = foe.GlobalPosition - _player.GlobalPosition;
            _player.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
            Classes.Striker.Begin(new Strike(3.3f, 1.6f, 10f, 0.35f, 0.3f));
            if (await Until(() => its.Steering && foe.Brain.Doing == "blocking", 50)) guards++;
        }
        (tuning.Attack, tuning.Dodge, tuning.BlockChance, tuning.Reaction) = was;
        Check("And guards with the blade", guards >= 8, $"{guards} of 10");
        Check("Its sword can be taken, and it fetches another", foe.Combatant.Armed, "");
        Classes.TakeWeapon(foe.Combatant);
        await Frames(4);
        bool lost = !its.Drawn && !foe.Combatant.Armed;
        await Frames(240);
        Check("Taken, then another", lost && its.Drawn && foe.Combatant.Armed, $"lost {lost}, drawn {its.Drawn}");
        foe.QueueFree();
    }

    // --- the hall

    // Someone this far off with their sword out, doing nothing. Null for nobody
    private async Task Ready(float? away, string name = "Duelist")
    {
        await Clear();
        if (Kit?.Definition.Name != name) _player.UseClass(name);
        Classes.StandDown();
        await Place(Open);
        Self.Restore();
        if (away is { } far)
        {
            _foe = new CombatDummy { Mode = DummyMode.Sword, Position = Open + Vector3.Forward * far, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
            _scene.AddChild(_foe);
            _foe.Drill.On = false;
        }
        await Tap(Draw);
        await Frames(12);
        if (!Mine.Drawn) { await Tap(Draw); await Frames(12); }
        _met.Clear();
    }

    private async Task Guarded(Vector2 guard)
    {
        await Ready(1.35f);
        (Theirs.Steering, Theirs.Steer) = (true, guard);
        await Frames(35);
    }

    private void Bare() { Theirs.Drawn = false; Foe.Armed = false; }

    private async Task Clear()
    {
        Free();
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        _foe = null;
    }

    private static void Lean(float x, float y)
    {
        Input.ActionPress(Steer);
        foreach (var (action, value) in new[] { ("look_right", x), ("look_left", -x), ("look_up", y), ("look_down", -y) })
            if (value > 0f) Input.ActionPress(action, value); else Input.ActionRelease(action);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }

    private async Task Place(Vector3 at)
    {
        _player.Rotation = Vector3.Zero;
        _player.GlobalPosition = at;
        _player.Velocity = Vector3.Zero;
        Motor.CancelAll();
        await Frames(1);
    }
}
