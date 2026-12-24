using Godot;

namespace ParkourMovement;

// Gymnastics. The host turns the whole body over (ParkourMotor.GymTurn); these only place the limbs on the way.
public static partial class PoseClips
{
    private static readonly Arm Overhead = A(0.28f, 0.95f, 0.12f, 0.08f, 1f, 0.05f), Spread = A(0.55f, 0.82f, 0.05f, 0.4f, 0.92f, 0.05f),
        AtHip = A(0.45f, -0.8f, -0.3f, -0.55f, -0.45f, 0.55f), Folded = A(0.35f, -0.75f, 0.1f, -0.75f, 0.35f, 0.5f), ByEars = A(0.35f, 0.75f, 0.45f, 0.1f, 0.35f, -0.9f),
        Scoop = A(0.3f, -0.55f, 0.75f, 0.1f, 0.3f, 0.95f);

    // To the right: that hand first, the legs straddled over the top
    private static readonly Pose[] Cartwheel =
    {
        new(0f, new(4, 10, 10), new(16, 24, 26), Spread, Spread) { Side = -5, Bend = 4 },
        new(0.2f, new(2, 44, 6, 30), new(14, 40, 34), Spread, Spread) { Side = -16, Bend = 6 },
        new(0.36f, new(4, 60, 3, 38), new(4, 52, 6, 38), Spread, Spread) { Side = -8, Nod = -14 },
        new(0.5f, new(3, 62, 3, 38), new(3, 62, 3, 38), Spread, Spread) { Nod = -18 },
        new(0.66f, new(4, 52, 6, 30), new(4, 60, 3, 38), Spread, Spread) { Side = 8, Nod = -10 },
        new(0.82f, new(18, 38, 36), new(2, 46, 8, 28), Spread, Wide) { Side = 14, Bend = 8 },
        new(1f, new(22, 12, 34), new(8, 14, 16), Wide, Wide) { Side = 2, Bend = 8, Hips = new(0f, -0.03f, 0f) },
    };

    // The legs scissored into a kick: the far heel comes over and down in front
    private static readonly Pose[] CartwheelKick =
    {
        new(0f, new(-6, 8, 14), new(22, 22, 32), Spread, Spread) { Side = -8, Bend = 6 },
        new(0.2f, new(-18, 50, 6, 20), new(20, 34, 40), Spread, Spread) { Side = -18, Bend = 8 },
        new(0.38f, new(20, 76, 2, 10), new(30, 26, 62, 20), Spread, Spread) { Side = -6, Nod = -14 },
        new(0.52f, new(46, 70, 2, -10), new(36, 18, 74, 20), Spread, Spread) { Side = 4, Nod = -18 },
        new(0.66f, new(56, 44, 10, -5), new(-6, 60, 8, 20), Spread, Spread) { Side = 10, Nod = -10 },
        new(0.82f, new(26, 28, 44), new(4, 48, 12, 20), Guard, Wide) { Side = 12, Bend = 12 },
        new(1f, new(22, 12, 34), new(6, 12, 18), Guard, Guard) { Bend = 8, Hips = new(0f, -0.05f, 0f) },
    };

    private static Pose[] Arms(Pose[] poses, Arm? left, Arm? right) =>
        System.Array.ConvertAll(poses, p => p with { LeftArm = left ?? p.LeftArm, RightArm = right ?? p.RightArm });

    // Hurdle step, legs over split, together and arched off the hands
    private static readonly Pose[] Handspring =
    {
        new(0f, new(38, 5, 48), new(-18, 5, 18, 20), Overhead, Overhead) { Bend = 8 },
        new(0.2f, new(64, 6, 34), new(-24, 6, 10, 30), Overhead, Overhead) { Bend = 22 },
        new(0.32f, new(24, 6, 16, 25), new(-22, 6, 6, 35), Overhead, Overhead) { Bend = 4, Nod = -20 },
        new(0.43f, new(-10, 4, 6, 38), new(-20, 4, 6, 38), Overhead, Overhead) { Bend = -14, Nod = -24 },
        new(0.66f, new(-36, 5, 30, 25), new(-38, 5, 34, 25), Overhead, Overhead) { Bend = -26, Nod = -24 },
        new(0.86f, new(-8, 7, 34), new(-10, 7, 36), Overhead, Overhead) { Bend = -14, Nod = -6 },
        new(1f, new(34, 8, 52), new(30, 8, 48), Fore, Fore) { Bend = 8, Hips = new(0f, -0.07f, 0f) },
    };

