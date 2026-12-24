using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// Runs a class's own tests on it as a mix, with its skills on other buttons: godot ... tests/all_classes_test.tscn -- --mixed
public static class Mixed
{
    public static readonly bool On = OS.GetCmdlineUserArgs().Contains("--mixed");
    private static DemoPlayer _player;

    public static void Use(DemoPlayer player, string name)
    {
        _player = player;
        player.UseClass(name);
        if (!On || player.Loadout is not { } loadout) return;
        foreach (var (a, b) in new[] { (PadSlot.X, PadSlot.Y), (PadSlot.Y, PadSlot.B), (PadSlot.B, PadSlot.LB), (PadSlot.LT, PadSlot.RT) })
            if (loadout.Skills.GetValueOrDefault(b) is { } skill) loadout.Put(a, skill);
        player.UseLoadout(loadout);
    }

    // The button a class's action is on now
    private static string Key(string action)
    {
        if (_player?.Classes.Kit is not MixKit mix) return action;
        PadSlot? verb = action switch { ClassController.SteerAction => PadSlot.LT, ClassController.SwingAction => PadSlot.X, ClassController.BreakAction => PadSlot.B, _ => null };
        if (verb is { } own) return mix.SwordOn(own) is { } on && on != own ? mix.ActionOn(on) : action;
        foreach (var kit in mix.Kits)
            if (kit.Actions.Where(a => a.Name == action).Select(a => (PadSlot?)a.Slot).FirstOrDefault() is { } home)
                return _player.Loadout.Skills.Where(s => s.Value.Class == kit.Definition.Name && s.Value.Home == home).Select(s => mix.ActionOn(s.Key)).FirstOrDefault() ?? action;
        return action;
    }

    // What the pad says on the button that a class's own button has moved to
    public static string TextFor(PadSlot home)
        => _player.Pad.TextFor(On && _player.Loadout is { } l ? l.Skills.First(s => s.Value.Class == l.Class && s.Value.Home == home).Key : home);

    public static void Press(string action, float strength = 1f) => Input.ActionPress(Key(action), strength);
    public static void Release(string action) => Input.ActionRelease(Key(action));
}
