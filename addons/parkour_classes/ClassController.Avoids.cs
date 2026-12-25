using Godot;

namespace ParkourClasses;

// Out of the way without leaving the spot. Each answers one kind of blow: ducking what swings at the head, leaning off the line of what
// comes straight, lifting the leg from what goes for it.
public enum Avoid { None, Duck, Lean, LegLift }

public partial class ClassController
{
    public float StickPush { get; set; } = 1f;      // how far the host's stick is pushed, 0..1. Keys push all the way
    public Avoid Avoiding { get; private set; }     // the one under way
    private float _avoid, _right, _ahead;
    private float _grown;                           // stamina gained this fight

    public bool Plants(Vector3 wishDir) => wishDir.LengthSquared() < 0.01f || StickPush < DodgeRules.Planted;

    public Avoid AvoidFor(Vector3 wishDir)
        => wishDir.LengthSquared() < 0.01f || StickPush < 0.15f ? Avoid.Duck : wishDir.Normalized().Dot(Self.Facing) > 0.6f ? Avoid.LegLift : Avoid.Lean;

    internal void BeginAvoid(Vector3 wishDir)
    {
        (Avoiding, _avoid) = (AvoidFor(wishDir), 0f);
        if (Avoiding == Avoid.Lean) (_right, _ahead) = (wishDir.Normalized().Dot(Self.Facing.Cross(Vector3.Up)), Mathf.Min(wishDir.Normalized().Dot(Self.Facing), 0f));
        else if (Avoiding == Avoid.LegLift) Perform("knee_strike", DodgeRules.AvoidTime);
        Recover(DodgeRules.StrikeAfter);
        Sound("cloth", Chest, -8f, 1.2f);
    }

    private void TickAvoid(float dt)
    {
        if (Avoiding != Avoid.None && ((_avoid += dt) >= DodgeRules.AvoidTime || !Able || !InCombat)) Avoiding = Avoid.None;
        Self.Avoiding = _avoid is >= DodgeRules.AvoidFrom and <= DodgeRules.AvoidTo ? Avoiding : Avoid.None;
    }

    private BodyLean AvoidLean => Avoiding switch
    {
        Avoid.Duck => new BodyLean(0f, 0.5f, 0f, 0.34f) * (Mathf.SmoothStep(0f, 0.25f, _avoid / DodgeRules.AvoidTime) * (1f - Mathf.SmoothStep(0.6f, 1f, _avoid / DodgeRules.AvoidTime))),
        Avoid.Lean => BodyLean.Slip(_right, _ahead, _avoid / DodgeRules.AvoidTime),
        _ => default,
    };

    // A dodge with hardly any stamina left, and a blow on its way. Each fight can teach only so much
    internal void Strain()
    {
        if (!Self.IsPlayer || Self.Endless || Self.Stamina >= Self.FullStamina * DodgeRules.TiredBelow || _grown >= DodgeRules.GrowthPerFight) return;
        foreach (var foe in Foes(3.5f))
        {
            if (foe.BlowIn <= 0f) continue;
            _grown += DodgeRules.Growth;
            Self.MostStamina = Mathf.Min(Combatant.StaminaCeiling, Self.MostStamina + DodgeRules.Growth);
            return;
        }
    }
}
