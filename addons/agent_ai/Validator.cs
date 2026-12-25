using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// Finds every mistake in a group config, in words. None means it is fine.
internal sealed class Validator
{
    private static readonly Dictionary<string, string[]> Fields = new()
    {
        ["config"] = ["habits", "unlocks", "memory", "roles", "barks", "needs", "toying", "senses", "conditions", "alert", "types", "levels", "off", "human", "mimic"],
        ["habits"] = ["rules", "decay", "maxKeys"],
        ["habitRule"] = ["id", "category", "key", "minCount", "minShare"],
        ["unlockRule"] = ["id", "all", "any"],
        ["memory"] = ["kinds", "decay", "maxEvents"],
        ["memoryKind"] = ["regard", "mark"],
        ["roles"] = ["slots", "fallback", "sticky"],
        ["roleSlot"] = ["role", "max", "intelligence"],
        ["barks"] = ["lines", "globalGap", "speakerGap", "replyDelay"],
        ["barkLine"] = ["lines", "priority", "cooldown", "reply"],
        ["needs"] = ["needs", "activities"],
        ["need"] = ["rate", "threshold"],
        ["activity"] = ["need", "duration", "satisfies", "partners", "only"],
        ["toying"] = ["keep", "watch", "miss", "wound", "mercy", "serious", "aim", "gap", "gapSpread", "flight"],
        ["senses"] = ["kinds", "suspect", "lose", "hold", "decay", "stale"],
        ["type"] = ["senses", "off", "human"],
        ["human"] = ["styles", "turn"],
        ["style"] = ["reaction", "hesitation", "aim", "attention"],
        ["reaction"] = ["min", "max"],
        ["hesitation"] = ["chance", "min", "max"],
        ["aim"] = ["base", "reach", "tolerance", "overshoot", "scatter", "shake"],
        ["attention"] = ["focus", "lapse", "left"],
        ["mimic"] = ["scale", "play", "variety"],
        ["sense"] = ["gain", "max", "min"],
        ["alert"] = ["levels", "from", "hold", "decay"],
        ["alertLevel"] = ["name", "at", "limits"],
        ["alertFrom"] = ["investigate", "hunt"],
        ["watch"] = ["near", "far", "glimpse", "hide"],
        ["miss"] = ["min", "max"],
        ["wound"] = ["after"],
        ["mercy"] = ["below", "rest"],
        ["serious"] = ["bored", "provoked", "lasts"],
    };

    private readonly List<string> _errors = new();

    public static List<string> Validate(JsonNode config)
    {
        var v = new Validator();
        v.Config(config);
        return v._errors;
    }

    private void Say(string error) => _errors.Add(error);
    private static bool Above(JsonNode d, string key) => Data.Number(d, key) > 0;

    private void Check(JsonNode value, string kind, string where)
    {
        if (value is not JsonObject o) { Say($"{where} should be an object"); return; }
        foreach (var (k, _) in o) if (!Fields[kind].Contains(k)) Say($"{where} has an unknown field '{k}'");
    }

    // Names the fields that are present but aren't numbers of 0 or more
    private void Numbers(JsonNode d, IEnumerable<string> keys, string where)
    {
        foreach (var k in keys) if (Data.Has(d, k) && !(Data.NumberOrNull(d, k) >= 0)) Say($"{where} '{k}' should be a number, 0 or more");
    }

