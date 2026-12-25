using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// A shared alert level: the group's answer grows with what its agents find.
//
// Config: { levels, from, hold, decay }
//   levels  [{ name, at, limits? }]  from calm to worst, `at` points each. The first is at 0. `limits` are role slot sizes,
//           { role: max }, and stay until a higher level changes them.
//   from    { investigate, hunt }  points added when an agent starts to investigate or hunt
//   hold    seconds of calm before it goes down (10). It never does while anyone hunts.
//   decay   points lost per second (0.5)
public sealed class Alert
{
    private readonly List<(string Name, double At, JsonObject Limits)> _levels;
    private readonly double _hold, _decay;
    private readonly Mind _mind;
    private double _points, _quiet;
    private int _told;

    internal JsonObject From { get; }

    public Alert(JsonObject config = null, Mind mind = null)
    {
        _levels = Data.List(config, "levels").Select(l => (Data.Text(l, "name"), Data.Number(l, "at"), Data.Object(l, "limits"))).ToList();
        if (_levels.Count == 0) _levels.Add(("", 0, Data.Empty));
        (From, _hold, _decay, _mind) = (Data.Object(config, "from"), Data.Number(config, "hold", 10), Data.Number(config, "decay", 0.5), mind ?? Mind.Neutral);
    }

    // Name the agent that caused it, if one did, so its switch counts
    public void Raise(double points, string agent = "")
    {
        if (!(points > 0) || !(agent != "" ? _mind.On("alert", agent) : _mind.Any("alert"))) return;
        (_points, _quiet) = (Math.Min(_levels[^1].At, _points + points), 0);
    }

    // An alarm: at least this level, at once
    public void RaiseTo(string name)
    {
        int level = _levels.FindIndex(l => l.Name == name);
        if (level < 0) throw new ArgumentException($"unknown alert level '{name}'");
        if (_mind.Any("alert")) (_points, _quiet) = (Math.Max(_points, _levels[level].At), 0);
    }

    // The change since the last tick, or null
    public AlertEvent Tick(double dt, bool hunting = false)
    {
        _points = Math.Max(0, _points - _decay * (hunting ? 0 : Senses.QuietPart(_quiet, dt, _hold)));
        _quiet = hunting ? 0 : _quiet + dt;
        int was = _told;
        _told = Index();
        return was == _told ? null : new(_levels[_told].Name, _levels[was].Name);
    }

    public string Level() => _levels[Index()].Name;

    // 0 for calm, up to the number of levels minus one
    public int Index() => _mind.Any("alert") ? Math.Max(0, _levels.FindLastIndex(l => _points >= l.At - 1e-9)) : 0;

    // Slot sizes for Roles.Assign(candidates, limits)
    public Dictionary<string, double> Limits()
    {
        var limits = new Dictionary<string, double>();
        foreach (var level in _levels.Take(Index() + 1)) foreach (var (role, _) in level.Limits) limits[role] = Data.Number(level.Limits, role);
        return limits;
    }

    public JsonObject ToJson() => new() { ["points"] = Data.Num(_points), ["quiet"] = Data.Num(_quiet), ["told"] = (double)_told };

    public void Restore(JsonNode d) =>
        (_points, _quiet, _told) = (Data.Clamp(Data.Number(d, "points"), 0, _levels[^1].At), Data.Number(d, "quiet"), (int)Data.Clamp(Math.Truncate(Data.Number(d, "told")), 0, _levels.Count - 1));
}
