using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// The Bard's music. Fighting notes belong to the bar's chord, songs are tunes, and L3 turns the buttons into an instrument to play anything on.
// All of it is written on the staff.
public partial class BardKit
{
    // Chosen once for every Bard, by the menu or while playing
    public static MusicKey Key { get; set; }
    public static Instrument Instrument { get; set; }
    public static BardBand Band { get; set; } = BardBand.InFights;
    public static bool ShowStaff { get; set; } = true;
    public static readonly string[] KeyNames = ["C", "G", "D", "A", "E", "B", "F#", "Db", "Ab", "Eb", "Bb", "F"];
    public static int KeyIndex { get => Pitch.Mod(Key.Fifths + (Key.Minor ? 3 : 0), 12); set { int f = value - (Key.Minor ? 3 : 0); Key = Key with { Fifths = f > 6 ? f - 12 : f }; } }
    public static bool Minor { get => Key.Minor; set { int index = KeyIndex; Key = Key with { Minor = value }; KeyIndex = index; } }

    private static readonly int[] Progression = [1, 6, 4, 5];           // C, Am, F, G
    private static readonly string[] Titles = ["When the Saints", "Ode to Joy", "Brahms' Lullaby", "Drums"], Openings = ["1 3 4 5", "3 3 4 5", "3 3 5 3", "1 5 1 5"];
    private static readonly int[][] Leaps = [[2, 1, 1], [0, 1, 1], [0, 2, -2], [4, -4, 4]];
    private static readonly string[] KindNames = ["Notes", "Key chords", "Major chords", "Minor chords"];
    private const float FreeReach = 12f;

    // Degree and length in beats
    private static readonly (int Degree, float Beats)[][] Tunes =
    [
        [(1, 0.5f), (3, 0.5f), (4, 0.5f), (5, 2.5f), (1, 0.5f), (3, 0.5f), (4, 0.5f), (5, 1f), (3, 1f), (1, 1f), (3, 1f), (2, 2f)],
        [(3, 0.5f), (3, 0.5f), (4, 0.5f), (5, 0.5f), (5, 0.5f), (4, 0.5f), (3, 0.5f), (2, 0.5f), (1, 0.5f), (1, 0.5f), (2, 0.5f), (3, 0.5f), (3, 0.75f), (2, 0.25f), (2, 1f)],
        [(3, 0.5f), (3, 0.5f), (5, 2f), (3, 0.5f), (3, 0.5f), (5, 2f), (3, 0.5f), (5, 0.5f), (8, 1f), (7, 1f), (6, 1f), (6, 1f), (5, 2f)],
        [(1, 1f), (5, 0.5f), (1, 0.5f), (1, 1f), (5, 0.5f), (5, 0.5f), (1, 1f), (5, 1f)],
    ];

    private readonly record struct Cue(double At, Instrument On, Pitch[] Notes, float Volume, float Beats, bool Tune);
    private readonly List<Cue> _cues = new();
    private readonly List<int> _steps = new();
    private int _beats, _octave;
    private double _tuneEnds, _lastStep;
    private ChordKind _kind;
    private BardStage _stage;

    public bool Playing => _stage is { Playing: true };
    public BardStage Stage => _stage;
    public double Position => _beats + _beat / Beat;
    public int Octave => _octave;
    public ChordKind Chord => _kind;
    public override bool MakesMusic => true;
    public override bool Performing => Playing;
    internal protected override bool TakesOver(PadSlot slot) => Playing || base.TakesOver(slot);
    public override bool ClaimsSprintToggle => true;
    public override Control Overlay => _stage?.Staff;
    public override KitProp Prop => Instrument switch { Instrument.Flute => KitProp.Flute, Instrument.Violin => KitProp.Violin, Instrument.Harp => KitProp.Harp, Instrument.Drum => KitProp.Drum, _ => KitProp.Lute };

