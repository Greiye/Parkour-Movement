using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Called shots, and slips that take the head off the line.
// Run: godot --headless --fixed-fps 60 --path . res://tests/called_shot_test.tscn
public partial class CalledShotTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private PartGlow Glow => _player.GetChildren().OfType<PartGlow>().First();

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        (_player.UseFamiliarity, _player.Motor.ClumsyMovement, _player.Enemies) = (false, false, false);
        Wounds.Roll = () => 0.999f;
        try { await Picking(); await Hitting(); await Shooting(); await Slinging(); await Cutting(); await Slipping(); await Rolling(); await Others(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Picking()
    {
        _player.UseClass("Boxer");
        await Face(Vector3.Forward * 1.1f);
        float pitch = _player.Camera.Pitch;
        Check("Nothing is called at first", Classes.Called == null && Classes.AimedAt?.Zone == BodyZone.Torso && Glow.Lit == null, $"{Classes.Called}, {Classes.AimedAt?.Zone}");
        // They face us, so their left is on our right
        foreach (var (way, zone) in new[] { ("look_up", BodyZone.Head), ("look_down", BodyZone.Torso), ("look_right", BodyZone.LeftArm), ("look_down", BodyZone.LeftLeg), ("look_left", BodyZone.RightLeg),
            ("look_up", BodyZone.Torso), ("look_left", BodyZone.RightArm), ("look_right", BodyZone.Torso) })
        {
            await Push(way, 0.45f);
            Check($"A small push {way[5..]} is the {Wounds.Name(zone)}", Classes.Called == zone && Glow.Lit?.Zone == zone, $"{Classes.Called}, lit {Glow.Lit?.Zone}");
        }
        await Push("look_up", 0.45f);
        await Frames(90);
        Check("It stays", Classes.Called == BodyZone.Head, $"{Classes.Called}");
        Check("The camera keeps them in view", Mathf.Abs(_player.Camera.Pitch - pitch) < 0.35f, $"{_player.Camera.Pitch:0.00} from {pitch:0.00}");

        var first = Classes.Target;
        var second = new CombatDummy { Mode = DummyMode.Idle, Position = Open + new Vector3(2.5f, 0f, -2f), Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(second);
        await Frames(5);
        await Push("look_right", 1f);
        Check("A full flick changes target and keeps the part", Classes.Target == second.Combatant && Classes.Called == BodyZone.Head, $"{(Classes.Target == first ? "the first" : "the other")}, {Classes.Called}");
        second.QueueFree();
        await Frames(3);

        await Face(Vector3.Forward * 1.1f);
        Classes.CallBy(new Vector2(3f, -25f));
        bool early = Classes.Called != null;
        Classes.CallBy(new Vector2(2f, -25f));
        Check("The mouse picks too", !early && Classes.Called == BodyZone.Head, $"{Classes.Called}");
        Classes.CalledShots = false;
        await Frames(2);
        Check("Switched off", Classes.Called == null && !Classes.Calling && Glow.Lit == null, $"{Classes.Called}");
        Classes.CalledShots = true;
    }

    private async Task Hitting()
    {
        foreach (var (ways, zone) in Calls)
        {
            await Face(Vector3.Forward * 1.1f);
            foreach (var way in ways) await Push(way, 0.45f);
            var (hand, shoulder) = (Follow("RightHand"), Follow("RightArm"));
            float near = 9f, off = 0f;
            await Tap("monk_right");
            for (int i = 0; i < 30; i++) 
            {
                await Frames(1);
                Vector3 mark = Foe.PointOn(zone);
                if (hand.GlobalPosition.DistanceTo(mark) is var gap && gap < near) (near, off) = (gap, Mathf.RadToDeg((hand.GlobalPosition - shoulder.GlobalPosition).AngleTo(mark - shoulder.GlobalPosition)));
            }
            Check($"A punch at the {Wounds.Name(zone)}", Foe.LastHit == zone && Foe.Wounds.Health(zone) < 1f && off < 14f, $"{Foe.LastHit}, the arm {off:0} degrees off, the fist {near:0.00} m away");
        }
    }

    private async Task Shooting()
    {
        _player.UseClass("Sorcerer");
        foreach (var (ways, zone) in Calls)
        {
            await Face(Vector3.Forward * 8f);
            foreach (var way in ways) await Push(way, 0.45f);
            await Tap("sorcerer_bolt");
            await Until(() => Foe.Health < Foe.MaxHealth, 60);
            Check($"A bolt at the {Wounds.Name(zone)}", Foe.LastHit == zone, $"{Foe.LastHit}");
        }
    }

    private async Task Cutting()
    {
        _player.UseClass("Fighter");
        foreach (var (ways, zone) in Calls)
        {
            await Face(Vector3.Forward * 1.3f);
            if (!Classes.Sword.Drawn) Classes.ToggleSword();
            await Frames(5);
            foreach (var way in ways) await Push(way, 0.45f);
            await Tap(ClassController.SwingAction);
            await Until(() => Foe.Health < Foe.MaxHealth, 60);
            Check($"A cut at the {Wounds.Name(zone)}", Foe.LastHit == zone, $"{Foe.LastHit}, called {Classes.Called}");
        }
        await Frames(40);
        Input.ActionPress(ClassController.SteerAction);
        await Frames(5);
        var had = Classes.Called;
        Input.ActionPress("look_up", 0.6f); await Frames(12);
        Check("With LT held the stick is the blade's", Classes.Steering && !Classes.Calling && Classes.Called == had && Glow.Lit == null && Classes.Sword.Spot.Y > 0.1f, $"{had}, {Classes.Called}, blade at {Classes.Sword.Spot}");
        Free();
        if (Classes.SwordOut) Classes.ToggleSword();
    }

    private async Task Slipping()
    {
        _player.UseClass("Boxer");
        // From the hips' side of the body, since they turn to keep facing the opponent as they step
        var (head, foot) = (Follow("Head"), _player.Weapons.Skeleton);
        Vector3 Brow() => _player.GlobalBasis.Inverse() * (head.GlobalPosition - foot.GlobalPosition);
        foreach (var (name, way) in new[] { ("left", "left"), ("right", "right"), ("back", "backward"), ("under", "") })
        {
            await Face(Vector3.Forward * 1.3f);
            float tall = head.GlobalPosition.Y;
            Vector3 rest = Brow(), most = Vector3.Zero, model = Vector3.Zero;
            Vector3 began = _player.GlobalPosition;
            if (way != "") Input.ActionPress(way);
            await Tap("monk_slip");
            float low = 0f;
            for (int i = 0; i < 32; i++)
            {
                await Frames(1);
                Vector3 off = Brow() - rest;
                low = Mathf.Min(low, head.GlobalPosition.Y - tall);
                if ((off with { Y = 0f }).Length() > (most with { Y = 0f }).Length()) (most, model) = (off, _player.GlobalBasis.Inverse() * Self.HeadShift);
            }
            Free();
            float went = _player.GlobalPosition.DistanceTo(began);
            Check($"The feet take a small step ({name})", way == "" ? went < 0.05f : went is > 0.15f and < 0.75f, $"{went:0.00} m");
            bool ok = way switch { "left" => most.X < -0.22f, "right" => most.X > 0.22f, "backward" => most.Z > 0.15f, _ => low < -0.2f };
            Check($"The head goes {name}", ok, $"{most:0.00}, down {-low:0.00}, reckoned {model:0.00}");
            await Frames(20);
            Check("And comes back", (Brow() - rest).Length() < 0.12f && !Self.HeadOffLine, $"{(Brow() - rest).Length():0.00} m off");
        }

        // Past the moment nothing can touch them, the head is still out of the way and the body isn't
        await Face(Vector3.Forward * 1.3f);
        Input.ActionPress("left");
        await Tap("monk_slip");
        await Until(() => Self.Invulnerable > 0f, 5);
        await Until(() => Self.Invulnerable <= 0f, 60);
        Free();
        var high = Self.Take(new HitInfo { Source = Foe, Direction = Vector3.Back, Damage = 5f, At = Self.PointOn(BodyZone.Head) });
        var low_ = Self.Take(new HitInfo { Source = Foe, Direction = Vector3.Back, Damage = 5f, At = Self.PointOn(BodyZone.Torso) });
        Check("A blow at the head finds nothing, one at the body lands", high == HitResult.Evaded && low_ == HitResult.Hit, $"{high}, {low_}");

        // One of the enemies shows it too, and the player's stick picks nothing for them
        var foe = _player.AddFoe("Boxer", _player.GlobalPosition + Vector3.Forward * 6f, new EnemySquad(new EnemyTuning()), Mathf.Pi);
        await Frames(30);
        var brow = Follow("Head", (Skeleton3D)foe.FindChildren("*", "Skeleton3D", true, false)[0]);
        Vector3 At() => foe.GlobalBasis.Inverse() * (brow.GlobalPosition - foe.GlobalPosition);
        Vector3 stood = At();
        float moved = 0f;
        Input.ActionPress("look_up", 0.3f);
        foe.Classes.Pad.Down(foe.Classes.Kit.SlotOf("monk_slip") ?? default);
        for (int i = 0; i < 20; i++) { await Frames(1); moved = Mathf.Max(moved, (At() - stood).Length()); }
        Free();
        Check("An enemy boxer's head moves as well", moved > 0.2f, $"{moved:0.00} m");
        Check("The player's stick picks nothing for them", foe.Classes.Called == null && !foe.Classes.Calling, $"{foe.Classes.Called}");
        foe.QueueFree();
    }

    private async Task Slinging()
    {
        _player.UseClass("Gunslinger");
        foreach (var (ways, zone) in Calls)
        {
            await Face(Vector3.Forward * 8f);
            foreach (var way in ways) await Push(way, 0.45f);
            await Frames(30);
            await Tap("gunslinger_shoot");
            await Until(() => Foe.Health < Foe.MaxHealth, 60);
            Check($"A pistol shot at the {Wounds.Name(zone)}", Foe.LastHit == zone, $"{Foe.LastHit}");
        }
        foreach (var (ways, zone) in Calls)
        {
            await Face(Vector3.Forward * 8f);
            foreach (var way in ways) await Push(way, 0.45f);
            await Frames(30);
            Input.ActionPress("right");
            await Frames(15);
            await Tap("gunslinger_dive");
            Input.ActionRelease("right");
            await Frames(6);
            bool dove = _player.Motor.IsDiving;
            await Tap("gunslinger_shoot");
            await Until(() => Foe.Health < Foe.MaxHealth, 60);
            Check($"A shot at the {Wounds.Name(zone)} out of a dive", dove && Foe.LastHit == zone, $"dove {dove}, {Foe.LastHit}");
            await Frames(90);
        }
    }

    // A slip held on becomes a roll, which takes over the leaning from it
    private async Task Rolling()
    {
        _player.UseClass("Boxer");
        var kit = (BoxerKit)Classes.Kit;
        await Face(Vector3.Forward * 1.3f);
        Vector3 stood = _player.GlobalPosition;
        Input.ActionPress("left");
        Input.ActionPress("monk_slip");
        await Frames(4);
        bool leant = kit.Lean != default;
        bool rolled = await Until(() => kit.Rolling, 40);
        Check("Held on, the slip's lean gives way to the roll", leant && rolled && kit.Lean == default, $"leant {leant}, rolled {rolled}, {kit.Lean}");
        await Until(() => !kit.Rolling, 60);
        float went = _player.GlobalPosition.DistanceTo(stood);
        Check("A roll takes no more than a step either", went is > 0.2f and < 1.2f, $"{went:0.00} m");
        Check("And doesn't come back after it", kit.Lean == default && !Self.HeadOffLine, $"{kit.Lean}");
        Free();

        // A body shot goes for the body, unless a part is picked
        foreach (var (call, zone) in new[] { ((string)null, BodyZone.Torso), ("look_up", BodyZone.Head) })
        {
            await Face(Vector3.Forward * 1.1f);
            if (call != null) await Push(call, 0.45f);
            Input.ActionPress("backward");
            await Frames(3);
            await Tap("monk_left");
            Input.ActionRelease("backward");
            await Until(() => Foe.Health < Foe.MaxHealth, 40);
            Check($"A body jab with {call ?? "nothing"} picked", Foe.LastHit == zone, $"{Foe.LastHit}");
        }
    }

    // The picked part is also what a grab closes on, and how high a shield is held
    private async Task Others()
    {
        _player.UseClass("Jiu-Jitsu Fighter");
        foreach (var (ways, part) in new[] { (new[] { "look_up" }, BodyPart.Head), (["look_right"], BodyPart.Wrists), (["look_down"], BodyPart.Ankles) })
        {
            await Face(Vector3.Forward * 1.1f);
            foreach (var way in ways) await Push(way, 0.45f);
            Check($"A Jiu-Jitsu grab at the {part}", ((JiuJitsuKit)Classes.Kit).AimedPart == part, $"{((JiuJitsuKit)Classes.Kit).AimedPart}");
        }
        _player.UseClass("Shieldbearer");
        await Face(Vector3.Forward * 2f);
        var shield = (ShieldbearerKit)Classes.Kit;
        Input.ActionPress("shield_raise");
        await Push("look_down", 0.45f);
        bool low = shield.IsLow;
        await Push("look_up", 0.45f);
        Check("The shield goes low for a leg and high again", low && !shield.IsLow, $"{low}, {shield.IsLow}");
        Free();
    }

    private static readonly (string[] Ways, BodyZone Zone)[] Calls = [(["look_up"], BodyZone.Head), (["look_right"], BodyZone.LeftArm), (["look_left"], BodyZone.RightArm), (["look_down"], BodyZone.LeftLeg), (["look_up", "look_down"], BodyZone.Torso)];

    // --- helpers

    // Where a bone ends up after everything that moves it
    private BoneAttachment3D Follow(string ending, Skeleton3D sk = null)
    {
        sk ??= _player.Weapons.Skeleton;
        if (sk.GetNodeOrNull<BoneAttachment3D>("Test" + ending) is { } had) return had;
        var it = new BoneAttachment3D { Name = "Test" + ending, BoneName = Enumerable.Range(0, sk.GetBoneCount()).Select(i => sk.GetBoneName(i)).First(n => n.EndsWith(ending)) };
        sk.AddChild(it);
        return it;
    }

    private async Task Push(string way, float by) { Input.ActionPress(way, by); await Frames(10); Input.ActionRelease(way); await Frames(6); }

    private async Task Face(Vector3 offset)
    {
        Free();
        Classes.StandDown();
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        _scene.AddChild(_foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + offset, Rotation = new Vector3(0f, Mathf.Pi, 0f) });
        Self.Restore();
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        _player.Motor.CancelAll();
        _player.Camera.ResetPitch();
        await Frames(10);
        await Tap("shared_lock");
        await Frames(25);
    }

    private void Check(string name, bool ok, string detail) { GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})"); if (!ok) _failures++; }
    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }
}
