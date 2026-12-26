using System;
using Godot;

// How the demo is played. Debug: every stat but agility at its top, health and stamina that stay full, and weapons and kits without end.
// Normal: a person's own stats, and what is carried runs out. Test scenes start in normal, everything else in debug.
public static class GameMode
{
    public static event Action Changed;

    public static bool Debug { get => _debug; set { if (_debug == value) return; _debug = value; Changed?.Invoke(); } }
    private static bool _debug = true;

    // Among townspeople: no bars for fighting
    public static bool InCity { get; set; }

    public static void StartIn(Node scene) => _debug = scene?.SceneFilePath.StartsWith("res://tests/") != true;
}
