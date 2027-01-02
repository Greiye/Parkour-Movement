using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The temple guardian: the soldier's body ten metres tall and in stone, to be climbed as in Dragon's Dogma while it walks about.
//   holds     all over it, each fixed to the bone under it. The motor's limb climbing carries whoever is on them (ParkourMotor.LimbClimb)
//   cores     calf, back and nape, one lit at a time. Climb to it, hold interact. It drops to one knee when one breaks, and bows down with the last
//   shaking   while someone is on it: it warns, then shakes. Keep still and it costs half as much grip as climbing on through it
//   slam      both fists on whoever stands in front of it
// Its body is on a layer of its own that the motor's climbing and vaulting never look at. Whoever is climbing it is let through its
// colliders, as the holds already keep them outside it.
public partial class Giant : Node3D
{
    public enum Doing { Asleep, Walking, Slamming, Warning, Shaking, Kneeling, Done }

    public const float Tall = 10f;
    public const uint Layer = 1u << 9;
    public const float DrainTime = 3f, CoreReach = 1.25f;
    public const float Pace = 1.1f, TurnRate = 0.55f;               // metres and radians a second
    public const float WalkFor = 9f, WarnFor = 1f, ShakeFor = 2.4f, KneelFor = 7f, SlamFor = 2.6f, SlamEvery = 5f;
    public const float ShakeStrain = 0.55f, RestGives = 0.12f;                          // on top of what the climb costs, twice that while a limb moves
    public const float SlamReach = 3.2f, SlamHurts = 40f;

    public DemoPlayer Player { get; init; }
    public Vector3[] Path { get; init; } = [];                      // where it wanders with nobody on the ground to go after, in its parent's space
    public Rect2 Bounds { get; init; }                              // x and z it stays within
    public Doing Now { get; private set; } = Doing.Asleep;
    public int Broken { get; private set; }
    public float Drained { get; private set; }                      // 0..1 of the lit core
    public bool Climbed { get; private set; }
    public Vector3 CoreAt => _cores[Mathf.Min(Broken, _cores.Count - 1)].Node.GlobalPosition;
    public string CoreName => _cores[Mathf.Min(Broken, _cores.Count - 1)].Name;
    public IReadOnlyList<Node3D> Holds => _holds;
    public IReadOnlyList<Node3D> Cores => _cores.ConvertAll(c => c.Node);

    public event Action<int> Broke;                                 // how many are gone now
    public event Action<Vector3> Slammed;
    public event Action<Doing> Changed;

    private sealed record Core(string Name, Node3D Node, MeshInstance3D Ball, OmniLight3D Light);
    private sealed record Solid(CollisionShape3D Shape, string Part, float Radius, float Half);

    private Skeleton3D _skeleton;
    private AnimationPlayer _anim;
    private readonly Dictionary<int, AnimatableBody3D> _bones = new();
    private readonly List<Node3D> _holds = new();
    private readonly List<Spot> _spots = new();
    private MultiMesh _chips;
    private float[] _places;
    private Transform3D[] _moved;
    private readonly List<Core> _cores = new();
    private readonly List<Solid> _solids = new();
    private float _scale, _time, _walkPace = 1f, _sinceSlam;
    private int _step;
    private bool _struck, _through, _soft, _fallsHurt;

    public override void _Ready()
    {
        ProcessPhysicsPriority = -20;       // before whoever climbs it
        var model = GD.Load<PackedScene>("res://demo/models/soldier.glb").Instantiate<Node3D>();
        AddChild(model);
        _scale = Tall / 2.79f;
        model.Scale = Vector3.One * _scale;
        _skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        _anim = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
        _anim.CallbackModeProcess = AnimationMixer.AnimationCallbackModeProcess.Manual;
        PoseClips.AddGiant(_anim, _skeleton);
        _anim.GetAnimation("walk").LoopMode = Animation.LoopModeEnum.Linear;
        _walkPace = PoseClips.GaitSpeed(_anim, _skeleton, "walk") * _scale;
        _skeleton.ResetBonePoses();

        var stone = CaveKit.Shaded("giant", CaveKit.Ruin);
        stone.SetShaderParameter("scale", 0.3f);
        stone.SetShaderParameter("tint", new Color(0.86f, 0.9f, 0.86f));
        var skin = model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>().SelectMany(mesh => Petrify(mesh, stone)).ToList();
        MakeSolids();
        MakeHolds(skin);
        MakeCore("calf", "RightLeg", 0.5f, skin);
        MakeCore("back", "Spine2", 0.35f, skin);
        MakeCore("nape", "Neck", 0.75f, skin);
        Play("giant_idle", 0.35f, 0f);
        Advance(0f);
        ShowCores();
    }

