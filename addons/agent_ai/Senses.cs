using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// What deserves an agent's attention most
public sealed record Target(string Subject, string State, double Level, JsonNode Place);

// Senses: turns what an agent could perceive into how sure it is, from 0 to 1, for each subject. Doubt makes it investigate, certainty
// makes it hunt, and losing the target takes it back down through investigating the last known place.
//
// Config: { kinds, suspect, lose, hold, decay, stale }
//   kinds    { name: { gain, max?, min? } }. Sense names are yours: "sight", "radar", "radio".
//              gain  certainty per second at full strength (1)
//              max   how sure this sense alone can make an agent (1). Under 1 it never hunts on it.
//              min   anything fainter than this goes unnoticed (0.1)
//   suspect  certainty at which it investigates (0.3)
//   lose     a hunt ends when certainty drops below this (0.5)
//   hold     seconds of nothing before certainty fades (3), longer for clever agents
//   decay    how much it fades per second (0.2)
//   stale    seconds before an old report stops counting (1)
//
// An agent type can have its own `senses: { name: { ... } }`: only those, with `kinds` as defaults.
//
// The game measures: how strong is this signal here, from 0 to 1, given distance, walls, light and noise. A place is any plain data: a
// room name, a grid cell, { x, y, z }.
public sealed class Senses
{
    public const string Idle = "idle", Investigate = "investigate", Hunt = "hunt";
    private const double Edge = 1e-9;       // so that ten steps of 0.1 count as 1

    private sealed record Heard(Dictionary<string, double> Signals, JsonNode Place, double At);

    private sealed class Record
    {
        public double Level, Quiet;
        public string State = Idle;
        public JsonNode Place;
        public Heard Report;
    }

    private readonly JsonObject _kinds;
    private readonly double _suspect, _lose, _hold, _decay, _stale;
    private readonly Mind _mind;
    private readonly OrderedDictionary<string, OrderedDictionary<string, Record>> _agents = new();

    public Senses(JsonObject config = null, Mind mind = null) =>
        (_kinds, _suspect, _lose, _hold, _decay, _stale, _mind) = (Data.Object(config, "kinds"), Data.Number(config, "suspect", 0.3), Data.Number(config, "lose", 0.5),
            Data.Number(config, "hold", 3), Data.Number(config, "decay", 0.2), Data.Number(config, "stale", 1), mind ?? Mind.Neutral);

    internal static int Rank(string state) => state == Hunt ? 2 : state == Investigate ? 1 : 0;

    // How much of this step comes after `hold` seconds of quiet. Exact at any update rate.
    internal static double QuietPart(double quietBefore, double dt, double hold) => Data.Clamp(quietBefore + dt - hold, 0, dt);

    // What reaches this agent from a subject, each sense from 0 to 1. It keeps counting until the next report, so slow updaters need
    // nothing special. Report nothing when there is nothing.
    public void Report(string agent, string subject, IReadOnlyDictionary<string, double> signals, JsonNode place, double now)
    {
        var strengths = signals.Where(p => double.IsFinite(p.Value) && p.Value > 0).ToDictionary();
        if (strengths.Count == 0 && Find(agent, subject) == null) return;
        Get(agent, subject).Report = new(strengths, Data.Copy(place), now);
    }

    // Something momentary: a gunshot, a decoy's ping, a call from another agent. Worth one second of that signal. For a decoy, use an id
    // of its own as the subject.
    public void Notice(string agent, string subject, string sense, double strength, JsonNode place = null)
    {
        var (gain, max) = Perceive(agent, new() { [sense] = strength });
        if (gain <= 0) return;
        var rec = Get(agent, subject);
        (rec.Level, rec.Quiet, rec.Place) = (Math.Max(rec.Level, Math.Min(max, rec.Level + gain)), 0, Data.Copy(place));
    }

    // The agent checked and there was nothing to it
    public void Dismiss(string agent, string subject)
    {
        if (Find(agent, subject) is { } rec) (rec.Level, rec.Report) = (0, null);
    }

    // Advance by dt. Returns the changes.
    public List<SenseEvent> Tick(double dt, double now)
    {
        var changes = new List<SenseEvent>();
        foreach (var (agent, minds) in _agents)
        {
            bool on = _mind.On("senses", agent);
            double hold = _hold * _mind.Level(agent, "intelligence");
            for (int i = 0; i < minds.Count; i++)
            {
                var (subject, rec) = minds.GetAt(i);
                if (on) Advance(agent, rec, dt, now, hold);
                else (rec.Level, rec.Report) = (0, null);
                string was = rec.State;
                rec.State = StateFor(rec);
                if (rec.State != was) changes.Add(new(agent, subject, rec.State, was, Data.Copy(rec.Place)));
                if (rec.Level <= 0 && rec.Report == null) minds.RemoveAt(i--);
            }
        }
        return changes;
    }

    // As of the last tick
    public string State(string agent, string subject) => _mind.On("senses", agent) && Find(agent, subject) is { } rec ? rec.State : Idle;
    public double Level(string agent, string subject) => _mind.On("senses", agent) && Find(agent, subject) is { } rec ? rec.Level : 0;

    // Where it last perceived the subject, or null
    public JsonNode Place(string agent, string subject) => Data.Copy(Find(agent, subject)?.Place);

