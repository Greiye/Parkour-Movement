using Godot;

namespace ParkourClasses;

// Every switch and slider of the enemies, one object for all of them. Read each frame, so a change shows at once.
public class EnemyTuning
{
    public bool Chase { get; set; } = true;             // off, they fight only what comes to them
    public bool Attack { get; set; } = true;
    public bool Block { get; set; } = true;
    public bool Dodge { get; set; } = true;
    public bool TakeTurns { get; set; } = true;         // off, all of them attack at once
    public bool GetUp { get; set; } = true;             // some time after they are beaten
    public bool Mind { get; set; } = true;              // hear, get suspicious, learn a foe's favourite blow and hold grudges
    public bool Tough { get; set; } = true;             // the types and leaders that are so can only be finished off balance
    public bool LearnRepeats { get; set; } = true;      // the third of the same blow in a row is likelier to be stopped
    public bool ShowThoughts { get; set; }              // what each is doing, over its head

    public float Health { get; set; } = 1f;             // these four multiply the class's own
    public float Damage { get; set; } = 0.5f;
    public float Speed { get; set; } = 1f;
    public float Aggression { get; set; } = 0.5f;       // 0..1, how short the rests between attacks are
    public float BlockChance { get; set; } = 0.4f;
    public float HealChance { get; set; } = 0.05f;      // that one badly hurt has a health kit and uses it. Rolled once each
    public float Reaction { get; set; } = 0.25f;        // seconds
    public float Sight { get; set; } = 16f;             // metres
    public int AttackAtOnce { get; set; } = 2;

    public const float Leash = 32f;                     // how far from home they follow
    public const float Cone = 60f;                      // degrees to either side that they notice someone in
    public const float Nearby = 4f;                     // closer than this they notice in any direction
    public const float HiddenSight = 1.5f;              // a sneaking Rogue
    public const float Forget = 4f;                     // seconds out of sight before they give up and look round

    public float Rest => Mathf.Lerp(1.8f, 0.15f, Aggression) * (float)GD.RandRange(0.7, 1.3);
}
