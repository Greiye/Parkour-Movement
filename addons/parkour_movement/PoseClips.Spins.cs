using Godot;

namespace ParkourMovement;

// Kicks out of a full turn, and a boxer's work low down.
public static partial class PoseClips
{
    private static readonly Pose Fighting = new(0f, new(12, 6, 22), new(-12, 6, 20, 15), Guard, Guard) { Bend = 4 };

    // Round by the right shoulder, the heel driven straight back at whoever is there as the back comes to them
    private static readonly Pose[] SpinBackKick =
    [
        Fighting,
        new(0.14f, new(14, 6, 26), new(0, 6, 30, 20), Guard, Guard) { Bend = 8, Twist = -28, Yaw = -70, Hips = new(0f, -0.05f, 0f) },
        new(0.3f, new(18, 4, 24), new(62, 4, 112), Guard, Guard) { Bend = 12, Twist = -30, Pitch = 12, Yaw = -150, Hips = new(0f, -0.04f, 0f) },
        new(0.45f, new(52, 2, 12), new(-40, 2, 4, -15), Tucked, Back) { Bend = -6, Twist = -34, Pitch = 52, Yaw = -184 },
        new(0.6f, new(26, 4, 18), new(44, 4, 95), Guard, Guard) { Bend = 8, Twist = -16, Pitch = 18, Yaw = -235 },
        new(0.8f, new(10, 6, 24), new(20, 8, 45), Guard, Guard) { Bend = 8, Yaw = -325, Hips = new(0f, -0.04f, 0f) },
        Fighting with { At = 1f, Yaw = -360 },
    ];

    // The same way round, the leg straight out at head height and the heel dragged through
    private static readonly Pose[] SpinHookKick =
    [
        Fighting,
        new(0.15f, new(14, 6, 26), new(0, 8, 30, 20), Guard, Guard) { Bend = 8, Twist = -30, Yaw = -80, Hips = new(0f, -0.05f, 0f) },
        new(0.31f, new(4, 14, 16), new(28, 46, 70), Guard, Loose) { Twist = -25, Side = 16, Roll = 12, Yaw = -185 },
        new(0.45f, new(0, 38, 8), new(4, 86, 5, 20), Tucked, Back) { Side = 26, Roll = 38, Yaw = -272 },
        new(0.57f, new(0, 32, 12), new(-14, 70, 84, 20), Tucked, Loose) { Side = 22, Roll = 30, Yaw = -325 },
        new(0.78f, new(8, 8, 22), new(20, 20, 60), Guard, Guard) { Side = 6, Roll = 6, Yaw = -352, Hips = new(0f, -0.04f, 0f) },
        Fighting with { At = 1f, Yaw = -360 },
    ];

    // Turned away, up off the right foot behind the left knee, and the right leg comes round in the air
    private static readonly Pose[] TornadoKick =
    [
        Fighting,
        new(0.15f, new(16, 6, 34), new(32, 8, 40), Loose, Guard) { Bend = 12, Twist = 24, Yaw = 85, Hips = new(0f, -0.1f, 0f) },
        new(0.3f, new(92, 12, 98), new(6, 6, 24, 25), Fore, Loose) { Bend = 4, Twist = 22, Yaw = 195, Hips = new(0f, 0.04f, 0f) },
        new(0.42f, new(70, 14, 96, 15), new(52, 34, 100), Loose, Wide) { Side = 12, Twist = 18, Roll = 10, Yaw = 295, Hips = new(0f, 0.24f, 0f) },
        new(0.54f, new(8, 10, 70, 25), new(80, 52, 6, 25), Guard, Back) { Side = 28, Twist = 26, Roll = 18, Yaw = 386, Hips = new(0f, 0.26f, 0f) },
        new(0.7f, new(4, 6, 28), new(58, 24, 85), Guard, Wide) { Side = 8, Twist = 18, Yaw = 392, Hips = new(0f, 0.08f, 0f) },
        new(0.85f, new(26, 8, 52), new(24, 8, 48), Loose, Loose) { Bend = 14, Yaw = 372, Hips = new(0f, -0.12f, 0f) },
        Fighting with { At = 1f, Yaw = 360 },
    ];

