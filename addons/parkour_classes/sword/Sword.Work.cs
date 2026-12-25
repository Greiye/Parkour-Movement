using Godot;

namespace ParkourClasses;

// How a cut differs from a plain one
public sealed record SwordWork
{
    public float Damage { get; init; } = 1f;        // these three multiply the sword's own
    public float Pace { get; init; } = 1f;          // under 1 is quicker
    public float Knockback { get; init; } = 1f;
    public float Stamina { get; init; } = 6f;
    public float Poise { get; init; } = 14f;
    public bool Beats { get; init; }                // knocks a guard aside, or the weapon from the hand of someone already open
}

// What a class that knows the sword does with it, beyond Swing and Break
public partial class Sword
{
    private static readonly SwordWork Plain = new();
    private SwordWork _work = Plain;
    private bool _feint;

    public SwordWork Work => _work;                 // the latest cut
    public bool Disarms { get; set; } = true;       // whether a beat may take the weapon of someone open
    public Vector2 Side => Spot.Length() > 0.35f ? Spot : new Vector2(0.8f, 0.6f);     // where a cut would start

    // Free for a new cut, or nearly through with the last
    public bool CanCut => Usable && _bind == null && (State == SwordState.Ready || (State == SwordState.Recover && _time >= _length * 0.45f));
    public bool CanFeint => CanCut || (Usable && State == SwordState.WindUp && !_feint);

    // A cut from this side, or a thrust from the middle, in place of Swing's own
    public bool Do(Vector2 from, SwordWork work) => CanCut && Begin(from, work);

    // Shows a cut and calls it off, and the blade is then on the other side. During a wind-up it calls that one off
    public bool Feint()
    {
        if (!CanFeint) return false;
        if (State == SwordState.WindUp) { CallOff(); return true; }
        if (!Begin(Side, Plain with { Stamina = 4f })) return false;
        Spot = _from;
        return _feint = true;
    }

    private void CallOff()
    {
        Fighter.Spend(CombatRules.FeintCost);
        foreach (var foe in Combatant.All) if (foe != Fighter && foe.Team != Fighter.Team && foe.FallsForFeints && CombatRules.InReach(Fighter.Body.GlobalPosition, Fighter.Facing, 3f, 1.8f, foe.Body.GlobalPosition, foe.Radius)) foe.Fool(0.7f);
        _feint = _queued = false;
        (Spot, _rest) = (_from == Vector2.Zero ? new Vector2(-0.8f, 0.6f) : new Vector2(-_from.X, _from.Y).LimitLength(0.9f), 0.7f);
        _flipped = Spot.X < 0f;
        Fighter.BlowIn = 0f;
        Enter(SwordState.Recover, 0.06f);
    }

    public static bool IsOpen(Combatant foe) => foe.Exposed > 0f || foe.Stunned > 0f;

    private void Beat(Combatant foe, bool open)
    {
        if (open && Disarms && KnockAway(foe)) return;
        foe.Unbalance(15f, 0.35f);
        foe.Exposed = Mathf.Max(foe.Exposed, 0.9f);
    }

    // Whatever weapon is in their hand, out of it. False when there is none
    private bool KnockAway(Combatant foe)
    {
        var theirs = foe.Sword is { Drawn: true } sword ? sword : null;
        if (theirs == null && !foe.Armed) return false;
        if (theirs != null) theirs.Lose(); else Disarm(foe);
        Disarmed?.Invoke(true);
        theirs?.Disarmed?.Invoke(false);
        return true;
    }

    private static void Disarm(Combatant foe)
    {
        (foe.Armed, foe.Holding) = (false, null);
        foe.Unbalance(10f, 0.5f);
        foe.Exposed = Mathf.Max(foe.Exposed, 1f);
    }
}