    // Off the left foot, the right heel swung back and over; down on the right with the left already striding out
    private static readonly Pose[] Webster =
    {
        new(0f, new(16, 5, 26), new(-22, 5, 14, 20), Overhead, Overhead) { Bend = 4 },
        new(0.16f, new(-4, 6, 8, 35), new(-52, 6, 10, 30), Reach, Reach) { Bend = 26, Nod = 12 },
        new(0.4f, new(52, 7, 74, 20), new(-34, 7, 16, 30), Tucked, Tucked) { Bend = 34, Nod = 18 },
        new(0.62f, new(66, 7, 86, 15), new(6, 7, 18, 20), Tucked, Tucked) { Bend = 28, Nod = 8 },
        new(0.82f, new(30, 7, 70), new(26, 6, 14), Wide, Wide) { Bend = 10 },
        new(1f, new(-12, 5, 48, 15), new(24, 5, 28), Fore, Back) { Bend = 10 },
    };

    // Knees over the head onto the shoulders, then both legs whipped up and round so the hips fly and the feet come under
    private static readonly Pose[] KipUp =
    {
        new(0f, new(42, 9, 95, 10), new(35, 9, 85, 10), Ready, Ready) { Pitch = -90, Bend = 10, Nod = 42, Hips = new(0f, -0.8f, 0f) },
        new(0.2f, new(128, 5, 46, 20), new(128, 5, 46, 20), ByEars, ByEars) { Pitch = -116, Bend = 24, Nod = 34, Hips = new(0f, -0.68f, -0.06f) },
        new(0.4f, new(140, 5, 22, 25), new(140, 5, 22, 25), ByEars, ByEars) { Pitch = -140, Bend = 24, Nod = 40, Hips = new(0f, -0.5f, -0.12f) },
        new(0.55f, new(62, 5, 6, 30), new(62, 5, 6, 30), ByEars, ByEars) { Pitch = -112, Bend = 2, Nod = 20, Hips = new(0f, -0.42f, 0f) },
        new(0.7f, new(-14, 7, 52, 25), new(-14, 7, 52, 25), Overhead, Overhead) { Pitch = -66, Bend = -26, Nod = 4, Hips = new(0f, -0.3f, 0.12f) },
        new(0.84f, new(14, 9, 76), new(14, 9, 76), Scoop, Scoop) { Pitch = -28, Bend = -12, Hips = new(0f, -0.3f, 0.12f) },
        new(1f, new(34, 9, 54), new(28, 9, 46), Fore, Fore) { Bend = 14, Hips = new(0f, -0.1f, 0f) },
    };

    // Held out in a line from fingers to toes; arms in for the twist
    private static readonly Pose[] Layout = { new(0f, new(-14, 3, 4, 38), new(-14, 3, 4, 38), Tucked, Tucked) { Bend = -14, Nod = -14 } };

    // The same turn over with the body in that pose
    private static Animation Straight(Animation flip, Animation pose)
    {
        var clip = (Animation)flip.Duplicate();
        for (int t = clip.GetTrackCount() - 1; t >= 0; t--)
        {
            string bone = clip.TrackGetPath(t).GetConcatenatedSubNames();
            int with = pose.FindTrack(clip.TrackGetPath(t), Animation.TrackType.Rotation3D);
            if (bone.EndsWith("Hips") || clip.TrackGetType(t) != Animation.TrackType.Rotation3D || with < 0) continue;
            Quaternion held = pose.TrackGetKeyValue(with, 0).AsQuaternion();
            for (int k = 0; k < clip.TrackGetKeyCount(t); k++) clip.TrackSetKeyValue(t, k, held);
        }
        return clip;
    }

    // One leg kicks up, the other follows and closes; played backward it comes down again
    private static readonly Pose[] HandstandUp =
    {
        new(0f, new(20, 5, 26), new(-10, 5, 12), Overhead, Overhead) { Bend = 6 },
        new(0.35f, new(72, 6, 44), new(-30, 5, 6, 30), Overhead, Overhead) { Bend = 24 },
        new(0.68f, new(36, 5, 40, 30), new(-24, 5, 4, 36), Overhead, Overhead) { Bend = 8, Nod = -22 },
        new(1f, new(-4, 4, 4, 38), new(-4, 4, 4, 38), Overhead, Overhead) { Bend = -6, Nod = -30 },
    };

