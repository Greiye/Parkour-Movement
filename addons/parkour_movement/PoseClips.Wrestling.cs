namespace ParkourMovement;

// Grappling. The takedowns meet the floor at 0.55 of the way through. The held ones only place the limbs: whoever holds the
// body says how it lies.
public static partial class PoseClips
{
    private static readonly Arm Clinch = A(0.3f, -0.45f, 0.85f, -0.35f, -0.35f, 0.9f), Drive = A(0.25f, -0.55f, 0.8f, -0.3f, -0.6f, 0.7f), Cocked = A(0.55f, 0.1f, -0.5f, 0.1f, 0.75f, 0.55f),
        Blow = A(0.05f, -0.45f, 0.9f, -0.05f, -0.75f, 0.7f), Plant = A(0.3f, -0.85f, 0.5f, 0.05f, -1f, 0.2f), Cover = A(0.35f, 0.1f, 0.95f, -0.45f, 0.75f, 0.35f), Offered = A(0.12f, 0.05f, 1f, 0.02f, 0.02f, 1f),
        Lariat = A(1f, 0.1f, 0.15f, 1f, 0.08f, 0.25f), Fling = A(0.7f, 0.75f, 0.3f, 0.4f, 0.95f, 0.2f), Jab = A(0.35f, -0.2f, 0.7f, -0.6f, 0.55f, 0.35f);

    private static readonly Pose Stood = new(1f, new(14, 7, 20), new(6, 8, 14), Down, Down) { Bend = 6, Hips = new(0f, -0.02f, 0f) };

    private static readonly Pose[] Headbutt =
    {
        new(0f, new(20, 8, 26), new(-4, 8, 14), Clinch, Clinch) { Bend = 8, Hips = new(0f, -0.03f, 0f) },
        new(0.25f, new(10, 8, 18), new(-10, 8, 16), Clinch, Clinch) { Bend = -16, Nod = -22 },
        new(0.45f, new(34, 8, 36), new(-20, 8, 16, 14), Clinch, Clinch) { Bend = 34, Nod = 26, Hips = new(0f, -0.08f, 0.08f) },
        new(1f, new(20, 8, 26), new(-4, 8, 14), Clinch, Clinch) { Bend = 8, Hips = new(0f, -0.03f, 0f) },
    };

    // Up with both arms round the waist, then down on one knee through them
    private static readonly Pose[] Spinebuster =
    {
        new(0f, new(48, 14, 75), new(48, 14, 75), Hug, Hug) { Bend = 20, Hips = new(0f, -0.17f, 0f) },
        new(0.25f, new(6, 12, 12, 8), new(6, 12, 12, 8), Hug, Hug) { Bend = -10, Nod = -8 },
        new(0.55f, new(84, 10, 86), new(2, 8, 92, 30), Drive, Drive) { Pitch = 10, Bend = 48, Hips = new(0f, -0.5f, 0.25f) },
        new(0.75f, new(80, 10, 84), new(2, 8, 88, 30), Drive, Drive) { Pitch = 8, Bend = 34, Hips = new(0f, -0.46f, 0.2f) },
        Stood,
    };

    // One arm across their chest, and down flat beside them
    private static readonly Pose[] RockBottom =
    {
        new(0f, new(30, 12, 45), new(20, 12, 35), Down, Lariat) { Bend = 14, Twist = -20, Hips = new(0f, -0.1f, 0f) },
        new(0.25f, new(4, 14, 8, 10), new(-6, 14, 8, 15), Wide, Clinch) { Bend = -12, Twist = 18 },
        new(0.55f, new(2, 14, 12, 40), new(-4, 14, 10, 40), Plant, Blow) { Pitch = 76, Bend = 10, Nod = -14, Hips = new(0f, -0.72f, 0.35f) },
        new(0.75f, new(70, 14, 100, 20), new(20, 12, 70, 30), Plant, Plant) { Pitch = 45, Bend = 22, Nod = -10, Hips = new(0f, -0.52f, 0.15f) },
        Stood,
    };

