using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// Behavior unlocks: branches stay closed until facts say otherwise, so agents seem to learn. Facts are counters the game bumps
// ("lostSight", "act"). Unlocks never close again.
//
// Rule: { id, all: { fact: min } } or { id, any: { fact: min } }. With both, both must hold.
public sealed class Unlocks(IEnumerable<JsonNode> rules = null, Mind mind = null)
{
    private readonly Mind _mind = mind ?? Mind.Neutral;
    private readonly List<JsonNode> _rules = rules?.ToList() ?? new();
    private readonly OrderedDictionary<string, double> _facts = new();
    private List<string> _open = new();

    public double Fact(string name) => _facts.TryGetValue(name, out double n) ? n : 0;

    // Add to a fact. Returns the ids this opened, in rule order.
    public List<string> Bump(string name, double amount = 1) => SetFact(name, Fact(name) + amount);

    public List<string> SetFact(string name, double value)
    {
        var opened = new List<string>();
        if (!_mind.Any("unlocks")) return opened;
        _facts[name] = value;
        foreach (var rule in _rules)
        {
            string id = Data.Text(rule, "id");
            if (_open.Contains(id) || !Met(rule)) continue;
            _open.Add(id);
            opened.Add(id);
        }
        return opened;
    }

    // Name the agent that wants to use it, so its switch counts
    public bool IsUnlocked(string id, string agent = "") => _mind.On("unlocks", agent) && _open.Contains(id);

    public JsonObject ToJson() => new() { ["facts"] = Data.Map(_facts, n => Data.Num(n)), ["open"] = Data.Array(_open) };

    public void Restore(JsonNode d)
    {
        _facts.Clear();
        var facts = Data.Object(d, "facts");
        foreach (var (name, _) in facts) _facts[name] = Data.Number(facts, name);
        _open = Data.Strings(d, "open").Distinct().ToList();
    }

    private bool Met(JsonNode rule)
    {
        bool Holds(KeyValuePair<string, JsonNode> p) => Fact(p.Key) >= (Data.Finite(p.Value) ?? double.NaN);
        bool all = Data.Has(rule, "all"), any = Data.Has(rule, "any");
        return (all || any) && Data.Object(rule, "all").All(Holds) && (!any || Data.Object(rule, "any").Any(Holds));
    }
}
