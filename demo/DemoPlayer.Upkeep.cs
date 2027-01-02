using Godot;
using ParkourClasses;

// What the player's things and the player need now and then, none of it pressing: edges that go dull, armor that wears,
// and hunger once a week. Seeing to them is one stop at a fire, a bed, a grindstone or a cup.
public partial class DemoPlayer
{
    public static bool GetsHungry { get; set; } = true;
    public const int Week = 28;                 // parts of the day: four to a day
    public const float HungryBreath = 0.9f;     // times how fast stamina comes back

    public Wear Wear { get; } = new();
    public int SinceMeal { get; private set; }
    public bool Hungry => GetsHungry && SinceMeal >= Week;

    private void SetUpUpkeep()
    {
        Classes.Self.Wear = Wear;
        Wear.Low += id => Flash($"{Named(id)}: worn. See to it at a grindstone, a fire or a bed");
        Classes.Sword.Riposted += () => Flash("Riposte");
        Classes.Sword.Flowed += steps => Flash($"Flow: +{steps * Mathf.RoundToInt(Sword.FlowStep * 100f)}%");
    }

    private static string Named(string id) => System.Array.Find(Armor.All, a => a.Id == id)?.Name ?? SteeredWeapon.Named(ParkourWeapons.WeaponFamiliarity.KindOf(id))?.Name ?? id;

    // A part of the day has gone by
    public void PassSegment()
    {
        bool was = Hungry;
        SinceMeal++;
        Fed();
        if (Hungry && !was) Flash("Hungry. Eat or drink something when it suits you");
    }

    public void Eat()
    {
        bool was = Hungry;
        SinceMeal = 0;
        Fed();
        if (was) Flash("No longer hungry");
    }

    private void Fed() => Classes.Self.Fed = Hungry ? HungryBreath : 1f;

    public static bool GrimeCounts { get; set; } = true;
    public const float FilthyFrom = 0.5f;       // of the worst-marked part of the body
    public const int FilthyCharisma = -2;

    // 0..1: how bloody or muddy the worst part of the body is. Water takes it off
    public float Filth
    {
        get
        {
            if (_marks == null) return 0f;
            float most = 0f;
            foreach (var zone in System.Enum.GetValues<BodyZone>()) { var on = _marks.On(zone); most = Mathf.Max(most, Mathf.Max(on.Mud, on.Blood / 255f)); }
            return most;
        }
    }
    public bool Filthy => GrimeCounts && Filth >= FilthyFrom;
    // What is added to Charisma wherever people size the player up
    public int Presence => Filthy ? FilthyCharisma : 0;

    // Edges honed and straps mended. Says so only when there was something to do
    public bool Mend()
    {
        if (!Wear.Any) return false;
        Wear.Mend();
        Found("Edges honed, armor mended");
        return true;
    }
}
