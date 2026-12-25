using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace AgentAi;

// Defensive readers for config and saved state. Saves can be old, edited or damaged, so anything of the wrong type falls back to a
// default instead of stopping the game.
internal static class Data
{
    public static readonly JsonObject Empty = new();        // never changed, never put into anything

    public static bool Has(JsonNode d, string key) => d is JsonObject o && key != null && o.ContainsKey(key);
    private static JsonNode At(JsonNode d, string key) => d is JsonObject o && key != null && o.TryGetPropertyValue(key, out var v) ? v : null;
    public static JsonObject Object(JsonNode d, string key) => At(d, key) as JsonObject ?? Empty;
    public static IEnumerable<JsonNode> List(JsonNode d, string key) => At(d, key) as JsonArray ?? Enumerable.Empty<JsonNode>();
    public static double Number(JsonNode d, string key, double fallback = 0) => Finite(At(d, key)) ?? fallback;
    public static double? NumberOrNull(JsonNode d, string key) => Finite(At(d, key));
    public static string Text(JsonNode d, string key, string fallback = "") => AsText(At(d, key)) ?? fallback;
    public static bool True(JsonNode d, string key) => At(d, key) is JsonValue v && v.GetValueKind() == JsonValueKind.True;
    public static List<string> Strings(JsonNode d, string key) => List(d, key).Select(AsText).Where(s => s != null).ToList();

    public static string AsText(JsonNode v) => v is JsonValue t && t.GetValueKind() == JsonValueKind.String ? t.ToString() : null;

    public static double? Finite(JsonNode node)
    {
        if (node is not JsonValue v) return null;
        double n;
        if (v.TryGetValue(out double d)) n = d;
        else if (v.TryGetValue(out float f)) n = f;
        else if (v.TryGetValue(out long l)) n = l;
        else if (v.TryGetValue(out int i)) n = i;
        else return null;
        return double.IsFinite(n) ? n : null;
    }

    public static double Clamp(double v, double lo, double hi) => Math.Min(hi, Math.Max(lo, v));
    public static double Round(double v) => Math.Floor(v + 0.5);        // halves go up, as in the original

    // Its own copy, with every number as a double, so that equal values also read the same
    public static JsonNode Copy(JsonNode v) => v switch
    {
        null => null,
        JsonObject o => new JsonObject(o.Select(p => KeyValuePair.Create(p.Key, Copy(p.Value)))),
        JsonArray a => new JsonArray(a.Select(Copy).ToArray()),
        _ when v.GetValueKind() == JsonValueKind.Number => Num(Finite(v)),
        _ => v.DeepClone(),
    };

    public static JsonNode Num(double? v) => v is { } n && double.IsFinite(n) ? JsonValue.Create(n) : null;
    public static JsonArray Array(IEnumerable<string> list) => new(list.Select(s => (JsonNode)s).ToArray());
    public static JsonArray Array(IEnumerable<double> list) => new(list.Select(n => Num(n)).ToArray());
    public static JsonObject Map<T>(IEnumerable<KeyValuePair<string, T>> map, Func<T, JsonNode> of) => new(map.Select(p => KeyValuePair.Create(p.Key, of(p.Value))));

    // As it reads in a sentence
    public static string Say(JsonNode v) => Finite(v) is { } n ? n.ToString("R", CultureInfo.InvariantCulture) : v is JsonValue ? v.ToString() : v.ToJsonString();
}
