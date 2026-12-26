using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// The page to put any class's skill on any button. Grouped by class type, as the skill tree will be.
public partial class PauseMenu
{
    public Dictionary<PadSlot, OptionButton> SkillPickers { get; } = new();
    public OptionButton SkillTypes { get; private set; }

    private static readonly PadSlot[] SkillSlots = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RB, PadSlot.LB, PadSlot.LT, PadSlot.RT, PadSlot.L3, PadSlot.A];
    private readonly Dictionary<PadSlot, List<Skill>> _offered = new();     // by line of the list. Null leaves the button empty
    private PadSlot _asked = PadSlot.X;

    private void AddSkills(Container left)
    {
        var page = Group(left, "Skills");
        IGrouping<string, Skill>[] types = [.. SkillBook.ByType(DemoPlayer.Skills.Value)];
        int type = 0;
        SkillTypes = Choice(page, () => "Show skills of", [.. types.Select(t => t.Key)], () => type, i => type = i, persist: false);   // which page of the list, not an option
        foreach (var slot in SkillSlots)
        {
            var picker = Row(page, () => PadLayout.Name(slot, _usingPad), new OptionButton { FitToLongestItem = false, ClipText = true });
            SkillPickers[slot] = picker;
            picker.ItemSelected += i => { PutSkill(slot, _offered[slot][(int)i]); Refresh(); };
            picker.FocusEntered += () => { _asked = slot; Refresh(); };
            _sync.Add(() => Offer(slot, types[type]));
        }
        var about = new Label { AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(PageWidth, 80f) };
        _sync.Add(() => about.Text = About(_asked));
        page.AddChild(about);
        var plain = Press(page, "", () => { Player.UseClass(Player.Loadout?.Class ?? "None"); Refresh(); });
        _sync.Add(() => (plain.Text, plain.Disabled) = Player.Loadout is { } loadout ? ($"Back to the plain {loadout.Class}", loadout.IsPlain) : ("Pick a class first, on the left", true));
    }

    private void PutSkill(PadSlot slot, Skill skill)
    {
        Player.Loadout.Put(slot, skill);
        Player.UseLoadout(Player.Loadout);
    }

    // What is on it now, nothing, and then the picked type's, class by class
    private void Offer(PadSlot slot, IEnumerable<Skill> skills)
    {
        var picker = SkillPickers[slot];
        var list = _offered[slot] = new();
        var now = Player.Loadout?.Skills.GetValueOrDefault(slot);
        void Add(Skill skill, string text) { picker.AddItem(text); list.Add(skill); }
        picker.Clear();
        picker.Disabled = Player.Loadout == null;
        string empty = slot == PadSlot.L3 ? "Sprint" : slot == PadSlot.A ? "Duck" : "Nothing";
        Add(now, now == null ? empty : $"{now.Name} ({now.Class})");
        if (now != null) Add(null, empty);
        foreach (var of in skills.GroupBy(s => s.Class))
        {
            picker.AddSeparator(of.Key);
            list.Add(null);
            foreach (var skill in of) Add(skill, skill.Name);
        }
        picker.Select(0);
    }

    private string About(PadSlot slot)
    {
        if (Player.Loadout?.Skills.GetValueOrDefault(slot) is not { } skill) return "";
        string text = $"{skill.Name}: {skill.Class}, {skill.Type.ToLower()}. {skill.More}";
        if (Player.Loadout.Lacks(skill))
            text += $" It has no use yet without one of these: {string.Join(", ", DemoPlayer.Skills.Value.Where(s => s.Class == skill.Class && skill.With.Contains(s.Home)).Select(s => s.Name.ToLower()))}.";
        if (skill.WorksInMotion && slot is not (PadSlot.LT or PadSlot.RT)) text += $" On {PadLayout.Name(PadSlot.LT, _usingPad)} or {PadLayout.Name(PadSlot.RT, _usingPad)} it also works in the middle of a parkour move.";
        return text;
    }
}
