using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// Animations for moves the clip library lacks, written as key poses and built for whatever Mixamo-style skeleton they are
// given (facing +Z, standing at rest). Each lasts one second: play it at 1 / duration. Hands and feet are finished by IK.
public static partial class PoseClips
{
    // Degrees. Flex brings the knee up in front, Out spreads the leg, Knee bends it, Toe points the foot.
    public record struct Leg(float Flex, float Out, float Knee, float Toe = 0f);

    // Where the upper arm and forearm point, seen from the chest: x away from the body, y up, z ahead
    public record struct Arm(Vector3 Upper, Vector3 Fore);

    public record struct Pose(float At, Leg Left, Leg Right, Arm LeftArm, Arm RightArm)
    {
        public float Bend { get; init; }    // spine forward
        public float Side { get; init; }    // spine to the left
        public float Twist { get; init; }   // chest to the left
        public float Nod { get; init; }     // head down
        public float Turn { get; init; }    // head to the left
        public float Pitch { get; init; }   // hips forward
        public float Yaw { get; init; }     // the whole body turned to the left. Under half a turn between two poses
        public float Roll { get; init; }    // hips tipped to the left
        public Vector3 Hips { get; init; }  // metres, for a 1.8 m person

        public Pose Mirrored() => this with { Left = Right, Right = Left, LeftArm = RightArm, RightArm = LeftArm, Side = -Side, Twist = -Twist, Turn = -Turn, Yaw = -Yaw, Roll = -Roll, Hips = Hips with { X = -Hips.X } };
    }

    private static Arm A(float ux, float uy, float uz, float fx, float fy, float fz) => new(new Vector3(ux, uy, uz), new Vector3(fx, fy, fz));

    private static readonly Arm Down = A(0.25f, -1f, 0f, 0.1f, -0.8f, 0.5f), Back = A(0.35f, -0.7f, -0.6f, 0.2f, -0.6f, 0.4f), Fore = A(0.2f, -0.6f, 0.7f, -0.1f, 0.3f, 0.9f),
        Reach = A(0.15f, -0.1f, 1f, 0f, -0.2f, 1f), Wide = A(1f, 0.15f, 0.1f, 0.9f, 0.5f, 0.3f), Up = A(0.2f, 1f, 0.2f, 0f, 1f, 0.15f), Tucked = A(0.3f, -0.8f, 0.4f, -0.5f, 0.3f, 0.7f),
        Shins = A(0.3f, -0.6f, 0.8f, -0.1f, -0.7f, 0.7f), Loose = A(0.6f, -0.6f, 0.25f, 0.35f, 0f, 0.9f), Guard = A(0.25f, -0.75f, 0.5f, -0.25f, 0.45f, 0.85f),
        Ready = A(0.35f, -0.8f, 0.3f, -0.45f, 0.1f, 0.8f);

    // The right hand goes down and both legs swing past on the left, hips low over the top
    private static readonly Pose[] SpeedVault =
    {
        new(0f, new(45, 5, 70), new(-15, 5, 25, 20), Back, Fore) { Bend = 12 },
        new(0.22f, new(70, 22, 60), new(-5, 5, 60, 25), Wide, Reach) { Bend = 24, Side = -8, Hips = new(0.03f, -0.12f, 0f) },
        new(0.45f, new(88, 38, 38, 15), new(82, -18, 55, 15), Wide, Back) { Bend = 28, Side = -14, Twist = -8, Hips = new(0.08f, -0.42f, 0f) },
        new(0.68f, new(72, 20, 25), new(80, -8, 62), Fore, Back) { Bend = 22, Side = -6, Twist = -12, Hips = new(0.04f, -0.3f, 0f) },
        new(1f, new(22, 4, 18), new(48, 4, 78), Back, Fore) { Bend = 12, Hips = new(0f, -0.05f, 0f) },
    };

    // Half sitting: the near leg swings over first, the far one follows
    private static readonly Pose[] LazyVault =
    {
        new(0f, new(-10, 5, 25), new(40, 5, 50), Fore, Back) { Bend = 8 },
        new(0.25f, new(0, 8, 50, 20), new(95, 12, 25), Wide, Down) { Bend = -4, Side = -8, Hips = new(0f, -0.2f, 0f) },
        new(0.5f, new(85, 15, 35), new(78, 8, 12), Wide, Back) { Bend = 6, Side = -14, Hips = new(0f, -0.45f, 0f) },
        new(0.72f, new(82, 5, 45), new(35, 2, 10), Fore, Back) { Bend = 10, Side = -6, Hips = new(0f, -0.28f, 0f) },
        new(1f, new(45, 4, 70), new(8, 4, 12), Fore, Back) { Bend = 10, Hips = new(0f, -0.05f, 0f) },
    };

    // A dive onto both hands with the legs behind, then the knees come through between the arms
    private static readonly Pose[] KongVault =
    {
        new(0f, new(40, 6, 70), new(-15, 6, 20, 25), Fore, Fore) { Bend = 15, Nod = -15 },
        new(0.2f, new(-12, 10, 25, 30), new(-18, 10, 35, 30), Reach, Reach) { Bend = 8, Nod = -30, Hips = new(0f, 0.02f, 0f) },
        new(0.42f, new(55, 14, 95, 20), new(50, 14, 100, 20), Reach, Reach) { Bend = 28, Nod = -30, Hips = new(0f, -0.1f, 0f) },
        new(0.62f, new(118, 12, 120), new(115, 12, 122), Down, Down) { Bend = 35, Nod = -20, Hips = new(0f, -0.3f, 0f) },
        new(0.82f, new(72, 7, 45), new(62, 7, 60), Back, Back) { Bend = 18, Hips = new(0f, -0.15f, 0f) },
        new(1f, new(18, 5, 20), new(42, 5, 70), Fore, Back) { Bend = 12, Hips = new(0f, -0.05f, 0f) },
    };

    // The left foot takes the weight on top, the right swings through and steps down
    private static readonly Pose[] StepVault =
    {
        new(0f, new(55, 5, 75), new(-10, 4, 15, 15), Back, Fore) { Bend = 14 },
        new(0.3f, new(95, 8, 95), new(-12, 6, 40, 25), Back, Fore) { Bend = 26, Hips = new(0f, -0.12f, 0f) },
        new(0.55f, new(45, 6, 60), new(65, 12, 90), Wide, Down) { Bend = 20, Hips = new(0f, -0.14f, 0f) },
        new(0.8f, new(-8, 5, 30, 20), new(60, 6, 40), Fore, Back) { Bend = 10, Hips = new(0f, -0.05f, 0f) },
        new(1f, new(-15, 4, 45, 20), new(25, 4, 15), Fore, Back) { Bend = 8 },
    };

