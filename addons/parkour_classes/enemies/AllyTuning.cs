namespace ParkourClasses;

public enum AllyTarget { Yours, NearYou, NearThem }

// What allies have on top of what enemies have: the same switches and sliders, and how they go about with whoever leads them.
public sealed class AllyTuning : EnemyTuning
{
    public bool Follow { get; set; } = true;            // off, they hold the spot they are on
    public bool KeepUp { get; set; } = true;            // left behind or cut off, they appear beside their leader
    public bool MakeWay { get; set; } = true;           // walk through them, and they step out from between their leader and the foe
    public bool StartFights { get; set; } = true;       // off, they wait until someone has been hit
    public bool Practice { get; set; } = true;          // go for those who only stand there too
    public bool DrawFire { get; set; } = true;          // enemies go for them as well
    public bool CanFall { get; set; } = true;
    public bool ShowMark { get; set; } = true;
    public bool ShowName { get; set; } = true;
    public AllyTarget Target { get; set; } = AllyTarget.Yours;

    public float Distance { get; set; } = 2.5f;         // metres from their leader, out of a fight
    public float Range { get; set; } = 14f;             // how far from their leader they fight
    public float DownTime { get; set; } = 8f;           // seconds

    public AllyTuning() => (Sight, Reaction) = (18f, 0.2f);
}
