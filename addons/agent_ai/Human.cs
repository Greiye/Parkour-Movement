using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

public sealed record Aimed(double[] At, bool Steady);

// Human flaws, for agents that should pass as people. A type opts in with `human: "style"`. Without a style, or switched off,
// everything is instant and exact, as suits a robot.
//
// Config: { styles, turn }
//   turn    a full circle in your aim units (360 or 6.283), so aim goes the short way around
//   styles  { name: { reaction?, hesitation?, aim?, attention? } }
//     reaction    { min, max }  seconds before a change is acted on
//     hesitation  { chance, min, max }  now and then, this many seconds more
//     aim         { base, reach, tolerance, overshoot?, scatter?, shake? }
//                   base, reach  a movement takes base + reach * sqrt(distance / tolerance) seconds
//                   tolerance    how far off still counts as on target
//                   overshoot    goes too far by up to this part of the distance
//                   scatter      misses to any side by up to this part of the distance
//                   shake        size of the constant small tremble
//     attention   { focus: { min, max }, lapse: { min, max }, left? }  seconds of paying attention, then of not doing so. `left` is
//                 what the senses still pick up (0).
//
// People aim with a fast first movement that lands near the target, then smaller corrections until it is close enough (Meyer et al.
// 1988). The numbers are yours to tune: only measurements of real players can tell which ones are convincing in your game.
public sealed class Human(JsonObject config = null, Rng rng = null, Mind mind = null)
{
    private sealed class Channel
    {
        public JsonNode Value, Latest;
        public double Delay;
        public List<(JsonNode Value, double At)> Pending = new();
    }

    private sealed class Motion
    {
        public double[] From, Goal, Drift, Seen, Speed;
        public double Start, Time, Phase, SeenAt;
    }

    private sealed class Focus
    {
        public bool Lapsed;
        public double Until;
    }

    private sealed class Record
    {
        public readonly OrderedDictionary<string, Channel> Channels = new();
        public Motion Aim;
        public Focus Focus;
    }

    private readonly JsonObject _styles = Data.Object(config, "styles");
    private readonly double _turn = Data.Number(config, "turn");
    private readonly Rng _rng = rng ?? new();
    private readonly Mind _mind = mind ?? Mind.Neutral;
    private readonly OrderedDictionary<string, Record> _agents = new();

    // What the agent has caught up with so far. Pass the true value every update, under a key of your choice ("target", "enemyPlace"),
    // and act on the result. The first value of a key is known at once. Values are plain data.
    public JsonNode React(string agent, string key, JsonNode value, double now)
    {
        var (reaction, hesitation) = (Flaw(agent, "reaction"), Flaw(agent, "hesitation"));
        var channels = Get(agent).Channels;
        value = Data.Copy(value);
        if (!channels.TryGetValue(key, out var ch) || (reaction == null && hesitation == null))
        {
            channels[key] = new() { Value = value, Latest = value };
            return Data.Copy(value);
        }
        if (Written(ch.Latest) != Written(value))
        {
            // One delay per burst of changes, so a moving target is followed at a steady lag
            if (ch.Pending.Count == 0) ch.Delay = Between(reaction) + (hesitation != null && Random() < Data.Number(hesitation, "chance") ? Between(hesitation) : 0);
            ch.Latest = value;
            ch.Pending.Add((value, now + ch.Delay));
        }
        while (ch.Pending.Count > 0 && ch.Pending[0].At <= now) { ch.Value = ch.Pending[0].Value; ch.Pending.RemoveAt(0); }
        return Data.Copy(ch.Value);
    }

