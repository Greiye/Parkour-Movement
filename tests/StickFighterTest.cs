using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// The Stick Fighter through its own buttons: strings, tempo, disarms of knives, swords and classes, block and parry, drumroll, whirl, and moves in motion.
// Run: godot --headless --fixed-fps 60 --path . res://tests/stick_fighter_test.tscn
public partial class StickFighterTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private StickFighterKit Kit => Classes.Kit.As<StickFighterKit>();
    private Combatant Self => Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private float Dealt => Foe.MaxHealth - Foe.Health;
    private string Notice => Classes.Notice ?? "";

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.Motor.ClumsyMovement = false;
        _player.Enemies = false;
        Wounds.Roll = () => 0.95f;
        _player.UseFamiliarity = false;
        Mixed.Use(_player, "Stick Fighter");
        try { await Strings(); await Beats(); await Disarms(); await Classy(); await Blocks(); await Motion(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Strings()
    {
        await Face(1.2f);
        Check("A stick in each hand", _player.FindChildren("*", "BoneAttachment3D", true, false).Cast<BoneAttachment3D>().Count(b => b.BoneName.EndsWith("LeftHand") || b.BoneName.EndsWith("RightHand")) >= 2, "bones");
        foreach (var (buttons, name) in new[] { ("XXY", "Temple shot"), ("XYXY", "Four count"), ("YYX", "Knee breaker") })
        {
            await Face(1.2f);
            float stun = 0f, slow = 0f;
            bool head = false, legs = false;
            void Struck(HitInfo hit, HitResult r, float d) { stun = Mathf.Max(stun, hit.Stun); slow = Mathf.Max(slow, hit.Slow); head |= hit.On?.Contains(BodyZone.Head) == true; legs |= hit.On?.Contains(BodyZone.LeftLeg) == true; }
            Foe.Struck += Struck;
            string label = "";
            for (int i = 0; i < buttons.Length; i++)
            {
                if (i == buttons.Length - 1) { await Frames(1); label = Mixed.TextFor(buttons[i] == 'X' ? PadSlot.X : PadSlot.Y); }
                await Tap(buttons[i] == 'X' ? "stick_left" : "stick_right", 1);
                await Until(() => Classes.CanAct, 60);
            }
            Check($"{name}: named on the button and lands", label == name && Notice == name && Dealt > 15f, $"button {label}, said {Notice}, {Dealt:0.0} damage");
            Check($"{name}: its own effect", name switch { "Temple shot" => stun >= 0.5f && head, "Knee breaker" => slow > 2f && legs, _ => Dealt > 25f }, $"stun {stun}, slow {slow}, head {head}, legs {legs}");
        }
        await Face(1.2f);
        int first = await Time("stick_left");
        for (int i = 0; i < 5; i++) await Time(i % 2 == 0 ? "stick_right" : "stick_left");
        int top = Kit.Tempo, fast = await Time("stick_left");
        Check("Tempo quickens the hands", top == StickFighterKit.MostTempo && fast < first, $"{first} frames, then {fast} at tempo {top}");
        await Frames(70);
        Check("And is lost on a pause", Kit.Tempo == 0, $"{Kit.Tempo}");
    }

    private async Task<int> Time(string action) { await Tap(action, 1); return await Count(() => Classes.CanAct, 60); }

    private async Task Beats()
    {
        await Face(1.2f);
        int hits = 0;
        Foe.Struck += (_, _, _) => hits++;
        Mixed.Press("stick_drum");
        await Frames(100);
        Free();
        await Frames(30);
        Check("Drumroll, held", hits >= 5, $"{hits} hits, {Dealt:0} damage");
        await Face(1.2f);
        hits = 0;
        Foe.Struck += (_, _, _) => hits++;
        await Tap("stick_drum", 60);
        Check("Drumroll, tapped: one and the finish", hits == 2, $"{hits} hits");

        await Face(1.3f);
        var behind = new CombatDummy { Mode = DummyMode.Idle, Position = Open + new Vector3(0.6f, 0f, 1.2f) };
        _scene.AddChild(behind);
        await Frames(5);
        await Tap("stick_whirl", 30);
        Check("Whirl reaches all round", Dealt > 5f && behind.Combatant.Health < behind.Combatant.MaxHealth, $"{Dealt:0} ahead, {behind.Combatant.MaxHealth - behind.Combatant.Health:0} behind");
        await Until(() => Classes.CanAct, 60);
        await Tap("stick_whirl", 25);
        Check("Whirl says when it is back", Notice.StartsWith("Whirl"), Notice);
        behind.QueueFree();
    }

    private async Task Disarms()
    {
        await Face(1.2f);
        Check("Nothing to take: wrist crack", Mixed.TextFor(PadSlot.B) == "Wrist crack", Mixed.TextFor(PadSlot.B));
        float arms = 0f;
        Foe.Struck += (hit, _, d) => { if (hit.On == Wounds.Arms) arms += d; };
        await Tap("stick_disarm", 25);
        Check("Wrist crack hits the arms", arms > 0f, $"{arms:0.0}");

        foreach (var mode in new[] { DummyMode.Knife, DummyMode.Sword })
        {
            Mixed.Use(_player, "None");
            Mixed.Use(_player, "Stick Fighter");
            _player.UseFamiliarity = true;
            await Face(1.2f, mode);
            _player.Familiarity.Taken.Clear();
            Check($"{mode}: B is Disarm", Mixed.TextFor(PadSlot.B) == "Disarm", Mixed.TextFor(PadSlot.B));
            await Tap("stick_disarm", 25);
            Check($"{mode}: taken", !Foe.Armed && Notice.StartsWith("Disarmed"), Notice);
            Check($"{mode}: familiarity with it is zero", _player.Familiarity.Taken.Count > 0 && _player.Familiarity.Taken.All(id => _player.Familiarity.Level(id) == 0f), string.Join(", ", _player.Familiarity.Taken));
            await Frames(40);
            await Tap("stick_left", 20);
            Check($"{mode}: sticks still in hand", Classes.InCombat && !Classes.Sword.Drawn && Kit.Tempo > 0, $"tempo {Kit.Tempo}, sword out {Classes.SwordOut}");
            _player.UseFamiliarity = false;
        }
    }

    // Each class against the disarm: weapon gone, quiet for a moment, then back
    private async Task Classy()
    {
        var tuning = _player.FoeTuning;
        (tuning.Attack, tuning.Block, tuning.Dodge) = (false, false, false);
        foreach (string name in new[] { "Fighter", "Rogue", "Ranger", "Wizard", "Stick Fighter", "Staff Fighter", "Duelist", "Gunslinger", "Shieldbearer", "Monk" })
        {
            await Face(1.2f);
            _foe.QueueFree();
            _foe = null;
            var foe = _player.AddFoe(name, Open + Vector3.Forward * 1.25f, new EnemySquad(_player.FoeTuning), Mathf.Pi);
            await Until(() => foe.Classes.InCombat, 60);
            await Frames(20);
            foe.Combatant.Restore();
            (foe.GlobalPosition, _player.GlobalPosition, _player.Rotation) = (Open + Vector3.Forward * 1.25f, Open, Vector3.Zero);
            await Until(() => Classes.CanAct, 60);
            bool armed = ClassController.HasWeapon(foe.Combatant);
            await Tap("stick_disarm", 20);
            if (name == "Monk") Check("Monk: fists are nothing to take", !armed && foe.Classes.Disarmed <= 0f, $"{armed}");
            else
            {
                // The Duelist's is a real sword, gone from the hip as any other is
                Check($"{name}: weapon knocked away", armed && (name == "Duelist" ? foe.Classes.SwordGone > 0f : foe.Classes.Disarmed > 0f && !foe.Classes.CanAct), $"{foe.Classes.Disarmed + foe.Classes.SwordGone:0.0} s, {Notice}");
                await Frames(200);
                Check($"{name}: has it back", foe.Classes.Disarmed <= 0f && ClassController.HasWeapon(foe.Combatant), $"{foe.Classes.Disarmed:0.0}");
            }
            _player.FoesOn = true;
            _player.FoesOn = false;
            await Frames(3);
        }
    }

    private async Task Blocks()
    {
        await Face(1.2f);
        Mixed.Press("stick_block");
        await Frames(3);
        Check("Parry as the sticks go up", Self.Parrying > 0f, $"{Self.Parrying:0.00}");
        var result = Self.Take(new HitInfo { Source = Foe, Damage = 10f, Direction = Vector3.Back });
        await Frames(2);
        Check("Parried, and an opening", Self.Health == Self.MaxHealth && Kit.Status.Contains("OPENING"), $"{result}, {Kit.Status}");
        await Frames(60);
        Check("Held, it guards", Self.Guarding, Kit.Status);
        Self.Take(new HitInfo { Source = Foe, Damage = 10f, Direction = Vector3.Back });
        Check("A guarded blow does little", Self.MaxHealth - Self.Health < 6f, $"{Self.MaxHealth - Self.Health:0.0} of 10");
        await Tap("stick_left", 25);
        Check("Blocking says why X won't", Notice.Contains("Lower"), Notice);
        Free();
        await Frames(5);
        Check("Down again", !Self.Guarding, "released");
    }

    private async Task Motion()
    {
        await Face(4f);
        _player.Velocity = Vector3.Up * 4.5f;
        await Frames(10);
        Check("RT in the air", Mixed.TextFor(PadSlot.RT) == "Flying double", Mixed.TextFor(PadSlot.RT));
        await Tap("stick_drum", 45);
        Check("Flying double lands", Dealt > 10f, $"{Dealt:0.0}");
        await Face(1.2f);
        Vector3 at = _player.GlobalPosition;
        Mixed.Press("left");
        await Tap("stick_step", 25);
        Mixed.Release("left");
        Check("Side step", at.DistanceTo(_player.GlobalPosition) > 0.8f, $"{at.DistanceTo(_player.GlobalPosition):0.0} m");

        await Face(8f);
        _player.Velocity = Vector3.Forward * 8f;
        Mixed.Press("sprint");
        Mixed.Press("forward");
        await Frames(20);
        await Tap("stick_step", 0);
        await Until(() => _player.Motor.IsSliding, 10);
        await Frames(2);
        string label = Mixed.TextFor(PadSlot.RT);
        await Until(() => _player.GlobalPosition.DistanceTo(_foe.GlobalPosition) < 2.4f || !_player.Motor.IsSliding, 60);
        await Tap("stick_drum", 25);
        Check("Shin rap out of a slide", label == "Shin rap" && Dealt > 4f, $"{label}, {Dealt:0.0}");

        await Face(6f);
        (_player.GlobalPosition, _player.Velocity) = (new Vector3(13f, 0.05f, -18.6f), Vector3.Zero);
        await Frames(20);
        _player.Classes.StandDown();        // a ledge is climbed first, and fought from after
        Mixed.Press("forward");
        await Tap("jump", 0);
        await Until(() => _player.Motor.IsHanging, 90);
        Mixed.Release("forward");
        await Frames(15);
        var motor = _player.Motor;
        _foe.GlobalPosition = motor.LedgePoint - motor.LedgeNormal * 0.8f + Vector3.Up * 0.05f;
        await Tap("shared_lock", 10);
        label = Mixed.TextFor(PadSlot.RT);
        await Tap("stick_drum", 25);
        Check("Ankle rap from a ledge", label == "Ankle rap" && Dealt > 4f && motor.IsOnLedge, $"{label}, {Dealt:0.0}, foe at {_foe.GlobalPosition.Y:0.0} m");
    }

    private async Task Face(float away, DummyMode mode = DummyMode.Idle)
    {
        Free();
        Classes.StandDown();
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        _foe = new CombatDummy { Mode = mode, Position = Open + Vector3.Forward * away, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(_foe);
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        _player.Motor.CancelAll();
        await Frames(10);
        await Tap("shared_lock", 25);
        Self.Restore();
        await Until(() => Classes.CanAct, 60);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Tap(string action, int then) { Mixed.Press(action); await Frames(1); Mixed.Release(action); await Beats(then); }
    // As many written frames as that: while a blow is under way they go by as slowly as it does
    private async Task Beats(int n) { for (float gone = 0f; gone < n; gone += Classes.Striker.InTempo(1f)) await Frames(1); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int most) { await Count(done, most); return done(); }
    private async Task<int> Count(Func<bool> done, int most) { int i = 0; for (; i < most && !done(); i++) await Frames(1); return i; }
}
