using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Headless test of the tavern campaign: on foot from the street to the win, then falling, leaving and the settings.
// Run: godot --headless --fixed-fps 60 --path . res://tests/campaign_test.tscn -- --part=1   (1 to 4, or none for all)
public partial class CampaignTest : Node
{
    private Node3D _map;
    private DemoPlayer _player;
    private TavernCampaign _game;
    private int _failures;
    private Combatant Self => _player.Classes.Self;
    private Vector3 At => _player.GlobalPosition - TavernCampaign.Site;

    public override async void _Ready()
    {
        AddChild(_map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _player = _map.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseClass("Fighter");
        int part = 0;
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--part=")) part = arg[7..].ToInt();
        try
        {
            if (part is 0 or 1) await Through();
            if (part is 0 or 2) { await Falls(); await Leaves(); }
            if (part is 0 or 3) await Settings();
            if (part is 0 or 4) await Things();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Through()
    {
        await Begin();
        Check("Starts in the street, outside the front door", _game.Now == TavernCampaign.Part.Tavern && At.Z < -26f && _player.IsOnFloor(), $"{At}");
        await Walk(() => _game.Now == TavernCampaign.Part.Waves, 1500);
        Check("On foot through the tavern to the back room", _game.Now == TavernCampaign.Part.Waves, $"{At}");
        await Frames(40);
        Vector3 inside = At;
        _player.Rotation = Vector3.Zero;
        await Walk(() => false, 90);
        Check("The door shuts behind", At.Z > -6f, $"{inside.Z:0.0} to {At.Z:0.0}");
        for (int wave = 1; wave <= TavernCampaign.Rules.Waves; wave++)
        {
            await Until(() => _game.Wave == wave && _game.Left > 0, 400);
            int due = TavernCampaign.Rules.FirstWave + (wave - 1) * TavernCampaign.Rules.MoreEachWave;
            Check($"Wave {wave}", _game.Wave == wave && _game.Left == due, $"{_game.Left} of {due}: {string.Join(", ", _game.Foes.Select(f => f.Kind))}");
            _player.GlobalPosition = TavernCampaign.Site + new Vector3(0f, 0.1f, 4f);
            Self.Invulnerable = 1000f;
            await Until(() => _game.Foes.All(Here), 600);
            Check("All of them find the player", _game.Foes.All(Here), Where());
            foreach (var foe in _game.Foes.ToArray()) Finish(foe);
            await Frames(5);
        }
        Check("Then the boss's door opens", _game.Now == TavernCampaign.Part.WavesWon, $"{_game.Now}");
        await Frames(60);
        _player.GlobalPosition = TavernCampaign.Site + new Vector3(0f, 0.1f, 10f);
        _player.Rotation = new Vector3(0f, Mathf.Pi, 0f);
        await Walk(() => _game.Now == TavernCampaign.Part.Boss, 600);
        Check("On foot to the boss", _game.Boss != null && _game.Left == 1, $"{At}");
        var boss = _game.Boss;
        var model = boss.FindChildren("*", "Skeleton3D", true, false).Cast<Skeleton3D>().First();
        await Frames(3);
        float head = model.ToGlobal(model.GetBoneGlobalPose(model.FindBone("mixamorig_Head") is var b and >= 0 ? b : Head(model)).Origin).Y;
        Check("Bigger than the others", head > 1.9f && boss.Combatant.Height > 2f && boss.Combatant.Weight > 1.5f, $"head at {head:0.00} m, {boss.Combatant.Height:0.00} m tall, weight {boss.Combatant.Weight:0.0}");
        Self.Invulnerable = 0f;
        float health = Self.Health;
        await Until(() => Self.Health < health, 900);
        Check("The boss comes and hits", Self.Health < health, $"{health:0} to {Self.Health:0}");
        Self.Invulnerable = 1000f;
        boss.Combatant.Take(new HitInfo { Source = Self, Damage = boss.Combatant.Health * 0.55f, Direction = Vector3.Back, Unblockable = true });
        await Frames(5);
        Check("Half beaten, calls for help", _game.Left == 1 + TavernCampaign.Rules.Helpers, $"{_game.Left}, boss at {boss.Combatant.Health / boss.Combatant.MaxHealth:0.00}");
        await Until(() => _game.Foes.All(Here), 600);
        Check("The help comes too", _game.Foes.All(Here), Where());
        Finish(boss);
        await Frames(5);
        Check("Blows alone only break his balance", boss.Combatant is { IsAlive: true, Staggered: > 0f } && _game.Now == TavernCampaign.Part.Boss, $"{boss.Combatant.Health}");
        int beaten = _game.Beaten;
        _player.Classes.Spare(boss.Combatant);
        await Frames(5);
        Check("Spared, he counts as beaten", _game.Beaten == beaten + 1 && boss.Combatant.IsAlive, $"{_game.Beaten}");
        Check("The boss down is the win", _game.Now == TavernCampaign.Part.Won, $"{_game.Now}");
        ProcessMode = ProcessModeEnum.Always;
        for (int i = 0; i < 240 && !GetTree().Paused; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var again = _game.FindChildren("*", "Button", true, false).Cast<Button>().FirstOrDefault(n => n.Text == "Play again");
        Check("And the end is shown", GetTree().Paused && again is { } a && a.IsVisibleInTree() && a.HasFocus());
        GetWindow().Size = new(1152, 648);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        Vector2 screen = GetViewport().GetVisibleRect().Size, middle = again?.GetGlobalRect().GetCenter() ?? Vector2.Zero;
        Check("In the middle of the screen", Mathf.Abs(middle.X - screen.X * 0.5f) < 2f && middle.Y > screen.Y * 0.4f, $"{middle} of {screen}");
        again?.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(10);
        Check("Play again is back in the street", !GetTree().Paused && _game.Now == TavernCampaign.Part.Tavern && At.Z < -26f && _game.Foes.Count == 0, $"{At}");
    }

    private static int Head(Skeleton3D s) => Enumerable.Range(0, s.GetBoneCount()).First(i => s.GetBoneName(i).ToString().ToLower().Contains("head"));

    // Where it can hit the player: right there or, for those who shoot and cast, as far off as their moves reach with nothing in between
    private bool Here(ClassEnemy foe)
    {
        var book = EnemyPlaybook.For(foe.Kind);
        float far = foe.GlobalPosition.DistanceTo(_player.GlobalPosition);
        return foe.Brain.Fighting && (far < 7f || book.KeepsAway && far < book.Moves.Max(m => m.To) && foe.Classes.Striker.CanSee(Self));
    }

    private string Where() => string.Join(", ", _game.Foes.Select(f => $"{f.Kind} {f.GlobalPosition.X - TavernCampaign.Site.X:0.0} {f.GlobalPosition.Z:0.0} {f.Brain.Doing}")) + $"; player {At.X:0.0} {At.Z:0.0}";

    private async Task Falls()
    {
        await Begin();
        await ToWave(2);
        Self.Invulnerable = 0f;
        Self.Take(new HitInfo { Damage = 10000f, Direction = Vector3.Back, Unblockable = true });
        await Frames(20);
        Check("Knocked out", !Self.IsAlive && _game.Falls == 1);
        await Until(() => Self.IsAlive && _game.Left > 0 && _game.Foes.All(f => f.Combatant.IsAlive), 600);
        Check("Comes round in the same room, against the same wave", Self.IsAlive && At.Z is > -6f and < -2f && _game.Wave == 2 && _game.Left == 4, $"{At}, wave {_game.Wave}, {_game.Left}");
        // In the corner of a side room, with someone against the wall on the other side of it
        foreach (var foe in _game.Foes.Skip(1).ToArray()) Finish(foe);
        Self.Invulnerable = 1000f;
        foreach (float side in new[] { -1f, 1f })
        {
            var hunter = _game.Foes.First(f => f.Combatant.IsAlive);
            _player.GlobalPosition = TavernCampaign.Site + new Vector3(10.7f * side, 0.1f, 6.5f);
            hunter.GlobalPosition = TavernCampaign.Site + new Vector3(9.5f * side, 0.1f, 11f);
            await Frames(5);
            bool hidden = !hunter.Classes.Striker.CanSee(Self);
            int found = await Until(() => hunter.Classes.Striker.CanSee(Self), 480);
            Check($"Nobody is safe in the {(side < 0f ? "left" : "right")} side room", hidden && found < 480, $"{found} frames, {Where()}");
        }
        Self.Invulnerable = 0f;
        // Between two waves, the one beaten stays beaten
        foreach (var foe in _game.Foes.ToArray()) Finish(foe);
        await Frames(10);
        Self.Take(new HitInfo { Damage = 10000f, Direction = Vector3.Back, Unblockable = true });
        await Until(() => Self.IsAlive && _game.Wave == 3 && _game.Left > 0, 600);
        Check("Down between waves, the next one follows", _game.Wave == 3 && _game.Left == 5, $"wave {_game.Wave}, {_game.Left}");
        foreach (var foe in _game.Foes.ToArray()) Finish(foe);
        await Frames(10);
        _player.GlobalPosition = TavernCampaign.Site + new Vector3(0f, 0.1f, 17f);
        await Frames(10);
        Self.Invulnerable = 1000f;
        _game.Boss.GlobalPosition = _player.GlobalPosition + Vector3.Up * 1.9f;
        int perched = await Until(() => _game.Boss.GlobalPosition.Y < 0.6f, 200);
        Check("Nobody stays standing on the player's head", perched < 90, $"{perched} frames");
        Finish(_game.Boss, 0.6f);
        await Frames(10);
        Self.Invulnerable = 0f;
        Self.Take(new HitInfo { Damage = 10000f, Direction = Vector3.Back, Unblockable = true });
        await Until(() => !Self.IsAlive, 30);
        await Until(() => Self.IsAlive, 600);
        await Frames(5);
        Check("Down in the hall, the boss is whole again and alone", _game.Now == TavernCampaign.Part.Boss && _game.Left == 1 && At.Z > 14f && _game.Boss.Combatant.Health >= _game.Boss.Combatant.MaxHealth - 0.1f, $"{_game.Left}, {At}");
    }

    private async Task Leaves()
    {
        await Begin();
        await ToWave(1);
        var world = _map.GetNode<WorldEnvironment>("WorldEnvironment");
        Check("Night outside", world.Environment.BackgroundMode == Godot.Environment.BGMode.Color);
        Check("The player's own enemies stay off", !_player.FoesOn && _player.FoeTuning.Health == 1f && _player.FoeTuning.Sight == 16f);
        _player.FoesOn = true;
        await Frames(5);
        Check("Both kinds at once", _player.Foes.Count == _player.FoeCount && _game.Left == 3, $"{_player.Foes.Count}");
        _player.FoesOn = false;
        await Frames(5);
        Check("Switching those off leaves the campaign's", _game.Left == 3 && _player.Foes.Count == 0, $"{_player.Foes.Count}");
        _map.GetNode<TestStations>("Stations").Go(0);
        await Frames(5);
        Check("Going elsewhere takes it all down", _map.GetNodeOrNull("TavernCampaign") == null && _player.Foes.Count == 0 && world.Environment.BackgroundMode == Godot.Environment.BGMode.Sky);
        await Begin();
        Check("And back again", _game.Now == TavernCampaign.Part.Tavern && _player.IsOnFloor());
    }

    private async Task Settings()
    {
        var rules = TavernCampaign.Rules;
        var menu = _map.GetNode<PauseMenu>("PauseMenu");
        menu.Open();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        var start = menu.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == "Start the tavern campaign");
        (rules.Waves, rules.FirstWave, rules.FoeHealth, rules.Helpers) = (1, 8, 0.1f, 0);
        start.EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(10);
        _game = _map.GetNodeOrNull<TavernCampaign>("TavernCampaign");
        Check("The pause menu starts it", _game != null && !menu.Visible && At.Z < -26f, $"{At}");
        await ToWave(1);
        Check("Eight in one wave, frail", _game.Left == 8 && _game.Foes.All(f => f.Combatant.MaxHealth < 20f), $"{_game.Left}, {_game.Foes.Max(f => f.Combatant.MaxHealth):0}");
        foreach (var foe in _game.Foes.ToArray()) Finish(foe);
        await Frames(5);
        Check("The only wave", _game.Now == TavernCampaign.Part.WavesWon);
        _player.GlobalPosition = TavernCampaign.Site + new Vector3(0f, 0.1f, 17f);
        await Frames(10);
        Finish(_game.Boss, 0.6f);
        await Frames(10);
        Check("No helpers when none are asked for", _game.Left == 1);
    }

    // --- helpers

    // Furniture and bottles to fight with
    private async Task Things()
    {
        var rules = TavernCampaign.Rules;
        await Begin();
        string Laid() => string.Join(" ", _game.Things.Standing.Select(p => $"{p.Kind.Name}{p.GlobalPosition.X:0.0},{p.GlobalPosition.Z:0.0}"));
        async Task<string> Layout(int number) { rules.Layout = number; _game.Restart(); string laid = Laid(); await Frames(2); return laid; }
        string first = await Layout(0), second = await Layout(0);
        Check("Another layout each time", first != second && first != "", $"{first.Length} and {second.Length}");
        string seven = await Layout(7), eight = await Layout(8), again = await Layout(7);
        Check("The same number lays the same things out", seven == again && seven != eight, seven[..40]);
        foreach (int number in new[] { 7, 8, 9, 10 })
        {
            await Layout(number);
            var was = _game.Things.Standing.ToDictionary(p => p, p => (p.GlobalPosition, p.Kind.Name));
            int[] rooms = [was.Count(p => Room(p.Value.Item1.Z) == 0), was.Count(p => Room(p.Value.Item1.Z) == 1), was.Count(p => Room(p.Value.Item1.Z) == 2)];
            Check($"Layout {number}: some in every room", rooms.All(r => r >= 5), string.Join(", ", rooms));
            await Frames(120);
            var gone = was.Where(p => !IsInstanceValid(p.Key) || p.Key.IsBroken || p.Key.GlobalPosition.DistanceTo(p.Value.Item1) > 0.35f).ToList();
            Check("They stay where they are put", gone.Count == 0, string.Join("; ", gone.Select(p => $"{p.Value.Name} at {p.Value.Item1 - TavernCampaign.Site:0.0} to {(IsInstanceValid(p.Key) ? $"{p.Key.GlobalPosition - TavernCampaign.Site:0.0}" : "gone")}")));
        }
        rules.Clutter = 2f; await Layout(7); int many = _game.Things.Count;
        rules.Clutter = 1f; await Layout(7); int usual = _game.Things.Count;
        rules.Clutter = 0f; await Layout(7);
        Check("The slider sets how many", many > usual * 1.3f && _game.Things.Count == 0, $"{_game.Things.Count}, {usual}, {many}");
        rules.Clutter = 1f; await Layout(7);

        await ToWave(1);
        Self.Invulnerable = 1000f;
        var prop = _game.Things.Standing.Where(p => p.CanLift && !p.Kind.Heavy && Room(p.GlobalPosition.Z) == 1).OrderBy(p => p.GlobalPosition.DistanceTo(_player.GlobalPosition)).First();
        foreach (var other in _game.Foes.Skip(1).ToArray()) Finish(other);
        var foe = _game.Foes[0];
        _player.GlobalPosition = prop.GlobalPosition with { Y = 0.1f } + Vector3.Back * 0.9f;
        _player.Rotation = Vector3.Zero;
        await Frames(10);
        await Press("attack");
        await Frames(30);
        Check($"The attack button picks up a {prop.Kind.Name}", _player.PropHands.Held == prop, $"near {_player.PropHands.Near?.Kind.Name}, free {_player.PropHands.HandsFree}");
        float health = foe.Combatant.Health;
        for (int i = 0; i < 600 && foe.Combatant.Health >= health; i++)
        {
            Vector3 to = foe.GlobalPosition - _player.GlobalPosition;
            _player.Rotation = new(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
            if (to.Length() < 1.9f) _player.PropHands.Swing();
            await Frames(1);
        }
        Check("It hurts an enemy", foe.Combatant.Health < health, $"{health:0} to {foe.Combatant.Health:0}");
        _game.Restart();
        await Frames(5);
        Check("Starting over empties the hands", _player.PropHands.Held == null, "");
        _player.PropSpots.On = false;
        await Frames(3);
        Check("The switch for props clears the tavern too", !_game.Things.Standing.Any(), $"{_game.Things.Standing.Count()}");
        _player.PropSpots.On = true;
        rules.Layout = 0;
    }

    private static int Room(float z) => z - TavernCampaign.Site.Z < -6f ? 0 : z - TavernCampaign.Site.Z < 14f ? 1 : 2;

    private async Task Press(string action) { Input.ActionPress(action); await Frames(3); Input.ActionRelease(action); }

    private async Task Begin()
    {
        var stations = _map.GetNode<TestStations>("Stations");
        stations.Go(Array.FindIndex(TestStations.All, s => s.Title == TavernCampaign.Title));
        _game = _map.GetNode<TavernCampaign>("TavernCampaign");
        await Frames(20);
    }

    private async Task ToWave(int wave)
    {
        Self.Invulnerable = 1000f;
        _player.GlobalPosition = TavernCampaign.Site + new Vector3(0f, 0.1f, -3f);
        for (int i = 0; i < 1200 && !(_game.Wave == wave && _game.Left > 0); i++)
        {
            if (_game.Wave < wave) foreach (var foe in _game.Foes.ToArray()) if (foe.Combatant.IsAlive) Finish(foe);
            await Frames(1);
        }
    }

    // Low, or a Capoeirista ducks it
    private void Finish(ClassEnemy foe, float share = 1f)
    {
        if (share < 1f) { foe.Combatant.Health = foe.Combatant.MaxHealth * (1f - share); return; }
        for (int i = 0; i < 10 && foe.Combatant.IsAlive; i++) { foe.Combatant.Invulnerable = 0f; foe.Combatant.Take(new HitInfo { Source = Self, Damage = 100000f, Direction = Vector3.Back, Unblockable = true, Swept = true }); }
    }

    private async Task Walk(Func<bool> there, int most)
    {
        Input.ActionPress("forward");
        await Until(there, most);
        Input.ActionRelease("forward");
    }

    private async Task<int> Until(Func<bool> done, int most) { int i = 0; for (; i < most && !done(); i++) await Frames(1); return i; }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private void Check(string what, bool ok, string saw = "") { if (!ok) _failures++; GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(saw == "" ? "" : "  (" + saw + ")")}"); }
}
