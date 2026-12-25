using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace AgentAi;

// Barks: agents say what they are really doing. Placeholders are filled from facts the game passes in, and a line with a missing fact
// is never used, so an agent can't announce something that isn't true. A bark can be speech, a beep or an icon; that is up to the game.
//
// Config: { lines, globalGap, speakerGap, replyDelay } (seconds)
// Lines:  { event: { lines: [text], priority?, cooldown?, reply? } }
//   priority  a higher one may cut in before the gaps are over
//   cooldown  seconds before anyone announces the same event again
//   reply     event the responder answers with
public sealed class Barks
{
    private static readonly Regex Placeholder = new(@"\{([A-Za-z0-9_]+)\}", RegexOptions.Compiled);

    private sealed record Spoke(double T, double Priority);
    private sealed record Reply(double At, string Event, string Speaker, JsonObject Facts);

    private readonly JsonObject _table;
    private readonly double _globalGap, _speakerGap, _replyDelay;
    private readonly Rng _rng;
    private readonly OrderedDictionary<string, double> _eventTimes = new();
    private readonly OrderedDictionary<string, Spoke> _speakers = new();
    private readonly OrderedDictionary<string, List<string>> _used = new();
    private Spoke _last;
    private List<Reply> _replies = new();

    public Barks(JsonObject config = null, Rng rng = null) =>
        (_table, _globalGap, _speakerGap, _replyDelay, _rng) = (Data.Object(config, "lines"), Data.Number(config, "globalGap", 2.5), Data.Number(config, "speakerGap", 6), Data.Number(config, "replyDelay", 1.4), rng ?? new());

    // Ask to speak. Null if this isn't the moment or no line fits the facts. `responder` answers after a delay if there's a reply.
    public BarkEvent Request(string what, string speaker, JsonObject facts, double now, string responder = "")
    {
        if (_table[what] is not JsonObject def) return null;
        double priority = Data.Number(def, "priority");
        if (_eventTimes.TryGetValue(what, out double said) && now - said < Data.Number(def, "cooldown")) return null;
        bool TooSoon(Spoke last, double gap) => last != null && now - last.T < gap && priority <= last.Priority;
        if (TooSoon(_last, _globalGap) || TooSoon(_speakers.GetValueOrDefault(speaker), _speakerGap)) return null;
        var line = Speak(what, speaker, facts ?? Data.Empty, now);
        if (line != null && Data.Text(def, "reply") is var reply && reply != "" && !string.IsNullOrEmpty(responder) && responder != speaker)
        {
            var told = new JsonObject { ["speaker"] = speaker };
            foreach (var (name, fact) in facts ?? Data.Empty) told[name] = Data.Copy(fact);
            _replies.Add(new(now + _replyDelay, reply, responder, told));
        }
        return line;
    }

    // Replies whose time has come
    public List<BarkEvent> Due(double now)
    {
        if (_replies.Count == 0) return [];
        var ready = _replies.Where(r => r.At <= now).ToList();
        _replies = _replies.Where(r => r.At > now).ToList();
        return ready.Select(r => Speak(r.Event, r.Speaker, r.Facts, now)).Where(b => b != null).ToList();
    }

    internal IEnumerable<string> Waiting => _replies.Select(r => r.Speaker).Distinct().ToList();
    public void DropReplies(string speaker) => _replies.RemoveAll(r => r.Speaker == speaker);

    public void DropSpeaker(string speaker)
    {
        DropReplies(speaker);
        _speakers.Remove(speaker);
    }

    private static JsonNode Save(Spoke s) => s == null ? null : new JsonObject { ["t"] = Data.Num(s.T), ["priority"] = Data.Num(s.Priority) };

    public JsonObject ToJson() => new()
    {
        ["eventTimes"] = Data.Map(_eventTimes, t => Data.Num(t)),
        ["speakers"] = Data.Map(_speakers, Save),
        ["last"] = Save(_last),
        ["used"] = Data.Map(_used, Data.Array),
        ["replies"] = new JsonArray(_replies.Select(r => new JsonObject { ["at"] = Data.Num(r.At), ["event"] = r.Event, ["speaker"] = r.Speaker, ["facts"] = Data.Copy(r.Facts) }).ToArray<JsonNode>()),
    };

    public void Restore(JsonNode d)
    {
        static Spoke Load(JsonNode v) => v is JsonObject ? new(Data.Number(v, "t"), Data.Number(v, "priority")) : null;
        _eventTimes.Clear();
        _speakers.Clear();
        _used.Clear();
        foreach (var (k, _) in Data.Object(d, "eventTimes")) _eventTimes[k] = Data.Number(Data.Object(d, "eventTimes"), k);
        foreach (var (k, v) in Data.Object(d, "speakers")) if (Load(v) is { } spoke) _speakers[k] = spoke;
        foreach (var (k, _) in Data.Object(d, "used")) _used[k] = Data.Strings(Data.Object(d, "used"), k);
        _last = d is JsonObject o ? Load(o["last"]) : null;
        _replies = Data.List(d, "replies").Where(r => Data.Text(r, "event") != "" && Data.Text(r, "speaker") != "")
            .Select(r => new Reply(Data.Number(r, "at"), Data.Text(r, "event"), Data.Text(r, "speaker"), (JsonObject)Data.Copy(Data.Object(r, "facts")))).ToList();
    }

    private BarkEvent Speak(string what, string speaker, JsonObject facts, double now)
    {
        var def = Data.Object(_table, what);
        bool Known(string name) => facts[name] is { } fact && Data.AsText(fact) != "";
        var fits = Data.Strings(def, "lines").Where(l => Placeholder.Matches(l).All(m => Known(m.Groups[1].Value))).ToList();
        if (fits.Count == 0) return null;
        // Every line that fits is used once before any repeats
        var used = _used.GetValueOrDefault(what) ?? new();
        var fresh = fits.Where(l => !used.Contains(l)).ToList();
        if (fresh.Count == 0) (used, fresh) = (new(), fits);
        string picked = fresh[_rng.Int(fresh.Count)];
        _used[what] = [.. used, picked];
        _eventTimes[what] = now;
        double priority = Data.Number(def, "priority");
        _speakers[speaker] = _last = new(now, priority);
        return new(what, speaker, Placeholder.Replace(picked, m => Data.Say(facts[m.Groups[1].Value])), priority);
    }
}
