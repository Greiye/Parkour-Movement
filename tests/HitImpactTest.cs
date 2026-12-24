using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Headless test of hit impact: how it grows with the blow, whose blows count, the freeze itself, and the switches and sliders.
// Run: godot --headless --fixed-fps 60 --path . res://tests/hit_impact_test.tscn
public partial class HitImpactTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z

    private DemoPlayer _player;
    private Node3D _scene;
    private CombatDummy _foe;
    private int _failures, _landed;
    private float _hard;

    private Combatant Self => _player.Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private HitImpact Impact => _player.Impact;
    private SlowMotion Time => _player.SlowMotion;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        _player.Motor.ClumsyMovement = false;
        _player.Enemies = false;
        Wounds.Roll = () => 0.95f;
        Impact.Landed += hard => { _landed++; _hard = hard; };
        try
        {
            await Grows();
            await Whose();
            await Freezes();
            await Moves();
            await Sliders();
            await Switches();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        Check("The game is back at its own speed", Engine.TimeScale == 1.0, $"{Engine.TimeScale}");
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static HitInfo Blow(Combatant from, float damage) => new() { Source = from, Direction = Vector3.Forward, Damage = damage };

    private async Task Grows()
    {
        float last = 0f;
        foreach (float damage in new[] { 5f, 12f, 25f, 40f })
        {
            await Face();
            Foe.Take(Blow(Self, damage));
            float frozen = Impact.LastFreeze;
            Check($"{damage:0} damage", _landed == 1 && frozen > last && frozen <= HitImpact.HeavyFreeze, $"{frozen * 1000f:0} ms, strength {_hard:0.00}");
            last = frozen;
        }
        await Face();
        Foe.Take(Blow(Self, 25f)); float open = Impact.LastFreeze;
        await Face();
        Foe.Guarding = true;
        Foe.Take(Blow(Self, 25f));
        Check("A block gives less", _landed == 1 && Impact.LastFreeze < open, $"{Impact.LastFreeze * 1000f:0} ms against {open * 1000f:0}");
        await Face();
        Foe.Health = 5f;
        Foe.Take(Blow(Self, 25f));
        Check("The last blow gives more", !Foe.IsAlive && Impact.LastFreeze > open, $"{Impact.LastFreeze * 1000f:0} ms");
        await Face();
        Foe.Take(Blow(Self, 1f));
        Check("Small ticks of damage give none", _landed == 0, $"{_landed}");
        await Face();
        for (int i = 0; i < 3; i++) Foe.Take(Blow(Self, 12f));
        Check("Blows on top of each other freeze shorter", _landed == 3 && Impact.LastFreeze < 0.03f, $"{Impact.LastFreeze * 1000f:0} ms");
    }

    private async Task Whose()
    {
        await Face();
        var other = new CombatDummy { Position = Open + Vector3.Right * 4f };
        _scene.AddChild(other);
        await Frames(2);
        other.Combatant.Team = 7;
        Foe.Take(Blow(other.Combatant, 20f));
        Check("Not for a fight between others", _landed == 0 && Foe.Health < Foe.MaxHealth, $"{_landed}");
        other.QueueFree();
        _foe.TakeHit(20f, Foe.PointOn(BodyZone.Torso), Vector3.Forward);
        Check("A bullet of the player's", _landed == 1, $"{_landed}");
        await Face();
        Self.Take(Blow(Foe, 20f));
        Check("A blow the player takes", _landed == 1, $"{_landed}");
        await Face();
        HitImpact.WhenHit = false;
        Self.Take(Blow(Foe, 20f));
        Foe.Take(Blow(Self, 20f));
        Check("Unless that is off", _landed == 1, $"{_landed}, only the one dealt");
        HitImpact.WhenHit = true;
        await Face();
        Self.Parrying = 1f;
        Self.Take(Blow(Foe, 20f) with { Direction = Vector3.Back });
        Check("A parry", _landed == 1 && Self.Health == Self.MaxHealth && Impact.LastFreeze > 0.07f, $"{Impact.LastFreeze * 1000f:0} ms");
        await Face(20f);
        Foe.Take(Blow(Self, 40f));
        Check("Nothing from far off", _landed == 0, $"{_landed}");
    }

    private async Task Freezes()
    {
        await Face();
        Foe.Take(Blow(Self, 40f));
        float asked = Impact.LastFreeze, held = 0f, widest = 0f;
        await Pictures(2);      // the first ends before the nodes have had theirs
        for (int i = 0; i < 40 && Time.IsFrozen; i++)
        {
            widest = Mathf.Max(widest, Foe.Shiver.Length());
            held += 1f / 60f;
            await Pictures(1);
        }
        Check("The game all but stops, for as long as asked", Mathf.Abs(held - asked) < 0.035f && Engine.TimeScale == 1.0, $"{held * 1000f:0} ms of {asked * 1000f:0}");
        Check("Whoever was hit shivers in it", widest is > 0.01f and < 0.1f, $"{widest * 100f:0.0} cm");
        await Pictures(6);
        Check("And then holds still", Foe.Shiver == Vector3.Zero, $"{Foe.Shiver}");

        Time.IsSlow = true;
        await Pictures(30);
        Foe.Take(Blow(Self, 20f));
        await Pictures(2);
        bool stopped = Time.IsFrozen && Mathf.IsEqualApprox((float)Engine.TimeScale, Time.FreezeScale);
        await Pictures(20);
        Check("Slow motion goes on after it", stopped && Mathf.IsEqualApprox((float)Engine.TimeScale, Time.Scale), $"{Engine.TimeScale:0.00}");
        Time.IsSlow = false;
        await Pictures(30);

        await Face();
        ProcessMode = ProcessModeEnum.Always;
        _scene.ProcessMode = ProcessModeEnum.Pausable;
        Foe.Take(Blow(Self, 40f));
        await Pictures(2);
        bool was = Time.IsFrozen;
        GetTree().Paused = true;
        Check("Pausing ends it", was && !Time.IsFrozen && Engine.TimeScale == 1.0, $"{Engine.TimeScale:0.00}");
        GetTree().Paused = false;
    }

    // Through the classes and the weapons themselves
    private async Task Moves()
    {
        foreach (var name in new[] { "Fighter", "Boxer", "Taekwondo", "Grappler", "Rogue" })
        {
            _player.UseClass(name);
            await Face();
            _player.Classes.Striker.Begin(new Strike(1.6f, 1.6f, 8f, 0.05f, 0.1f));
            await Until(() => _landed > 0, 40);
            Check($"{name}'s strike", _landed == 1 && Foe.Health < Foe.MaxHealth, $"{Impact.LastFreeze * 1000f:0} ms");
        }
        _player.UseClass("");
        await Face();
        Projectile.Fire(new Projectile { Source = Self, Velocity = Vector3.Forward * 30f, Hit = new HitInfo { Damage = 20f, Ranged = true } }, _player.GlobalPosition + new Vector3(0f, 1.2f, -0.5f), null);
        await Until(() => _landed > 0, 40);
        Check("An arrow", _landed == 1, $"{Impact.LastFreeze * 1000f:0} ms");
        await Face();
        Area.Hit(Self, _foe.GlobalPosition + Vector3.Up, 2f, new HitInfo { Damage = 30f, Floor = 1f });
        Check("A slam or a blast", _landed == 1, $"{Impact.LastFreeze * 1000f:0} ms");
    }

    private async Task Sliders()
    {
        await Face();
        Foe.Take(Blow(Self, 20f)); float usual = Impact.LastFreeze;
        await Face();
        HitImpact.Rules.Freeze = 2f;
        Foe.Take(Blow(Self, 20f));
        Check("Twice the freeze", Mathf.IsEqualApprox(Impact.LastFreeze, usual * 2f), $"{usual * 1000f:0} to {Impact.LastFreeze * 1000f:0} ms");

        await Face();
        int thumps = 0;
        void Heard(string name, Vector3 _) { if (name == "hammer_body") thumps++; }
        _player.HitSounds.Played += Heard;
        HitImpact.Rules = new ImpactRules();
        int before = Sparks();
        Foe.Take(Blow(Self, 40f));
        int with = Sparks() - before;
        bool thumped = thumps == 1;
        await Face();
        HitImpact.Rules = new ImpactRules { Freeze = 0f, Shake = 0f, Rumble = 0f, Reaction = 0f, Sparks = 0f, Thump = 0f };
        before = Sparks();
        Foe.Take(Blow(Self, 40f));
        await Pictures(2);
        Check("All at none is none", with == 1 && thumped && thumps == 1 && Sparks() == before && !Time.IsFrozen && Foe.Shiver == Vector3.Zero, $"{with} spark, {thumps} thump with the usual");
        _player.HitSounds.Played -= Heard;
        HitImpact.Rules = new ImpactRules();
    }

    private async Task Switches()
    {
        await Face();
        HitImpact.Enabled = false;
        int before = Sparks();
        Foe.Take(Blow(Self, 40f));
        await Pictures(2);
        Check("Off, a hit is only a hit", _landed == 0 && !Time.IsFrozen && Sparks() == before && Foe.Health == Foe.MaxHealth - 40f, $"{Foe.Health:0} health");
        HitImpact.Enabled = true;
        await Face();
        Foe.Take(Blow(Self, 40f));
        Check("On, it costs the same", Foe.Health == Foe.MaxHealth - 40f, $"{Foe.Health:0} health");
        await Pictures(20);
    }

    private int Sparks() => _foe.GetParent().GetChildren().Count(n => n is CpuParticles3D);

    // A new enemy in front, and nothing counted yet
    private async Task Face(float away = 1.2f)
    {
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        _player.Classes.StandDown();
        _player.Motor.CancelAll();
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        Self.Restore();
        Self.Parrying = 0f;
        _scene.AddChild(_foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + Vector3.Forward * away, Rotation = new Vector3(0f, Mathf.Pi, 0f) });
        Impact.Watch(Foe);
        await Frames(25);
        (_landed, _hard) = (0, 0f);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Pictures(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }

    private async Task Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); }
}