    // Two steps up a wall, the hands reaching in turn. The model leans back so its feet meet the wall.
    private static readonly Pose[] WallClimb =
    {
        new(0f, new(118, 7, 88, -15), new(42, 6, 22, 15), A(0.3f, 0.25f, 0.9f, 0f, 0.9f, 0.45f), A(0.15f, 0.95f, 0.45f, 0f, 1f, 0.3f)) { Bend = 34, Nod = -34, Hips = new(0f, 0f, -0.09f) },
        new(0.25f, new(88, 7, 60, -10), new(78, 9, 98), A(0.2f, 0.7f, 0.7f, 0f, 1f, 0.3f), A(0.2f, 0.7f, 0.7f, 0f, 1f, 0.3f)) { Bend = 30, Nod = -34, Hips = new(0f, 0.04f, -0.09f) },
        new(0.5f, new(42, 6, 22, 15), new(118, 7, 88, -15), A(0.15f, 0.95f, 0.45f, 0f, 1f, 0.3f), A(0.3f, 0.25f, 0.9f, 0f, 0.9f, 0.45f)) { Bend = 34, Nod = -34, Hips = new(0f, 0f, -0.09f) },
        new(0.75f, new(78, 9, 98), new(88, 7, 60, -10), A(0.2f, 0.7f, 0.7f, 0f, 1f, 0.3f), A(0.2f, 0.7f, 0.7f, 0f, 1f, 0.3f)) { Bend = 30, Nod = -34, Hips = new(0f, 0.04f, -0.09f) },
        new(1f, new(118, 7, 88, -15), new(42, 6, 22, 15), A(0.3f, 0.25f, 0.9f, 0f, 0.9f, 0.45f), A(0.15f, 0.95f, 0.45f, 0f, 1f, 0.3f)) { Bend = 34, Nod = -34, Hips = new(0f, 0f, -0.09f) },
    };

    // Turning over to the right without hands: the left leg is thrown up first, the right follows, arms pulled in
    private static readonly Pose[] SideAerial =
    {
        new(0f, new(20, 8, 35), new(35, 10, 60), Wide, Wide) { Bend = 10 },
        new(0.18f, new(5, 42, 10, 30), new(28, 14, 50), Up, Down) { Side = -28, Bend = 8 },
        new(0.4f, new(8, 68, 4, 35), new(8, 48, 6, 35), Tucked, Tucked) { Side = -18, Bend = 6 },
        new(0.62f, new(10, 58, 4, 35), new(6, 66, 6, 35), Tucked, Tucked) { Side = -6, Bend = 6 },
        new(0.84f, new(28, 26, 30, 10), new(5, 40, 12, 25), Wide, Wide) { Side = 8, Bend = 12 },
        new(1f, new(35, 9, 60), new(22, 9, 38), Wide, Wide) { Bend = 18, Hips = new(0f, -0.06f, 0f) },
    };

    // The same turn rolled up small: knees to the chest, shins held
    private static readonly Pose[] SideAerialTuck =
    {
        new(0f, new(20, 8, 35), new(35, 10, 60), Wide, Wide) { Bend = 10 },
        new(0.16f, new(35, 26, 50, 20), new(45, 12, 70), Up, Down) { Side = -24, Bend = 14 },
        new(0.36f, new(112, 10, 125, 15), new(115, 10, 128, 15), Shins, Shins) { Side = -8, Bend = 42, Nod = 28 },
        new(0.64f, new(114, 10, 126, 15), new(110, 10, 124, 15), Shins, Shins) { Bend = 42, Nod = 28 },
        new(0.84f, new(48, 14, 55, 10), new(38, 18, 45, 15), Wide, Wide) { Side = 6, Bend = 18 },
        new(1f, new(35, 9, 60), new(22, 9, 38), Wide, Wide) { Bend = 18, Hips = new(0f, -0.06f, 0f) },
    };

    // A running jump: off one leg, the other knee driving through, then both reaching for the ground
    private static readonly Pose[] JumpStride =
    {
        new(0f, new(-22, 4, 10, 35), new(68, 4, 85), Fore, Back) { Bend = 8 },
        new(0.22f, new(-26, 5, 34, 30), new(74, 5, 72, 10), Fore, Back) { Bend = 10 },
        new(0.5f, new(-8, 6, 62, 20), new(58, 6, 52, 10), Loose, Loose) { Bend = 13 },
        new(0.78f, new(28, 6, 58, 5), new(38, 6, 34), Loose, Loose) { Bend = 12 },
        new(1f, new(20, 6, 46), new(30, 6, 22, -5), Back, Fore) { Bend = 10 },
    };

    // Hips at the height that puts the lower foot on the floor
    private static Pose[] Standing(params Pose[] poses) => System.Array.ConvertAll(poses, p =>
    {
        float Length(Leg l) => (0.44f * Mathf.Cos(Mathf.DegToRad(l.Flex)) + 0.42f * Mathf.Cos(Mathf.DegToRad(l.Flex - l.Knee))) * Mathf.Cos(Mathf.DegToRad(l.Out));
        return p with { Hips = p.Hips with { Y = Mathf.Max(Length(p.Left), Length(p.Right)) - 0.86f } };
    });

    // Hit from in front, high: the head snaps back, a foot goes back to catch it, a hand to the face
    private static readonly Arm ToFace = A(0.45f, -0.25f, 0.75f, -0.45f, 0.95f, 0.1f), Flung = A(0.85f, -0.3f, 0.35f, 0.7f, 0.25f, 0.6f), Clutch = A(0.35f, -0.85f, 0.25f, -0.8f, -0.05f, 0.6f);
    private static readonly Pose[] FlinchHead = Standing(
        new(0f, new(16, 8, 24), new(4, 8, 18), Loose, Loose) { Bend = 4 },
        new(0.14f, new(14, 9, 14), new(2, 8, 20), Flung, Flung) { Bend = -20, Nod = -34, Twist = 20, Hips = new(0f, 0f, -0.05f) },
        new(0.36f, new(30, 9, 34), new(-24, 10, 24, 16), Flung, ToFace) { Bend = -8, Nod = -6, Twist = 14, Hips = new(0f, 0f, -0.13f) },
        new(0.66f, new(34, 9, 44), new(-16, 10, 34, 14), Guard, ToFace) { Bend = 20, Nod = 20, Twist = 6, Hips = new(0f, 0f, -0.1f) },
        new(1f, new(16, 8, 24), new(4, 8, 18), Loose, Loose) { Bend = 4 });