    // Head under the arm, hips turned in, and round to a seat with it still there
    private static readonly Pose[] Takeover =
    {
        new(0f, new(38, 12, 55), new(24, 12, 45), Clinch, Clinch) { Bend = 24, Hips = new(0f, -0.14f, 0f) },
        new(0.25f, new(48, 14, 70), new(48, 14, 70), Clinch, Hug) { Bend = 44, Twist = 40, Hips = new(0f, -0.24f, 0f) },
        new(0.55f, new(86, 22, 50), new(40, 26, 80), Clinch, Hug) { Pitch = -12, Bend = 46, Twist = 34, Side = -12, Hips = new(0f, -0.74f, 0.1f) },
        new(0.75f, new(88, 14, 100), new(14, 12, 95, 20), Down, Plant) { Bend = 36, Twist = 10, Hips = new(0f, -0.5f, 0.05f) },
        Stood,
    };

    private static readonly Pose[] Snapdown =
    {
        new(0f, new(24, 10, 34), new(10, 10, 26), Clinch, Clinch) { Bend = 14, Hips = new(0f, -0.07f, 0f) },
        new(0.2f, new(8, 10, 14), new(-6, 10, 14, 10), Clinch, Clinch) { Bend = -4 },
        new(0.55f, new(56, 16, 78), new(20, 14, 62, 10), Drive, Drive) { Bend = 58, Nod = -16, Hips = new(0f, -0.28f, -0.2f) },
        new(0.72f, new(50, 16, 70), new(18, 14, 56, 10), Down, Down) { Bend = 40, Hips = new(0f, -0.22f, -0.16f) },
        Stood,
    };

    // Shoulder first, off the back foot
    private static readonly Pose[] Tackle =
    {
        new(0f, new(52, 8, 60), new(-18, 8, 24, 25), Reach, Reach) { Pitch = 12, Bend = 28, Nod = -20, Hips = new(0f, -0.14f, 0f) },
        new(0.3f, new(20, 10, 40, 20), new(-14, 10, 20, 35), Hug, Hug) { Pitch = 44, Bend = 18, Nod = -30, Hips = new(0f, -0.3f, 0.25f) },
        new(0.55f, new(40, 26, 96, 30), new(36, 26, 92, 30), Hug, Hug) { Pitch = 40, Bend = 24, Nod = -20, Hips = new(0f, -0.52f, 0.35f) },
        new(0.8f, new(80, 14, 90), new(16, 12, 88, 20), Plant, Plant) { Bend = 30, Hips = new(0f, -0.46f, 0.1f) },
        Stood,
    };

    // Head down, right shoulder in front, three hard steps
    private static readonly Pose[] ShoulderRush =
    {
        new(0f, new(40, 8, 50), new(-16, 8, 26, 25), Tucked, Tucked) { Pitch = 8, Bend = 22, Twist = 30, Hips = new(0f, -0.1f, 0f) },
        new(0.2f, new(-22, 8, 24, 30), new(66, 8, 86), Tucked, Tucked) { Pitch = 20, Bend = 30, Twist = 44, Nod = -18, Hips = new(0f, -0.16f, 0.05f) },
        new(0.42f, new(66, 8, 86), new(-22, 8, 24, 30), Tucked, Tucked) { Pitch = 20, Bend = 30, Twist = 44, Nod = -18, Hips = new(0f, -0.16f, 0.05f) },
        new(0.64f, new(-22, 8, 24, 30), new(66, 8, 86), Tucked, Tucked) { Pitch = 20, Bend = 28, Twist = 48, Nod = -18, Hips = new(0f, -0.15f, 0.05f) },
        new(0.8f, new(46, 10, 58), new(-14, 8, 26, 20), Fore, Back) { Pitch = 8, Bend = 16, Twist = 10, Hips = new(0f, -0.12f, 0f) },
        Stood,
    };

