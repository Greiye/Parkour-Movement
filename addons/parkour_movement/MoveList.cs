using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourMovement;

public sealed record MoveInfo(string Group, string Name, Maneuver? Needs, string How, bool Magic = false, int From = 1, MoveSet Set = MoveSet.Movement);

// Every move with how to do it, for a moves list in a menu. {action} in How stands for the button bound to it.
public static class MoveList
{
    public static readonly MoveInfo[] All =
    {
        new("Ground", "Sprint", null, "Hold {sprint}"),
        new("Ground", "Skid", null, "Let go at a run, or pull straight back to turn round"),
        new("Ground", "Crouch", null, "{slide} while standing or walking"),
        new("Ground", "Prone", null, "Hold {slide}, or {prone}. {slide} rises to a crouch, {jump} stands up"),
        new("Ground", "Lie on your back", null, "{dash} while prone rolls over, and back again. You can aim, shoot and throw from there"),
        new("Ground", "Slide", Maneuver.Slide, "{slide} at a run or faster. It ends lying face up; {jump} out of it stays up"),
        new("Ground", "Slide-hop", Maneuver.Slide, "{jump} out of a slide keeps the speed. {slide} again as you land adds to it"),
        new("Ground", "Landing roll", Maneuver.Roll, "Automatic when landing from a height"),
        new("Ground", "Back and side rolls", Maneuver.Roll, "Automatic when you fall backward or sideways: steer that way in the air"),
        new("Ground", "Beam balance", null, "Walk onto anything narrow and steer against the lean. Standing still is steady", Set: MoveSet.Parkour),
        new("Ground", "Precision jump", Maneuver.PrecisionJump, "{jump} toward a post, rail or beam end"),
        new("Ground", "Dash", Maneuver.Dash, "{dash}, on the ground or once in the air. It adds to the speed you have"),
        new("Ground", "Lunge", Maneuver.Dash, "Hold {dash}. Keep holding to roll out of it"),
        new("Ground", "Lunge or roll to prone", Maneuver.Dash, "Hold {slide} during either"),
        new("Ground", "Second air dash", Maneuver.Dash, "{dash} again before landing", true, 16),
        new("Obstacles", "Step up", null, "Walk or run onto low blocks and stairs"),
        new("Obstacles", "Vault", Maneuver.Vault, "{jump} while running at a low obstacle or a window. Speed and angle pick the style"),
        new("Obstacles", "Mantle", Maneuver.Mantle, "{jump} at a ledge within reach"),
        new("Obstacles", "Ledge grab", Maneuver.LedgeGrab, "{jump} at a higher ledge. Sideways shimmies, {jump} climbs, {slide} drops. The ring shows your grip"),
        new("Obstacles", "Drop to hang", Maneuver.LedgeGrab, "{slide} just before running off an edge"),
        new("Obstacles", "Cat leap", Maneuver.CatLeap, "{jump} while running at a gap too wide to clear. The hands catch the far edge"),
        new("Obstacles", "Zip line", Maneuver.ZipLine, "{jump} at the cable, then climb along it. {slide} slides down, {slide} again lets go, {jump} leaps off"),
        new("Obstacles", "Pipe hang", Maneuver.BarSwing, "{jump} at a pipe along its length. {jump} climbs on top, {slide} on top swings under"),
        new("Obstacles", "Squeeze", null, "Walk into a narrow gap", Set: MoveSet.Parkour),
        new("Obstacles", "Ledge jump", Maneuver.LedgeJump, "{jump} with left or right while hanging, or up to a ledge above"),
        new("Obstacles", "Pole climb", Maneuver.PoleClimb, "{jump} at a pole. Forward climbs, sideways goes round, {slide} slides down"),
        new("Obstacles", "Bar swing", Maneuver.BarSwing, "{jump} at a bar, push with the swing, {jump} lets go"),
        new("Obstacles", "Giant swing", Maneuver.GiantSwing, "Keep pushing with the swing on a bar until it goes right over the top"),
        new("Obstacles", "Flyaway", Maneuver.Flyaway, "{flip} on a bar lets go into a flip: backward off the front of the swing, forward off the back"),
        new("Obstacles", "Release move", Maneuver.ReleaseMove, "{flip} on a bar with another one ahead: a flip across, and the hands catch it"),
        new("Walls", "Run up a wall", Maneuver.WallClimb, "{jump} while running straight at a wall, then hold forward"),
        new("Walls", "Stop at a wall", null, "Automatic at a run. Sprinting, dashing, sliding or flipping into one is a crash"),
        new("Walls", "Cover", null, "With a weapon out, stand still at a wall to lean on it, or at a low one to crouch behind it. Aim to look over"),
        new("Walls", "Limb climbing", null, "When switched on: {jump} at a wall with holds or small ledges to take hold. Push to climb; hold {limb_left_hand}, {limb_right_hand}, {limb_left_leg} or {limb_right_leg} to place one limb. {slide} lets go", Set: MoveSet.Climbing),
        new("Walls", "Tic-tac", Maneuver.TicTac, "{jump} while running at a wall at a slant"),
        new("Walls", "Corner swing", Maneuver.CornerSwing, "{jump} while running along a wall and steering into it, just before its corner"),
        new("Walls", "Wall kick", Maneuver.WallKick, "{jump} in the air against a wall"),
        new("Walls", "Wall run", Maneuver.WallRun, "{jump} beside a wall while running. {jump} again leaps off"),
        new("Walls", "Wall backflip", Maneuver.Backflip, "{flip} facing a wall"),
        new("Walls", "Wall side aerial", Maneuver.SideAerial, "{flip} during a wall run, or beside a wall in the air"),
        new("Walls", "Wallspin", Maneuver.WallSpin, "Free-running on ({freerun}): {jump} while running beside a wall"),
        new("Flips", "Free-running", null, "{freerun} on and off: jumps become stunts", Set: MoveSet.Freerunning),
        new("Flips", "Round-off", Maneuver.RoundOff, "{flip} while running"),
        new("Flips", "Backflip", Maneuver.Backflip, "{flip} while standing. {flip} again on landing chains them"),
        new("Flips", "Side aerial", Maneuver.SideAerial, "{flip} while holding left or right, or {jump} when free-running. Tucked or straight is set in the menu, {slide} as you take off does the other"),
        new("Flips", "Cartwheel", Maneuver.Cartwheel, "{flip} while holding left or right, below agility 10. The menu can pick it at any agility"),
        new("Flips", "One-handed cartwheel", Maneuver.OneHandCartwheel, "The same below agility 14, or free-running. A weapon stays in the other hand"),
        new("Flips", "Front handspring", Maneuver.Handspring, "Free-running on ({freerun}): {flip} while running, also at a low obstacle"),
        new("Flips", "Kong handspring", Maneuver.KongSpring, "{flip} while the hands are on the box in a kong vault"),
        new("Flips", "Webster", Maneuver.Webster, "Free-running on ({freerun}): {jump} at a full sprint, off one leg"),
        new("Flips", "Layout", Maneuver.Layout, "Hold {flip} through a front flip or backflip: the body goes straight"),
        new("Flips", "Twist", Maneuver.Twist, "Hold {flip} and push left or right as the flip rises"),
        new("Flips", "Kip-up", Maneuver.KipUp, "{jump} while lying on your back, after a fall or by choice"),
        new("Flips", "Handstand", Maneuver.Handstand, "{flip} while crouched, on the ground or a rail, or while hanging from a ledge. Steer to walk, {slide} comes down, {jump} goes on over"),
        new("Flips", "Front flip", Maneuver.FrontFlip, "Free-running on ({freerun}): {jump} while running"),
        new("Flips", "Vault flip", Maneuver.FrontFlip, "Free-running on ({freerun}): {jump} at a low obstacle. At an angle it is a spin"),
        new("Falling", "Ragdoll", null, "Hold {ragdoll} to go limp, let go to recover"),
        new("Falling", "Reach and grab", null, "While limp, hold {limb_left_hand}, {limb_right_hand}, {limb_left_leg} or {limb_right_leg} for one limb: it goes where you look and steer. Hands hold on to what they touch, {slide} pulls up"),
        new("Falling", "Tuck, spread, reach", null, "While limp: {slide} tucks, {jump} spreads out, a direction reaches out"),
    };