    // Hit in the body: folds up round it, both arms to the belly, knees going
    private static readonly Pose[] FlinchBody = Standing(
        new(0f, new(16, 8, 24), new(4, 8, 18), Loose, Loose) { Bend = 4 },
        new(0.16f, new(38, 9, 40), new(22, 9, 30), Clutch, Fore) { Bend = 40, Nod = -8, Hips = new(0f, 0f, -0.14f) },
        new(0.4f, new(52, 10, 66), new(8, 11, 46, 14), Clutch, Clutch) { Bend = 52, Nod = 14, Hips = new(0f, 0f, -0.18f) },
        new(0.7f, new(38, 9, 52), new(4, 10, 36, 8), Clutch, Clutch) { Bend = 32, Nod = 4, Hips = new(0f, 0f, -0.1f) },
        new(1f, new(16, 8, 24), new(4, 8, 18), Loose, Loose) { Bend = 4 });

    // Hit from behind: the chest is driven out ahead of the hips, then a foot comes through to stop the fall
    private static readonly Pose[] FlinchBack = Standing(
        new(0f, new(16, 8, 24), new(4, 8, 18), Loose, Loose) { Bend = 4 },
        new(0.16f, new(10, 8, 20), new(-14, 8, 14, 12), Back, Back) { Bend = -24, Nod = -26, Hips = new(0f, 0f, 0.1f) },
        new(0.42f, new(48, 9, 56), new(-22, 9, 26, 22), Flung, Fore) { Bend = 30, Nod = -12, Hips = new(0f, 0f, 0.16f) },
        new(0.7f, new(38, 9, 50), new(-10, 9, 28, 12), Fore, Loose) { Bend = 24, Nod = -8, Hips = new(0f, 0f, 0.08f) },
        new(1f, new(16, 8, 24), new(4, 8, 18), Loose, Loose) { Bend = 4 });

    // A jump on the spot: off the toes with the arms swung up, legs hanging easily at the top, then feet out for the ground
    private static readonly Arm Afloat = A(0.55f, -0.8f, 0.15f, 0.3f, -0.4f, 0.8f);
    private static readonly Pose[] JumpUp =
    {
        new(0f, new(-4, 5, 6, 38), new(-8, 5, 8, 38), Fore, Fore) { Bend = 4 },
        new(0.22f, new(6, 6, 24, 34), new(-6, 6, 26, 36), A(0.4f, 0.1f, 0.85f, 0.1f, 0.6f, 0.75f), A(0.4f, 0.05f, 0.85f, 0.1f, 0.55f, 0.8f)) { Bend = 3 },
        new(0.5f, new(34, 7, 60, 22), new(18, 7, 52, 26), Afloat, Afloat) { Bend = 9 },
        new(0.78f, new(24, 8, 34, 10), new(16, 8, 30, 14), Afloat, Afloat) { Bend = 9 },
        new(1f, new(22, 7, 32, 4), new(16, 7, 28, 8), Down, Down) { Bend = 10 },
    };

    // Off the far foot, wide in the middle, caught on the near one. The chest stays square and the hands stay up.
    private static readonly Pose[] SideStep =
    {
        new(0f, new(24, 8, 45), new(24, 10, 45), Guard, Guard) { Bend = 12, Side = -6, Hips = new(0f, -0.09f, 0f) },
        new(0.2f, new(8, 34, 14, 25), new(34, 30, 48, 10), Guard, Guard) { Bend = 12, Side = -9, Hips = new(-0.05f, -0.1f, 0f) },
        new(0.45f, new(10, 36, 26, 25), new(16, 36, 16, 5), Guard, Guard) { Bend = 12, Side = 2, Hips = new(-0.02f, -0.08f, 0f) },
        new(0.72f, new(28, 12, 58, 15), new(34, 20, 58), Guard, Guard) { Bend = 16, Side = 9, Hips = new(0f, -0.17f, 0f) },
        new(1f, new(22, 8, 40), new(20, 10, 38), Guard, Guard) { Bend = 9, Hips = new(0f, -0.07f, 0f) },
    };

    // On the back with the feet flat and the head up, ready to aim past the knees. Written face down: the host turns the
    // whole model over, so going between this and lying on the front is one roll.
    private static readonly Pose[] Supine =
    {
        new(0f, new(42, 9, 95, 10), new(35, 9, 85, 10), Ready, Ready) { Pitch = 90, Bend = 10, Nod = 42, Hips = new(0f, -0.8f, 0f) },
        new(0.5f, new(43, 9, 96, 10), new(35, 10, 85, 10), Ready, Ready) { Pitch = 90, Bend = 12, Nod = 43, Hips = new(0f, -0.8f, 0f) },
        new(1f, new(42, 9, 95, 10), new(35, 9, 85, 10), Ready, Ready) { Pitch = 90, Bend = 10, Nod = 42, Hips = new(0f, -0.8f, 0f) },
    };

    // Down onto the seat, over the shoulders with the hands beside the head, and onto the feet
    private static readonly Arm Balled = A(0.25f, -0.5f, 0.7f, -0.3f, 0.4f, 0.8f), Beside = A(0.3f, 0.45f, 0.75f, 0.1f, 0.85f, -0.45f);
    private static readonly Arm Planted = A(0.35f, 0.15f, 1f, -0.05f, 0.35f, 1f);
    private static readonly Pose[] BackRoll =
    {
        new(0f, new(72, 9, 100, 10), new(66, 9, 96, 10), Balled, Balled) { Pitch = 14, Bend = 26, Nod = 10, Hips = new(0f, -0.42f, 0f) },
        new(0.18f, new(112, 9, 122), new(108, 9, 120), Balled, Balled) { Pitch = -24, Bend = 42, Nod = 25, Hips = new(0f, -0.76f, -0.05f) },
        new(0.38f, new(128, 9, 125), new(124, 9, 122), Beside, Beside) { Pitch = -98, Bend = 48, Nod = 38, Hips = new(0f, -0.74f, 0f) },
        new(0.58f, new(128, 8, 118), new(124, 8, 116), Beside, Beside) { Pitch = -188, Bend = 50, Nod = 40, Hips = new(0f, -0.45f, 0f) },
        new(0.76f, new(122, 8, 105), new(116, 8, 108), Beside, Beside) { Pitch = -282, Bend = 40, Nod = 15, Hips = new(0f, -0.38f, 0f) },
        new(1f, new(74, 8, 92, 8), new(62, 8, 88, 8), Fore, Fore) { Pitch = -346, Bend = 20, Hips = new(0f, -0.34f, 0f) },
    };

