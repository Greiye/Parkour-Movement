using Godot;

namespace ParkourClasses;

// Where a sword is held, with no nodes involved. Everything is in the body's own space: right is +X, ahead is -Z, metres, feet at the origin.
// The blade runs along the pose's -Z from its origin, the grip.
public static class BladePose
{
    public const float Guard = 0.1f, Tip = 0.95f;       // metres along the blade: where the crossguard is, and the point
    private const float Arm = 0.66f, Middle = 0.5f;
    private static readonly Vector3 Shoulder = new(0.18f, 1.4f, 0.05f);

    // With the button let go: point forward, low enough to see over
    public static readonly Transform3D Neutral = Held(new(0.2f, 1f, -0.36f), new(-0.12f, 0.45f, -0.85f), Vector3.Back);
    // Knocked silly: the point droops
    public static readonly Transform3D Slack = Held(new(0.32f, 0.92f, -0.22f), new(0.15f, -0.55f, -0.75f), Vector3.Back);
    // Blades crossed: up and across, so two of them facing each other make an X
    public static readonly Transform3D Crossed = Held(new(0.14f, 1.12f, -0.36f), new(-0.3f, 0.75f, -0.45f), Vector3.Back);

    private static Transform3D Held(Vector3 grip, Vector3 way, Vector3 thumb) => new(Basis.LookingAt(way.Normalized(), thumb), InReach(grip));
    private static Vector3 InReach(Vector3 grip) => Shoulder + (grip - Shoulder).LimitLength(Arm);

    // The blade across this spot: (1, 0) is the holder's right, (0, 1) overhead. It stands up at the sides and lies flat across the top.
    // The far side of the point can lie either way there, so it stays as it was (flipped) until well past.
    public static Transform3D At(Vector2 spot, ref bool flipped)
    {
        float far = Mathf.Min(1f, spot.Length());
        if (far < 0.05f) return Neutral;
        float angle = Mathf.RadToDeg(spot.Angle());
        if (angle < -90f) angle += 360f;                            // -90..270
        if (flipped ? angle is > -55f and < 104f : angle is > 120f or < -80f) flipped = !flipped;
        float lie = Mathf.DegToRad(flipped ? angle - 90f : angle + 90f);
        Vector3 way = new Vector3(Mathf.Cos(lie), Mathf.Sin(lie), -0.35f).Normalized(), middle = new(spot.X * 0.42f, 1.3f + spot.Y * (spot.Y > 0f ? 0.46f : 0.5f), -0.52f);
        Vector3 grip = InReach(middle - way * Middle);
        var there = Held(grip, middle - grip, Vector3.Back);        // still across the same spot when the arm is too short
        return Neutral.InterpolateWith(there, Mathf.SmoothStep(0.1f, 0.75f, far));
    }

    // A cut from this side right across to the other, or a thrust when there is no side. t from 0 to 1
    public static Transform3D Cut(Vector2 from, float t)
    {
        if (from.LengthSquared() < 0.01f)
        {
            Vector3 back = new(0.24f, 1.2f, -0.12f), out_ = new(0.05f, 1.34f, -0.76f);
            Vector3 grip = InReach(back.Lerp(out_, t));
            return Held(grip, new Vector3(0f, 1.32f, -1.9f) - grip, Vector3.Up);
        }
        Vector3 side = new Vector3(from.X, from.Y, 0f).Normalized();
        float turn = Mathf.DegToRad(Mathf.Lerp(108f, -85f, t));
        Vector3 way = Vector3.Forward * Mathf.Cos(turn) + side * Mathf.Sin(turn), thumb = Vector3.Back * Mathf.Sin(turn) + side * Mathf.Cos(turn);
        return Held(new Vector3(0.08f, 1.28f, -0.32f) + side * Mathf.Lerp(0.3f, -0.3f, t) + Vector3.Forward * 0.28f * Mathf.Cos(turn), way, thumb);
    }

    // Along the blade, from 0 at the crossguard to 1 at the point
    public static Vector3 On(Transform3D pose, float along) => pose.Origin - pose.Basis.Z * Mathf.Lerp(Guard, Tip, along);

    // How near two segments come, and how far along each that is, 0..1
    public static float Gap(Vector3 a, Vector3 b, Vector3 c, Vector3 d, out float onFirst, out float onSecond)
    {
        Vector3 u = b - a, v = d - c, w = a - c;
        float uu = u.Dot(u), vv = v.Dot(v), uv = u.Dot(v), uw = u.Dot(w), vw = v.Dot(w), flat = uu * vv - uv * uv;
        onFirst = flat > 1e-6f ? Mathf.Clamp((uv * vw - uw * vv) / flat, 0f, 1f) : 0f;
        onSecond = vv > 1e-6f ? Mathf.Clamp((uv * onFirst + vw) / vv, 0f, 1f) : 0f;
        onFirst = uu > 1e-6f ? Mathf.Clamp((uv * onSecond - uw) / uu, 0f, 1f) : 0f;
        return (a + u * onFirst).DistanceTo(c + v * onSecond);
    }
}
