using System.Collections.Generic;
using System.Linq;
using System.Text.Json.Nodes;
using AgentAi;
using Godot;

namespace ParkourClasses;

// What a squad knows and learns: joins the reusable AI base (addons/agent_ai) to these enemies. It turns what goes on here into the plain
// signals the base takes, and what the base makes of them into answers for EnemyBrain. The base decides who notices what, which blow
// someone relies on and who bears a grudge. The brain keeps moving and fighting, and the squad keeps the turns.
public sealed class EnemyMind
{
    // Senses in certainty a second, blows by their clip, regard from -100 to 100. addons/agent_ai says what each one means.
    private const string Config = """
        {
          "senses": {
            "suspect": 0.25, "hold": 2, "decay": 0.2, "stale": 0.3,
            "kinds": { "sight": { "gain": 5 }, "hearing": { "gain": 1.2, "max": 0.6 }, "touch": { "gain": 100 } }
          },
          "conditions": { "dazed": { "sight": 0.4, "hearing": 0.4 } },
          "alert": { "from": { "hunt": 1 }, "hold": 12, "decay": 1, "levels": [{ "name": "calm", "at": 0 }, { "name": "wary", "at": 1 }] },
          "habits": { "decay": 0.5, "rules": [{ "id": "read", "category": "blow", "minCount": 5, "minShare": 0.5 }] },
          "memory": { "decay": 0.8, "kinds": { "hurtMe": { "regard": -12 } } },
          "barks": {
            "lines": {
              "heard": { "lines": ["What was that?", "Someone there?", "I heard something."], "cooldown": 6 },
              "spotted": { "lines": ["There!", "Over there!", "I see you."], "priority": 2, "cooldown": 4 },
              "lost": { "lines": ["Where did they go?", "Lost them."], "priority": 1, "cooldown": 6 },
              "read": { "lines": ["That one again.", "I know that one."], "cooldown": 10 }
            }
          },
          "types": {
            "Ranger": { "sight": "sharp" }, "Gunslinger": { "sight": "sharp" },
            "Rogue": { "hearing": "sharp", "intelligence": "clever" }, "Trapper": { "hearing": "sharp" },
            "Duelist": { "intelligence": "clever" }, "Wizard": { "intelligence": "clever" },
            "Brawler": { "intelligence": "dim" }
          }
        }
        """;

    private const float Every = 0.1f, Earshot = 9f, Quiet = 2.6f, Loud = 6f;      // seconds; metres; m/s of footsteps that nobody hears, and that everyone does
    private const float Read = 1.6f, Grudge = 25f, Shown = 2f;      // how much likelier to stop a blow it knows; regard for each metre nearer a foe seems; seconds a line stays up
    private static readonly JsonObject Parsed = (JsonObject)JsonNode.Parse(Config);

    public AgentGroup Group { get; } = new(Parsed, GD.Randi());     // its Switches turn any part off, for all of them or for one

    private readonly EnemySquad _squad;
    private readonly Dictionary<EnemyBrain, string> _ids = new();
    private readonly Dictionary<string, Combatant> _subjects = new();
    private readonly Dictionary<string, (string Text, double Until)> _said = new();
    private readonly Dictionary<string, (string Blow, double At)> _blows = new();
    private readonly Dictionary<string, double> _signals = new();
    private float _due;
    private int _count;

    public EnemyMind(EnemySquad squad) => _squad = squad;

    public string IdOf(EnemyBrain brain)
    {
        if (_ids.TryGetValue(brain, out var id)) return id;
        _ids[brain] = id = $"e{++_count}";
        string kind = brain.Kind;
        Group.AddAgent(id, null, ((JsonObject)Parsed["types"]).ContainsKey(kind) ? new() { ["type"] = kind } : null);
        return id;
    }

    // Each foe under a name of its own
    private string IdOf(Combatant foe)
    {
        string id = foe.GetInstanceId().ToString();
        _subjects[id] = foe;
        return id;
    }

    // Once a frame for the squad
    public void Tick(float dt)
    {
        if ((_due += dt) < Every) return;
        Group.Tick(_due);
        _due = 0f;
        foreach (var gone in _ids.Keys.Where(b => !_squad.Brains.Contains(b)).ToList())
        {
            Group.RemoveAgent(_ids[gone]);
            Group.Memory.Forget(_ids[gone]);
            _ids.Remove(gone);
        }
        foreach (var (id, _) in _subjects.Where(p => !GodotObject.IsInstanceValid(p.Value)).ToList())
        {
            _subjects.Remove(id);
            _blows.Remove(id);
            Group.Senses.ForgetSubject(id);
        }
        foreach (var e in Group.TakeEvents())
            switch (e)
            {
                case BarkEvent bark: _said[bark.Speaker] = (bark.Text, Group.Now + Shown); break;
                case SenseEvent { State: Senses.Investigate, Was: Senses.Idle } sense: Group.Say("heard", sense.Agent); break;
                case AlertEvent { Level: "calm" }: Group.EndSession(); break;       // the fight is over: what was learned fades
            }
    }

