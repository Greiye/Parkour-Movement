using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

public sealed record Wanted(string Activity, List<string> With);

// Autonomous needs: agents have their own business (recharge, patrol, chat) and see to it when nothing more important is going on,
// whether or not anyone is watching.
//
// Config: { needs, activities }
//   needs       { name: { rate: per second, threshold } }. Levels run from 0 to 1.
//   activities  { name: { need, duration, satisfies?, partners?, only?: [agent ids] } }
//
// The game moves agents and decides what is possible right now. This class decides what an agent wants, and keeps the clock of what it
// is doing.
public sealed class Needs
{
    private sealed class Run
    {
        public string Activity;
        public List<string> Members;
        public double T;
    }

    private readonly Mind _mind;
    private readonly JsonObject _needs, _activities;
    private readonly OrderedDictionary<string, OrderedDictionary<string, double>> _levels = new();
    private readonly OrderedDictionary<string, Run> _running = new();        // one Run, shared by all its members

    public Needs(JsonObject config = null, Mind mind = null) => (_mind, _needs, _activities) = (mind ?? Mind.Neutral, Data.Object(config, "needs"), Data.Object(config, "activities"));

    internal bool Knows(string agent) => _levels.ContainsKey(agent);

    public void AddAgent(string agent, JsonObject start = null)
    {
        var levels = _levels[agent] = new();
        foreach (var (need, _) in _needs) levels[need] = Data.Clamp(Data.Number(start, need), 0, 1);
    }

    public void RemoveAgent(string agent)
    {
        Abort(agent);
        _levels.Remove(agent);
    }

    public void Tick(double dt)
    {
        foreach (var (agent, levels) in _levels)
            if (On(agent)) foreach (var (need, def) in _needs) if (Data.Number(def, "rate") is var rate && rate != 0) levels[need] = Data.Clamp(levels[need] + rate * dt, 0, 1);
    }

    public double Level(string agent, string need) => _levels.TryGetValue(agent, out var levels) && levels.TryGetValue(need, out double v) ? v : 0;

    public void Bump(string agent, string need, double amount)
    {
        if (_needs.ContainsKey(need) && _levels.TryGetValue(agent, out var levels)) levels[need] = Data.Clamp(Level(agent, need) + amount, 0, 1);
    }

    // What this agent wants to do now, or null. `costs` lists only what is possible right now, each 0 to 1, such as distance. `busy`
    // lists agents that can't be asked to join.
    public Wanted Choose(string agent, IReadOnlyDictionary<string, double> costs, IReadOnlyCollection<string> busy = null)
    {
        if (!On(agent)) return null;
        Wanted best = null;
        double bestScore = 0;
        foreach (var activity in costs.Keys.Order(StringComparer.Ordinal))
        {
            if (_activities[activity] is not JsonObject def || !Allowed(agent, def)) continue;
            string need = Data.Text(def, "need");
            double level = Level(agent, need), score = level - costs[activity];
            if (level < Threshold(need) || !(score > bestScore)) continue;
            int wanted = (int)Data.Number(def, "partners");
            var joining = wanted > 0 ? Willing(agent, def, busy ?? []).Take(wanted).ToList() : [];
            if (joining.Count < wanted) continue;
            (best, bestScore) = (new(activity, joining), score);
        }
        return best;
    }

    public void Begin(string agent, string activity, IEnumerable<string> partners = null)
    {
        if (!_activities.ContainsKey(activity)) throw new ArgumentException($"unknown activity '{activity}'");
        var run = new Run { Activity = activity, Members = [agent, .. partners ?? []] };
        foreach (var m in run.Members) Abort(m);
        foreach (var m in run.Members) _running[m] = run;
    }

    public string Current(string agent) => On(agent) && _running.TryGetValue(agent, out var run) ? run.Activity : "";
    public List<string> Partners(string agent) => _running.TryGetValue(agent, out var run) ? run.Members.Where(m => m != agent).ToList() : new();

    // Advance the running activity. A shared one has a single clock, so call this for one member per update. Returns true when it
    // finishes, which satisfies every member's need.
    public bool Progress(string agent, double dt)
    {
        if (!_running.TryGetValue(agent, out var run) || !On(agent)) return false;
        run.T += dt;
        var def = Data.Object(_activities, run.Activity);
        if (run.T < Data.Number(def, "duration", 1)) return false;
        foreach (var m in run.Members)
        {
            _running.Remove(m);
            Bump(m, Data.Text(def, "need"), -Data.Number(def, "satisfies", 1));
        }
        return true;
    }

    // Interrupted: the need stays. Ends a shared activity for everyone in it.
    public void Abort(string agent)
    {
        if (_running.TryGetValue(agent, out var run)) foreach (var m in run.Members) _running.Remove(m);
    }

    public JsonObject ToJson() => new()
    {
        ["levels"] = Data.Map(_levels, levels => Data.Map(levels, v => Data.Num(v))),
        ["running"] = new JsonArray(_running.Values.Distinct().Select(r => new JsonObject { ["activity"] = r.Activity, ["members"] = Data.Array(r.Members), ["t"] = Data.Num(r.T) }).ToArray<JsonNode>()),
    };

    public void Restore(JsonNode d)
    {
        _levels.Clear();
        _running.Clear();
        var levels = Data.Object(d, "levels");
        foreach (var (agent, _) in levels) AddAgent(agent, Data.Object(levels, agent));
        foreach (var r in Data.List(d, "running"))
        {
            var members = Data.Strings(r, "members").Where(_levels.ContainsKey).ToList();
            if (members.Count == 0 || !_activities.ContainsKey(Data.Text(r, "activity"))) continue;
            var run = new Run { Activity = Data.Text(r, "activity"), Members = members, T = Data.Number(r, "t") };
            foreach (var m in members) _running[m] = run;
        }
    }

    private bool On(string agent) => _mind.On("needs", agent);
    private double Threshold(string need) => Data.Number(Data.Object(_needs, need), "threshold", 0.5);
    private static bool Allowed(string agent, JsonObject def) => def["only"] == null || Data.Strings(def, "only").Contains(agent);

    // Others who want the same thing at least half as much, keenest first
    private IEnumerable<string> Willing(string agent, JsonObject def, IReadOnlyCollection<string> busy)
    {
        string need = Data.Text(def, "need");
        double enough = Threshold(need) * 0.5;
        return _levels.Keys.Where(o => o != agent && On(o) && !busy.Contains(o) && !_running.ContainsKey(o) && Allowed(o, def) && Level(o, need) >= enough)
            .OrderByDescending(o => Level(o, need)).ThenBy(o => o, StringComparer.Ordinal);
    }
}