    // A step into someone with both palms out, the back leg driving
    private static readonly Pose[] TwoHandShove =
    {
        new(0f, new(16, 7, 22), new(4, 8, 14), Fore, Fore) { Bend = 6, Hips = new(0f, -0.02f, 0f) },
        new(0.3f, new(46, 7, 44), new(-26, 8, 14, 18), A(0f, 0.1f, 0.95f, 0f, 0.1f, 1f), A(0f, 0.1f, 0.95f, 0f, 0.1f, 1f)) { Pitch = 9, Bend = 12, Nod = -8, Hips = new(0f, -0.12f, 0.1f) },
        new(0.6f, new(42, 7, 40), new(-22, 8, 14, 16), A(0f, 0.05f, 0.95f, 0f, 0.05f, 1f), A(0f, 0.05f, 0.95f, 0f, 0.05f, 1f)) { Pitch = 7, Bend = 9, Nod = -6, Hips = new(0f, -0.1f, 0.08f) },
        new(1f, new(14, 7, 20), new(6, 8, 14), Down, Down) { Bend = 4, Hips = new(0f, -0.02f, 0f) },
    };

    // Pushing along on the back, a leg at a time
    private static readonly Pose[] SupineCrawl =
    {
        new(0f, new(52, 9, 118, 10), new(18, 9, 45, 10), Ready, Ready) { Pitch = 90, Bend = 12, Side = 5, Nod = 40, Hips = new(0f, -0.8f, 0f) },
        new(0.5f, new(18, 9, 45, 10), new(52, 9, 118, 10), Ready, Ready) { Pitch = 90, Bend = 12, Side = -5, Nod = 40, Hips = new(0f, -0.8f, 0f) },
        new(1f, new(52, 9, 118, 10), new(18, 9, 45, 10), Ready, Ready) { Pitch = 90, Bend = 12, Side = 5, Nod = 40, Hips = new(0f, -0.8f, 0f) },
    };

    // Arms locked round someone's back, up on the toes with them, and over backward into a bridge; then rolling up off the floor
    private static readonly Arm Hug = A(0.35f, -0.25f, 0.9f, -0.55f, -0.05f, 0.75f);
    private static readonly Pose[] Suplex =
    {
        new(0f, new(48, 14, 75), new(48, 14, 75), Hug, Hug) { Bend = 20, Hips = new(0f, -0.17f, 0f) },
        new(0.16f, new(4, 12, 10, 10), new(4, 12, 10, 10), Hug, Hug) { Bend = -14, Nod = -10 },
        new(0.37f, new(-12, 14, 88), new(-12, 14, 88), Hug, Hug) { Pitch = -78, Bend = -42, Nod = -28, Hips = new(0f, -0.36f, -0.2f) },
        new(0.48f, new(12, 15, 95), new(12, 15, 95), Hug, Hug) { Pitch = -86, Bend = -8, Nod = 0, Hips = new(0f, -0.76f, -0.25f) },
        new(0.66f, new(95, 14, 105), new(60, 16, 100), Down, Down) { Pitch = -38, Bend = 40, Nod = 20, Hips = new(0f, -0.74f, -0.15f) },
        new(0.84f, new(98, 12, 118), new(60, 12, 95), Fore, Down) { Pitch = 8, Bend = 32, Hips = new(0f, -0.42f, 0f) },
        new(1f, new(18, 8, 30), new(14, 8, 26), Down, Down) { Bend = 10, Hips = new(0f, -0.04f, 0f) },
    };

    // A cartwheel over the hands whose legs come together over the top, tuck in tight and snap down
    private static readonly Pose[] RoundOff =
    {
        new(0f, new(50, 5, 60), new(-10, 5, 15, 20), Up, Up) { Bend = 10 },
        new(0.18f, new(48, 12, 62), new(-14, 18, 30, 30), Up, Up) { Bend = 24 },
        new(0.36f, new(72, 14, 98, 20), new(58, 14, 92, 20), Up, Up) { Bend = 16 },
        new(0.52f, new(106, 7, 126, 20), new(106, 7, 126, 20), Up, Up) { Bend = 30, Nod = 12 },
        new(0.7f, new(108, 6, 122, 15), new(108, 6, 122, 15), Reach, Reach) { Bend = 36, Nod = 14 },
        new(0.87f, new(62, 6, 66), new(62, 6, 66), Reach, Reach) { Bend = 28 },
        new(1f, new(46, 7, 74), new(46, 7, 74), Reach, Reach) { Bend = 20, Hips = new(0f, -0.1f, 0f) },
    };

    // Down over the hands and one shoulder, balled up with the heels to the seat, and out onto the feet
    private static readonly Pose[] ForwardRoll =
    {
        new(0f, new(70, 9, 100, 8), new(52, 9, 95, 8), Planted, Planted) { Pitch = 28, Bend = 34, Nod = 20, Hips = new(0f, -0.3f, 0f) },
        new(0.17f, new(84, 9, 108, 20), new(68, 9, 104, 20), Planted, Planted) { Pitch = 92, Bend = 48, Nod = 50, Hips = new(0f, -0.38f, 0.02f) },
        new(0.36f, new(116, 9, 128, 15), new(108, 9, 126, 15), Shins, Shins) { Pitch = 178, Bend = 54, Nod = 46, Hips = new(0f, -0.42f, 0f) },
        new(0.56f, new(122, 9, 130, 10), new(116, 9, 128, 10), Shins, Shins) { Pitch = 262, Bend = 52, Nod = 40, Hips = new(0f, -0.78f, 0f) },
        new(0.76f, new(112, 9, 128, 5), new(92, 9, 124, 5), Balled, Balled) { Pitch = 336, Bend = 44, Nod = 20, Hips = new(0f, -0.7f, 0f) },
        new(1f, new(88, 8, 104), new(46, 8, 92, 5), Fore, Back) { Pitch = 374, Bend = 26, Hips = new(0f, -0.2f, 0f) },
    };

