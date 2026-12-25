using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Every button of every class with nobody else in the hall. A press has to do something to see or hear, or say on the pad panel why it can't.
// Run: godot --headless --fixed-fps 60 --path . res://tests/no_enemy_test.tscn -- --class=Ranger   (none for all)
public partial class NoEnemyTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private static readonly PadSlot[] Slots = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RB, PadSlot.LB, PadSlot.LT, PadSlot.RT];
    private DemoPlayer _player;
    private int _failures;
    private readonly List<string> _seen = new();
    private Dictionary<PadSlot, string> _labels = new();
    private KitPoseKind _pose;
    private Vector3 _speed;
    private string _status;
    private bool _raised;
    private int _ammo;
    private bool _reloading;
    private string Status => new(Kit.Status.Where(c => !char.IsDigit(c)).ToArray());

    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;
    private ClassKit Kit => Classes.Kit;
    private string Action(PadSlot slot) => _player.Loadout?.Skills.ContainsKey(slot) == false ? null : Kit.Actions.FirstOrDefault(a => a.Slot == slot)?.Name;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        Motor.ClumsyMovement = false;
        _player.Enemies = false;
        await Frames(2);
        Classes.Striker.Started += _ => _seen.Add("strike");
        // The Bard's beat and the Capoeirista's drum go on by themselves
        Classes.Heard += (name, _, volume, _) => { if (name != "beat" && (name, volume) != ("slam", -22f)) _seen.Add(name); };
        GetTree().NodeAdded += node => { if ((node.GetParent() == scene && node is Node3D) || (node.GetParent() == _player && node is CpuParticles3D)) _seen.Add(node.GetType().Name); };
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--class="))?[8..] ?? "";
        try
        {
            foreach (string name in DemoPlayer.ClassNames.Skip(1)) if (only == "" || only.Split(',').Contains(name)) await Play(name);
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Play(string name)
    {
        // Straight from traversal
        foreach (var slot in new[] { PadSlot.LT, PadSlot.RT })
        {
            await Fresh(name, false);
            string did = await Press(slot);
            Check($"{name}: {slot} draws and acts at once", Classes.InCombat && did != "", $"{(Classes.InCombat ? "drawn" : "weapons away")}, {did}");
        }

        await Fresh(name, true);
        await Frames(150);     // whatever the presses above left flying
        Watch();
        await Frames(60);
        Check($"{name}: nothing happens by itself", Seen() == "", Seen());
        await Frames(200);
        Check($"{name}: weapons stay out", Classes.InCombat, "after 6 s with nobody there");

        // On foot, until whatever it takes runs out
        foreach (var slot in Slots)
        {
            await Fresh(name, true);
            if (Action(slot) == null) { Check($"{name}: {slot} is free", _player.Pad.TextFor(slot) == "", "no move on it, and none named"); continue; }
            await Repeat($"{name}: {slot}", slot, 9);
        }
        foreach (var held in new[] { PadSlot.LT, PadSlot.RT, PadSlot.LB })
        {
            await Fresh(name, true);
            foreach (var slot in Slots)
            {
                if (slot == held || Action(slot) == null) continue;
                await Ready();
                if (Action(held) == null) continue;
                foreach (var a in Kit.Actions) if (a.Slot == held) Mixed.Press(a.Name);
                await Frames(20);
                for (int i = 0; i < 90 && !Classes.CanAct; i++) await Frames(1);     // it was a move of its own, not a hold
                if (_player.Pad.TextFor(slot) == "") { Free(); continue; }
                string label = _player.Pad.TextFor(slot), did = await Press(slot);
                Check($"{name}: {held} held, {slot} ({label})", did != "", did);
                Free();
            }
        }

        // In the air and in a slide, for the triggers that work there
        if (Kit.TriggersInMotion)
            foreach (var slot in new[] { PadSlot.LT, PadSlot.RT })
                foreach (bool slide in new[] { false, true })
                    foreach (bool drawn in new[] { false, true })
                    {
                        await Fresh(name, drawn);
                        await Off(slide);
                        string did = await Press(slot, 14);
                        Check($"{name}: {slot} in {(slide ? "a slide" : "the air")}, weapons {(drawn ? "out" : "away")}", did != "", did);
                    }

        // Worn out and empty, a press still says so
        await Fresh(name, true);
        foreach (var slot in Slots)
        {
            if (Action(slot) == null) continue;
            await Ready();
            Classes.Self.Stamina = 0f;
            string did = await Press(slot);
            Check($"{name}: {slot} with no stamina", did != "", did);
        }

        await Fresh(name, true);
        await Tap("shared_lock", 3);
        Check($"{name}: R3 puts weapons away", !Classes.InCombat && Motor.DashAction == "dash", "the buttons are parkour's again");
    }

    private async Task Repeat(string what, PadSlot slot, int times)
    {
        List<string> all = new();
        for (int i = 0; i < times; i++) { await Ready(); all.Add($"{(_player.Pad.TextFor(slot))}: {await Press(slot)}"); }
        int silent = all.FindIndex(d => d.EndsWith(": "));
        Check(what, silent < 0, silent < 0 ? $"{all[0]}; last, {all[^1]}" : $"press {silent + 1} did nothing: {all[silent]}{Kit.Status}");
    }

    // What came of one press, or the reason given for nothing
    private async Task<string> Press(PadSlot slot, int after = 30)
    {
        Watch();
        _aims = Mixed.On && _player.Pad.TextFor(slot) == "Aim";
        if (Classes.Striker.IsBusy) _seen.Add("busy striking");
        // One button can be several of a class's actions
        var names = Kit.Actions.Where(a => a.Slot == slot).Select(a => a.Name).ToList();
        // and the sword's as well
        if (slot switch { PadSlot.X => ClassController.SwingAction, PadSlot.LT => ClassController.SteerAction, PadSlot.B => ClassController.BreakAction, _ => null } is { } blade) names.Add(blade);
        names.ForEach(n => Mixed.Press(n));
        for (int i = 0; i < 8; i++) { await Frames(1); Look(); }
        names.ForEach(n => Mixed.Release(n));
        for (int i = 0; i < after; i++) { await Frames(1); Look(); }
        return Seen();
    }

    private bool _aims;     // the button is the gun's aim, which a shot just before leaves up

    private void Watch()
    {
        _seen.Clear();
        _labels = Slots.ToDictionary(s => s, s => _player.Pad.TextFor(s));
        (_pose, _speed, _status, _raised, _ammo, _reloading) = (Kit.Pose.Kind, _player.Velocity, Status, _player.Weapons.IsRaised, _player.Weapons.Ammo, _player.Weapons.IsReloading);
    }

    private void Look()
    {
        if (Motor.IsRolling || Motor.IsDashing) _seen.Add("dodge");
        if (((_player.Velocity - _speed) with { Y = 0f }).Length() > 3f || _player.Velocity.Y > _speed.Y + 1.5f) _seen.Add("moved");
        if (Classes.Self.Guarding) _seen.Add("guard");
        if (Classes.Sword.IsBusy) _seen.Add("blade");
        if (Kit.Pose.Kind != _pose) _seen.Add("pose");
        if (Kit.As<MonkKit>() != null && Status != _status) _seen.Add("status");
        if (_player.Weapons.IsRaised && (!_raised || _aims)) _seen.Add("aim");
        if (_player.Weapons.Ammo < _ammo) _seen.Add("shot");
        if (_player.Weapons.IsReloading && !_reloading) _seen.Add("reload");
        foreach (var slot in Slots) if (Classes.InCombat && _player.Pad.TextFor(slot) != _labels[slot]) _seen.Add($"now {_player.Pad.TextFor(slot)}");
        if (typeof(ClassController).GetProperty("Notice")?.GetValue(Classes) is string { Length: > 0 } why) _seen.Add($"\"{why}\"");
    }

    private string Seen() => string.Join(", ", _seen.Distinct().Take(4));

    // A new kit with everything full, weapons out or away
    private async Task Fresh(string name, bool drawn)
    {
        Free();
        Mixed.Use(_player, "None");
        Mixed.Use(_player, name);
        if (Kit.As<IHolds>() is { } grappler) grappler.Performed += (clip, _) => _seen.Add(clip);
        Classes.Self.Restore();
        await Place();
        await Frames(20);
        if (drawn) await Tap("shared_lock", 10);
    }

    // Back to the middle of the floor, with weapons as they are
    private async Task Ready()
    {
        await Place();
        Classes.Self.Restore();
        await Frames(8);
        if (!Classes.InCombat) await Tap("shared_lock", 5);
    }

    private async Task Off(bool slide)
    {
        if (!slide) { await Tap("jump", 12); return; }
        _player.Velocity = Vector3.Forward * 8f;
        Mixed.Press("forward");
        Mixed.Press("sprint");
        await Frames(36);     // from a stop, with the slowest of them
        await Tap(Classes.InCombat ? Action(PadSlot.RB) : "slide", 6);
        Check("Slides", Motor.IsSliding, "for the triggers");
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Mixed.Release(a); }
    private async Task Tap(string action, int then) { Mixed.Press(action); await Frames(1); Mixed.Release(action); await Frames(then); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task Place()
    {
        Free();
        _player.Rotation = Vector3.Zero;
        _player.GlobalPosition = Open;
        _player.Velocity = Vector3.Zero;
        Motor.CancelAll();
        await Frames(1);
    }
}
