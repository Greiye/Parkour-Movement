using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;

namespace AgentAi;

// A place to put a near miss. `Damage` is what stepping into it would cost. Leave it out if harmless.
public sealed record Spot(double Clearance = double.NaN, double? Damage = null);
// A body part it can hit from here. `Damage` is the worst case, with spread, bleeding and whatever is next to it.
public sealed record Zone(double Damage = double.NaN);

public sealed record ToyView
{
    public double Distance { get; init; } = double.NaN;
    public bool Clear { get; init; }                        // does the agent have a clear shot
    public bool Seen { get; init; }                         // does the subject see it
    public double Health { get; init; } = double.NaN;       // the subject's, right now
    public Dictionary<string, Spot> Spots { get; init; } = new();
    public Dictionary<string, Zone> Zones { get; init; } = new();
    public bool Steady { get; init; } = true;               // false while the weapon isn't on target yet
}

// Kind: "miss" or "wound". At: the spot or zone. State: "aim" or "fire", and "fire" comes once per shot.
public sealed record ToyShot(string Kind, string At, string State);

// Mood: "toy", "mercy", or "serious": the game is over, use your real attack. "off" when toying is switched off for this agent.
// Move: "closer", "back", "hold", "look" (find a clear view) or "hide".
public sealed record ToyPlan(string Mood, string Move, ToyShot Shot);

// Toying: an agent that could win, but plays with its target instead. It watches from afar, shoots close by without hitting, and wounds
// a chosen body part without killing.
//
// Config (leave a section out to switch that behavior off):
//   keep       health the target is always left with. Needed for `miss` and `wound`.
//   watch      { near, far, glimpse?, hide? }  stay between near and far. After being seen for `glimpse` seconds, slip away for `hide`
//              seconds (5).
//   miss       { min, max }  how close a near miss passes to the body, at least and at most
//   wound      { after }     how many near misses come before a wound (2)
//   mercy      { below, rest }  back off for `rest` seconds when health drops under `below`
//   serious    { bored?, provoked?, lasts }  stop playing for `lasts` seconds, after `bored` seconds of toying or `provoked` calls to
//              Provoke()
//   aim        seconds of visible aiming before a shot (1): this is what makes it look meant
//   gap        seconds between shots at one target, whoever fires (6)
//   gapSpread  up to this many extra seconds, at random (0)
//   flight     seconds until the target's health surely shows a hit (2)
//
// The base never fires a shot that could leave the target below `keep`, judged by the damage the game reports. Missing or broken
// numbers count as unsafe.
public sealed class Toying
{
    private sealed record Shot(string Kind, string At, double Start, double Gap);
    private sealed record Rules(JsonObject Watch, JsonObject Miss, JsonObject Wound, JsonObject Mercy, JsonObject Serious);

    private sealed class Agent
    {
        public string Subject;
        public double? SeenFrom, HideUntil;
        public Shot Shot;
    }

    // What all agents toying with it share
    private sealed class Subject
    {
        public double Next;                                     // earliest time for the next shot
        public double Misses;                                   // since the last wound
        public string LastSpot = "", LastZone = "";
        public List<(double Damage, double Until)> Flying = new();     // shots its health may not show yet
        public double Pressure;                                 // 1 makes them serious
        public double? Last, RestUntil, SeriousUntil;
        public bool Spared;
    }

    private readonly Mind _mind;
    private readonly Rng _rng;
    private readonly Rules _all;
    private readonly double _keep, _aim, _gap, _gapSpread, _flight;
    private readonly OrderedDictionary<string, Agent> _agents = new();
    private readonly OrderedDictionary<string, Subject> _subjects = new();

    public Toying(JsonObject config = null, Rng rng = null, Mind mind = null)
    {
        (_mind, _rng) = (mind ?? Mind.Neutral, rng ?? new());
        JsonObject Section(string key) => Data.Has(config, key) ? Data.Object(config, key) : null;
        _all = new(Section("watch"), Section("miss"), Section("wound"), Section("mercy"), Section("serious"));
        (_keep, _aim, _gap, _gapSpread, _flight) = (Data.Number(config, "keep", double.PositiveInfinity), Data.Number(config, "aim", 1), Data.Number(config, "gap", 6), Data.Number(config, "gapSpread"), Data.Number(config, "flight", 2));
    }

    // What this agent does now. Call it every update while it toys with the subject.
    public ToyPlan Update(string agent, string subject, ToyView view, double now)
    {
        if (!_mind.On("toying", agent))
        {
            Stop(agent);
            return new("off", "hold", null);
        }
        var rules = RulesFor(agent);
        if (_agents.GetValueOrDefault(agent) is not { } me || me.Subject != subject) _agents[agent] = me = new() { Subject = subject };
        var them = Them(subject);
        string mood = MoodFor(rules, them, view, now);
        if (mood != "toy") me.Shot = null;
        if (mood == "serious") return new(mood, "closer", null);
        bool hiding = Hiding(rules, me, view, now);
        var shot = mood == "toy" && !hiding ? Shoot(rules, me, them, view, now) : null;
        return new(mood, MoveFor(rules, view, hiding, mood == "mercy"), shot);
    }

