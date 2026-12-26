using Godot;

namespace ParkourClasses;

// Leaning out over an edge to shoot at what is below it.
public partial class ClassController
{
    [Export] public bool LeansOut { get; set; } = true;
    public float LeaningOut { get; private set; }                       // 0..1
    public float HipsAhead => 0.18f * LeaningOut;                       // metres the hips go forward while the feet stay

    private const float LeanFrom = 50f, LeanAll = 35f, EdgeWithin = 0.6f, HipsLower = 0.13f;     // degrees down it starts, degrees the back bends, metres
    private float _edgeLook;
    private bool _atEdge;

    public BodyLean LedgeLean => new BodyLean(0f, Mathf.DegToRad(LeanAll), 0f, HipsLower) * LeaningOut;
    // Where that brings the shoulders and the eyes to from where they were, in the world
    public Vector3 LeanedOut => Self.Facing * (HipsAhead + 0.45f * Mathf.Sin(Mathf.DegToRad(LeanAll) * LeaningOut)) + Vector3.Down * (HipsLower + 0.45f * (1f - Mathf.Cos(Mathf.DegToRad(LeanAll)))) * LeaningOut;

    private void TickLean(float dt)
    {
        bool aims = Weapons is { IsAiming: true } or { IsRaised: true, IsSwinging: false } || (InCombat && Kit is { Aims: true });
        bool ready = LeansOut && Pad == null && Able && aims && AimPitch < -Mathf.DegToRad(LeanFrom) && Motor.FreeToAct && !Motor.IsCrouching && Self.Body.IsOnFloor() && (Self.Body.Velocity with { Y = 0f }).Length() < 1.5f;
        if (ready && (_edgeLook -= dt) <= 0f) (_edgeLook, _atEdge) = (0.1f, AtEdge());
        LeaningOut = Mathf.MoveToward(LeaningOut, ready && _atEdge ? 1f : 0f, dt / 0.25f);
        if (!ready) _edgeLook = 0f;
    }

    // Ground underfoot, a drop ahead, and nothing in the way of the upper body
    private bool AtEdge()
    {
        Vector3 feet = Self.Body.GlobalPosition, ahead = Self.Facing * EdgeWithin, down = Vector3.Down * 1.2f, up = Vector3.Up * 0.3f;
        return !Area.Ray(Self, feet + ahead + up, feet + ahead + down, out _, out _, out _)
            && !Area.Ray(Self, feet + Vector3.Up * 1.2f, feet + ahead * 1.4f + Vector3.Up * 1.2f, out _, out _, out _);
    }
}
