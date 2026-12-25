using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// Plain facts about one agent, for an LLM prompt or a debug view
public sealed record Snapshot(string Role, string Doing, double Regard, List<string> Marks, List<string> Remembers);

// A group of agents that share a mind: every behavior behind one object. Config, inputs, outputs and saved state are plain data, so any
// game can drive it.
//
// Each update: call Tick(dt), then handle TakeEvents(). For everything else use the parts directly.
public sealed class AgentGroup
{
    private sealed class Minds(AgentGroup group) : Mind
    {
        public override bool On(string feature, string agent = "") => group.Switches.IsOn(feature, agent);
        public override bool Any(string feature) => group.Switches.IsOnForAny(feature);
        public override double Level(string agent, string name) => group.Traits.Value(agent, name);
        // A wandering mind dulls the senses, but not the hands
        public override double Factor(string agent, string sense) => group.Conditions.Factor(agent, sense) * group.Human.Attention(agent);
        public override JsonObject Type(string agent) => group.Traits.Type(agent);
    }

    public Switches Switches { get; }
    public Traits Traits { get; }
    public Conditions Conditions { get; }
    public Senses Senses { get; }
    public Alert Alert { get; }
    public Habits Habits { get; }
    public Unlocks Unlocks { get; }
    public Memory Memory { get; }
    public Roles Roles { get; }
    public Barks Barks { get; }
    public Needs Needs { get; }
    public Toying Toying { get; }
    public Human Human { get; }
    public Mimic Mimic { get; }
    public double Now { get; private set; }

    private readonly Rng _rng;
    private List<string> _members = new();
    private List<AiEvent> _events = new();

    public static List<string> Validate(JsonNode config) => Validator.Validate(config);

    public AgentGroup(JsonObject config = null, uint seed = 0)
    {
        config = (JsonObject)Data.Copy(config) ?? new();
        var errors = Validate(config);
        if (errors.Count > 0) throw new ArgumentException($"agent-ai config:\n  {string.Join("\n  ", errors)}");
        JsonObject Of(string part) => Data.Object(config, part);
        var mind = new Minds(this);
        _rng = new(seed);
        Switches = new(Data.Strings(config, "off"), Of("levels").Select(p => p.Key));
        Traits = new(config, mind);
        Conditions = new(Of("conditions"), mind);
        Senses = new(Of("senses"), mind);
        Alert = new(Of("alert"), mind);
        Habits = new(Of("habits"), mind);
        Unlocks = new(Data.List(config, "unlocks"), mind);
        Memory = new(Of("memory"), mind);
        Roles = new(Of("roles"), mind);
        Barks = new(Of("barks"), _rng);
        Needs = new(Of("needs"), mind);
        Toying = new(Of("toying"), _rng, mind);
        Human = new(Of("human"), _rng, mind);
        Mimic = new(Of("mimic"), _rng, mind);
    }

    // `startNeeds`: { need: 0 to 1 }. Stagger these so a group doesn't act in step. `options`: { type?, sight?, hearing?,
    // intelligence? }, see Traits.
    public void AddAgent(string id, JsonObject startNeeds = null, JsonObject options = null)
    {
        if (_members.Contains(id)) return;
        Traits.AddAgent(id, options);
        foreach (var feature in Data.Strings(Traits.Type(id), "off")) Switches.Set(feature, false, id);
        _members.Add(id);
        Needs.AddAgent(id, startNeeds);
    }

    // Out for now. Its memory stays; call Memory.Forget(id) if it is gone for good.
    public void RemoveAgent(string id)
    {
        _members.Remove(id);
        Needs.RemoveAgent(id);
        Roles.Release(id);
        Barks.DropSpeaker(id);
        Toying.Stop(id);
        Human.RemoveAgent(id);
        Mimic.RemoveAgent(id);
        Senses.RemoveAgent(id);
        Conditions.RemoveAgent(id);
        Traits.RemoveAgent(id);
        Switches.RemoveAgent(id);
    }

    public List<string> Agents() => [.. _members];

    // Advance time by dt seconds. Any rate works, including a slower one for distant groups.
    public void Tick(double dt)
    {
        Now += dt;
        Needs.Tick(dt);
        Conditions.Tick(Now);
        Human.Tick(Now, _members);
        foreach (var change in Senses.Tick(dt, Now))
        {
            _events.Add(change);
            if (Senses.Rank(change.State) > Senses.Rank(change.Was)) Alert.Raise(Data.Number(Alert.From, change.State), change.Agent);
        }
        if (Alert.Tick(dt, Senses.AnyHunting()) is { } alert) _events.Add(alert);
        foreach (var agent in Barks.Waiting) if (!Switches.IsOn("barks", agent)) Barks.DropReplies(agent);
        _events.AddRange(Barks.Due(Now));
    }

