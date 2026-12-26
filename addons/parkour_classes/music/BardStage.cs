using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

public enum BardBand { Off, InFights, Always }

// The Bard's instrument as a thing in the world: its voices, the staff, and the keys and D-pad while the Bard plays instead of fights.
// Those are taken from whatever else they do, and given back after.
public partial class BardStage : Node3D
{
    private sealed class Voice
    {
        public AudioStreamPlayer3D Player;
        public object HeldBy;                   // the button that keeps it going
        public double Left;                     // seconds, for one that nobody holds
        public float Fade = 1f, Volume;
        public bool Ending, Sustains;
        public Instrument Instrument;
        public Pitch Pitch;
    }

    // A piano from A to ; with the black keys above, starting at C
    private static readonly Key[] Piano = [Key.A, Key.W, Key.S, Key.E, Key.D, Key.F, Key.T, Key.G, Key.Y, Key.H, Key.U, Key.J, Key.K, Key.O, Key.L, Key.P, Key.Semicolon];
    private static readonly Key[] Others = [Key.Z, Key.X, Key.C, Key.V, Key.B];
    private static readonly JoyButton[] Pad = [JoyButton.DpadUp, JoyButton.DpadDown, JoyButton.DpadLeft, JoyButton.DpadRight];

    public event Action<int, bool> PianoKey;            // semitones above C, down or up
    public event Action<int> OctaveStep;
    public event Action NextChord, NextInstrument, Leave;

    public StaffView Staff { get; } = new();
    public bool ByKeys { get; private set; } = true;    // the last thing touched was the keyboard

    private readonly List<Voice> _voices = new();
    private readonly List<(StringName Action, InputEvent Event)> _taken = new();
    private bool _playing;

    public bool Playing
    {
        get => _playing;
        set
        {
            if (_playing == value) return;
            _playing = value;
            if (value) Take(); else { GiveBack(); LetGoAll(); }
        }
    }

    // Everything that sounds just now, for tests
    public IEnumerable<(Instrument Instrument, Pitch Pitch)> Sounding => _voices.Where(v => v.Player.Playing && !v.Ending).Select(v => (v.Instrument, v.Pitch));

    public (Instrument Instrument, Pitch Pitch) Latest { get; private set; }

    public void Play(Instrument instrument, Pitch pitch, float volume = 0f, object heldBy = null, double seconds = 0.3)
    {
        volume -= 5f;                                   // room for a band and a few chords at once
        var voice = _voices.Find(v => !v.Player.Playing);
        if (voice == null && _voices.Count >= 24) { voice = _voices[0]; _voices.RemoveAt(0); _voices.Add(voice); }
        if (voice == null)
        {
            AudioBuses.Ensure();
            _voices.Add(voice = new() { Player = new AudioStreamPlayer3D { UnitSize = 9f, MaxDb = 0f, MaxDistance = 80f, Bus = AudioBuses.Music } });
            AddChild(voice.Player);
        }
        (voice.HeldBy, voice.Left, voice.Fade, voice.Volume, voice.Ending, voice.Sustains, voice.Instrument, voice.Pitch) = (heldBy, seconds, 1f, volume, false, BandSounds.Holds(instrument), instrument, pitch);
        voice.Player.Stream = BandSounds.Get(instrument, pitch.Midi);
        voice.Player.VolumeDb = volume;
        voice.Player.Play();
        Latest = (instrument, pitch);
    }

    public void LetGo(object heldBy) { foreach (var voice in _voices) if (Equals(voice.HeldBy, heldBy)) voice.HeldBy = null; }
    public void LetGoAll() { foreach (var voice in _voices) voice.HeldBy = null; }

    public override void _Process(double delta)
    {
        foreach (var voice in _voices)
        {
            if (!voice.Sustains || !voice.Player.Playing) continue;
            voice.Left -= delta;
            if (voice.HeldBy != null || voice.Left > 0) continue;
            voice.Ending = true;
            if ((voice.Fade -= (float)delta / 0.14f) <= 0f) voice.Player.Stop();
            else voice.Player.VolumeDb = voice.Volume + Mathf.LinearToDb(voice.Fade);
        }
    }

    public override void _Input(InputEvent e)
    {
        if (e is InputEventJoypadButton || e is InputEventJoypadMotion { AxisValue: > 0.3f or < -0.3f }) ByKeys = false;
        else if (e is InputEventKey or InputEventMouseButton) ByKeys = true;
        if (!_playing) return;
        if (e is InputEventKey key && (Array.IndexOf(Piano, key.PhysicalKeycode) is var at && at >= 0 || Array.IndexOf(Others, key.PhysicalKeycode) >= 0) && !key.CtrlPressed && !key.MetaPressed)
        {
            GetViewport().SetInputAsHandled();
            if (key.Echo) return;
            if (at >= 0) PianoKey?.Invoke(at, key.Pressed);
            else if (key.Pressed) Other(key.PhysicalKeycode);
        }
        else if (e is InputEventJoypadButton button && Array.IndexOf(Pad, button.ButtonIndex) >= 0)
        {
            GetViewport().SetInputAsHandled();
            if (!button.Pressed) return;
            switch (button.ButtonIndex)
            {
                case JoyButton.DpadUp: OctaveStep?.Invoke(1); break;
                case JoyButton.DpadDown: OctaveStep?.Invoke(-1); break;
                case JoyButton.DpadLeft: NextChord?.Invoke(); break;
                default: NextInstrument?.Invoke(); break;
            }
        }
    }

    private void Other(Key key)
    {
        switch (key)
        {
            case Key.X: OctaveStep?.Invoke(-1); break;
            case Key.C: OctaveStep?.Invoke(1); break;
            case Key.V: NextChord?.Invoke(); break;
            case Key.B: NextInstrument?.Invoke(); break;
            default: Leave?.Invoke(); break;
        }
    }

    private void Take()
    {
        foreach (var action in InputMap.GetActions())
        {
            if (action.ToString().StartsWith("ui_")) continue;
            foreach (var e in InputMap.ActionGetEvents(action))
            {
                bool ours = e is InputEventKey key && (Array.IndexOf(Piano, key.PhysicalKeycode) >= 0 || Array.IndexOf(Others, key.PhysicalKeycode) >= 0)
                    || e is InputEventJoypadButton button && Array.IndexOf(Pad, button.ButtonIndex) >= 0;
                if (!ours) continue;
                _taken.Add((action, e));
                InputMap.ActionEraseEvent(action, e);
            }
        }
    }

    private void GiveBack()
    {
        foreach (var (action, e) in _taken) if (InputMap.HasAction(action)) InputMap.ActionAddEvent(action, e);
        _taken.Clear();
    }

    // The pause menu shows and changes the real buttons, so they are back while it is open
    public override void _Notification(int what)
    {
        if (!_playing) return;
        if (what == NotificationPaused) { GiveBack(); LetGoAll(); }
        else if (what == NotificationUnpaused) Take();
    }

    public override void _ExitTree()
    {
        Playing = false;
        if (IsInstanceValid(Staff)) Staff.QueueFree();
    }
}
