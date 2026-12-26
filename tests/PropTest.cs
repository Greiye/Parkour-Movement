using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// Headless test of the props: what picks them up, swings and throws them, and what breaks them.
// Run: godot --headless --fixed-fps 60 --path . res://tests/prop_test.tscn -- --part=1   (1 to 3, or none for all)
public partial class PropTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);

    private DemoPlayer _player;
    private Node3D _scene;
    private CombatDummy _foe;
    private int _failures;

    private PropHands Hands => _player.PropHands;
    private int Pieces => _scene.FindChildren("*", "RigidBody3D", true, false).Count(b => b is not Prop && ((RigidBody3D)b).CollisionLayer == 0);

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
        int part = 0;
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--part=")) part = arg[7..].ToInt();
        try
        {
            if (part is 0 or 1) { await Rest(); await Carrying(); await Throwing(); }
            if (part is 0 or 2) { await Swinging(); await Breaking(); await Bodies(); }
            if (part is 0 or 3) { await Weapons(); await Rules(); await Places(); }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Rest()
    {
        var all = _player.PropSpots.Standing.ToList();
        var from = all.ToDictionary(p => p, p => p.GlobalPosition);
        await Frames(120);
        var moved = all.Where(p => !IsInstanceValid(p) || p.IsBroken || p.Health < p.Kind.Health || p.GlobalPosition.DistanceTo(from[p]) > 0.05f).ToList();
        Check("The demo's props stand still", all.Count > 15 && moved.Count == 0 && all.Count == _player.PropSpots.Count, $"{all.Count} props, moved: {string.Join(", ", moved.Select(p => IsInstanceValid(p) ? $"{p.Kind.Name} {p.GlobalPosition - from[p]}" : "gone"))}");
        foreach (var kind in PropKind.All)
        {
            var shards = kind.Shards(kind.Pieces);
            float whole = shards.Sum(s => s.Volume);
            Check($"The {kind.Name} splits", shards.Count >= Mathf.Min(6, kind.Pieces) && whole > 0f && shards.All(s => s.Mesh.GetSurfaceCount() > 0 && s.Mesh.GetAabb().IsFinite()), $"{shards.Count} pieces, {whole * 1000f:0.0} litres");
        }
    }

    private async Task Carrying()
    {
        foreach (var kind in PropKind.All.Where(k => !k.Fixed))
        {
            await Set();
            var prop = Prop.Spawn(_scene, kind, Open + new Vector3(0f, 0f, -0.9f));
            await Frames(10);
            bool lit = prop.Skin.MaterialOverlay != null;
            string label = Hands.AttackText;
            await Press("attack", 25);
            Vector3 at = Hands.Held?.GlobalPosition ?? default;
            float far = at.DistanceTo(_player.GlobalPosition + Vector3.Up);
            if (!IsInstanceValid(prop)) { Check($"Picks up a {kind.Name}", false, "broke"); continue; }
            bool held = Hands.Held == prop && lit && label == $"Pick up {kind.Name}" && far < 1.4f;
            Input.ActionPress("forward"); await Frames(30); Input.ActionRelease("forward");
            bool along = IsInstanceValid(prop) && Hands.Held == prop && prop.GlobalPosition.DistanceTo(_player.GlobalPosition + Vector3.Up) < 1.6f;
            await Frames(20);
            await Press("aim", 60, 4);
            Check($"Picks up, carries and puts down a {kind.Name}", held && along && Hands.Held == null && IsInstanceValid(prop) && !prop.IsBroken && prop.CollisionLayer != 0 && prop.GlobalPosition.Y < 1f && prop.GlobalPosition.Y > 0.03f,
                $"{label}, lit {lit}, {far:0.0} m away in hand, came along {along}, {(IsInstanceValid(prop) ? $"then at {prop.GlobalPosition.Y:0.00} m, health {prop.Health:0}/{kind.Health}" : "broke")}");
        }
        await Set();
        var cabinet = Prop.Spawn(_scene, PropKind.Cabinet, Open + new Vector3(0f, 0f, -1f));
        await Frames(10);
        await Press("attack", 20);
        Check("A cabinet stays where it is", Hands.Held == null && Hands.Near == null, Hands.AttackText);
        cabinet.QueueFree();
        // A class draws its weapons with the same buttons
        await Set(1.9f);
        _player.UseClass("Boxer");
        var chair = Prop.Spawn(_scene, PropKind.Chair, Open + new Vector3(0.3f, 0f, -0.9f));
        await Frames(10);
        _player.Motor.CancelAll();
        Input.ActionPress("attack"); Input.ActionPress(_player.Classes.Kit.Actions.First(a => a.Slot == PadSlot.RT).Name);
        await Frames(1);
        Input.ActionRelease("attack"); Input.ActionRelease(_player.Classes.Kit.Actions.First(a => a.Slot == PadSlot.RT).Name);
        await Frames(25);
        bool took = Hands.Held == chair && !_player.Classes.InCombat;
        await Press("attack", 40);
        Check("With a class, a prop comes before its weapons", took && !_player.Classes.InCombat && _foe.Combatant.Health < _foe.Combatant.MaxHealth, $"took {took}, {_foe.Combatant.MaxHealth - _foe.Combatant.Health:0} damage");
    }

    private async Task Throwing()
    {
        foreach (var kind in new[] { PropKind.Bottle, PropKind.Chair, PropKind.Crate, PropKind.Barrel })
        {
            await Set(5f);
            var prop = await InHand(kind);
            if (!kind.Heavy) { Input.ActionPress("aim"); await Frames(15); }
            await Press("attack", 1);
            Input.ActionRelease("aim");
            bool hit = await Until(() => _foe.Combatant.Health < _foe.Combatant.MaxHealth, 120);
            Check($"A thrown {kind.Name} hurts", hit && Hands.Held == null, $"{_foe.Combatant.MaxHealth - _foe.Combatant.Health:0} damage, floored {_foe.Combatant.Floored > 0f}, broke {!IsInstanceValid(prop) || prop.IsBroken}");
        }
        await Set();
        var wall = Wall(4f);
        var bottle = await InHand(PropKind.Bottle);
        Hands.Throw(Open + new Vector3(0f, 1.2f, -4f));
        bool broke = await Until(() => !IsInstanceValid(bottle) || bottle.IsBroken, 90);
        Check("A bottle breaks on a wall", broke && Pieces > 3, $"{Pieces} pieces");
        wall.QueueFree();
    }

    private async Task Swinging()
    {
        foreach (var kind in PropKind.All.Where(k => !k.Fixed && !k.Heavy))
        {
            await Set(1.7f);
            var prop = await InHand(kind);
            await Press("attack", 40);
            float first = _foe.Combatant.MaxHealth - _foe.Combatant.Health;
            int blows = 1;
            for (; blows < 12 && IsInstanceValid(prop) && !prop.IsBroken; blows++) { _foe.Combatant.Restore(); _foe.GlobalPosition = _player.GlobalPosition + _player.Classes.Self.Facing * 1.6f; await Press("attack", 50); }
            await Frames(5);
            Check($"A swung {kind.Name} hurts, and wears out", first > 0f && Hands.Held == null && blows < 12, $"{first:0} damage, broke after {blows}");
        }
    }

    private async Task Breaking()
    {
        await Set();
        _player.UseClass("Boxer");
        await Press(_player.Classes.Kit.Actions.First(a => a.Slot == PadSlot.RT).Name, 40);
        var box = Prop.Spawn(_scene, PropKind.Box, Open + new Vector3(0f, 0f, -0.9f));
        await Frames(5);
        float before = box.Health;
        _player.Classes.Striker.Begin(new Strike(1.6f, 1.6f, 12f, 0.1f, 0.2f));
        await Until(() => !_player.Classes.Striker.IsBusy, 90);
        float dented = box.Health;
        _player.Motor.CancelAll();
        await Press(_player.Classes.Kit.Actions.First(a => a.Slot == PadSlot.B).Name, 40);
        Check("So does a hook, by its button", _player.Classes.InCombat && (!IsInstanceValid(box) || box.IsBroken || box.Health < dented), $"in combat {_player.Classes.InCombat}, {dented:0} to {(IsInstanceValid(box) ? box.Health : 0f):0}");
        Check("A punch dents a box", dented < before, $"{before:0} to {dented:0}");
        for (int i = 0; i < 10 && IsInstanceValid(box) && !box.IsBroken; i++) { box.TakeBlow(12f, box.GlobalPosition, Vector3.Forward); await Frames(2); }
        await Frames(2);
        Check("And enough of them break it", (!IsInstanceValid(box) || box.IsBroken) && Pieces >= 4, $"{Pieces} pieces");
        await Set();
        var crates = Enumerable.Range(0, 3).Select(i => Prop.Spawn(_scene, PropKind.Box, Open + new Vector3(i - 1f, 0f, -2f))).ToList();
        await Frames(5);
        Area.Hit(_player.Classes.Self, Open + new Vector3(0f, 0.5f, -2f), 3f, new HitInfo { Source = _player.Classes.Self, Damage = 60f });
        await Frames(5);
        Check("A blast breaks what is near", crates.All(c => !IsInstanceValid(c) || c.IsBroken), $"{crates.Count(c => !IsInstanceValid(c) || c.IsBroken)} of 3");
        await Set();
        var high = Prop.Spawn(_scene, PropKind.Bottle, Open + new Vector3(0f, 2.5f, -2f));
        Check("A dropped bottle breaks", await Until(() => !IsInstanceValid(high) || high.IsBroken, 90), "from 2.5 m");
        await Set();
        var stool = Prop.Spawn(_scene, PropKind.Stool, Open + new Vector3(0f, 0f, -1.6f));
        await Frames(5);
        Vector3 stood = stool.GlobalPosition;
        Input.ActionPress("forward"); await Frames(50); Input.ActionRelease("forward");
        Check("Walking into a stool", IsInstanceValid(stool), $"moved it {(IsInstanceValid(stool) ? stool.GlobalPosition.DistanceTo(stood) : -1f):0.0} m");
        await Set();
        var barrel = Prop.Spawn(_scene, PropKind.Barrel, Open + new Vector3(0f, 0f, -1.6f));
        await Frames(5);
        stood = barrel.GlobalPosition;
        for (int i = 0; i < 20; i++) { barrel.Shove(Vector3.Forward, 3f); await Frames(1); }
        Check("Leaning on a barrel moves it", IsInstanceValid(barrel) && barrel.GlobalPosition.DistanceTo(stood) > 0.1f && !barrel.IsBroken, $"{barrel.GlobalPosition.DistanceTo(stood):0.0} m");
    }

    // A body thrown through a table
    private async Task Bodies()
    {
        await Set(1.1f);
        _player.UseClass("Grappler");
        await Frames(5);
        await Press("shared_lock", 25);
        await Press("grap_grab", 45);
        var hold = ((GrapplerKit)_player.Classes.Kit).Hold;
        bool held = hold.Victim == _foe.Combatant;
        var box = Prop.Spawn(_scene, PropKind.Box, Open + new Vector3(0f, 0f, -2.6f));
        await Frames(5);
        Input.ActionPress("forward"); await Frames(2);
        await Press("grap_throw", 2);
        Input.ActionRelease("forward");
        bool broke = await Until(() => !IsInstanceValid(box) || box.IsBroken, 90);
        Check("Someone thrown goes through a box", held && broke, $"held {held}, broke {broke}");
    }

    private async Task Weapons()
    {
        await Set();
        var barrel = Prop.Spawn(_scene, PropKind.Barrel, Open + new Vector3(0f, 0f, -3f));
        await Frames(5);
        IDamageable target = barrel;
        float dealt = target.TakeHit(30f, barrel.GlobalPosition, Vector3.Forward);
        Check("A bullet wears a barrel, and teaches nothing", dealt == 0f && barrel.Health < barrel.Kind.Health, $"{barrel.Health:0} of {barrel.Kind.Health}");
        for (int i = 0; i < 20 && IsInstanceValid(barrel) && !barrel.IsBroken; i++) { target.TakeHit(30f, barrel.GlobalPosition, Vector3.Forward); }
        await Frames(2);
        Check("And breaks it in the end", !IsInstanceValid(barrel) || barrel.IsBroken, $"{Pieces} pieces");
    }

    private async Task Rules()
    {
        var before = Prop.Rules;
        Prop.Rules = new PropRules { Breakable = false, Glow = false };
        await Set();
        var box = Prop.Spawn(_scene, PropKind.Box, Open + new Vector3(0f, 0f, -0.9f));
        await Frames(10);
        box.TakeBlow(500f, box.GlobalPosition, Vector3.Forward);
        await Frames(3);
        Check("Nothing breaks or glows when that is off", IsInstanceValid(box) && !box.IsBroken && box.Skin.MaterialOverlay == null, "");
        Prop.Rules = new PropRules { Lie = 0.5f, Pieces = 2f };
        await Set();
        var bottle = Prop.Spawn(_scene, PropKind.Box, Open + new Vector3(0f, 0f, -2f));
        await Frames(130);      // what the checks before this one left is gone by then, not halfway through the count
        int lying = Pieces;
        bottle.Shatter(Vector3.Zero, bottle.GlobalPosition);
        await Frames(3);
        int most = Pieces - lying;
        await Frames(120);
        Check("The pieces go away after their time", most > PropKind.Box.Pieces && Pieces <= lying, $"{most}, then {Pieces - lying}");
        _player.PropSpots.On = false;
        await Frames(3);
        int off = _player.PropSpots.Standing.Count();
        _player.PropSpots.On = true;
        await Frames(3);
        Check("Props off, and on again", off == 0 && _player.PropSpots.Standing.Count() == _player.PropSpots.Count, $"{off}, then {_player.PropSpots.Standing.Count()}");
        Prop.Rules = before;
    }

    private async Task Places()
    {
        await Set();
        var spots = new PropSpots();
        _scene.AddChild(spots);
        await Frames(2);
        var area = new Aabb(new(-22f, 0f, 14f), new(12f, 2f, 0.01f)) { Size = new(12f, 2f, 3f) };
        area.Position = new(14f, 0f, 24f);
        var placed = spots.Scatter(PropKind.All, 8, area, 7);
        var at = placed.Select(p => (p.Kind.Name, p.GlobalPosition)).ToList();
        await Frames(60);
        Check("Scatters them clear of each other", placed.Count >= 5 && placed.All(p => p.GlobalPosition.DistanceTo(at[placed.IndexOf(p)].GlobalPosition) < 0.06f), string.Join(", ", at.Select(a => a.Name)));
        spots.Empty();
        await Frames(2);
        var again = spots.Scatter(PropKind.All, 8, area, 7).Select(p => (p.Kind.Name, p.GlobalPosition)).ToList();
        Check("The same way for the same seed", again.SequenceEqual(at), $"{again.Count}");
        float back = Prop.Rules.Back;
        Prop.Rules.Back = 1f;
        _player.GlobalPosition += Vector3.Back * 6f;
        spots.Standing.First().Shatter(Vector3.Zero, default);
        await Frames(10);
        int less = spots.Standing.Count();
        await Frames(80);
        Check("A new one comes back", less == again.Count - 1 && spots.Standing.Count() == again.Count, $"{less}, then {spots.Standing.Count()}");
        Prop.Rules.Back = back;
        spots.Empty();
        spots.QueueFree();
    }

    private async Task<Prop> InHand(PropKind kind)
    {
        var prop = Prop.Spawn(_scene, kind, Open + new Vector3(0.7f, 0f, 0f));
        await Frames(3);
        if (!Hands.Take(prop)) Check($"Took the {kind.Name}", false, "");
        await Frames(25);
        return prop;
    }

    private CsgBox3D Wall(float ahead)
    {
        var wall = new CsgBox3D { Size = new Vector3(6f, 3f, 0.4f), UseCollision = true };
        _scene.AddChild(wall);
        wall.GlobalPosition = Open + new Vector3(0f, 1.5f, -ahead - 0.2f);
        return wall;
    }

    // An empty floor, no class, and someone this far ahead
    private async Task Set(float foe = 0f)
    {
        foreach (var action in new[] { "attack", "aim", "forward" }) Input.ActionRelease(action);
        if (Hands.Held != null) Hands.PutDown();
        foreach (var node in _scene.GetChildren()) if (node is Prop prop) prop.QueueFree();
        if (IsInstanceValid(_foe)) _foe.QueueFree();
        _foe = null;
        _player.UseClass("");
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        _player.Motor.CancelAll();
        _player.Camera.ResetPitch();
        await Frames(2);
        _player.Classes.Self.Restore();
        if (foe > 0f)
        {
            _foe = new CombatDummy { Mode = DummyMode.Idle, Position = Open + Vector3.Forward * foe, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
            _scene.AddChild(_foe);
        }
        await Frames(10);
    }

    private async Task Press(string action, int then, int down = 1) { Input.ActionPress(action); await Frames(down); Input.ActionRelease(action); await Beats(then); }
    // As many written frames as that: while a blow is under way they go by as slowly as it does
    private async Task Beats(int n) { for (float gone = 0f; gone < n; gone += _player.Classes.Striker.InTempo(1f)) await Frames(1); }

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
}