    private static readonly Pose[] AnklePick =
    {
        new(0f, new(34, 10, 48), new(10, 10, 34), Fore, Fore) { Bend = 20, Hips = new(0f, -0.12f, 0f) },
        new(0.3f, new(88, 12, 96), new(4, 10, 94, 30), Shins, Shins) { Bend = 62, Nod = -20, Hips = new(0f, -0.5f, 0.18f) },
        new(0.6f, new(60, 12, 78), new(24, 12, 66), Clinch, Clinch) { Bend = 34, Hips = new(0f, -0.26f, 0f) },
        new(1f, new(30, 12, 40), new(22, 12, 34), Clinch, Clinch) { Bend = 10, Hips = new(0f, -0.08f, 0f) },
    };

    // Leaning away from the weight, a foot after the other
    private static readonly Pose[] SwingRound =
    {
        new(0f, new(40, 20, 52), new(26, 20, 40), Clinch, Clinch) { Pitch = -12, Bend = -6, Hips = new(0f, -0.14f, -0.1f) },
        new(0.5f, new(26, 20, 40), new(40, 20, 52), Clinch, Clinch) { Pitch = -12, Bend = -6, Hips = new(0f, -0.14f, -0.1f) },
        new(1f, new(40, 20, 52), new(26, 20, 40), Clinch, Clinch) { Pitch = -12, Bend = -6, Hips = new(0f, -0.14f, -0.1f) },
    };

    // The arm out stiff at neck height and the chest turning through
    private static readonly Pose[] Clothesline =
    {
        new(0f, new(46, 6, 60), new(-18, 6, 26, 25), Fore, Lariat) { Bend = 8, Twist = -28 },
        new(0.24f, new(-14, 6, 20, 20), new(42, 6, 40), Back, Lariat) { Bend = 12, Twist = 18, Hips = new(0f, -0.05f, 0f) },
        new(0.5f, new(40, 8, 48), new(-14, 8, 20, 20), Back, A(0.2f, 0.05f, 1f, -0.7f, 0f, 0.7f)) { Bend = 16, Twist = 46, Hips = new(0f, -0.07f, 0f) },
        Stood,
    };

    // Both feet out at chest height, down on the back, and up
    private static readonly Pose[] Dropkick =
    {
        new(0f, new(50, 6, 84), new(20, 6, 60, 20), Fore, Fore) { Bend = 18, Hips = new(0f, -0.12f, 0f) },
        new(0.12f, new(110, 6, 118), new(110, 6, 118), Wide, Wide) { Pitch = -40, Bend = 26, Hips = new(0f, 0.12f, 0f) },
        new(0.25f, new(14, 5, 18, -10), new(14, 5, 18, -10), Wide, Wide) { Pitch = -84, Bend = 14, Nod = 24, Hips = new(0f, 0.12f, 0.2f) },
        new(0.45f, new(30, 10, 40), new(24, 10, 36), Wide, Wide) { Pitch = -86, Bend = 16, Nod = 30, Hips = new(0f, -0.78f, 0f) },
        new(0.7f, new(98, 14, 110), new(60, 14, 100), Plant, Plant) { Pitch = -30, Bend = 40, Hips = new(0f, -0.7f, 0f) },
        new(0.88f, new(90, 12, 108), new(50, 12, 92), Fore, Down) { Pitch = 6, Bend = 30, Hips = new(0f, -0.38f, 0f) },
        Stood,
    };

    private static readonly Pose[] ElbowDrop =
    {
        new(0f, new(30, 10, 50), new(-10, 8, 30, 20), Up, Jab) { Bend = 4 },
        new(0.2f, new(10, 14, 30, 30), new(-8, 12, 40, 30), Fling, Jab) { Pitch = 58, Bend = -8, Nod = -18 },
        new(1f, new(8, 14, 26, 30), new(-6, 12, 34, 30), Fling, Jab) { Pitch = 72, Bend = -4, Nod = -18 },
    };

    private static readonly Pose[] ElbowLand =
    {
        new(0f, new(8, 14, 20, 40), new(-4, 12, 26, 40), Wide, Jab) { Pitch = 80, Bend = 2, Nod = -10, Hips = new(0f, -0.74f, 0.1f) },
        new(0.35f, new(12, 14, 40, 35), new(0, 12, 34, 35), Plant, Jab) { Pitch = 74, Bend = 6, Nod = -14, Hips = new(0f, -0.7f, 0.05f) },
        new(0.7f, new(84, 12, 96), new(10, 10, 88, 25), Plant, Plant) { Pitch = 14, Bend = 34, Hips = new(0f, -0.46f, 0f) },
        Stood,
    };

