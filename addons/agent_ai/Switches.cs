using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentAi;

// On/off switches, for the whole game and per agent. Everything starts on, except what config `off: [feature]` lists. An agent's own
// setting wins over the game's.
//
// Off means: no effect, and nothing new is learned. What was known is kept, so switching back on carries on from there. An agent's
// level that is off counts as normal.
public sealed class Switches
{
    // Everything that can be switched. 'toying' covers 'toying.miss' and the rest inside it.
    public static readonly string[] Features =
    [
        "habits", "unlocks", "memory", "roles", "barks", "needs",
        "senses", "conditions", "alert",
        "sight", "hearing", "intelligence",
        "toying", "toying.watch", "toying.miss", "toying.wound", "toying.mercy", "toying.serious",
        "human", "human.reaction", "human.hesitation", "human.aim", "human.attention", "mimic",
    ];

    private readonly HashSet<string> _known;
    private HashSet<string> _off;
    private readonly OrderedDictionary<string, Dictionary<string, bool>> _agents = new();

    public Switches(IEnumerable<string> off = null, IEnumerable<string> extra = null) => (_known, _off) = ([.. Features, .. extra ?? []], [.. off ?? []]);

    // With an agent, null makes it follow the game again
    public void Set(string feature, bool? on, string agent = "")
    {
        if (!_known.Contains(feature)) throw new ArgumentException($"unknown feature '{feature}'");
        if (string.IsNullOrEmpty(agent))
        {
            if (on == true) _off.Remove(feature); else _off.Add(feature);
            return;
        }
        if (!_agents.TryGetValue(agent, out var own)) _agents[agent] = own = new();
        if (on is { } set) own[feature] = set; else own.Remove(feature);
        if (own.Count == 0) _agents.Remove(agent);
    }

    public bool IsOn(string feature, string agent = "")
    {
        int dot = feature.IndexOf('.');
        return (dot < 0 || Own(feature[..dot], agent)) && Own(feature, agent);
    }

    // On for the game, or for any agent that has its own setting
    public bool IsOnForAny(string feature)
    {
        if (IsOn(feature)) return true;
        foreach (var agent in _agents.Keys) if (IsOn(feature, agent)) return true;
        return false;
    }

    public void RemoveAgent(string agent) => _agents.Remove(agent);

    public JsonObject ToJson() => new() { ["off"] = Data.Array(_off), ["agents"] = Data.Map(_agents, own => Data.Map(own, on => on)) };

    // A save without switches leaves them as the config set them
    public void Restore(JsonNode d)
    {
        if (d is JsonObject o && o["off"] is JsonArray) _off = Data.Strings(d, "off").Where(_known.Contains).ToHashSet();
        _agents.Clear();
        foreach (var (agent, own) in Data.Object(d, "agents"))
            if (own is JsonObject set)
                foreach (var (f, on) in set)
                    if (_known.Contains(f) && on?.GetValueKind() is JsonValueKind.True or JsonValueKind.False) Set(f, on.GetValueKind() == JsonValueKind.True, agent);
    }

    private bool Own(string feature, string agent) => _agents.TryGetValue(agent ?? "", out var own) && own.TryGetValue(feature, out bool on) ? on : !_off.Contains(feature);
}
