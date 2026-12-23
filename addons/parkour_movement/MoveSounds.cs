using System;
using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// Footsteps by surface, landings, scrapes, cloth, grabs and tired breathing. Everything is synthesised, so there is nothing
// to import; put your own recordings in Replace to override any of them.
// Ground gets its sound from metadata "surface" on the collider or its parent: stone (the default), metal, wood, grass or gravel.
[GlobalClass]
public partial class MoveSounds : Node3D
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public Skeleton3D Skeleton { get; set; }
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float VolumeDb { get; set; } = -8f;
    [Export] public Godot.Collections.Dictionary<string, AudioStream> Replace { get; set; } = new();  // "step_stone", "land", "skid", "cloth", "grab", "crash", "breath_in", "breath_out"

    public event Action<string, Vector3> Played;    // name and place; also for noise that enemies could hear
    public string Surface { get; private set; } = "stone";

    private readonly Dictionary<string, AudioStream> _made = new();
    private readonly AudioStreamPlayer3D[] _voices = new AudioStreamPlayer3D[8];
    private readonly RandomNumberGenerator _rng = new();
    private readonly int[] _feet = { -1, -1 };
    private readonly float[] _along = new float[2];
    private readonly bool[] _swinging = new bool[2];
    private int _next;
    private float _sinceStep, _breath;
    private bool _in;
    private PhysicsRayQueryParameters3D _ray;

    public override void _Ready()
    {
        TopLevel = true;
        for (int i = 0; i < _voices.Length; i++) AddChild(_voices[i] = new AudioStreamPlayer3D { UnitSize = 6f, MaxDistance = 45f });
        for (int i = 0; i < Skeleton.GetBoneCount(); i++)
        {
            string name = Skeleton.GetBoneName(i);
            if (name.EndsWith("LeftFoot")) _feet[0] = i; else if (name.EndsWith("RightFoot")) _feet[1] = i;
        }
        Motor.Landed += hard => { FindSurface(); Play("step_" + Surface, 2f + 6f * hard); if (hard > 0.25f) Play("land", -8f + 12f * hard); };
        Motor.Rolled += () => { Play("land", -4f); Play("cloth", 0f); };
        Motor.Skidded += () => Play("skid", 0f);
        Motor.SlideStarted += () => Play("skid", 2f, 0.8f);
        Motor.Crashed += () => Play("crash", 6f);
        Motor.Fell += _ => Play("crash", 0f);
        Motor.Braced += () => Play("grab", 2f);
        Motor.LedgeGrabbed += () => Play("grab", 2f);
        Motor.BarGrabbed += () => Play("grab", 0f, 1.3f);
        Motor.PoleGrabbed += () => Play("grab", 0f, 1.3f);
        Motor.MantleStarted += () => { Play("grab", 0f); Play("cloth", -2f); };
        Motor.VaultStarted += () => { Play("grab", 0f); Play("cloth", 0f); };
        Motor.WallKicked += () => { Play("step_stone", 5f); Play("cloth", 0f); };
        Motor.Dashed += () => Play("cloth", 2f);
        Motor.FlipStarted += _ => Play("cloth", 2f, 0.8f);
        Motor.PushedOff += () => Play("cloth", -8f);
        Motor.CatLeaped += () => Play("cloth", 2f);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _sinceStep += dt;
        Steps(dt);
        Breathe(dt);
    }

    // A foot comes down as it stops swinging forward and starts going back under the body
    private void Steps(float dt)
    {
        if (_feet[0] < 0 || _feet[1] < 0 || dt <= 0f) return;
        Vector3 v = Motor.Body.Velocity with { Y = 0f };
        float speed = v.Length();
        bool onFoot = (Motor.Body.IsOnFloor() || Motor.IsWallRunning || Motor.IsWallClimbing) && !Motor.IsSliding && !Motor.IsRolling && !Motor.IsSkidding && !Motor.IsCrawling && !Motor.IsRagdolling && !Motor.IsFallen;
        Vector3 dir = Motor.IsWallClimbing ? Vector3.Up : speed > 0.4f ? v / speed : Vector3.Zero;
        for (int i = 0; i < 2; i++)
        {
            float at = (Skeleton.GlobalBasis * Skeleton.GetBoneGlobalPose(_feet[i]).Origin).Dot(dir), rate = (at - _along[i]) / dt;
            _along[i] = at;
            if (!onFoot || dir == Vector3.Zero) { _swinging[i] = false; continue; }
            if (rate > 0.3f) _swinging[i] = true;
            else if (_swinging[i] && rate < 0f)
            {
                _swinging[i] = false;
                if (_sinceStep < 0.14f) continue;
                _sinceStep = 0f;
                FindSurface();
                Play("step_" + Surface, Mathf.Lerp(-14f, 1f, Mathf.Clamp(speed / 7f, 0f, 1f)) - (Motor.IsCrouching ? 6f : 0f));
            }
        }
    }

    private void Breathe(float dt)
    {
        float tired = Mathf.Clamp((Motor.Exertion - 0.45f) / 0.55f, 0f, 1f);
        if (tired <= 0f) { _breath = 0.3f; return; }
        if ((_breath -= dt) > 0f) return;
        _in = !_in;
        _breath = Mathf.Lerp(0.95f, 0.5f, tired);
        Play(_in ? "breath_in" : "breath_out", Mathf.Lerp(-22f, -9f, tired));
    }

    private void FindSurface()
    {
        Surface = "stone";
        Vector3 at = Motor.Body.GlobalPosition;
        _ray ??= new PhysicsRayQueryParameters3D { Exclude = new Godot.Collections.Array<Rid> { Motor.Body.GetRid() } };
        (_ray.From, _ray.To, _ray.CollisionMask) = (at + Vector3.Up * 0.3f, at + Vector3.Down * 0.4f, Motor.WorldMask);
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        if (hit.Count == 0) return;
        for (var node = hit["collider"].AsGodotObject() as Node; node != null; node = node.GetParent())
            if (node.HasMeta("surface")) { Surface = node.GetMeta("surface").AsString(); return; }
    }

    public void Play(string name, float louder = 0f, float pitch = 1f)
    {
        if (!Enabled || !IsInsideTree()) return;
        var voice = _voices[_next = (_next + 1) % _voices.Length];
        voice.GlobalPosition = Motor.Body.GlobalPosition + Vector3.Up * (name.StartsWith("breath") ? 1.6f : 0.2f);
        voice.Stream = Get(name);
        voice.VolumeDb = VolumeDb + louder;
        voice.PitchScale = pitch * _rng.RandfRange(0.92f, 1.08f);
        voice.Play();
        Played?.Invoke(name, voice.GlobalPosition);
    }

    private AudioStream Get(string name)
    {
        if (Replace.TryGetValue(name, out var own) && own != null) return own;
        if (_made.TryGetValue(name, out var made)) return made;
        // seconds, fade, brightness 0..1, ring in Hz, ring share, attack seconds, grains per second
        return _made[name] = name switch
        {
            "step_metal" => Make(0.28f, 16f, 0.5f, 410f, 0.45f, 0.002f, 0f),
            "step_wood" => Make(0.16f, 34f, 0.22f, 150f, 0.6f, 0.003f, 0f),
            "step_grass" => Make(0.2f, 20f, 0.35f, 0f, 0f, 0.03f, 0f),
            "step_gravel" => Make(0.22f, 15f, 0.8f, 0f, 0f, 0.008f, 160f),
            "land" => Make(0.3f, 15f, 0.12f, 62f, 0.7f, 0.004f, 0f),
            "skid" => Make(0.45f, 6f, 0.55f, 0f, 0f, 0.03f, 260f),
            "cloth" => Make(0.22f, 12f, 0.3f, 0f, 0f, 0.05f, 0f),
            "grab" => Make(0.12f, 38f, 0.3f, 120f, 0.35f, 0.002f, 0f),
            "crash" => Make(0.4f, 12f, 0.25f, 75f, 0.6f, 0.002f, 0f),
            "breath_in" => Make(0.42f, 3f, 0.6f, 0f, 0f, 0.2f, 0f),
            "breath_out" => Make(0.5f, 5f, 0.28f, 0f, 0f, 0.09f, 0f),
            _ => Make(0.13f, 42f, 0.4f, 95f, 0.4f, 0.002f, 0f), // step_stone
        };
    }

    private static AudioStreamWav Make(float seconds, float fade, float bright, float ring, float ringShare, float attack, float grains)
    {
        const int rate = 22050;
        var random = new Random(7);
        var wave = new float[(int)(seconds * rate)];
        float smooth = 0f, grain = 1f, top = 0.001f;
        for (int i = 0; i < wave.Length; i++)
        {
            float t = i / (float)rate;
            if (grains > 0f) grain = random.NextDouble() < grains / rate ? 1f : grain * 0.992f;
            smooth = Mathf.Lerp(smooth, (float)random.NextDouble() * 2f - 1f, 0.03f + bright * 0.7f);
            float v = smooth * grain * (1f - ringShare) + Mathf.Sin(Mathf.Tau * ring * t) * ringShare * 0.4f;
            wave[i] = v * Mathf.Min(1f, t / attack) * Mathf.Exp(-fade * t) * Mathf.Min(1f, (seconds - t) / 0.02f);
            top = Mathf.Max(top, Mathf.Abs(wave[i]));
        }
        var data = new byte[wave.Length * 2];
        for (int i = 0; i < wave.Length; i++) BitConverter.TryWriteBytes(data.AsSpan(i * 2), (short)(wave[i] / top * 26000f));
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = data };
    }
}
