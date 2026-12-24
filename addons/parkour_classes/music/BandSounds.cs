using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

namespace ParkourClasses;

public enum Instrument { Lute, Flute, Violin, Harp, Drum }

// Every note of every instrument, made in code and in tune: a recording played faster or slower isn't. The voices are those of Artheria's campfire band,
// with a harp added. Flute and violin go on for as long as they are held.
public static class BandSounds
{
    public const int Rate = 44100, Lowest = 36, Highest = 100;

    private sealed record Sample(byte[] Data, int LoopFrom, int LoopTo);
    private static readonly ConcurrentDictionary<(Instrument, int), Lazy<Sample>> _samples = new();
    private static readonly Dictionary<(Instrument, int), AudioStreamWav> _streams = new();

    public static bool Holds(Instrument of) => of is Instrument.Flute or Instrument.Violin;

    public static AudioStreamWav Get(Instrument of, int midi)
    {
        midi = Mathf.Clamp(midi, Lowest, Highest);
        if (_streams.TryGetValue((of, midi), out var stream)) return stream;
        var made = Made(of, midi);
        stream = new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = Rate, Data = made.Data };
        if (made.LoopTo > 0) (stream.LoopMode, stream.LoopBegin, stream.LoopEnd) = (AudioStreamWav.LoopModeEnum.Forward, made.LoopFrom, made.LoopTo);
        return _streams[(of, midi)] = stream;
    }

    // Makes them all in the background, so that the first press of each doesn't wait
    public static void Prepare(Instrument of) => Task.Run(() => { for (int midi = 45; midi <= 90; midi++) Made(of, midi); });

    private static Sample Made(Instrument of, int midi) => _samples.GetOrAdd((of, midi), key => new(() => Make(key.Item1, key.Item2))).Value;

    private static Sample Make(Instrument of, int midi)
    {
        float hz = new Pitch(midi, 0).Hz;
        return of switch
        {
            Instrument.Lute => Pluck(hz, 1.8f, 12, n => MathF.Abs(MathF.Sin(n * MathF.PI * 0.21f)) / MathF.Pow(n, 1.35f), n => 2.4f + 1.1f * n),
            Instrument.Harp => Pluck(hz, 2.8f, 7, n => 1f / (n * n), n => 1.2f + 0.8f * n),
            Instrument.Flute => Hold(hz, 0.06f, 6, n => n switch { 1 => 1f, 2 => 0.24f, 3 => 0.09f, _ => 0.02f }, 7f, 0.035f),
            Instrument.Violin => Hold(hz, 0.11f, 22, n => 1f / n / MathF.Sqrt(1f + MathF.Pow(n * hz / 2200f, 2f)), 14f, 0.012f),
            _ => Drum(hz * 0.5f),
        };
    }

    // Each harmonic dies away by itself, the high ones first
    private static Sample Pluck(float hz, float seconds, int harmonics, Func<int, float> loud, Func<int, float> fade)
    {
        var wave = new float[(int)(seconds * Rate)];
        for (int n = 1; n <= harmonics && n * hz < Rate * 0.45f; n++)
        {
            float amount = loud(n), keep = MathF.Exp(-fade(n) / Rate), at = amount;
            double turn = Math.Tau * hz * n / Rate;
            for (int i = 0; i < wave.Length; i++, at *= keep) wave[i] += at * (float)Math.Sin(turn * i);
        }
        int attack = Rate / 250, tail = Rate / 20;
        for (int i = 0; i < attack; i++) wave[i] *= i / (float)attack;
        for (int i = 0; i < tail; i++) wave[^(i + 1)] *= i / (float)tail;
        return new(Pack(wave), 0, 0);
    }

    // The part that repeats is a whole number of waves and of vibrato's swings, so there is no seam
    private static Sample Hold(float hz, float attack, int harmonics, Func<int, float> loud, float cents, float breath)
    {
        const int swings = 5;
        int waves = (int)MathF.Round(hz * 0.9f), loop = (int)MathF.Round(waves * Rate / hz), before = (int)(attack * 3f * Rate);
        var one = new float[loop];
        float swing = waves * (MathF.Pow(2f, cents / 1200f) - 1f) / swings;     // radians either way
        for (int n = 1; n <= harmonics && n * hz < Rate * 0.45f; n++)
        {
            float amount = loud(n);
            for (int i = 0; i < loop; i++)
            {
                double part = Math.Tau * i / loop;
                one[i] += amount * (float)Math.Sin(n * (part * waves + swing * Math.Sin(part * swings)));
            }
        }
        var random = new Random(7);
        float air = 0f;
        for (int i = 0; i < loop; i++) one[i] += air = air * 0.7f + breath * (random.NextSingle() * 2f - 1f);
        var wave = new float[before + loop];
        for (int i = 0; i < wave.Length; i++) wave[i] = one[i % loop] * (1f - MathF.Exp(-i / (attack * 0.4f * Rate))) * Mathf.Min(1f, i / (0.01f * Rate));
        // Level by now, but for a hair: start the repeat from exactly what follows its end
        for (int i = before; i < wave.Length; i++) wave[i] = one[i % loop];
        return new(Pack(wave), before, before + loop);
    }

    // A skin tuned to the note, an octave down: it starts sharp and settles
    private static Sample Drum(float hz)
    {
        var wave = new float[(int)(0.8f * Rate)];
        var random = new Random(3);
        double phase = 0;
        for (int i = 0; i < wave.Length; i++)
        {
            float t = i / (float)Rate;
            phase += Math.Tau * hz * (1f + 0.5f * MathF.Exp(-t * 70f)) / Rate;
            wave[i] = (float)Math.Sin(phase) * MathF.Exp(-t * 6f) + 0.35f * (float)Math.Sin(phase * 1.59) * MathF.Exp(-t * 18f) + 0.3f * (random.NextSingle() * 2f - 1f) * MathF.Exp(-t * 90f);
            wave[i] *= Mathf.Min(1f, i / 60f) * Mathf.Min(1f, (wave.Length - i) / 2000f);
        }
        return new(Pack(wave), 0, 0);
    }

    private static byte[] Pack(float[] wave)
    {
        float peak = 0.001f;
        foreach (float s in wave) peak = MathF.Max(peak, MathF.Abs(s));
        var data = new byte[wave.Length * 2];
        for (int i = 0; i < wave.Length; i++) BitConverter.TryWriteBytes(data.AsSpan(i * 2), (short)(wave[i] / peak * 15000f));
        return data;
    }
}