    // ---------- the body ----------
    private readonly record struct Skin(Vector3 A, Vector3 B, Vector3 C, Vector3 Normal, int Bone, (int Bone, float Weight)[][] Weights);
    // A hold where the skin over it goes, so that it stays on the surface where a limb bends
    private readonly record struct Spot(Node3D Node, Transform3D Rest, (int Bone, float Weight)[] Weights, Basis Chip);

    // At rest, in the giant's own space
    private Transform3D Rest(int bone) => new(Basis.Identity, Vector3.Zero) { Origin = _skeleton.GetBoneGlobalRest(bone).Origin * _scale, Basis = _skeleton.GetBoneGlobalRest(bone).Basis.Orthonormalized() };

    // Gives a mesh its stone, and says where its surface is at rest and which bone each bit goes with
    private List<Skin> Petrify(MeshInstance3D part, Material stone)
    {
        var old = part.Mesh.SurfaceGetArrays(0);
        var v = old[(int)Mesh.ArrayType.Vertex].AsVector3Array();
        var n = old[(int)Mesh.ArrayType.Normal].AsVector3Array();
        var bones = old[(int)Mesh.ArrayType.Bones].AsInt32Array();
        var weights = old[(int)Mesh.ArrayType.Weights].AsFloat32Array();
        var index = old[(int)Mesh.ArrayType.Index].AsInt32Array();
        var binds = Enumerable.Range(0, part.Skin.GetBindCount()).Select(i =>
        {
            int bone = part.Skin.GetBindBone(i);
            if (bone < 0) bone = _skeleton.FindBone(part.Skin.GetBindName(i));
            return (Bone: bone, Place: _skeleton.GetBoneGlobalRest(bone) * part.Skin.GetBindPose(i));
        }).ToArray();
        int each = bones.Length / v.Length;
        var at = new Vector3[v.Length];
        var facing = new Vector3[v.Length];
        var with = new int[v.Length];
        var on = new (int, float)[v.Length][];
        float[] rest = new float[v.Length * 3], restN = new float[v.Length * 3];
        for (int i = 0; i < v.Length; i++)
        {
            float most = -1f;
            for (int k = 0; k < each; k++)
            {
                float w = weights[i * each + k];
                if (w <= 0f) continue;
                var bind = binds[bones[i * each + k]];
                at[i] += bind.Place * v[i] * w;
                facing[i] += bind.Place.Basis * n[i] * w;
                if (w > most) (most, with[i]) = (w, bind.Bone);
            }
            on[i] = Enumerable.Range(0, each).Where(k => weights[i * each + k] > 0f).Select(k => (binds[bones[i * each + k]].Bone, weights[i * each + k])).ToArray();
            at[i] *= _scale;
            facing[i] = facing[i].Normalized();
            for (int k = 0; k < 3; k++) (rest[i * 3 + k], restN[i * 3 + k]) = (at[i][k], facing[i][k]);
        }
        old[(int)Mesh.ArrayType.Custom0] = rest;
        old[(int)Mesh.ArrayType.Custom1] = restN;
        var mesh = new ArrayMesh();
        const int rgb = (int)Mesh.ArrayCustomFormat.RgbFloat;
        mesh.AddSurfaceFromArrays(Mesh.PrimitiveType.Triangles, old, flags: (Mesh.ArrayFormat)((rgb << (int)Mesh.ArrayFormat.FormatCustom0Shift) | (rgb << (int)Mesh.ArrayFormat.FormatCustom1Shift)));
        part.Mesh = mesh;
        part.MaterialOverride = stone;
        part.ExtraCullMargin = Tall;

        var skin = new List<Skin>();
        for (int i = 0; i + 2 < index.Length; i += 3)
        {
            var (a, b, c) = (index[i], index[i + 1], index[i + 2]);
            Vector3 out_ = (facing[a] + facing[b] + facing[c]).Normalized();
            skin.Add(new(at[a], at[b], at[c], out_, with[a] == with[c] ? with[a] : with[b], [on[a], on[b], on[c]]));
        }
        return skin;
    }