    // The subject fought back: hit an agent, broke its toy, talked back
    public void Provoke(string subject, double amount = 1)
    {
        double needed = Data.Number(_all.Serious, "provoked");
        if (needed > 0) Them(subject).Pressure += amount / needed;
    }

    // The agent does something else now, so it lowers its weapon
    public void Stop(string agent) => _agents.Remove(agent);

    public JsonObject ToJson() => new()
    {
        ["agents"] = Data.Map(_agents, a => new JsonObject
        {
            ["subject"] = a.Subject, ["seenFrom"] = Data.Num(a.SeenFrom), ["hideUntil"] = Data.Num(a.HideUntil),
            ["shot"] = a.Shot == null ? null : new JsonObject { ["kind"] = a.Shot.Kind, ["at"] = a.Shot.At, ["start"] = Data.Num(a.Shot.Start), ["gap"] = Data.Num(a.Shot.Gap) },
        }),
        ["subjects"] = Data.Map(_subjects, s => new JsonObject
        {
            ["next"] = Data.Num(s.Next), ["misses"] = Data.Num(s.Misses), ["lastSpot"] = s.LastSpot, ["lastZone"] = s.LastZone,
            ["flying"] = new JsonArray(s.Flying.Select(f => new JsonObject { ["damage"] = Data.Num(f.Damage), ["until"] = Data.Num(f.Until) }).ToArray<JsonNode>()),
            ["pressure"] = Data.Num(s.Pressure), ["last"] = Data.Num(s.Last), ["spared"] = s.Spared, ["restUntil"] = Data.Num(s.RestUntil), ["seriousUntil"] = Data.Num(s.SeriousUntil),
        }),
    };

    public void Restore(JsonNode d)
    {
        _agents.Clear();
        _subjects.Clear();
        var agents = Data.Object(d, "agents");
        foreach (var (id, _) in agents)
        {
            var saved = Data.Object(agents, id);
            var shot = Data.Object(saved, "shot");
            bool aiming = Data.Text(shot, "at") != "" && Data.Text(shot, "kind") is "miss" or "wound";
            _agents[id] = new()
            {
                Subject = Data.Text(saved, "subject"), SeenFrom = Data.NumberOrNull(saved, "seenFrom"), HideUntil = Data.NumberOrNull(saved, "hideUntil"),
                Shot = aiming ? new(Data.Text(shot, "kind"), Data.Text(shot, "at"), Data.Number(shot, "start"), Data.Number(shot, "gap")) : null,
            };
        }
        var subjects = Data.Object(d, "subjects");
        foreach (var (id, _) in subjects)
        {
            var saved = Data.Object(subjects, id);
            _subjects[id] = new()
            {
                Next = Data.Number(saved, "next"), Misses = Data.Number(saved, "misses"), Pressure = Data.Number(saved, "pressure"),
                Last = Data.NumberOrNull(saved, "last"), RestUntil = Data.NumberOrNull(saved, "restUntil"), SeriousUntil = Data.NumberOrNull(saved, "seriousUntil"),
                LastSpot = Data.Text(saved, "lastSpot"), LastZone = Data.Text(saved, "lastZone"), Spared = Data.True(saved, "spared"),
                Flying = Data.List(saved, "flying").Where(f => Data.NumberOrNull(f, "damage") != null && Data.NumberOrNull(f, "until") != null).Select(f => (Data.Number(f, "damage"), Data.Number(f, "until"))).ToList(),
            };
        }
    }

    // The behaviors this agent has switched on
    private Rules RulesFor(string agent)
    {
        JsonObject Pick(JsonObject section, string key) => section != null && _mind.On(key, agent) ? section : null;
        return new(Pick(_all.Watch, "toying.watch"), Pick(_all.Miss, "toying.miss"), Pick(_all.Wound, "toying.wound"), Pick(_all.Mercy, "toying.mercy"), Pick(_all.Serious, "toying.serious"));
    }

    private Subject Them(string id)
    {
        if (!_subjects.TryGetValue(id, out var s)) _subjects[id] = s = new();
        return s;
    }

    private static string MoodFor(Rules rules, Subject s, ToyView view, double now)
    {
        // A break in the toying counts for a second at most, so boredom needs actual play
        double passed = s.Last is { } last ? Math.Min(1, Math.Max(0, now - last)) : 0;
        s.Last = now;
        if (rules.Serious != null && s.SeriousUntil != null)
        {
            if (now < s.SeriousUntil) return "serious";
            (s.SeriousUntil, s.Pressure) = (null, 0);
        }
        if (rules.Mercy != null)
        {
            bool weak = view.Health < Data.Number(rules.Mercy, "below");
            if (weak && !s.Spared) s.RestUntil = now + Data.Number(rules.Mercy, "rest");
            s.Spared = weak;
        }
        bool resting = rules.Mercy != null && now < s.RestUntil;
        if (rules.Serious != null)
        {
            double bored = Data.Number(rules.Serious, "bored");
            if (bored > 0 && !resting) s.Pressure += passed / bored;
            if (s.Pressure >= 1 - 1e-9)
            {
                s.SeriousUntil = now + Data.Number(rules.Serious, "lasts");
                return "serious";
            }
        }
        return resting ? "mercy" : "toy";
    }