    // The legs drift a little against the hands' steps
    private static readonly Pose[] HandstandWalk =
    {
        new(0f, new(-14, 6, 14, 36), new(-2, 6, 4, 38), Overhead, Overhead) { Bend = -7, Nod = -30, Side = 3 },
        new(0.5f, new(-2, 6, 4, 38), new(-14, 6, 14, 36), Overhead, Overhead) { Bend = -7, Nod = -30, Side = -3 },
        new(1f, new(-14, 6, 14, 36), new(-2, 6, 4, 38), Overhead, Overhead) { Bend = -7, Nod = -30, Side = 3 },
    };

    private static readonly Pose[] HandstandOver =
    {
        new(0f, new(-4, 4, 4, 38), new(-4, 4, 4, 38), Overhead, Overhead) { Bend = -6, Nod = -30 },
        new(0.35f, new(34, 5, 8, 32), new(-46, 6, 22, 30), Overhead, Overhead) { Bend = -26, Nod = -30 },
        new(0.68f, new(44, 6, 10, 20), new(-34, 7, 52, 10), Overhead, Overhead) { Bend = -30, Nod = -26 },
        new(1f, new(30, 6, 24), new(-6, 7, 24), Fore, Wide) { Bend = 4, Hips = new(0f, -0.03f, 0f) },
    };

    // Held out long from the bar, toes pointed
    private static readonly Pose[] GiantSwing =
    {
        new(0f, new(-6, 3, 2, 40), new(-6, 3, 2, 40), Overhead, Overhead) { Bend = -6, Nod = -8 },
        new(1f, new(-6, 3, 2, 40), new(-6, 3, 2, 40), Overhead, Overhead) { Bend = -6, Nod = -8 },
    };

    // Down on one foot and both hands, the other leg straight and round the full circle
    private static Pose Circling(float at, float turn) =>
        new(at, new(116, 18, 146, 14), new(76, 42, 0, 24), A(0.3f, -0.3f, 0.95f, 0.15f, -0.4f, 0.95f), A(0.3f, -0.3f, 0.95f, 0.15f, -0.4f, 0.95f)) { Bend = 58, Nod = -34, Round = turn, Hips = new(0f, -0.64f, 0f) };
    private static readonly Pose[] LegCircles =
        [Circling(0f, 0f), Circling(0.12f, 20f), Circling(0.3f, 105f), Circling(0.48f, 195f), Circling(0.66f, 280f), Circling(0.82f, 345f), Circling(1f, 360f)];

    private static readonly Arm Salute = A(0.55f, 1f, 0.05f, 0.35f, 1f, -0.05f);
    // Feet together and still, the knees taking it, then up with the arms high
    private static readonly Pose[] StickLanding =
    {
        new(0f, new(58, 5, 84), new(58, 5, 84), Reach, Reach) { Bend = 30, Nod = -14, Hips = new(0f, -0.26f, -0.06f) },
        new(0.25f, new(52, 5, 76), new(52, 5, 76), LevelUp, LevelUp) { Bend = 22, Nod = -10, Hips = new(0f, -0.21f, -0.05f) },
        new(0.55f, new(2, 4, 4), new(2, 4, 4), Salute, Salute) { Bend = -10, Nod = -10 },
        new(0.85f, new(2, 4, 4), new(2, 4, 4), Salute, Salute) { Bend = -10, Nod = -10 },
        new(1f, new(4, 5, 8), new(4, 5, 8), Loose, Loose),
    };

    private static readonly (string, Pose[], bool, bool)[] Gymnastics =
    {
        ("leg_circles", LegCircles, false, false),
        ("stick_landing", StickLanding, false, false),
        ("cartwheel", Cartwheel, true, false),
        ("cartwheel_near", Arms(Cartwheel, AtHip, null), true, false),    // on the leading hand
        ("cartwheel_far", Arms(Cartwheel, null, Folded), true, false),    // on the other one
        ("cartwheel_kick", CartwheelKick, true, false),
        ("handspring", Handspring, false, false),
        ("webster", Webster, false, false),
        ("kip_up", KipUp, false, false),
        ("handstand_up", HandstandUp, false, false),
        ("handstand", HandstandWalk, false, true),
        ("handstand_over", HandstandOver, false, false),
        ("giant_swing", GiantSwing, false, true),
    };
}
