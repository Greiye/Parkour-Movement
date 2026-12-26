using System;
using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// Footsteps and landings by surface, slides, cloth, grabs, hands along ledges and bars, stumbles, wind, voice and tired breathing, from the recordings in the sounds folder.
// Without that folder the main ones are synthesised instead. Put your own in Replace to override any of them.
// Ground gets its sound from metadata "surface" on the collider or its parent: stone (the default), metal, wood, grass, gravel or wet.
[GlobalClass]
public partial class MoveSounds : Node3D
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public Skeleton3D Skeleton { get; set; }
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float VolumeDb { get; set; } = -8f;
    [Export] public Godot.Collections.Dictionary<string, AudioStream> Replace { get; set; } = new();  // "step_stone", "land", "skid", "cloth", "grab", "crash", "breath_in", "breath_out", or a name from MoveRecordings
    [Export(PropertyHint.Dir)] public string Recordings { get; set; } = "res://addons/parkour_movement/sounds";     // empty = synthesised only
    [Export] public bool Voice { get; set; } = true;            // grunts and sounds of effort; breathing stays
    [Export] public bool Wind { get; set; } = true;

    public event Action<string, Vector3> Played;    // name and place; also for noise that enemies could hear
    public float LastVolumeDb { get; private set; }   // of the sound that Played is telling about
    public string Surface { get; private set; } = "stone";

    private const float SprintStep = 6.5f;          // m/s from which feet strike the ground as in a sprint

    private readonly Dictionary<string, AudioStream> _made = new();
    private readonly AudioStreamPlayer3D[] _voices = new AudioStreamPlayer3D[12];
    private readonly RandomNumberGenerator _rng = new();
    private readonly int[] _feet = { -1, -1 };
    private readonly float[] _along = new float[2];
    private readonly bool[] _swinging = new bool[2];
    private readonly Dictionary<string, (AudioStreamPlayer3D Player, float Level)> _loops = new();
    private Dictionary<string, (AudioStream Stream, float Trim)> _recorded = new();
    private int _next;
    private float _sinceStep, _breath, _sinceVoice = 10f, _sinceKnock = 10f, _knock, _crawled, _shifted, _sincePivot, _swung, _creak;
    private bool _in;
    private Vector3 _hands, _heading;
    private int _tilted;
    private ParkourRagdoll _ragdoll;
    private PhysicsRayQueryParameters3D _ray;

    public override void _Ready()
    {
        AudioBuses.Ensure();
        TopLevel = true;
        _recorded = MoveRecordings.Load(Recordings);
        for (int i = 0; i < _voices.Length; i++) AddChild(_voices[i] = new AudioStreamPlayer3D { UnitSize = 6f, MaxDistance = 45f, Bus = AudioBuses.Movement });
        for (int i = 0; i < Skeleton.GetBoneCount(); i++)
        {
            string name = Skeleton.GetBoneName(i);
            if (name.EndsWith("LeftFoot")) _feet[0] = i; else if (name.EndsWith("RightFoot")) _feet[1] = i;
        }
        // Each line names the sound, then the recording that suits it best
        Motor.Landed += hard =>
        {
            FindSurface();
            Play("step_" + Surface, 2f + 6f * hard);
            if (hard > 0.25f) Play("land", -8f + 12f * hard, take: hard > 0.5f ? "land_hard" : "land_soft");
            if (hard > 0.4f) Play("land_" + Surface, -9f + 9f * hard);
            if (hard > 0.7f) Say("grunt");
        };
        Motor.PrecisionLanded += () => { FindSurface(); Play("step_" + Surface, 4f); };
        Motor.Rolled += () => { FindSurface(); Play("land", -4f, take: "roll"); Play("land_" + Surface, -7f); Play("cloth", 0f); };
        Motor.Skidded += () => { FindSurface(); Play("skid", 0f, take: "slide_end_" + SlideSurface); };
        Motor.SlideStarted += () => { FindSurface(); Play("skid", 2f, 0.8f, "slide_start_" + SlideSurface); };
        Motor.SlideEnded += () => { if (Motor.Body.IsOnFloor()) Play("slide_end_" + SlideSurface, -3f); };
        Motor.Crashed += () => { Play("crash", 6f, take: "land_hard"); Say("grunt"); };
        Motor.Fell += _ => { if (!Motor.IsPronedOut) { Play("crash", 0f, take: "land_hard"); Say("grunt"); } };
        Motor.RagdollStarted += ListenToRagdoll;
        Motor.Braced += () => Play("grab", 2f);
        Motor.LedgeGrabbed += () => Play("grab", 2f);
        Motor.BarGrabbed += () => Play("grab", 0f, 1.3f, "bar_grab");
        Motor.PoleGrabbed += () => Play("grab", 0f, 1.3f, "bar_grab");
        Motor.PipeGrabbed += () => Play("grab", 0f, 1.3f, "bar_grab");
        Motor.ZipStarted += () => Play("grab", 0f, 1.3f, "bar_grab");
        Motor.CornerSwung += () => Play("grab", 0f);
        Motor.MantleStarted += () => { Play("grab", 0f); Play("cloth", -2f); Say("effort"); };
        Motor.LedgeClimbStarted += () => { Play("climb", 0f); Say("effort"); };
        Motor.LedgeJumped += () => { Play("cloth", 0f); Say("jump_grunt"); };
        Motor.VaultStarted += () => { Play("grab", 0f, take: "vault"); Play("cloth", 0f); };
        Motor.WallKicked += () => { Play("step_stone", 5f, take: "wall_jump"); Play("cloth", 0f); Say("jump_grunt"); };
        Motor.TicTacked += () => Play("step_stone", 3f, take: "wall_jump");
        Motor.WallClimbStarted += () => Say("effort");
        Motor.Dashed += () => { Play("cloth", 2f); Play("whoosh", 0f); };
        Motor.FlipStarted += _ => { Play("cloth", 2f, 0.8f); Play("whoosh", -2f); };
        Motor.HandPlanted += _ => Play("hold", Motor.IsHandstanding ? -8f : -2f);
        Motor.PushedOff += () => Play("cloth", -8f);
        Motor.PrecisionJumped += () => Play("push_off", 0f);
        Motor.SlideHopped += () => Play("push_off", 0f);
        Motor.Lunged += () => { Play("lunge", 0f); Say("effort"); };
        Motor.MagicBurst += _ => Play("burst", 0f);
        Motor.SteppedUp += () => Play("step_up", 0f);
        Motor.WallRunStarted += () => Play("step_stone", 0f, take: "wall_jump");
        Motor.LedgeLowered += () => Play("lower", 0f);
        Motor.LedgeReleased += () => Play("let_go", 0f);
        Motor.BarReleased += () => Play("let_go", 0f);
        Motor.PoleReleased += () => Play("let_go", 0f);
        Motor.PipeReleased += () => Play("let_go", 0f);
        Motor.ZipEnded += () => Play("let_go", 0f);
        Motor.SqueezeStarted += () => Play("squeeze", 0f);
        Motor.Stumbled += () => Play("stumble", 0f);
        Motor.JumpBotched += () => Play("stumble", -6f);
        Motor.GettingUp += () => Play("get_up", 0f);
        Motor.Winded += () => { _breath = 1.4f; Play("gasp", 0f); };
        Motor.CaughtBreath += () => Play("sigh", 0f);
        Motor.CoverLeft += () => Play("cloth", -6f, take: "cover");
        Motor.LimbClimbStarted += () => Play("grab", 0f, take: "hold");
        Motor.LimbPlaced += limb => { if (Motor.Limbs[limb].IsHand) Play("hold", 0f); else Play("step_stone", -10f, take: "wall_step"); };
        Motor.LedgeSlipped += () => { Play("slip", 0f); Say("effort"); };
        Motor.BalanceLost += () => Say("effort");
        Motor.CrouchStarted += () => Play("cloth", -10f);
        Motor.CrouchEnded += () => Play("cloth", -10f);
        Motor.ProneStarted += () => Play("cloth", 0f, take: "prone");
        Motor.RolledOver += () => Play("cloth", 0f, take: "crawl");
        Motor.Rising += _ => Play("cloth", 0f, take: "crawl");
        Motor.CoverTaken += () => Play("cloth", 0f, take: "cover");
        Motor.Hurt += (amount, _) => { if (amount >= 8f) Say("grunt"); };
        Motor.CatLeaped += () => { Play("cloth", 2f); Say("jump_grunt"); };
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _sinceStep += dt;
        _sinceVoice += dt;
        _sinceKnock += dt;
        Steps(dt);
        Crawl(dt);
        Hands();
        Turns(dt);
        Breathe(dt);
        GripCreak(dt);
        Loops(dt);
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
                Play("step_" + Surface, Mathf.Lerp(-14f, 1f, Mathf.Clamp(speed / 7f, 0f, 1f)) - (Motor.IsCrouching ? 6f : 0f),
                    take: Motor.IsWallRunning || Motor.IsWallClimbing ? "wall_step" : Motor.IsCrouching && Surface == "stone" ? "sneak" : speed > SprintStep ? "sprint_" + Surface : null);
            }
        }
    }

    // Elbows and knees along the floor
    private void Crawl(float dt)
    {
        if (!Motor.IsCrawling || !Motor.Body.IsOnFloor()) { _crawled = 0f; return; }
        if ((_crawled += (Motor.Body.Velocity with { Y = 0f }).Length() * dt) < 0.55f) return;
        _crawled = 0f;
        Play("crawl", -2f);
    }

    // Hand over hand along a ledge or pipe and up a pole, sideways through a gap, and the bar's creak at either end of a swing
    private void Hands()
    {
        string name = Motor.IsHanging ? "shimmy" : Motor.IsOnPipe || (Motor.IsOnPole && Motor.PoleClimb >= 0f) ? "pipe_move" : Motor.IsSqueezing ? "squeeze" : null;
        Vector3 here = Motor.Body.GlobalPosition;
        float gone = here.DistanceTo(_hands);
        _hands = here;
        // Taking hold and being put somewhere else aren't climbing
        if (name == null || gone > 0.3f) _shifted = 0f;
        else if ((_shifted += gone) >= 0.42f) { _shifted = 0f; Play(name, 0f); }

        if (!Motor.IsOnBar) { _swung = 0f; return; }
        float swing = Motor.SwingAngle;
        if (Mathf.Abs(swing) > 0.35f && Mathf.Sign(swing) != Mathf.Sign(_swung)) { if (_swung != 0f) Play("bar_creak", 0f); _swung = swing; }
    }

    // The sole twists as they turn sharply on it, and the arms go out as they nearly come off a beam
    private void Turns(float dt)
    {
        Vector3 v = Motor.Body.Velocity with { Y = 0f };
        _sincePivot += dt;
        bool running = Motor.Body.IsOnFloor() && !Motor.IsSliding && !Motor.IsSkidding && !Motor.IsRolling && !Motor.IsCrouching && !Motor.IsDashing && !Motor.IsRagdolling;
        if (running && _sincePivot > 0.7f && v.Length() > 1.5f && _heading.Length() > 2f && v.Normalized().Dot(_heading.Normalized()) < 0.7f)
        {
            _sincePivot = 0f;
            Play("pivot", Mathf.Lerp(-6f, 0f, Mathf.Clamp(v.Length() / 7f, 0f, 1f)));
        }
        _heading = running ? _heading.Lerp(v, 1f - Mathf.Exp(-4f * dt)) : Vector3.Zero;

        int tilted = Motor.IsBalancing && Mathf.Abs(Motor.Lean) > 0.55f ? Mathf.Sign(Motor.Lean) : 0;
        if (tilted != 0 && tilted != _tilted) Play("wobble", 0f);
        if (tilted != 0 || Mathf.Abs(Motor.Lean) < 0.3f) _tilted = tilted;
    }

    // Breathing starts at exertion 0.30 (was 0.45) so tiredness is audible before it is desperate.
    // Pure functions of exertion/tiredness, exposed for tests.
    public static float BreathTired(float exertion) => Mathf.Clamp((exertion - 0.30f) / 0.70f, 0f, 1f);
    public static float BreathVolumeDb(float tired) => Mathf.Lerp(-22f, -9f, Mathf.Clamp(tired, 0f, 1f));
    public static float BreathInterval(float tired, bool whole) => Mathf.Lerp(0.95f, 0.5f, Mathf.Clamp(tired, 0f, 1f)) * (whole ? 2f : 1f);

    // 0 while the grip is sound (>= 0.4), rising to 1 as it gives out entirely
    public static float GripCreakLevel(float grip) => Mathf.Clamp((0.4f - grip) / 0.4f, 0f, 1f);

    private void Breathe(float dt)
    {
        float tired = BreathTired(Motor.Exertion);
        if (tired <= 0f) { _breath = 0.3f; return; }
        if ((_breath -= dt) > 0f) return;
        // A recorded breath is in and out in one
        bool whole = _recorded.ContainsKey("breath") && !Replace.ContainsKey("breath_in") && !Replace.ContainsKey("breath_out");
        _in = whole || !_in;
        _breath = BreathInterval(tired, whole);
        if (whole) Play("breath_in", BreathVolumeDb(tired), take: "breath");
        else Play(_in ? "breath_in" : "breath_out", BreathVolumeDb(tired));
    }

    // Cloth and skin straining on the hold as the grip fails: louder, lower and more often the worse it gets.
    // Reuses the existing "cloth" recording/synth, so no new asset (credits already in sounds/CREDITS.md).
    private void GripCreak(float dt)
    {
        if (!Enabled || !Motor.IsGripping || !Motor.LimitedGrip) { _creak = 0f; return; }
        float level = GripCreakLevel(Motor.Grip);
        if (level <= 0f) { _creak = 0f; return; }
        if ((_creak -= dt) > 0f) return;
        _creak = Mathf.Lerp(0.9f, 0.35f, level) * _rng.RandfRange(0.85f, 1.15f);
        Play("cloth", Mathf.Lerp(-12f, 0f, level), Mathf.Lerp(0.8f, 0.6f, level));
    }

    // What a limp body hits is heard as it hits, not when it has come to rest
    private void ListenToRagdoll()
    {
        if (_ragdoll == Motor.Ragdoll) return;
        _ragdoll = Motor.Ragdoll;
        _ragdoll.Grabbed += (_, _) => Play("grab", 0f);
        _ragdoll.Impact += (part, knock) =>
        {
            if (part is "LeftHand" or "RightHand" || (_sinceKnock < 0.2f && knock < _knock * 1.5f)) return; // a light touch doesn't hide the real blow
            (_sinceKnock, _knock) = (0f, knock);
            Play("crash", Mathf.Lerp(-12f, 2f, Mathf.Clamp((knock - 3f) / 9f, 0f, 1f)), take: knock > 6f ? "land_hard" : "land_soft");
            if (knock > 6f) Say("grunt");
        };
    }

    // "grunt", "effort" or "jump_grunt". The voice doesn't talk over itself, or comment on every move of a quick run
    public void Say(string name)
    {
        if (!Voice || _sinceVoice < 1.2f) return;
        _sinceVoice = 0f;
        Play(name);
    }

    // Sliding and wind go on for as long as the movement does, fading in and out. Recordings only.
    private void Loops(float dt)
    {
        Vector3 v = Motor.Body.Velocity;
        bool floor = Motor.Body.IsOnFloor(), wind = Enabled && Wind && !Motor.IsRagdolling;
        float over(float from, float to, float speed) => Mathf.Clamp((speed - from) / (to - from), 0f, 1f);
        float fall = wind && !floor ? over(5f, 14f, -v.Y) : 0f;
        Loop("wind_fall", fall, dt);
        Loop("wind_run", wind && floor ? over(6f, 10f, v.Length()) : 0f, dt);
        Loop("wind_fast", wind && !floor ? over(7f, 13f, (v with { Y = 0f }).Length()) * (1f - fall) : 0f, dt);
        Loop("zip", Enabled && Motor.IsZipping ? 0.25f + 0.75f * over(1.5f, 9f, Motor.ZipSpeed) : 0f, dt, 0.85f + 0.3f * over(1.5f, 9f, Motor.ZipSpeed));
        Loop("pole_slide", Enabled && Motor.IsOnPole && Motor.PoleClimb < -1.5f ? 1f : 0f, dt);
        string slide = Enabled && Motor.IsSliding ? "slide_loop_" + SlideSurface : null;
        foreach (var name in SlideLoops) Loop(name, name == slide ? 0.7f : 0f, dt);
    }

    private static readonly string[] SlideLoops = { "slide_loop_stone", "slide_loop_grass", "slide_loop_gravel", "slide_loop_metal", "slide_loop_wood", "slide_loop_wet" };

    private void Loop(string name, float level, float dt, float pitch = 1f)
    {
        if (!_loops.TryGetValue(name, out var loop))
        {
            if (level <= 0f || Find(name, null).Stream == null) return;
            AddChild(loop.Player = new AudioStreamPlayer3D { UnitSize = 6f, MaxDistance = 45f, Bus = AudioBuses.Movement });
        }
        loop.Level = Mathf.MoveToward(loop.Level, level, dt * 7f);
        _loops[name] = loop;
        if (loop.Level <= 0f) { loop.Player.Stop(); return; }
        loop.Player.GlobalPosition = Motor.Body.GlobalPosition + Vector3.Up * (name.StartsWith("wind") ? 1.6f : 0.2f);
        var (stream, trim, _) = Find(name, null);
        loop.Player.VolumeDb = VolumeDb + trim + Mathf.LinearToDb(loop.Level);
        loop.Player.PitchScale = pitch;
        if (loop.Player.Playing) return;
        loop.Player.Stream = stream;
        loop.Player.Play();
    }

    // A surface of your own that has no recordings slides like stone
    private string SlideSurface => _recorded.ContainsKey("slide_loop_" + Surface) ? Surface : "stone";

    public bool IsLooping(string name) => _loops.TryGetValue(name, out var loop) && loop.Player.Playing;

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

    // take: the recording to use if there is one, when it isn't called the same. A sound that has neither a recording nor a synthesised version is skipped.
    public void Play(string name, float louder = 0f, float pitch = 1f, string take = null)
    {
        if (!Enabled || !IsInsideTree()) return;
        if (!Sound(Motor.Body.GlobalPosition, name, louder, pitch, take)) return;
        Played?.Invoke(name, _voices[_next].GlobalPosition);
    }

    // Someone else's footstep or the like, with the same recordings. Played doesn't tell about it.
    public void PlayFor(Node3D other, string name, float louder = 0f)
    {
        if (!Enabled || !IsInsideTree() || GetViewport().GetCamera3D() is not { } ear || ear.GlobalPosition.DistanceTo(other.GlobalPosition) > 20f) return;
        Sound(other.GlobalPosition, name, louder, 1f, null);
    }

    private bool Sound(Vector3 feet, string name, float louder, float pitch, string take)
    {
        var (stream, trim, real) = Find(name, take);
        if (stream == null) return false;
        var voice = _voices[_next = (_next + 1) % _voices.Length];
        voice.GlobalPosition = feet + Vector3.Up * (name.StartsWith("breath") || name is "grunt" or "effort" or "jump_grunt" or "gasp" or "sigh" ? 1.6f : 0.2f);
        voice.Stream = stream;
        voice.VolumeDb = LastVolumeDb = VolumeDb + louder + trim;
        voice.PitchScale = real ? _rng.RandfRange(0.96f, 1.04f) : pitch * _rng.RandfRange(0.92f, 1.08f);
        voice.Play();
        return true;
    }

    // Your own first, then the recordings, then a synthesised one
    private (AudioStream Stream, float Trim, bool Real) Find(string name, string take)
    {
        foreach (var key in new[] { take, name }) if (key != null && Replace.TryGetValue(key, out var own) && own != null) return (own, 0f, false);
        foreach (var key in new[] { take, name }) if (key != null && _recorded.TryGetValue(key, out var found)) return (found.Stream, found.Trim, true);
        if (name.StartsWith("step_") && _recorded.TryGetValue("step_stone", out var stone)) return (stone.Stream, stone.Trim, true);
        return (Synthesise(name), 0f, false);
    }

    private AudioStream Synthesise(string name)
    {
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
            _ when name.StartsWith("step_") => Make(0.13f, 42f, 0.4f, 95f, 0.4f, 0.002f, 0f), // step_stone
            _ => null,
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
