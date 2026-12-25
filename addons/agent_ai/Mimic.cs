using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// Copies how people really move. The game records people playing; an agent then looks for a moment when someone was in a similar
// situation, and does what they did next.
//
// Config: { scale, play, variety }
//   scale    { situation: number }  how big a difference in each value counts as one step apart, so meters and degrees can be compared (1)
//   play     seconds to follow a recording before looking again (1.5)
//   variety  pick at random among this many of the best matches (3)
//
// A recording: { step: seconds per frame, frames: [{ at: { situation }, input: { ... } }] }
//   at     numbers that describe the situation: distance to the opponent, their angle, health
//   input  what the person did, relative to themselves or the opponent, never to the map: { forward, side, turn, jump }. Returned as it is.
//
// Recordings aren't part of a save, so Load() the same ones, in the same order, on every device.
public sealed class Mimic
{
    private sealed record Clip(double Step, List<(Dictionary<string, double> At, JsonObject Input)> Frames);
    private sealed record Match(int Clip, int Frame, double Apart);

    private sealed class Run
    {
        public int Clip, Frame;
        public double Start;
        public bool Over;
    }

    private readonly JsonObject _scale;
    private readonly double _play;
    private readonly int _variety;
    private readonly Rng _rng;
    private readonly Mind _mind;
    private List<Clip> _clips = new();
    private readonly OrderedDictionary<string, Run> _agents = new();

    public Mimic(JsonObject config = null, Rng rng = null, Mind mind = null) =>
        (_scale, _play, _variety, _rng, _mind) = (Data.Object(config, "scale"), Data.Number(config, "play", 1.5), (int)Math.Max(1, Data.Number(config, "variety", 3)), rng ?? new(), mind ?? Mind.Neutral);

    public void Load(JsonArray recordings)
    {
        var clips = new List<Clip>();
        foreach (var clip in recordings)
        {
            var frames = new List<(Dictionary<string, double>, JsonObject)>();
            if (!(Data.Number(clip, "step") > 0) || !Data.List(clip, "frames").Any()) throw new ArgumentException($"recording {clips.Count} needs a 'step' above 0 and some 'frames'");
            foreach (var f in Data.List(clip, "frames"))
            {
                if (f is not JsonObject frame || frame["at"] is not JsonObject at || frame["input"] is not JsonObject input || at.Any(p => Data.Finite(p.Value) == null))
                    throw new ArgumentException($"recording {clips.Count}, frame {frames.Count} needs 'at' with only numbers, and 'input'");
                frames.Add((at.ToDictionary(p => p.Key, p => Data.Number(at, p.Key)), (JsonObject)Data.Copy(input)));
            }
            clips.Add(new(Data.Number(clip, "step"), frames));
        }
        _clips = clips;
        _agents.Clear();
    }

    // The input to use now, or null: no recordings, or switched off, so move your own way. Check it against walls and ledges first. If
    // it can't be done, call Drop() and ask again.
    public JsonObject Next(string agent, IReadOnlyDictionary<string, double> situation, double now)
    {
        if (_clips.Count == 0 || !_mind.On("mimic", agent)) return null;
        var run = _agents.GetValueOrDefault(agent);
        var input = run == null ? null : InputOf(run, now);
        if (input == null)
        {
            var (clip, frame, _) = Find(situation, run);
            _agents[agent] = run = new() { Clip = clip, Frame = frame, Start = now };
            input = InputOf(run, now);
        }
        return (JsonObject)Data.Copy(input);
    }

    // This can't be done here. Look for something else at the next call.
    public void Drop(string agent) { if (_agents.GetValueOrDefault(agent) is { } run) run.Over = true; }

    public void RemoveAgent(string agent) => _agents.Remove(agent);

    public JsonObject ToJson() => new() { ["agents"] = Data.Map(_agents, r => new JsonObject { ["clip"] = (double)r.Clip, ["frame"] = (double)r.Frame, ["start"] = Data.Num(r.Start), ["over"] = r.Over }) };

    public void Restore(JsonNode d)
    {
        _agents.Clear();
        var agents = Data.Object(d, "agents");
        foreach (var (agent, _) in agents)
        {
            var saved = Data.Object(agents, agent);
            double clip = Data.Number(saved, "clip", -1), frame = Data.Number(saved, "frame", -1);
            if (clip is >= 0 and < int.MaxValue && frame is >= 0 and < int.MaxValue && clip == Math.Floor(clip) && frame == Math.Floor(frame))
                _agents[agent] = new() { Clip = (int)clip, Frame = (int)frame, Start = Data.Number(saved, "start"), Over = Data.True(saved, "over") };
        }
    }

    private JsonObject InputOf(Run run, double now)
    {
        double passed = now - run.Start;
        if (run.Clip >= _clips.Count || run.Over || passed < 0 || passed >= _play) return null;
        var clip = _clips[run.Clip];
        double at = run.Frame + Math.Floor(passed / clip.Step + 1e-9);
        return at < clip.Frames.Count ? clip.Frames[(int)at].Input : null;
    }

    // The best moment of each stretch of recording, so that choices really differ
    private Match Find(IReadOnlyDictionary<string, double> situation, Run last)
    {
        var names = situation.Keys.Order(StringComparer.Ordinal).ToList();
        var found = new List<Match>();
        for (int c = 0; c < _clips.Count; c++)
        {
            var (step, frames) = _clips[c];
            int stretch = (int)Math.Max(1, Math.Ceiling(_play / step - 1e-9)), starts = Math.Max(1, frames.Count - stretch + 1);     // later ones would run out early
            for (int from = 0; from < starts; from += stretch)
            {
                Match best = null;
                for (int frame = from; frame < Math.Min(starts, from + stretch); frame++)
                    if (Apart(names, situation, frames[frame].At) is var apart && (best == null || apart < best.Apart)) best = new(c, frame, apart);
                found.Add(best);
            }
        }
        found = found.OrderBy(m => m.Apart).ThenBy(m => m.Clip).ThenBy(m => m.Frame).ToList();
        bool Again(Match m) => last != null && m.Clip == last.Clip && Math.Abs(m.Frame - last.Frame) * _clips[m.Clip].Step < _play;
        var top = found.Take(_variety).ToList();
        var fresh = top.Where(m => !Again(m)).ToList();
        var pool = fresh.Count > 0 ? fresh : found.Count > top.Count ? [found[top.Count]] : top;
        return pool[_rng.Int(pool.Count)];
    }

    private double Apart(List<string> names, IReadOnlyDictionary<string, double> situation, Dictionary<string, double> at)
    {
        double sum = 0;
        foreach (var name in names)
        {
            if (!at.TryGetValue(name, out double there) || !double.IsFinite(situation[name])) continue;
            double d = (situation[name] - there) / Data.Number(_scale, name, 1);
            sum += d * d;
        }
        return sum;
    }
}