    // Wound up with the back turned, then a turn and a half, laid back in the air with the legs apart
    private static readonly Pose[] Kick540 =
    [
        Fighting,
        new(0.1f, new(24, 6, 48), new(18, 8, 44), Back, Fore) { Bend = 16, Twist = -24, Yaw = -90, Hips = new(0f, -0.12f, 0f) },
        new(0.2f, new(30, 8, 62), new(40, 10, 74), Back, Back) { Bend = 24, Twist = -20, Yaw = -180, Hips = new(0f, -0.24f, 0f) },
        new(0.29f, new(84, 14, 78), new(-6, 8, 18, 30), Up, Wide) { Bend = -4, Twist = 24, Yaw = -70, Hips = new(0f, 0.1f, 0f) },
        new(0.37f, new(96, 18, 80), new(16, 14, 60, 25), Wide, Wide) { Bend = -10, Side = 14, Roll = 14, Yaw = 50, Hips = new(0f, 0.36f, 0f) },
        new(0.44f, new(82, 22, 92, 20), new(34, 24, 100, 20), Wide, Loose) { Side = 22, Roll = 26, Pitch = -10, Yaw = 175, Hips = new(0f, 0.5f, 0f) },
        new(0.5f, new(62, 22, 104, 20), new(58, 40, 80, 20), Loose, Wide) { Side = 26, Roll = 32, Pitch = -12, Yaw = 290, Hips = new(0f, 0.54f, 0f) },
        new(0.56f, new(20, 22, 98, 25), new(84, 60, 4, 25), Loose, Back) { Side = 30, Twist = 22, Roll = 32, Pitch = -12, Yaw = 384, Hips = new(0f, 0.5f, 0f) },
        new(0.7f, new(24, 10, 60, 20), new(50, 24, 48), Wide, Wide) { Side = 8, Roll = 8, Yaw = 396, Hips = new(0f, 0.2f, 0f) },
        new(0.84f, new(44, 10, 84), new(40, 10, 78), Wide, Wide) { Bend = 24, Yaw = 374, Hips = new(0f, -0.24f, 0f) },
        Fighting with { At = 1f, Yaw = 360 },
    ];

    private static readonly Arm ToBody = A(0.12f, -0.55f, 0.85f, 0f, -0.3f, 1f), HookLow = A(0.75f, -0.55f, 0.35f, -0.7f, -0.25f, 0.75f), Dug = A(0.35f, -0.6f, 0.75f, -0.75f, -0.05f, 0.7f), Raised = A(0.45f, 0.3f, 0.85f, -0.6f, 0.85f, 0.25f);

    // Down behind the right hand, to the ribs. Lands at about 0.35, as do the next two
    private static readonly Pose[] BodyStraight =
    [
        Fighting,
        new(0.15f, new(40, 8, 66), new(20, 10, 62, 10), Guard, Tucked) { Bend = 14, Twist = -16, Hips = new(0f, -0.17f, 0f) },
        new(0.35f, new(62, 8, 82), new(2, 10, 60, 25), Guard, ToBody) { Bend = 26, Twist = 36, Nod = -16, Hips = new(0f, -0.27f, 0.1f) },
        new(0.6f, new(40, 8, 62), new(16, 10, 58, 12), Guard, Guard) { Bend = 18, Twist = 10, Hips = new(0f, -0.16f, 0.04f) },
        Fighting with { At = 1f },
    ];

    // The left dug in under the elbow
    private static readonly Pose[] BodyHook =
    [
        Fighting,
        new(0.17f, new(50, 10, 76), new(22, 10, 62, 10), HookLow, Guard) { Bend = 20, Twist = 30, Side = 16, Hips = new(0.05f, -0.22f, 0f) },
        new(0.35f, new(44, 8, 70), new(24, 10, 66, 10), Dug, Guard) { Bend = 20, Twist = -38, Side = 8, Nod = -10, Hips = new(0f, -0.2f, 0.06f) },
        new(0.6f, new(30, 8, 48), new(8, 10, 44, 12), Guard, Guard) { Bend = 14, Twist = -14, Hips = new(0f, -0.1f, 0.03f) },
        Fighting with { At = 1f },
    ];