    // Up off the front: hands flat beside the chest, arms straight, a knee drawn in under the body, then the feet
    private static readonly Arm Flat = A(0.75f, -0.25f, -0.35f, -0.05f, 0.25f, 1f), Pressed = A(0.3f, -0.35f, 1f, 0f, -0.35f, 1f), Propped = A(0.2f, -0.8f, 0.9f, 0f, -0.8f, 0.75f),
        OnKnee = A(0.25f, -0.75f, 0.75f, -0.05f, -0.45f, 1f);
    private static readonly Pose[] PushUp =
    {
        new(0f, new(0, 7, 4, 50), new(0, 7, 4, 50), Flat, Flat) { Pitch = 90, Bend = -6, Nod = -22, Hips = new(0f, -0.84f, 0f) },
        new(0.2f, new(8, 8, 26, 30), new(4, 8, 20, 30), Pressed, Pressed) { Pitch = 72, Bend = -4, Nod = -28, Hips = new(0f, -0.72f, -0.02f) },
        new(0.42f, new(72, 9, 98, 25), new(48, 9, 82, 25), Pressed, Pressed) { Pitch = 66, Bend = 8, Nod = -24, Hips = new(0f, -0.48f, -0.08f) },
        new(0.6f, new(112, 9, 112, 0), new(16, 9, 86, 30), Propped, Propped) { Pitch = 42, Bend = 18, Nod = -18, Hips = new(0f, -0.4f, -0.06f) },
        new(0.8f, new(84, 8, 88), new(2, 8, 44, 25), OnKnee, Down) { Pitch = 16, Bend = 18, Nod = -8, Hips = new(0f, -0.17f, -0.02f) },
        new(1f, new(12, 6, 16), new(4, 6, 10), Down, Down) { Bend = 4, Hips = new(0f, -0.015f, 0f) },
    };

    // Up off the back: sits up onto a hand behind, a foot drawn in, and over it onto the feet
    private static readonly Arm Behind = A(0.45f, -0.7f, -0.8f, 0.1f, -1f, -0.45f);
    private static readonly Arm Braced = A(0.4f, -0.95f, -0.45f, 0.1f, -1f, -0.02f);
    // Thrown backward, aiming past the knees: where sitting up starts from, so it goes on into lying there
    private static readonly Pose[] BackDive =
    {
        new(0f, new(42, 9, 95, 10), new(35, 9, 85, 10), Ready, Ready) { Pitch = -90, Bend = 10, Nod = 42, Hips = new(0f, -0.8f, 0f) },
        new(1f, new(42, 9, 95, 10), new(35, 9, 85, 10), Ready, Ready) { Pitch = -90, Bend = 10, Nod = 42, Hips = new(0f, -0.8f, 0f) },
    };

    private static readonly Pose[] SitUp =
    {
        new(0f, new(42, 9, 95, 10), new(35, 9, 85, 10), Ready, Ready) { Pitch = -90, Bend = 10, Nod = 42, Hips = new(0f, -0.8f, 0f) },
        new(0.28f, new(78, 9, 98, 5), new(66, 12, 80, 5), Fore, Behind) { Pitch = -40, Bend = 34, Nod = 14, Hips = new(0f, -0.82f, 0f) },
        new(0.5f, new(104, 10, 122), new(74, 16, 92), Fore, Braced) { Pitch = -6, Bend = 34, Side = -8, Hips = new(0f, -0.74f, 0f) },
        new(0.7f, new(104, 10, 118), new(72, 12, 112), OnKnee, Braced) { Pitch = 22, Bend = 34, Side = -6, Hips = new(0f, -0.52f, 0.04f) },
        new(0.86f, new(64, 8, 78), new(40, 8, 62), OnKnee, Down) { Pitch = 16, Bend = 24, Hips = new(0f, -0.22f, 0.02f) },
        new(1f, new(12, 6, 16), new(4, 6, 10), Down, Down) { Bend = 4, Hips = new(0f, -0.015f, 0f) },
    };

    // Still on something narrow: one foot in front of the other, knees soft, arms out and working a little
    private static readonly Arm Level = A(1f, -0.12f, 0.1f, 1f, 0.05f, 0.25f), LevelUp = A(1f, 0.02f, 0.12f, 1f, 0.2f, 0.25f), LevelDown = A(1f, -0.26f, 0.08f, 1f, -0.1f, 0.25f);
    private static readonly Pose[] BeamIdle =
    {
        new(0f, new(24, -5, 26, 0), new(-6, -5, 22, 8), Level, Level) { Bend = 5, Hips = new(0f, -0.03f, 0f) },
        new(0.25f, new(25, -5, 28, 0), new(-6, -5, 24, 8), LevelUp, LevelDown) { Bend = 5, Side = -2.5f, Hips = new(0f, -0.036f, 0f) },
        new(0.5f, new(24, -5, 26, 0), new(-6, -5, 22, 8), Level, Level) { Bend = 6, Hips = new(0f, -0.03f, 0f) },
        new(0.75f, new(25, -5, 28, 0), new(-6, -5, 24, 8), LevelDown, LevelUp) { Bend = 5, Side = 2.5f, Hips = new(0f, -0.036f, 0f) },
        new(1f, new(24, -5, 26, 0), new(-6, -5, 22, 8), Level, Level) { Bend = 5, Hips = new(0f, -0.03f, 0f) },
    };

    // Still on a small top: feet side by side and touching, knees soft
    private static readonly Arm Low = A(0.75f, -0.75f, 0.2f, 0.6f, -0.35f, 0.7f), LowOut = A(0.85f, -0.65f, 0.2f, 0.7f, -0.25f, 0.65f);
    private static readonly Pose[] FeetTogether =
    {
        new(0f, new(18, -4, 34, -1), new(18, -4, 34, -1), Low, Low) { Bend = 9, Hips = new(0f, -0.05f, 0f) },
        new(0.5f, new(19, -4, 36, -1), new(19, -4, 36, -1), LowOut, LowOut) { Bend = 10, Hips = new(0f, -0.056f, 0f) },
        new(1f, new(18, -4, 34, -1), new(18, -4, 34, -1), Low, Low) { Bend = 9, Hips = new(0f, -0.05f, 0f) },
    };

