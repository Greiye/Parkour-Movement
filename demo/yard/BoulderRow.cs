using System;
using Godot;
using ParkourClasses;

// Pure boulder math, split out so headless tests can check the matrix without a scene.
// LiftLimit = Strength * 0.25, so weight W goes overhead at Strength ceil(W / 0.25):
// 0.5/1/2/3/4/5 -> Strength 2/4/8/12/16/20. Deterministic, no RNG anywhere in the yard.
public static class BoulderRules
{
    public const float Gravity = 18f;
    public const float ThrowAngle = 0.698f;   // 40 degrees in radians
    public const float ThrowHeight = 2.0f;    // release height above the landing center, for the sign math

    public static int RequiredStrength(float weight) => Mathf.CeilToInt(weight / 0.25f);

    public static bool CanLift(CharacterStats stats, float weight) => weight <= stats.LiftLimit;

    // Stamina share per second while carrying. At your limit and normal Endurance: 0.03/s, about
    // half a minute overhead. Heavier-for-you and low Endurance both shorten it.
    public static float CarryDrainPerSecond(CharacterStats stats, float weight)
        => 0.03f * (weight / Mathf.Max(stats.LiftLimit, 0.01f)) * stats.StaminaCost;

    // Launch speed: ThrowPower against the cube-ish drag of weight. Capped so the light stone at
    // Strength 20 stays inside the marked lane.
    public static float ThrowSpeed(CharacterStats stats, float weight)
        => Mathf.Min(15f, 7f * stats.ThrowPower * Mathf.Pow(stats.LiftLimit / Mathf.Max(weight, 0.01f), 0.25f));

    // Analytic range of the scripted arc, so the predicted number and the landing agree.
    public static float ThrowDistance(CharacterStats stats, float weight)
    {
        float v = ThrowSpeed(stats, weight);
        float vy = v * Mathf.Sin(ThrowAngle), vx = v * Mathf.Cos(ThrowAngle);
        return vx / Gravity * (vy + Mathf.Sqrt(vy * vy + 2f * Gravity * ThrowHeight));
    }
}

// Boulder Row, the Strength station. Six scripted stones, four verbs (locked decision 2):
// lift, carry, throw, push. A failed lift is never a silent refusal: the stone shakes, rises as
// far as your Strength takes it, and drops. Weight 4 is sized for a future two-person lift
// (locked decision 8, deferred) and says so on its sign.
public partial class BoulderRow : Node3D
{
    public static readonly float[] Weights = [0.5f, 1f, 2f, 3f, 4f, 5f];

    private enum State { Idle, Straining, Carried, Thrown, Pushed }

    private sealed class Boulder
    {
        public float Weight, Radius;
        public Node3D Node;
        public Label3D Sign;
        public Vector3 Home;
        public State State = State.Idle;
        public float Timer;          // strain / push clock
        public Vector3 Velocity;     // thrown arc, local space
        public Vector3 PushFrom, PushTo, StrainBase;
    }

    private readonly Boulder[] _boulders = new Boulder[Weights.Length];
    private DemoPlayer _player;
    private Boulder _carried;

    public bool Carrying => _carried != null;
    public Vector3 BoulderGlobal(int i) => _boulders[i].Node.GlobalPosition;

    private CharacterStats Stats => _player?.Classes?.Self?.Stats;
    private static float RadiusFor(float weight) => 0.28f + 0.13f * Mathf.Sqrt(weight);

    public void Build(DemoPlayer player)
    {
        _player = player;
        YardSign.Sign(this, new Vector3(0f, 3.4f, 0f),
            "Boulder Row — Strength\nAttack lifts, attack again throws, aim+attack puts down or pushes", 40, YardSign.Paint);

        for (int i = 0; i < Weights.Length; i++)
        {
            float weight = Weights[i], radius = RadiusFor(weight);
            var home = new Vector3((i - (Weights.Length - 1) * 0.5f) * 3f, radius, 0f);
            var node = new Node3D { Position = home };
            AddChild(node);
            var shade = new Color(0.40f + 0.03f * i, 0.40f + 0.025f * i, 0.43f + 0.02f * i);
            var mesh = YardSign.Sphere(node, Vector3.Zero, radius, shade);
            mesh.Scale = new Vector3(radius * 2f, radius * 1.8f, radius * 2f);   // settled, slightly squashed
            mesh.Rotation = new Vector3(0f, i * 1.1f, 0.15f * (i % 3 - 1));       // each stone sits differently
            // A painted band so rolling and the throw arc read at a glance.
            YardSign.Cylinder(node, Vector3.Zero, radius * 1.01f, radius * 0.35f, YardSign.Paint,
                rotation: new Vector3(0f, 0f, Mathf.Pi / 2f));
            var sign = YardSign.Sign(node, new Vector3(0f, radius + 0.85f, 0f), "", 40);
            _boulders[i] = new Boulder { Weight = weight, Radius = radius, Node = node, Sign = sign, Home = home };
            YardSign.StandMark(this, new Vector3(home.X, 0f, -1.7f));
        }

        // Throw lane: painted distance lines south of the row, labeled at the east end.
        for (int meters = 2; meters <= 14; meters += 2)
        {
            YardSign.Box(this, new Vector3(0f, 0.015f, meters), new Vector3(16.5f, 0.03f, 0.12f),
                meters % 4 == 0 ? YardSign.Paint : YardSign.Stone);
            YardSign.Sign(this, new Vector3(8.9f, 0.45f, meters), $"{meters} m", 36, YardSign.Paint);
        }
        Refresh(Stats);
    }

