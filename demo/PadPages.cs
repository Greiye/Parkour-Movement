using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The demo's gamepad sheet: moving about, climbing and going limp, the sword, and each class. In the pause menu, and printed as docs/gamepad-sheet.html.
public static class PadPages
{
    public const string PrintedAt = "res://docs/gamepad-sheet.html";

    public static PadPage[] All() => [OnFoot(), Climbing(), Swordplay(), .. DemoPlayer.ClassNames.Select(DemoPlayer.KitNamed).Where(k => k != null).Select(Described)];

    public static string Printed() => PadSheetHtml.Write("Gamepad reference", All(), MoveList.All.Append(PauseMenu.SlowMove).Concat(ParkourWeapons.ParkourWeapons.Moves));

    // The kit is only asked, not used, so it goes again
    private static PadPage Described(ClassKit kit)
    {
        var page = PadSheet.ForClass(kit);
        kit.Discard();
        return page;
    }

    private static PadPage OnFoot()
    {
        var plain = PadLayer.Bound("", "Standing, running or in the air",
            ("forward", "Move: tilt to walk or run"), ("look_up", "Look"), ("jump", "Jump, vault, climb"), ("slide", "Crouch, slide at a run. Hold: prone"),
            ("dash", "Dash. Hold: lunge"), ("freerun", "Next mode: default, parkour, free-running. Pistol out: reload, hold to check the magazine"), ("flip", "Flip: back, round-off, cartwheel or aerial. Crouched: handstand"),
            ("ragdoll", "Hold: go limp"), ("sprint_toggle", "Sprint"), ("camera_view", "Camera view"), ("aim", "Aim. Tap: put a prop down"), ("attack", "Shoot, slash, throw. Empty-handed: pick up what glows, then swing it"),
            ("weapon_next", "Pistol, knives, hammer, none. Hold: weapon wheel, the right stick picks"), ("slowmo", "Slow motion"), ("reset", ButtonMap.Of("reset", true).Any(e => e.IsAction("camera_view")) ? "Hold: start over" : "Start over"), ("pause", "Pause menu"),
            (ClassController.LockAction, "With a class: lock on, draw or put away weapons"), (DemoPlayer.HealAction, "Use a health kit"), (CaptureTool.CaptureTool.RecordAction, "Record"));
        return new("On foot", $"Without a class, or with one before weapons are drawn. A class has no pistol. Its {PadLayout.Name(PadSlot.LT, true)} and {PadLayout.Name(PadSlot.RT, true)} draw its weapons and act at once, and {MoveList.ButtonFor(ClassController.LockAction, true)} draws them or puts them away.",
        [
            plain,
            PadLayer.Bound("Prone", "lying down", ("jump", "Stand up"), ("slide", "Rise to a crouch"), ("dash", "Roll over, face up or down")),
            PadLayer.Bound("Free", "free-running on", ("jump", "Front flip, webster, wallspin"), ("flip", "Handspring at a run")),
        ]);
    }

    private static PadPage Swordplay()
    {
        ClassController.BindSword();
        return new("Sword", $"For any class. While it is out it has {PadLayout.Name(PadSlot.LT, true)} and {PadLayout.Name(PadSlot.X, true)}, and the class keeps the rest.",
        [
            PadLayer.Bound("", "Sword drawn", ("forward", "Move"), ("look_up", "Look"), (ClassController.SwordAction, "Draw the sword, or go back to the class's own weapons"),
                (ClassController.SteerAction, "Hold: steer the blade"), (ClassController.SwingAction, "Swing down from the right")),
            PadLayer.Bound("Steer", "holding {sword_steer}", ("look_up", "Put the blade anywhere. In the way it blocks, moving into a cut it parries, near the hilt it catches"), (ClassController.SwingAction, "Swing from there. In the middle: thrust")),
            PadLayer.Bound("Bound", "blades locked or caught", (ClassController.SwingAction, "Mash: push, or pull free"), (ClassController.BreakAction, "Shove free, or disarm a caught blade")),
        ]);
    }

    private static PadPage Climbing()
    {
        (string, string)[] limbs = [("limb_left_hand", "Left hand"), ("limb_right_hand", "Right hand"), ("limb_left_leg", "Left leg"), ("limb_right_leg", "Right leg")];
        return new("Climbing and limp", "The same for every class. Limb climbing is a switch in the pause menu.",
        [
            PadLayer.Bound("Hang", "on a ledge, bar, pole, pipe or zip line", ("forward", "Shimmy, climb, swing"), ("jump", "Climb up or leap off"), ("slide", "Let go. On a line: slide down, then let go")),
            PadLayer.Bound("Limb", "limb climbing. Hold a limb's button to place it", [("forward", "Climb, or steer the limb"), ("jump", "Spring up"), ("slide", "Let go"), .. limbs]),
            PadLayer.Bound("Limp", "while {ragdoll} is held. Hands grab what they touch", [("forward", "Steer, reach out"), ("jump", "Spread out"), ("slide", "Tuck, or pull up"), ("ragdoll", "Let go to recover"), .. limbs]),
        ]);
    }
}