    // Leaning on a wall behind: weight on the shoulders, one foot back against it, breathing
    private static readonly Pose[] LeanBack =
    {
        new(0f, new(8, 4, 6, 0), new(22, 5, 62, 6), Low, Ready) { Bend = -3, Nod = 6 },
        new(0.5f, new(8, 4, 6, 0), new(22, 5, 62, 6), LowOut, Ready) { Bend = -1.5f, Nod = 7 },
        new(1f, new(8, 4, 6, 0), new(22, 5, 62, 6), Low, Ready) { Bend = -3, Nod = 6 },
    };

    // Leaning on a wall with the right shoulder, that arm folded in, the outside leg crossed in front
    private static readonly Pose[] LeanSide =
    {
        new(0f, new(16, -3, 30, 4), new(4, 2, 6, 0), Low, Tucked) { Side = -3, Nod = 4 },
        new(0.5f, new(16, -3, 30, 4), new(4, 2, 6, 0), Low, Tucked) { Side = -4.5f, Bend = 1.5f, Nod = 5 },
        new(1f, new(16, -3, 30, 4), new(4, 2, 6, 0), Low, Tucked) { Side = -3, Nod = 4 },
    };

    // Round over the palms on a wall, knees loosely bent
    private static readonly Pose[] WallSpin =
    {
        new(0f, new(40, 8, 60), new(10, 8, 35, 15), Fore, Fore) { Bend = 8 },
        new(0.3f, new(30, 32, 40, 25), new(45, 20, 70, 15), Reach, Reach) { Bend = 14 },
        new(0.55f, new(35, 40, 45, 25), new(35, 40, 45, 25), Reach, Reach) { Bend = 12 },
        new(0.8f, new(50, 16, 70), new(30, 28, 45, 15), Wide, Wide) { Bend = 14 },
        new(1f, new(38, 8, 60), new(25, 8, 40), Wide, Wide) { Bend = 16 },
    };

    // Kicks. Each lands at about 0.4: chambered with the knee high, out, back to the stance
    private static readonly Pose[] FrontKick =
    {
        new(0f, new(12, 6, 22), new(-12, 6, 20, 15), Guard, Guard) { Bend = 4 },
        new(0.2f, new(8, 6, 20), new(88, 4, 105), Guard, Guard) { Bend = 2, Twist = 8 },
        new(0.38f, new(-4, 6, 12), new(96, 2, 8, -10), Guard, Back) { Bend = -14, Twist = 18 },
        new(0.58f, new(4, 6, 18), new(80, 4, 90), Guard, Guard) { Bend = -2, Twist = 8 },
        new(1f, new(12, 6, 22), new(-12, 6, 20, 15), Guard, Guard) { Bend = 4 },
    };

    // Up round the outside at head height, the body leaning away
    private static readonly Pose[] RoundKick =
    {
        new(0f, new(10, 6, 20), new(-12, 6, 22, 15), Guard, Guard) { Bend = 4 },
        new(0.2f, new(4, 6, 18), new(60, 45, 110), Guard, Wide) { Side = 12, Twist = 30 },
        new(0.4f, new(-6, 8, 8, 10), new(78, 62, 12, 25), Guard, Back) { Side = 34, Twist = 48 },
        new(0.6f, new(0, 6, 16), new(60, 30, 80), Guard, Wide) { Side = 14, Twist = 36 },
        new(1f, new(10, 6, 20), new(-12, 6, 22, 15), Guard, Guard) { Bend = 4 },
    };

    // Down on the left heel, the right leg swept along the floor
    private static readonly Pose[] LegSweep =
    {
        new(0f, new(20, 8, 35), new(5, 8, 30), Guard, Guard) { Bend = 10 },
        new(0.2f, new(92, 12, 128), new(30, 30, 50), Down, Guard) { Bend = 28, Twist = -20, Hips = new(0f, -0.5f, 0f) },
        new(0.42f, new(100, 14, 138), new(78, 30, 6, 10), Down, Wide) { Bend = 30, Twist = 25, Hips = new(0f, -0.62f, 0f) },
        new(0.62f, new(95, 12, 130), new(40, 55, 25), Down, Wide) { Bend = 28, Twist = 40, Hips = new(0f, -0.52f, 0f) },
        new(1f, new(20, 8, 35), new(5, 8, 30), Guard, Guard) { Bend = 10 },
    };

    private static readonly Pose[] KneeStrike =
    {
        new(0f, new(10, 6, 20), new(-14, 6, 20, 15), Reach, Reach) { Bend = 6 },
        new(0.36f, new(-6, 6, 10, 20), new(105, 2, 125, 20), Down, Down) { Bend = -6, Hips = new(0f, 0.02f, 0.05f) },
        new(1f, new(10, 6, 20), new(-14, 6, 20, 15), Guard, Guard) { Bend = 4 },
    };

    // Through the air behind the right heel, held out until it lands
    private static readonly Pose[] FlyingKick =
    {
        new(0f, new(40, 6, 70), new(70, 6, 90), Fore, Back) { Bend = 10 },
        new(0.25f, new(78, 10, 125), new(94, 2, 6, -10), Fore, Back) { Bend = -18, Twist = 14, Pitch = -14 },
        new(0.75f, new(80, 10, 125), new(94, 2, 4, -10), Fore, Back) { Bend = -18, Twist = 14, Pitch = -14 },
        new(1f, new(35, 8, 50), new(40, 8, 60), Wide, Wide) { Bend = 14 },
    };

    private static readonly Pose[] ElbowStrike =
    {
        new(0f, new(16, 6, 28), new(-14, 6, 20, 15), Guard, Tucked) { Bend = 4, Twist = -25 },
        new(0.34f, new(26, 6, 34), new(-22, 6, 10, 25), Guard, A(0.35f, 0.15f, 1f, -1f, 0.2f, 0.05f)) { Bend = 10, Twist = 45, Hips = new(0f, -0.06f, 0.04f) },
        new(1f, new(12, 6, 22), new(-12, 6, 20, 15), Guard, Guard) { Bend = 4 },
    };

    // Knee up high, then the heel straight down
    private static readonly Pose[] Stomp =
    {
        new(0f, new(8, 6, 16), new(-6, 6, 14, 8), Guard, Guard) { Bend = 6 },
        new(0.24f, new(-4, 6, 10, 4), new(92, 4, 105, 5), Wide, Wide) { Bend = 4, Hips = new(0f, 0.02f, 0f) },
        new(0.35f, new(-6, 6, 30, 8), new(34, 2, 24, -8), Down, Down) { Bend = 20, Nod = 18, Hips = new(0f, -0.08f, 0.06f) },
        new(0.6f, new(-4, 6, 26, 8), new(30, 2, 24, -6), Down, Down) { Bend = 16, Nod = 14, Hips = new(0f, -0.06f, 0.05f) },
        new(1f, new(8, 6, 16), new(-6, 6, 14, 8), Guard, Guard) { Bend = 4 },
    };

