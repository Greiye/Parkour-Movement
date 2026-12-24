namespace ParkourMovement;

// The Capoeirista's: the ginga, ducks and low turns, kicks with the hands on the floor
public static partial class PoseClips
{
    // Worked out when asked for, not up front: the other files' arms may not be there yet when this one's fields are set
    private static Arm Shield => A(0.1f, -0.1f, 1f, -0.95f, 0.35f, 0.35f);
    private static Arm Swung => A(0.75f, -0.6f, -0.5f, 0.6f, -0.5f, 0.2f);
    private static Arm Floor => A(0.25f, -0.5f, 1f, 0f, -0.35f, 1f);

    // The right foot far back and that arm across the face, through the middle low and wide, then the other side
    private static Pose GingaBack => new(0.25f, new(64, 8, 76), new(-36, 9, 26, 28), Swung, Shield) { Bend = 24, Twist = 16, Side = -6, Nod = -14, Hips = new(-0.09f, 0f, -0.05f) };
    private static Pose GingaWide => new(0f, new(38, 24, 66), new(38, 24, 66), Loose, Loose) { Bend = 20, Nod = -12 };
    private static Pose[] Ginga => Standing(GingaWide, GingaBack, GingaWide with { At = 0.5f }, GingaBack.Mirrored() with { At = 0.75f }, GingaWide with { At = 1f });

    // Under a blow: sunk over the left knee, the right leg long behind, a hand by the floor and the other over the face
    private static Pose Ducked => new(0f, new(112, 22, 138, 18), new(104, 26, 140, 22), Shield, Floor) { Bend = 44, Side = 14, Twist = 10, Nod = -30, Hips = new(0f, -0.6f, -0.05f) };
    private static Pose[] Duck => Standing(Ducked, Ducked with { At = 0.5f, Bend = 48, Side = 18 }, Ducked with { At = 1f });

    // Low over the hands and right round, chest to the floor half way
    private static Pose[] LowTurn => new Pose[]
    {
        new(0f, new(64, 8, 76), new(-36, 9, 26, 28), Swung, Shield) { Bend = 24, Hips = new(0f, -0.25f, 0f) },
        new(0.25f, new(100, 14, 124), new(34, 30, 40), Down, Floor) { Turn = -95, Bend = 48, Nod = -20, Hips = new(0f, -0.5f, 0f) },
        new(0.5f, new(92, 20, 112), new(70, 30, 60), Floor, Floor) { Turn = -190, Bend = 62, Nod = -30, Hips = new(0f, -0.52f, 0f) },
        new(0.75f, new(34, 30, 40), new(100, 14, 124), Floor, Down) { Turn = -285, Bend = 46, Nod = -20, Hips = new(0f, -0.48f, 0f) },
        new(1f, new(-36, 9, 26, 28), new(64, 8, 76), Shield, Swung) { Turn = -360, Bend = 24, Hips = new(0f, -0.25f, 0f) },
    };

    // The long right leg up from behind, across in front at head height and down the other side
    private static Pose[] Crescent => new Pose[]
    {
        new(0f, new(64, 8, 76), new(-36, 9, 26, 28), Swung, Shield) { Bend = 24, Twist = 16, Hips = new(0f, -0.25f, -0.05f) },
        new(0.2f, new(14, 6, 24), new(52, 48, 14, 10), Swung, Wide) { Bend = 2, Twist = 4, Hips = new(0f, -0.03f, 0f) },
        new(0.4f, new(4, 6, 14), new(112, 14, 6), Wide, Wide) { Bend = 6, Side = 6, Twist = -10, Hips = new(0f, -0.01f, 0f) },
        new(0.58f, new(6, 6, 18), new(82, -34, 12, 10), Wide, Back) { Bend = 8, Twist = -18, Hips = new(0f, -0.02f, 0f) },
        new(0.78f, new(20, 8, 34), new(38, -6, 50), Loose, Loose) { Bend = 16, Hips = new(0f, -0.06f, 0f) },
        new(1f, new(38, 24, 66), new(38, 24, 66), Loose, Loose) { Bend = 20, Hips = new(0f, -0.16f, 0f) },
    };

    // Round over the left foot with both hands on the floor and the head below the hips, the right heel swung through at head height
    private static Pose[] Compass => new Pose[]
    {
        new(0f, new(64, 8, 76), new(-36, 9, 26, 28), Swung, Shield) { Bend = 24, Twist = 10, Hips = new(0f, -0.25f, -0.05f) },
        new(0.2f, new(82, 10, 60), new(-4, 10, 22, 10), Floor, Floor) { Turn = -85, Pitch = 40, Bend = 62, Nod = -10, Hips = new(0f, -0.2f, 0f) },
        new(0.42f, new(82, 8, 26), new(-30, 6, 4, -20), Floor, Floor) { Turn = -178, Pitch = 68, Bend = 62, Nod = 10, Hips = new(0f, -0.1f, 0f) },
        new(0.6f, new(80, 8, 36), new(-12, 26, 8, -10), Floor, Down) { Turn = -262, Pitch = 54, Bend = 54, Hips = new(0f, -0.14f, 0f) },
        new(0.8f, new(52, 10, 60), new(-20, 14, 24, 20), Loose, Swung) { Turn = -334, Pitch = 14, Bend = 34, Hips = new(0f, -0.2f, 0f) },
        new(1f, new(64, 8, 76), new(-36, 9, 26, 28), Swung, Shield) { Turn = -360, Bend = 24, Twist = 10, Hips = new(0f, -0.25f, -0.05f) },
    };

