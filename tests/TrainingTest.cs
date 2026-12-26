using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Changing target with a flick, the training dummies, how well a swordsman guards, the sway of a held weapon, and enemies joining in.
// Run: godot --headless --fixed-fps 60 --path . res://tests/training_test.tscn
public partial class TrainingTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private Node3D _scene;
    private DemoPlayer _player;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;

    public override async void _Ready()
    {
        GD.Seed(7);
        AddChild(_scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        _player.Motor.ClumsyMovement = false;
        Classes.Striker.Familiarity = Classes.Sword.Familiarity = null;
        await Frames(2);
        try
        {
            await Flicks();
            await Guards();
            await Sways();
            await Everyone();
            await JoinIn();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Flicks()
    {
        await Stand("Fighter");
        var first = Dummy(new Vector3(0f, 0f, -3f));
        var second = Dummy(new Vector3(3f, 0f, -3f));
        await Tap("shared_lock", 20);
        Input.ActionPress("look_up", 0.5f);
        await Frames(10);
        Input.ActionRelease("look_up");
        await Frames(10);
        Check("Locked on to the first, at the head", Classes.Target == first.Combatant && Classes.Called == BodyZone.Head, $"{Classes.Called}");
        Input.ActionPress("look_left", 0.55f);
        await Frames(2);
        Check("Nobody that way, no rumble", Classes.FlickPull == 0f, $"{Classes.FlickPull}");
        Input.ActionRelease("look_left");
        await Frames(4);
        Classes.CalledShots = true;
        Input.ActionPress("look_right", 0.6f);
        await Frames(2);
        float half = Classes.FlickPull;
        Input.ActionPress("look_right", 0.8f);
        await Frames(1);
        Check("Half way it rumbles and keeps the target", half is > 0.05f and < 0.35f, $"{half:0.00}");
        await Frames(1);
        Check("All the way it changes", Classes.Target == second.Combatant && Classes.FlickPull == 0f, "");
        float goal = Yaw(second), last = _player.Rotation.Y, fastest = 0f, start = Mathf.Abs(Mathf.AngleDifference(last, goal));
        bool over = false;
        int took = 0;
        float side = Mathf.Sign(Mathf.AngleDifference(last, goal));
        for (; took < 30 && Mathf.Abs(Mathf.AngleDifference(_player.Rotation.Y, goal)) > 0.01f; took++)
        {
            await Frames(1);
            fastest = Mathf.Max(fastest, Mathf.Abs(Mathf.AngleDifference(last, _player.Rotation.Y)));
            last = _player.Rotation.Y;
            over |= Mathf.AngleDifference(last, goal) * side < -0.01f;
        }
        Input.ActionRelease("look_right");
        Check("The view swings round in a quarter of a second, slow at both ends", took is > 6 and <= 15 && !over && start > 0.5f && fastest > start / took * 1.5f, $"{took} frames");
        Check("Still aiming at the head", Classes.Called == BodyZone.Head, $"{Classes.Called}");
        first.QueueFree();
        second.QueueFree();
        await Frames(2);
    }

    private async Task Guards()
    {
        var corners = SwordDrill.AllSides.Where(s => s != Vector2.Zero).ToArray();
        var rng = new RandomNumberGenerator { Seed = 11 };
        async Task<float> Blocked(int cuts, bool feint)
        {
            await Stand("Duelist");
            var foe = Dummy(new Vector3(0f, 0f, -1.35f), DummyMode.SwordGuard);
            await Tap("shared_lock", 10);
            var sword = Classes.Sword;
            sword.Drawn = true;
            int stopped = 0, landed = 0;
            sword.Met += (_, mine, _) => { if (mine) stopped++; };
            sword.Cut += (_, _, _) => landed++;
            for (int i = 0; i < cuts; i++)
            {
                foe.Combatant.Restore();
                Self.Restore();
                foe.GlobalPosition = Open + Vector3.Forward * 1.35f;
                (_player.GlobalPosition, _player.Rotation) = (Open, Vector3.Zero);
                Vector2 side = corners[rng.RandiRange(0, 7)];
                Steer(side);
                await Frames(rng.RandiRange(8, 26));
                if (feint)
                {
                    sword.Feint();
                    await Frames(rng.RandiRange(10, 16));
                    Steer(new Vector2(-side.X, side.Y));
                    sword.Feint();
                    await Frames(5);
                }
                sword.Swing();
                int was = stopped + landed;
                for (int f = 0; f < 70 && stopped + landed == was; f++) await Frames(1);
                Steer(null);
                for (int f = 0; f < 90 && sword.IsBusy; f++) await Frames(1);
            }
            foe.QueueFree();
            await Frames(2);
            return stopped / (float)Mathf.Max(1, stopped + landed);
        }
        float plain = await Blocked(200, false), fooled = await Blocked(60, true);
        Check("A swordsman stops about 60% of plain cuts", plain is > 0.5f and < 0.7f, $"{plain * 100f:0}%");
        Check("And about 25% after a feint", fooled is > 0.12f and < 0.38f, $"{fooled * 100f:0}%");
    }

    private void Steer(Vector2? to)
    {
        foreach (var a in new[] { "look_left", "look_right", "look_up", "look_down", ClassController.SteerAction }) Input.ActionRelease(a);
        if (to is not { } at) return;
        Input.ActionPress(ClassController.SteerAction);
        if (at.X != 0f) Input.ActionPress(at.X > 0f ? "look_right" : "look_left", Mathf.Abs(at.X));
        if (at.Y != 0f) Input.ActionPress(at.Y > 0f ? "look_up" : "look_down", Mathf.Abs(at.Y));
    }

    private async Task Sways()
    {
        await Stand(null);
        _player.Weapons.Draw(Weapon.Hammer);
        await Frames(40);
        // As it is drawn, after everything that moves the arm
        var skeleton = _player.Weapons.Skeleton;
        var palm = new BoneAttachment3D { BoneName = Enumerable.Range(0, skeleton.GetBoneCount()).Select(i => skeleton.GetBoneName(i)).First(n => n.EndsWith("RightHand")) };
        skeleton.AddChild(palm);
        Vector3 Hand() => palm.GlobalPosition;
        var sway = _player.Animator.Sway;
        float held = sway.Now;
        _player.Weapons.Draw(Weapon.None);
        await Frames(60);
        Check("A held weapon sways, empty hands don't", held > 1f && sway.Now < 0.05f, $"{held:0.0}, {sway.Now:0.00}");
        // With everything else still, how far the hand goes, and that the aim stays
        _player.Weapons.Draw(Weapon.Pistol);
        _player.Camera.AimSway = false;
        Input.ActionPress("aim");
        await Frames(60);
        async Task<(float Hand, float Aim)> Drift(float metres)
        {
            sway.Metres = metres;
            await Frames(10);
            Vector3 aim = _player.Weapons.AimPoint;
            var low = Hand();
            var high = low;
            float off = 0f;
            for (int i = 0; i < 240; i++) { await Frames(1); low = low.Min(Hand()); high = high.Max(Hand()); off = Mathf.Max(off, _player.Weapons.AimPoint.DistanceTo(aim)); }
            return ((high - low).Length(), off);
        }
        var still = await Drift(0f);
        var with = await Drift(0.012f);
        Input.ActionRelease("aim");
        Check("By a centimetre or two", with.Hand - still.Hand is > 0.006f and < 0.045f, $"{(with.Hand - still.Hand) * 100f:0.0} cm");
        Check("And never the aim", Mathf.Abs(with.Aim - still.Aim) < 0.002f, $"{with.Aim * 100f:0.00} cm, {still.Aim * 100f:0.00} without");
        _player.Camera.AimSway = true;
        _player.Weapons.Draw(Weapon.None);
    }

    private async Task Everyone()
    {
        await Stand("Fighter");
        _player.GlobalPosition = new Vector3(20f, 0.05f, 28f);
        _player.LineUp = DemoPlayer.EveryWeapon;
        _player.Enemies = true;
        await Frames(30);
        var all = _player.Dummies.ToArray();
        Check("One of each in the arena", Enum.GetValues<DummyMode>().All(m => all.Count(d => d.Mode == m) == 1), $"{all.Length}");
        var space = _player.GetWorld3D().DirectSpaceState;
        var stuck = all.Where(d => !d.IsOnFloor() || d.GlobalPosition.Y > 0.2f).Select(d => d.Mode).ToArray();
        Check("All of them on the floor", stuck.Length == 0, string.Join(", ", stuck));

        _player.DummyDrive = 1f;
        foreach (var dummy in all)
        {
            if (dummy.Mode is DummyMode.Idle or DummyMode.Guard or DummyMode.Roam or DummyMode.SwordGuard) continue;
            Self.Restore();
            dummy.Combatant.Restore();
            _player.GlobalPosition = dummy.GlobalPosition + dummy.Combatant.Facing * (dummy.Mode == DummyMode.Pistol ? 4f : 1.4f);
            _player.LookAt(dummy.GlobalPosition with { Y = _player.GlobalPosition.Y });
            _player.Velocity = Vector3.Zero;
            bool hurt = false;
            int waited = 0;
            for (; waited < 900 && !hurt; waited++) { await Frames(1); hurt = Self.Health < Self.MaxHealth; }
            Check($"{DemoPlayer.DummyNames[dummy.Mode]} attacks", hurt, $"{waited / 60f:0.0} s");
        }
        _player.GlobalPosition = Open;
        _player.DummyDrive = 0f;
        await Frames(30);
        var hammer = all.Single(d => d.Mode == DummyMode.Hammer);
        _player.GlobalPosition = hammer.GlobalPosition + hammer.Combatant.Facing * 1.4f;
        Self.Restore();
        await Frames(240);
        Check("With no drive at all they leave you be", Self.Health == Self.MaxHealth, $"{Self.Health}");
        hammer.RearmTime = 1f;
        hammer.Combatant.Restore();
        var taken = Classes.TakeWeapon(hammer.Combatant);
        bool bare = !hammer.Combatant.Armed;
        await Frames(80);
        Check("A hammer can be taken, and they find another", taken?.Slot == Weapon.Hammer && bare && hammer.Combatant.Armed, $"{taken?.Slot}");
        _player.LineUp = DemoPlayer.DummyNames[DummyMode.Staff];
        await Frames(5);
        Check("Or just the one that is picked", _player.Dummies.Count == 1 && _player.Dummies[0].Mode == DummyMode.Staff, $"{_player.Dummies.Count}");
        (_player.Enemies, _player.LineUp, _player.DummyDrive) = (false, DemoPlayer.PlainFew, 0.5f);
        await Frames(5);
    }

    private async Task JoinIn()
    {
        await Stand("Fighter");
        _player.FoeTuning.Damage = 0f;
        _player.FoeTuning.Aggression = 1f;
        var squad = new EnemySquad(_player.FoeTuning);
        var foes = new[] { new Vector3(-1.6f, 0f, -2f), new Vector3(1.6f, 0f, -2f), new Vector3(0f, 0f, 2.6f), new Vector3(3f, 0f, 2f) }.Select(at => _player.AddFoe("Fighter", Open + at, squad, 0f)).ToArray();
        foreach (var foe in foes) foe.Brain.Notice(Self);
        var starts = new List<(float When, int Who)>();
        float clock = 0f;
        var busy = new bool[foes.Length];
        int most = 0;
        for (int i = 0; i < 60 * 60; i++)
        {
            await Frames(1);
            clock += 1f / 60f;
            _player.GlobalPosition = Open;
            for (int k = 0; k < foes.Length; k++)
            {
                bool now = foes[k].Brain.Doing == "attacking";
                if (now && !busy[k]) starts.Add((clock, k));
                busy[k] = now;
            }
            most = Mathf.Max(most, foes.Count(f => f.Brain.HasTurn));
        }
        var gaps = new List<float>();
        for (int i = 1; i < starts.Count; i++) if (starts[i].Who != starts[i - 1].Who) gaps.Add(starts[i].When - starts[i - 1].When);
        Check("Never more than two at a time", most == 2, $"{most}");
        float mean = gaps.Average(), spread = Mathf.Sqrt(gaps.Average(g => (g - mean) * (g - mean)));
        Check("The second comes when it likes: now and then close behind, mostly not", gaps.Count > 12 && gaps.Any(g => g < 0.6f) && gaps.Count(g => g < 0.6f) < gaps.Count * 0.6f && spread > 0.3f, $"{gaps.Count} times, {mean:0.00} s apart give or take {spread:0.00}, {gaps.Count(g => g < 0.6f)} close");
        foreach (var foe in foes) foe.QueueFree();
        await Frames(2);
    }

    private float Yaw(CombatDummy foe) { Vector3 to = foe.GlobalPosition - _player.GlobalPosition; return Mathf.Atan2(-to.X, -to.Z); }

    private CombatDummy Dummy(Vector3 at, DummyMode mode = DummyMode.Idle)
    {
        var dummy = new CombatDummy { Mode = mode, Position = Open + at, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(dummy);
        return dummy;
    }

    private async Task Stand(string kind)
    {
        _player.Motor.CancelAll();
        _player.UseClass(kind);
        (_player.GlobalPosition, _player.Rotation, _player.Velocity) = (Open, Vector3.Zero, Vector3.Zero);
        Self.Restore();
        await Frames(35);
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