    public List<AiEvent> TakeEvents()
    {
        var taken = _events;
        _events = new();
        return taken;
    }

    // Try to say something. Returns whether the line was accepted.
    public bool Say(string what, string speaker, JsonObject facts = null, string responder = "")
    {
        if (!_members.Contains(speaker) || !Switches.IsOn("barks", speaker)) return false;
        var line = Barks.Request(what, speaker, facts, Now, _members.Contains(responder) ? responder : "");
        if (line != null) _events.Add(line);
        return line != null;
    }

    public void BumpFact(string name, double amount = 1) => _events.AddRange(Unlocks.Bump(name, amount).Select(id => new UnlockEvent(id)));
    public void Remember(string agent, string subject, string kind, JsonObject detail = null) => Memory.Remember(agent, subject, kind, Now, detail);

    // What an agent that plays with its target does now
    public ToyPlan ToyWith(string agent, string subject, ToyView view) =>
        Toying.Update(agent, subject, Conditions.Factor(agent, "aim") > 0 ? view : view with { Spots = new(), Zones = new() }, Now);

    // Does this agent fall for a trick? `quality` is how convincing it is, 0 to 1: the chance for an agent of normal intelligence. Ask
    // once per trick, not every update.
    public bool IsFooled(string agent, double quality) => _rng.Int(1000) / 1000.0 < quality / Traits.Value(agent, "intelligence");

    public Snapshot Snapshot(string agent, string subject) =>
        new(Roles.RoleOf(agent), Needs.Current(agent), Data.Round(Memory.Regard(agent, subject)), Memory.Marks(agent), Memory.Recall(agent, subject).Take(3).Select(e => e.Kind).ToList());

    // Close a session (a night, a mission, a day) before saving LongTerm()
    public void EndSession()
    {
        Habits.EndSession();
        Memory.EndSession();
    }

    // What outlives a session: what was learned about subjects, and who did what to whom
    public JsonObject LongTerm() => new() { ["habits"] = Habits.ToJson(), ["memory"] = Memory.ToJson() };

    public void LoadLongTerm(JsonNode d)
    {
        Habits.Restore(Data.Object(d, "habits"));
        Memory.Restore(Data.Object(d, "memory"));
    }

    // Complete state: a save, a replay keyframe or a host handover. The same shape as the JavaScript original's.
    public JsonObject ToJson()
    {
        var d = LongTerm();
        d["unlocks"] = Unlocks.ToJson();
        d["roles"] = Roles.ToJson();
        d["barks"] = Barks.ToJson();
        d["needs"] = Needs.ToJson();
        d["toying"] = Toying.ToJson();
        d["switches"] = Switches.ToJson();
        d["traits"] = Traits.ToJson();
        d["conditions"] = Conditions.ToJson();
        d["senses"] = Senses.ToJson();
        d["alert"] = Alert.ToJson();
        d["human"] = Human.ToJson();
        d["mimic"] = Mimic.ToJson();
        d["rng"] = _rng.ToJson();
        d["now"] = Now;
        d["agents"] = Data.Array(_members);
        d["events"] = new JsonArray(_events.Select(e => e.ToJson()).ToArray<JsonNode>());
        return d;
    }

    // Load ToJson() output into a group built with the same config
    public void Restore(JsonNode d)
    {
        LoadLongTerm(d);
        Switches.Restore(Data.Object(d, "switches"));
        Traits.Restore(Data.Object(d, "traits"));
        Conditions.Restore(Data.Object(d, "conditions"));
        Senses.Restore(Data.Object(d, "senses"));
        Alert.Restore(Data.Object(d, "alert"));
        Unlocks.Restore(Data.Object(d, "unlocks"));
        Roles.Restore(Data.Object(d, "roles"));
        Barks.Restore(Data.Object(d, "barks"));
        Needs.Restore(Data.Object(d, "needs"));
        Toying.Restore(Data.Object(d, "toying"));
        Human.Restore(Data.Object(d, "human"));
        Mimic.Restore(Data.Object(d, "mimic"));
        _rng.Restore(Data.Object(d, "rng"));
        Now = Data.Number(d, "now");
        _members = Data.Strings(d, "agents").Distinct().ToList();
        foreach (var id in _members) if (!Needs.Knows(id)) Needs.AddAgent(id);
        _events = Data.List(d, "events").Select(AiEvent.From).Where(e => e != null).ToList();
    }
}