    private static readonly Pose[] Taunt =
    {
        new(0f, new(10, 8, 16), new(4, 8, 12), Down, Down) { Bend = 4 },
        new(0.25f, new(8, 16, 12), new(8, 16, 12), Fling, Fling) { Bend = -14, Nod = -14 },
        new(0.6f, new(8, 16, 12), new(8, 16, 12), A(1f, 0.05f, 0.35f, 0.3f, 0.75f, 0.6f), A(1f, 0.05f, 0.35f, 0.3f, 0.75f, 0.6f)) { Bend = -8, Nod = -4 },
        Stood,
    };

    // Astride, knees either side of the ribs
    private static readonly Leg Astride = new(48, 34, 124, 30), Kneel = new(24, 12, 112, 30);
    private static Pose[] Still(Pose pose) => [pose with { At = 0f }, pose with { At = 0.5f, Bend = pose.Bend + 4f }, pose with { At = 1f }];
    private static readonly Pose
        OnChest = new(0f, Astride, Astride, Guard, Guard) { Bend = 20, Hips = new(0f, -0.5f, 0f) },
        AtSide = new(0f, new(40, 22, 118, 30), new(30, 22, 112, 30), Plant, Plant) { Pitch = 34, Bend = 34, Nod = -24, Hips = new(0f, -0.56f, 0.05f) },
        InLegs = new(0f, Kneel, Kneel, Plant, Plant) { Pitch = 14, Bend = 28, Nod = -14, Hips = new(0f, -0.48f, 0f) },
        OnBack = new(0f, Astride, Astride, Drive, Drive) { Pitch = 10, Bend = 30, Nod = -10, Hips = new(0f, -0.52f, 0f) };

    private static readonly Pose[] GroundPunch =
    {
        OnChest,
        new(0.22f, Astride, Astride, Guard, Cocked) { Bend = 8, Twist = -32, Hips = new(0f, -0.47f, 0f) },
        new(0.42f, Astride, Astride, Guard, Blow) { Bend = 46, Twist = 28, Hips = new(0f, -0.5f, 0.05f) },
        OnChest with { At = 1f },
    };

    private static readonly Pose[] GroundElbow =
    {
        OnChest,
        new(0.3f, Astride, Astride, Guard, A(0.5f, 0.95f, 0.1f, -0.2f, 0.3f, -0.8f)) { Bend = -6, Twist = -24, Hips = new(0f, -0.44f, 0f) },
        new(0.44f, Astride, Astride, Plant, A(0.1f, -0.25f, 1f, -0.4f, 0.8f, -0.3f)) { Bend = 66, Twist = 24, Hips = new(0f, -0.52f, 0.08f) },
        OnChest with { At = 1f },
    };

    private static readonly Pose
        HeadHeld = new(0f, new(76, 12, 34), new(64, 12, 26), Clinch, Clinch) { Pitch = 46, Bend = 46, Nod = -6, Hips = new(0f, -0.08f, -0.3f) },
        WristsHeld = new(0f, new(30, 10, 40), new(-8, 10, 18, 10), Offered, Offered) { Bend = 12, Nod = -8, Hips = new(0f, -0.08f, -0.05f) },
        AnklesHeld = new(0f, new(4, 5, 4, 20), new(4, 5, 4, 20), Fling, Fling) { Bend = -4, Nod = 6 },
        LimpHeld = new(0f, new(24, 12, 34, 20), new(14, 12, 24, 20), Wide, Wide) { Bend = 8, Nod = 8 },
        OnGuard = new(0f, new(50, 24, 92, 10), new(44, 24, 88, 10), Cover, Cover) { Bend = 8, Nod = 16 },
        OnFront = new(0f, new(16, 16, 40, 30), new(6, 12, 12, 40), Cover, Cover) { Bend = 4, Nod = -8 },
        Beaten = new(0f, new(4, 10, 92, 35), new(4, 10, 92, 35), A(0.6f, 0.5f, 0.4f, 0f, 1f, 0.05f), A(0.6f, 0.5f, 0.4f, 0f, 1f, 0.05f)) { Bend = 14, Nod = 18, Hips = new(0f, -0.46f, 0f) };