    // Repaints every sign against the current Strength: weight, requirement, pass/fail mark
    // (icon and color, never color alone).
    public void Refresh(CharacterStats stats)
    {
        foreach (var b in _boulders)
        {
            if (b.Sign == null) continue;
            int needs = BoulderRules.RequiredStrength(b.Weight);
            string coop = b.Weight == 4f ? "\n(two-person stone, someday)" : "";
            if (stats == null)
            {
                b.Sign.Text = $"Weight {b.Weight:0.#} · needs Strength {needs}{coop}";
                b.Sign.Modulate = Colors.White;
            }
            else
            {
                bool can = BoulderRules.CanLift(stats, b.Weight);
                b.Sign.Text = $"Weight {b.Weight:0.#} · needs Strength {needs} {(can ? "✓" : "✗")}{coop}";
                b.Sign.Modulate = can ? YardSign.Pass : YardSign.Fail;
            }
        }
    }

    // Index of the nearest idle-or-straining boulder within reach of a global position, or -1.
    public int Nearest(Vector3 globalPos, float reach)
    {
        int best = -1;
        float bestDist = reach;
        for (int i = 0; i < _boulders.Length; i++)
        {
            if (_boulders[i].State is State.Carried or State.Thrown) continue;
            float d = globalPos.DistanceTo(BoulderGlobal(i));
            if (d < bestDist) { bestDist = d; best = i; }
        }
        return best;
    }

    // Primary verb on a boulder: lift it, or strain and drop it if it is over your limit.
    public void TryLift(int i)
    {
        var b = _boulders[i];
        var stats = Stats;
        if (stats == null || b.State != State.Idle || _carried != null) return;
        if (BoulderRules.CanLift(stats, b.Weight))
        {
            b.State = State.Carried;
            _carried = b;
            _player.Motor.Tire(0.02f);
            _player.Flash($"Lifted weight {b.Weight:0.#}");
        }
        else
        {
            b.State = State.Straining;
            b.Timer = 0f;
            b.StrainBase = b.Node.Position;
            _player.Motor.Tire(0.04f);
            _player.Flash($"Too heavy: needs Strength {BoulderRules.RequiredStrength(b.Weight)}, you are {stats.Strength}");
        }
    }

    // Primary verb while carrying: throw along the player's facing, on the scripted arc.
    public void Throw()
    {
        var b = _carried;
        var stats = Stats;
        if (b == null || stats == null) return;
        _carried = null;
        Vector3 facing = -_player.GlobalTransform.Basis.Z;
        facing.Y = 0f;
        facing = facing.LengthSquared() > 0.01f ? facing.Normalized() : Vector3.Back;
        float speed = BoulderRules.ThrowSpeed(stats, b.Weight);
        Vector3 dir = (facing * Mathf.Cos(BoulderRules.ThrowAngle) + Vector3.Up * Mathf.Sin(BoulderRules.ThrowAngle)).Normalized();
        b.Velocity = dir * speed;
        b.State = State.Thrown;
        _player.Motor.Tire(0.03f);
        _player.Flash($"Threw weight {b.Weight:0.#}: about {BoulderRules.ThrowDistance(stats, b.Weight):0.0} m");
    }

