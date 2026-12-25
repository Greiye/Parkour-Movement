using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using AgentAi;
using Godot;

// Headless test of the enemy AI base: that it gives the same results as the JavaScript original, and knows nothing of this game or of Godot.
// Each file in conformance/ lists calls and what they must give. They run straight through, and again with a save and reload after every step.
// Run: godot --headless --path . res://tests/agent_ai_test.tscn   (-- --dir=/some/folder for other files than its own)
public partial class AgentAiTest : Node
{
    private const string Home = "res://addons/agent_ai";
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private int _failures;

    public override void _Ready()
    {
        string dir = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--dir="))?[6..] ?? ProjectSettings.GlobalizePath(Home + "/conformance");
        var files = Directory.GetFiles(dir, "*.json").Order(StringComparer.Ordinal).ToList();
        Check("There are conformance files", files.Count > 0, dir);
        foreach (var file in files)
        {
            var doc = JsonNode.Parse(File.ReadAllText(file));
            string name = Path.GetFileName(file);
            if (doc["steps"] != null) { Same(name, doc, false); Same(name + ", saved and reloaded after every step", doc, true); }
            if (doc["mistakes"] is JsonArray mistakes) Mistakes(name, mistakes);
        }
        Damaged();
        Pure();
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Same(string name, JsonNode doc, bool reload)
    {
        AgentGroup Build(uint seed)
        {
            var group = new AgentGroup(doc["config"].AsObject(), seed);
            if (doc["recordings"] is JsonArray recordings) group.Mimic.Load(recordings);
            return group;
        }
        var g = Build((uint)(int)doc["seed"]);
        int at = 0;
        string wrong = "";
        try
        {
            foreach (var step in doc["steps"].AsArray())
            {
                var got = Call(g, (string)step["call"], step["args"] as JsonArray);
                if (step.AsObject().ContainsKey("expect") && !Near(got, step["expect"]))
                {
                    wrong = $"step {at} {step["call"]} {step["args"]?.ToJsonString()}: got {got?.ToJsonString() ?? "null"}, expected {step["expect"]?.ToJsonString() ?? "null"}";
                    break;
                }
                at++;
                if (!reload) continue;
                string saved = g.ToJson().ToJsonString();
                g = Build(999);
                g.Restore(JsonNode.Parse(saved));
            }
        }
        catch (Exception e) { wrong = $"step {at}: {e}"; }
        Check(name, wrong == "", wrong == "" ? $"{at} steps" : wrong);
    }

    // "senses.report" is group.Senses.Report
    private static JsonNode Call(AgentGroup group, string call, JsonArray args)
    {
        object target = group;
        string[] path = call.Split('.');
        const BindingFlags any = BindingFlags.Public | BindingFlags.Instance | BindingFlags.IgnoreCase;
        if (path.Length > 1) target = typeof(AgentGroup).GetProperty(path[0], any).GetValue(group);
        var method = target.GetType().GetMethod(path[^1], any) ?? throw new MissingMethodException(call);
        var given = method.GetParameters().Select((p, i) => args != null && i < args.Count && args[i] != null
            ? p.ParameterType.IsAssignableTo(typeof(JsonNode)) ? args[i].DeepClone() : args[i].Deserialize(p.ParameterType, Web)
            : p.HasDefaultValue ? p.DefaultValue : null).ToArray();
        object result = method.Invoke(target, given);
        return result is IEnumerable<AiEvent> events ? new JsonArray(events.Select(e => e.ToJson()).ToArray<JsonNode>()) : JsonSerializer.SerializeToNode(result, Web);
    }

    private static bool Near(JsonNode a, JsonNode b) => (a, b) switch
    {
        (null, null) => true,
        (null, _) or (_, null) => false,
        (JsonObject x, JsonObject y) => x.Count == y.Count && x.All(p => y.TryGetPropertyValue(p.Key, out var other) && Near(p.Value, other)),
        (JsonArray x, JsonArray y) => x.Count == y.Count && x.Zip(y).All(p => Near(p.First, p.Second)),
        _ when a.GetValueKind() == JsonValueKind.Number && b.GetValueKind() == JsonValueKind.Number => Math.Abs(Number(a) - Number(b)) < 1e-6,
        _ => a.GetValueKind() == b.GetValueKind() && a.ToJsonString() == b.ToJsonString(),
    };

    private static double Number(JsonNode n) => double.Parse(n.ToJsonString(), CultureInfo.InvariantCulture);

    // Broken configs, and the words each one must be turned down with
    private void Mistakes(string name, JsonArray mistakes)
    {
        string wrong = "";
        int bad = 0;
        foreach (var m in mistakes)
        {
            var got = AgentGroup.Validate(m["config"]);
            var expected = m["errors"].AsArray().Select(e => (string)e).ToList();
            if (!got.SequenceEqual(expected)) { wrong += $"\n  got: {string.Join("; ", got)}\n  expected: {string.Join("; ", expected)}"; if (++bad > 6) break; }
        }
        Check($"{name}: {mistakes.Count} configs, the same mistakes named", wrong == "", wrong);
        bool refused = false;
        try { _ = new AgentGroup(new() { ["typo"] = 1 }); } catch (ArgumentException) { refused = true; }
        Check("A broken config is refused", refused);
    }

    // A save full of junk is ignored, not fatal
    private void Damaged()
    {
        string wrong = "";
        var config = JsonNode.Parse(Godot.FileAccess.GetFileAsString(Home + "/conformance/hunters.json"))["config"].AsObject();
        foreach (var junk in new[] { "null", "3", "\"x\"", "[]", "[1,null]", "{}", """{"r1":5}""", """{"r1":{"a":[]}}""", """{"agents":{"r1":{"p":{"level":"x","report":{"signals":3}}},"r2":5}}""",
            """{"agents":{"r1":{"regard":{"p":[]},"marks":1,"events":[3,{},null],"shot":{"at":1},"aim":{"goal":[1]},"channels":{"a":3}}},"subjects":{"p":{"flying":[1,{}]}}}""",
            """{"levels":{"r1":5},"running":[null,{"activity":"nope","members":["r1"]}],"replies":[null,{"at":"x"}],"used":{"hi":3},"last":5,"speakers":{"r1":1},"off":3,"points":"x","told":99}""" })
        {
            try
            {
                var g = new AgentGroup(config, 1);
                var bad = new JsonObject();
                foreach (var (part, _) in g.ToJson()) bad[part] = JsonNode.Parse(junk);
                g.Restore(bad);
                g.Restore(JsonNode.Parse(junk));
                g.AddAgent("r1", null, new() { ["type"] = "person" });
                g.Tick(1);
                g.Human.Aim("r1", [1, 2], g.Now);
                g.ToyWith("r1", "p", new() { Distance = 5, Clear = true, Health = 100 });
                g.EndSession();
                if (g.Memory.Regard("r1", "p") != 0 || g.Now != 1) wrong = junk;
            }
            catch (Exception e) { wrong = $"{junk}: {e}"; }
        }
        Check("Damaged saves are ignored", wrong == "", wrong);
    }

    // The base must stay usable in any game
    private void Pure()
    {
        string wrong = "";
        foreach (var file in Directory.GetFiles(ProjectSettings.GlobalizePath(Home), "*.cs"))
        {
            string code = Regex.Replace(File.ReadAllText(file), "//.*", "");
            if (Regex.Match(code, @"\bGodot\b|\bParkour\w*|\bDateTime\b|\bStopwatch\b|\bEnvironment\b|\bnew Random\b|Random\.Shared") is { Success: true } hit) wrong += $"{Path.GetFileName(file)} uses {hit.Value} ";
        }
        Check("Takes time and randomness as input, and knows neither Godot nor this game", wrong == "", wrong);
    }

    private void Check(string name, bool passed, string detail = "")
    {
        if (!passed) _failures++;
        GD.Print($"{(passed ? "PASS" : "FAIL")}  {name}{(detail == "" ? "" : $"  ({detail})")}");
    }
}
