using Godot;
using ParkourClasses;

// Slower looking while aiming, and a little help for the stick. It never snaps and never fires.
public partial class DemoPlayer
{
    public bool AimAssist { get; set; } = true;
    public float AssistStrength { get; set; } = 1f;
    public float AimLookSpeed { get; set; } = 0.6f;         // times the usual, down the sights

    public const float AssistAngle = 2.5f, AssistSlow = 0.4f, AssistFollow = 0.25f, AssistRange = 25f;     // degrees, shares, metres

    public Combatant Assisted { get; private set; }         // who the view is near enough to
    private Vector2 _assistedAt;

    private static Vector2 Angles(Vector3 way) => new(Mathf.Atan2(-way.X, -way.Z), Mathf.Atan2(way.Y, (way with { Y = 0f }).Length()));

    // How fast the stick may turn the view just now, after following whoever is under it
    private float AimLook(bool pad)
    {
        if (!Weapons.IsAiming) { Assisted = null; return 1f; }
        var was = Assisted;
        Assisted = pad && AimAssist ? NearSights() : null;
        if (Assisted == null) return AimLookSpeed;
        Vector2 at = Angles(Assisted.PointOn(BodyZone.Torso) - Camera.Camera.GlobalPosition);
        if (was == Assisted)
        {
            float share = AssistFollow * AssistStrength;
            RotateY(Mathf.AngleDifference(_assistedAt.X, at.X) * share);
            Camera.AddPitch((at.Y - _assistedAt.Y) * share);
        }
        _assistedAt = at;
        return AimLookSpeed * (1f - AssistSlow * AssistStrength);
    }

    private Combatant NearSights()
    {
        Vector3 eye = Camera.Camera.GlobalPosition, ahead = -Camera.Camera.GlobalBasis.Z;
        Combatant best = null;
        float least = Mathf.DegToRad(AssistAngle);
        foreach (var foe in Classes.Foes(AssistRange))
        {
            Vector3 to = foe.PointOn(BodyZone.Torso);
            float off = ahead.AngleTo(to - eye);
            if (off >= least) continue;
            var hit = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(eye, to, 1, [GetRid(), foe.Body.GetRid()]));
            if (hit.Count == 0) (best, least) = (foe, off);
        }
        return best;
    }
}