    private void Config(JsonNode config)
    {
        Check(config, "config", "config");
        foreach (var section in new[] { "habits", "memory", "roles", "barks", "needs", "toying", "senses", "alert", "human", "mimic" }) if (Data.Has(config, section)) Check(config[section], section, section);

        foreach (var rule in Data.List(Data.Object(config, "habits"), "rules"))
        {
            string where = $"habit rule '{Data.Text(rule, "id")}'";
            Check(rule, "habitRule", where);
            if (Data.Text(rule, "id") == "" || Data.Text(rule, "category") == "") Say($"{where} needs an id and a category");
        }
        foreach (var rule in Data.List(config, "unlocks"))
        {
            string where = $"unlock '{Data.Text(rule, "id")}'";
            Check(rule, "unlockRule", where);
            if (Data.Text(rule, "id") == "" || Data.Object(rule, "all").Count + Data.Object(rule, "any").Count == 0) Say($"{where} needs an id and an 'all' or 'any' condition");
        }
        foreach (var (name, kind) in Data.Object(Data.Object(config, "memory"), "kinds")) Check(kind, "memoryKind", $"memory kind '{name}'");
        foreach (var slot in Data.List(Data.Object(config, "roles"), "slots"))
        {
            Check(slot, "roleSlot", $"role slot '{Data.Text(slot, "role")}'");
            if (Data.Text(slot, "role") == "") Say("a role slot needs a role");
        }

        var lines = Data.Object(Data.Object(config, "barks"), "lines");
        foreach (var (name, def) in lines)
        {
            Check(def, "barkLine", $"bark '{name}'");
            if (!Data.List(def, "lines").Any()) Say($"bark '{name}' has no lines");
            if (Data.Text(def, "reply") is var reply && reply != "" && !lines.ContainsKey(reply)) Say($"bark '{name}' replies with unknown event '{reply}'");
        }

        var needs = Data.Object(Data.Object(config, "needs"), "needs");
        foreach (var (name, need) in needs) Check(need, "need", $"need '{name}'");
        foreach (var (name, def) in Data.Object(Data.Object(config, "needs"), "activities"))
        {
            Check(def, "activity", $"activity '{name}'");
            if (!needs.ContainsKey(Data.Text(def, "need"))) Say($"activity '{name}' serves unknown need '{Data.Text(def, "need")}'");
        }

        Awareness(config);
        Agents(config);
        Human(config);
        Toying(Data.Object(config, "toying"));
    }

    private void Kinds(JsonObject senses, string where)
    {
        foreach (var (name, def) in senses)
        {
            Check(def, "sense", $"{where} '{name}'");
            Numbers(def, Fields["sense"], $"{where} '{name}'");
        }
    }

    private void Awareness(JsonNode config)
    {
        var senses = Data.Object(config, "senses");
        Numbers(senses, ["suspect", "lose", "hold", "decay", "stale"], "senses");
        foreach (var key in new[] { "suspect", "lose" }) if (Data.Number(senses, key) > 1) Say($"senses '{key}' should be at most 1");
        Kinds(Data.Object(senses, "kinds"), "sense");

        foreach (var (name, factors) in Data.Object(config, "conditions"))
            if (factors is JsonObject f) Numbers(f, f.Select(p => p.Key), $"condition '{name}'"); else Say($"condition '{name}' should be an object");

        if (!Data.Has(config, "alert")) return;
        var alert = Data.Object(config, "alert");
        var levels = Data.List(alert, "levels").ToList();
        Numbers(alert, ["hold", "decay"], "alert");
        if (Data.Has(alert, "from"))
        {
            Check(alert["from"], "alertFrom", "alert from");
            Numbers(alert["from"], Fields["alertFrom"], "alert from");
        }
        if (Data.NumberOrNull(levels.FirstOrDefault(), "at") != 0) Say("the first alert level should be 'at' 0");
        for (int i = 0; i < levels.Count; i++)
        {
            string where = $"alert level '{Data.Text(levels[i], "name")}'";
            Check(levels[i], "alertLevel", where);
            if (Data.Text(levels[i], "name") == "") Say("an alert level needs a name");
            if (i > 0 && !(Data.NumberOrNull(levels[i], "at") > Data.Number(levels[i - 1], "at"))) Say($"{where} should be 'at' more than the one before");
            var limits = Data.Object(levels[i], "limits");
            Numbers(limits, limits.Select(p => p.Key), $"{where} limits");
        }
    }

    private void Agents(JsonNode config)
    {
        var table = Traits.TableOf(Data.Object(config, "levels"));
        foreach (var (name, levels) in table)
            foreach (var (level, value) in (JsonObject)levels)
                if (double.IsNaN(Traits.ValueOf(table, name, value))) Say($"level '{name}' '{level}' should be a number{(name == "intelligence" ? " above 0" : ", 0 or more")}");
        HashSet<string> features = [.. Switches.Features, .. table.Select(p => p.Key)];
        void Off(JsonNode d, string where)
        {
            if (!Data.Has(d, "off")) return;
            if (d["off"] is not JsonArray off) { Say($"{where} 'off' should be a list of features"); return; }
            foreach (var f in off) if (Data.AsText(f) is not { } feature || !features.Contains(feature)) Say($"{where} 'off' has an unknown feature '{f}'");
        }
        Off(config, "config");
        foreach (var (id, node) in Data.Object(config, "types"))
        {
            if (node is not JsonObject type) { Say($"type '{id}' should be an object"); continue; }
            Off(type, $"type '{id}'");
            if (type.ContainsKey("human") && !Data.Object(Data.Object(config, "human"), "styles").ContainsKey(Data.Text(type, "human"))) Say($"type '{id}' has an unknown human style '{type["human"]}'");
            Kinds(Data.Object(type, "senses"), $"type '{id}' sense");
            foreach (var (key, value) in type)
            {
                if (!table.ContainsKey(key)) { if (!Fields["type"].Contains(key)) Say($"type '{id}' has an unknown field '{key}'"); }
                else if (double.IsNaN(Traits.ValueOf(table, key, value))) Say($"type '{id}' has an unknown {key} level '{value}'");
            }
        }
    }

