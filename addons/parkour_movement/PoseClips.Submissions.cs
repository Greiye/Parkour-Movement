using Godot;

namespace ParkourMovement;

// Jiu-jitsu, and what is left to someone crawling. Right side given: the right hand, or the right limb of whoever is held.
public static partial class PoseClips
{
    // Apart, so that the poses it borrows are there before it is
    private static class Submissions
    {
        private static readonly Leg Trailing = new(0, 7, 4, 50);
        private static readonly Pose Prone = new(0f, Trailing, Trailing, Flat, Flat) { Pitch = 90, Bend = -6, Nod = -22, Hips = new(0f, -0.84f, 0f) };
        private static readonly Arm Overhead = A(0.35f, 0.9f, 0.15f, 0.1f, 1f, 0.1f), Winding = A(1f, 0.25f, -0.1f, 0.75f, 0.7f, 0.1f), Across = A(0.25f, 0.9f, 0.3f, -0.65f, 0.8f, 0.3f);

        // Up on one elbow, and round at the shins with the other arm
        private static readonly Pose[] ProneSwipe =
        {
            Prone,
            Prone with { At = 0.3f, RightArm = Winding, Bend = -22, Twist = -26, Nod = -30 },
            Prone with { At = 0.46f, RightArm = Across, Bend = -14, Twist = 24, Nod = -26 },
            Prone with { At = 0.62f, RightArm = Across, Bend = -10, Twist = 28 },
            Prone with { At = 1f },
        };

        // Lunges for an ankle and hangs on
        private static readonly Pose[] ProneGrab =
        {
            Prone,
            Prone with { At = 0.25f, Right = new(58, 34, 92, 20), RightArm = Flat, Bend = -8 },
            Prone with { At = 0.45f, RightArm = Overhead, Bend = -16, Twist = 10, Nod = -30 },
            Prone with { At = 0.85f, RightArm = Overhead, Bend = -12, Twist = 8, Nod = -26 },
            Prone with { At = 1f },
        };

        private static readonly Pose[] ProneBite =
        {
            Prone,
            Prone with { At = 0.28f, Bend = -34, Nod = -44, Left = new(-8, 9, 26, 40) },
            Prone with { At = 0.45f, Bend = -8, Nod = 14, Right = new(20, 14, 40, 40) },
            Prone with { At = 0.6f, Bend = -12, Nod = 2, Twist = 12 },
            Prone with { At = 1f },
        };

        // The locks, from putting them on to the moment something gives, over as long as that takes. Theirs only place the limbs, like the held ones.
        private static Pose[] Strain(Pose on, Pose full) => [on with { At = 0f }, on with { At = 0.25f }, full with { At = 1f }];
        // The same with them kicking against it
        private static Pose[] Fight(Pose on, Pose full, float by) =>
        [
            on with { At = 0f }, on with { At = 0.3f, Side = on.Side + by * 0.5f, Left = on.Left with { Flex = on.Left.Flex + by } }, on with { At = 0.5f, Right = on.Right with { Flex = on.Right.Flex + by }, Side = on.Side - by * 0.4f },
            full with { At = 0.75f, Left = full.Left with { Flex = full.Left.Flex + by, Knee = full.Left.Knee + by } }, full with { At = 1f },
        ];

        private static readonly Arm Gripped = A(0.35f, -0.55f, 0.7f, -0.5f, 0.25f, 0.8f), Hauled = A(0.45f, -0.8f, 0.35f, -0.5f, 0.35f, 0.75f), Collar = A(0.2f, 0.35f, 0.9f, -0.75f, 0.25f, 0.55f), Cinched = A(0.35f, 0.15f, 0.8f, -0.85f, 0.3f, 0.1f),
            Out = A(1f, 0.12f, 0.12f, 1f, 0.2f, 0.25f), Hyper = A(1f, 0.1f, 0.3f, 1f, 0.35f, -0.35f), Winged = A(1f, -0.05f, 0.05f, 0.1f, 1f, 0.2f), Wrenched = A(1f, 0.35f, 0.1f, 0.1f, 0.6f, -0.75f),
            ToNeck = A(0.55f, -0.2f, 0.75f, -0.6f, 0.75f, 0.1f), Tapping = A(0.6f, 0.05f, 0.7f, 0.1f, 0.7f, 0.6f), Chicken = A(0.4f, -0.75f, -0.55f, -0.7f, 0.35f, -0.35f), Hiked = A(0.55f, -0.35f, -0.85f, -0.6f, 0.8f, -0.25f),
            Cupped = A(0.35f, 0.05f, 0.9f, -0.2f, 0.35f, 0.9f), OverHand = A(0.55f, 0.1f, 0.7f, -0.6f, 0.2f, 0.65f), Under = A(0.3f, -0.6f, 0.65f, -0.7f, 0.25f, 0.6f), Hoisted = A(0.35f, -0.62f, 0.5f, -0.75f, 0.4f, 0.5f);

