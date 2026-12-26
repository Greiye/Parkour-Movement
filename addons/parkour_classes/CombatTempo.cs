using Godot;

namespace ParkourClasses;

// How heavy blows are to throw. Kits write their strikes light and quick; everyone's go through here on the way to being thrown.
public static class CombatTempo
{
    public static float Weight { get; set; } = 1.5f;    // 0 as written, 2.5 the slowest worth having

    public const float Tired = 1.3f, Miss = 1.3f;       // times a worn out fighter's wind-up, and the recovery from hitting nothing
    public const float TurnRate = 3f, Committed = 0.6f; // radians a second it can still turn with, once this much of the wind-up is gone
    public const float StepLight = 0.25f, StepHeavy = 0.5f;     // metres the body goes into it

    private const float Extra = 0.12f, Longer = 0.25f;

    // A melee blow still winding up can be given up for a dodge: it never lands. Flights and whole-body moves are committed
    public static bool Cancellable(Strike s) => s is { Timed: false, Whole: false, Damage: > 0f };

    // Agility saves a fifth of it at most, and strength never more than a tenth
    public static float Quickness(int agility) => Weight <= 0f ? 1f : CharacterStats.Scale(agility, 1.1f, 0.8f);

    // As long as it takes this one. A blow that is timed by something else stays as it is, and so does one with no wind-up at all.
    public static Strike Apply(Strike s, Combatant by)
    {
        s = s with { Written = s.WindUp };
        if (Weight <= 0f || s.Timed || s.WindUp <= 0f || s.Range <= 0f) return s;
        float quick = Quickness(by.Agility), windUp = (s.WindUp + Extra * Weight) * quick * (by.Tired ? Tired : 1f), recover = (s.Recover * (1f + Longer * Weight) + Extra * Weight) * quick;
        return s with { WindUp = windUp, Recover = recover, Drag = (windUp + recover) / (s.WindUp + s.Recover) };
    }

    // The same for a sword, whose swing is a third part of its own. Seconds as written, and what one step of weight adds
    public static float Sword(float written, float perWeight, Combatant by) => (written + perWeight * Weight) * Quickness(by.Agility);
}