    // The hand turned over and driven back past the hip, with a look over the shoulder
    private static readonly Pose[] ReverseStab =
    {
        new(0f, new(12, 6, 24), new(-10, 6, 20, 12), Guard, Guard) { Bend = 6 },
        new(0.15f, new(16, 6, 28), new(-10, 6, 20, 12), Guard, A(0.1f, -0.3f, 1f, 0f, 0.3f, 1f)) { Bend = 12, Twist = 18, Nod = 4 },
        new(0.33f, new(2, 6, 26), new(-26, 6, 14, 20), Guard, A(0.25f, -0.45f, -0.9f, 0.1f, -0.2f, -1f)) { Bend = 4, Twist = -32, Turn = -55, Hips = new(0f, -0.06f, -0.08f) },
        new(0.55f, new(2, 6, 26), new(-24, 6, 14, 20), Guard, A(0.25f, -0.45f, -0.85f, 0.1f, -0.3f, -0.9f)) { Bend = 4, Twist = -28, Turn = -45, Hips = new(0f, -0.06f, -0.06f) },
        new(1f, new(12, 6, 24), new(-10, 6, 20, 12), Guard, Guard) { Bend = 6 },
    };

    // Adds every clip to the player. The names end in _right or _left where a side leads.
    public static void AddTo(AnimationPlayer player, Skeleton3D skeleton)
    {
        var library = player.GetAnimationLibrary("");
        string path = player.GetNode(player.RootNode).GetPathTo(skeleton);
        void Add(string name, Pose[] poses, bool sides, bool loop = false)
        {
            foreach (bool mirror in sides ? new[] { false, true } : new[] { false })
            {
                string full = sides ? name + (mirror ? "_left" : "_right") : name;
                if (library.HasAnimation(full)) continue; // the game's own clip wins
                library.AddAnimation(full, Build(skeleton, path, mirror ? System.Array.ConvertAll(poses, p => p.Mirrored()) : poses, loop));
            }
        }
        Add("vault_speed", SpeedVault, true);
        Add("vault_lazy", LazyVault, true);
        Add("vault_kong", KongVault, false);
        Add("vault_step", StepVault, false);
        Add("wall_climb", WallClimb, false, true);
        Add("side_aerial", SideAerial, true);
        Add("side_aerial_tuck", SideAerialTuck, true);
        Add("jump_stride", JumpStride, true);
        Add("jump_up", JumpUp, false);
        Add("flinch_head", FlinchHead, false);
        Add("flinch_body", FlinchBody, false);
        Add("flinch_back", FlinchBack, false);
        Add("side_step", SideStep, true);
        Add("supine_aim", Supine, false, true);
        Add("supine_crawl", SupineCrawl, false, true);
        Add("suplex", Suplex, false);
        Add("back_roll", BackRoll, false);
        Add("two_hand_shove", TwoHandShove, false);
        Add("round_off", RoundOff, false);
        Add("forward_roll", ForwardRoll, false);
        Add("push_up", PushUp, false);
        Add("back_dive", BackDive, false, true);
        Add("sit_up", SitUp, false);
        Add("beam_idle", BeamIdle, false, true);
        Add("feet_together", FeetTogether, false, true);
        Add("lean_back", LeanBack, false, true);
        Add("lean_side", LeanSide, true, true);
        Add("wall_spin", WallSpin, false);
        Add("front_kick", FrontKick, false);
        Add("round_kick", RoundKick, false);
        Add("leg_sweep", LegSweep, false);
        Add("knee_strike", KneeStrike, false);
        Add("flying_kick", FlyingKick, false);
        Add("elbow_strike", ElbowStrike, false);
        Add("stomp", Stomp, false);
        Add("reverse_stab", ReverseStab, false);
        foreach (var (name, poses, sides, loop) in Wrestling) Add(name, poses, sides, loop);
        foreach (var (name, poses) in Lucha) Add(name, poses, false);
        foreach (var (name, poses, sides) in Staff) Add(name, poses, sides);
        foreach (var (name, poses, sides, loop) in Capoeira) Add(name, poses, sides, loop);
        foreach (var (name, poses, sides, loop) in Spins) Add(name, poses, sides, loop);
        foreach (var (name, poses, sides, loop) in Gymnastics) Add(name, poses, sides, loop);
        if (library.HasAnimation("backflip") && !library.HasAnimation("backflip_layout")) library.AddAnimation("backflip_layout", Straight(library.GetAnimation("backflip"), Build(skeleton, path, Layout)));
        foreach (var (name, poses, sides, loop) in Submissions.All) Add(name, poses, sides, loop);
        foreach (var (name, poses) in Weapons) Add(name, poses, false);
    }

    // Loops a clip, spreading any gap between its last pose and its first over the whole of it, so it doesn't jolt each time round
    public static void Loop(Animation clip)
    {
        clip.LoopMode = Animation.LoopModeEnum.Linear;
        for (int t = 0; t < clip.GetTrackCount(); t++)
        {
            int keys = clip.TrackGetKeyCount(t);
            if (keys < 3) continue;
            float Part(int k) => (float)(clip.TrackGetKeyTime(t, k) / clip.Length);
            if (clip.TrackGetType(t) == Animation.TrackType.Position3D)
            {
                Vector3 gap = clip.TrackGetKeyValue(t, 0).AsVector3() - clip.TrackGetKeyValue(t, keys - 1).AsVector3();
                if (gap.Length() > 0.02f) for (int k = 1; k < keys; k++) clip.TrackSetKeyValue(t, k, clip.TrackGetKeyValue(t, k).AsVector3() + gap * Part(k));
            }
            else if (clip.TrackGetType(t) == Animation.TrackType.Rotation3D)
            {
                Quaternion gap = (clip.TrackGetKeyValue(t, 0).AsQuaternion() * clip.TrackGetKeyValue(t, keys - 1).AsQuaternion().Inverse()).Normalized();
                if (Mathf.Abs(gap.W) < 0.9995f) for (int k = 1; k < keys; k++) clip.TrackSetKeyValue(t, k, (Quaternion.Identity.Slerp(gap, Part(k)) * clip.TrackGetKeyValue(t, k).AsQuaternion()).Normalized());
            }
        }
    }