        private static readonly Pose
            // On the back across them, legs over the chest, hips up into the elbow at the end
            BarOn = new(0f, new(34, 9, 52, 10), new(30, 9, 46, 10), Gripped, Gripped) { Pitch = -84, Bend = 22, Nod = 24, Hips = new(0f, -0.79f, 0f) },
            BarFull = new(0f, new(10, 7, 16, 10), new(8, 7, 12, 10), Hauled, Hauled) { Pitch = -96, Bend = -8, Nod = 8, Hips = new(0f, -0.66f, 0f) },
            // The same along a leg
            KneeOn = new(0f, new(48, 14, 80, 20), new(40, 14, 60, 10), Gripped, Gripped) { Pitch = -84, Bend = 26, Nod = 22, Hips = new(0f, -0.79f, 0f) },
            KneeFull = new(0f, new(24, 6, 60, 20), new(16, 8, 30, 10), Hauled, Hauled) { Pitch = -98, Bend = -10, Nod = 6, Hips = new(0f, -0.66f, 0f) },
            ShoulderOn = AtSide with { LeftArm = Drive, RightArm = Drive },
            ShoulderFull = AtSide with { LeftArm = A(0.2f, -0.7f, 0.7f, -0.35f, -0.2f, 0.9f), RightArm = A(0.45f, -0.6f, 0.6f, -0.5f, 0.2f, 0.8f), Twist = 24, Bend = 24 },
            // Chest to their back, arms round the neck, feet hooked in
            BackOn = new(0f, new(28, 26, 66, 30), new(28, 26, 66, 30), Collar, Collar) { Pitch = 74, Bend = 8, Nod = -14, Hips = new(0f, -0.58f, 0f) },
            BackFull = new(0f, new(14, 24, 52, 30), new(14, 24, 52, 30), Cinched, Cinched) { Pitch = 66, Bend = -16, Nod = 4, Hips = new(0f, -0.6f, 0f) },
            NeckOn = OnChest with { LeftArm = Drive, RightArm = Drive, Bend = 42, Nod = 10 },
            NeckFull = OnChest with { LeftArm = A(0.45f, -0.25f, 0.85f, -0.5f, -0.4f, 0.8f), RightArm = A(0.3f, -0.7f, 0.6f, 0.15f, -0.5f, 0.9f), Bend = 36, Twist = 30, Nod = 8 },
            StandingOn = new(0f, new(22, 10, 32), new(-8, 10, 18, 12), Collar, Collar) { Bend = 6, Nod = 6, Hips = new(0f, -0.05f, 0f) },
            StandingFull = new(0f, new(24, 12, 34), new(4, 12, 22, 8), Cinched, Cinched) { Bend = -18, Nod = 12, Hips = new(0f, -0.08f, 0f) },
            GuillotineOn = new(0f, new(24, 12, 34), new(-6, 10, 20, 12), Under, Under) { Bend = 18, Hips = new(0f, -0.07f, 0f) },
            GuillotineFull = new(0f, new(20, 12, 30), new(0, 12, 20, 8), Hoisted, Hoisted) { Bend = 4, Nod = 14, Hips = new(0f, -0.06f, 0.05f) },
            HeadOn = new(0f, new(24, 10, 34), new(-6, 10, 20, 12), Cupped, Cupped) { Bend = 6, Hips = new(0f, -0.05f, 0f) },
            HeadFull = new(0f, new(28, 12, 38), new(-10, 12, 22, 14), OverHand, Cupped) { Bend = 8, Twist = 34, Hips = new(0f, -0.07f, 0f) },
            TwistOn = new(0f, new(24, 10, 34), new(-6, 10, 20, 12), Clinch, Fore) { Bend = 10, Hips = new(0f, -0.06f, 0f) },
            TwistFull = new(0f, new(34, 12, 46), new(-8, 12, 26, 14), Drive, Reach) { Bend = 20, Twist = 12, Hips = new(0f, -0.1f, 0.04f) },