    // Whether this game's move sets include it
    public static bool Included(MoveInfo move, ParkourMotor motor) => move.Needs is { } needs ? motor.Allows(needs) : motor.Allows(move.Set);

    // Lowest rating that has the move
    public static int UnlocksAt(MoveInfo move)
    {
        for (int r = move.From; r <= AgilityTable.Max; r++)
            if (move.Needs is not { } needs || AgilityTable.Get(r).Has(needs)) return r;
        return AgilityTable.Max;
    }

    public static string HowTo(MoveInfo move, bool gamepad)
    {
        string text = move.How;
        if (ButtonFor("prone", gamepad) == "(not bound)") text = text.Replace(", or {prone}", "");
        return Fill(text, gamepad);
    }

    // Button names only change when the bindings do (ButtonMap.Version) or the pad
    // style flips, but the pad panel and HUD ask every frame: ActionGetEvents plus
    // LINQ per row was ~12 KB/frame. Cache by (text/action, pad, version, style).
    private static readonly Dictionary<(string, bool, int, bool), string> _filled = new();
    private static readonly Dictionary<(string, bool, int, bool), string> _buttons = new();

    // Puts button names in place of {action}
    public static string Fill(string text, bool gamepad)
    {
        var key = (text, gamepad, ButtonMap.Version, PadButtons.NintendoStyle);
        if (_filled.TryGetValue(key, out string done)) return done;
        string filled = text;
        foreach (string action in Actions(text)) filled = filled.Replace("{" + action + "}", ButtonFor(action, gamepad));
        if (_filled.Count > 256) _filled.Clear();
        return _filled[key] = filled;
    }

    private static IEnumerable<string> Actions(string text) => text.Split('{').Skip(1).Select(s => s[..s.IndexOf('}')]).Distinct();

    // The button currently bound to an action, so rebinding shows up in the list
    public static string ButtonFor(string action, bool gamepad)
    {
        var key = (action, gamepad, ButtonMap.Version, PadButtons.NintendoStyle);
        if (_buttons.TryGetValue(key, out string name)) return name;
        bool None() => InputMap.HasAction(action) && ButtonMap.Of(action, gamepad).Length == 0;
        if (gamepad && action == "sprint" && None() && InputMap.HasAction("sprint_toggle")) action = "sprint_toggle";
        // A gamepad steps through the weapons with one button
        if (gamepad && action is ("pistol" or "knife" or "hammer") && None() && InputMap.HasAction("weapon_next")) action = "weapon_next";
        var events = ButtonMap.Of(action, gamepad);
        name = events.Length > 0 ? ButtonMap.Name(events[0]) : "(not bound)";
        if (_buttons.Count > 256) _buttons.Clear();
        return _buttons[key] = name;
    }
}
