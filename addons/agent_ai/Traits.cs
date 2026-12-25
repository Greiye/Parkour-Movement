using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// How good each agent is at things: separate levels for sight, hearing and intelligence. An agent has a type, which sets its usual
// levels, and can have its own on top.
//
//   sight, hearing  how strongly that sense picks things up. Below normal it also misses faint signals that others notice.
//   intelligence    learns habits sooner, holds on to a target and to grudges for longer, is harder to fool, and can qualify for
//                   roles that ask for it
public sealed class Traits
{
    // 1 is normal. Config `levels` changes these, or adds others such as { "smell": { "hound": 3 } }.
    private static readonly JsonObject Levels = (JsonObject)JsonNode.Parse("""
        {
          "sight": { "blind": 0, "poor": 0.5, "normal": 1, "sharp": 1.5, "exceptional": 2 },
          "hearing": { "deaf": 0, "poor": 0.5, "normal": 1, "sharp": 1.5, "exceptional": 2 },
          "intelligence": { "dim": 0.5, "normal": 1, "clever": 1.5, "brilliant": 2 }
        }
        """);

    private readonly JsonObject _table, _types;
    private readonly Mind _mind;
    private readonly OrderedDictionary<string, (string Type, JsonObject Levels)> _agents = new();

    public Traits(JsonObject config = null, Mind mind = null) => (_table, _types, _mind) = (TableOf(Data.Object(config, "levels")), Data.Object(config, "types"), mind ?? Mind.Neutral);

    internal static JsonObject TableOf(JsonObject levels)
    {
        var table = (JsonObject)Levels.DeepClone();
        foreach (var (name, _) in levels)
        {
            if (table[name] is not JsonObject row) table[name] = row = new();
            foreach (var (level, value) in Data.Object(levels, name)) row[level] = value?.DeepClone();
        }
        return table;
    }

    // The number for a level given as a name or a number. NaN if it isn't a valid one.
    internal static double ValueOf(JsonObject table, string name, JsonNode level)
    {
        if (!table.ContainsKey(name)) return double.NaN;
        double value = (Data.AsText(level) is { } word ? Data.NumberOrNull(table[name], word) : Data.Finite(level)) ?? double.NaN;
        return name == "intelligence" ? value > 0 ? value : double.NaN : value >= 0 ? value : double.NaN;
    }

    // `options`: { type?, sight?, hearing?, intelligence? }. Levels are names or numbers.
    public void AddAgent(string agent, JsonObject options = null)
    {
        string type = Data.Text(options, "type");
        if (type != "" && !_types.ContainsKey(type)) throw new ArgumentException($"unknown agent type '{type}'");
        var levels = (JsonObject)Data.Copy(options) ?? new();
        levels.Remove("type");
        Check(levels);
        _agents[agent] = (type, levels);
    }

    // Change levels during play, such as after an upgrade
    public void Set(string agent, JsonObject levels)
    {
        Check(levels);
        if (_agents.TryGetValue(agent, out var rec)) foreach (var (name, level) in levels) rec.Levels[name] = Data.Copy(level);
    }

    public double Value(string agent, string name)
    {
        if (!_table.ContainsKey(name) || !_mind.On(name, agent)) return 1;
        var level = _agents.TryGetValue(agent, out var rec) ? rec.Levels[name] ?? Type(agent)[name] : null;
        return level == null ? 1 : ValueOf(_table, name, level);
    }

    public JsonObject Type(string agent) => _agents.TryGetValue(agent, out var rec) ? Data.Object(_types, rec.Type) : Data.Empty;

    public void RemoveAgent(string agent) => _agents.Remove(agent);

    public JsonObject ToJson() => new() { ["agents"] = Data.Map(_agents, a => new JsonObject { ["type"] = a.Type, ["levels"] = Data.Copy(a.Levels) }) };

    public void Restore(JsonNode d)
    {
        _agents.Clear();
        var agents = Data.Object(d, "agents");
        foreach (var (agent, _) in agents)
        {
            var saved = Data.Object(agents, agent);
            string type = Data.Text(saved, "type");
            var levels = Data.Object(saved, "levels").Where(p => !double.IsNaN(ValueOf(_table, p.Key, p.Value)));
            _agents[agent] = (_types.ContainsKey(type) ? type : "", new JsonObject(levels.Select(p => KeyValuePair.Create(p.Key, Data.Copy(p.Value)))));
        }
    }

    private void Check(JsonObject levels)
    {
        foreach (var (name, level) in levels) if (double.IsNaN(ValueOf(_table, name, level))) throw new ArgumentException($"unknown level '{level}' for '{name}'");
    }
}
