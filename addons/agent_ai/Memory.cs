using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

public sealed record MemoryEvent(string Subject, string Kind, double T, double SessionsAgo, JsonObject Detail);

// Encounter memory: each agent remembers what a subject did to it, or for it. Regard runs from -100 (grudge) to 100 (loyalty), per agent
// and per subject. Memory is individual on purpose: agents are not ranked and nobody is promoted.
//
// Config: { kinds, decay, maxEvents }
// Kinds:  { name: { regard, mark? } }. A mark is a lasting trace the game can show ('dented', 'scarred', 'ribbon').
public sealed class Memory
{
    private sealed class Record
    {
        public readonly OrderedDictionary<string, double> Regard = new();
        public List<string> Marks = new();
        public List<MemoryEvent> Events = new();
    }

    private readonly Mind _mind;
    private readonly JsonObject _kinds;
    private readonly double _decay, _maxEvents;
    private readonly OrderedDictionary<string, Record> _agents = new();

    public Memory(JsonObject config = null, Mind mind = null) =>
        (_mind, _kinds, _decay, _maxEvents) = (mind ?? Mind.Neutral, Data.Object(config, "kinds"), Data.Number(config, "decay", 0.7), Data.Number(config, "maxEvents", 8));

    public void Remember(string agent, string subject, string kind, double now, JsonObject detail = null)
    {
        if (!On(agent)) return;
        var rec = Get(agent);
        var def = Data.Object(_kinds, kind);
        rec.Regard[subject] = Data.Clamp(Regard(agent, subject) + Data.Number(def, "regard"), -100, 100);
        if (Data.Text(def, "mark") is var mark && mark != "" && !rec.Marks.Contains(mark)) rec.Marks.Add(mark);
        rec.Events.Add(new(subject, kind, now, 0, (JsonObject)Data.Copy(detail) ?? new()));
        int room = (int)Math.Max(1, Data.Round(_maxEvents * _mind.Level(agent, "intelligence")));
        if (rec.Events.Count > room) rec.Events = StrongestFirst(rec.Events).Take(room).ToList();
    }

    public double Regard(string agent, string subject) => Known(agent) is { } rec && rec.Regard.TryGetValue(subject, out double r) ? r : 0;
    public List<string> Marks(string agent) => Known(agent)?.Marks.ToList() ?? new();
    public bool HasMark(string agent, string mark) => Known(agent)?.Marks.Contains(mark) ?? false;

    // What this agent remembers about the subject: strongest first, then most recent
    public List<MemoryEvent> Recall(string agent, string subject) =>
        StrongestFirst(Known(agent)?.Events.Where(e => e.Subject == subject) ?? []).Select(e => e with { Detail = (JsonObject)Data.Copy(e.Detail) }).ToList();

    public bool Remembers(string agent, string subject, string kind) => Known(agent)?.Events.Any(e => e.Subject == subject && e.Kind == kind) ?? false;

    // Who resents the subject most. "" if nobody's regard is below zero.
    public string LowestRegard(IEnumerable<string> agents, string subject)
    {
        var (best, low) = ("", 0.0);
        foreach (var agent in agents.Order(StringComparer.Ordinal)) if (Regard(agent, subject) is var r && r < low) (best, low) = (agent, r);
        return best;
    }

    // Feelings cool between sessions, slower for clever agents. Marks and events stay.
    public void EndSession()
    {
        foreach (var (agent, rec) in _agents)
        {
            double kept = Data.Clamp(1 - (1 - _decay) / _mind.Level(agent, "intelligence"), 0, 1);
            foreach (var subject in rec.Regard.Keys.ToArray()) rec.Regard[subject] *= kept;
            rec.Events = rec.Events.Select(e => e with { SessionsAgo = e.SessionsAgo + 1 }).ToList();
        }
    }

    // For an agent that is gone for good. Whoever takes over its id starts clean.
    public void Forget(string agent) => _agents.Remove(agent);

    public JsonObject ToJson() => new()
    {
        ["agents"] = Data.Map(_agents, rec => new JsonObject
        {
            ["regard"] = Data.Map(rec.Regard, r => Data.Num(r)),
            ["marks"] = Data.Array(rec.Marks),
            ["events"] = new JsonArray(rec.Events.Select(e => new JsonObject { ["subject"] = e.Subject, ["kind"] = e.Kind, ["t"] = Data.Num(e.T), ["sessionsAgo"] = Data.Num(e.SessionsAgo), ["detail"] = Data.Copy(e.Detail) }).ToArray<JsonNode>()),
        }),
    };

    public void Restore(JsonNode d)
    {
        _agents.Clear();
        var agents = Data.Object(d, "agents");
        foreach (var (agent, _) in agents)
        {
            var saved = Data.Object(agents, agent);
            var rec = Get(agent);
            var regard = Data.Object(saved, "regard");
            foreach (var (subject, _) in regard) rec.Regard[subject] = Data.Clamp(Data.Number(regard, subject), -100, 100);
            rec.Marks = Data.Strings(saved, "marks").Distinct().ToList();
            rec.Events = Data.List(saved, "events").Where(e => Data.Text(e, "subject") != "" && Data.Text(e, "kind") != "")
                .Select(e => new MemoryEvent(Data.Text(e, "subject"), Data.Text(e, "kind"), Data.Number(e, "t"), Data.Number(e, "sessionsAgo"), (JsonObject)Data.Copy(Data.Object(e, "detail")))).ToList();
        }
    }

    private bool On(string agent) => _mind.On("memory", agent);
    private Record Known(string agent) => On(agent) && _agents.TryGetValue(agent, out var rec) ? rec : null;

    private Record Get(string agent)
    {
        if (!_agents.TryGetValue(agent, out var rec)) _agents[agent] = rec = new();
        return rec;
    }

    private IEnumerable<MemoryEvent> StrongestFirst(IEnumerable<MemoryEvent> events) => events
        .OrderByDescending(e => Math.Abs(Data.Number(Data.Object(_kinds, e.Kind), "regard"))).ThenBy(e => e.SessionsAgo).ThenByDescending(e => e.T).ThenBy(e => e.Kind, StringComparer.Ordinal);
}
