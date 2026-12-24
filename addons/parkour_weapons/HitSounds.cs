using System;
using System.Collections.Generic;
using Godot;

namespace ParkourWeapons;

// Hits: metal rings, bodies thud, blocks clang. Plays the numbered recordings in the sounds folder, a random one each time.
// What something is made of comes from metadata "surface" on it or its parents, as for footsteps.
public partial class HitSounds : Node3D
{
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float VolumeDb { get; set; } = -6f;
    [Export(PropertyHint.Dir)] public string Folder { get; set; } = "res://addons/parkour_weapons/sounds";

    public event Action<string, Vector3> Played;

    private readonly Dictionary<string, AudioStream> _takes = new();
    private readonly AudioStreamPlayer3D[] _voices = new AudioStreamPlayer3D[8];
    private int _next;

    public override void _Ready()
    {
        TopLevel = true;
        foreach (var name in new[] { "ring", "clang", "punch", "swing", "slam", "cut" })
        {
            var takes = new AudioStreamRandomizer { RandomPitch = 1.06f, RandomVolumeOffsetDb = 1.5f };
            string Take(int i) => $"{Folder.TrimEnd('/')}/{name}_{i:00}.wav";
            for (int i = 1; ResourceLoader.Exists(Take(i)); i++) takes.AddStream(-1, GD.Load<AudioStream>(Take(i)));
            if (takes.StreamsCount > 0) _takes[name] = takes;
        }
        for (int i = 0; i < _voices.Length; i++) AddChild(_voices[i] = new AudioStreamPlayer3D { UnitSize = 7f, MaxDistance = 50f });
    }

    // name: ring, clang, punch, swing, slam or cut
    public void Play(string name, Vector3 at, float louder = 0f, float pitch = 1f)
    {
        if (!Enabled || !IsInsideTree() || !_takes.TryGetValue(name, out var stream)) return;
        var voice = _voices[_next = (_next + 1) % _voices.Length];
        (voice.GlobalPosition, voice.Stream, voice.VolumeDb, voice.PitchScale) = (at, stream, VolumeDb + louder, pitch);
        voice.Play();
        Played?.Invoke(name, at);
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
