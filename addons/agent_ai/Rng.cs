using System.Text.Json.Nodes;

namespace AgentAi;

// Seeded random numbers (mulberry32). Small, fast, and the same in every language, so replays and co-op peers agree.
public sealed class Rng(uint seed = 0)
{
    private uint _state = seed;

    public uint Next()
    {
        unchecked
        {
            _state += 0x6d2b79f5;
            uint t = _state;
            t = (t ^ (t >> 15)) * (t | 1);
            t ^= t + (t ^ (t >> 7)) * (t | 61);
            return t ^ (t >> 14);
        }
    }

    // 0 to n - 1
    public int Int(int n) => (int)(Next() / 4294967296.0 * n);

    public JsonObject ToJson() => new() { ["state"] = (double)_state };
    public void Restore(JsonNode d) => _state = unchecked((uint)(long)Data.Clamp(Data.Number(d, "state"), long.MinValue / 2, long.MaxValue / 2));
}
