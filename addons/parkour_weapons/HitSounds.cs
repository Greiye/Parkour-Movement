using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace ParkourWeapons;

// Weapons, hits and the voices of a fight. Plays the numbered recordings in the sounds folder, a random one each time.
// Give it to ParkourWeapons.Sounds and the weapons are heard by themselves; the rest is for the host to play.
// What something is made of comes from metadata "surface" on it or its parents, as for footsteps: metal, wood, body, or else stone.
public partial class HitSounds : Node3D
{
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float VolumeDb { get; set; } = -6f;
    [Export(PropertyHint.Dir)] public string Folder { get; set; } = "res://addons/parkour_weapons/sounds";

    public event Action<string, Vector3> Played;

    public static readonly string[] Names =
    {
        "ring", "clang", "punch", "swing", "slam", "cut",
        "shot", "reload", "pistol_draw", "pistol_away", "bullet_stone", "bullet_wood",
        "knife_draw", "knife_away", "knife_drop", "stick_stone", "stick_wood", "stick_metal",
        "hammer_swing", "hammer_stone", "hammer_wood", "hammer_metal", "hammer_body",
        "seize", "scuffle", "body_fall", "bone", "hurt", "death", "war_cry", "taunt",
        "bow_draw", "bow_shot", "arrow_nock", "arrow_stone", "arrow_straw", "arrow_break",
        "trap_set", "trap_snap", "trap_spring", "tool_swap", "lure",
        "spell_bolt", "spell_cast", "spell_fire", "spell_frost", "spell_burst", "spell_blink", "glyph",
        "card_flick", "card_play", "card_hand", "beat",
        "sword_draw", "sword_away", "sword_swing", "sword_clash", "sword_parry", "sword_lock", "sword_wall",
        "whittle", "wood_tear", "saw", "flake", "stone_snap", "peck", "bind", "bench_put", "stump", "handle_snap", "stretch",
        "glass_break",
    };

    private const float VoiceEvery = 0.6f;      // seconds between two cries from the same throat

    private readonly Dictionary<string, AudioStream> _takes = new();
    private readonly Dictionary<ulong, double> _spoke = new();
    private readonly AudioStreamPlayer3D[] _voices = new AudioStreamPlayer3D[16];
    private int _next;
    private double _clock;

    public override void _Ready()
    {
        TopLevel = true;
        foreach (var name in Names)
        {
            var takes = new AudioStreamRandomizer { RandomPitch = 1.06f, RandomVolumeOffsetDb = 1.5f };
            string Take(int i) => $"{Folder.TrimEnd('/')}/{name}_{i:00}.wav";
            for (int i = 1; ResourceLoader.Exists(Take(i)); i++) takes.AddStream(-1, GD.Load<AudioStream>(Take(i)));
            if (takes.StreamsCount > 0) _takes[name] = takes;
        }
        AudioBuses.Ensure();
        for (int i = 0; i < _voices.Length; i++) AddChild(_voices[i] = new AudioStreamPlayer3D { UnitSize = 7f, MaxDistance = 50f, Bus = AudioBuses.Fight });
    }

    public override void _Process(double delta) => _clock += delta;

    public bool Has(string name) => _takes.ContainsKey(name);

    // name: one of Names
    public void Play(string name, Vector3 at, float louder = 0f, float pitch = 1f)
    {
        if (!Enabled || !IsInsideTree() || !_takes.TryGetValue(name, out var stream)) return;
        var voice = _voices[_next = (_next + 1) % _voices.Length];
        (voice.GlobalPosition, voice.Stream, voice.VolumeDb, voice.PitchScale) = (at, stream, VolumeDb + louder, pitch);
        voice.Play();
        Played?.Invoke(name, at);
    }

    // Cuts a sound short, such as reloading when the gun is put away
    public void Stop(string name)
    {
        if (!_takes.TryGetValue(name, out var stream)) return;
        foreach (var voice in _voices) if (voice.Playing && voice.Stream == stream) voice.Stop();
    }

    // Someone's voice. A dying cry cuts in, the rest wait their turn
    public void Say(string name, Node3D speaker, float louder = 0f, float pitch = 1f)
    {
        ulong id = speaker.GetInstanceId();
        if (name != "death" && _spoke.TryGetValue(id, out double last) && _clock - last < VoiceEvery) return;
        _spoke[id] = _clock;
        Play(name, speaker.GlobalPosition + Vector3.Up * 1.6f, louder, pitch);
    }

    // What a weapon makes of the thing it meets
    public void Meet(Weapon weapon, GodotObject what, Vector3 at, float damage, bool thrown = false)
    {
        string made = SurfaceOf(what) switch { "metal" => "metal", "wood" => "wood", "body" => "body", _ => "stone" };
        switch (weapon)
        {
            case Weapon.Hammer: Play("hammer_" + made, at); break;
            case Weapon.Pistol when made == "body": Play("punch", at, 0f, 1.1f); break;
            case Weapon.Knife when made == "body": Play("cut", at); break;
            case Weapon.Knife when thrown || made != "metal": Play("stick_" + made, at, thrown ? 0f : -4f, thrown ? 1f : 1.12f); break;
            default: if (made == "metal") Struck(what, at, damage); else Play("bullet_" + made, at); break;
        }
    }

    // For something struck by a shot or a blade. Things with no metal in them are left to the weapon's own sound.
    public void Struck(GodotObject what, Vector3 at, float damage)
    {
        if (SurfaceOf(what) == "metal") Play("ring", at, Mathf.Lerp(-6f, 0f, Mathf.Clamp(damage / 60f, 0f, 1f)), Mathf.Lerp(1.12f, 0.96f, Mathf.Clamp(damage / 60f, 0f, 1f)));
    }

    public static string SurfaceOf(GodotObject what)
    {
        for (var node = what as Node; node != null; node = node.GetParent()) if (node.HasMeta("surface")) return node.GetMeta("surface").AsString();
        return "";
    }
}