    // Moves the agent's aim toward `target`. Both are lists of angles, such as [yaw, pitch]. `Steady` means on target with no movement
    // under way: pass it on to toying, or wait for it before firing. The first call starts out on target; use Face() to start elsewhere.
    public Aimed Aim(string agent, double[] target, double now)
    {
        var how = Flaw(agent, "aim");
        var rec = Get(agent);
        if (how == null)
        {
            Face(agent, target, now);
            return new([.. target], true);
        }
        if (rec.Aim?.Goal.Length != target.Length) Face(agent, target, now);
        var m = rec.Aim;
        var speed = Follow(m, target, now);
        var at = PositionOf(m, now);
        var off = Gap(at, target);
        double tolerance = Data.Number(how, "tolerance", 1);
        if (now >= m.Start + m.Time && Length(off) > tolerance)
        {
            double distance = Length(off);
            double time = Data.Number(how, "base", 0.1) + Data.Number(how, "reach", 0.02) * Math.Sqrt(distance / tolerance);
            double over = 1 + Data.Number(how, "overshoot") * Random(), scatter = Data.Number(how, "scatter");
            var goal = new double[off.Length];
            for (int i = 0; i < goal.Length; i++) goal[i] = at[i] + (off[i] + speed[i] * time) * over + distance * scatter * (2 * Random() - 1);     // where it will be on arrival
            (m.From, m.Goal, m.Start, m.Time, m.Drift) = (at, goal, now, time, speed);
            at = PositionOf(m, now);
        }
        double shake = Data.Number(how, "shake");
        at = at.Select((a, i) => Wrap(i, a + shake * Tremble(now * (1.7 + i * 0.4) + m.Phase))).ToArray();
        return new(at, now >= m.Start + m.Time && Length(Gap(at, target)) <= tolerance);
    }

    // Point the agent somewhere at once, such as when it appears
    public void Face(string agent, double[] at, double now)
    {
        var rec = Get(agent);
        double phase = rec.Aim?.Phase ?? Random() * 100;
        rec.Aim = new() { From = [.. at], Goal = [.. at], Start = now, Drift = new double[at.Length], Phase = phase, Seen = [.. at], SeenAt = now, Speed = new double[at.Length] };
    }

    // 1 while it pays attention, less while its mind wanders. The group dulls its senses by this.
    public double Attention(string agent) => Flaw(agent, "attention") is { } how && _agents.GetValueOrDefault(agent)?.Focus is { Lapsed: true } ? Data.Number(how, "left") : 1;

    public void Tick(double now, IEnumerable<string> agents)
    {
        foreach (var agent in agents)
        {
            if (Flaw(agent, "attention") is not { } how) continue;
            var focus = Get(agent).Focus ??= new() { Until = now + Between(Data.Object(how, "focus")) };
            while (now >= focus.Until)
            {
                focus.Lapsed = !focus.Lapsed;
                focus.Until += Math.Max(0.05, Between(Data.Object(how, focus.Lapsed ? "lapse" : "focus")));
            }
        }
    }

    public void RemoveAgent(string agent) => _agents.Remove(agent);

    public JsonObject ToJson() => new()
    {
        ["agents"] = Data.Map(_agents, r => new JsonObject
        {
            ["channels"] = Data.Map(r.Channels, c => new JsonObject
            {
                ["value"] = Data.Copy(c.Value), ["latest"] = Data.Copy(c.Latest), ["delay"] = Data.Num(c.Delay),
                ["pending"] = new JsonArray(c.Pending.Select(p => new JsonObject { ["value"] = Data.Copy(p.Value), ["at"] = Data.Num(p.At) }).ToArray<JsonNode>()),
            }),
            ["aim"] = r.Aim is not { } m ? null : new JsonObject
            {
                ["from"] = Data.Array(m.From), ["goal"] = Data.Array(m.Goal), ["start"] = Data.Num(m.Start), ["time"] = Data.Num(m.Time), ["drift"] = Data.Array(m.Drift),
                ["phase"] = Data.Num(m.Phase), ["seen"] = Data.Array(m.Seen), ["seenAt"] = Data.Num(m.SeenAt), ["speed"] = Data.Array(m.Speed),
            },
            ["focus"] = r.Focus is not { } f ? null : new JsonObject { ["lapsed"] = f.Lapsed, ["until"] = Data.Num(f.Until) },
        }),
    };