    private static bool Hiding(Rules rules, Agent me, ToyView view, double now)
    {
        if (me.HideUntil != null)
        {
            if (rules.Watch != null && now < me.HideUntil) return true;
            (me.HideUntil, me.SeenFrom) = (null, null);
        }
        if (!view.Seen) me.SeenFrom = null; else me.SeenFrom ??= now;
        if (!view.Seen || me.Shot != null || now - me.SeenFrom < Data.Number(rules.Watch, "glimpse", double.PositiveInfinity)) return false;
        me.HideUntil = now + Data.Number(rules.Watch, "hide", 5);
        return true;
    }

    private static string MoveFor(Rules rules, ToyView view, bool hiding, bool merciful)
    {
        if (rules.Watch != null && view.Distance < Data.Number(rules.Watch, merciful ? "far" : "near", double.NaN)) return "back";
        if (hiding) return "hide";
        if (rules.Watch != null && view.Distance > Data.Number(rules.Watch, "far", double.NaN)) return "closer";
        return view.Clear ? "hold" : "look";
    }

    private ToyShot Shoot(Rules rules, Agent me, Subject them, ToyView view, double now)
    {
        them.Flying.RemoveAll(f => !(now < f.Until));
        if (me.Shot == null)
        {
            if (!view.Clear || now < them.Next || Pick(rules, them, view) is not { } pick) return null;
            me.Shot = new(pick.Kind, pick.At, now, _gap + _gapSpread * _rng.Int(1001) / 1000);
            them.Next = now + _aim + me.Shot.Gap;
        }
        var (kind, at, start, gap) = me.Shot;
        bool offered = kind == "miss" ? view.Spots.ContainsKey(at) : view.Zones.ContainsKey(at);
        if (!view.Clear || !offered) { me.Shot = null; return null; }
        if (now - start < _aim) return new(kind, at, "aim");
        them.Next = Math.Max(them.Next, now + gap);      // it is still this agent's turn
        if (!view.Steady) return new(kind, at, "aim");
        me.Shot = null;
        // Look again at the last moment: the target may have moved or been hurt meanwhile
        if (!Options(rules, kind, them, view).Contains(at)) return null;
        double damage = DamageOf(kind, view, at);
        if (damage > 0) them.Flying.Add((damage, now + _flight));
        if (kind == "miss") { them.Misses++; them.LastSpot = at; }
        else { them.Misses = 0; them.LastZone = at; }
        return new(kind, at, "fire");
    }

    private (string Kind, string At)? Pick(Rules rules, Subject them, ToyView view)
    {
        static List<string> Fresh(List<string> options, string last) => options.Count > 1 ? options.Where(o => o != last).ToList() : options;
        if (rules.Wound != null && (rules.Miss == null || them.Misses >= Data.Number(rules.Wound, "after", 2)))
        {
            var zones = Fresh(Options(rules, "wound", them, view), them.LastZone);
            if (zones.Count > 0) return ("wound", zones[_rng.Int(zones.Count)]);
        }
        var spots = Fresh(Options(rules, "miss", them, view), them.LastSpot);
        return spots.Count == 0 ? null : ("miss", spots[0]);
    }

    // Safe zones by name, or safe spots with the closest first
    private List<string> Options(Rules rules, string kind, Subject them, ToyView view)
    {
        if ((kind == "miss" ? rules.Miss : rules.Wound) == null) return [];
        double inFlight = them.Flying.Sum(f => f.Damage);
        bool Safe(string at) => DamageOf(kind, view, at) is var damage && (damage == 0 || (damage > 0 && view.Health - inFlight - damage >= _keep));
        if (kind == "wound") return view.Zones.Keys.Where(Safe).Order(StringComparer.Ordinal).ToList();
        double Clearance(string at) => view.Spots[at]?.Clearance ?? double.NaN;
        return view.Spots.Keys.Where(at => Clearance(at) >= Data.Number(rules.Miss, "min", double.NaN) && Clearance(at) <= Data.Number(rules.Miss, "max", double.NaN) && Safe(at))
            .OrderBy(Clearance).ThenBy(at => at, StringComparer.Ordinal).ToList();
    }

    // NaN, which fails every comparison, when the game's number is missing or broken
    private static double DamageOf(string kind, ToyView view, string at)
    {
        double damage = kind == "miss" ? view.Spots.GetValueOrDefault(at)?.Damage ?? 0 : view.Zones.GetValueOrDefault(at)?.Damage ?? double.NaN;
        return double.IsFinite(damage) ? damage : double.NaN;
    }
}