    public Target Target(string agent)
    {
        if (!_mind.On("senses", agent) || !_agents.TryGetValue(agent, out var minds)) return null;
        var (subject, rec) = minds.Where(p => p.Value.State != Idle).OrderByDescending(p => Rank(p.Value.State)).ThenByDescending(p => p.Value.Level).ThenBy(p => p.Key, StringComparer.Ordinal).FirstOrDefault();
        return rec == null ? null : new(subject, rec.State, rec.Level, Data.Copy(rec.Place));
    }

    public bool AnyHunting()
    {
        foreach (var (agent, minds) in _agents) if (_mind.On("senses", agent)) foreach (var rec in minds.Values) if (rec.State == Hunt) return true;
        return false;
    }

    public void RemoveAgent(string agent) => _agents.Remove(agent);

    // The subject is gone: dead, escaped, or a decoy that was picked up
    public void ForgetSubject(string subject) { foreach (var minds in _agents.Values) minds.Remove(subject); }

    public JsonObject ToJson() => new()
    {
        ["agents"] = Data.Map(_agents, minds => Data.Map(minds, r => new JsonObject
        {
            ["level"] = Data.Num(r.Level), ["state"] = r.State, ["quiet"] = Data.Num(r.Quiet), ["place"] = Data.Copy(r.Place),
            ["report"] = r.Report == null ? null : new JsonObject { ["signals"] = Data.Map(r.Report.Signals, v => Data.Num(v)), ["place"] = Data.Copy(r.Report.Place), ["at"] = Data.Num(r.Report.At) },
        })),
    };

    public void Restore(JsonNode d)
    {
        _agents.Clear();
        var agents = Data.Object(d, "agents");
        foreach (var (agent, _) in agents)
        {
            var minds = Data.Object(agents, agent);
            _agents[agent] = new();     // even without subjects: its place in the order counts
            foreach (var (subject, _) in minds)
            {
                var saved = Data.Object(minds, subject);
                var rec = Get(agent, subject);
                (rec.Level, rec.Quiet, rec.Place) = (Data.Clamp(Data.Number(saved, "level"), 0, 1), Data.Number(saved, "quiet"), Data.Copy(saved["place"]));
                rec.State = Data.Text(saved, "state") is Investigate or Hunt ? Data.Text(saved, "state") : Idle;
                if (saved["report"] is not JsonObject report) continue;
                var signals = Data.Object(report, "signals");
                Report(agent, subject, signals.ToDictionary(p => p.Key, p => Data.Number(signals, p.Key)), report["place"], Data.Number(report, "at"));
            }
        }
    }

    private Record Find(string agent, string subject) => _agents.TryGetValue(agent, out var minds) && minds.TryGetValue(subject, out var rec) ? rec : null;

    private Record Get(string agent, string subject)
    {
        if (!_agents.TryGetValue(agent, out var minds)) _agents[agent] = minds = new();
        if (!minds.TryGetValue(subject, out var rec)) minds[subject] = rec = new();
        return rec;
    }

    // What these signals do to this agent: certainty gained per second, and its ceiling
    private (double Gain, double Max) Perceive(string agent, Dictionary<string, double> signals)
    {
        var own = _mind.Type(agent)["senses"] as JsonObject;
        var (gain, most) = (0.0, 0.0);
        foreach (var sense in signals.Count > 1 ? signals.Keys.Order(StringComparer.Ordinal) : (IEnumerable<string>)signals.Keys)
        {
            if (!(own ?? _kinds).ContainsKey(sense)) continue;
            double Of(string field, double fallback) => Data.Number(Data.Object(own, sense), field, Data.Number(Data.Object(_kinds, sense), field, fallback));
            double strength = signals[sense] * _mind.Level(agent, sense) * _mind.Factor(agent, sense);
            if (!(strength > 0) || strength < Of("min", 0.1)) continue;
            gain += strength * Of("gain", 1);
            most = Math.Max(most, Of("max", 1));
        }
        return (gain, most);
    }

    private void Advance(string agent, Record rec, double dt, double now, double hold)
    {
        if (rec.Report != null && now - dt - rec.Report.At >= _stale - Edge) rec.Report = null;
        var (gain, max) = rec.Report != null ? Perceive(agent, rec.Report.Signals) : (0, 0);
        if (gain > 0) rec.Place = Data.Copy(rec.Report.Place);
        if (gain > 0 && rec.Level <= max)
        {
            (rec.Level, rec.Quiet) = (Math.Min(max, rec.Level + gain * dt), 0);
            return;
        }
        double fading = QuietPart(rec.Quiet, dt, hold);
        rec.Quiet += dt;
        rec.Level = Math.Max(Math.Max(max, 0), rec.Level - _decay * fading);
        if (rec.Level < Edge) rec.Level = 0;
    }

    private string StateFor(Record r)
    {
        if (r.Level >= 1 - Edge || (r.State == Hunt && r.Level >= _lose - Edge)) return Hunt;
        // Once curious, it stays so a little longer. Otherwise it would flicker at the threshold.
        return r.Level >= (r.State == Idle ? _suspect : _suspect / 2) - Edge ? Investigate : Idle;
    }
}
