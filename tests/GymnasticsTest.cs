using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Cartwheels, handsprings, handstands, bars and the shapes of flips, by the buttons a player presses.
// Run: godot --headless --fixed-fps 60 --path . res://tests/gymnastics_test.tscn -- --part=1   (1 to 3, or none for all)
public partial class GymnasticsTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f), Wall = new(-12.5f, 0.05f, 26f), Rail = new(-34.6f, 1.15f, -37.5f), Bars = new(-1.5f, 1.15f, -34f), Ledge = new(-15.4f, 4.05f, -14f);
    private const float East = -Mathf.Pi / 2f;

    private DemoPlayer _player;
    private int _failures;
    private readonly List<string> _did = new();
    private readonly List<float> _hands = new();        // how far off the ground each palm came down
    private ParkourMotor Motor => _player.Motor;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.Enemies = _player.UseFamiliarity = Motor.ClumsyMovement = false;
        Motor.FlipStarted += kind => _did.Add((Motor.OnOneHand && Motor.IsCartwheel ? "One" : "") + kind + (Motor.IsReleaseMove ? "Release" : ""));
        Motor.VaultStarted += () => _did.Add("Vault" + Motor.Vault);
        Motor.HandstandStarted += () => _did.Add("Handstand");
        Motor.MoveFailed += move => _did.Add("Failed" + move);
        Motor.HandPlanted += hand => _hands.Add(Motor.HandPoint(hand).Y - Under(Motor.HandPoint(hand)));
        int part = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--part="))?[7..].ToInt() ?? 0;
        try
        {
            if (part is 0 or 1) { await Sideways(); await Injured(); }
            if (part is 0 or 2) { await Springs(); await Shapes(); await Getup(); }
            if (part is 0 or 3) { await Handstands(); await OnBars(); }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private const string Right = "10 right 40;14 flip 3";

    private async Task Sideways()
    {
        await Play(8, Open, 0f, Right, 80);
        float over = _player.GlobalPosition.X - Open.X;
        Check("Cartwheel at agility 8", Did == "CartRight" && over is > 2f and < 6f, $"{Did}, {over:0.0} m");
        Check("Both hands on the ground", _hands.Count == 2 && _hands.All(h => Mathf.Abs(h) < 0.03f), string.Join(", ", _hands.Select(h => $"{h:0.00}")));
        await Play(8, Open, 0f, Right.Replace("right", "left"), 80);
        Check("And to the left", Did == "CartLeft" && _player.GlobalPosition.X < Open.X - 2f, $"{Did}, {_player.GlobalPosition.X - Open.X:0.0} m");
        await Play(8, new(8.8f, 0.05f, -28f), 0f, Right, 80);
        Check("Up the steps, hands on them", Did == "CartRight" && _hands.All(h => Mathf.Abs(h) < 0.03f) && _player.GlobalPosition.Y > 0.1f, $"{Did}, up {_player.GlobalPosition.Y:0.00} m, hands {string.Join(", ", _hands.Select(h => $"{h:0.00}"))}");
        await Play(11, Open, 0f, Right, 80);
        Check("One hand at agility 11", Did == "OneCartRight" && _hands.Count == 1, $"{Did}, {_hands.Count} hands");
        await Play(14, Open, 0f, Right, 80);
        Check("Side aerial at agility 14", Did == "SideRight", Did);
        await Play(14, Open, 0f, "0 freerun 1;2 freerun 1;" + Right, 80);
        Check("Free-running, flip stays on the hands", Did == "OneCartRight", Did);
        await Play(3, Open, 0f, Right, 80);
        Check("Too clumsy, it goes wrong", Did.Contains("FailedCartwheel"), Did);
        foreach (var (pick, wants) in new[] { (SideMove.Cartwheel, "CartRight"), (SideMove.OneHanded, "OneCartRight"), (SideMove.Aerial, "SideRight") })
        {
            Motor.SideMove = pick;
            await Play(18, Open, 0f, Right, 80);
            Check($"Picked in the menu: {pick}", Did == wants, Did);
        }
        Motor.SideMove = SideMove.Auto;
    }

    private async Task Injured()
    {
        var wounds = _player.Classes.Self.Wounds;
        async Task<string> With(string presses, params BodyZone[] broken)
        {
            await Play(18, Open, 0f, presses, 90, () => { foreach (var zone in broken) wounds.Take(9999f, [zone], false, false); });
            return Did;
        }
        bool was = Wounds.Enabled;
        Wounds.Enabled = true;
        string how = await With(Right, BodyZone.LeftArm);
        Check("A broken arm: a cartwheel on the other", how == "OneCartRight" && Motor.HurtArms == 1, $"{how}, {Motor.HurtArms} bad");
        how = await With("10 slide 3;30 flip 3", BodyZone.LeftArm);
        Check("But no handstand", !how.Contains("Handstand"), how);
        how = await With("10 flip 3", BodyZone.LeftLeg, BodyZone.RightLeg);
        Check("Two broken legs: no flips", !how.Contains("Back"), how);
        Wounds.Enabled = was;
    }

    private async Task Springs()
    {
        await Play(12, Open + Vector3.Back * 3f, 0f, "0 freerun 1;2 freerun 1;10 forward 95;44 flip 3", 110);
        Check("Handspring", Did == "Handspring" && _hands.Count == 2 && _hands.All(h => Mathf.Abs(h) < 0.03f), $"{Did}, {_hands.Count} hands");
        await Play(12, Open + Vector3.Back * 3f, 0f, "10 forward 95;44 flip 3", 110);
        Check("Not free-running it is a round-off", Did == "RoundOff", Did);
        await Play(16, Open + Vector3.Back * 5f, 0f, "0 freerun 1;2 freerun 1;10 forward 95;10 sprint 95;54 jump 3", 110);
        Check("Webster at a sprint", Did == "Webster", Did);
        await Play(14, Wall, East, "0 freerun 1;2 freerun 1;4 forward 120;@4.3 flip 3", 130);
        Check("Handspring over a wall", Did == "VaultHandspring" && _player.GlobalPosition.X > Wall.X + 6f, $"{Did}, {_player.GlobalPosition.X - Wall.X:0.0} m");
        await Play(16, Wall, East, "4 forward 120;4 sprint 120;@4 jump 3;@4.9 flip 3", 130);
        Check("Kong to handspring", Did == "VaultKong KongSpring", Did);
        Motor.VaultSprings = false;
        await Play(16, Wall, East, "4 forward 120;4 sprint 120;@4 jump 3;@4.9 flip 3", 130);
        Check("Switched off, only the kong", !Did.Contains("KongSpring"), Did);
        Motor.VaultSprings = true;
    }

    private async Task Shapes()
    {
        bool straight = false;
        float turned = 0f;
        void Watch() { straight |= Motor.IsLayout; turned = Mathf.Max(turned, Mathf.Abs(Motor.FlipTwist)); }
        async Task Flip(int rating, string presses) { (straight, turned) = (false, 0f); await Play(rating, Open, 0f, presses, 90, null, Watch); }
        await Flip(16, "10 flip 3");
        Check("A tap stays tucked", Did == "Back" && !straight && turned == 0f, $"{Did}, {turned:0.0}");
        await Flip(16, "10 flip 50");
        Check("Held, it is a layout", straight && turned == 0f, $"{straight}, {turned:0.0}");
        await Flip(16, "10 flip 50;16 right 30");
        Check("Pushed sideways, a full twist", turned > 6f && !Motor.IsFallen, $"{turned:0.0} rad");
        await Flip(13, "10 flip 50;16 right 30");
        Check("No twist at agility 13", turned == 0f && straight, $"{turned:0.0} rad");
    }

    private async Task Getup()
    {
        await Play(12, Open, 0f, "62 jump 3", 130, () => Motor.FallOver(false));
        Check("Kip-up from a fall", Did.EndsWith("KipUp") && Motor.FreeToAct, Did);
        await Play(12, Open, 0f, "4 prone 3;34 dash 3;90 jump 3", 170);
        Check("Kip-up from lying on the back", Did.EndsWith("KipUp") && Motor.FreeToAct, Did);
        await Play(8, Open, 0f, "4 prone 3;34 dash 3;90 jump 3", 170);
        Check("Below agility 10 it just gets up", !Did.Contains("KipUp") && !Motor.IsProne, Did);
    }

    private async Task Handstands()
    {
        float walked = 0f;
        bool lost = false;
        await Play(12, Open, 0f, "10 slide 3;30 flip 3;75 forward 130", 200, null, () => walked = Motor.HandstandWalked);
        Check("Walks on the hands", Motor.IsHandstanding && walked > 1.2f && _player.GlobalPosition.Z < Open.Z - 1f, $"{walked:0.0} m");
        await Tap("jump");
        await Frames(70);
        Check("Over and out", !Motor.IsHandstanding && Motor.FreeToAct && !Motor.IsCrouching, $"crouching {Motor.IsCrouching}");
        await Play(12, Open, 0f, "10 slide 3;30 flip 3;100 slide 3", 170);
        Check("Back down into a crouch", Did == "Handstand" && !Motor.IsHandstanding && Motor.IsCrouching, Did);
        await Play(14, Rail, East, "10 slide 3;30 flip 3;75 forward 130", 200, null, () => lost |= !Motor.IsHandstanding && _player.GlobalPosition.Y < 0.9f);
        Check("Along a rail", Motor.IsHandstanding && !lost && _player.GlobalPosition.X > Rail.X + 1f, $"{_player.GlobalPosition.X - Rail.X:0.0} m, at {_player.GlobalPosition.Y:0.0}");
        await Play(16, Ledge, East, "4 forward 15;@0.9 slide 3;70 flip 3", 200);
        Check("Up off a ledge into a handstand", Did.EndsWith("Handstand") && Motor.IsHandstanding && _player.GlobalPosition.Y > 3.9f, $"{Did}, at {_player.GlobalPosition.Y:0.0}");
        await Play(5, Open, 0f, "10 slide 3;30 flip 3", 90);
        Check("Too clumsy, no handstand", !Motor.IsHandstanding, Did);
    }

    private async Task OnBars()
    {
        int turns = 0, grabs = 0;
        void Grabbed() => grabs++;
        Motor.BarGrabbed += Grabbed;
        async Task Swing(int rating, int until, int frames, bool stopAtRelease = false)
        {
            (turns, grabs) = (0, 0);
            await Play(rating, Bars, East, "4 forward 999;18 jump 3", frames, null, () => { turns = Mathf.Max(turns, Motor.GiantTurns); Pump(until); });
        }
        await Swing(16, 420, 520);
        Check("Giant swings", turns >= 2, $"{turns} turns");
        Check("Flyaway off them", Did.Contains("Flyaway") || Did.Contains("Front"), Did);
        await Swing(10, 9999, 420);
        Check("None at agility 10", turns == 0 && grabs == 1, $"{turns} turns");
        Motor.GiantSwings = false;
        await Swing(16, 9999, 420);
        Check("Nor switched off", turns == 0, $"{turns} turns");
        Motor.GiantSwings = true;
        await Swing(16, 200, 420);
        Check("Release move to the next bar", Did.Contains("Release") && grabs >= 2, $"{Did}, {grabs} grabs");
        Motor.ReleaseMoves = false;
        await Swing(16, 200, 420);
        Check("Switched off, it lets go for good", !Did.Contains("Release"), Did);
        Motor.ReleaseMoves = true;
        Motor.BarGrabbed -= Grabbed;
    }

    // Pushes the way the swing is going, and after a while flips off on the way up in front
    private float _was;
    private int _frame;
    private void Pump(int until)
    {
        if (!Motor.IsOnBar) return;
        bool on = Mathf.Wrap(Motor.SwingAngle - _was, -Mathf.Pi, Mathf.Pi) >= 0f;
        _was = Motor.SwingAngle;
        Input.ActionPress(on ? "forward" : "backward");
        Input.ActionRelease(on ? "backward" : "forward");
        if (_frame > until && on && Motor.SwingAngle is > 0.9f and < 1.5f) Input.ActionPress("flip"); else Input.ActionRelease("flip");
    }

    private string Did => string.Join(" ", _did);

    // From a fresh start. A press is "frame action length", or "@metres action length" from the start
    private async Task Play(int rating, Vector3 at, float yaw, string presses, int frames, Action first = null, Action each = null)
    {
        Free();
        _player.Classes.Self.Restore();
        if (Motor.IsFreerunning) await Tap("freerun");
        Motor.Agility.Rating = rating;
        _player.Rotation = new Vector3(0f, yaw, 0f);
        (_player.GlobalPosition, _player.Velocity) = (at, Vector3.Zero);
        Motor.CancelAll();
        await Frames(12);
        first?.Invoke();
        await Frames(2);
        _did.Clear();
        _hands.Clear();
        var all = presses.Split(';').Select(p => p.Split(' ')).ToArray();
        var from = all.Select(p => p[0][0] == '@' ? -1 : int.Parse(p[0])).ToArray();
        for (_frame = 0; _frame < frames; _frame++)
        {
            for (int i = 0; i < all.Length; i++)
            {
                if (from[i] < 0 && _player.GlobalPosition.DistanceTo(at) > float.Parse(all[i][0][1..])) from[i] = _frame;
                if (_frame == from[i]) Input.ActionPress(all[i][1]);
                else if (from[i] >= 0 && _frame == from[i] + int.Parse(all[i][2])) Input.ActionRelease(all[i][1]);
            }
            each?.Invoke();
            await Frames(1);
        }
        if (each == null) Free();
    }

    private float Under(Vector3 at)
    {
        var hit = _player.GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(at + Vector3.Up * 0.5f, at + Vector3.Down, uint.MaxValue, [_player.GetRid()]));
        return hit.Count > 0 ? hit["position"].AsVector3().Y : -99f;
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); await Frames(1); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}
