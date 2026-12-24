using Godot;

namespace ParkourClasses;

// The sway that never stops, and the rhythm kept by kicking at the end of one. Nothing here needs the class: any kit can hold one, tick it and ask it about a kick.
public sealed class Ginga
{
    // The pause menu's, for everyone who fights this way
    public sealed class Settings
    {
        public bool Sways { get; set; } = true;             // off, every kick counts as on the beat
        public float Sway { get; set; } = 1.2f;             // seconds there and back
        public float Window { get; set; } = 0.24f;          // how long the end of a sway lasts, for a kick to be on the beat
        public float Bonus { get; set; } = 0.35f;           // more damage on the beat
        public float PerRhythm { get; set; } = 0.06f;       // quicker for each kick in rhythm
        public bool Drum { get; set; } = true;
        public bool Flows { get; set; } = true;             // one kick cuts the end of another short
        public bool Ducks { get; set; } = true;             // high blows pass overhead
        public bool AlwaysTrips { get; set; }               // otherwise a sweep only does so on the beat, after a duck or under someone's own blow
        public float Trip { get; set; } = 1.3f;             // seconds on the floor
    }
    public static Settings Rules { get; } = new();

    public const int MostRhythm = 5;
    private const float RhythmTime = 3f;

    public int Rhythm { get; private set; }
    // 0 to 1 through a sway: right foot furthest back at a quarter, left at three quarters
    public float Phase { get; private set; }
    public bool RightBack => Phase < 0.5f;
    public bool OnBeat => !Rules.Sways || Mathf.Abs(Phase * 2f % 1f - 0.5f) * Rules.Sway * 0.5f <= Rules.Window * 0.5f;
    public KitStance? StandsIn => Rules.Sways ? new("ginga", Phase, 1f / Rules.Sway) : null;

    private float _left;
    private bool _wasRight;

    // True at the end of a sway. It goes on through the kicks, so they can be thrown in time with it.
    public bool Tick(float dt, bool swaying)
    {
        if (Rhythm > 0 && (_left -= dt) <= 0f) Rhythm = 0;
        if (!swaying) { Phase = 0f; return false; }
        float was = Phase * 2f % 1f;
        Phase = (Phase + dt / Mathf.Max(Rules.Sway, 0.2f)) % 1f;
        return Rules.Sways && was < 0.5f && Phase * 2f % 1f >= 0.5f;
    }

    public void Lose() => Rhythm = 0;

    // The leg that is back. Standing square, they take turns
    public bool NextIsRight() => _wasRight = Rules.Sways ? RightBack : !_wasRight;

    // A kick as it comes out just now, and whether that was on the beat
    public (Strike Strike, bool Beat) Time(Strike strike)
    {
        bool beat = OnBeat;
        if (beat) (Rhythm, _left) = (Mathf.Min(Rhythm + 1, MostRhythm), RhythmTime);
        float quick = (1f - Rules.PerRhythm * Rhythm) * (beat ? 0.9f : 1f), hard = beat ? 1f + Rules.Bonus : 1f;
        return (strike with { WindUp = strike.WindUp * quick, Recover = strike.Recover * quick, Damage = strike.Damage * hard, Poise = strike.Poise * hard }, beat);
    }
}
