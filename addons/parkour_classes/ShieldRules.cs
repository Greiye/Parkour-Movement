namespace ParkourClasses;

// How shields work, for everyone who carries one. The pause menu changes these.
public static class ShieldRules
{
    public static bool ComesBack { get; set; } = true;          // a thrown shield flies home by itself. Off: it drops, to be walked over or called
    public static int Bounces { get; set; } = 3;
    public static bool Aimed { get; set; } = true;              // covers only the part of the body it is held in front of
    public static float Through { get; set; } = 0f;             // the share of a blocked blow's damage that still hurts
    public static float PerfectWindow { get; set; } = 0.2f;     // seconds after raising it in which a blow is turned aside outright. 0 is never
    public static float Cost { get; set; } = 0.6f;              // stamina a block takes, times what it takes other classes

    public static void Reset() => (ComesBack, Bounces, Aimed, Through, PerfectWindow, Cost) = (true, 3, true, 0f, 0.2f, 0.6f);
}
