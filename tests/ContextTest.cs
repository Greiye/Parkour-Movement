using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The context button: each class's own move in each situation it has one for, and only then.
// Run: godot --headless --fixed-fps 60 --path . res://tests/context_test.tscn
public partial class ContextTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private ParkourMotor Motor => _player.Motor;
    private static string Button => PadLayout.ActionOf(ClassController.ContextSlot);
    private Hold Hold => ((GrapplerKit)Classes.Kit).Hold;
    private string Said => Classes.Context?.Name ?? "";
    private float Dealt => Foe.MaxHealth - Foe.Health;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = _player.UseFamiliarity = Motor.ClumsyMovement = false;
        Wounds.Roll = () => 0.95f;
        try
        {
            await Nothing();
            await Once();
            await JustStopped();
            await JustDodged();
            await OnTheFloor();
            await AtTheirBack();
            await AgainstAWall();
            await OutOfASlide();
            await OutOfAWallRun();
            await FromALedge();
            await FromABar();
            await FromALine();
            await InTheAir();
            await Mixed_();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Nothing()
    {
        string wrong = "";
        foreach (string name in DemoPlayer.ClassNames.Where(n => n != "None"))
        {
            await Stand(name);
            if (Said != "") wrong += $" {name}: {Said}.";
            await NewFoe(1.4f);
            if (Said != "") wrong += $" {name}, facing someone: {Said}.";
        }
        Check("Just standing there, the button is the class's own", wrong == "", wrong);
        await Stand("Fighter");
        await NewFoe(1.3f);
        await Tap(Button, 40);
        Check("And does what it did", Classes.Kit.Label(PadSlot.LB) != "" && !Classes.ContextTakes, Classes.Kit.Label(PadSlot.LB));
    }

    // Held down it is one press
    private async Task Once()
    {
        await Stand("Fighter");
        await NewFoe(1.3f);
        Foe.Floored = 5f;
        int begun = 0;
        void Count(Strike _) => begun++;
        Classes.Striker.Started += Count;
        await Frames(2);
        string said = Said;
        Input.ActionPress(Button);
        await Frames(150);
        Input.ActionRelease(Button);
        await Frames(5);
        Classes.Striker.Started -= Count;
        Check("Held down it goes once, and nothing else with it", said == "Stomp" && begun == 1 && !Classes.ContextTakes, $"{said}, {begun}");
    }

    private async Task JustStopped()
    {
        foreach (var (kind, name) in new[] { ("Fighter", "Riposte"), ("Monk", "Palm"), ("Karate", ""), ("Rogue", "") })
        {
            await Stand(kind);
            await NewFoe(1.3f);
            Self.Parrying = 0.2f;
            var result = Self.Take(new HitInfo { Source = Foe, Damage = 5f, Direction = Vector3.Back });
            await Frames(2);
            string said = Said;
            Check($"{kind}, a blow just parried: {(name == "" ? "nothing" : name)}", result != HitResult.Hit && said == name, $"{result}, {said}");
            if (name == "") continue;
            await Tap(Button, 30);
            Check("  and it lands", Dealt > 8f, $"{Dealt}");
            await Frames(70);
            Check("  then the moment is gone", Said == "", Said);
        }
        await Stand("Fighter");
        await NewFoe(1.3f);
        Self.Guarding = true;
        Self.Take(new HitInfo { Source = Foe, Damage = 5f, Direction = Vector3.Back });
        await Frames(2);
        Check("A guard brought up in time counts", Said == "Riposte", Said);
        await Stand("Fighter");
        await NewFoe(1.3f);
        Self.Parrying = 0.2f;
        Self.Take(new HitInfo { Damage = 5f, Direction = Vector3.Back });
        await Frames(2);
        Check("A blow from nobody opens nothing", Said == "", Said);

        await Stand("Duelist");
        await NewFoe(1.4f);
        Self.Parrying = 0.2f;
        Self.Take(new HitInfo { Source = Foe, Damage = 5f, Direction = Vector3.Back });
        await Frames(2);
        Check("Duelist: nothing to disarm of empty hands", Said == "", Said);
    }

    private async Task JustDodged()
    {
        foreach (var (kind, name, least) in new[] { ("Boxer", "Counter hook", 8f), ("Taekwondo", "Back kick", 8f), ("Ranger", "Snap shot", 5f) })
        {
            await Stand(kind);
            await NewFoe(1.6f);
            string before = Said;
            await Tap(Classes.Kit.Actions.First(a => a.Slot == PadSlot.RB).Name, 20);
            await Until(() => Said != "", 25);
            string said = Said;
            await Tap(Button, 45);
            Check($"{kind}, just out of the way: {name}", before == "" && said == name && Dealt >= least, $"{before}, {said}, {Dealt}");
        }
    }

    private async Task OnTheFloor()
    {
        await Stand("Duelist");
        await NewFoe(1.4f);
        Foe.Floored = 3f;
        await Frames(2);
        string said = Said;
        await Tap(Button, 20);
        Check("Duelist: point at the throat, and they give up", said == "Point at the throat" && Foe.Yielded > 30f && Dealt == 0f, $"{said}, {Foe.Yielded:0}");
        await Stand("Grappler");
        await NewFoe(1.3f);
        Foe.Floored = 3f;
        await Frames(2);
        said = Said;
        await Tap(Button, 60);
        Check("Grappler: takes the back", said == "Take the back" && Hold.Ground == GroundPosition.BackControl && Hold.Victim == Foe, $"{said}, {Hold.Ground}");
        Classes.StandDown();
        await Frames(10);
        await Stand("Fighter");
        await NewFoe(1.3f);
        Foe.Floored = 3f;
        await Tap(Button, 45);
        Check("Fighter: stomps", Dealt > 8f, $"{Dealt}");
    }

    private async Task AtTheirBack()
    {
        await Stand("Rogue");
        await NewFoe(-1.2f);
        string said = Said;
        await Tap(Button, 40);
        Check("Rogue: stabs behind without turning", said == "Reverse stab" && Dealt >= 15f && Classes.Self.Facing.Dot(Vector3.Forward) > 0.8f, $"{said}, {Dealt}");
        await Stand("Grappler");
        await NewFoe(-1.2f);
        said = Said;
        await Tap(Button, 90);
        Check("Grappler: switches to their back", said == "Standing switch" && Foe.HeldBy == Self && Hold.Behind, $"{said}, {Hold.Move}");
        Classes.StandDown();
        await Frames(10);
    }

    private async Task AgainstAWall()
    {
        foreach (var (kind, name, least) in new[] { ("Boxer", "Body flurry", 12f), ("Brawler", "Head slam", 14f), ("Fighter", "", 0f) })
        {
            await Stand(kind);
            await NewFoe(1.2f);
            string before = Said;
            var wall = Block(new(0f, 1.5f, -2.1f), new(4f, 3f, 0.4f));
            await Frames(3);
            string said = Said;
            int hits = 0;
            void Count(Strike _, Combatant __, HitResult r) { if (r == HitResult.Hit) hits++; }
            Classes.Striker.Landed += Count;
            if (name != "") await Tap(Button, 150);
            Classes.Striker.Landed -= Count;
            Check($"{kind}, someone against a wall: {(name == "" ? "nothing" : name)}", before == "" && said == name && Dealt >= least && (kind != "Boxer" || hits == 3), $"{before}, {said}, {Dealt}, {hits} hits, foe {Foe.Body.GlobalPosition.Z - Open.Z:0.00}, stamina {Self.Stamina:0}");
            wall.QueueFree();
        }
    }

    private async Task OutOfASlide()
    {
        await Stand("Brawler");
        await NewFoe(9f);
        _player.Velocity = Vector3.Forward * 8f;
        Input.ActionPress("forward");
        Input.ActionPress("sprint");
        await Frames(20);
        await Tap(Classes.Kit.Actions.First(a => a.Slot == PadSlot.RB).Name);
        await Until(() => Motor.IsSliding, 12);
        await Until(() => _foe.GlobalPosition.DistanceTo(_player.GlobalPosition) < 2.2f || !Motor.IsSliding, 60);
        bool sliding = Motor.IsSliding;
        string said = Said;
        await Tap(Button, 30);
        Free();
        Check("Brawler, out of a slide: takes the legs", sliding && said == "Leg grab" && Foe.Floored > 0f, $"sliding {sliding}, {said}, {Dealt}");
    }

    private async Task OutOfAWallRun()
    {
        foreach (var (kind, name) in new[] { ("Monk", "Springing kick"), ("Taekwondo", "Spinning heel"), ("Karate", "") })
        {
            await Stand(kind);
            await NewFoe(0f, new Vector3(30.9f, 0.05f, 6.5f));
            Motor.Agility.Rating = 14;
            _player.GlobalPosition = new Vector3(31.3f, 1.5f, 14.5f);
            _player.Velocity = new Vector3(0f, 2f, -7f);
            Input.ActionPress("forward");
            await Until(() => Motor.IsWallRunning, 40);
            await Until(() => _player.GlobalPosition.Z < 11.5f || !Motor.IsWallRunning, 60);
            bool running = Motor.IsWallRunning;
            string said = Said;
            if (name != "") await Tap(Button, 70);
            Free();
            Check($"{kind}, in a wall run: {(name == "" ? "nothing" : name)}", running && said == name && (name == "" || Dealt >= 10f), $"running {running}, {said}, {Dealt}");
            Motor.CancelAll();
        }
    }

    private async Task FromALedge()
    {
        await Stand("Rogue");
        var ledge = Block(new(0f, 1.3f, -2.8f), new(4f, 2.6f, 4f));
        await NewFoe(1.5f, Open + new Vector3(0f, 2.65f, -1.5f));
        Classes.StandDown();
        Motor.Agility.Rating = 8;
        _player.GlobalPosition = Open;
        Input.ActionPress("forward");
        await Tap("jump");
        bool hung = await Until(() => Motor.IsOnLedge, 90);
        Free();
        await Frames(20);
        await Tap("shared_lock", 5);
        string said = Said;
        await Tap(Button, 70);
        Check("Rogue, on a ledge: pulls them down", hung && said == "Pull them down" && Foe.Body.GlobalPosition.Y < 1f, $"hung {hung}, {said}, {Foe.Body.GlobalPosition.Y:0.0} m, dealt {Dealt}, at {Foe.Body.GlobalPosition - Open}, me {_player.GlobalPosition - Open}, point {Motor.LedgePoint - Open} {Motor.IsOnLedge} {Classes.CanActMoving}");
        ledge.QueueFree();
        Motor.CancelAll();
        await Frames(3);
    }

    private async Task FromABar()
    {
        await Stand("Gymnast");
        await NewFoe(20f);
        Motor.Agility.Rating = 14;
        (_player.GlobalPosition, _player.Velocity) = (new Vector3(-1.5f, 1.15f, -34f), Vector3.Zero);
        _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
        await Frames(12);
        Classes.StandDown();
        Input.ActionPress("forward");
        await Frames(14);
        await Tap("jump");
        bool on = await Until(() => Motor.IsOnBar, 60);
        await Tap("shared_lock", 25);
        string said = Said;
        await Tap(Button, 5);
        Free();
        Check("Gymnast, on a bar: flies off it with a kick", on && said == "Flyaway kick" && !Motor.IsOnBar, $"on {on}, {said}");
        await Frames(60);
    }

    private async Task FromALine()
    {
        await Stand("Ranger");
        Vector3 low = Open + new Vector3(0f, 1f, 0f), up = new Vector3(0f, 1f, -1f).Normalized();
        var line = new ZipLine { Position = low, End = up * 14f };
        _scene.AddChild(line);
        await NewFoe(12f);
        _player.GlobalPosition = low + up * 4f + Vector3.Down * (Motor.HangReach + 0.1f);
        Input.ActionPress("forward");
        bool on = await Until(() => Motor.IsOnZip, 30);
        Free();
        await Frames(10);
        string said = Said, before = Classes.Kit.Status;
        int shots = 0;
        void Count(string sound, Vector3 _, float __, float ___) { if (sound == "bow") shots++; }
        Classes.Heard += Count;
        await Tap(Button, 10);
        Classes.Heard -= Count;
        Check("Ranger, on a line: shoots with the other hand", on && said == "One-handed shot" && Classes.Kit.Status != before && Motor.IsOnZip, $"on {on}, {said}, {before} then {Classes.Kit.Status}");
        Motor.CancelAll();
        line.QueueFree();
        await Frames(5);
    }

    private async Task InTheAir()
    {
        foreach (bool held in new[] { false, true })
        {
            await Stand("Gymnast");
            Motor.Agility.Rating = 16;
            await Frames(5);
            Input.ActionPress("right");
            await Frames(2);
            await Tap(Classes.Kit.Actions.First(a => a.Slot == PadSlot.RB).Name);
            await Until(() => Motor.IsFlipping, 20);
            await Frames(2);
            string said = Said;
            if (held) Input.ActionPress(Button);
            await Until(() => Motor.FlipProgress > 0.45f || !Motor.IsFlipping, 60);
            string clip = _player.Animator.Current;
            Input.ActionRelease(Button);
            await Frames(8);
            Free();
            await Frames(60);
            Check($"Gymnast, in a side aerial: {(held ? "held, it is tucked" : "stretched out as it was")}", said == "Tuck (hold)" && clip == (held ? "side_aerial_tuck_right" : "side_aerial_right") && !Motor.TuckHeld, $"{said}, {clip}");
        }
    }

    // A mix has the moves of the class it is built on first
    private async Task Mixed_()
    {
        foreach (var (front, other, says) in new[] { ("Boxer", "Taekwondo.X", "Counter hook"), ("Taekwondo", "Boxer.X", "Back kick"), ("Karate", "Fighter.X", "") })
        {
            await Stand("Fighter");
            var loadout = new Loadout(front, DemoPlayer.Skills.Value);
            loadout.Put(PadSlot.X, DemoPlayer.Skills.Value.Single(s => s.Id == other));
            _player.UseLoadout(loadout);
            await Frames(40);
            if (!Classes.InCombat) await Tap("shared_lock", 5);
            await NewFoe(1.6f);
            await Tap(Classes.Kit.Actions.First(a => a.Slot == PadSlot.RB).Name, 20);
            await Until(() => Said != "", 25);
            Check($"{front} with a borrowed skill: {(says == "" ? "nothing" : says)}", Said == says, Said);
        }
    }

    // --- helpers

    private StaticBody3D Block(Vector3 at, Vector3 size)
    {
        var body = new StaticBody3D { Position = Open + at };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        _scene.AddChild(body);
        return body;
    }

    private async Task NewFoe(float ahead, Vector3? at = null)
    {
        await Clear();
        _foe = new CombatDummy { Position = at ?? Open + Vector3.Forward * ahead, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(_foe);
        await Frames(4);
    }

    private async Task Clear()
    {
        foreach (var dummy in Combatant.All.Where(c => c != Self).ToList()) if (IsInstanceValid(dummy.Body)) dummy.Body.QueueFree();
        await Frames(2);
    }

    private async Task Stand(string kind)
    {
        Free();
        await Clear();
        Motor.CancelAll();
        _player.UseClass(kind);
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);
        Self.Restore();
        await Frames(45);
        if (!Classes.InCombat) await Tap("shared_lock", 5);
        (_player.GlobalPosition, _player.Velocity, _player.Rotation) = (Open, Vector3.Zero, Vector3.Zero);
        await Frames(3);
    }

    private void Free() { foreach (var action in new[] { "forward", "right", "sprint", "jump", "flip", Button }) Input.ActionRelease(action); }

    private async Task Tap(string action, int after = 0)
    {
        Input.ActionPress(action);
        await Frames(1);
        Input.ActionRelease(action);
        await Frames(after);
    }

    private async Task<bool> Until(Func<bool> done, int most) { for (int i = 0; i < most && !done(); i++) await Frames(1); return done(); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}