    public void Restore(JsonNode d)
    {
        _agents.Clear();
        var agents = Data.Object(d, "agents");
        foreach (var (id, _) in agents)
        {
            var saved = Data.Object(agents, id);
            var rec = Get(id);
            var channels = Data.Object(saved, "channels");
            foreach (var (key, _) in channels)
            {
                var ch = Data.Object(channels, key);
                if (!ch.ContainsKey("value") || !ch.ContainsKey("latest")) continue;
                var pending = Data.List(ch, "pending").Where(p => Data.Has(p, "value") && Data.NumberOrNull(p, "at") != null);
                rec.Channels[key] = new() { Value = Data.Copy(ch["value"]), Latest = Data.Copy(ch["latest"]), Delay = Data.Number(ch, "delay"), Pending = pending.Select(p => (Data.Copy(p["value"]), Data.Number(p, "at"))).ToList() };
            }
            var m = Data.Object(saved, "aim");
            double[] Angles(string key) => Data.List(m, key).Select(v => Data.Finite(v) ?? double.NaN).ToArray();
            double[][] all = [Angles("from"), Angles("goal"), Angles("drift"), Angles("seen"), Angles("speed")];
            if (all[1].Length > 0 && all.All(a => a.Length == all[1].Length && a.All(double.IsFinite)))
                rec.Aim = new() { From = all[0], Goal = all[1], Drift = all[2], Seen = all[3], Speed = all[4], Start = Data.Number(m, "start"), Time = Data.Number(m, "time"), Phase = Data.Number(m, "phase"), SeenAt = Data.Number(m, "seenAt") };
            var focus = Data.Object(saved, "focus");
            if (Data.NumberOrNull(focus, "until") is { } until) rec.Focus = new() { Lapsed = Data.True(focus, "lapsed"), Until = until };
        }
    }

    private Record Get(string agent)
    {
        if (!_agents.TryGetValue(agent, out var rec)) _agents[agent] = rec = new();
        return rec;
    }

    private JsonObject Flaw(string agent, string name) => Data.Object(_styles, Data.Text(_mind.Type(agent), "human"))[name] is JsonObject flaw && _mind.On("human." + name, agent) ? flaw : null;
    private static string Written(JsonNode v) => v?.ToJsonString() ?? "null";

    // Where the hand is: a smooth start and stop, then drifting along with what it follows
    private static double[] PositionOf(Motion m, double now)
    {
        double t = m.Time > 0 ? Data.Clamp((now - m.Start) / m.Time, 0, 1) : 1;
        double eased = t * t * t * (10 + t * (6 * t - 15)), since = Math.Max(0, now - m.Start - m.Time);
        return m.Goal.Select((g, i) => m.From[i] + (g - m.From[i]) * eased + m.Drift[i] * since).ToArray();
    }

    // How fast the target moves. A speed must show twice in a row to count, so a jump to another target isn't mistaken for one.
    private double[] Follow(Motion m, double[] target, double now)
    {
        double dt = now - m.SeenAt;
        if (dt <= 0) return m.Drift;
        var speed = Gap(m.Seen, target).Select(d => d / dt).ToArray();
        var steady = speed.Select((v, i) => v * m.Speed[i] <= 0 ? 0 : Math.Abs(v) < Math.Abs(m.Speed[i]) ? v : m.Speed[i]).ToArray();
        (m.Seen, m.SeenAt, m.Speed) = ([.. target], now, speed);
        return steady;
    }

    private double[] Gap(double[] from, double[] to) => to.Select((v, i) =>
    {
        double d = v - from[i];
        return i == 0 && _turn > 0 ? d - _turn * Data.Round(d / _turn) : d;
    }).ToArray();

    // Keeps the first angle within one circle
    private double Wrap(int i, double angle) => i == 0 && _turn > 0 ? angle - _turn * Math.Floor(angle / _turn) : angle;

    private double Random() => _rng.Int(1000000) / 1e6;

    private double Between(JsonObject range)
    {
        double min = Data.Number(range, "min");
        return min + (Data.Number(range, "max", min) - min) * Random();
    }

    private static double Length(double[] v) => Math.Sqrt(v.Sum(d => d * d));

    // An uneven wave from -1 to 1. Built from plain arithmetic: a sine can differ between devices.
    private static double Tremble(double t)
    {
        static double Wave(double x)
        {
            double p = 2 * (x - Math.Floor(x)) - 1;
            return 4 * p * (1 - Math.Abs(p));
        }
        return (Wave(t) + Wave(t * 2.3 + 0.4)) / 2;
    }
}
