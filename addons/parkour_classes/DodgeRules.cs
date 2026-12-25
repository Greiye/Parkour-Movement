using Godot;

namespace ParkourClasses;

// Metres and seconds of one dodge, the same whatever the agility
public readonly record struct DodgeMove(float Distance, float Time, bool Roll = false);

// How far everyone's dodges go: about as far as a body really gets in the time.
public static class DodgeRules
{
    public static readonly DodgeMove
        Roll = new(1.9f, 0.75f, true),
        Slip = new(0.6f, 0.26f),
        Fence = new(0.9f, 0.3f),
        Step = new(0.9f, 0.32f),
        Robes = new(1f, 0.34f),
        Dash = new(1.6f, 0.42f),
        Charge = new(1.6f, 0.36f);

    public const float Cooldown = 0.5f;
    public const float TiredBelow = 0.3f, TiredReach = 0.5f;    // of the stamina there is. Worn out, a dodge only goes this share of the way

    // Dodging a blow with hardly any breath left is what makes there be more of it
    public const float Growth = 0.5f, GrowthPerFight = 5f;

    // On the spot, with the stick pushed less than this
    public const float Planted = 0.5f, AvoidCost = 6f, AvoidWait = 0.4f, AvoidTime = 0.45f, StrikeAfter = 0.23f;
    public const float AvoidFrom = 0.08f, AvoidTo = 0.33f;
}