            InBar = OnGuard with { RightArm = Out }, InBarFull = OnGuard with { RightArm = Hyper, LeftArm = Tapping, Nod = -14, Bend = -6 },
            InShoulder = OnGuard with { RightArm = Winged }, InShoulderFull = OnGuard with { RightArm = Wrenched, LeftArm = Tapping, Nod = -12, Side = 10 },
            InKnee = OnGuard with { Right = new(14, 6, 6, 10) }, InKneeFull = OnGuard with { Right = new(6, 6, -14, 0), LeftArm = Tapping, RightArm = Fling, Nod = -14, Bend = -4 },
            Choked = new(0f, new(16, 16, 40, 30), new(6, 14, 22, 40), ToNeck, ToNeck) { Bend = -4, Nod = -10 }, ChokedFull = new(0f, new(4, 12, 12, 40), new(4, 12, 10, 40), Flat, Flat) { Bend = -14, Nod = 6 },
            ChokedStanding = new(0f, new(20, 12, 28), new(0, 12, 18, 10), ToNeck, ToNeck) { Bend = -10, Nod = -14, Hips = new(0f, -0.05f, 0f) },
            ChokedStandingFull = new(0f, new(30, 12, 50, 20), new(18, 14, 44, 24), Loose, Loose) { Bend = -16, Nod = 14, Hips = new(0f, -0.16f, 0.06f) },
            Caught = HeadHeld with { LeftArm = Drive, RightArm = Drive }, CaughtFull = HeadHeld with { LeftArm = Down, RightArm = Down, Left = new(88, 12, 58), Right = new(74, 12, 56), Hips = new(0f, -0.16f, -0.24f) },
            Wrung = OnGuard with { LeftArm = Tapping, RightArm = Tapping }, WrungFull = OnGuard with { LeftArm = Wide, RightArm = Wide, Turn = 82, Nod = 4, Side = 8 },
            Turned = new(0f, new(16, 9, 22), new(0, 9, 14, 8), Cover, Cover) { Bend = 4 }, TurnedFull = new(0f, new(20, 10, 30), new(6, 10, 26, 10), Loose, Loose) { Bend = 2, Turn = 84, Side = 10, Hips = new(0f, -0.06f, 0f) },
            Bent = new(0f, new(22, 10, 32), new(2, 10, 20, 8), Fore, Chicken) { Bend = 26, Nod = -14, Hips = new(0f, -0.07f, 0f) },
            BentFull = new(0f, new(48, 12, 58), new(20, 12, 46, 10), Shins, Hiked) { Bend = 62, Twist = 10, Nod = -26, Hips = new(0f, -0.2f, -0.12f) };

        internal static readonly (string Name, Pose[] Poses, bool Sides, bool Loop)[] All =
        [
            ("prone_swipe", ProneSwipe, true, false), ("prone_grab", ProneGrab, true, false), ("prone_bite", ProneBite, false, false),
            ("mount_arm_bar", Strain(BarOn, BarFull), false, false), ("mount_knee_bar", Strain(KneeOn, KneeFull), false, false), ("mount_shoulder", Strain(ShoulderOn, ShoulderFull), false, false),
            ("mount_choke", Strain(BackOn, BackFull), false, false), ("mount_neck", Strain(NeckOn, NeckFull), false, false),
            ("prone_flat", [Prone with { Bend = 0, Nod = 0 }, Prone with { At = 1f, Bend = 0, Nod = 0 }], false, false),
            ("lock_choke", Strain(StandingOn, StandingFull), false, false), ("lock_guillotine", Strain(GuillotineOn, GuillotineFull), false, false), ("lock_neck", Strain(HeadOn, HeadFull), false, false), ("lock_arm_twist", Strain(TwistOn, TwistFull), false, false),
            ("held_arm_bar", Fight(InBar, InBarFull, 22f), true, false), ("held_shoulder", Fight(InShoulder, InShoulderFull, 22f), true, false), ("held_knee_bar", Strain(InKnee, InKneeFull), true, false),
            ("held_choke", Fight(Choked, ChokedFull, 16f), false, false), ("held_neck", Strain(Wrung, WrungFull), false, false), ("held_choke_standing", Fight(ChokedStanding, ChokedStandingFull, 14f), false, false),
            ("held_guillotine", Fight(Caught, CaughtFull, 10f), false, false), ("held_neck_standing", Strain(Turned, TurnedFull), false, false), ("held_arm_twist", Strain(Bent, BentFull), true, false),
        ];
    }
}
