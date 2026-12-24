using System;

namespace ParkourClasses;

// A written note: how it sounds (MIDI, 69 is A4) and how it is spelled, by its place on the line of fifths (F -1, C 0, G 1 ... F# 6, Bb -2)
public readonly record struct Pitch(int Midi, int Fifth)
{
    public const string Letters = "CDEFGAB";

    public float Hz => 440f * MathF.Pow(2f, (Midi - 69) / 12f);
    public int Letter => Mod(4 * Fifth, 7);
    public int Alter => (int)MathF.Floor((Fifth + 1) / 7f);         // -1 flat, 0 natural, 1 sharp
    public int Step => ((Midi - Alter) / 12 - 1) * 7 + Letter;      // lines and spaces, counted from C0. C4 is 28
    public string Name => Letters[Letter] + Alter switch { 1 => "\u266f", -1 => "\u266d", 2 => "\u266f\u266f", -2 => "\u266d\u266d", _ => "" };

    public Pitch Up(int semitones, int fifths) => new(Midi + semitones, Fifth + fifths);

    // The same key on a piano by its other name
    public Pitch Respelled => Fifth > 2 ? this with { Fifth = Fifth - 12 } : this with { Fifth = Fifth + 12 };

    public static int Mod(int a, int b) => (a % b + b) % b;
}

// Major or natural minor, by the sharps (or flats, below zero) of its signature
public readonly record struct MusicKey(int Fifths, bool Minor = false)
{
    private static readonly int[] MajorSteps = [0, 2, 4, 5, 7, 9, 11], MajorFifths = [0, 2, 4, -1, 1, 3, 5], MinorSteps = [0, 2, 3, 5, 7, 8, 10], MinorFifths = [0, 2, -3, -1, 1, -4, -2];

    private int TonicFifth => Fifths + (Minor ? 3 : 0);
    public string Name => $"{new Pitch(60, TonicFifth).Name} {(Minor ? "minor" : "major")}";

    // The scale by number: 1 is the tonic between G3 and F#4, 8 the one above it
    public Pitch Degree(int number)
    {
        int tonic = 60 + Pitch.Mod(7 * TonicFifth, 12), at = Pitch.Mod(number - 1, 7), octave = (int)MathF.Floor((number - 1) / 7f);
        if (tonic > 66) tonic -= 12;
        return new(tonic + 12 * octave + (Minor ? MinorSteps : MajorSteps)[at], TonicFifth + (Minor ? MinorFifths : MajorFifths)[at]);
    }

    public bool Has(Pitch note) => note.Fifth >= Fifths - 1 && note.Fifth <= Fifths + 5;
    public int DegreeOf(Pitch note) { int one = Degree(1).Step; return note.Step - one + 1; }

    // What the signature makes of a letter
    public int AlterOf(int letter)
    {
        for (int f = Fifths - 1; f <= Fifths + 5; f++) if (Pitch.Mod(4 * f, 7) == letter) return new Pitch(60, f).Alter;
        return 0;
    }

    // A key of the piano, spelled as this key would: its own notes first, then the nearest flats and sharps
    public Pitch Spell(int midi)
    {
        int fifth = Pitch.Mod(7 * midi, 12);
        while (fifth > Fifths + 5) fifth -= 12;
        while (fifth < Fifths - 1) fifth += 12;
        if (fifth > Fifths + 8) fifth -= 12;
        return Plain(new(midi, fifth));
    }

    public Pitch Flat(Pitch note) => Plain(note.Up(-1, -7));
    public Pitch Sharp(Pitch note) => Plain(note.Up(1, 7));

    // No double sharps, and no F flat for an E, unless the key says so
    private Pitch Plain(Pitch note)
    {
        if (Has(note) || note.Alter == 0) return note;
        var other = note.Respelled;
        return Math.Abs(other.Alter) < Math.Abs(note.Alter) ? other : note;
    }
}

public enum ChordKind { Notes, InKey, Major, Minor }

public static class Chords
{
    public static Pitch[] Build(MusicKey key, Pitch root, ChordKind kind)
    {
        if (kind == ChordKind.Notes) return [root];
        if (kind == ChordKind.InKey && key.Has(root)) { int at = key.DegreeOf(root); return [root, key.Degree(at + 2), key.Degree(at + 4)]; }
        return [root, kind == ChordKind.Minor ? root.Up(3, -3) : root.Up(4, 4), root.Up(7, 1)];
    }

    // C, Am, B dim. Empty for anything that isn't a triad on its root
    public static string Name(Pitch[] notes) => notes.Length != 3 ? "" : (notes[1].Midi - notes[0].Midi, notes[2].Midi - notes[0].Midi) switch
    {
        (4, 7) => notes[0].Name, (3, 7) => notes[0].Name + "m", (3, 6) => notes[0].Name + " dim", _ => "",
    };
}