    // Pulled along by the shirt, feet hurrying to stay under
    private static readonly Pose[] Stumble =
    {
        new(0f, new(46, 12, 40), new(-14, 10, 34, 20), Offered, Clinch) { Bend = 14, Twist = 10, Nod = -10, Hips = new(0f, -0.09f, 0f) },
        new(0.25f, new(12, 14, 20), new(24, 14, 74, 10), Clinch, Offered) { Bend = 20, Twist = 2, Side = 6, Hips = new(0f, -0.04f, 0f) },
        new(0.5f, new(-14, 10, 34, 20), new(46, 12, 40), Clinch, Offered) { Bend = 14, Twist = -10, Nod = -10, Hips = new(0f, -0.09f, 0f) },
        new(0.75f, new(24, 14, 74, 10), new(12, 14, 20), Offered, Clinch) { Bend = 20, Twist = -2, Side = -6, Hips = new(0f, -0.04f, 0f) },
        new(1f, new(46, 12, 40), new(-14, 10, 34, 20), Offered, Clinch) { Bend = 14, Twist = 10, Nod = -10, Hips = new(0f, -0.09f, 0f) },
    };

    // By the scruff: drawn back, then down with the whole weight behind the arm
    private static readonly Pose[] FaceSmash =
    {
        new(0f, new(24, 10, 34), new(8, 10, 22), Clinch, Clinch) { Bend = 10, Hips = new(0f, -0.06f, 0f) },
        new(0.2f, new(6, 10, 12), new(-8, 10, 16, 12), Clinch, A(0.35f, 0.25f, 0.6f, 0f, 0.3f, 0.95f)) { Bend = -14, Twist = -16 },
        new(0.385f, new(48, 10, 60), new(-6, 10, 30, 20), Drive, Blow) { Bend = 46, Twist = 14, Nod = -10, Hips = new(0f, -0.17f, 0.1f) },
        new(0.62f, new(44, 10, 56), new(-4, 10, 28, 20), Drive, Blow) { Bend = 38, Twist = 8, Nod = -8, Hips = new(0f, -0.15f, 0.08f) },
        Stood,
    };

    // Short, from the hip, with the other hand still in the collar
    private static readonly Pose[] GutPunch =
    {
        new(0f, new(20, 10, 28), new(-6, 10, 20, 12), Clinch, Fore) { Bend = 8, Hips = new(0f, -0.05f, 0f) },
        new(0.2f, new(24, 10, 34), new(-4, 10, 24, 12), Clinch, A(0.4f, -0.6f, -0.65f, 0.05f, 0.1f, 1f)) { Bend = 10, Twist = -30, Hips = new(0f, -0.08f, 0f) },
        new(0.42f, new(30, 10, 40), new(-10, 10, 22, 20), Clinch, A(0.1f, -0.65f, 0.75f, -0.1f, 0.15f, 1f)) { Bend = 18, Twist = 30, Hips = new(0f, -0.09f, 0.07f) },
        new(1f, new(20, 10, 28), new(-6, 10, 20, 12), Clinch, Fore) { Bend = 8, Hips = new(0f, -0.05f, 0f) },
    };

    // Both arms up under the thighs, then everything down in front. The floor is at 0.55
    private static readonly Pose[] Powerbomb =
    {
        new(0f, new(16, 14, 24), new(16, 14, 24), Up, Up) { Bend = -4 },
        new(0.22f, new(14, 16, 22), new(14, 16, 22), A(0.5f, 0.45f, 0.7f, -0.2f, 0.9f, -0.2f), A(0.5f, 0.45f, 0.7f, -0.2f, 0.9f, -0.2f)) { Bend = -10, Nod = -12, Hips = new(0f, -0.04f, 0f) },
        new(0.34f, new(4, 16, 10, 20), new(4, 16, 10, 20), A(0.45f, 0.7f, 0.55f, -0.1f, 0.8f, 0.5f), A(0.45f, 0.7f, 0.55f, -0.1f, 0.8f, 0.5f)) { Bend = -16, Nod = -10, Hips = new(0f, 0.02f, 0f) },
        new(0.55f, new(74, 20, 92), new(74, 20, 92), Drive, Drive) { Bend = 52, Nod = -18, Hips = new(0f, -0.4f, -0.12f) },
        new(0.75f, new(66, 20, 84), new(66, 20, 84), Drive, Drive) { Bend = 40, Nod = -12, Hips = new(0f, -0.34f, -0.1f) },
        Stood,
    };

