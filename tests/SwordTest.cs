using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Steers the sword through the pad's own actions, against a swordsman who does as told, and the practice post.
// Run: godot --headless --fixed-fps 60 --path . res://tests/sword_test.tscn
public partial class SwordTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private const string Steer = ClassController.SteerAction, Swing = ClassController.SwingAction, Break = ClassController.BreakAction, Draw = ClassController.SwordAction;
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;
    private readonly List<BladeMeeting> _met = new();

    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;
    private Combatant Self => _player.Classes.Self;
    private Sword Mine => Classes.Sword;
    private Sword Theirs => _foe.Sword;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        Motor.ClumsyMovement = false;
        _player.BodyParts = false; // BodyPartTest has the parts, the damage here is to the point
        _player.Enemies = false;
        Mine.Met += (kind, _, _) => _met.Add(kind);
        try
        {
            await AnyClass();
            await Steering();
            await Cuts();
            await Blocks();
            await Parries();
            await Locks();
            await Catches();
            await Walls();
            await OtherBlows();
            await Taken();
            await Learning();
            await Post();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task AnyClass()
    {
        foreach (string name in DemoPlayer.ClassNames.Where(n => DemoPlayer.KitNamed(n) != null))
        {
            _player.UseClass(name);
            await Place(Open);
            await Press(Draw, 20);
            bool drawn = Mine.Drawn && Classes.InCombat;
            Lean(1f, 0f);
            await Frames(40);
            float off = _player.SwordArms.Tip.DistanceTo(Mine.On(1f));
            bool right = Local(1f).X > 0.25f && Local(1f).Y > Local(0f).Y + 0.6f;
            Free();
            await Press(Swing, 5);
            bool swings = Mine.IsBusy;
            await Frames(50);
            Check($"{name} fences", drawn && right && swings && off < 0.06f, $"drawn {drawn}, right {right}, swings {swings}, {off * 100f:0.0} cm between what is seen and what hits");
            await Press(Draw, 10);
            Check($"{name} gets its buttons back", !Mine.Drawn && !Classes.SwordTakes(PadSlot.X) && !Classes.SwordTakes(PadSlot.LT), "");
            Classes.StandDown();
        }
        _player.UseClass("Ranger");
        await Place(Open);
        await Press(Draw, 10);
        Classes.StandDown();
        await Frames(5);
        foreach (var a in new[] { "ranger_draw", ClassController.SteerAction }) Input.ActionPress(a);
        await Frames(10);
        Check("LT draws the sword again and steers it", Mine.Drawn && Mine.Steering && Classes.Kit.Pose.Kind != KitPoseKind.Bow, $"{Classes.Kit.Pose.Kind}");
        Input.ActionRelease("ranger_draw");
        Free();
        Classes.StandDown();
        _player.UseClass(null);
        await Press(Draw, 10);
        Check("Without a class there is no sword", !Mine.Drawn, "");
        _player.UseClass("Fighter");
    }

    private async Task Steering()
    {
        await Ready();
        foreach (var (x, y, name, at) in new (float, float, string, Func<Vector3, Vector3, bool>)[]
        {
            (1f, 0f, "right, upright", (hilt, tip) => hilt.X > 0.2f && tip.X > 0.2f && tip.Y - hilt.Y > 0.7f),
            (-1f, 0f, "left, upright", (hilt, tip) => hilt.X < -0.2f && tip.X < -0.2f && tip.Y - hilt.Y > 0.5f),
            (0f, 1f, "overhead, level", (hilt, tip) => Mathf.Abs(tip.Y - hilt.Y) < 0.3f && Mathf.Min(tip.Y, hilt.Y) > 1.5f && Mathf.Abs(tip.X - hilt.X) > 0.6f),
            (0f, -1f, "low, level", (hilt, tip) => Mathf.Abs(tip.Y - hilt.Y) < 0.3f && Mathf.Max(tip.Y, hilt.Y) < 1.1f && Mathf.Abs(tip.X - hilt.X) > 0.6f),
        })
        {
            Lean(x, y);
            await Frames(45);
            Vector3 hilt = Local(0f), tip = Local(1f);
            Check($"The blade goes {name}", at(hilt, tip), $"hilt {hilt:0.00}, tip {tip:0.00}");
        }
        float yaw = _player.Rotation.Y;
        Lean(1f, 0f);
        await Frames(30);
        Check("The view stays still while steering", Mathf.Abs(_player.Rotation.Y - yaw) < 0.01f, $"{_player.Rotation.Y - yaw}");
        Input.ActionRelease("look_right");
        Classes.SteerBy(new Vector2(-400f, 0f));
        await Frames(30);
        Check("The mouse steers too", Mine.Spot.X < -0.9f, $"{Mine.Spot}");
        Free();
        await Frames(80);
        Check("Let go, it comes back in front", Mine.Spot.Length() < 0.05f, $"{Mine.Spot}");
    }

    private async Task Cuts()
    {
        foreach (var from in SwordDrill.AllSides)
        {
            await Face(1.35f);
            _foe.Sword.Drawn = false;
            _foe.Combatant.Armed = false;
            Lean(from.X, from.Y);
            await Frames(30);
            await Tap(Swing);
            Free();
            Lean(-from.X, -from.Y);
            await Until(() => Mine.State == SwordState.Recover, 60);
            float dealt = 100f - _foe.Combatant.Health;
            Check($"From {from} it cuts once, and ends across", dealt is > 10f and < 25f && (from == Vector2.Zero || Mine.Spot.Dot(-from) > 0.4f), $"{dealt} damage, ends at {Mine.Spot}");
            Free();
        }
        await Face(3.2f);
        await Press(Swing, 50);
        Check("Out of reach it cuts nobody", _foe.Combatant.Health >= 100f, $"{_foe.Combatant.Health}");
    }

    // They swing from this side, theirs, with the player's blade held where told
    private async Task TheySwing(Vector2 from, Vector2? guard, int hold = 35, Func<Task> as_ = null)
    {
        await Face(1.35f);
        if (guard is { } g) Lean(g.X, g.Y);
        (Theirs.Steering, Theirs.Steer) = (true, from);
        await Frames(hold);
        _met.Clear();
        Theirs.Swing();
        if (as_ != null) await as_();
        await Until(() => Theirs.State == SwordState.Swing, 40);
        await Until(() => Theirs.State != SwordState.Swing, 60);
    }

    private async Task Blocks()
    {
        foreach (var from in SwordDrill.AllSides.Where(s => s != Vector2.Zero))
        {
            Vector2 facing = new(-from.X, from.Y);
            await TheySwing(from, facing);
            Check($"A blade in the way stops a cut from {from}", Self.Health >= Self.MaxHealth && _met.Contains(BladeMeeting.Block), $"{Self.Health}, {string.Join(' ', _met)}");
            Free();
            await TheySwing(from, -facing);
            Check("On the wrong side it doesn't", Self.Health < Self.MaxHealth, $"{Self.Health}, {string.Join(' ', _met)}");
            Free();
        }
        var stopped = new List<Vector2>();
        foreach (var guard in new Vector2[] { new(0.4f, 0f), new(-0.4f, 0f), new(0f, 0.4f), new(0f, -0.4f), new(0.6f, 0f), new(-0.6f, 0f) })
        {
            await TheySwing(Vector2.Zero, guard);
            if (Self.Health >= Self.MaxHealth) stopped.Add(guard);
            Free();
        }
        Check("A thrust is stopped near the middle", stopped.Count >= 2, string.Join(' ', stopped));
        await TheySwing(new(1f, 0f), null);
        Check("Held loosely it stops nothing", Self.Health < Self.MaxHealth, $"{Self.Health}");
        // The other way about
        await Face(1.35f);
        (Theirs.Steering, Theirs.Steer) = (true, new(-1f, 0f));
        Lean(1f, 0f);
        await Frames(35);
        await Tap(Swing);
        await Until(() => Mine.State == SwordState.Bounce, 40);
        Check("Theirs stops ours, which springs back", Mine.State == SwordState.Bounce && _foe.Combatant.Health >= 100f, $"{Mine.State}, {_foe.Combatant.Health}");
        Free();
    }

    private async Task Parries()
    {
        // Moved at different moments, to see how much time there is for it
        int good = 0;
        string seen = "";
        for (int late = 0; late <= 40; late += 2)
        {
            await TheySwing(new(1f, 0f), new(0.5f, 0f), as_: async () => { await Frames(late); Lean(-1f, 0f); });
            bool parried = _met.Contains(BladeMeeting.Parry) && Self.Health >= Self.MaxHealth && _foe.Combatant.Exposed > 0.5f && _foe.Combatant.Stunned > 0f;
            if (parried) good++;
            seen += $"{late}: {(_met.Count > 0 ? _met[0].ToString() : "hit")} ";
            Free();
        }
        Check("A blade moving into the cut knocks it away and leaves them open", good >= 3, seen);
    }

    // Both cut at once. The one who starts much later is hit first
    private async Task<bool> Lock(int late)
    {
        await Face(1.35f);
        Lean(1f, 0f);
        (Theirs.Steering, Theirs.Steer) = (true, new(1f, 0f));
        await Frames(35);
        _met.Clear();
        Theirs.Swing();
        await Frames(late);
        await Tap(Swing);
        bool locked = await Until(() => Mine.IsLocked, 40);
        Free();
        return locked;
    }

    private async Task Locks()
    {
        int strength = Self.Stats.Strength;
        var locks = new List<int>();
        for (int late = 0; late <= 14; late += 2) if (await Lock(late)) locks.Add(late);
        Check("Two cuts at once lock the blades", locks.Count >= 3, $"{string.Join(' ', locks)} frames after theirs");
        int at = locks.Count > 0 ? locks[locks.Count / 2] : 0;
        await Lock(at);
        for (int i = 0; i < 20 && Mine.IsLocked; i++) await Press(Swing, 5);
        Check("Pushing harder wins it", _foe.Combatant.Exposed > 0f && _foe.Combatant.Stunned > 0f && Self.Stunned <= 0f, $"they are stunned {_foe.Combatant.Stunned}");
        await Lock(at);
        await Until(() => !Mine.IsLocked, 200);
        Check("Doing nothing loses it", Self.Stunned > 0f, $"stunned {Self.Stunned}");
        Self.Stats.Strength = 20;
        await Lock(at);
        await Until(() => !Mine.IsLocked, 200);
        Check("Unless one is much stronger", Self.Stunned <= 0f && _foe.Combatant.Stunned > 0f, $"stunned {Self.Stunned}, they {_foe.Combatant.Stunned}");
        Self.Stats.Strength = strength;
        await Lock(at);
        float stamina = Self.Stamina, apart = _foe.GlobalPosition.DistanceTo(_player.GlobalPosition);
        await Press(Break, 15);
        Check("Or shoves free for stamina", !Mine.IsLocked && Self.Stamina < stamina - 5f && _foe.GlobalPosition.DistanceTo(_player.GlobalPosition) > apart + 0.3f, $"stamina {stamina} to {Self.Stamina}, {apart} to {_foe.GlobalPosition.DistanceTo(_player.GlobalPosition)} m");
    }

    private async Task Catches()
    {
        // Close in, their cut comes down on the crossguard
        async Task<bool> Catch()
        {
            foreach (var guard in new Vector2[] { new(-0.75f, 0.1f), new(-0.6f, 0.4f), new(-0.8f, -0.2f), new(-0.9f, 0.35f) })
            {
                await Face(1.05f);
                Lean(guard.X, guard.Y);
                (Theirs.Steering, Theirs.Steer) = (true, new(0.8f, -0.6f));
                await Frames(35);
                Theirs.Swing();
                if (await Until(() => Mine.HasCaught, 40)) return true;
                Free();
            }
            return false;
        }
        bool caught = await Catch();
        Check("Close to the hilt the crossguard holds their blade", caught && Theirs.IsCaught && Self.Health >= Self.MaxHealth, $"{Mine.State}");
        await Press(Break, 5);
        Check("And wrenches it out of the hand", !Theirs.Drawn && !_foe.Combatant.Armed && Mine.Drawn, $"armed {_foe.Combatant.Armed}");
        Free();
        _foe.RearmTime = 1f;
        await Frames(120);
        Check("They fetch another", Theirs.Drawn, "");
        await Catch();
        await Until(() => !Mine.HasCaught, 150);
        Check("Held too long it slips free", Theirs.Drawn && !Theirs.IsCaught, $"{Theirs.State}");
        Free();
    }

    private async Task Walls()
    {
        await Ready();
        var wall = new StaticBody3D { Position = Open + new Vector3(-0.75f, 1.5f, -0.6f) };
        wall.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.2f, 3f, 1.6f) } });
        _scene.AddChild(wall);
        Lean(1f, 0f);
        await Frames(30);
        _met.Clear();
        await Tap(Swing);
        await Until(() => Mine.State == SwordState.Bounce, 40);
        Check("A wall stops the swing", _met.Contains(BladeMeeting.Wall) && Mine.State == SwordState.Bounce, $"{Mine.State}, {string.Join(' ', _met)}");
        wall.QueueFree();
        Free();
        await Frames(40);
    }

    // Fists and knives against the blade
    private async Task OtherBlows()
    {
        async Task<float> Punch(Vector2? guard)
        {
            await Ready(DummyMode.Attack, 1.1f);
            if (guard is { } g) Lean(g.X, g.Y);
            float health = Self.Health;
            await Until(() => _foe.Striker.HasLanded, 260);
            await Frames(2);
            Free();
            return health - Self.Health;
        }
        float bare = await Punch(null), front = await Punch(new(0f, 0f)), aside = await Punch(new(1f, 0f));
        Check("The blade in front stops a punch, held aside it doesn't", bare > 5f && front < bare * 0.5f && aside > 5f, $"{bare}, {front}, {aside}");
    }

    private async Task Taken()
    {
        _player.UseFamiliarity = true;
        await Face(1.3f);
        _player.Familiarity.Xp[WeaponFamiliarity.Knife] = WeaponFamiliarity.MaxXp;
        var item = Classes.TakeWeapon(_foe.Combatant);
        await Frames(5);
        Check("A sword taken from someone is the one in hand, and strange to it", Mine.Drawn && Mine.Item == item && !Theirs.Drawn && _player.Familiarity.Level(item.Id) <= 0.001f, $"{_player.Familiarity.Level(item.Id)}, {_player.NameOf(_player.WeaponInHand)}");
        Mine.Item = WeaponItem.Own(Weapon.Sword);
        _player.Familiarity.Xp.Clear();
    }

    private async Task Learning()
    {
        _player.UseFamiliarity = true;
        var learned = new Dictionary<string, float>();
        foreach (string name in DemoPlayer.ClassNames.Where(n => DemoPlayer.KitNamed(n) != null))
        {
            _player.UseClass(name);
            _player.Familiarity.Xp.Clear();
            _player.Familiarity.Earn(WeaponFamiliarity.Sword, 10f, true);
            learned[name] = _player.Familiarity.Xp.GetValueOrDefault(WeaponFamiliarity.Sword);
        }
        Check("Every class learns the sword, the Duelist fastest", learned.Values.All(v => v > 0f) && learned.Where(l => l.Key != "Duelist").All(l => l.Value < learned["Duelist"]), string.Join(", ", learned.Select(l => $"{l.Key} {l.Value:0.0}")));
        _player.UseClass("Fighter");
        _player.Familiarity.Xp.Clear();
        await Face(1.35f);
        _foe.Combatant.Armed = false;
        await Press(Swing, 60);
        Check("A cut teaches it", _player.Familiarity.Xp.GetValueOrDefault(WeaponFamiliarity.Sword) > 10f, $"{_player.Familiarity.Xp.GetValueOrDefault(WeaponFamiliarity.Sword)}");
        _player.Familiarity.Xp.Clear();
        _player.UseFamiliarity = false;
    }

    private async Task Post()
    {
        await Away();
        _player.GoTo(DemoPlayer.SwordYard, 0f, 8);
        await Frames(3);
        var post = _scene.GetChildren().OfType<SwordRig>().Single();
        _foe = _scene.GetChildren().OfType<CombatDummy>().Single();
        _foe.Drill.On = false;
        Check("The yard has a swordsman and a post", _foe.Mode == DummyMode.Sword && _foe.Combatant.Armed, "");
        await Place(post.GlobalPosition + new Vector3(0f, 0.05f, 1.35f));
        await Press(Draw, 30);
        if (!Mine.Drawn) await Press(Draw, 30);
        var sides = new List<Vector2>();
        int blocked = 0, hurt = 0;
        Self.Struck += Count;
        void Count(HitInfo hit, HitResult result, float damage) { if (hit.Source == post.Combatant) { if (result == HitResult.Blocked) blocked++; else hurt++; } }
        for (int i = 0; i < 2400 && sides.Count < SwordDrill.AllSides.Length + 1; i++)
        {
            if (post.Drill.Coming is { } side)
            {
                if (sides.Count == 0 || sides[^1] != side) sides.Add(side);
                Lean(-side.X, side.Y);
            }
            await Frames(1);
        }
        Self.Struck -= Count;
        Check("The post attacks from every side", SwordDrill.AllSides.All(sides.Contains), string.Join(' ', sides));
        Check("All of them can be stopped", blocked >= SwordDrill.AllSides.Length - 1 && hurt <= 1, $"{blocked} stopped, {hurt} not");
        float apart = _player.GlobalPosition.DistanceTo(post.GlobalPosition);
        Check("It leaves whoever trains there within reach", apart is > 1.1f and < 1.8f, $"{apart} m");
        Free();
    }

    // --- helpers

    // A point on the blade, from the player's feet: right, up, back
    private Vector3 Local(float along) => _player.GlobalTransform.Orthonormalized().AffineInverse() * Mine.On(along);

    private static void Lean(float x, float y)
    {
        Input.ActionPress(Steer);
        foreach (var (action, by) in new[] { ("look_right", x), ("look_left", -x), ("look_up", y), ("look_down", -y) })
            if (by > 0f) Input.ActionPress(action, by); else Input.ActionRelease(action);
    }

    // Sword in hand, someone ahead who does nothing on their own
    private Task Face(float away) => Ready(DummyMode.Sword, away);

    private async Task Ready(DummyMode? mode = null, float away = 1.35f)
    {
        await Away();
        if (mode is { } m)
        {
            _foe = new CombatDummy { Mode = m, Position = Open + Vector3.Forward * away, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
            _scene.AddChild(_foe);
            if (_foe.Drill != null) _foe.Drill.On = false;
        }
        Self.Restore();
        await Place(Open);
        await Frames(5);
        if (!Classes.SwordOut) Classes.ToggleSword();
        await Frames(2);
        if (_foe != null && Classes.Target == null || !Classes.InCombat) await Tap("shared_lock");
        await Frames(25);
    }

    private async Task Away()
    {
        Free();
        Classes.StandDown();
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        _foe = null;
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a); }
    private async Task Press(string action, int then) { await Tap(action); await Frames(then); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }

    private async Task Place(Vector3 at)
    {
        Free();
        _player.Rotation = Vector3.Zero;
        _player.GlobalPosition = at;
        _player.Velocity = Vector3.Zero;
        Motor.CancelAll();
        await Frames(1);
    }
}