    private void SetUpStage()
    {
        (_beats, _tuneEnds) = (0, 0);
        _stage = new BardStage { Position = Vector3.Up * 1.2f };
        _stage.PianoKey += PlayKey;
        _stage.OctaveStep += by => _octave = Mathf.Clamp(_octave + by, -1, 1);
        _stage.NextChord += () => _kind = (ChordKind)(((int)_kind + 1) % 4);
        _stage.NextInstrument += () => { Instrument = (Instrument)(((int)Instrument + 1) % 5); BandSounds.Prepare(Instrument); };
        _stage.Leave += () => _stage.Playing = false;
        Self.Body.AddChild(_stage);
        BandSounds.Prepare(Instrument);
    }

    public override void Unequip()
    {
        _cues.Clear();
        _stage.Playing = false;
        _stage.QueueFree();
        _stage = null;
    }

    private void TickMusic()
    {
        for (int i = 0; i < _cues.Count; i++)
        {
            var cue = _cues[i];
            if (cue.At > Position + 0.01) continue;
            foreach (var note in cue.Notes) _stage.Play(cue.On, note, cue.Volume, null, cue.Beats * Beat * 0.9f);
            if (cue.Tune) Write(cue.Notes, CombatFx.Gold, 0, cue.Beats, true);
            _cues.RemoveAt(i--);
        }
        var staff = _stage.Staff;
        staff.Visible = ShowStaff && Host.InCombat && !Host.Sword.Drawn;
        (staff.Key, staff.Beat) = (Key, Position);
        staff.Title = $"{Key.Name}   {Instrument}";
        staff.Settings = Playing ? $"{KindNames[(int)_kind]}   Octave {(_octave > 0 ? "+1" : _octave < 0 ? "-1" : "0")}" : _tuneEnds > Position ? Titles[_picked] : "";
        staff.Hints = !Playing ? [$"{PadLayout.Name(PadSlot.L3, !_stage.ByKeys)}: play freely"]
            : [$"Songs: {string.Join("    ", Names.Select((name, i) => $"{name} {Openings[i]}"))}", _stage.ByKeys ? "A to K white keys, W E T Y U black    X C octave   V chords   B instrument   Z leave" : "D-pad: up, down octave    left chords    right instrument"];
    }

    private void Write(Pitch[] notes, Color color, int octave = 0, double length = 0, bool tune = false)
    {
        (_stage.Staff.Key, _stage.Staff.Beat) = (Key, Position);
        _stage.Staff.Write(notes, color, octave, length, tune);
    }

    // The chord of this bar, or home while a tune is on. Its root is kept low
    private Pitch[] BarChord()
    {
        int degree = _tuneEnds > Position ? 1 : Progression[Pitch.Mod(_beats / 4, 4)];
        if (Key.Degree(degree).Midi > 64) degree -= 7;
        return [Key.Degree(degree), Key.Degree(degree + 2), Key.Degree(degree + 4)];
    }

    // High, middle and low are the fifth, the third and the root
    private void FightNote(char note, bool on)
    {
        Pitch pitch = BarChord()[note == 'X' ? 2 : note == 'Y' ? 1 : 0];
        _stage.Play(Instrument, pitch, on ? 0f : -7f, null, Beat * 0.8f);
        Write([pitch], on ? Colors.White : new Color(0.65f, 0.65f, 0.7f));
    }

    private void PlayTune(int song)
    {
        _cues.RemoveAll(c => c.Tune);
        double at = System.Math.Round(Position);
        foreach (var (degree, beats) in Tunes[song])
        {
            _cues.Add(new(at, song == (int)Song.Drums ? Instrument.Drum : Instrument, [Key.Degree(degree)], 0f, beats, true));
            at += beats;
        }
        _tuneEnds = at;
    }

    // Home, wide and loud
    private void LastChord()
    {
        _cues.RemoveAll(c => c.Tune);
        _tuneEnds = Position;
        Pitch[] chord = [Key.Degree(1), Key.Degree(3), Key.Degree(5), Key.Degree(8)];
        foreach (var note in chord) _stage.Play(Instrument, note, 0f, null, Beat * 2f);
        Write(chord, CombatFx.Gold, 0, 4, true);
    }

