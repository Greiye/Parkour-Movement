namespace ParkourMovement;

// Flying. Made when asked for, since they use shapes from the other files. The dives turn over in the first half and hold the last shape until something is met: body_land takes it from there.
public static partial class PoseClips
{
    private static readonly Arm Splayed = A(1f, 0.15f, 0.35f, 0.9f, 0.1f, 0.5f), Grab = A(0.2f, -0.6f, 0.7f, -0.3f, 0.5f, 0.8f);

    // Belly down, all spread
    private static Pose FlatOut => new(1f, new(4, 16, 22, 40), new(-2, 16, 18, 40), Splayed, Splayed) { Pitch = 84, Bend = -12, Nod = -20 };

    private static Pose[] Plancha => new Pose[]
    {
        new(0f, new(46, 8, 74), new(-8, 8, 40, 20), Fore, Fore) { Pitch = 8, Bend = 18 },
        new(0.2f, new(4, 12, 30, 35), new(-14, 12, 20, 40), Splayed, Splayed) { Pitch = 52, Bend = -16, Nod = -20 },
        new(0.5f, new(2, 14, 20, 40), new(-6, 14, 16, 40), Splayed, Splayed) { Pitch = 76, Bend = -16, Nod = -22 },
        FlatOut,
    };

    // Knees and elbows in, then out wide over whoever is below
    private static Pose[] FrogSplash => new Pose[]
    {
        new(0f, new(30, 10, 60), new(20, 10, 50), Up, Up) { Pitch = 20, Bend = 0 },
        new(0.25f, new(118, 24, 130), new(118, 24, 130), Balled, Balled) { Pitch = 62, Bend = 34, Nod = -10 },
        new(0.45f, new(122, 26, 132), new(122, 26, 132), Balled, Balled) { Pitch = 74, Bend = 38, Nod = -16 },
        new(0.7f, new(8, 24, 40, 40), new(8, 24, 40, 40), Splayed, Splayed) { Pitch = 84, Bend = -10, Nod = -22 },
        FlatOut,
    };

    // Backward right over, and down on the front
    private static Pose[] Moonsault => new Pose[]
    {
        new(0f, new(44, 8, 78), new(44, 8, 78), Back, Back) { Bend = 12, Hips = new(0f, -0.1f, 0f) },
        new(0.12f, new(-8, 6, 10, 30), new(-8, 6, 10, 30), Up, Up) { Pitch = -34, Bend = -26, Nod = -24 },
        new(0.35f, new(70, 10, 84), new(70, 10, 84), Tucked, Tucked) { Pitch = -140, Bend = 14 },
        new(0.6f, new(30, 14, 50, 20), new(30, 14, 50, 20), Splayed, Splayed) { Pitch = -228, Bend = -4, Nod = -10 },
        FlatOut with { Pitch = -276 },
    };

    // Flat on the front, then up off the hands
    private static Pose[] BodyLand => new Pose[]
    {
        new(0f, new(4, 16, 24, 40), new(-2, 16, 20, 40), Splayed, Splayed) { Pitch = 86, Bend = -4, Nod = -14, Hips = new(0f, -0.76f, 0f) },
        new(0.4f, new(6, 14, 30, 38), new(0, 14, 26, 38), Plant, Plant) { Pitch = 84, Bend = -6, Nod = -20, Hips = new(0f, -0.75f, 0f) },
        new(0.72f, new(86, 12, 98), new(8, 10, 86, 25), Plant, Plant) { Pitch = 18, Bend = 34, Hips = new(0f, -0.46f, 0f) },
        Stood,
    };

    // The dropkick, out flat for longer on the way
    private static Pose[] MissileDropkick => new Pose[]
    {
        new(0f, new(60, 6, 90), new(40, 6, 70, 20), Fore, Fore) { Bend = 18 },
        new(0.12f, new(104, 6, 112), new(104, 6, 112), Wide, Wide) { Pitch = -44, Bend = 24, Hips = new(0f, 0.1f, 0f) },
        new(0.3f, new(16, 4, 14, -10), new(16, 4, 14, -10), Wide, Wide) { Pitch = -78, Bend = 16, Nod = 26, Hips = new(0f, 0.16f, 0.2f) },
        new(0.46f, new(12, 4, 6, -10), new(12, 4, 6, -10), Wide, Wide) { Pitch = -84, Bend = 14, Nod = 28, Hips = new(0f, 0.16f, 0.25f) },
        new(0.6f, new(34, 10, 44), new(26, 10, 38), Wide, Wide) { Pitch = -86, Bend = 16, Nod = 30, Hips = new(0f, -0.78f, 0f) },
        new(0.78f, new(98, 14, 110), new(60, 14, 100), Plant, Plant) { Pitch = -30, Bend = 40, Hips = new(0f, -0.7f, 0f) },
        new(0.9f, new(90, 12, 108), new(50, 12, 92), Fore, Down) { Pitch = 6, Bend = 30, Hips = new(0f, -0.38f, 0f) },
        Stood,
    };

    // Up with both legs open, to sit on their shoulders
    private static Pose[] RanaLeap => new Pose[]
    {
        new(0f, new(46, 8, 80), new(30, 8, 66, 20), Fore, Fore) { Bend = 18, Hips = new(0f, -0.12f, 0f) },
        new(0.28f, new(96, 34, 60), new(96, 34, 60), Grab, Grab) { Bend = 20, Pitch = -12, Hips = new(0f, 0.5f, 0.1f) },
        new(0.5f, new(40, 20, 60), new(40, 20, 60), Wide, Wide) { Pitch = -40, Bend = 20, Hips = new(0f, -0.3f, 0f) },
        new(0.72f, new(90, 14, 108), new(60, 14, 100), Plant, Plant) { Pitch = -24, Bend = 38, Hips = new(0f, -0.66f, 0f) },
        Stood,
    };

    // Round their neck, back and down between their feet, and they go over the top
    private static Pose[] Hurricanrana => new Pose[]
    {
        new(0f, new(94, 26, 70), new(94, 26, 70), Grab, Grab) { Bend = 24, Pitch = -4, Hips = new(0f, 0.55f, 0.15f) },
        new(0.2f, new(84, 14, 88), new(84, 14, 88), Fling, Fling) { Bend = -10, Pitch = -58, Nod = -20, Hips = new(0f, 0.4f, 0f) },
        new(0.38f, new(92, 12, 84), new(92, 12, 84), Up, Up) { Bend = -8, Pitch = -122, Nod = -24, Hips = new(0f, 0f, -0.1f) },
        new(0.55f, new(80, 14, 76), new(80, 14, 76), Up, Up) { Bend = 6, Pitch = -222, Nod = -10, Hips = new(0f, -0.4f, -0.2f) },
        new(0.75f, new(80, 14, 96, 10), new(20, 12, 90, 25), Plant, Plant) { Bend = 30, Pitch = -334, Hips = new(0f, -0.48f, 0f) },
        Stood with { Pitch = -360 },
    };

    private static (string Name, Pose[] Poses)[] Lucha =>
    [
        ("plancha", Plancha), ("frog_splash", FrogSplash), ("moonsault", Moonsault), ("body_land", BodyLand), ("missile_dropkick", MissileDropkick), ("rana_leap", RanaLeap), ("hurricanrana", Hurricanrana),
    ];
}
