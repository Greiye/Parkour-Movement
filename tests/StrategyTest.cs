using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Breaking someone's balance and ending it, the kinds of enemy, and what is lying about.
// Run: godot --headless --fixed-fps 60 --path . res://tests/strategy_test.tscn [-- --part=2]   (2 only reports staged fights, for balancing)
public partial class StrategyTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private Node3D _scene;
    private DemoPlayer _player;
    private int _failures;
    private bool _trace;

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private EnemyTuning Tuning => _player.FoeTuning;
    private static string Button => PadLayout.ActionOf(ClassController.ContextSlot);
    private string Said => Classes.Context?.Name ?? "";

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = _player.UseFamiliarity = _player.Motor.ClumsyMovement = false;
        Wounds.Roll = () => 0.95f;
        string arg = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--part="))?[7..], only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--type="))?[7..];
        _trace = OS.GetCmdlineUserArgs().Contains("--trace");
        try
        {
            if (arg != "2") { await Tough(); await Endings(); await TapOrHold(); await Balance(); await Pushes(); await Furniture(); await Tables(); Learns(); await Kinds(); await NoTakingBack(); }
            if (arg == "2") foreach (var type in EnemyType.All) if (only == null || only == type.Name) await Fights(type);
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static HitInfo Blow(Combatant by, float damage, float poise, BodyZone[] on = null) => new() { Source = by, Damage = damage, Poise = poise, Direction = Vector3.Forward, On = on };

    private async Task Tough()
    {
        await Stand("Fighter");
        var foe = Dummy(1.4f);
        foe.Combatant.Tough = true;
        await Frames(3);
        for (int i = 0; i < 100; i++) foe.Combatant.Take(Blow(Self, 5f, 0f));
        Check("A tough one is still up after 500 damage", foe.Combatant.IsAlive && foe.Combatant.Health > 0f, $"{foe.Combatant.Health}");
        Check("And has lost its balance", foe.Combatant.Staggered > 0f, $"{foe.Combatant.Staggered:0.0} s");
        await Frames(2);
        float health = Self.Health = Self.MaxHealth * 0.5f, stamina = Self.Stamina = Self.FullStamina * 0.5f;
        Self.Resting = false;
        await Tap(Button, 60);
        Check("Then it can be finished", !foe.Combatant.IsAlive, $"{foe.Combatant.Health}");
        Check("Which gives nothing back", Self.Health <= health && Self.Stamina <= stamina + 0.01f, $"health {health} to {Self.Health}, stamina {stamina} to {Self.Stamina}");
        Self.Resting = true;
        foe = Dummy(1.4f);
        for (int i = 0; i < 100 && foe.Combatant.IsAlive; i++) foe.Combatant.Take(Blow(Self, 5f, 0f));
        Check("Anyone else falls as before", !foe.Combatant.IsAlive, "");
    }

    // With what is behind them or to hand
    private async Task Endings()
    {
        async Task<bool> End(string what, string says, Action around)
        {
            await Stand("Fighter");
            var foe = Dummy(1.4f);
            await Frames(3);
            around?.Invoke();
            if (what == "over a drop") (foe.GlobalPosition, _player.GlobalPosition) = (Open + new Vector3(0f, 4.02f, -1.4f), Open + new Vector3(0f, 4.02f, 0f));
            await Frames(8);
            string before = Said;
            foe.Combatant.Unbalance(999f, 0f);
            if (what == "on the floor") foe.Combatant.Floored = 2f;
            await Frames(2);
            string said = Said;
            await Tap(Button, 90);
            Check($"Off balance {what}: {says}", !before.Contains("spare") && said == $"{says}. Hold: spare" && !foe.Combatant.IsAlive, $"{before}, {said}, {foe.Combatant.Health}, {foe.GlobalPosition - Open}");
            bool down = foe.GlobalPosition.Y < 2f;
            foreach (var thing in _things) if (IsInstanceValid(thing)) thing.QueueFree();
            _things.Clear();
            return down;
        }
        await End("in the open", "Finish", null);
        await End("on the floor", "Finish them on the floor", null);
        await End("by a wall", "Head slam", () => Block(new(0f, 1.5f, -2.3f), new(4f, 3f, 0.4f)));
        await End("by a stool", "Smash the stool", () => Put(PropKind.Stool, new(0.9f, 0f, -0.4f)));
        Check("Over a drop they go down it", await End("over a drop", "Push off", () => Block(new(0f, 2f, 0f), new(3f, 4f, 3.8f))), "");
    }

    private async Task TapOrHold()
    {
        await Stand("Boxer");
        var foe = Dummy(1.4f);
        await Frames(3);
        foe.Combatant.Unbalance(999f, 0f);
        await Frames(2);
        Input.ActionPress(Button);
        await Frames(40);
        Input.ActionRelease(Button);
        await Frames(30);
        Check("Held, they give up", foe.Combatant.IsAlive && foe.Combatant.Yielded > 30f && foe.Combatant.Health == foe.Combatant.MaxHealth, $"{foe.Combatant.Yielded:0}, {foe.Combatant.Health}");
        Check("And it isn't asked again", Said == "", Said);
        await Stand("Boxer");
        foe = Dummy(1.4f);
        await Frames(3);
        foe.Combatant.Unbalance(999f, 0f);
        await Frames(2);
        await Tap(Button, 60);
        Check("Tapped, it is over", !foe.Combatant.IsAlive, "");
    }

    private async Task Balance()
    {
        await Stand("Fighter");
        var foe = Dummy(1.4f);
        await Frames(3);
        foe.Combatant.Guarding = true;
        int blows = 0;
        for (; blows < 12 && foe.Combatant.Staggered <= 0f; blows++) foe.Combatant.Take(Blow(Self, 10f, 34f) with { Source = null, Direction = Vector3.Forward });
        Check("Five blocked heavy blows break a guard", blows == 5, $"{blows}");
        await Frames(120);
        foe = Dummy(1.4f);
        await Frames(3);
        foe.Combatant.Guarding = true;
        for (int i = 0; i < 4; i++) foe.Combatant.Take(Blow(null, 10f, 34f));
        float worn = foe.Combatant.Poise;
        foe.Combatant.Guarding = false;
        await Frames(600);
        Check("Ten seconds' rest puts it right", worn < foe.Combatant.MostPoise * 0.3f && foe.Combatant.Poise >= foe.Combatant.MostPoise * 0.99f, $"{worn:0} to {foe.Combatant.Poise:0} of {foe.Combatant.MostPoise:0}");
        foe.Combatant.Guarding = true;
        await Frames(300);
        Check("Holding a guard nobody hits costs nothing", foe.Combatant.Poise >= foe.Combatant.MostPoise * 0.99f, $"{foe.Combatant.Poise:0}");
    }

    private async Task Pushes()
    {
        await Stand("Fighter");
        CombatDummy one = Dummy(1.5f), two = Dummy(2.8f), aside = Dummy(1.5f, 2.5f);
        await Frames(5);
        float most = one.Combatant.MostPoise;
        int bumps = 0;
        void Count(Combatant _, Combatant __) => bumps++;
        Combatant.Bumped += Count;
        one.Combatant.Shove(Vector3.Forward, 9f);
        await Frames(25);
        float left = one.Combatant.Poise, right = two.Combatant.Poise;
        await Frames(60);
        Combatant.Bumped -= Count;
        Check("Pushed into another, it costs both their balance once", bumps == 1 && Mathf.Abs(most - left - CombatRules.PushPoise) < 4f && Mathf.Abs(most - right - CombatRules.PushPoise) < 4f, $"{bumps}, {most - left:0} and {most - right:0}");
        Check("And nobody beside them", aside.Combatant.Poise == most, $"{aside.Combatant.Poise}");
    }

    private async Task Furniture()
    {
        await Stand("Fighter");
        var foe = Dummy(3f);
        var stool = Put(PropKind.Stool, new(0f, 0f, -0.75f));
        await Frames(20);
        string loose = Said;
        await Tap("shared_lock", 5);
        if (Classes.Target == null) await Tap("shared_lock", 5);
        string said = Said;
        string where = "";
        foe.Combatant.Struck += (_, result, _) => { if (result == HitResult.Hit) where = string.Join(" ", foe.Combatant.Blow?.On ?? []); };
        await Tap(Button, 70);
        Check("A stool kicked at someone takes their legs", said == "Kick stool" && where.Contains("Leg") && !where.Contains("Torso") && foe.Combatant.Health < foe.Combatant.MaxHealth, $"{loose}, {said}, {where}, {foe.Combatant.Health}");
        ClearThings();

        await Stand("Fighter");
        foe = Dummy(3f);
        var chest = Put(PropKind.Table, new(0f, 0f, -1.1f));
        await Frames(20);
        if (Classes.Target == null) await Tap("shared_lock", 5);
        said = Said;
        Vector3 from = chest.GlobalPosition;
        await Tap(Button, 70);
        float went = chest.GlobalPosition.DistanceTo(from);
        Check("A heavy table only slides", said == "Kick table" && went is > 0.05f and < 1.2f, $"{said}, {went:0.00} m");
        ClearThings();
    }

    // Between two who fight it is in the way of one, and the other can go over it
    private async Task Tables()
    {
        await Stand("Fighter");
        var foe = Dummy(3.4f);
        Put(PropKind.Table, new(0f, 0f, -1.7f), Mathf.Pi * 0.5f);
        await Frames(20);
        if (Classes.Target == null) await Tap("shared_lock", 5);
        bool locked = Classes.Target != null;
        Input.ActionPress("forward");
        await Frames(60);
        bool stopped = _player.GlobalPosition.Z - Open.Z > -1.6f;
        await Tap("jump", 1);
        await Frames(70);
        Input.ActionRelease("forward");
        Check("A table stops a walk at them, and can be vaulted locked on", locked && stopped && _player.GlobalPosition.Z - Open.Z < -2f, $"locked {locked}, stopped {stopped}, at {_player.GlobalPosition - Open}");
        ClearThings();
    }

    private void Learns()
    {
        var seen = new Repeats();
        seen.See(Self, "jab", 0); seen.See(Self, "jab", 1);
        float two = seen.Extra(Self, 1);
        seen.See(Self, "jab", 2);
        float three = seen.Extra(Self, 2);
        seen.See(Self, "jab", 3);
        float four = seen.Extra(Self, 3);
        seen.See(Self, "kick", 4);
        Check("The third of the same blow is expected, a different one isn't", two == 0f && three == Repeats.Each && four > three && seen.Extra(Self, 4) == 0f, $"{two}, {three}, {four}");
        for (int i = 0; i < 3; i++) seen.See(Self, "jab", 5 + i);
        Check("And it is forgotten", seen.Extra(Self, 7) > 0f && seen.Extra(Self, 14) == 0f, "");
    }

    private async Task Kinds()
    {
        Tuning.Attack = false;
        foreach (var type in EnemyType.All)
        {
            await Stand("Fighter");
            var foe = _player.AddFoe(type.Name, Open + Vector3.Forward * 8f, new EnemySquad(Tuning));
            await Frames(3);
            Check($"{type.Name} is a {type.Class}", foe.Classes.Kit.Definition.Name == type.Class && foe.Combatant.Tough == type.Tough, foe.Classes.Kit.Definition.Name);
            Tuning.Tough = false;
            await Frames(2);
            Check("  and only as tough as the switch says", !foe.Combatant.Tough, "");
            Tuning.Tough = true;
        }
        await Stand("Fighter");
        var shield = _player.AddFoe("Shieldbearer", Open + Vector3.Forward * 1.5f, new EnemySquad(Tuning)).Combatant;
        await Frames(3);
        shield.Guarding = true;
        var fist = shield.Take(Blow(Self, 10f, 10f));
        bool still = shield.Guarding;
        shield.Take(Blow(Self, 4f, 10f) with { Kick = true });
        Check("A kick opens a shield, a fist doesn't", fist == HitResult.Blocked && still && !shield.Guarding && shield.Exposed > 0f, $"{fist}, {shield.Guarding}, {shield.Exposed:0.0}");
        await Stand("Fighter");
        var heavy = _player.AddFoe("Heavy", Open + Vector3.Forward * 1.5f, new EnemySquad(Tuning)).Combatant;
        await Frames(3);
        float full = heavy.Health;
        heavy.Take(Blow(Self, 20f, 15f, [BodyZone.Torso]));
        float body = full - heavy.Health, was = heavy.Poise;
        heavy.Take(Blow(Self, 20f, 15f, [BodyZone.LeftLeg]));
        float leg = full - body - heavy.Health;
        Check("A heavy feels it in the legs", leg > body * 2f && heavy.Poise < was, $"{body} to the body, {leg} to a leg");
        Tuning.Attack = true;
    }

    private async Task NoTakingBack()
    {
        await Stand("Fighter");
        Vector3 at = _player.GlobalPosition;
        await Tap("fighter_heavy", 4);
        bool winding = Classes.Striker is { IsBusy: true, HasLanded: false };
        Input.ActionPress("left");
        await Tap("fighter_dodge", 6);
        Input.ActionRelease("left");
        Check("No dodging out of a blow on its way", winding && Classes.Striker.IsBusy && _player.GlobalPosition.DistanceTo(at) < 0.5f, $"{winding}, {_player.GlobalPosition.DistanceTo(at):0.00} m");
    }

    // --- staged fights: the same blow over and over, and what each kind is weak to

    private const int Rounds = 20, Pairs = 5;
    private const float Limit = 90f;

    private async Task Fights(EnemyType type)
    {
        int dull = await Win(type, false), clever = await Win(type, true);
        GD.Print($"{type.Name}: the same light blow wins {dull} of {Rounds} (aim: under 30%), {type.Weak} {clever} (aim: over 70%)");
    }

    private async Task<int> Win(EnemyType type, bool clever)
    {
        GD.Seed(7);
        (Tuning.GetUp, Tuning.Damage) = (false, 1f);
        await Clear();
        _player.GlobalPosition = Open + new Vector3(0f, 0f, 30f);
        Self.Hidden = true;
        int won = 0;
        for (int round = 0; round < Rounds; round += Pairs)
        {
            var pairs = new List<FightBot>();
            for (int i = 0; i < Pairs; i++)
            {
                Vector3 at = Arena(i);
                float apart = type.Name == "Archer" ? 14f : 3f;
                var foe = _player.AddFoe(type.Name, at + Vector3.Forward * apart, new EnemySquad(Tuning));
                pairs.Add(FightBot.Bring(_player, at, foe, type.Name, clever));
            }
            await Frames(3);
            for (int f = 0; f < Limit * 60 && pairs.Any(p => !p.Over); f++) 
            {
                foreach (var p in pairs) p.Tick(1f / 60f);
                if (_trace && f % 20 == 0) GD.Print($"T {f / 60f:0.0} {pairs[0].Now}");
                await Frames(1);
            }
            GD.Print($"      {type.Name}, {(clever ? "clever" : "dull")}: {string.Join(", ", pairs.Select(p => p.Tale))}");
            won += pairs.Count(p => p.Won);
            await Clear();
        }
        Self.Hidden = false;
        (Tuning.GetUp, Tuning.Damage) = (true, 0.5f);
        return won;
    }

    private static Vector3 Arena(int i) => Open + new Vector3((i - 2) * 14f, 0f, 0f);

    // --- helpers

    private readonly List<Node3D> _things = new();
    private void ClearThings() { foreach (var thing in _things) if (IsInstanceValid(thing)) thing.QueueFree(); _things.Clear(); }

    private void Block(Vector3 at, Vector3 size)
    {
        var body = new StaticBody3D { Position = Open + at };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        _scene.AddChild(body);
        _things.Add(body);
    }

    private Prop Put(PropKind kind, Vector3 at, float yaw = 0f)
    {
        var prop = Prop.Spawn(_scene, kind, Open + at, yaw);
        _things.Add(prop);
        return prop;
    }

    private CombatDummy Dummy(float ahead, float aside = 0f)
    {
        var dummy = new CombatDummy { Position = Open + new Vector3(aside, 0f, -ahead), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(dummy);
        return dummy;
    }

    private async Task Clear()
    {
        foreach (var other in Combatant.All.Where(c => c != Self).ToList()) if (IsInstanceValid(other.Body)) other.Body.QueueFree();
        await Frames(2);
    }

    private async Task Stand(string kind)
    {
        await Clear();
        _player.Motor.CancelAll();
        _player.UseClass(kind);
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);
        Self.Restore();
        await Frames(45);
        if (!Classes.InCombat) await Tap("shared_lock", 5);
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);
        await Frames(3);
    }

    private async Task Tap(string action, int after = 0)
    {
        Input.ActionPress(action);
        await Frames(1);
        Input.ActionRelease(action);
        await Frames(after);
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}
