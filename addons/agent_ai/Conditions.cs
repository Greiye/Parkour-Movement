using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// Conditions: what is wrong with an agent right now. Stun, blinding and damaged parts are all the same thing here: a name that weakens
// some abilities, for a time or until lifted.
//
// Config: { name: { ability: factor } }, such as { "blinded": { "sight": 0 }, "legBroken": { "move": 0.4 } }
// Abilities are words you choose. The base itself uses the names of your senses, "aim" (0 stops an agent from shooting) and "all",
// which covers every ability.
public sealed class Conditions(JsonObject config = null, Mind mind = null)
{
    private const double Forever = double.PositiveInfinity;

    private readonly JsonObject _kinds = config ?? Data.Empty;
    private readonly Mind _mind = mind ?? Mind.Neutral;
    private readonly OrderedDictionary<string, OrderedDictionary<string, double>> _agents = new();      // name -> until

    // Without `seconds` it stays until lifted. Applying it again never shortens it.
    public void Apply(string agent, string name, double now, double seconds = Forever)
    {
        if (!_kinds.ContainsKey(name)) throw new ArgumentException($"unknown condition '{name}'");
        if (!_agents.TryGetValue(agent, out var own)) _agents[agent] = own = new();
        own[name] = Math.Max(now + seconds, own.GetValueOrDefault(name));
    }

    // Repaired or cured
    public void Lift(string agent, string name) => _agents.GetValueOrDefault(agent)?.Remove(name);

    public void Tick(double now)
    {
        foreach (var own in _agents.Values) for (int i = own.Count - 1; i >= 0; i--) if (own.GetAt(i).Value <= now) own.RemoveAt(i);
    }

    public bool Has(string agent, string name) => _agents.GetValueOrDefault(agent)?.ContainsKey(name) ?? false;
    public List<string> Active(string agent) => _agents.GetValueOrDefault(agent)?.Keys.Order(StringComparer.Ordinal).ToList() ?? new();

    // What is left of an ability: 1 is all of it, 0 is none. Several conditions multiply.
    public double Factor(string agent, string ability)
    {
        if (!_mind.On("conditions", agent) || _agents.GetValueOrDefault(agent) is not { Count: > 0 }) return 1;
        double left = 1;
        foreach (var name in Active(agent))
        {
            var kind = Data.Object(_kinds, name);
            left *= Data.Number(kind, ability, 1) * (ability == "all" ? 1 : Data.Number(kind, "all", 1));
        }
        return left;
    }

    public void RemoveAgent(string agent) => _agents.Remove(agent);

    // Null is for good
    public JsonObject ToJson() => new() { ["agents"] = Data.Map(_agents, own => Data.Map(own, until => Data.Num(until))) };

    public void Restore(JsonNode d)
    {
        _agents.Clear();
        var agents = Data.Object(d, "agents");
        foreach (var (agent, _) in agents)
        {
            var own = _agents[agent] = new();
            foreach (var (name, until) in Data.Object(agents, agent)) if (_kinds.ContainsKey(name) && (until == null || Data.Finite(until) != null)) own[name] = Data.Finite(until) ?? Forever;
        }
    }
}