    // Half thrown, and back again
    private static readonly Pose[] Feint =
    [
        Fighting,
        new(0.3f, new(22, 6, 38), new(-14, 6, 26, 20), Guard, A(0.25f, -0.4f, 0.9f, -0.2f, 0.25f, 1f)) { Bend = 9, Twist = 22, Side = 4, Hips = new(0f, -0.05f, 0.06f) },
        Fighting with { At = 1f },
    ];

    // Knees bent, under whatever is coming and up on the other side of it, from the right to the left
    private static readonly Pose[] RollUnder =
    [
        Fighting,
        new(0.2f, new(48, 12, 80), new(42, 14, 78), Guard, Guard) { Bend = 28, Side = -28, Twist = -16, Nod = -16, Hips = new(-0.22f, -0.28f, 0f) },
        new(0.45f, new(78, 14, 122), new(72, 14, 118), Guard, Guard) { Bend = 58, Side = -4, Nod = -40, Hips = new(-0.02f, -0.54f, 0.04f) },
        new(0.7f, new(48, 14, 80), new(46, 12, 82), Guard, Guard) { Bend = 30, Side = 28, Twist = 24, Nod = -18, Hips = new(0.24f, -0.3f, 0.02f) },
        Fighting with { At = 1f },
    ];

    // Up out of the roll behind the right fist
    private static readonly Pose[] RisingHook =
    [
        new(0f, new(50, 14, 84), new(48, 12, 86), Guard, HookLow) { Bend = 30, Side = -14, Twist = -30, Nod = -12, Hips = new(-0.1f, -0.3f, 0f) },
        new(0.36f, new(-4, 8, 8), new(-16, 8, 12, 32), Guard, Raised) { Bend = -8, Twist = 42, Nod = 6, Hips = new(0f, 0.03f, 0.06f) },
        new(0.6f, new(6, 6, 16), new(-12, 6, 18, 18), Guard, Guard) { Twist = 24 },
        Fighting with { At = 1f },
    ];

    // Leaning on each other, chests together
    private static readonly Arm Over = A(0.35f, 0f, 0.9f, -0.55f, 0.1f, 0.75f);
    private static readonly Pose[] TieUp =
    [
        new(0f, new(24, 10, 34), new(-6, 10, 24, 12), Over, Over) { Bend = 20, Nod = 12, Side = 5, Hips = new(0f, -0.09f, 0f) },
        new(0.5f, new(18, 10, 28), new(2, 10, 28, 10), Over, Over) { Bend = 26, Nod = 16, Side = -4, Hips = new(0.03f, -0.1f, 0f) },
        new(1f, new(24, 10, 34), new(-6, 10, 24, 12), Over, Over) { Bend = 20, Nod = 12, Side = 5, Hips = new(0f, -0.09f, 0f) },
    ];

    // Both arms out for them, whether or not they are there
    private static readonly Pose[] ReachIn =
    [
        Fighting,
        new(0.35f, new(34, 8, 42), new(-14, 8, 24, 20), Over, Over) { Bend = 22, Hips = new(0f, -0.1f, 0.1f) },
        new(0.55f, new(30, 8, 38), new(-10, 8, 22, 18), Over, Over) { Bend = 20, Hips = new(0f, -0.09f, 0.08f) },
        Fighting with { At = 1f },
    ];

    private static readonly (string Name, Pose[] Poses, bool Sides, bool Loop)[] Spins =
    [
        ("spin_back_kick", SpinBackKick, false, false), ("spin_hook_kick", SpinHookKick, false, false), ("tornado_kick", TornadoKick, false, false), ("kick_540", Kick540, false, false),
        ("body_straight", BodyStraight, true, false), ("body_hook", BodyHook, false, false), ("feint", Feint, true, false), ("roll_under", RollUnder, true, false),
        ("rising_hook", RisingHook, true, false), ("tie_up", TieUp, false, true), ("reach_in", ReachIn, false, false),
    ];
}