    // Sat on the left heel with both hands down on that side, the right leg straight and flat round the floor
    private static Pose[] LowSweep => new Pose[]
    {
        new(0f, new(64, 8, 76), new(-36, 9, 26, 28), Swung, Shield) { Bend = 24, Hips = new(0f, -0.25f, -0.05f) },
        new(0.2f, new(108, 14, 134), new(38, 44, 16), Down, Floor) { Turn = -55, Bend = 40, Side = 18, Hips = new(0f, -0.62f, 0f) },
        new(0.42f, new(112, 12, 138), new(80, 26, 3, 5), Down, Floor) { Turn = 20, Bend = 40, Side = 24, Hips = new(0f, -0.68f, 0f) },
        new(0.62f, new(110, 12, 136), new(74, 12, 14), Down, Floor) { Turn = 85, Bend = 42, Side = 14, Hips = new(0f, -0.64f, 0f) },
        new(0.82f, new(78, 12, 104), new(44, 20, 80), Loose, Loose) { Turn = 34, Bend = 32, Hips = new(0f, -0.36f, 0f) },
        new(1f, new(38, 24, 66), new(38, 24, 66), Loose, Loose) { Bend = 20, Hips = new(0f, -0.16f, 0f) },
    };

    // Feet first off the hands, one leg in front of theirs and one behind, snapped shut; then up through a crouch
    private static Pose[] Scissors => new Pose[]
    {
        new(0f, new(40, 8, 70), new(60, 8, 90), Back, Back) { Bend = 10, Hips = new(0f, -0.12f, 0f) },
        new(0.22f, new(66, 26, 20, 10), new(34, 20, 34, 10), Behind, Behind) { Pitch = -52, Bend = 12, Hips = new(0f, -0.36f, -0.05f) },
        new(0.4f, new(38, -14, 4, 10), new(2, 16, 10, 20), Braced, Braced) { Pitch = -74, Bend = 22, Side = 8, Hips = new(0f, -0.52f, -0.05f) },
        new(0.56f, new(22, -22, 20, 10), new(24, -12, 14, 10), Braced, Braced) { Pitch = -78, Bend = 32, Side = 16, Hips = new(0f, -0.72f, -0.05f) },
        new(0.8f, new(96, 14, 124), new(66, 26, 90), Down, Floor) { Pitch = -10, Bend = 40, Hips = new(0f, -0.56f, 0f) },
        new(1f, new(38, 24, 66), new(38, 24, 66), Loose, Loose) { Bend = 20, Hips = new(0f, -0.16f, 0f) },
    };

    // The next two are upside down on the hands: the host has turned the body over, so forward and back are the other way round.
    // The right heel down over the head on whoever is in front, the left leg held back against it
    private static Pose[] HeelDrop => new Pose[]
    {
        new(0f, new(-8, 6, 9, 37), new(-8, 6, 9, 37), Overhead, Overhead) { Bend = -7, Nod = -30 },
        new(0.2f, new(-14, 8, 10, 30), new(52, 8, 50, 10), Overhead, Overhead) { Bend = 2, Nod = -28 },
        new(0.42f, new(40, 8, 24, 20), new(-82, 6, 3, 0), Overhead, Overhead) { Bend = 6, Pitch = 12, Nod = -30 },
        new(0.62f, new(38, 8, 26, 20), new(-46, 8, 30, 10), Overhead, Overhead) { Bend = 2, Pitch = 8, Nod = -30 },
        new(1f, new(-8, 6, 9, 37), new(-8, 6, 9, 37), Overhead, Overhead) { Bend = -7, Nod = -30 },
    };

    // Legs split wide and swung round over the hands, each half the circle
    private static Pose[] LegSpin => new Pose[]
    {
        new(0f, new(-8, 6, 9, 37), new(-8, 6, 9, 37), Overhead, Overhead) { Bend = -7, Nod = -30 },
        new(0.16f, new(-48, 22, 8, 20), new(74, 22, 6, 20), Overhead, Overhead) { Turn = 45, Bend = -4, Nod = -28 },
        new(0.34f, new(-10, 78, 4, 25), new(14, 78, 4, 25), Overhead, Overhead) { Turn = 10, Bend = -4, Nod = -28 },
        new(0.5f, new(74, 22, 6, 20), new(-48, 22, 8, 20), Overhead, Overhead) { Turn = -45, Bend = -4, Nod = -28 },
        new(0.68f, new(20, 74, 6, 25), new(-8, 74, 6, 25), Overhead, Overhead) { Turn = -10, Bend = -4, Nod = -28 },
        new(1f, new(-8, 6, 9, 37), new(-8, 6, 9, 37), Overhead, Overhead) { Bend = -7, Nod = -30 },
    };

    private static (string Name, Pose[] Poses, bool Sides, bool Loop)[] Capoeira =>
    [
        ("ginga", Ginga, false, true), ("capoeira_duck", Duck, true, true), ("low_turn", LowTurn, true, false), ("crescent_kick", Crescent, true, false),
        ("compass_kick", Compass, true, false), ("low_sweep", LowSweep, true, false), ("scissor_takedown", Scissors, true, false),
        ("handstand_heel", HeelDrop, true, false), ("handstand_spin", LegSpin, true, false),
    ];
}