    private int Bone(string name) => Enumerable.Range(0, _skeleton.GetBoneCount()).First(i => _skeleton.GetBoneName(i).EndsWith(name));

    // A body that goes where a bone goes, for its solid part and the holds on it
    private AnimatableBody3D With(int bone)
    {
        if (_bones.TryGetValue(bone, out var body)) return body;
        AddChild(body = new AnimatableBody3D { Name = $"Bone{bone}", SyncToPhysics = false, CollisionLayer = Layer, CollisionMask = 0, Transform = Rest(bone) });
        return _bones[bone] = body;
    }

    private void MakeSolids()
    {
        foreach (var (from, to, radius) in new[] { ("Hips", "Spine1", 0.62f), ("Spine1", "Neck", 0.72f), ("Head", "HeadTop_End", 0.5f),
            ("LeftUpLeg", "LeftLeg", 0.4f), ("LeftLeg", "LeftFoot", 0.3f), ("LeftFoot", "LeftToe_End", 0.26f), ("RightUpLeg", "RightLeg", 0.4f), ("RightLeg", "RightFoot", 0.3f), ("RightFoot", "RightToe_End", 0.26f),
            ("LeftArm", "LeftForeArm", 0.28f), ("LeftForeArm", "LeftHand", 0.24f), ("RightArm", "RightForeArm", 0.28f), ("RightForeArm", "RightHand", 0.24f) })
        {
            int bone = Bone(from);
            var body = With(bone);
            Vector3 end = Rest(bone).AffineInverse() * Rest(Bone(to)).Origin;
            float half = end.Length() * 0.5f;
            Vector3 up = end.Normalized(), side = (Mathf.Abs(up.X) < 0.9f ? Vector3.Right : Vector3.Back).Cross(up).Normalized();
            var shape = new CollisionShape3D { Shape = new CapsuleShape3D { Radius = radius, Height = half * 2f + radius }, Transform = new Transform3D(new Basis(side, up, side.Cross(up)), end * 0.5f) };
            body.AddChild(shape);
            _solids.Add(new(shape, from, radius, half));
        }
    }