    // Secondary verb while carrying: set it down in front of the player.
    public void PutDown()
    {
        var b = _carried;
        if (b == null) return;
        _carried = null;
        Vector3 facing = -_player.GlobalTransform.Basis.Z;
        facing.Y = 0f;
        facing = facing.LengthSquared() > 0.01f ? facing.Normalized() : Vector3.Back;
        Vector3 spot = _player.GlobalPosition + facing * 1.1f;
        b.Node.Position = new Vector3(ToLocal(spot).X, b.Radius, ToLocal(spot).Z);
        b.State = State.Idle;
        _player.Flash($"Put down weight {b.Weight:0.#}");
    }

    // Secondary verb on a grounded boulder: shove it 2 m away from the player. Works over-limit;
    // pushing is the dungeon door verb, and the row teaches it.
    public void Push(int i)
    {
        var b = _boulders[i];
        if (b.State != State.Idle || _carried != null) return;
        Vector3 away = b.Node.GlobalPosition - _player.GlobalPosition;
        away.Y = 0f;
        away = away.LengthSquared() > 0.01f ? away.Normalized() : Vector3.Back;
        b.PushFrom = b.Node.Position;
        b.PushTo = b.Node.Position + away * 2f;
        b.Timer = 0f;
        b.State = State.Pushed;
        _player.Motor.Tire(0.03f);
        _player.Flash($"Pushed weight {b.Weight:0.#}");
    }

    // Everything back home, nothing carried. Called when the player leaves the yard.
    public void Reset()
    {
        _carried = null;
        foreach (var b in _boulders)
        {
            b.State = State.Idle;
            b.Node.Position = b.Home;
            b.Node.Rotation = Vector3.Zero;
        }
    }

    // Advanced only while the player is in the yard (TestYard gates this); idle cost is zero.
    public void Tick(float dt)
    {
        var stats = Stats;
        foreach (var b in _boulders)
        {
            switch (b.State)
            {
                case State.Straining:
                {
                    // Rise as far as your Strength takes it, shake, drop. Fail is information.
                    b.Timer += dt;
                    float share = stats == null ? 0.1f : Mathf.Clamp(stats.LiftLimit / b.Weight, 0.05f, 0.9f);
                    float lift = b.Timer < 0.7f
                        ? 0.45f * share * Mathf.Sin(b.Timer / 0.7f * Mathf.Pi * 0.5f)
                        : 0.45f * share * Mathf.Max(0f, 1f - (b.Timer - 0.7f) / 0.3f);
                    float shake = Mathf.Sin(b.Timer * 42f) * 0.03f * (b.Timer < 0.7f ? 1f : 0.3f);
                    b.Node.Position = new Vector3(b.StrainBase.X + shake, b.Radius + lift, b.StrainBase.Z);
                    if (b.Timer >= 1f)
                    {
                        b.Node.Position = new Vector3(b.Node.Position.X, b.Radius, b.Node.Position.Z);
                        b.State = State.Idle;
                    }
                    break;
                }
                case State.Carried:
                {
                    Vector3 overhead = _player.GlobalPosition + Vector3.Up * (2.15f + b.Radius * 0.4f);
                    b.Node.Position = b.Node.Position.Lerp(ToLocal(overhead), Mathf.Min(1f, dt * 10f));
                    if (stats != null)
                    {
                        _player.Motor.Tire(BoulderRules.CarryDrainPerSecond(stats, b.Weight) * dt);
                        if (_player.Motor.Stamina <= 0.01f)
                        {
                            _player.Flash("Out of breath: dropped it");
                            PutDown();
                        }
                    }
                    break;
                }
                case State.Thrown:
                {
                    b.Velocity += Vector3.Down * BoulderRules.Gravity * dt;
                    b.Node.Position += b.Velocity * dt;
                    b.Node.RotateX(dt * 3f);
                    if (b.Node.Position.Y <= b.Radius)
                    {
                        b.Node.Position = b.Node.Position with { Y = b.Radius };
                        b.State = State.Idle;
                        float thrown = new Vector2(b.Node.Position.X - b.Home.X, b.Node.Position.Z - b.Home.Z).Length();
                        _player.Flash($"Landed {thrown:0.0} m from its mark");
                    }
                    break;
                }
                case State.Pushed:
                {
                    b.Timer += dt;
                    float t = Mathf.Clamp(b.Timer / 1.2f, 0f, 1f);
                    float eased = 1f - (1f - t) * (1f - t);   // shove, then friction wins
                    b.Node.Position = b.PushFrom.Lerp(b.PushTo, eased);
                    b.Node.RotateX(dt * 2.2f * (1f - t));
                    if (t >= 1f) b.State = State.Idle;
                    break;
                }
            }
        }
    }
}