    public static Animation Build(Skeleton3D sk, string path, Pose[] poses, bool loop = false)
    {
        var bones = new Dictionary<string, int>();
        for (int i = 0; i < sk.GetBoneCount(); i++)
            foreach (string n in Names) if (sk.GetBoneName(i).EndsWith(n) && !bones.ContainsKey(n)) bones[n] = i;
        var clip = new Animation { Length = 1f, LoopMode = loop ? Animation.LoopModeEnum.Linear : Animation.LoopModeEnum.None };
        var tracks = new Dictionary<int, int>();
        float metre = bones.TryGetValue("HeadTop_End", out int top) ? sk.GetBoneGlobalRest(top).Origin.Y / 1.8f : 1f;
        int hips = bones["Hips"], move = clip.AddTrack(Animation.TrackType.Position3D);
        clip.TrackSetPath(move, $"{path}:{sk.GetBoneName(hips)}");
        clip.TrackSetInterpolationType(move, Animation.InterpolationType.Cubic);

        foreach (var pose in poses)
        {
            clip.PositionTrackInsertKey(move, pose.At, sk.GetBoneRest(hips).Origin + pose.Hips * metre);
            // How far each bone is turned from rest, in the model's directions
            var turns = new Dictionary<int, Quaternion>();
            Quaternion Turn(int bone) { for (; bone >= 0; bone = sk.GetBoneParent(bone)) if (turns.TryGetValue(bone, out var q)) return q; return Quaternion.Identity; }
            void Set(string name, Quaternion turn) { if (bones.TryGetValue(name, out int b)) turns[b] = turn.Normalized(); }
            Quaternion About(Vector3 axis, float degrees) => new(axis, Mathf.DegToRad(degrees));
            Vector3 Along(string from, string to) => (sk.GetBoneGlobalRest(bones[to]).Origin - sk.GetBoneGlobalRest(bones[from]).Origin).Normalized();

            Quaternion pelvis = About(Vector3.Up, pose.Yaw) * About(Vector3.Right, pose.Pitch) * About(Vector3.Back, -pose.Roll);
            Set("Hips", pelvis);
            Quaternion spine = pelvis;
            foreach (string n in new[] { "Spine", "Spine1", "Spine2" })
                Set(n, spine *= About(Vector3.Up, pose.Twist / 3f) * About(Vector3.Right, pose.Bend / 3f) * About(Vector3.Back, -pose.Side / 3f));
            Set("Neck", spine * About(Vector3.Up, pose.Turn * 0.4f) * About(Vector3.Right, pose.Nod * 0.4f));
            Set("Head", spine * About(Vector3.Up, pose.Turn) * About(Vector3.Right, pose.Nod));

            foreach (var (side, sign, leg, arm) in new[] { ("Left", 1f, pose.Left, pose.LeftArm), ("Right", -1f, pose.Right, pose.RightArm) })
            {
                Quaternion thigh = pelvis * About(Vector3.Back, sign * leg.Out) * About(Vector3.Right, -leg.Flex), shin = thigh * About(Vector3.Right, leg.Knee);
                Set(side + "UpLeg", thigh);
                Set(side + "Leg", shin);
                Set(side + "Foot", shin * About(Vector3.Right, leg.Toe));
                // Arms are aimed: the shortest turn from where the bone lies at rest
                Vector3 Aim(Vector3 v) => new Vector3(v.X * sign, v.Y, v.Z).Normalized();
                Quaternion upper = spine * new Quaternion(Along(side + "Arm", side + "ForeArm"), Aim(arm.Upper));
                Vector3 now = upper * Along(side + "ForeArm", side + "Hand");
                Set(side + "Arm", upper);
                Set(side + "ForeArm", new Quaternion(now, (spine * Aim(arm.Fore)).Normalized()) * upper);
            }

            foreach (string n in Names)
            {
                if (n == "HeadTop_End" || !bones.TryGetValue(n, out int bone)) continue;
                if (!tracks.TryGetValue(bone, out int track))
                {
                    tracks[bone] = track = clip.AddTrack(Animation.TrackType.Rotation3D);
                    clip.TrackSetPath(track, $"{path}:{sk.GetBoneName(bone)}");
                    clip.TrackSetInterpolationType(track, Animation.InterpolationType.Cubic);
                }
                int parent = sk.GetBoneParent(bone);
                Quaternion Rest(int b) => b < 0 ? Quaternion.Identity : sk.GetBoneGlobalRest(b).Basis.GetRotationQuaternion();
                clip.RotationTrackInsertKey(track, pose.At, ((Turn(parent) * Rest(parent)).Inverse() * (Turn(bone) * Rest(bone))).Normalized());
            }
        }
        return clip;
    }

    private static readonly string[] Names = { "Hips", "Spine", "Spine1", "Spine2", "Neck", "Head", "HeadTop_End", "LeftShoulder", "RightShoulder",
        "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot", "LeftToeBase", "RightUpLeg", "RightLeg", "RightFoot", "RightToeBase" };

    // The ground speed a walk or run clip was made for, in skeleton units per second at normal rate: how fast its feet go
    // back while they are down. Play it at speed / (this * the skeleton's scale) and the feet don't skate.
    // way: +1 for a clip that goes forward, -1 for one that goes backward.
    public static float GaitSpeed(AnimationPlayer player, Skeleton3D sk, string name, float way = 1f)
    {
        const int samples = 48;
        float length = (float)player.GetAnimation(name).Length, step = length / samples;
        var speeds = new List<float>();
        player.Play(name);
        foreach (string side in new[] { "LeftFoot", "RightFoot" })
        {
            int foot = -1;
            for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(side)) foot = i;
            if (foot < 0) return 0f;
            var at = new Vector3[samples];
            float low = float.MaxValue;
            for (int i = 0; i < samples; i++)
            {
                player.Seek(i * step, true);
                at[i] = sk.GetBoneGlobalPose(foot).Origin;
                low = Mathf.Min(low, at[i].Y);
            }
            for (int i = 0; i < samples; i++)
            {
                Vector3 next = at[(i + 1) % samples];
                float back = (at[i].Z - next.Z) / step * way;
                if (at[i].Y < low + 0.05f && next.Y < low + 0.05f && back > 0f) speeds.Add(back);
            }
        }
        if (speeds.Count == 0) return 0f;
        speeds.Sort();
        return speeds[speeds.Count / 2];
    }
}
