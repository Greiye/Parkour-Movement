using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// Counter-adaptation: notice what a subject keeps doing, and say which counter fits.
//
// A subject is anyone being watched: a player, a co-op partner, a drone, another NPC. A habit is a category plus a key, both strings:
// ("tool", "lure"), ("route", "3,7").
//
// Config: { rules, decay, maxKeys }
// Rule:   { id, category, key?, minCount, minShare? }
//   key       leave it out to target whatever the subject favors in that category
//   minShare  how dominant the key must be in its category (0 to 1), so varied play switches the counter off again
public sealed class Habits
{
    private static readonly OrderedDictionary<string, double> None = new();

    private readonly Mind _mind;
    private readonly List<JsonNode> _rules;
    private readonly double _decay;
    private readonly int _maxKeys;
    private readonly OrderedDictionary<string, OrderedDictionary<string, OrderedDictionary<string, double>>> _subjects = new();

    public Habits(JsonObject config = null, Mind mind = null) =>
        (_mind, _rules, _decay, _maxKeys) = (mind ?? Mind.Neutral, Data.List(config, "rules").ToList(), Data.Number(config, "decay", 0.6), (int)Data.Number(config, "maxKeys", 40));

    public void Record(string subject, string category, string key, double amount = 1)
    {
        if (!_mind.Any("habits")) return;
        if (!_subjects.TryGetValue(subject, out var categories)) _subjects[subject] = categories = new();
        if (!categories.TryGetValue(category, out var keys)) categories[category] = keys = new();
        keys[key] = (keys.TryGetValue(key, out double n) ? n : 0) + amount;
    }

    public double Count(string subject, string category, string key) => Keys(subject, category).TryGetValue(key, out double n) ? n : 0;

    // 0 to 1: how much of this category is this one key
    public double Share(string subject, string category, string key)
    {
        double total = 0;
        foreach (double n in Keys(subject, category).Values) total += n;
        return total > 0 ? Count(subject, category, key) / total : 0;
    }

    // Favorite keys, most used first. Ties are ordered by name.
    public List<string> Top(string subject, string category, int n = 1) =>
        Keys(subject, category).OrderByDescending(p => p.Value).ThenBy(p => p.Key, StringComparer.Ordinal).Take(n).Select(p => p.Key).ToList();

    // The key this counter should target, or "" while the counter is inactive. Name the agent that wants to use it, and its intelligence
    // decides how soon it catches on.
    public string CounterKey(string subject, string ruleId, string agent = "")
    {
        if (!_mind.On("habits", agent)) return "";
        double wits = agent != "" ? _mind.Level(agent, "intelligence") : 1;
        foreach (var rule in _rules)
        {
            if (Data.Text(rule, "id") != ruleId) continue;
            string category = Data.Text(rule, "category"), key = Data.Text(rule, "key", null) ?? Top(subject, category).FirstOrDefault() ?? "";
            double count = Count(subject, category, key);
            if (count > 0 && count >= Data.Number(rule, "minCount", 1) / wits && Share(subject, category, key) >= Data.Number(rule, "minShare")) return key;
        }
        return "";
    }

    public bool HasCounter(string subject, string ruleId, string agent = "") => CounterKey(subject, ruleId, agent) != "";
    public List<string> ActiveCounters(string subject, string agent = "") => _rules.Select(r => Data.Text(r, "id")).Where(id => HasCounter(subject, id, agent)).ToList();

    // Fade old habits so agents adapt to how someone plays now, and bound the size
    public void EndSession()
    {
        foreach (var (subject, categories) in _subjects)
            foreach (var category in categories.Keys.ToArray())
            {
                var kept = new OrderedDictionary<string, double>();
                foreach (var key in Top(subject, category, _maxKeys)) if (Count(subject, category, key) * _decay is var n && n >= 0.1) kept[key] = n;
                categories[category] = kept;
            }
    }

    public JsonObject ToJson() => new() { ["subjects"] = Data.Map(_subjects, categories => Data.Map(categories, keys => Data.Map(keys, n => Data.Num(n)))) };

    public void Restore(JsonNode d)
    {
        _subjects.Clear();
        var subjects = Data.Object(d, "subjects");
        foreach (var (subject, _) in subjects)
        {
            var categories = Data.Object(subjects, subject);
            foreach (var (category, _) in categories)
            {
                var keys = Data.Object(categories, category);
                foreach (var (key, _) in keys) if (Data.Number(keys, key) is var n && n > 0) Record(subject, category, key, n);
            }
        }
    }

    private OrderedDictionary<string, double> Keys(string subject, string category) => _subjects.TryGetValue(subject, out var c) && c.TryGetValue(category, out var keys) ? keys : None;
}
