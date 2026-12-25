using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// How well an agent suits each role, higher is better. Leave a role out to make it ineligible.
public sealed record Candidate(string Id, Dictionary<string, double> Scores);

// Role tokens: only so many agents may hold each role at once, so a group coordinates instead of all doing the same thing. Everyone
// else gets the fallback role.
//
// Config: { slots: [{ role, max, intelligence? }], fallback, sticky }. Slots are filled in order. `intelligence` is the lowest level
// that can hold the role (1 is normal). `sticky` is a score bonus for the current holder, so roles don't flicker.
public sealed class Roles
{
    private readonly Mind _mind;
    private readonly List<JsonNode> _slots;
    private readonly string _fallback;
    private readonly double _sticky;
    private OrderedDictionary<string, string> _held = new();

    public Roles(JsonObject config = null, Mind mind = null) =>
        (_mind, _slots, _fallback, _sticky) = (mind ?? Mind.Neutral, Data.List(config, "slots").ToList(), Data.Text(config, "fallback"), Data.Number(config, "sticky"));

    // `limits` overrides slot sizes for this call. Agents that aren't candidates lose their role. Returns each one's role.
    public IReadOnlyDictionary<string, string> Assign(IEnumerable<Candidate> candidates, IReadOnlyDictionary<string, double> limits = null)
    {
        var pool = candidates.OrderBy(c => c.Id, StringComparer.Ordinal).ToList();
        var held = new OrderedDictionary<string, string>();
        foreach (var slot in _slots)
        {
            string role = Data.Text(slot, "role");
            double needs = Data.Number(slot, "intelligence");
            for (double open = limits != null && limits.TryGetValue(role, out double most) ? most : Data.Number(slot, "max", 1); open > 0; open--)
            {
                string best = null;
                double bestScore = double.NegativeInfinity;
                foreach (var c in pool)
                {
                    if (held.ContainsKey(c.Id) || !_mind.On("roles", c.Id) || _mind.Level(c.Id, "intelligence") < needs || !c.Scores.TryGetValue(role, out double score)) continue;
                    if (RoleOf(c.Id) == role) score += _sticky;
                    if (score > bestScore) (best, bestScore) = (c.Id, score);
                }
                if (best == null) break;
                held[best] = role;
            }
        }
        foreach (var c in pool) held.TryAdd(c.Id, _fallback);
        _held = held;
        return new Dictionary<string, string>(held);
    }

    public string RoleOf(string agent) => _held.TryGetValue(agent, out var role) ? role : "";
    public List<string> Holders(string role) => _held.Where(p => p.Value == role).Select(p => p.Key).Order(StringComparer.Ordinal).ToList();
    public void Release(string agent) => _held.Remove(agent);

    public JsonObject ToJson() => new() { ["held"] = Data.Map(_held, r => r) };

    public void Restore(JsonNode d)
    {
        _held = new();
        var held = Data.Object(d, "held");
        foreach (var (agent, _) in held) if (Data.Text(held, agent) is var role && role != "") _held[agent] = role;
    }
}