    // Laid over the whole surface at arm's length from one another, wherever it is steep enough to climb. Always the same ones
    private void MakeHolds(List<Skin> skin)
    {
        const float apart = 0.3f;
        var spots = new List<(Vector3 At, Skin On, float U, float W)>();
        foreach (var s in skin)
        {
            if (Mathf.Abs(s.Normal.Y) > 0.85f || s.A.Y < 0.35f || Bald(s.Bone)) continue;
            int cuts = Mathf.Max(1, Mathf.CeilToInt(Mathf.Max(s.A.DistanceTo(s.B), Mathf.Max(s.B.DistanceTo(s.C), s.C.DistanceTo(s.A))) / 0.12f));
            for (int i = 0; i <= cuts; i++) for (int j = 0; j <= cuts - i; j++)
            {
                float u = (float)i / cuts, w = (float)j / cuts;
                spots.Add((s.A + (s.B - s.A) * u + (s.C - s.A) * w, s, u, w));
            }
        }
        var taken = new Dictionary<Vector3I, List<Vector3>>();
        Vector3I Cell(Vector3 at) => (Vector3I)(at / apart).Floor();
        foreach (var (at, on, u, w) in spots.OrderBy(s => Mathf.Round(s.At.Y / 0.3f)).ThenBy(s => Mathf.Atan2(s.At.X, s.At.Z)))
        {
            var cell = Cell(at);
            bool close = false;
            for (int x = -1; x <= 1 && !close; x++) for (int y = -1; y <= 1 && !close; y++) for (int z = -1; z <= 1 && !close; z++)
                close = taken.TryGetValue(cell + new Vector3I(x, y, z), out var there) && there.Exists(p => p.DistanceTo(at) < apart);
            if (close) continue;
            if (!taken.TryGetValue(cell, out var list)) taken[cell] = list = new();
            list.Add(at);
            Vector3 out_ = on.Normal;
            float quality = out_.Z < -0.2f ? 0.95f : 0.88f;     // a little better behind, where the cores are
            var hold = new Marker3D();
            hold.SetMeta("quality", quality);
            hold.SetMeta("faces", true);
            hold.AddToGroup("climb_hold");
            AddChild(hold);
            _holds.Add(hold);
            var weights = new[] { (on.Weights[0], 1f - u - w), (on.Weights[1], u), (on.Weights[2], w) }.SelectMany(c => c.Item1.Select(b => (b.Bone, Weight: b.Weight * c.Item2))).GroupBy(b => b.Bone).Select(b => (Bone: b.Key, Weight: b.Sum(x => x.Weight))).Where(b => b.Weight > 0.03f).ToArray();
            float all = weights.Sum(b => b.Weight);
            float wide = quality > 0.9f ? 0.24f : 0.17f;
            _spots.Add(new(hold, new Transform3D(Facing(out_), at + out_ * 0.03f), Array.ConvertAll(weights, b => (b.Bone, b.Weight / all)), new Basis(Vector3.Back, (_holds.Count * 5 % 9 - 4) * 0.07f) * Basis.FromScale(new Vector3(wide, 0.09f, 0.13f))));
        }
        var paint = new StandardMaterial3D { AlbedoColor = new Color(0.5f, 0.48f, 0.38f), Roughness = 0.95f };
        _chips = new MultiMesh { TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, Mesh = new BoxMesh { Size = Vector3.One, Material = paint }, InstanceCount = _spots.Count };
        _places = new float[_spots.Count * 12];
        AddChild(new MultiMeshInstance3D { Multimesh = _chips, CustomAabb = new Aabb(new Vector3(-Tall, -1f, -Tall), new Vector3(Tall * 2f, Tall * 1.4f, Tall * 2f)) });
    }

    // Nothing on hands and feet: a slam or a step would crush whoever hung there
    private bool Bald(int bone) => _skeleton.GetBoneName(bone).ToString() is var name && (name.Contains("Hand") || name.Contains("Foot") || name.Contains("Toe"));

    private static Basis Facing(Vector3 out_)
    {
        Vector3 right = Vector3.Up.Cross(out_).Normalized();
        return new Basis(right, out_.Cross(right), out_);
    }

