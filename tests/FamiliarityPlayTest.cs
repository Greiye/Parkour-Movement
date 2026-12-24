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
        await Frames(5);
        _player.Enemies = false;
        _player.Motor.ClumsyMovement = false;
        try
        {
            await Shooting();
            await Knives();
            await Strikes();
            await Handling();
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
        Check("Mastered strikes are quicker and stronger, and wider unless all round", Near(full.WindUp, 0.12f * 0.8f) && Near(full.Damage, 12f * 1.15f) && full.Arc == 7f && Near(narrow.Arc, 1.4f * 1.15f), $"{full.WindUp:0.000} s, {full.Damage:0.0}, {narrow.Arc:0.00}");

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
        async Task<(int Frames, float Kick, float Scale)> Reload(float level)
        {
            await Fresh();
            Known.SetLevel(Pistol, level);
            Weapons.Draw(Weapon.Pistol);
            Input.ActionPress("aim");
            await Frames(30);
            float pitch = _player.Camera.Pitch;
            float scale = _player.Camera.SwayScale;
            int guard = 0;
            float kick = 0f;
            Action onFired = () => { if (kick == 0f) kick = _player.Camera.Pitch - pitch; };
            Weapons.Fired += onFired;
            while (Weapons.Ammo > 0 && guard++ < 60) { await Tap("attack"); await Frames(11); }
            Weapons.Fired -= onFired;
            int took = 0;
            while (Weapons.Ammo == 0 && took < 300) { await Frames(1); took++; }
            Input.ActionRelease("aim");
            return (took, Mathf.Abs(kick), scale);
        }
        var fresh = await Reload(0f);
        var half = await Reload(0.5f);
        var master = await Reload(1f);
        Check("Reloads get quicker", fresh.Frames > half.Frames && half.Frames > master.Frames && master.Frames > 5, $"{fresh.Frames}, {half.Frames}, {master.Frames} frames");
        Check("The hand gets steadier", Near(fresh.Scale, 2f) && Near(half.Scale, 1f) && Near(master.Scale, 0.5f), $"{fresh.Scale}, {half.Scale}, {master.Scale}");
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
        var weapon = picks.Single(p => p.ItemCount == 4 && p.GetItemText(0) == "Pistol");
        var sliders = rate.GetParent().GetChildren().OfType<HSlider>().Where(s => s.GetIndex() > rate.GetIndex()).ToArray();
        void Pick(int i) { rate.Select(i); rate.EmitSignal(OptionButton.SignalName.ItemSelected, i); }
        Check("The menu opens on the weapon in hand", weapon.GetItemText(weapon.Selected) == "Knife" && rate.Selected == (int)GainRate.Normal, weapon.GetItemText(weapon.Selected));
        sliders[0].Value = 80;
        float set = Known.Level(Knife);
        sliders[1].Value = 80;
        Check("Sliders set the level, and a new weight costs some", Near(set, 0.8f) && Near(Known.Level(Knife), 0.7f), $"{set:0.00}, then {_player.FamiliarityText(Knife)}");
        Pick((int)GainRate.Max);
        bool max = Known.Level(Knife) == 1f && !sliders[0].Editable;
        Pick((int)GainRate.X100);
        Check("Gain rates can be picked", max && Known.Rate == GainRate.X100 && sliders[0].Editable, "Max, then x100");
        var reset = rate.GetParent().GetChildren().OfType<Button>().Single(b => b.Text == "Reset familiarity");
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
