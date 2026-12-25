using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// Shared key/value memory with optional time-to-live. Slow or untrusted thinkers (an LLM, a scripted event) only write here; agents read.
public sealed class Blackboard
{
    private readonly OrderedDictionary<string, (JsonNode Value, double Until)> _values = new();
    public double Now { get; private set; }

    public void Advance(double dt) => Now += dt;

    // `ttl` in seconds. Leave it out to keep the value until it is replaced.
    public void Put(string key, JsonNode value, double ttl = double.PositiveInfinity) => _values[key] = (Data.Copy(value), Now + ttl);

    public JsonNode Get(string key, JsonNode fallback = null)
    {
        if (!_values.TryGetValue(key, out var entry)) return fallback;
        if (Now <= entry.Until) return entry.Value?.DeepClone();
        _values.Remove(key);
        return fallback;
    }

    // Read and remove, for one-shot hints
    public JsonNode Take(string key, JsonNode fallback = null)
    {
        var value = Get(key, fallback);
        _values.Remove(key);
        return value;
    }

    public JsonObject ToJson()
    {
        var alive = _values.Where(p => Now <= p.Value.Until).ToList();
        return new()
        {
            ["now"] = Now,
            ["values"] = Data.Map(alive, e => Data.Copy(e.Value)),
            ["until"] = Data.Map(alive.Where(p => double.IsFinite(p.Value.Until)), e => Data.Num(e.Until)),
        };
    }

    public void Restore(JsonNode d)
    {
        Now = Data.Number(d, "now");
        _values.Clear();
        foreach (var (key, value) in Data.Object(d, "values")) _values[key] = (Data.Copy(value), Data.Number(Data.Object(d, "until"), key, double.PositiveInfinity));
    }
}