    // Set into the surface behind a bone, part of the way along it
    private void MakeCore(string name, string bone, float along, List<Skin> skin)
    {
        int b = Bone(bone);
        int next = Enumerable.Range(0, _skeleton.GetBoneCount()).First(i => _skeleton.GetBoneParent(i) == b);
        Vector3 middle = Rest(b).Origin.Lerp(Rest(next).Origin, along);
        float back = skin.Select(s => (Mid: (s.A + s.B + s.C) / 3f, s.Normal)).Where(s => s.Normal.Z < -0.3f && Mathf.Abs(s.Mid.X - middle.X) < 0.35f && Mathf.Abs(s.Mid.Y - middle.Y) < 0.4f).Select(s => s.Mid.Z).DefaultIfEmpty(middle.Z - 0.5f).Min();
        var node = new Node3D { Name = "Core_" + name, Transform = Rest(b).AffineInverse() * new Transform3D(Basis.Identity, middle with { Z = back }) };
        With(b).AddChild(node);
        var ball = new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.24f, Height = 0.48f } };
        node.AddChild(ball);
        node.AddChild(new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.24f, OuterRadius = 0.36f, Material = new StandardMaterial3D { AlbedoColor = new Color(0.3f, 0.31f, 0.3f), Roughness = 0.8f } }, Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f) });
        var light = new OmniLight3D { Position = new Vector3(0f, 0f, -0.5f), LightColor = new Color(0.2f, 0.95f, 0.9f), OmniRange = 5f, ShadowEnabled = false };
        node.AddChild(light);
        _cores.Add(new(name, node, ball, light));
    }

    private void ShowCores()
    {
        for (int i = 0; i < _cores.Count; i++)
        {
            bool lit = i == Broken && Now != Doing.Done;
            Color glow = lit ? new Color(0.2f, 0.95f, 0.9f) : new Color(0.75f, 0.45f, 0.15f);
            _cores[i].Ball.MaterialOverride = i < Broken ? new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.09f), Roughness = 1f }
                : new StandardMaterial3D { AlbedoColor = glow, EmissionEnabled = true, Emission = glow, EmissionEnergyMultiplier = lit ? 2.4f : 0.35f };
            _cores[i].Light.Visible = lit;
        }
    }

    // ---------- what it does ----------
    public void Wake() { if (Now == Doing.Asleep) Turn(Doing.Walking); }

    // Down already, for whoever starts after it
    public void Lie() { Broken = _cores.Count; Turn(Doing.Done); _anim.Advance(5f); Advance(5f); _time = 9f; }

    // Is the player where they can get at the lit core
    public bool AtCore => Now != Doing.Asleep && Now != Doing.Done && Climbed && (Player.GlobalPosition + Vector3.Up * 1.4f).DistanceTo(CoreAt) < CoreReach;

    public void Drain(float dt)
    {
        if (Now is Doing.Asleep or Doing.Done) return;
        Drained += dt / DrainTime;
        if (Drained >= 1f) Break();
    }

    public void Break()
    {
        if (Now == Doing.Done) return;
        CombatFx.Burst(GetParent(), CoreAt, new Color(0.3f, 1f, 0.95f), 40, 5f, 0.14f);
        Drained = 0f;
        Broken++;
        Turn(Broken >= _cores.Count ? Doing.Done : Doing.Kneeling);
        Broke?.Invoke(Broken);
    }

    private void Turn(Doing what)
    {
        (Now, _time, _struck) = (what, 0f, false);
        switch (what)
        {
            case Doing.Walking: Play("walk", Pace / _walkPace, 0.8f); break;
            case Doing.Slamming: Play("giant_slam", 1f / SlamFor, 0.35f); break;
            case Doing.Warning: Play("giant_idle", 0.8f, 0.5f); break;
            case Doing.Shaking: Play("giant_shake", 1f / ShakeFor, 0.25f); break;
            case Doing.Kneeling: Play("giant_kneel", 0.3f, 1.1f); break;
            case Doing.Done: Play("giant_bow", 1f, 3.5f); break;
        }
        ShowCores();
        Changed?.Invoke(what);
    }

    private void Play(string clip, float speed, float blend) => _anim.Play(clip, blend, speed);

    public override void _PhysicsProcess(double delta)
    {
        if (Now == Doing.Asleep || Now == Doing.Done && _time > 6f && !_soft && !Climbed && !_through && !Player.Motor.IsLimbClimbing) return;
        float dt = (float)delta;
        _time += dt;
        _sinceSlam += dt;
        Vector3 me = GlobalPosition, them = Player.GlobalPosition;
        Climbed = Player.Motor.IsOnMovingHolds;
        bool ground = !Climbed && them.Y < me.Y + 2.2f && Player.Classes.Self.IsAlive;
        switch (Now)
        {
            case Doing.Walking:
                if (Climbed && _time > WalkFor) { Turn(Doing.Warning); break; }
                Vector3 to = ground ? them : Path.Length > 0 ? GetParent<Node3D>().ToGlobal(Path[_step]) : me;
                Vector3 way = (to - me) with { Y = 0f };
                if (!ground && way.Length() < 0.8f && Path.Length > 0) _step = (_step + 1) % Path.Length;
                float off = way.LengthSquared() > 0.01f ? GlobalBasis.Z.SignedAngleTo(way.Normalized(), Vector3.Up) : 0f;
                RotateY(Mathf.Clamp(off, -TurnRate * dt, TurnRate * dt));
                if (ground && way.Length() < 4.2f && Mathf.Abs(off) < 0.5f && _sinceSlam > SlamEvery) { Turn(Doing.Slamming); break; }
                float go = ground && way.Length() < 2.6f ? 0f : Mathf.Clamp(1.3f - Mathf.Abs(off), 0.15f, 1f);
                _anim.SpeedScale = Mathf.MoveToward(_anim.SpeedScale, Mathf.Max(go, Mathf.Abs(off) > 0.1f ? 0.5f : 0.02f), dt);
                Position = Within(Position + GetParent<Node3D>().GlobalBasis.Inverse() * GlobalBasis.Z * Pace * go * dt);
                break;
            case Doing.Slamming:
                if (!_struck && _time > SlamFor * 0.58f) { _struck = true; Slam(); }
                if (_time > SlamFor) { _sinceSlam = 0f; Turn(Doing.Walking); }
                break;
            case Doing.Warning when _time > WarnFor: Turn(Climbed ? Doing.Shaking : Doing.Walking); break;
            case Doing.Shaking when _time > ShakeFor: Turn(Doing.Walking); break;
            case Doing.Kneeling when _time > KneelFor: Turn(Doing.Walking); break;
        }
        if (Now != Doing.Walking) _anim.SpeedScale = 1f;
        Player.Motor.HoldShake = Climbed && Now == Doing.Shaking ? ShakeStrain : 0f;
        Player.Motor.LimbButtons = !AtCore;
        // Nobody is hurt by winning
        if (Now == Doing.Done && !_soft && _time < 1f && Climbed) (_soft, _fallsHurt, Player.Motor.FallDamage) = (true, Player.Motor.FallDamage, false);
        else if (_soft && !Climbed && Player.IsOnFloor()) (_soft, Player.Motor.FallDamage) = (false, _fallsHurt);
        Advance(dt);
        LetThrough();
        if (Broken < _cores.Count) _cores[Broken].Light.LightEnergy = 1.6f + 0.8f * Mathf.Sin(_time * 4f);
    }

    private Vector3 Within(Vector3 at) => Bounds.Size == Vector2.Zero ? at : at with { X = Mathf.Clamp(at.X, Bounds.Position.X, Bounds.End.X), Z = Mathf.Clamp(at.Z, Bounds.Position.Y, Bounds.End.Y) };

    private void Slam()
    {
        Vector3 at = GlobalPosition + GlobalBasis.Z * 2.6f;
        CombatFx.Ring(GetParent(), at + Vector3.Up * 0.1f, SlamReach, new Color(0.8f, 0.75f, 0.6f), 0.6f);
        CombatFx.Burst(GetParent(), at, new Color(0.55f, 0.52f, 0.45f), 40, 5f, 0.2f);
        Slammed?.Invoke(at);
    }

    // Moves the figure, then everything fixed to its bones
    private void Advance(float dt)
    {
        _anim.Advance(dt);
        Transform3D here = GlobalTransform;
        _moved ??= new Transform3D[_skeleton.GetBoneCount()];
        for (int bone = 0; bone < _moved.Length; bone++)
        {
            var pose = _skeleton.GetBoneGlobalPose(bone);
            var now = new Transform3D(pose.Basis.Orthonormalized(), pose.Origin * _scale);
            _moved[bone] = now * Rest(bone).AffineInverse();
            if (_bones.TryGetValue(bone, out var body)) body.GlobalTransform = here * now;
        }
        for (int i = 0; i < _spots.Count; i++)
        {
            var spot = _spots[i];
            Vector3 at = Vector3.Zero, up = Vector3.Zero, out_ = Vector3.Zero;
            foreach (var (bone, weight) in spot.Weights)
            {
                var moved = _moved[bone];
                at += moved * spot.Rest.Origin * weight;
                up += moved.Basis * spot.Rest.Basis.Y * weight;
                out_ += moved.Basis * spot.Rest.Basis.Z * weight;
            }
            out_ = out_.Normalized();
            Vector3 right = up.Cross(out_).Normalized();
            var place = new Transform3D(new Basis(right, out_.Cross(right), out_), at);
            spot.Node.Transform = place;
            var chip = place.Basis * spot.Chip;
            for (int row = 0; row < 3; row++)
                (_places[i * 12 + row * 4], _places[i * 12 + row * 4 + 1], _places[i * 12 + row * 4 + 2], _places[i * 12 + row * 4 + 3]) = (chip.X[row], chip.Y[row], chip.Z[row], at[row]);
        }
        _chips.Buffer = _places;
    }

    // Climbers pass through its body, until they are clear of it again
    private void LetThrough()
    {
        bool through = Climbed || Player.Motor.IsLimbClimbing || _through && Touching();
        Player.Motor.KeepClear = Climbed ? PushOut : null;
        Player.Motor.HoldRest = Climbed ? RestGives : 0f;
        if (through == _through) return;
        _through = through;
        foreach (var solid in _bones.Values) if (through) Player.AddCollisionExceptionWith(solid); else Player.RemoveCollisionExceptionWith(solid);
    }

    private bool Touching() => Clearance(Player.GlobalPosition + Vector3.Up * 0.35f, Player.GlobalPosition + Vector3.Up * 1.45f) < 0.4f;

    // How far an upright line is outside the solid parts, less than nothing when inside one
    public float Clearance(Vector3 low, Vector3 high) => Nearest(low, high, out _);

    private float Nearest(Vector3 low, Vector3 high, out string part)
    {
        float least = float.MaxValue;
        part = "";
        foreach (var solid in _solids)
        {
            float far = Gap(solid, low, high, out _);
            if (far < least) (least, part) = (far, solid.Part);
        }
        return least;
    }

    private static float Gap(Solid solid, Vector3 low, Vector3 high, out Vector3 away)
    {
        var shape = solid.Shape.GlobalTransform;
        Vector3 up = shape.Basis.Y * solid.Half;
        var near = Geometry3D.GetClosestPointsBetweenSegments(shape.Origin - up, shape.Origin + up, low, high);
        away = near[1] - near[0];
        return away.Length() - solid.Radius;
    }

    public string NearestPart(Vector3 low, Vector3 high) { Nearest(low, high, out string part); return part; }

    // A knee or an arm that swings into the climber, or the other leg, pushes them off it and outward
    private Vector3 PushOut()
    {
        const float clear = 0.16f;
        Vector3 feet = Player.GlobalPosition, low = feet + Vector3.Up * 0.35f, high = feet + Vector3.Up * 1.45f, push = Vector3.Zero;
        float most = 0f;
        foreach (var solid in _solids)
        {
            float inside = clear - Gap(solid, low, high, out Vector3 away);
            if (inside <= 0f) continue;
            push += away.Normalized() * inside;
            most = Mathf.Max(most, inside);
        }
        if (most <= 0f) return Vector3.Zero;
        Vector3 out_ = (feet - GlobalPosition) with { Y = 0f };
        return (push.Normalized() + out_.Normalized() * 0.8f + Player.Motor.ClimbNormal * 0.4f).Normalized() * most;
    }

    // Where a part of it is, by the name of its bone
    public Vector3 PartAt(string bone) => _solids.Find(s => s.Part == bone).Shape.GlobalPosition;

    public override void _ExitTree()
    {
        if (!IsInstanceValid(Player)) return;
        if (_soft) Player.Motor.FallDamage = _fallsHurt;
        Player.Motor.HoldShake = Player.Motor.HoldRest = 0f;
        Player.Motor.KeepClear = null;
        Player.Motor.LimbButtons = true;
    }
}
