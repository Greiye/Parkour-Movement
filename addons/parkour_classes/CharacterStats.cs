using Godot;

namespace ParkourClasses;

public enum Stat { Strength, Endurance, Wisdom, Charisma }

// What a character is good at, 1..20 like agility, where 8 is normal and changes nothing. Agility stays the motor's (ParkourAgility)
// and does for dexterity. Read one with Combatant.Stats.Strength, or Combatant.Stats[Stat.Strength].
[GlobalClass]
public partial class CharacterStats : Resource
{
    public const int Min = 1, Max = 20, Normal = 8;

    [Export(PropertyHint.Range, "1,20,1")] public int Strength { get => _strength; set => _strength = Clamp(value); }       // lifts, throws, grip
    [Export(PropertyHint.Range, "1,20,1")] public int Endurance { get => _endurance; set => _endurance = Clamp(value); }    // stamina, how long a hold lasts
    [Export(PropertyHint.Range, "1,20,1")] public int Wisdom { get => _wisdom; set => _wisdom = Clamp(value); }             // sees escapes and blows coming
    [Export(PropertyHint.Range, "1,20,1")] public int Charisma { get => _charisma; set => _charisma = Clamp(value); }       // taunts, and foes who give up

    private int _strength = Normal, _endurance = Normal, _wisdom = Normal, _charisma = Normal;

    public int this[Stat stat]
    {
        get => stat switch { Stat.Strength => Strength, Stat.Endurance => Endurance, Stat.Wisdom => Wisdom, _ => Charisma };
        set { switch (stat) { case Stat.Strength: Strength = value; break; case Stat.Endurance: Endurance = value; break; case Stat.Wisdom: Wisdom = value; break; default: Charisma = value; break; } }
    }

    private static int Clamp(int rating) => Mathf.Clamp(rating, Min, Max);

    // A multiplier that is 1 at 8, and these at 1 and at 20
    public static float Scale(int rating, float at1, float at20)
        => rating < Normal ? Mathf.Lerp(at1, 1f, (rating - Min) / (float)(Normal - Min)) : Mathf.Lerp(1f, at20, (rating - Normal) / (float)(Max - Normal));

    public float ThrowPower => Scale(Strength, 0.7f, 1.6f);         // speed and damage of throws and slams
    public float Grip => Scale(Strength, 0.6f, 1.8f);               // the holder's against the held one's decides how fast they get out
    public float LiftLimit => Strength * 0.25f;                     // the heaviest Combatant.Weight that goes overhead: 2 at 8
    public float StaminaCost => Scale(Endurance, 1.4f, 0.5f);
    public float Regrowth => Scale(Endurance, 0.7f, 1.6f);
    public float HoldTime => Scale(Endurance, 0.6f, 2f);
    public float Warning => 0.1f * (Wisdom - 1);                    // seconds of notice: none at 1, 0.7 at 8, 1.9 at 20
    public float YieldBelow => 0.02f * Charisma;                    // share of health under which a taunted foe gives up: 16% at 8, 40% at 20
}