    // How strongly this foe reaches it. Report every foe within reach on each look, seen or not
    public void Sense(EnemyBrain brain, Combatant foe, bool seen, float far)
    {
        float quick = 0.25f / Mathf.Max(_squad.Tuning.Reaction, 0.02f) * (Group.Alert.Index() > 0 ? 1.5f : 1f);      // on edge after a fight
        float pace = (foe.Body.Velocity with { Y = 0f }).Length();
        float steps = foe.Hidden ? 0f : Mathf.Clamp((pace - Quiet) / (Loud - Quiet), 0f, 1f) * Mathf.Max(0f, 1f - far / Earshot);
        _signals.Clear();
        if (seen) _signals["sight"] = Mathf.Max(0.3f, 1f - far / _squad.Tuning.Sight * 0.75f) * quick;
        if (steps > 0f) _signals["hearing"] = steps;
        Vector3 at = foe.Body.GlobalPosition;
        Group.Senses.Report(IdOf(brain), IdOf(foe), _signals, new JsonObject { ["x"] = at.X, ["y"] = at.Y, ["z"] = at.Z }, Group.Now);
    }

    // Wakes up slowly: what a daze does to eyes and ears
    public void Daze(EnemyBrain brain, float seconds) => Group.Conditions.Apply(IdOf(brain), "dazed", Group.Now, seconds);

    // Whom it is sure of, if anyone
    public Combatant Sure(EnemyBrain brain) => Group.Senses.Target(IdOf(brain)) is { State: Senses.Hunt } t ? _subjects.GetValueOrDefault(t.Subject) : null;

    // Where it thinks something is, when it isn't sure
    public Vector3? Suspects(EnemyBrain brain) => Group.Senses.Target(IdOf(brain)) is { State: Senses.Investigate, Place: JsonObject p } ? new Vector3((float)(double)p["x"], (float)(double)p["y"], (float)(double)p["z"]) : null;

    // Nothing there after all
    public void Dismiss(EnemyBrain brain) { if (Group.Senses.Target(IdOf(brain)) is { } t) Group.Senses.Dismiss(IdOf(brain), t.Subject); }

    public void Noticed(EnemyBrain brain, Combatant foe)
    {
        Group.Senses.Notice(IdOf(brain), IdOf(foe), "touch", 1);
        Group.Say("spotted", IdOf(brain));
    }

    public void Lost(EnemyBrain brain, Combatant foe, bool escaped)
    {
        if (GodotObject.IsInstanceValid(foe)) Group.Senses.Dismiss(IdOf(brain), IdOf(foe));
        if (escaped) Group.Say("lost", IdOf(brain));
    }

    public void HurtBy(EnemyBrain brain, Combatant foe) => Group.Remember(IdOf(brain), IdOf(foe), "hurtMe");

    // How many metres nearer someone it resents seems, when it could turn on another
    public float Pull(EnemyBrain brain, Combatant foe) => Mathf.Max(0f, -(float)Group.Memory.Regard(IdOf(brain), IdOf(foe)) / Grudge);

    private static Strike StrikeOf(Combatant foe) => foe.Body.GetChildren().OfType<Striker>().FirstOrDefault(s => s.Fighter == foe)?.Current;

    // A name for the blow on its way. Of a sword's it is the side it comes from
    public static string BlowOf(Combatant foe) => StrikeOf(foe) is { } strike ? $"{strike.Clip ?? "hand"} {(strike.Left ? "left" : "right")} {strike.Range:0.0}"
        : foe.Sword is { Drawn: true, Spot: var at } ? at.Length() < 0.35f ? "thrust" : $"cut {Mathf.RoundToInt(at.Angle() / (Mathf.Pi * 0.25f))}" : "";

    // A blow is on its way. Returns how much likelier than usual it is to be stopped: more once this foe has leaned on it for a while
    public float Reads(EnemyBrain brain, Combatant foe)
    {
        string subject = IdOf(foe);
        if (StrikeOf(foe) == null) return 1f;     // a steered blade has no set blows to learn
        string blow = BlowOf(foe);
        // Once for each blow, however many see it
        if (_blows.GetValueOrDefault(subject) is var last && (last.Blow != blow || Group.Now - last.At > 0.25)) Group.Habits.Record(subject, "blow", blow);
        _blows[subject] = (blow, Group.Now);
        if (Group.Habits.CounterKey(subject, "read", IdOf(brain)) != blow) return 1f;
        Group.Say("read", IdOf(brain));
        return Read;
    }

    // What it is saying, for whoever shows it
    public string Said(EnemyBrain brain) => _ids.TryGetValue(brain, out var id) && _said.TryGetValue(id, out var line) && Group.Now < line.Until ? line.Text : "";
}
