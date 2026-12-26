using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Run: godot --headless --fixed-fps 60 --path . res://tests/familiarity_play_test.tscn
// Familiarity in the game itself: what earns it with each weapon, what it changes, the menu and the HUD.
public partial class FamiliarityPlayTest : Node
{
    private const string Pistol = WeaponFamiliarity.Pistol, Knife = WeaponFamiliarity.Knife, Daggers = WeaponFamiliarity.Daggers, Fists = WeaponFamiliarity.Unarmed;
    private static readonly Vector3 Open = new(54f, 0.1f, 34f);

    private DemoPlayer _player;
    private Node3D _scene;
    private int _failures;
    private readonly List<Node> _foes = [];

    private ParkourWeapons.ParkourWeapons Weapons => _player.Weapons;
    private WeaponFamiliarity Known => _player.Familiarity;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        GetTree().Root.Size = new Vector2I(1152, 648); // headless is 64 x 64, too small to tell a circle from a dot
        await Frames(5);
        _player.Enemies = false;
        _player.BodyParts = false; // tested on its own
        _player.Motor.ClumsyMovement = false;
        Known.SkillSpeed = null; // tested on its own
        Weapons.Rng.Seed = 7;
        try
        {
            await Shooting();
            await Knives();
            await Strikes();
            await Handling();
            await Grouping();
            await Taking();
            await Hammering();
            await Skills();
            await Menu();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Shooting()
    {
        await Fresh();
        Weapons.Draw(Weapon.Pistol);
        await Frames(20);
        async Task<float> Shot(bool foe)
        {
            await Fresh();
            Weapons.Draw(Weapon.Pistol);
            CombatDummy at = foe ? Foe(Vector3.Forward * 4f) : null;
            await Frames(20);
            float before = Known.Xp.GetValueOrDefault(Pistol);
            Input.ActionPress("aim");
            await Frames(20);
            if (at != null) Weapons.AimOverride = at.GlobalPosition + Vector3.Up * 1.1f;
            await Tap("attack");
            await Frames(12);
            Weapons.AimOverride = null;
            Input.ActionRelease("aim");
            return Known.Xp.GetValueOrDefault(Pistol) - before;
        }
        float hit = await Shot(true), miss = await Shot(false);
        Check("A shot teaches 10 on a hit, half in the open", Near(hit, 10f) && Near(miss, 5f), $"{hit}, {miss}");
    }

    private async Task Knives()
    {
        async Task<float> Swing(string action, bool foe, bool cancel = false)
        {
            await Fresh();
            Weapons.Draw(Weapon.Knife);
            if (foe) Foe(Vector3.Forward * 1.1f);
            await Frames(20);
            if (action == "aim") { Input.ActionPress("aim"); await Frames(20); await Tap("attack"); await Frames(90); Input.ActionRelease("aim"); return Known.Xp.GetValueOrDefault(Knife); }
            Input.ActionPress("attack");
            await Frames(1);
            if (action == "tap") Input.ActionRelease("attack");
            if (cancel) { await Frames(2); Weapons.Draw(Weapon.None); }
            await Frames(45);
            Input.ActionRelease("attack");
            return Known.Xp.GetValueOrDefault(Knife);
        }
        float slash = await Swing("tap", true), air = await Swing("tap", false), dropped = await Swing("tap", false, true);
        Check("A slash teaches 10 on a hit, half in the air, nothing if put away", Near(slash, 10f) && Near(air, 5f) && dropped == 0f, $"{slash}, {air}, {dropped}");

        // Thrown: earned where it lands, once
        async Task<(float Left, float Landed)> Throw(bool foe)
        {
            await Fresh();
            Weapons.Draw(Weapon.Knife);
            var at = foe ? Foe(Vector3.Forward * 6f) : null;
            await Frames(20);
            Weapons.AimOverride = _player.GlobalPosition + Vector3.Forward * 6f + Vector3.Up * (foe ? 1.1f : 0.02f);
            Weapons.TryThrow();
            int had = Weapons.Knives;
            for (int i = 0; i < 60 && Weapons.Knives == had; i++) await Frames(1);
            float left = Known.Xp.GetValueOrDefault(Knife);
            await Frames(90);
            Weapons.AimOverride = null;
            return (left, Known.Xp.GetValueOrDefault(Knife));
        }
        var on = await Throw(true);
        var off = await Throw(false);
        Check("A throw teaches 20 when it lands, half in the ground", on.Left == 0f && Near(on.Landed, 20f) && Near(off.Landed, 10f), $"{on}, {off}");
    }

    private async Task Strikes()
    {
        var striker = _player.Classes.Striker;
        _player.UseClass("Fighter");
        async Task<float> Hit(Strike strike, string weapon, params Vector3[] foes)
        {
            await Fresh();
            foreach (var at in foes) Foe(at);
            await Frames(10);
            striker.Begin(strike);
            await Frames(50);
            return Known.Xp.GetValueOrDefault(weapon);
        }
        var spin = new Strike(1.7f, 7f, 12f, 0.12f, 0.35f) { Weapon = Fists, Xp = 15f };
        float speed = 1.25f; // a Fighter learns blades and fists faster
        float three = await Hit(spin, Fists, Vector3.Forward * 1.1f, Vector3.Right * 1.1f, Vector3.Left * 1.1f);
        Check("A spin through three teaches once", Near(three, 15f * speed) && _foes.OfType<CombatDummy>().All(f => f.Combatant.Health < 100f), $"{three}");
        float none = await Hit(spin, Fists);
        Check("At nobody it is practice", Near(none, 7.5f * speed), $"{none}");
        float shove = await Hit(spin with { Weapon = null }, Fists, Vector3.Forward * 1.1f);
        Check("A shove teaches nothing", shove == 0f, $"{shove}");

        await Fresh();
        Known.SetLevel(Fists, 1f);
        striker.Begin(spin);
        var full = striker.Current;
        await Frames(50);
        striker.Begin(spin with { Arc = 1.4f });
        var narrow = striker.Current;
        await Frames(50);
        Check("Mastered strikes are quicker and stronger, and wider unless all round", Near(full.WindUp, CombatTempo.Apply(spin, _player.Classes.Self).WindUp * 0.8f) && Near(full.Damage, 12f * 1.15f) && full.Arc == 7f && Near(narrow.Arc, 1.4f * 1.15f), $"{full.WindUp:0.000} s, {full.Damage:0.0}, {narrow.Arc:0.00}");

        // The real buttons, for each class
        async Task<float> Press(string name, string action, string weapon)
        {
            await Fresh();
            _player.UseClass(name);
            Foe(Vector3.Forward * 1.1f);
            await Frames(10);
            await Tap("shared_lock"); // squares up
            await Frames(20);
            await Tap(action);
            await Frames(50);
            float got = Known.Xp.GetValueOrDefault(weapon);
            _player.Classes.StandDown();
            _player.UseClass("None");
            return got;
        }
        float knife = await Press("Fighter", "fighter_light", Knife), heavy = await Press("Fighter", "fighter_heavy", Fists);
        float dagger = await Press("Rogue", "rogue_mainhand", Daggers), palm = await Press("Grappler", "grap_palm", Fists);
        Check("Each class learns its own weapon, at its own speed", Near(knife, 12.5f) && Near(heavy, 31.25f) && Near(dagger, 15f) && Near(palm, 15f), $"{knife}, {heavy}, {dagger}, {palm}");
        Check("The speed goes with the class", Known.LearnSpeed.Count == 0, "back to normal");
    }

    private async Task Handling()
    {
        async Task<(int Frames, float Kick, float Spread)> Reload(float level)
        {
            await Fresh();
            Known.SetLevel(Pistol, level);
            Weapons.Draw(Weapon.Pistol);
            Input.ActionPress("aim");
            await Frames(30);
            float pitch = _player.Camera.Pitch;
            float spread = Weapons.Spread;
            int guard = 0;
            float kick = 0f;
            Action onFired = () => { if (kick == 0f) kick = _player.Camera.Pitch - pitch; };
            Weapons.Fired += onFired;
            while (Weapons.Ammo > 0 && guard++ < 60) { await Tap("attack"); await Frames(11); }
            Weapons.Fired -= onFired;
            int took = 0;
            while (Weapons.Ammo == 0 && took < 300) { await Frames(1); took++; }
            Input.ActionRelease("aim");
            return (took, Mathf.Abs(kick), spread);
        }
        var fresh = await Reload(0f);
        var half = await Reload(0.5f);
        var master = await Reload(1f);
        Check("Reloads get quicker", fresh.Frames > half.Frames && half.Frames > master.Frames && master.Frames > 5, $"{fresh.Frames}, {half.Frames}, {master.Frames} frames");
        Check("The circle gets tighter, and the hand no shakier", Near(fresh.Spread, 3f, 0.05f) && Near(half.Spread, 1.1f, 0.05f) && Near(master.Spread, 0.4f, 0.05f) && _player.Camera.SwayScale == 1f, $"{fresh.Spread:0.00}, {half.Spread:0.00}, {master.Spread:0.00} degrees");
        Check("And the gun kicks less", Near(half.Kick, 0.012f, 0.002f) && Near(fresh.Kick, 0.024f, 0.003f) && Near(master.Kick, 0.006f, 0.002f), $"{fresh.Kick:0.0000}, {half.Kick:0.0000}, {master.Kick:0.0000}");

        async Task<float> Slash(float level, bool use = true)
        {
            await Fresh();
            _player.UseFamiliarity = use;
            Known.SetLevel(Knife, level);
            Weapons.Draw(Weapon.Knife);
            var foe = Foe(Vector3.Forward * 1.1f);
            await Frames(20);
            await Tap("attack");
            await Frames(45);
            _player.UseFamiliarity = true;
            return 100f - foe.Combatant.Health;
        }
        float weak = await Slash(0f), even = await Slash(0.5f), strong = await Slash(1f), without = await Slash(1f, false);
        // Combatants take whole points: 30 x 1.15 = 34
        Check("The knife cuts deeper, and is as it was at halfway or without", weak < even && even < strong && even == without && Near(strong, 34f), $"{weak:0.0}, {even}, {strong:0.0}, {without}");
    }

    // Where shots land, how wide the circle is in each stance, and when it becomes a dot
    private async Task Grouping()
    {
        async Task<float> Widest(float level, int shots)
        {
            await Fresh();
            Known.SetLevel(Pistol, level);
            Weapons.Draw(Weapon.Pistol);
            Input.ActionPress("aim");
            await Frames(40);
            float widest = 0f, allowed = Weapons.Spread;
            Vector3 aim = _player.GlobalPosition + new Vector3(0f, 1.4f, -20f);
            Action<Vector3, Vector3> onShot = (a, b) => widest = Mathf.Max(widest, Mathf.RadToDeg((b - a).AngleTo(Weapons.AimPoint - a)));
            Weapons.AimOverride = aim;
            Weapons.Shot += onShot;
            for (int i = 0; i < shots; i++)
            {
                Weapons.Restock();
                Known.SetLevel(Pistol, level);
                await Tap("attack");
                await Frames(14);
            }
            Weapons.Shot -= onShot;
            Weapons.AimOverride = null;
            Input.ActionRelease("aim");
            Check($"Every shot lands in the circle at {level * 100f:0}%", widest > allowed * 0.5f && widest < allowed * 1.15f, $"{widest:0.00} of {allowed:0.00} degrees");
            return widest;
        }
        float fresh = await Widest(0f, 16), master = await Widest(1f, 16);
        Check("Groups are tighter once mastered", master < fresh * 0.35f, $"{fresh:0.00}, {master:0.00} degrees");

        await Fresh();
        Known.SetLevel(Pistol, 0.8f);
        Weapons.Draw(Weapon.Pistol);
        await Frames(60);
        float stand = Weapons.Spread, drawn = Weapons.CircleRadius;
        Input.ActionPress("forward");
        await Frames(60);
        float run = Weapons.Spread;
        Input.ActionRelease("forward");
        await Frames(60);
        await Tap("prone");
        await Frames(150);
        Input.ActionPress("aim");      // the circle is only there while aiming
        await Frames(60);
        bool dot = _player.Motor.IsProne && Weapons.IsPinpoint && Weapons.Spread == 0f && Weapons.CircleRadius == 0f;
        Known.SetLevel(Pistol, 0.5f);
        await Frames(60);
        float prone = Weapons.Spread;
        Check("Wider at a run", run > stand * 1.5f && drawn > 0f, $"{stand:0.00}, {run:0.00} degrees, {drawn:0.0} px of {GetViewport().GetVisibleRect().Size}");
        Check("A dot when lying still at 75% or more, a smaller circle below", dot && Near(prone, 1.095f * 0.5f, 0.05f), $"{prone:0.00} degrees at 50%");
        Input.ActionRelease("aim");
        await Tap("jump");
        await Frames(60);
        Input.ActionPress("aim");
        _player.UseFamiliarity = false;
        await Frames(60);
        Check("Without familiarity shots go where they are aimed", Weapons.Spread < 0.05f && Weapons.CircleRadius == 0f, $"{Weapons.Spread:0.000}");
        _player.UseFamiliarity = true;
    }

    private async Task Taking()
    {
        await Fresh();
        Known.SetLevel(Knife, 1f);
        var foe = Foe(Vector3.Forward * 1.1f);
        Check("Nothing to take from empty hands", _player.Classes.TakeWeapon(foe.Combatant) == null && Weapons.Items.Count == 3, $"{Weapons.Items.Count} carried");
        foe.Combatant.Armed = true;
        var held = foe.Combatant.Holding = WeaponItem.New(Weapon.Knife);
        var got = _player.Classes.TakeWeapon(foe.Combatant);
        Weapons.Draw(Weapon.Knife);
        await Frames(5);
        Check("A knife taken from an enemy is theirs no more", got == held && !foe.Combatant.Armed && Weapons.Item == held && Weapons.Knives == 1, _player.NameOf(held.Id));
        Check("It starts at nothing though one's own is mastered", Known.Level(held.Id) == 0f && Known.Level(Knife) == 1f && _player.Hud.Text.Contains("Unfamiliar 0%"), _player.FamiliarityText(held.Id));
        await Tap("attack");
        await Frames(45);
        Check("And is the one that learns", Known.Learned(held.Id) > 0f, $"{Known.Xp[held.Id]}");
        Weapons.AimOverride = _player.GlobalPosition + Vector3.Forward * 6f;
        Weapons.TryThrow();
        await Frames(60);
        Weapons.AimOverride = null;
        Check("Once thrown, one's own come out", Weapons.Item?.Id == Knife && held.Count == 0, Weapons.Item?.Id);
        Weapons.DropTaken();
        Check("Dropped, it is gone", Weapons.Items.Count == 3, $"{Weapons.Items.Count} carried");
    }

    private async Task Hammering()
    {
        async Task<(float Damage, float Xp)> Swing(float level, float away)
        {
            await Fresh();
            Known.SetLevel(WeaponFamiliarity.Hammer, level);
            var foe = Foe(Vector3.Forward * away);
            await Tap("hammer");
            await Frames(20);
            float before = Known.Xp.GetValueOrDefault(WeaponFamiliarity.Hammer);
            await Tap("attack");
            await Frames(70);
            return (100f - foe.Combatant.Health, Known.Xp.GetValueOrDefault(WeaponFamiliarity.Hammer) - before);
        }
        var fresh = await Swing(0f, 1.2f);
        var half = await Swing(0.5f, 1.2f);
        Check("The hammer hits hard, and harder with practice", Near(half.Damage, 45f, 1f) && fresh.Damage < half.Damage && Near(fresh.Xp, 20f), $"{fresh}, {half}");
    }

    // The character's own skills, as the demo sets them up
    private async Task Skills()
    {
        await Fresh();
        var stats = _player.Classes.Self.Stats;
        (int strength, int agility) = (stats.Strength, _player.Motor.Agility.Rating);
        float Rate(int strong, int quick, string weapon) { (stats.Strength, _player.Motor.Agility.Rating) = (strong, quick); return _player.Classes.SkillSpeed(weapon); }
        float normal = Rate(8, 8, WeaponFamiliarity.Hammer), strong = Rate(20, 8, WeaponFamiliarity.Hammer), weak = Rate(1, 20, WeaponFamiliarity.Hammer);
        float quick = Rate(8, 20, Knife), slow = Rate(20, 1, Knife);
        (stats.Strength, _player.Motor.Agility.Rating) = (strength, agility);
        Check("Strength learns the hammer faster, agility the knife", Near(normal, 1f) && Near(strong, 1.8f) && Near(weak, 0.6f) && Near(quick, 1.8f) && Near(slow, 0.6f), $"{weak}, {normal}, {strong}; {slow}, {quick}");
    }

    private async Task Menu()
    {
        await Fresh();
        Weapons.Draw(Weapon.Knife);
        await Frames(5);
        Check("The HUD names the weapon's level", _player.Hud.Text.Contains("Unfamiliar 0%"), _player.FamiliarityText(Knife));
        var menu = GetNodeOrNull<PauseMenu>("ParkourTest/PauseMenu") ?? _scene.GetNode<PauseMenu>("PauseMenu");
        menu.Open();
        await Frames(3);
        var picks = menu.FindChildren("*", "OptionButton", true, false).Cast<OptionButton>().ToArray();
        var rate = picks.Single(p => p.ItemCount == 5 && p.GetItemText(4) == "Max");
        var weapon = picks.Single(p => p != rate && p.GetItemText(0) == "Pistol");
        var combat = rate.GetParent().GetParent();
        // By label, not position: the familiarity sliders sit in Combat's Advanced fold now
        HSlider Slider(string starts) => combat.FindChildren("*", "HSlider", true, false).Cast<HSlider>()
            .Single(x => ((x.GetParent().GetChild(0) as Label)?.Text ?? "").StartsWith(starts));
        var sliders = new[] { Slider(_player.FamiliarityText(Knife).Split(':')[0]), Slider("Weight, as if modded"), Slider("Changed parts") };
        void Pick(int i) { rate.Select(i); rate.EmitSignal(OptionButton.SignalName.ItemSelected, i); }
        Check("The menu opens on the weapon in hand", weapon.GetItemText(weapon.Selected) == "Knife" && rate.Selected == (int)GainRate.Normal, weapon.GetItemText(weapon.Selected));
        sliders[0].Value = 80;
        float set = Known.Level(Knife);
        sliders[1].Value = 80;
        Check("Sliders set the level, and a new weight costs some", Near(set, 0.8f) && Near(Known.Level(Knife), 0.7f), $"{set:0.00}, then {_player.FamiliarityText(Knife)}");
        sliders[2].Value = 2;
        Check("So does each changed part", Near(Known.Level(Knife), 0.6f), _player.FamiliarityText(Knife));
        Pick((int)GainRate.Max);
        bool max = Known.Level(Knife) == 1f && !sliders[0].Editable;
        Pick((int)GainRate.X100);
        Check("Gain rates can be picked", max && Known.Rate == GainRate.X100 && sliders[0].Editable, "Max, then x100");
        var reset = combat.GetChildren().OfType<Button>().Single(b => b.Text == "Reset familiarity");
        reset.EmitSignal(BaseButton.SignalName.Pressed);
        Check("Reset starts over", Known.Level(Knife) == 0f && sliders[0].Value == 0, _player.FamiliarityText(Knife));
        menu.Close();
        await Frames(3);
        await Tap("attack");
        await Frames(45);
        Check("x100 teaches a hundredfold, practice up to its limit", Near(Known.Learned(Knife), 0.25f, 0.002f), $"{Known.Learned(Knife):0.00}");
        Known.Rate = GainRate.Normal;
    }

    // --- helpers

    // Knows nothing, stands in the open, alone and empty-handed
    private async Task Fresh()
    {
        foreach (var foe in _foes) foe.QueueFree();
        _foes.Clear();
        foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a);
        Weapons.Draw(Weapon.None);
        Weapons.DropTaken();
        Weapons.Restock();
        _player.Classes.Striker.Cancel();
        _player.Rotation = Vector3.Zero;
        _player.GlobalPosition = Open;
        _player.Velocity = Vector3.Zero;
        _player.Motor.CancelAll();
        _player.Camera.ResetPitch();
        _player.Classes.Self.Restore();
        await Frames(5);
        Known.Reset();
    }

    private CombatDummy Foe(Vector3 from)
    {
        var foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + from, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(foe);
        _foes.Add(foe);
        return foe;
    }

    private static bool Near(float a, float b, float by = 0.01f) => Mathf.Abs(a - b) <= by;

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }
}