    private static readonly Pose
        OnToes = new(0f, new(4, 6, 8, 35), new(-2, 6, 6, 35), Cover, Cover) { Bend = -6, Nod = -10 },
        Hanging = new(0f, new(28, 12, 50, 25), new(-8, 10, 40, 30), Offered, Offered) { Bend = 12, Nod = 14 },
        AsShield = new(0f, new(20, 12, 26), new(2, 12, 18, 10), Fling, Wide) { Bend = -10, Nod = -14, Hips = new(0f, -0.05f, 0f) },
        Doubled = new(0f, new(12, 10, 16), new(-4, 10, 12), Wide, Wide) { Pitch = 0, Bend = 84, Nod = -8, Hips = new(0f, -0.06f, -0.1f) },
        OnShoulders = new(0f, new(86, 26, 70), new(86, 26, 70), Wide, Wide) { Bend = 10, Nod = 14 };

    // Kicking and turning under someone
    private static Pose[] Struggle(Pose pose, float by) =>
    [
        pose, pose with { At = 0.25f, Twist = by, Side = by * 0.5f, Left = pose.Left with { Flex = pose.Left.Flex + by } }, pose with { At = 0.5f, Bend = pose.Bend + by * 0.5f },
        pose with { At = 0.75f, Twist = -by, Side = -by * 0.5f, Right = pose.Right with { Flex = pose.Right.Flex + by } }, pose with { At = 1f },
    ];

    private static readonly (string Name, Pose[] Poses, bool Sides, bool Loop)[] Wrestling =
    [
        ("headbutt", Headbutt, false, false), ("spinebuster", Spinebuster, false, false), ("rock_bottom", RockBottom, false, false), ("takeover", Takeover, false, false),
        ("snapdown", Snapdown, false, false), ("tackle", Tackle, false, false), ("shoulder_rush", ShoulderRush, false, false), ("ankle_pick", AnklePick, false, false), ("swing_round", SwingRound, false, true),
        ("clothesline", Clothesline, false, false), ("dropkick", Dropkick, false, false), ("elbow_drop", ElbowDrop, false, false), ("elbow_land", ElbowLand, false, false), ("taunt", Taunt, false, false),
        ("mount_full", Still(OnChest), false, true), ("mount_side", Still(AtSide), false, true), ("mount_half", Still(InLegs), false, true), ("mount_back", Still(OnBack), false, true),
        ("ground_punch", GroundPunch, true, false), ("ground_elbow", GroundElbow, false, false),
        ("held_head", Struggle(HeadHeld, 8f), false, true), ("held_wrists", Struggle(WristsHeld, 8f), false, true), ("held_ankles", Struggle(AnklesHeld, 10f), false, true),
        ("face_smash", FaceSmash, false, false), ("gut_punch", GutPunch, false, false), ("powerbomb", Powerbomb, false, false),
        ("held_wall", Struggle(OnToes, 9f), false, true), ("held_dangle", Struggle(Hanging, 24f), false, true), ("held_shield", Struggle(AsShield, 8f), false, true), ("held_smash", Still(Doubled), false, true), ("held_bomb", Struggle(OnShoulders, 8f), false, true),
        ("held_stumble", Stumble, false, true), ("held_loose", Struggle(LimpHeld, 6f), false, true), ("held_guard", Struggle(OnGuard, 14f), false, true), ("held_front", Struggle(OnFront, 12f), false, true), ("yield", Still(Beaten), false, true),
    ];
}
