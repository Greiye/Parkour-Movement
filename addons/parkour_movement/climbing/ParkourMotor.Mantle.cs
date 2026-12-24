using System;
using Godot;

namespace ParkourMovement;

// Mantling: climbing onto a ledge within reach.
public partial class ParkourMotor
{
    [ExportGroup("Mantle")]
    [Export] public float ChestHeight { get; set; } = 0.6f;   // wall probe height above feet
    [Export] public float WallReach { get; set; } = 0.8f;
    [Export] public float MinLedgeHeight { get; set; } = 0.6f;
    [Export] public float ClimbExitSpeed { get; set; } = 2.5f;  // carried out of a mantle or ledge climb while pushing on
    [Export] public float MantleBaseDuration { get; set; } = 0.45f;
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask { get; set; } = 1;

    public event Action MantleStarted;
    public event Action MantleEnded;

    public bool IsMantling { get; private set; }
    public float MantleProgress => Mathf.Clamp(_mantleElapsed / Mathf.Max(_mantleDuration, 0.01f), 0f, 1f);
    public Vector3 MantleEdge { get; private set; }             // where the hands go
    public Vector3 MantleNormal { get; private set; }

    private Vector3 _mantleStart;
    private Vector3 _mantleEnd;
    private float _mantleElapsed;
    private Vector3 _mantleEdge, _mantleNormal, _wish;
    private float _mantleDuration;

    // On the way up the hands go onto the top as soon as it is about waist high, if the jump won't clear it.
    // Waiting for the top of the jump would leave the body hanging in the air beside something it could already lean on.
    private bool TimeToMantle(Vector3 velocity, Vector3 top)
    {
        if (velocity.Y <= 0.5f) return true;
        float up = top.Y - Body.GlobalPosition.Y, rise = RiseLeft(velocity);
        return up <= 1.05f && rise < up + 0.05f;
    }

    // How much further up this jump goes
    private static float RiseLeft(Vector3 velocity) => velocity.Y * velocity.Y / (2f * ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle());

    // lift: looks from this much higher up than the body is
    private bool TryFindLedge(AgilityRow row, out Vector3 top, float lift = 0f)
    {
        top = default;
        if (!row.Has(Maneuver.Mantle)) return false;

        Vector3 feet = Body.GlobalPosition + Vector3.Up * lift;
        Vector3 fwd = -Body.GlobalBasis.Z;
        fwd = new Vector3(fwd.X, 0f, fwd.Z).Normalized();

        // 1) Wall at chest height
        Vector3 chest = feet + Vector3.Up * ChestHeight;
        if (!Cast(chest, chest + fwd * WallReach, out Vector3 wallPoint, out Vector3 face, out _)) return false;

        // 2) Top surface just past the wall face, within reach
        float maxH = row.MantleMaxHeight;
        // (a sloping or rounded face has its top further in)
        Vector3 surface = default;
        bool found = false;
        for (float d = 0.25f; d < 0.8f && !found; d += 0.2f)
        {
            Vector3 from = new Vector3(wallPoint.X, feet.Y + maxH + 0.3f, wallPoint.Z) + fwd * d;
            found = Cast(from, new Vector3(from.X, feet.Y + MinLedgeHeight, from.Z), out surface, out Vector3 up, out _)
                && up.Y > 0.7f && surface.Y - feet.Y >= MinLedgeHeight && surface.Y - feet.Y <= maxH;
            if (face.Y < 0.1f) break;
        }
        if (!found) return false;

        // 3) Headroom above the ledge
        Vector3 head = surface + Vector3.Up * 0.05f;
        if (Cast(head, head + Vector3.Up * 1.8f, out _, out _, out _)) return false;

        top = surface + Vector3.Up * 0.02f;
        _mantleNormal = Flat(face).Normalized();
        _mantleEdge = new Vector3(wallPoint.X, surface.Y, wallPoint.Z);
        if (face.Y >= 0.1f) _mantleEdge = surface + _mantleNormal * 0.1f;
        return true;
    }

    private void BeginMantle(Vector3 top, AgilityRow row)
    {
        IsMantling = true;
        _mantleStart = Body.GlobalPosition;
        _mantleEnd = top;
        (MantleEdge, MantleNormal) = (_mantleEdge, _mantleNormal);
        _mantleElapsed = 0f;
        _mantleDuration = MantleBaseDuration * row.ManeuverTime;
        _dashTimer = 0f;
        _jumpLock = 0f;
        Body.Velocity = Vector3.Zero;
        MantleStarted?.Invoke();
    }

    // Pushing forward through a climb comes out of it already moving
    private Vector3 ClimbExit() => Flat(_wish) * ScaleGroundSpeed(ClimbExitSpeed);

    private void StepMantle(float dt)
    {
        _mantleElapsed += dt;
        float t = Mathf.Clamp(_mantleElapsed / _mantleDuration, 0f, 1f);

        Body.GlobalPosition = ClimbPath(_mantleStart, _mantleEnd, t);
        Body.Velocity = Vector3.Zero;

        if (t >= 1f)
        {
            IsMantling = false;
            Body.Velocity = ClimbExit();
            _wasOnFloor = true;
            ResetAirCounters();
            MantleEnded?.Invoke();
        }
    }
}
