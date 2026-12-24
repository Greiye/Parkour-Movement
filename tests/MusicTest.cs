using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// The Bard's music: spelling and chords by themselves, the pitch that comes out, then playing on the pad and the keyboard with nobody near
public partial class MusicTest : Node
{
    private DemoPlayer _player;
    private int _failures;
    private BardKit Kit => (BardKit)_player.Classes.Kit;

    public override async void _Ready()
    {
        Theory();
        Tuning();
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(10);
        _player.UseClass("Bard");
        await Frames(30);
        await Pad();
        await Keyboard();
        await Songs();
        await Fighting();
        await Leaving();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static string Scale(MusicKey key) => string.Join(" ", Enumerable.Range(1, 8).Select(i => key.Degree(i).Name)).Replace('\u266d', 'b').Replace('\u266f', '#');
    private static string Names(IEnumerable<Pitch> notes) => string.Join(" ", notes.Select(n => n.Name)).Replace('\u266d', 'b').Replace('\u266f', '#');

    private void Theory()
    {
        var c = new MusicKey(0);
        Check("Scales are spelled as written", Scale(c) == "C D E F G A B C" && Scale(new(3)) == "A B C# D E F# G# A" && Scale(new(-3)) == "Eb F G Ab Bb C D Eb" && Scale(new(0, true)) == "A B C D E F G A" && Scale(new(-3, true)) == "C D Eb F G Ab Bb C",
            $"{Scale(new(-3))}; {Scale(new(-3, true))}");
        Check("Every key has seven letters", Enumerable.Range(-6, 13).All(f => new[] { false, true }.All(m => Enumerable.Range(1, 7).Select(i => new MusicKey(f, m).Degree(i).Letter).Distinct().Count() == 7)));
        Check("Middle C and A4", c.Degree(1) is { Midi: 60, Step: 28 } && c.Degree(6) is { Midi: 69, Step: 33 } && Mathf.IsEqualApprox(c.Degree(6).Hz, 440f) && c.Degree(8).Midi == 72);
        Check("Flat and sharp", Names([c.Flat(c.Degree(3)), c.Sharp(c.Degree(4)), c.Flat(c.Degree(7)), c.Flat(c.Degree(1))]) == "Eb F# Bb B" && c.Flat(c.Degree(1)).Midi == 59);
        Check("Twelve keys of a piano in C", Names(Enumerable.Range(60, 12).Select(c.Spell)) == "C C# D Eb E F F# G G# A Bb B", Names(Enumerable.Range(60, 12).Select(c.Spell)));
        Check("And in E flat", Names(Enumerable.Range(60, 12).Select(new MusicKey(-3).Spell)) == "C Db D Eb E F Gb G Ab A Bb B", Names(Enumerable.Range(60, 12).Select(new MusicKey(-3).Spell)));
        Check("Spelling never changes the sound", Enumerable.Range(-6, 13).All(f => Enumerable.Range(40, 50).All(m => new MusicKey(f).Spell(m) is var p && p.Midi == m && Pitch.Mod(7 * p.Fifth, 12) == m % 12 && Math.Abs(p.Alter) < 2)));
        Check("Major and minor chords", Names(Chords.Build(c, c.Degree(1), ChordKind.Major)) == "C E G" && Names(Chords.Build(c, c.Degree(1), ChordKind.Minor)) == "C Eb G" && Names(Chords.Build(c, c.Spell(63), ChordKind.Major)) == "Eb G Bb");
        Check("Chords of the key", string.Join(" ", Enumerable.Range(1, 7).Select(i => Chords.Name(Chords.Build(c, c.Degree(i), ChordKind.InKey)))) == "C Dm Em F G Am B dim");
    }

    // The strongest pitch in what is really played, by how well each candidate fits
    private static double Measure(Instrument of, int midi)
    {
        var data = BandSounds.Get(of, midi).Data;
        int from = (int)(0.2 * BandSounds.Rate), count = Math.Min(data.Length / 2 - from, (int)(0.5 * BandSounds.Rate));
        var wave = Enumerable.Range(0, count).Select(i => BitConverter.ToInt16(data, (from + i) * 2) * (0.5 - 0.5 * Math.Cos(Math.Tau * i / count))).ToArray();
        double Power(double hz)
        {
            double k = 2 * Math.Cos(Math.Tau * hz / BandSounds.Rate), a = 0, b = 0;
            foreach (double s in wave) (a, b) = (s + k * a - b, a);
            return a * a + b * b - k * a * b;
        }
        double want = 440 * Math.Pow(2, (midi - 69) / 12.0), best = want, most = 0;
        for (double cents = -60; cents <= 60; cents += 2) { double hz = want * Math.Pow(2, cents / 1200), p = Power(hz); if (p > most) (best, most) = (hz, p); }
        return best;
    }

    private void Tuning()
    {
        double Off(Instrument of, int midi, int sounds) { double want = 440 * Math.Pow(2, (sounds - 69) / 12.0); return 1200 * Math.Log2(Measure2(of, midi, sounds) / want); }
        foreach (var of in Enum.GetValues<Instrument>())
        {
            int down = of == Instrument.Drum ? 12 : 0;
            var off = new[] { 55, 60, 64, 69, 73, 81 }.Select(m => Off(of, m, m - down)).ToArray();
            Check($"{of} is in tune", off.All(o => Math.Abs(o) <= 6), $"A4 sounds at {Measure2(of, 69, 69 - down):0.0} Hz, worst {off.Max(Math.Abs):0} cents");
        }
        var held = BandSounds.Get(Instrument.Violin, 69);
        short At(int i) => BitConverter.ToInt16(held.Data, i * 2);
        Check("Held notes repeat without a click", held.LoopMode == AudioStreamWav.LoopModeEnum.Forward && Math.Abs(At(held.LoopEnd - 1) - At(held.LoopBegin)) < 3000 && held.LoopEnd * 2 == held.Data.Length, $"{At(held.LoopEnd - 1)} to {At(held.LoopBegin)}");
    }

    private static double Measure2(Instrument of, int midi, int sounds)
    {
        if (sounds == midi) return Measure(of, midi);
        var data = BandSounds.Get(of, midi).Data;       // the drum: its skin sounds an octave down
        int from = (int)(0.08 * BandSounds.Rate), count = (int)(0.4 * BandSounds.Rate);
        double want = 440 * Math.Pow(2, (sounds - 69) / 12.0), best = want, most = 0;
        for (double cents = -60; cents <= 60; cents += 2)
        {
            double hz = want * Math.Pow(2, cents / 1200), re = 0, im = 0;
            for (int i = 0; i < count; i += 4) { double s = BitConverter.ToInt16(data, (from + i) * 2) * (0.5 - 0.5 * Math.Cos(Math.Tau * i / count)), w = Math.Tau * hz * i / BandSounds.Rate; re += s * Math.Cos(w); im += s * Math.Sin(w); }
            if (re * re + im * im > most) (best, most) = (hz, re * re + im * im);
        }
        return best;
    }

    // The plucked ones ring on in real time while the test runs ahead of it, so only the instrument in hand counts
    private string Heard => string.Join(" ", Kit.Stage.Sounding.Where(s => s.Instrument == BardKit.Instrument).Select(s => s.Pitch).OrderBy(p => p.Midi).Select(p => Names([p]) + (p.Midi / 12 - 1)));

    private async Task Quiet() { Kit.Stage.LetGoAll(); await Frames(20); }

    private async Task Pad()
    {
        BardKit.Instrument = Instrument.Violin;
        Check("Nobody is near", !_player.Classes.Foes(18f).Any());
        await Tap(JoyButton.RightStick);
        Check("The staff is up, on the pad's side of the screen", Kit.Stage.Staff.IsVisibleInTree(), $"in combat {_player.Classes.InCombat}");
        await Tap(JoyButton.LeftStick);
        Check("L3 starts playing", Kit.Playing && Kit.Label(PadSlot.X) == "1   C" && Kit.Label(PadSlot.LT) == "Hold: flat", Kit.Label(PadSlot.X));
        var heard = new List<string>();
        foreach (bool upper in new[] { false, true })
        {
            if (upper) await Down(JoyButton.LeftShoulder);
            foreach (var button in new[] { JoyButton.X, JoyButton.Y, JoyButton.B, JoyButton.RightShoulder })
            {
                await Down(button);
                heard.Add(Heard);
                await Up(button);
                await Frames(14);
            }
            if (upper) await Up(JoyButton.LeftShoulder);
        }
        Check("X Y B RB, then with LB, is a scale", string.Join(" ", heard) == "C4 D4 E4 F4 G4 A4 B4 C5", string.Join(" ", heard));

        await Trigger(JoyAxis.TriggerLeft, 1f);
        await Down(JoyButton.B);
        string flat = Heard, sign = Kit.Stage.Staff.Last;
        await Up(JoyButton.B);
        await Trigger(JoyAxis.TriggerLeft, 0f);
        await Quiet();
        await Trigger(JoyAxis.TriggerRight, 1f);
        await Down(JoyButton.RightShoulder);
        string sharp = Heard, sign2 = Kit.Stage.Staff.Last;
        await Up(JoyButton.RightShoulder);
        await Trigger(JoyAxis.TriggerRight, 0f);
        Check("LT is flat, RT is sharp, and the staff shows it", flat == "Eb4" && sharp == "F#4" && sign.StartsWith('b') && sign2.StartsWith('#'), $"{flat} {sharp}, written {sign} {sign2}");

        await Quiet();
        var chords = new List<string>();
        foreach (var _ in new int[3])
        {
            await Tap(JoyButton.DpadLeft);
            await Down(JoyButton.LeftShoulder);
            await Down(JoyButton.Y);
            chords.Add(Heard);
            await Up(JoyButton.Y);
            await Up(JoyButton.LeftShoulder);
            await Quiet();
        }
        Check("D-pad left: key, major and minor chords", chords.SequenceEqual(["A4 C5 E5", "A4 C#5 E5", "A4 C5 E5"]), string.Join(", ", chords));
        await Tap(JoyButton.DpadLeft);
        await Tap(JoyButton.DpadUp);
        await Down(JoyButton.X);
        string high = Heard;
        await Frames(100);
        bool goesOn = Heard == high;
        await Up(JoyButton.X);
        await Frames(25);
        Check("D-pad up is an octave, a held bow goes on and stops when let go", high == "C5" && goesOn && Heard == "", $"{high}, then '{Heard}'");
        await Tap(JoyButton.DpadDown);
        var given = new List<string>();
        foreach (var _ in new int[5]) { await Tap(JoyButton.DpadRight); await Down(JoyButton.X); given.Add($"{Kit.Stage.Latest.Instrument} {Kit.Prop}"); await Up(JoyButton.X); await Frames(12); }
        Check("D-pad right goes through the instruments, each in hand", given.SequenceEqual(["Harp Harp", "Drum Drum", "Lute Lute", "Flute Flute", "Violin Violin"]), string.Join(", ", given));
        Check("The D-pad did nothing else", !_player.Classes.SwordOut && Engine.TimeScale == 1.0, $"sword {_player.Classes.SwordOut}, time {Engine.TimeScale}");
        await Frames(360);
        Check("It goes on with nobody near", Kit.Playing && _player.Classes.InCombat);
    }

    private async Task Keyboard()
    {
        var heard = new List<string>();
        foreach (var key in new[] { Key.A, Key.W, Key.S, Key.E, Key.D, Key.F, Key.T, Key.G, Key.Y, Key.H, Key.U, Key.J, Key.K })
        {
            await Press(key, true);
            heard.Add(Heard);
            await Press(key, false);
            await Frames(14);
        }
        Check("A to K with W E T Y U is a piano", string.Join(" ", heard) == "C4 C#4 D4 Eb4 E4 F4 F#4 G4 G#4 A4 Bb4 B4 C5", string.Join(" ", heard));
        await Press(Key.A, true);
        await Press(Key.D, true);
        await Press(Key.G, true);
        Check("Three keys at once are a chord", Heard == "C4 E4 G4" && Kit.Stage.Staff.Last.Replace("n", "") == "C E G", $"{Heard}, written {Kit.Stage.Staff.Last}");
        foreach (var key in new[] { Key.A, Key.D, Key.G }) await Press(key, false);
        Vector3 at = _player.GlobalPosition;
        await Press(Key.W, true);
        await Frames(30);
        await Press(Key.W, false);
        float moved = _player.GlobalPosition.DistanceTo(at);
        await Press(Key.Up, true);
        await Frames(40);
        await Press(Key.Up, false);
        Check("W plays, the arrows walk", moved < 0.05f && _player.GlobalPosition.DistanceTo(at) > 0.4f, $"{moved:0.00} m, then {_player.GlobalPosition.DistanceTo(at):0.00} m");
        BardKit.KeyIndex = System.Array.IndexOf(BardKit.KeyNames, "Eb");
        await Press(Key.E, true);
        Check("In E flat, E flat needs no sign", Heard == "Eb4" && Names([BardKit.Key.Degree(1)]) == "Eb" && !Kit.Stage.Staff.Last.StartsWith('b'), $"{BardKit.Key.Name}, written {Kit.Stage.Staff.Last}");
        await Press(Key.E, false);
        await Press(Key.D, true);
        Check("And E needs a natural", Kit.Stage.Staff.Last == "nE", Kit.Stage.Staff.Last);
        await Press(Key.D, false);
        BardKit.KeyIndex = 0;
        await Frames(2);
    }

    private async Task Songs()
    {
        async Task Play(params Key[] keys) { foreach (var key in keys) { await Press(key, true); await Frames(8); await Press(key, false); await Frames(8); } }
        await Play(Key.A, Key.D, Key.F, Key.G);
        Check("1 3 4 5 is the March", Kit.Knows(BardKit.Song.March) && _player.Classes.Self.Hasted > 0f, $"hasted {_player.Classes.Self.Hasted:0.0}");
        await Play(Key.D, Key.D, Key.F, Key.G);
        Check("3 3 4 5 is the Anthem", Kit.Knows(BardKit.Song.Anthem) && _player.Classes.Self.Buffed > 0f, $"buffed {_player.Classes.Self.Buffed:0.0}");
        await Play(Key.D, Key.D, Key.G, Key.D);
        await Play(Key.A, Key.G, Key.A, Key.G);
        Check("3 3 5 3 and 1 5 1 5 are the others", Kit.Knows(BardKit.Song.Lullaby) && Kit.Knows(BardKit.Song.Drums));
    }

    private async Task Fighting()
    {
        await Press(Key.Z, true);
        await Press(Key.Z, false);
        Check("Z leaves, and the buttons fight again", !Kit.Playing && Kit.Label(PadSlot.X) == "High note" && InputMap.ActionGetEvents("bard_low").Any(e => e is InputEventKey { PhysicalKeycode: Key.E }) && InputMap.ActionGetEvents("forward").Any(e => e is InputEventKey { PhysicalKeycode: Key.W }));
        async Task Note(JoyButton button) { while (Kit.OnBeat) await Frames(1); while (!Kit.OnBeat) await Frames(1); await Tap(button); await Frames(8); }
        BardKit.Band = BardBand.Off;
        await Frames(120);
        var pitches = new List<int>();
        foreach (var button in new[] { JoyButton.B, JoyButton.Y, JoyButton.X }) { await Note(button); pitches.Add(Kit.Stage.Latest.Pitch.Midi); }
        Check("Low, middle and high rise", pitches[0] > 0 && pitches.All(p => BardKit.Key.Spell(p).Alter == 0), string.Join(" ", pitches));
        int before = Kit.Stage.Staff.Count;
        foreach (var button in new[] { JoyButton.Y, JoyButton.Y, JoyButton.X }) await Note(button);
        await Frames(240);
        Check("Middle, middle, high plays the Ode to Joy on the staff", Kit.Stage.Staff.Count >= before + 9, $"{Kit.Stage.Staff.Count - before} notes");
        BardKit.Band = BardBand.InFights;
    }

    private async Task Leaving()
    {
        string Bindings() => string.Join("|", InputMap.GetActions().Select(a => a.ToString()).Where(a => !a.StartsWith("ui_")).OrderBy(a => a).Select(a => a + ":" + string.Join(",", InputMap.ActionGetEvents(a).Select(e => e.AsText()).OrderBy(t => t))));
        string was = Bindings();
        if (!_player.Classes.InCombat) await Tap(JoyButton.RightStick);
        await Tap(JoyButton.LeftStick);
        bool taken = Kit.Playing && Bindings() != was;
        GetTree().Paused = true;
        await Frames(2);
        bool paused = Bindings() == was;
        GetTree().Paused = false;
        await Frames(2);
        bool again = Bindings() != was;
        _player.UseClass("Fighter");
        await Frames(5);
        Check("Every button is given back, for the pause menu too", taken && paused && again && was.Split('|').All(Bindings().Split('|').Contains), $"{taken} {paused} {again}");
        _player.UseClass("Bard");
        await Frames(5);
        Check("And a second Bard starts afresh", !Kit.Playing && Kit.Stage.Staff.IsInsideTree());
    }

    // --- pad and keys

    private async Task Press(Key key, bool down) { Input.ParseInputEvent(new InputEventKey { PhysicalKeycode = key, Pressed = down }); await Frames(3); }
    private async Task Down(JoyButton button) { Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = true }); await Frames(3); }
    private async Task Up(JoyButton button) { Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = false }); await Frames(3); }
    private async Task Tap(JoyButton button) { await Down(button); await Up(button); }
    private async Task Trigger(JoyAxis axis, float value) { Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value }); await Frames(3); }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string what, bool passed, string detail = "")
    {
        if (!passed) _failures++;
        GD.Print($"{(passed ? "PASS" : "FAIL")}  {what}{(detail == "" ? "" : $"  ({detail})")}");
    }
}
