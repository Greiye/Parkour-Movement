using System;
using System.Collections.Generic;
using System.Linq;

namespace ParkourClasses;

// One button of a class, as something to have by itself. More is what else that button does, With the class's other buttons it is of little use without
// (one of them is enough), and Requires the skills to have bought first: a skill tree's to fill in, and empty until there is one.
public sealed record Skill(string Class, PadSlot Home, string Name, string More, PadSlot[] With, string[] Requires)
{
    public string Id => $"{Class}.{Home}";
    public string Type => SkillBook.TypeOf(Class);
    public bool WorksInMotion { get; init; }    // on LT or RT, also in the middle of a parkour move
}

// Every class's buttons as skills, read from its reference sheet, so a new class needs no more than its line in Types.
public static class SkillBook
{
    public const string Other = "Other";

    // The branches of the skill tree, and the classes in each. The one place to change to regroup them
    public static readonly (string Type, string[] Classes)[] Types =
    [
        ("Strikers", ["Monk", "Boxer", "Taekwondo", "Brawler", "Capoeirista"]),
        ("Grapplers", ["Grappler", "Jiu-Jitsu Fighter", "Luchador"]),
        ("Weapons", ["Fighter", "Rogue", "Duelist", "Staff Fighter", "Shieldbearer", "Stick Fighter"]),
        ("Ranged and gadgets", ["Ranger", "Gunslinger", "Trapper", "Tinkerer"]),
        ("Magic", ["Wizard", "Sorcerer", "Cartomancer", "Bard"]),
        ("Movement", ["Gymnast", "Generalist"]),
    ];

    // Where the sheet's own words need the rest of the class beside them
    private static readonly Dictionary<string, string> Names = new()
    {
        ["Taekwondo.LB"] = "Kick height", ["Trapper.Y"] = "Set a trap", ["Trapper.RT"] = "Throw a trap", ["Tinkerer.B"] = "Fit a part", ["Cartomancer.RT"] = "Play a card",
        ["Generalist.X"] = "Light attack with the tool", ["Generalist.Y"] = "Heavy attack with the tool", ["Generalist.RT"] = "Use the tool",
    };

    // Skills that only change or feed others of their class
    private static readonly Dictionary<string, PadSlot[]> Partners = new()
    {
        ["Monk.LB"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RT], ["Boxer.LB"] = [PadSlot.RB, PadSlot.LT], ["Taekwondo.LB"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RT],
        ["Ranger.LB"] = [PadSlot.LT, PadSlot.RT],
        ["Trapper.LB"] = [PadSlot.Y, PadSlot.RT], ["Trapper.B"] = [PadSlot.Y, PadSlot.RT], ["Trapper.LT"] = [PadSlot.Y, PadSlot.RT],
        ["Tinkerer.LB"] = [PadSlot.B], ["Tinkerer.B"] = [PadSlot.Y, PadSlot.RT],
        ["Wizard.LT"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.LB], ["Wizard.RT"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.LB],
        ["Sorcerer.LB"] = [PadSlot.RT], ["Sorcerer.Y"] = [PadSlot.X, PadSlot.RT],
        ["Cartomancer.LB"] = [PadSlot.RT], ["Cartomancer.Y"] = [PadSlot.RT, PadSlot.B],
        ["Bard.LB"] = [PadSlot.LT, PadSlot.L3], ["Bard.LT"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.L3], ["Bard.RT"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.L3],
        ["Generalist.LB"] = [PadSlot.X, PadSlot.Y, PadSlot.RT], ["Generalist.LT"] = [PadSlot.X, PadSlot.Y, PadSlot.RT],
    };

    // What to buy before what, by Id. A skill tree's
    private static readonly Dictionary<string, string[]> Prerequisites = new();

    public static string TypeOf(string name) => Types.FirstOrDefault(t => t.Classes.Contains(name)).Type ?? Other;

    public static Skill[] Of(ClassKit kit)
    {
        string name = kit.Definition.Name;
        var slots = kit.Actions.Select(a => a.Slot).Distinct().OrderBy(s => s);
        return [.. slots.Select(slot =>
        {
            var part = PadSheet.PartOf(slot);
            string[] texts = [.. kit.Sheet.Take(1).SelectMany(l => l.Lines).Where(l => l.Part == part).Select(l => l.Text)];
            string text = texts.FirstOrDefault() ?? kit.ActionOn(slot).Split('_').Last(), id = $"{name}.{slot}";
            int end = text.IndexOfAny(['.', ':', ',']);
            return new Skill(name, slot, Names.GetValueOrDefault(id) ?? (end < 0 ? text : text[..end]), end < 0 ? "" : Sentence(text[(end + 1)..].Trim()), Partners.GetValueOrDefault(id, []), Prerequisites.GetValueOrDefault(id, []))
                { WorksInMotion = kit.TriggersInMotion && slot is PadSlot.LT or PadSlot.RT };
        })];
    }

    private static string Sentence(string text) => text == "" ? "" : char.ToUpper(text[0]) + text[1..] + ".";

    // By type, in the order of Types, and by class within one
    public static IEnumerable<IGrouping<string, Skill>> ByType(IEnumerable<Skill> skills)
        => skills.GroupBy(s => s.Type).OrderBy(g => Array.FindIndex(Types, t => t.Type == g.Key) is >= 0 and var i ? i : int.MaxValue);
}

// Which skill is on which button. It begins as a class, which also gives the body: speed, health, weight and parkour moves.
public sealed class Loadout
{
    public string Class { get; }
    public IReadOnlyDictionary<PadSlot, Skill> Skills => _on;
    private readonly Dictionary<PadSlot, Skill> _on = new();
    private readonly Dictionary<PadSlot, Skill> _own;

    public Loadout(string name, IEnumerable<Skill> own)
    {
        (Class, _own) = (name, own.Where(s => s.Class == name).ToDictionary(s => s.Home));
        Reset();
    }

    public bool IsPlain => _on.Count == _own.Count && _own.All(o => _on.GetValueOrDefault(o.Key)?.Id == o.Value.Id);

    public void Reset() { _on.Clear(); foreach (var (slot, skill) in _own) _on[slot] = skill; }

    // One that is already on another button changes places with what was here. Null leaves the button to parkour
    public void Put(PadSlot slot, Skill skill)
    {
        var was = _on.GetValueOrDefault(slot);
        if (skill == null) { _on.Remove(slot); return; }
        foreach (var other in _on.Where(o => o.Value.Id == skill.Id && o.Key != slot).Select(o => o.Key).ToList())
            if (was != null) _on[other] = was; else _on.Remove(other);
        _on[slot] = skill;
    }

    // Is it any use as things are?
    public bool Lacks(Skill skill) => skill.With.Length > 0 && !_on.Values.Any(s => s.Class == skill.Class && skill.With.Contains(s.Home));

    // The class itself while nothing is changed
    public ClassKit Kit(Func<string, ClassKit> make) => IsPlain ? make(Class) : new MixKit(make(Class), _on, make);
}
