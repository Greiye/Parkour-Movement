using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Music for as long as a fight lasts, in two layers that run in step: Low from the first blow, High on top as it gets hard.
// In combat stance it plays by itself. Tell it of every blow with Stir, so that a fight without a class is heard too.
// A Bard in combat stance has a band of their own, and it makes way for that.
[GlobalClass]
public partial class FightMusic : Node
{
    [Export] public AudioStreamOggVorbis Low { get; set; }      // both loop, and are equally long. Empty: the ones in the music folder
    [Export] public AudioStreamOggVorbis High { get; set; }
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float VolumeDb { get; set; } = -12f;
    [Export] public float FadeIn { get; set; } = 0.6f;          // seconds
    [Export] public float FadeOut { get; set; } = 4f;
    [Export] public float Hold { get; set; } = 6f;              // seconds it goes on after the last blow, out of combat stance
    [Export] public float Calm { get; set; } = 12f;             // seconds without blows for the heat to go

    public ClassController Classes { get; set; }
    public bool Threatened { get; set; }                        // set by the host: someone is after them, blows or not

    public float Heat { get; private set; }                     // 0..1, how hard the fight is
    public float Loudness { get; private set; }                 // 0..1, of the whole
    public float HighLoudness { get; private set; }             // 0..1, of the upper layer
    public bool IsPlaying => _player.Playing;

    private const float Silent = -60f;

    private readonly AudioStreamPlayer _player = new();
    private readonly AudioStreamSynchronized _both = new() { StreamCount = 2 };
    private float _left;

    public override void _Ready()
    {
        Low ??= GD.Load<AudioStreamOggVorbis>("res://addons/parkour_classes/music/fight_low.ogg");
        High ??= GD.Load<AudioStreamOggVorbis>("res://addons/parkour_classes/music/fight_high.ogg");
        Low.Loop = High.Loop = true;
        _both.SetSyncStream(0, Low);
        _both.SetSyncStream(1, High);
        _both.SetSyncStreamVolume(1, Silent);
        AudioBuses.Ensure();
        _player.Bus = AudioBuses.Music;
        _player.Stream = _both;
        AddChild(_player);
    }

    // A blow given or taken, with its damage
    public void Stir(float damage)
    {
        _left = Hold;
        Heat = Mathf.Min(1f, Heat + 0.06f + damage / 90f);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var self = Classes?.Self;
        bool alive = self?.IsAlive != false, theirs = Classes is { InCombat: true, Kit.MakesMusic: true };
        bool fighting = Enabled && alive && !theirs && (Classes?.InCombat == true || Threatened || _left > 0f);
        _left = alive ? Mathf.Max(0f, _left - dt) : 0f;
        Heat = alive ? Mathf.Max(0f, Heat - dt / Calm) : 0f;

        Loudness = Mathf.MoveToward(Loudness, fighting ? 1f : 0f, dt / (fighting || theirs ? FadeIn : FadeOut));
        if (Loudness <= 0f)
        {
            if (_player.Playing) _player.Stop();
            HighLoudness = 0f;
            return;
        }
        bool hurt = self != null && self.Health < self.MaxHealth * 0.35f;
        HighLoudness = Mathf.MoveToward(HighLoudness, hurt ? 1f : Mathf.SmoothStep(0.15f, 0.55f, Heat), dt / 1.5f);
        _player.VolumeDb = VolumeDb + Db(Loudness);
        _both.SetSyncStreamVolume(1, Db(HighLoudness));
        if (!_player.Playing) _player.Play();
    }

    private static float Db(float share) => share <= 0f ? Silent : Mathf.Max(Silent, Mathf.LinearToDb(share));
}