    // The campfire band behind it: a drum, then a lute, then a violin, as the crescendo grows
    private void BandBar()
    {
        if (Band == BardBand.Off || (Playing && Band != BardBand.Always)) return;
        double bar = _beats;
        foreach (float at in new[] { 0f, 1.5f, 2f, 3f }) _cues.Add(new(bar + at, Instrument.Drum, [Key.Degree(at == 3f ? 5 : 1)], at == 3f ? -13f : -10f, 0.5f, false));
        if (Crescendo >= 15f) foreach (float at in new[] { 0f, 2f, 2.5f, 3f }) _cues.Add(new(bar + at, Instrument.Lute, BarChord(), -13f, 0.5f, false));
        if (Crescendo >= 50f) _cues.Add(new(bar, Instrument.Violin, [BarChord()[2]], -17f, 4f, false));
    }

    // --- playing freely

    private static readonly string[] Steps = ["bard_high", "bard_middle", "bard_low", "bard_dodge"];

    // True while the buttons are the instrument's
    private bool TickPlaying()
    {
        if (Pressed("bard_play"))
        {
            if (!Playing && Host.SwordOut) Host.ToggleSword();
            _stage.Playing = !Playing;
            _steps.Clear();
        }
        if (!Playing) return false;
        Host.StayInCombat();
        for (int i = 0; i < 4; i++)
        {
            if (Input.IsActionJustPressed(InputOf(Steps[i])))
            {
                var note = Key.Degree(StepNumber(i) + 7 * _octave);
                if (Input.IsActionPressed(InputOf("bard_replay"))) note = Key.Flat(note);
                else if (Input.IsActionPressed(InputOf("bard_finale"))) note = Key.Sharp(note);
                Sound(note, Steps[i]);
            }
            else if (!Input.IsActionPressed(InputOf(Steps[i]))) _stage.LetGo(Steps[i]);
        }
        return true;
    }

    private int StepNumber(int button) => button + (Input.IsActionPressed(InputOf("bard_song")) ? 5 : 1);

    private void PlayKey(int semitones, bool down)
    {
        if (down) Sound(Key.Spell(60 + semitones + 12 * _octave), semitones);
        else _stage.LetGo(semitones);
    }

    private void Sound(Pitch root, object button)
    {
        var notes = Chords.Build(Key, root, Instrument == Instrument.Drum ? ChordKind.Notes : _kind);
        foreach (var note in notes) _stage.Play(Instrument, note, notes.Length > 1 ? -4f : 0f, button);
        Write(notes, Colors.White, _octave);

        // In time, on the beat or halfway, it builds the crescendo. Out of time it costs nothing
        bool on = OnBeat || Mathf.Abs(_beat - Beat * 0.5f) <= Window * 0.6f;
        if (on) Gain(NoteGain * 0.5f);
        if (Host.CanAct && Host.Foes(FreeReach).Any()) Strike(Key.DegreeOf(root) switch { <= 3 => 'B', <= 5 => 'Y', _ => 'X' }, on);
        Recognise(root);
    }

    // The opening of a song, from any note and in any octave, is the song
    private void Recognise(Pitch note)
    {
        if (Position - _lastStep > 3 || !Key.Has(note)) _steps.Clear();
        _lastStep = Position;
        if (!Key.Has(note)) return;
        _steps.Add(note.Step);
        if (_steps.Count > 4) _steps.RemoveAt(0);
        if (_steps.Count < 4) return;
        for (int i = 0; i < 4; i++)
        {
            if (!Leaps[i].Select((leap, j) => _steps[j + 1] - _steps[j] == leap).All(same => same)) continue;
            (_known[i], _picked) = (true, i);
            _steps.Clear();
            Perform(i, false);
            return;
        }
    }

    // What the buttons do while it plays. The keyboard's are on the staff instead
    private string PlayLabel(PadSlot slot)
    {
        if (slot == PadSlot.L3) return "Stop playing";
        if (_stage.ByKeys && slot is not (PadSlot.X or PadSlot.LT)) return "";
        int at = System.Array.IndexOf(Choices, slot);
        if (at < 4) return at < 0 ? "Hold: steps 5 to 8" : $"{StepNumber(at)}   {Key.Degree(StepNumber(at)).Name}";
        return slot == PadSlot.LT ? "Hold: flat" : "Hold: sharp";
    }
}
