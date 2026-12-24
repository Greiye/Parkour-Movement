using System;
using Godot;

namespace ParkourMovement;

// The body behind a two-handed staff, and a pole vault. The hands are put on the staff afterwards.
public static partial class PoseClips
{
    // Degrees turned to the left, this far through the whirl
    public static float WhirlTurn(float along) => 360f * Mathf.SmoothStep(0.08f, 0.8f, along);

    private static readonly Pose[] StaffSweep =
    {
        new(0f, new(16, 8, 26), new(-10, 8, 24, 10), Guard, Guard) { Bend = 6 },
        new(0.2f, new(6, 10, 24), new(8, 14, 36), Guard, Guard) { Bend = 6, Twist = -38, Hips = new(-0.04f, -0.08f, -0.04f) },
        new(0.43f, new(38, 12, 48), new(-24, 12, 22, 22), Guard, Guard) { Bend = 10, Twist = 6, Hips = new(0.03f, -0.13f, 0.08f) },
        new(0.6f, new(42, 14, 54), new(-28, 10, 26, 28), Guard, Guard) { Bend = 9, Twist = 46, Hips = new(0.05f, -0.14f, 0.09f) },
        new(1f, new(16, 8, 26), new(-10, 8, 24, 10), Guard, Guard) { Bend = 6 },
    };

    private static readonly Pose[] StaffSmash =
    {
        new(0f, new(16, 8, 26), new(-10, 8, 24, 10), Guard, Guard) { Bend = 6 },
        new(0.32f, new(30, 6, 45), new(-12, 8, 14, 8), Up, Up) { Bend = -16, Nod = 6, Hips = new(0f, 0f, -0.05f) },
        new(0.5f, new(62, 8, 72), new(-26, 8, 20, 28), Fore, Fore) { Bend = 32, Nod = -12, Hips = new(0f, -0.2f, 0.12f) },
        new(0.72f, new(64, 8, 78), new(-26, 8, 24, 30), Fore, Fore) { Bend = 36, Nod = -14, Hips = new(0f, -0.23f, 0.12f) },
        new(1f, new(16, 8, 26), new(-10, 8, 24, 10), Guard, Guard) { Bend = 6 },
    };

    private static readonly Pose[] StaffLow =
    {
        new(0f, new(16, 8, 26), new(-10, 8, 24, 10), Guard, Guard) { Bend = 6 },
        new(0.22f, new(62, 22, 92), new(28, 30, 88, 20), Guard, Guard) { Bend = 22, Twist = -36, Nod = -12, Hips = new(-0.03f, -0.38f, 0f) },
        new(0.42f, new(82, 20, 108), new(8, 26, 86, 30), Guard, Guard) { Bend = 28, Twist = 8, Nod = -14, Hips = new(0.03f, -0.44f, 0.05f) },
        new(0.6f, new(80, 22, 104), new(4, 24, 82, 30), Guard, Guard) { Bend = 24, Twist = 46, Nod = -12, Hips = new(0.05f, -0.42f, 0.05f) },
        new(1f, new(16, 8, 26), new(-10, 8, 24, 10), Guard, Guard) { Bend = 6 },
    };

    // Round once on the left foot
    private static readonly Pose[] StaffWhirl = Array.ConvertAll(new[] { 0f, 0.1f, 0.18f, 0.25f, 0.32f, 0.38f, 0.44f, 0.5f, 0.56f, 0.63f, 0.7f, 0.8f, 1f }, at =>
    {
        float mid = Mathf.Sin(Mathf.Clamp((at - 0.05f) / 0.8f, 0f, 1f) * Mathf.Pi);
        return new Pose(at, new(16 + 14 * mid, 8 + 6 * mid, 26 + 22 * mid), new(-10 + 24 * mid, 8 + 16 * mid, 24 + 40 * mid, 10), Guard, Guard) { Yaw = WhirlTurn(at), Bend = 6, Hips = new(0f, -0.1f * mid, 0f) };
    });

    // Knees up on the way down, the feet under it again as it lands
    private static readonly Pose[] StaffDrop =
    {
        new(0f, new(60, 10, 95, 15), new(38, 10, 88, 20), Up, Up) { Bend = -12 },
        new(0.4f, new(74, 12, 105, 15), new(52, 12, 98, 20), Up, Up) { Bend = -6 },
        new(0.56f, new(70, 12, 88), new(10, 10, 60, 25), Fore, Fore) { Bend = 34, Nod = -12, Hips = new(0f, -0.26f, 0.06f) },
        new(0.76f, new(74, 12, 96), new(6, 10, 66, 28), Fore, Fore) { Bend = 36, Nod = -14, Hips = new(0f, -0.3f, 0.06f) },
        new(1f, new(16, 8, 26), new(-10, 8, 24, 10), Guard, Guard) { Bend = 6 },
    };

    // Off one foot, the legs swung up ahead of the pole, over the top, and down for whatever comes next
    private static readonly Pose[] PoleVault =
    {
        new(0f, new(-18, 6, 12, 25), new(72, 6, 88), Up, Up) { Bend = -4 },
        new(0.2f, new(48, 7, 78, 10), new(86, 7, 100), Fore, Up) { Bend = -10, Pitch = -18 },
        new(0.42f, new(104, 8, 58, 20), new(98, 8, 48, 20), Fore, Fore) { Bend = 10, Pitch = -34, Hips = new(0f, 0.05f, 0f) },
        new(0.64f, new(84, 8, 34, 20), new(70, 8, 30, 20), Fore, Fore) { Bend = 20, Pitch = -12, Twist = 14 },
        new(0.85f, new(34, 8, 46, 10), new(10, 8, 36, 15), Loose, Fore) { Bend = 12, Pitch = 4 },
        new(1f, new(28, 8, 52, 10), new(-4, 8, 40, 20), Loose, Loose) { Bend = 10 },
    };

    private static readonly (string Name, Pose[] Poses, bool Sides)[] Staff =
        { ("staff_sweep", StaffSweep, true), ("staff_smash", StaffSmash, false), ("staff_low", StaffLow, false), ("staff_whirl", StaffWhirl, false), ("staff_drop", StaffDrop, false), ("pole_vault", PoleVault, false) };
}