    private void Range(JsonNode d, string where)
    {
        Numbers(d, ["min", "max"], where);
        if (!(Data.Number(d, "min") <= Data.NumberOrNull(d, "max"))) Say($"{where} needs 'min' no larger than 'max'");
    }

    private void Human(JsonNode config)
    {
        var human = Data.Object(config, "human");
        Numbers(human, ["turn"], "human");
        foreach (var (id, style) in Data.Object(human, "styles"))
        {
            string where = $"human style '{id}'";
            Check(style, "style", where);
            foreach (var part in Fields["style"]) if (Data.Has(style, part)) Check(style[part], part, $"{where} {part}");
            if (Data.Has(style, "reaction")) Range(style["reaction"], $"{where} reaction");
            if (Data.Has(style, "hesitation"))
            {
                Range(style["hesitation"], $"{where} hesitation");
                Numbers(style["hesitation"], ["chance"], $"{where} hesitation");
            }
            if (Data.Has(style, "aim"))
            {
                var aim = style["aim"];
                Numbers(aim, Fields["aim"], $"{where} aim");
                if (!Above(aim, "tolerance")) Say($"{where} aim needs 'tolerance' above 0");
                // More than this and corrections could keep missing instead of closing in
                if (Data.Number(aim, "overshoot") + Data.Number(aim, "scatter") > 0.5) Say($"{where} aim 'overshoot' plus 'scatter' should be at most 0.5");
            }
            if (Data.Has(style, "attention"))
            {
                foreach (var part in new[] { "focus", "lapse" })
                {
                    var range = Data.Object(style["attention"], part);
                    Range(range, $"{where} attention {part}");
                    if (!Above(range, "min")) Say($"{where} attention {part} needs 'min' above 0");
                }
                Numbers(style["attention"], ["left"], $"{where} attention");
            }
        }
        var mimic = Data.Object(config, "mimic");
        Numbers(mimic, ["play", "variety"], "mimic");
        foreach (var (name, scale) in Data.Object(mimic, "scale")) if (!(Data.Finite(scale) > 0)) Say($"mimic scale '{name}' should be above 0");
    }

    private void Toying(JsonObject toying)
    {
        Numbers(toying, ["aim", "gap", "gapSpread", "flight"], "toying");
        foreach (var kind in new[] { "watch", "miss", "wound", "mercy", "serious" })
        {
            if (!toying.ContainsKey(kind)) continue;
            Check(toying[kind], kind, $"toying {kind}");
            Numbers(toying[kind], Fields[kind], $"toying {kind}");
        }
        double? Of(string part, string key) => Data.NumberOrNull(Data.Object(toying, part), key);
        if ((toying.ContainsKey("miss") || toying.ContainsKey("wound")) && !Above(toying, "keep")) Say("toying needs 'keep' above 0: the health a shot must leave");
        if (toying.ContainsKey("watch") && !(Of("watch", "near") < Of("watch", "far"))) Say("toying watch needs 'near' smaller than 'far'");
        if (toying.ContainsKey("miss") && !(Of("miss", "min") > 0 && Of("miss", "min") <= Of("miss", "max"))) Say("toying miss needs 'min' above 0 and no larger than 'max'");
        if (toying.ContainsKey("mercy") && !(Of("mercy", "below") > 0 && Of("mercy", "rest") > 0)) Say("toying mercy needs 'below' and 'rest' above 0");
        if (toying.ContainsKey("serious") && !(Of("serious", "lasts") > 0 && (Of("serious", "bored") > 0 || Of("serious", "provoked") > 0))) Say("toying serious needs 'lasts', and 'bored' or 'provoked', above 0");
    }
}
