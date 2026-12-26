using Godot;

namespace ParkourMovement;

// Putting weapons away, each to where it is carried (see CarrySlots: pistol right hip, knife left hip, hammer across the
// back, sword at the left hip), and handling a pistol magazine. The hand goes to the carry point and comes back empty.
public static partial class PoseClips
{
    private static readonly Leg StandL = new(6, 6, 6), StandR = new(-6, 6, 6);
    // Right hand holding a weapon up in front, ready
    private static readonly Arm Held = A(0.3f, -0.55f, 0.75f, -0.1f, 0.25f, 0.95f);
    // Right hand down at the right hip, into a holster
    private static readonly Arm Hip = A(0.45f, -0.85f, -0.1f, 0.15f, -0.95f, 0.25f);
    // Right hand across the body to the left hip, into a sheath or scabbard
    private static readonly Arm Across = A(-0.25f, -0.7f, 0.45f, -0.75f, -0.55f, 0.35f);
    // Right hand up over the shoulder, to the back
    private static readonly Arm OverBack = A(0.55f, 0.35f, -0.35f, -0.25f, 0.75f, -0.6f);
    // Left hand steadying a scabbard at the left hip
    private static readonly Arm Steady = A(0.4f, -0.8f, 0.3f, -0.2f, -0.7f, 0.55f);

    private static readonly Pose[] PistolAway =
    {
        new(0f, StandL, StandR, Down, Held),
        new(0.45f, StandL, StandR, Down, Hip) { Twist = -8, Nod = 10 },
        new(0.65f, StandL, StandR, Down, Hip) { Twist = -8, Nod = 12 },
        new(1f, StandL, StandR, Down, Down),
    };

    private static readonly Pose[] KnifeAway =
    {
        new(0f, StandL, StandR, Down, Held),
        new(0.45f, StandL, StandR, Steady, Across) { Twist = 10, Nod = 12 },
        new(0.65f, StandL, StandR, Steady, Across) { Twist = 10, Nod = 14 },
        new(1f, StandL, StandR, Down, Down),
    };

    private static readonly Pose[] SwordAway =
    {
        new(0f, StandL, StandR, Steady, Held),
        new(0.4f, StandL, StandR, Steady, A(0.2f, -0.2f, 0.9f, -0.5f, 0.35f, 0.8f)) { Twist = 8, Nod = 10 },
        new(0.75f, StandL, StandR, Steady, Across) { Twist = 12, Nod = 14 },
        new(1f, StandL, StandR, Down, Down),
    };

    private static readonly Pose[] HammerAway =
    {
        new(0f, StandL, StandR, Down, Held),
        new(0.4f, StandL, StandR, Down, Up) { Side = -6, Nod = -6 },
        new(0.7f, StandL, StandR, Down, OverBack) { Side = -8, Twist = -10 },
        new(1f, StandL, StandR, Down, Down),
    };

    // A bow or staff slung over the shoulder, a shield swung onto the back, an instrument lowered to the side
    private static readonly Pose[] BowAway =
    {
        new(0f, StandL, StandR, Reach, Tucked),
        new(0.45f, StandL, StandR, A(0.55f, 0.35f, -0.35f, -0.25f, 0.75f, -0.6f), Down) { Side = 8, Twist = 10 },
        new(1f, StandL, StandR, Down, Down),
    };

    private static readonly Pose[] StaffAway =
    {
        new(0f, StandL, StandR, Fore, Held),
        new(0.45f, StandL, StandR, Up, OverBack) { Side = -6, Twist = -8 },
        new(1f, StandL, StandR, Down, Down),
    };

    private static readonly Pose[] ShieldAway =
    {
        new(0f, StandL, StandR, Guard, Down),
        new(0.45f, StandL, StandR, A(0.7f, 0.1f, -0.5f, -0.4f, 0.6f, -0.65f), Down) { Twist = 14, Side = 6 },
        new(1f, StandL, StandR, Down, Down),
    };

    private static readonly Pose[] InstrumentAway =
    {
        new(0f, StandL, StandR, Fore, Fore) { Nod = 8 },
        new(0.5f, StandL, StandR, Tucked, Tucked) { Nod = 12 },
        new(1f, StandL, StandR, Down, Down),
    };

    // Magazine out with the left hand, down to the belt, a fresh one up and in, then the slide racked
    private static readonly Pose[] ReloadMag =
    {
        new(0f, StandL, StandR, Tucked, Held) { Nod = 10 },
        new(0.22f, StandL, StandR, A(0.1f, -0.75f, 0.55f, -0.45f, -0.35f, 0.8f), Held) { Nod = 16 },
        new(0.45f, StandL, StandR, Hip, Held) { Nod = 18, Twist = -6 },
        new(0.68f, StandL, StandR, A(0.1f, -0.75f, 0.55f, -0.45f, -0.2f, 0.85f), Held) { Nod = 16 },
        new(0.85f, StandL, StandR, A(0.05f, -0.45f, 0.8f, -0.3f, 0.35f, 0.85f), Held) { Nod = 12 },
        new(1f, StandL, StandR, Down, Held),
    };

    // The pistol tipped up and the magazine tapped and looked at, to see how full it is
    private static readonly Pose[] MagCheck =
    {
        new(0f, StandL, StandR, Down, Held),
        new(0.35f, StandL, StandR, Tucked, A(0.35f, -0.35f, 0.7f, -0.2f, 0.55f, 0.8f)) { Nod = 22, Twist = -6 },
        new(0.6f, StandL, StandR, A(0.15f, -0.7f, 0.5f, -0.5f, -0.3f, 0.8f), A(0.35f, -0.35f, 0.7f, -0.2f, 0.55f, 0.8f)) { Nod = 24, Twist = -6 },
        new(1f, StandL, StandR, Down, Held),
    };

    private static readonly (string Name, Pose[] Poses)[] Weapons =
    [
        ("pistol_away", PistolAway), ("knife_away", KnifeAway), ("sword_away", SwordAway), ("hammer_away", HammerAway),
        ("bow_away", BowAway), ("staff_away", StaffAway), ("shield_away", ShieldAway), ("instrument_away", InstrumentAway),
        ("reload_mag", ReloadMag), ("mag_check", MagCheck),
    ];
}
