using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Headless test of the class kits.
// Run: godot --headless --fixed-fps 60 --path . res://tests/class_test.tscn -- --part=1   (1 to 6, or none for all)
public partial class ClassSmokeTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z

    private DemoPlayer _player;
    private Node3D _scene;
    private int _failures;

    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;
    private Combatant Self => _player.Classes.Self;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false; // tested on its own
        _player.BodyParts = false; // so is this, and the damage here is to the point
        Motor.ClumsyMovement = false;
        _player.Enemies = false; // each test brings its own
        int part = 0;
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--part=")) part = arg[7..].ToInt();
        try
        {
            if (part is 0 or 1) { await Dodges(); await Hits(); }
            if (part is 0 or 2) { await Stances(); await OnScreen(); }
            if (part is 0 or 3) await FighterClass();
            if (part is 0 or 4) await RogueClass();
            if (part is 0 or 5) await GrapplerClass();
            if (part is 0 or 6) await WeightOfClasses();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Dodges()
    {
        int stumbles = 0;
        Action onStumble = () => stumbles++;
        Motor.Stumbled += onStumble;
        async Task<float> Dodge(Func<bool> start, Func<bool> going)
        {
            await Place(Open);
            Motor.Agility.Rating = 8; // neither Roll nor Dash is unlocked
            await Frames(5);
            Vector3 from = _player.GlobalPosition;
            if (!start()) return 0f;
            await Frames(1);
            await Until(() => !going(), 90);
            return from.DistanceTo(_player.GlobalPosition);
        }
        float rolled = await Dodge(() => Motor.TryDodgeRoll(Vector3.Left, 3.5f), () => Motor.IsRolling);
        Check("Dodge roll below the roll unlock", rolled is > 3f and < 4f, $"{rolled:0.0} m");
        float stepped = await Dodge(() => Motor.TryDodgeStep(Vector3.Left, 4f, 0.28f), () => Motor.IsDashing);
        Check("Dodge step below the dash unlock", stepped is > 3.5f and < 4.6f, $"{stepped:0.0} m");
        await Place(Open + Vector3.Up * 3f);
        Check("No dodge in the air", !Motor.TryDodgeRoll(Vector3.Left, 3.5f) && !Motor.TryDodgeStep(Vector3.Left, 4f, 0.28f), "refused");
        await Place(Open);
        await Frames(5);
        bool first = Motor.TryDodgeRoll(Vector3.Left, 3.5f);
        await Frames(5);
        Check("No dodge while rolling", first && !Motor.TryDodgeRoll(Vector3.Left, 3.5f), "refused");
        await Place(Open);
        await Frames(5);
        await Tap("slide");
        await Frames(5);
        bool crouched = Motor.IsCrouching;
        Check("Stands from a crouch", crouched && Motor.TryStand() && !Motor.IsCrouching, "TryStand");
        await Place(new Vector3(-28f, 0.05f, 6f)); // the slide bar's underside is 1.1 m up at z = 4
        await Frames(5);
        await Tap("slide");
        Mixed.Press("forward");
        await Until(() => _player.GlobalPosition.Z < 4f, 200);
        Mixed.Release("forward");
        await Frames(10);
        Check("Stays down under a bar", Motor.IsCrouching && !Motor.TryStand() && !Motor.TryDodgeRoll(Vector3.Left, 3.5f) && Motor.IsCrouching, $"at z {_player.GlobalPosition.Z:0.0}");
        Motor.Stumbled -= onStumble;
        Check("No stumble after a dodge", stumbles == 0, $"{stumbles}");
    }

    // --- hits and health

    private async Task Hits()
    {
        await Place(new Vector3(0f, 0.05f, 38f)); // out of the way
        var me = Fighter(Open, 0f, 0);
        var foe = Fighter(Open + Vector3.Forward * 1.2f, Mathf.Pi, 1);
        await Frames(5);
        HitResult result = HitResult.None;
        foe.Combatant.Struck += (_, r, _) => result = r;
        var plain = new Strike(1.45f, 1.6f, 20f, 0.1f, 0.1f);

        async Task<float> Deal(Strike strike, float distance = 1.2f, float yaw = Mathf.Pi, Action<Combatant> setUp = null, float up = 0f)
        {
            foreach (var f in new[] { me, foe }) { f.Combatant.Restore(); f.Velocity = Vector3.Zero; }
            result = HitResult.None;
            me.GlobalPosition = Open;
            foe.GlobalPosition = Open + Vector3.Forward * distance + Vector3.Up * up;
            foe.Rotation = new Vector3(0f, yaw, 0f);
            await Frames(1);
            setUp?.Invoke(foe.Combatant);
            float was = foe.Combatant.Health;
            me.Striker.Begin(strike);
            await Until(() => !me.Striker.IsBusy, 90);
            return was - foe.Combatant.Health;
        }

        float dealt = await Deal(plain);
        Check("Plain hit", dealt == 20f && result == HitResult.Hit, $"{dealt}");
        dealt = await Deal(plain, setUp: f => f.Guarding = true);
        Check("Guard from the front", dealt == 4f && result == HitResult.Blocked && foe.Combatant.Stamina is > 81f and < 86f, $"{dealt}, {foe.Combatant.Stamina:0.0} stamina");
        dealt = await Deal(plain, yaw: 0f, setUp: f => f.Guarding = true);
        Check("Guard doesn't cover the back", dealt == 20f, $"{dealt}");
        dealt = await Deal(plain with { Unblockable = true }, setUp: f => f.Guarding = true);
        Check("Unblockable goes through guard", dealt == 20f, $"{dealt}");
        await Deal(plain, setUp: f => { f.Guarding = true; f.Stamina = 10f; });
        Check("Guard break", foe.Combatant.Stunned > 0.5f && !foe.Combatant.Guarding, $"stunned {foe.Combatant.Stunned:0.00} s");
        dealt = await Deal(plain with { Damage = 9f, BackstabMult = 2f }, yaw: 0f);
        Check("Backstab doubles", dealt == 18f, $"{dealt}");
        dealt = await Deal(plain with { Damage = 9f, BackstabMult = 2f });
        Check("No backstab from the front", dealt == 9f, $"{dealt}");
        dealt = await Deal(plain, setUp: f => f.Invulnerable = 1f);
        Check("Dodging misses", dealt == 0f && result == HitResult.Evaded, $"{result}");
        dealt = await Deal(plain, 2.5f);
        Check("Out of reach", dealt == 0f && result == HitResult.None, "2.5 m");
        dealt = await Deal(plain, 1.2f, Mathf.Pi, null, 2f);
        Check("No hit a floor above", dealt == 0f, "2 m higher");
        var wall = new CsgBox3D { Size = new Vector3(4f, 3f, 0.1f), UseCollision = true };
        _scene.AddChild(wall);
        wall.GlobalPosition = Open + new Vector3(0f, 1.5f, -0.6f);
        await Frames(3);
        dealt = await Deal(plain);
        Check("No hit through a wall", dealt == 0f, "0.1 m thick");
        wall.QueueFree();
        await Frames(3);

        me.Combatant.Restore(); foe.Combatant.Restore();
        me.Striker.Begin(plain with { WindUp = 0.3f });
        await Frames(5);
        me.Combatant.Take(new HitInfo { Direction = Vector3.Back, Stun = 0.5f });
        await Frames(30);
        Check("Stun during wind-up cancels", foe.Combatant.Health == foe.Combatant.MaxHealth && !me.Striker.IsBusy, "interrupted");

        me.Combatant.Restore();
        me.Combatant.Stamina = 12f;
        Check("Spend stops at zero", me.Combatant.Spend(20f) && me.Combatant.Stamina == 0f && !me.Combatant.Tired && me.Combatant.Spend(20f) && me.Combatant.Tired, "from 12, and then worn out");

        foe.Combatant.Restore();
        foe.GlobalPosition = Open + Vector3.Forward * 1.2f;
        foe.Velocity = Vector3.Zero;
        await Frames(2);
        Vector3 at = foe.GlobalPosition;
        foe.Combatant.Take(new HitInfo { Direction = Vector3.Forward, Knockback = 8.25f });
        await Frames(60);
        Check("Knockback about 1 m", at.DistanceTo(foe.GlobalPosition) is > 0.8f and < 1.3f, $"{at.DistanceTo(foe.GlobalPosition):0.0} m");
        foe.Combatant.Take(new HitInfo { Direction = Vector3.Forward, Damage = 500f });
        bool died = !foe.Combatant.IsAlive;
        await Frames(200);
        Check("Dummy gets back up", died && foe.Combatant.IsAlive, "after 3 s");
        me.QueueFree(); foe.QueueFree();
        await Frames(2);
    }

    private CombatDummy Fighter(Vector3 at, float yaw, int team, DummyMode mode = DummyMode.Idle)
    {
        var dummy = new CombatDummy { Mode = mode, Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        dummy.Combatant.Team = team;
        _scene.AddChild(dummy);
        return dummy;
    }

    // --- stances and buttons

    private sealed class TestKit : ClassKit
    {
        public int Presses;
        public override ClassDefinition Definition { get; } = new("Test", 9, 1f, MoveSet.Climbing | MoveSet.Parkour, [], 130f);
        public override KitAction[] Actions { get; } = [new("test_hit", PadSlot.X)];
        public override string Label(PadSlot slot) => slot == PadSlot.X ? "Hit" : "";
        public override void Tick(float dt, Vector3 wishDir) { if (Host.CanAct && Pressed("test_hit")) { Presses++; Host.Striker.Begin(new Strike(1.45f, 1.6f, 5f, 0.1f, 0.3f)); } }
    }

    private async Task Stances()
    {
        Motor.Agility.Rating = 8;
        await Place(Open);
        var kit = new TestKit();
        Classes.Use(kit);
        await Frames(3);
        Check("Class sets agility and moves", Motor.Agility.Rating == 9 && Motor.Moves == (MoveSet.Climbing | MoveSet.Parkour) && Self.MaxHealth == 130f, "applied");
        Check("Traversal keeps the dash button", Motor.DashAction == "dash" && !Classes.InCombat, $"{Motor.DashAction}");
        // X on a pad is both
        Mixed.Press("dash");
        await Tap("test_hit");
        Mixed.Release("dash");
        await Frames(3);
        Check("Parkour's buttons stay its own in traversal", kit.Presses == 0 && !Classes.InCombat, $"{kit.Presses}");
        await Frames(60);
        await Tap("test_hit");
        await Frames(3);
        Check("A button parkour has no use for draws and acts", kit.Presses == 1 && Classes.InCombat, $"{kit.Presses}");
        Classes.StandDown();
        kit.Presses = 0;
        await Frames(30);

        var foe = Fighter(Open + new Vector3(3f, 0f, -3f), Mathf.Pi, 1);
        var second = Fighter(Open + new Vector3(-4f, 0f, -4f), Mathf.Pi, 1);
        await Frames(3);
        await Tap("shared_lock");
        await Frames(2);
        Check("Lock-on draws and targets", Classes.InCombat && Classes.Target == foe.Combatant, "nearest");
        Check("Combat takes the parkour buttons", Motor.DashAction == ClassController.Unused && Motor.FlipAction == ClassController.Unused && Motor.SlideAction == ClassController.Unused && Motor.JumpAction == ClassController.Unused, "X, RB, A and Y: nobody jumps in a fight");
        await Frames(40);
        float angle = Self.Facing.AngleTo((foe.GlobalPosition - _player.GlobalPosition) with { Y = 0f });
        Check("Lock-on faces the target", angle < 0.1f, $"{angle:0.00} rad");
        int whole = 0;
        await Tap("test_hit");
        for (; Classes.Striker.IsBusy || whole < 5; whole++) await Frames(1);
        await Frames(10);
        kit.Presses = 0;
        await Tap("test_hit");
        await Frames(whole - 6);
        await Tap("test_hit"); // 0.1 s before the first one is over
        await Frames(25);
        Check("An early press is remembered", kit.Presses == 2, $"{kit.Presses}");
        Mixed.Press("look_left");
        await Frames(4);
        Mixed.Release("look_left");
        await Frames(2);
        Check("Right stick flick changes target", Classes.Target == second.Combatant, "the one to the left");
        second.Combatant.Take(new HitInfo { Direction = Vector3.Forward, Damage = 500f });
        await Frames(2);
        Check("Lock moves on when the target dies", Classes.Target == foe.Combatant, "next one");
        foe.QueueFree();
        await Frames(3);
        Check("Lock survives a removed target", Classes.Target == null && Classes.InCombat, "none left");
        await Frames(250);
        Check("Weapons stay out with nobody left", Classes.InCombat, "after 4 s");
        Classes.StandDownTime = 1f;
        await Frames(70);
        Check("StandDownTime puts them away", !Classes.InCombat && Motor.DashAction == "dash", "back to traversal");
        Classes.StandDownTime = 0f;
        second.QueueFree();

        Self.Take(new HitInfo { Direction = Vector3.Back, Damage = 5f, Knockback = 0f });
        await Frames(2);
        Check("Being hit draws weapons", Classes.InCombat && Classes.Target == null, "drawn, no lock");
        await Tap("shared_lock");
        await Frames(2);
        Check("R3 puts weapons away", !Classes.InCombat, "traversal");

        // Bumping into someone
        await Place(Open);
        foe = Fighter(Open + Vector3.Forward * 2f, Mathf.Pi, 1);
        await Frames(5);
        bool climbed = false;
        Mixed.Press("forward");
        for (int i = 0; i < 60; i++) { if (i == 20) Mixed.Press("jump"); if (i == 21) Mixed.Release("jump"); await Frames(1); climbed |= Motor.IsVaulting || Motor.IsMantling || Motor.IsSteppingUp || Motor.IsOnLedge; }
        Mixed.Release("forward");
        Check("Can't vault or climb a person", !climbed && _player.GlobalPosition.Z > foe.GlobalPosition.Z, "bumps into them");
        foe.QueueFree();

        // Hit while hanging
        await Place(new Vector3(-3f, 0.05f, -22.6f));
        await Frames(20);
        Mixed.Press("forward");
        await Tap("jump");
        bool hung = await Until(() => Motor.IsHanging, 90);
        Mixed.Release("forward");
        await Frames(15);
        Self.Take(new HitInfo { Direction = Vector3.Back, Damage = 5f, Knockback = 0f });
        await Frames(3);
        bool kept = Classes.InCombat && Motor.IsHanging && Motor.SlideAction == "slide";
        await Tap("slide");
        Check("Hit on a ledge keeps B as drop", hung && kept && await Until(() => _player.IsOnFloor(), 90), "drops");

        await Place(Open);
        await Frames(10);
        Vector3 at = _player.GlobalPosition;
        Self.Take(new HitInfo { Direction = Vector3.Back, Knockback = 0f, Stun = 1f });
        await Frames(1);
        Mixed.Press("forward");
        await Tap("jump");
        bool grounded = true;
        for (int i = 0; i < 30; i++) { await Frames(1); grounded &= _player.IsOnFloor(); }
        Check("Stun stops movement and jumping", at.DistanceTo(_player.GlobalPosition) < 0.1f && grounded, $"{at.DistanceTo(_player.GlobalPosition):0.00} m");
        await Frames(60);
        Mixed.Release("forward");
        Check("Moves again after a stun", at.DistanceTo(_player.GlobalPosition) > 1f && Self.Stunned <= 0f, "walks off");

        await Place(Open);
        await Frames(10);
        at = _player.GlobalPosition;
        Self.Take(new HitInfo { Direction = Vector3.Back, Knockback = 8.25f });
        await Frames(60);
        Check("The player is knocked back 1 m", at.DistanceTo(_player.GlobalPosition) is > 0.7f and < 1.3f, $"{at.DistanceTo(_player.GlobalPosition):0.0} m");
        Self.Take(new HitInfo { Direction = Vector3.Back, Damage = 500f });
        await Frames(3);
        bool limp = Motor.IsRagdolling && !Self.IsAlive;
        await Frames(150);
        Check("Death starts over", limp && !Motor.IsRagdolling && Self.IsAlive && Self.Health == 130f && !Classes.InCombat, "goes limp, then respawned");

        Classes.Use(null);
        await Frames(2);
        Check("No class restores everything", Motor.Agility.Rating == 8 && Motor.Moves == MoveSet.All && Motor.DashAction == "dash" && _player.Weapons.AttackAction == "attack", "restored");
        await Tap("shared_lock");
        await Frames(2);
        Check("No combat without a class", !Classes.InCombat, "plain parkour");
    }

    // --- classes

    private async Task Press(string action, int then) { await Tap(action); await Beats(then); }
    // As many written frames as that: while a blow is under way they go by as slowly as it does
    private async Task Beats(int n) { for (float gone = 0f; gone < n; gone += Classes.Striker.InTempo(1f)) await Frames(1); }

    // A fresh foe ahead of a fresh player, locked on
    private async Task<CombatDummy> Face(Vector3 offset, float yaw = Mathf.Pi, DummyMode mode = DummyMode.Idle)
    {
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        Classes.StandDown();
        await Place(Open);
        Self.Restore();
        _foe = Fighter(Open + offset, yaw, 1, mode);
        await Frames(10);
        await Press("shared_lock", 25);
        return _foe;
    }

    private CombatDummy _foe;

    private float Dealt => _foe.Combatant.MaxHealth - _foe.Combatant.Health;

    private async Task FighterClass()
    {
        Classes.Use(new FighterKit());
        Vector3 near = Vector3.Forward * 1.1f;
        var foe = await Face(near);
        await Press("fighter_light", 12);
        await Press("fighter_light", 12);
        await Press("fighter_light", 25);
        Check("Three-hit chain", Dealt == 28f, $"{Dealt}");

        await Face(near);
        await Press("fighter_light", 60);
        await Press("fighter_light", 30);
        Check("Chain resets after a pause", Dealt == 16f, $"{Dealt}");

        await Face(near);
        await Press("fighter_heavy", 45);
        Check("Heavy", Dealt == 20f, $"{Dealt}");

        await Face(near, mode: DummyMode.Guard);
        await Press("fighter_grab", 40);
        Check("Shove-throw goes through guard", Dealt == 10f && _foe.GlobalPosition.DistanceTo(Open) > 2.3f, $"{Dealt}, {_foe.GlobalPosition.DistanceTo(Open):0.0} m away");

        await Face(near);
        var behind = Fighter(Open + Vector3.Back * 1.3f, 0f, 1);
        await Frames(3);
        Mixed.Press("fighter_palette1");
        await Frames(2);
        string x = Classes.Kit.Label(PadSlot.X);
        await Press("fighter_light", 35);
        float back = 100f - behind.Combatant.Health;
        Check("RT turns X into a spin", back == 14f && Dealt == 14f && x == "Spin", $"{Dealt} ahead, {back} behind");
        await Press("fighter_light", 35);
        Check("Spin has a cooldown", 100f - behind.Combatant.Health == 14f, "refused");
        behind.QueueFree();

        await Face(Vector3.Forward * 5f);
        Mixed.Press("fighter_palette1");
        await Frames(2);
        await Press("fighter_heavy", 40);
        Check("Leap closes 4 m", Dealt == 20f, $"{Dealt} from 5 m");

        Classes.Use(new FighterKit()); // no cooldowns
        await Face(Vector3.Forward * 3f);
        _player.GlobalPosition = Open + Vector3.Up * 2.5f;
        Mixed.Press("fighter_palette1");
        await Frames(3);
        await Press("fighter_heavy", 3);
        Check("No leap from mid-air", !_player.IsOnFloor() && !Classes.Striker.IsBusy && Self.Stamina == 100f, $"{Self.Stamina:0} stamina");
        Mixed.Release("fighter_palette1");

        await Face(near, mode: DummyMode.Guard);
        Mixed.Press("fighter_palette1");
        await Frames(2);
        await Press("fighter_grab", 12);
        Check("Bash breaks a guard", Dealt == 8f && _foe.Combatant.Stunned > 0.5f, $"{Dealt}, stunned");
        Mixed.Release("fighter_palette1");

        await Face(near, mode: DummyMode.Attack);
        Mixed.Press("fighter_palette2");
        await Until(() => Self.Health < 130f, 200);
        Check("Guard takes a fifth", 130f - Self.Health == 2f, $"lost {130f - Self.Health}");
        Mixed.Release("fighter_palette2");

        await Face(near, mode: DummyMode.Attack);
        await Until(() => _foe.Striker.IsBusy, 200);
        await Until(() => _foe.Combatant.BlowIn < 0.12f, 60);
        Vector3 from = _player.GlobalPosition;
        Mixed.Press("backward");
        await Press("fighter_dodge", 2);
        Mixed.Release("backward");
        float left = Self.Stamina;
        await Frames(48);
        Check("Dodge rolls out of an attack", Self.Health == 130f && from.DistanceTo(_player.GlobalPosition) > 1.6f, $"lost {130f - Self.Health}, {from.DistanceTo(_player.GlobalPosition):0.0} m");
        Check("Dodging costs stamina", left is > 80f and < 85f, $"{left:0}");

        // A dodge in the wind-up gives the blow up: it never lands
        await Face(near);
        await Tap("fighter_heavy");
        await Frames(2);
        bool winding = Classes.Striker.IsBusy && !Classes.Striker.HasLanded;
        Vector3 stood = _player.GlobalPosition;
        Mixed.Press("backward");
        await Press("fighter_dodge", 40);
        Mixed.Release("backward");
        Check("Dodge cancels a wind-up", winding && Dealt == 0f && _player.GlobalPosition.DistanceTo(stood) > 1f, $"winding {winding}, dealt {Dealt}");

        await Face(near);
        await Press("fighter_shout", 10);
        bool buffed = Self.Buffed > 2f && _foe.GlobalPosition.DistanceTo(Open) > 1.3f;
        await Frames(50);
        _foe.GlobalPosition = Open + near;
        await Frames(2);
        await Press("fighter_heavy", 40);
        Check("War cry pushes back and raises damage", buffed && Dealt == 25f, $"{Dealt}");

        // The course's 0.8 m vault box, coming from the west
        await Face(near);
        await Place(new Vector3(-23f, 0.05f, 26f), -Mathf.Pi / 2f);
        await Frames(10);
        Self.Take(new HitInfo { Direction = Vector3.Left, Damage = 1f, Knockback = 0f });
        Mixed.Press("forward");
        Motor.AutoVault = true;     // as in the game: no jump button in a fight, and none needed
        bool vaulted = await Until(() => Motor.IsVaulting, 140);
        Motor.AutoVault = false;
        Mixed.Release("forward");
        Check("Still vaults in combat, by itself", vaulted && Classes.InCombat, "0.8 m box");
        _foe.QueueFree();
        Classes.Use(null);
        await Frames(2);
    }

    private async Task RogueClass()
    {
        var weapons = _player.Weapons;
        var kit = new RogueKit();
        Classes.Use(kit);
        Check("Carries five knives", weapons.Knives == 5, $"{weapons.Knives}");
        Vector3 near = Vector3.Forward * 1.1f;
        await Face(near);
        foreach (var hand in new[] { "rogue_offhand", "rogue_mainhand", "rogue_offhand", "rogue_mainhand" }) await Press(hand, 13);
        Check("Alternating builds flow", kit.Flow == 3 && Dealt == 36f, $"{Dealt}, flow {kit.Flow}");
        await Press("rogue_mainhand", 13);
        Check("Same hand breaks flow", kit.Flow == 0, $"{kit.Flow}");

        await Face(near, 0f);
        await Press("rogue_offhand", 13);
        Check("Backstab from behind", Dealt == 14f, $"{Dealt}");
        await Face(near, 0f);
        string b = kit.Label(PadSlot.B);
        await Press("rogue_takedown", 30);
        Check("Takedown from behind", Dealt == 30f && b == "Takedown", $"{Dealt}");
        await Face(near, 0f);
        await Press("rogue_stealth", 5);
        bool hidden = kit.Stealthed && Motor.IsCrouching && Self.Hidden;
        await Press("rogue_takedown", 30);
        Check("Stealth takedown", hidden && Dealt == 39f && !kit.Stealthed && !Motor.IsCrouching, $"{Dealt}");
        await Face(near);
        b = kit.Label(PadSlot.B);
        await Press("rogue_takedown", 30);
        Check("From the front B only shoves", Dealt == 3f && b == "Shove", $"{Dealt}");

        await Face(near);
        await Press("rogue_stealth", 5);
        Self.Take(new HitInfo { Source = _foe.Combatant, Direction = Vector3.Back, Damage = 3f, Knockback = 0f });
        await Frames(3);
        Check("Being hurt ends stealth", !kit.Stealthed && !Motor.IsCrouching, "stands up");
        await Face(Vector3.Forward * 4f, mode: DummyMode.Attack);
        await Press("rogue_stealth", 200);
        bool ignored = !_foe.Striker.IsBusy && kit.Stealthed;
        await Press("rogue_stealth", 5);
        Check("Stealth hides from an attacker", ignored && !Motor.IsCrouching, "L3 again stands");

        await Face(near);
        Mixed.Press("forward");
        Mixed.Press("right");
        await Frames(1);
        await Press("rogue_dash", 25);
        Mixed.Release("forward");
        Mixed.Release("right");
        Check("Sidestep passes the target", _player.GlobalPosition.Z < _foe.GlobalPosition.Z, $"{_foe.GlobalPosition.Z - _player.GlobalPosition.Z:0.0} m past");

        await Face(Vector3.Forward * 6f);
        Mixed.Press("rogue_aim");
        await Frames(15);
        string rt = kit.Label(PadSlot.RT);
        await Press("rogue_fire", 60);
        Check("Thrown knife hits the locked target", Dealt == 9f && weapons.Knives == 4 && rt == "Throw knife", $"{Dealt}, {weapons.Knives} left");
        await Tap("rogue_fire");
        await Frames(2);
        Mixed.Release("rogue_aim"); // let go before the knife has left the hand
        await Frames(60);
        Check("A quick throw still leaves the hand", Dealt == 18f, $"{Dealt}");
        Check("Letting go of LT puts the knife away", weapons.Current == Weapon.None && weapons.AttackAction == ClassController.Unused, "away");
        await Face(Vector3.Forward * 6f, 0f);
        Mixed.Press("rogue_aim");
        await Frames(15);
        await Press("rogue_fire", 60);
        Mixed.Release("rogue_aim");
        Check("Thrown knife in the back", Dealt == 14f, $"{Dealt}");
        await Face(Vector3.Forward * 6f);
        await Press("rogue_fire", 60);
        Check("RT throws from the hip", Dealt == 9f && weapons.Current == Weapon.None, $"{Dealt}, {weapons.Current}");
        _foe.QueueFree();

        // Knives in a wall, then climbed
        Classes.StandDown();
        await Place(new Vector3(30f, 0.05f, 36f), -Mathf.Pi / 2f);
        weapons.Restock();
        await Press("shared_lock", 5);
        int stuck = 0;
        Action onStuck = () => stuck++;
        weapons.KnifeStuck += onStuck;
        Mixed.Press("rogue_aim");
        await Frames(15);
        for (int i = 0; i < 40; i++)
        {
            await Frames(1);
            Vector3 to = new Vector3(33.75f, 2.7f, 36f) - _player.Camera.Camera.GlobalPosition;
            _player.Rotation = new Vector3(0f, Mathf.Atan2(-to.X, -to.Z), 0f);
            _player.Camera.ResetPitch();
            _player.Camera.AddPitch(Mathf.Asin(to.Normalized().Y));
        }
        await Press("rogue_fire", 45);
        Mixed.Release("rogue_aim");
        weapons.KnifeStuck -= onStuck;
        await Frames(20);
        Classes.StandDown();
        _player.Rotation = new Vector3(0f, -Mathf.Pi / 2f, 0f);
        Mixed.Press("forward");
        await Until(() => _player.GlobalPosition.X > 32.9f, 200);
        await Tap("jump");
        bool hanging = await Until(() => Motor.IsHanging && Motor.HeldHandhold != null, 90);
        Mixed.Release("forward");
        Check("Wall knife can be climbed", stuck == 1 && hanging, "hangs from it");

        int runs = 0;
        Action onRun = () => runs++;
        Motor.WallRunStarted += onRun;
        await Place(new Vector3(31.3f, 1.5f, 17f));
        _player.Velocity = new Vector3(0f, 2f, -7f);
        Mixed.Press("forward");
        await Until(() => runs > 0, 90);
        Mixed.Release("forward");
        Motor.WallRunStarted -= onRun;
        Check("Rogue wall-runs", runs == 1, $"{runs}");

        await Face(near);
        await Press("rogue_stealth", 5);
        Classes.Use(null);
        await Frames(3);
        Check("Changing class ends stealth", !Motor.IsCrouching && !Self.Hidden && weapons.AttackAction == "attack" && weapons.Knives == 3 && weapons.ThrowDamage == 60f, "all put back");
        _foe.QueueFree();
        await Frames(2);
    }

    private async Task GrapplerClass()
    {
        var kit = new GrapplerKit();
        _player.Camera.ResetPitch(); // looking level grabs the torso
        Classes.Use(kit);
        Vector3 near = Vector3.Forward * 1.1f;
        Landing? landing = null;
        float landedAt = 0f;
        kit.Hold.Landed += how => { landing = how; landedAt = _foe.GlobalPosition.Y; };
        async Task Grab(DummyMode mode = DummyMode.Idle) { landing = null; await Face(near, mode: mode); await Press("grap_grab", 25); _foe.Combatant.Health = 100f; }
        bool Free() => kit.Hold.Victim == null && Motor.Moves == MoveSet.Climbing && Motor.Allows(Maneuver.Vault) && !kit.BlocksJump;

        await Face(near);
        await Press("grap_palm", 25);
        Check("Palm strike", Dealt == 7f, $"{Dealt}");
        await Face(Vector3.Forward * 2.6f);
        await Press("grap_charge", 40);
        Check("Shoulder charge closes 1.6 m", Dealt == 10f, $"{Dealt}");

        await Face(Vector3.Forward * 3f);
        _player.GlobalPosition = Open + Vector3.Up * 2.5f;
        await Frames(3);
        await Press("grap_charge", 3);
        Check("No charge from mid-air", !_player.IsOnFloor() && !Classes.Striker.IsBusy && Self.Stamina == 100f, $"{Self.Stamina:0} stamina");
        _foe.GlobalPosition = new Vector3(100f, -19f, 100f);
        await Frames(60);
        Check("A dummy off the map comes back", _foe.GlobalPosition.DistanceTo(Open + Vector3.Forward * 3f) < 0.5f, $"at {_foe.GlobalPosition}");

        string x = kit.Label(PadSlot.X);
        await Grab(DummyMode.Guard);
        Check("Grab goes through guard", kit.Hold.Victim == _foe.Combatant, "held");
        Check("Buttons change while holding", x == "Palm strike" && kit.Label(PadSlot.X) == "Throw" && kit.Label(PadSlot.B) == "Drop" && kit.Label(PadSlot.RB) == "Suplex" && kit.Label(PadSlot.RT) == "Lift overhead", "X throws, B drops, RB suplexes");
        float yaw = _player.Rotation.Y;
        Mixed.Press("look_right", 0.8f);
        await Frames(20);
        Mixed.Release("look_right");
        Check("Camera is free while holding", Mathf.Abs(_player.Rotation.Y - yaw) > 0.5f, $"{Mathf.Abs(_player.Rotation.Y - yaw):0.0} rad");

        await Grab();
        Mixed.Press("forward");
        await Frames(40);
        float speed = new Vector2(_player.Velocity.X, _player.Velocity.Z).Length(), apart = _player.GlobalPosition.DistanceTo(_foe.GlobalPosition);
        await Tap("jump");
        await Frames(5);
        Check("Carries at 55%", speed is > 2.4f and < 3.1f && apart is > 0.4f and < 0.8f, $"{speed:0.0} m/s, {apart:0.0} m apart");
        Check("No jump while carrying", _player.IsOnFloor() && kit.Hold.Victim != null, "stays down");
        Mixed.Release("forward");
        await Press("grap_drop", 10);
        Check("B drops them and doesn't grab again", Free() && !Classes.Striker.IsBusy && Dealt == 0f, "let go");

        // Wall 3 m ahead
        var wall = new CsgBox3D { Size = new Vector3(6f, 3f, 0.5f), UseCollision = true };
        _scene.AddChild(wall);
        wall.GlobalPosition = Open + new Vector3(0f, 1.5f, -3.75f);
        await Frames(3);
        await Grab();
        await Press("grap_throw", 40);
        Check("Wall splat", landing == Landing.Splat && Dealt == 14f && Free(), $"{landing}, {Dealt}");
        await Grab();
        Mixed.Press("forward");
        await Frames(120);
        Mixed.Release("forward");
        float gap = _foe.GlobalPosition.Z - (Open.Z - 3.5f);
        Check("Carried into a wall", kit.Hold.Victim != null && gap > 0.3f, $"{gap:0.00} m clear");
        wall.QueueFree();

        await Grab();
        var other = Fighter(Open + Vector3.Forward * 4f, Mathf.Pi, 1);
        await Frames(3);
        await Press("grap_throw", 40);
        Check("Crash hits both", landing == Landing.Crash && Dealt == 8f && other.Combatant.Health == 92f, $"{Dealt}, {100f - other.Combatant.Health}");
        other.QueueFree();

        await Grab();
        await Press("grap_throw", 60);
        Check("Thud in the open", landing == Landing.Thud && Dealt == 10f && _foe.GlobalPosition.DistanceTo(Open) > 5f, $"{Dealt}, {_foe.GlobalPosition.DistanceTo(Open):0.0} m");
        await Grab();
        Mixed.Press("right");
        await Frames(2);
        await Press("grap_throw", 60);
        Mixed.Release("right");
        Check("Throws toward the stick", _foe.GlobalPosition.X > Open.X + 4f, $"{_foe.GlobalPosition.X - Open.X:0.0} m right");

        var tower = new CsgBox3D { Size = new Vector3(4f, 4f, 4f), UseCollision = true };
        _scene.AddChild(tower);
        tower.GlobalPosition = Open + new Vector3(0f, 1.95f, 0f);
        await Frames(3);
        landing = null;
        _foe.QueueFree();
        Classes.StandDown();
        await Place(Open + Vector3.Up * 4f);
        Self.Restore();
        _foe = Fighter(Open + new Vector3(0f, 4f, -1.1f), Mathf.Pi, 1);
        await Frames(10);
        await Press("shared_lock", 25);
        await Press("grap_grab", 25);
        _foe.Combatant.Health = 100f;
        await Press("grap_throw", 120);
        Check("Thrown off a ledge lands before the thud", landing == Landing.Thud && landedAt < 0.2f && Dealt is > 20f and < 30f, $"at {landedAt:0.0} m, {Dealt:0} damage with the fall");
        tower.QueueFree();

        await Grab();
        await Press("grap_slam", 40);
        Check("Slam", Dealt == 16f && Free(), $"{Dealt}");
        await Face(near);
        await Press("grap_command_grab", 60);
        Check("Command grab slams", Dealt == 26f && Free(), $"{Dealt}");

        await Grab();
        Mixed.Press("grap_guard_pin");
        Mixed.Press("forward");
        await Frames(10);
        Vector3 at = _player.GlobalPosition;
        await Frames(60);
        bool still = at.DistanceTo(_player.GlobalPosition) < 0.1f && _foe.Combatant.Marked > 0f && kit.Hold.Victim != null;
        bool tired = await Until(() => kit.Hold.Victim == null, 260);
        Check("Pin holds still, then runs out of stamina", still && tired && Self.Stamina < 5f && Free(), $"{Self.Stamina:0} stamina");
        Mixed.Release("grap_guard_pin");
        Mixed.Release("forward");
        await Frames(30);
        Check("Stamina grows back after a pin", Self.Stamina > 10f, $"{Self.Stamina:0}");

        await Face(near);
        await Tap("grap_grab");
        await Until(() => kit.Hold.Victim != null, 30);
        int held = 0;
        while (kit.Hold.Victim != null && held < 400) { await Frames(1); held++; }
        Check("They escape in about 4 s", held / 60f is > 3.7f and < 4.4f && Self.Stunned > 0f && _foe.Combatant.Invulnerable > 0f, $"{held / 60f:0.0} s");

        await Grab();
        Self.Take(new HitInfo { Direction = Vector3.Back, Damage = 11f, Knockback = 0f });
        await Frames(2);
        bool kept = kit.Hold.Victim != null;
        Self.Take(new HitInfo { Direction = Vector3.Back, Damage = 12f, Knockback = 0f });
        await Frames(2);
        Check("Only a big hit breaks the grip", kept && Free(), "11 holds, 12 doesn't");
        await Grab();
        _foe.Combatant.Take(new HitInfo { Direction = Vector3.Back, Damage = 500f });
        await Frames(3);
        Check("Victim dies in hand", Free(), "free again");
        await Grab();
        _foe.QueueFree();
        await Frames(3);
        Check("Victim removed in hand", Free(), "free again");
        await Grab();
        await Tap("grap_throw");
        await Frames(5);
        _foe.QueueFree();
        await Frames(30);
        Check("Victim removed in the air", Free() && landing == null, "nothing left over");

        await Grab();
        Classes.Use(new RogueKit());
        await Frames(3);
        Check("Changing class mid-hold frees the victim", _foe.Combatant.HeldBy == null && !_foe.Combatant.Carried && Motor.Moves == MoveSet.All, "Grappler to Rogue");
        Classes.Use(new GrapplerKit());
        await Face(near);
        await Press("grap_grab", 25);
        await Press("grap_throw", 5);
        Classes.Use(null);
        await Frames(60);
        Check("Changing class mid-throw lets them fall", !_foe.Combatant.Carried && _foe.IsOnFloor() && Motor.Moves == MoveSet.All, "on the floor");
        _foe.QueueFree();
        await Frames(2);
    }

    private async Task WeightOfClasses()
    {
        Motor.Agility.Rating = 9;
        string[] order = { "Rogue", "Plain", "Fighter", "Grappler" };     // lightest first
        async Task<float[]> Each(Func<Task<float>> measure)
        {
            var found = new float[order.Length];
            for (int i = 0; i < order.Length; i++)
            {
                Classes.Use(order[i] switch { "Rogue" => new RogueKit(), "Fighter" => new FighterKit(), "Grappler" => new GrapplerKit(), _ => new TestKit() });
                await Place(Open);
                await Frames(5);
                found[i] = await measure();
            }
            return found;
        }
        static bool Rising(float[] v, float gap) { for (int i = 1; i < v.Length; i++) if (v[i] < v[i - 1] + gap) return false; return true; }
        static string Show(float[] v) => string.Join(", ", Array.ConvertAll(v, x => x.ToString("0.00")));
        float Pace() => new Vector2(_player.Velocity.X, _player.Velocity.Z).Length();

        var start = await Each(async () =>
        {
            Mixed.Press("forward");
            await Frames(90);
            float top = Pace();
            await Place(Open);
            Mixed.Press("forward");
            int frames = 0;
            while (Pace() < top * 0.9f && frames++ < 90) await Frames(1);
            Mixed.Release("forward");
            return frames / 60f;
        });
        Check("Heavier takes longer to get going", Rising(start, 0.03f) && start[3] < 0.8f, $"{Show(start)} s");
        var stop = await Each(async () =>
        {
            Mixed.Press("forward");
            await Frames(60);
            Mixed.Release("forward");
            Vector3 at = _player.GlobalPosition;
            await Frames(90);
            return at.DistanceTo(_player.GlobalPosition) / Motor.ScaleGroundSpeed(1f);
        });
        Check("Heavier slides further before stopping", Rising(stop, 0.05f) && stop[3] < 1.65f, $"{Show(stop)} m");

        var pushed = await Each(async () =>
        {
            Vector3 at = _player.GlobalPosition;
            Self.Take(new HitInfo { Direction = Vector3.Back, Knockback = 8.25f });
            await Frames(60);
            return -at.DistanceTo(_player.GlobalPosition);
        });
        Check("Heavier is knocked back less", Rising(pushed, 0.1f), $"{Show(pushed)} m");
        var pushes = await Each(async () =>
        {
            var foe = Fighter(Open + Vector3.Forward * 1.1f, Mathf.Pi, 1);
            await Frames(3);
            Vector3 at = foe.GlobalPosition;
            Classes.Striker.Begin(new Strike(1.45f, 1.6f, 5f, 0.05f, 0.1f) { Knockback = 8.25f });
            await Frames(60);
            float far = at.DistanceTo(foe.GlobalPosition);
            foe.QueueFree();
            await Frames(2);
            return far;
        });
        Check("Heavier knocks others further", Rising(pushes, 0.1f), $"{Show(pushes)} m");

        async Task<float> StunFrom(float damage, float stun)
        {
            Self.Restore();
            Self.Take(new HitInfo { Direction = Vector3.Back, Damage = damage, Stun = stun, Knockback = 0f });
            float was = Self.Stunned;
            await Frames(1);
            return was;
        }
        var flinch = await Each(() => StunFrom(5f, 0f));
        Check("Only the Rogue flinches at any hit", flinch[0] is > 0.1f and < 0.35f && flinch[1] == 0f && flinch[2] == 0f && flinch[3] == 0f, $"{Show(flinch)} s");
        var small = await Each(() => StunFrom(5f, 0.25f));
        Check("Heavy ones shrug off a small stun", small[0] > 0.3f && small[1] == 0.25f && small[2] == 0f && small[3] == 0f, $"{Show(small)} s");
        var big = await Each(() => StunFrom(5f, 0.9f));
        Check("A big stun still works on everyone", big[0] > big[1] && big[1] > big[2] && big[2] > big[3] && big[3] > 0.5f, $"{Show(big)} s");
        var touch = await Each(() => StunFrom(0f, 0f));
        Check("Nobody flinches at no damage", touch[0] == 0f, $"{Show(touch)} s");

        async Task<float> Fall(float height)
        {
            var foe = Fighter(Open + Vector3.Forward * 3f, Mathf.Pi, 1);
            await Frames(3);
            await Tap("shared_lock");
            _player.GlobalPosition = Open + Vector3.Up * height;
            await Frames(3);
            await Until(() => _player.IsOnFloor(), 120);
            await Frames(2);
            float pause = 0f;
            while (!Classes.CanAct && !Motor.IsRolling && pause < 60f) { await Frames(1); pause++; }
            foe.QueueFree();
            await Frames(2);
            return pause / 60f;
        }
        Classes.Use(new GrapplerKit()); await Place(Open);
        float grappler = await Fall(4f);
        await Place(Open);
        float hop = await Fall(1.2f);
        Classes.Use(new RogueKit()); await Place(Open);
        Motor.Moves = MoveSet.Climbing; // no landing roll
        float rogue = await Fall(4f);
        Check("A heavy landing roots the Grappler", grappler is > 0.15f and < 0.55f && rogue == 0f, $"{grappler:0.00} s, Rogue {rogue:0.00} s");
        Classes.Use(new FighterKit()); await Place(Open);
        _player.GlobalPosition = Open + Vector3.Up * 4f;
        Mixed.Press("forward");
        bool rolled = await Until(() => Motor.IsRolling, 120);
        await Place(Open);
        _player.GlobalPosition = Open + Vector3.Up * 4f;
        bool still = await Until(() => Motor.IsRolling, 120);
        Check("The Fighter rolls out of a drop", rolled, $"moving {rolled}, standing still {still}");
        Check("A jump's landing doesn't", hop == 0f, $"{hop:0.00} s");
        Classes.Use(null);
        Check("No class, no weight", Self.Weight == 1f && Mathf.IsEqualApprox(Motor.SkidBaseDuration, 0.22f) && Mathf.IsEqualApprox(Motor.StartBaseDuration, 0.22f), $"{Self.Weight}");
    }

    private async Task OnScreen()
    {
        var menu = _scene.GetNode<PauseMenu>("PauseMenu");
        var names = new List<string>();
        await Place(Open);
        for (int i = 1; i < menu.ClassPicker.ItemCount; i++)
        {
            menu.Open();
            menu.ClassPicker.Select(i);
            menu.ClassPicker.EmitSignal(OptionButton.SignalName.ItemSelected, i);
            names.Add($"{Classes.Kit?.Definition.Name} {Motor.Agility.Rating}");
            menu.Close();
        }
        Check("Menu picks each class", string.Join(", ", names) == "Brawler 9, Fighter 9, Shieldbearer 8, Boxer 10, Karate 11, Generalist 9, Taekwondo 13, Staff Fighter 12, Rogue 12, Ranger 11, Gunslinger 11, Monk 13, Stick Fighter 12, Sorcerer 12, Wizard 6, Trapper 10, Tinkerer 10, Grappler 8, Jiu-Jitsu Fighter 10, Duelist 11, Luchador 13, Capoeirista 15, Bard 9, Cartomancer 10, Gymnast 17", string.Join(", ", names));
        await Frames(2);
        Mixed.Use(_player, "Fighter");
        await Frames(3);
        _scene.GetNode<TestStations>("Stations").Go(0);
        await Frames(3);
        Check("Stations keep the class's agility", Motor.Agility.Rating == 9, $"{Motor.Agility.Rating}");

        var pad = _player.Pad;
        await Frames(3);
        string calm = pad.TextFor(PadSlot.X) + ", " + pad.TextFor(PadSlot.RB);
        await Face(Vector3.Forward * 1.1f);
        string fight = pad.TextFor(PadSlot.X) + ", " + pad.TextFor(PadSlot.RB);
        Mixed.Press("fighter_palette1");
        await Frames(2);
        string skills = pad.TextFor(PadSlot.X) + ", " + pad.TextFor(PadSlot.Y) + ", " + pad.TextFor(PadSlot.B);
        Mixed.Release("fighter_palette1");
        Check("Pad shows L3 still sprints", pad.TextFor(PadSlot.L3).StartsWith("Sprint"), pad.TextFor(PadSlot.L3));
        Check("Pad shows what each button does now", Mixed.On || calm == "Dash, lunge (hold), Backflip" && fight == "Light attack, Dodge roll" && skills == "Spin, Leap, Bash", $"{calm} / {fight} / {skills}");

        // How far the right wrist gets ahead of its shoulder
        var skeleton = _player.Weapons.Skeleton;
        int Bone(string ending) { for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(ending)) return i; return -1; }
        int shoulder = Bone("RightArm"), wrist = Bone("RightHand");
        float reach = 0f;
        void Measure() => reach = Mathf.Max(reach, (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(wrist).Origin - skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(shoulder).Origin).Dot(Self.Facing));
        skeleton.SkeletonUpdated += Measure;
        await Frames(10);
        float idle = reach;
        await Press("fighter_heavy", 40);
        skeleton.SkeletonUpdated -= Measure;
        Check("A strike moves the hand", reach > 0.35f && idle < 0.3f, $"{idle:0.00} to {reach:0.00} m");
        await Face(Vector3.Forward * 1.1f);
        await Tap("fighter_heavy");
        await Frames(4);
        Mixed.Use(_player, "None");
        await Frames(40);
        Check("Changing class mid-attack cancels it", Dealt == 0f, $"{Dealt}");
        _foe.QueueFree();
        await Frames(2);
        Check("Pad stays up without a class", pad.Visible && pad.TextFor(PadSlot.RB) == "Backflip" && pad.JumpText() != "", $"{pad.TextFor(PadSlot.X)}, {pad.JumpText()}");
    }

    // --- helpers

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task<bool> Until(Func<bool> done, int frames)
    {
        for (int i = 0; i < frames && !done(); i++) await Frames(1);
        return done();
    }

    private async Task Tap(string action) { Mixed.Press(action); await Frames(1); Mixed.Release(action); }

    private async Task Place(Vector3 pos, float yaw = 0f)
    {
        foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Mixed.Release(a);
        _player.Rotation = new Vector3(0f, yaw, 0f);
        _player.GlobalPosition = pos;
        _player.Velocity = Vector3.Zero;
        Motor.CancelAll();
        await Frames(1);
    }
}
