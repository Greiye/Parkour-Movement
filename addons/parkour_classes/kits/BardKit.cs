using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Fights to a beat. Notes and parkour moves that fall on it build a crescendo, three notes in the right order are a song for everyone near,
// and the finale lets it all go.
public class BardKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Bard", 9, 1f, MoveSet.All, [], 100f) { Shirt = new(0.95f, 0.42f, 0.68f) };

    public override KitAction[] Actions { get; } =
    [
        new("bard_high", PadSlot.X), new("bard_middle", PadSlot.Y), new("bard_low", PadSlot.B), new("bard_dodge", PadSlot.RB),
        new("bard_song", PadSlot.LB), new("bard_replay", PadSlot.LT), new("bard_finale", PadSlot.RT),
    ];

    public enum Song { March, Anthem, Lullaby, Drums }
    private static readonly string[] Names = ["March", "Anthem", "Lullaby", "Drums"], Notes = ["XXY", "YYX", "BBY", "XYB"], Does = ["haste", "damage", "slow", "pulse"];
    private static readonly Color[] Paints = [CombatFx.Wind, CombatFx.Gold, CombatFx.Frost, CombatFx.Fire];
    public const float Beat = 0.67f;
    private const float Window = 0.13f, SongReach = 12f, SongTime = 8f, ReplayCost = 20f, MoveGain = 6f, NoteGain = 8f, NoteLoss = 10f;

    private readonly bool[] _known = new bool[4];
    private int _picked;
    private float _beat, _drums;
    private string _line = "";
    private bool _wasFree = true;

    public float Crescendo { get; private set; }
    public bool Knows(Song song) => _known[(int)song];
    public float ToBeat => Mathf.Min(_beat, Beat - _beat);      // seconds to the nearest one
    public bool OnBeat => ToBeat <= Window;

    public override bool TriggersInMotion => true;
    public override KitProp Prop => KitProp.Lute;
    public override KitPose Pose => Host.KitHasButtons ? new(KitPoseKind.Play, 0.7f + 0.3f * Mathf.Cos(_beat / Beat * Mathf.Tau)) : default;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X when Choosing => Names[0],
        PadSlot.Y when Choosing => Names[1],
        PadSlot.B when Choosing => Names[2],
        PadSlot.RB when Choosing => Names[3],
        PadSlot.X => "High note",
        PadSlot.Y => "Middle note",
        PadSlot.B => "Low note",
        PadSlot.RB => "Dodge",
        PadSlot.LB => $"Next song: {Names[(_picked + 1) % 4]}",
        PadSlot.LT => $"Play again: {Names[_picked]}{(_known[_picked] ? "" : " (not learned)")}",
        PadSlot.RT => "Finale",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "High note: a dart"), (PadSlot.Y, "Middle note: a wave ahead"), (PadSlot.B, "Low note: a ring round you"), (PadSlot.RB, "Dodge"),
            (PadSlot.LB, "Next song: tap. Hold to pick"), (PadSlot.LT, "Play again: a song you have played, for 20"), (PadSlot.RT, "Finale: spends the crescendo")),
        PadLayer.Of("+LB", "while LB is held", [.. Names.Select((name, i) => (Choices[i], $"{name}: {Sung(Notes[i])}, {Does[i]}"))]),
    ];
    public override string SheetNote => "Notes on the beat hit harder. So does starting a parkour move on it: it adds to the crescendo.";
    private static string Sung(string notes) => string.Join(" ", notes.Select(n => n == 'X' ? "high" : n == 'Y' ? "middle" : "low"));
    public override string Status => $"Crescendo {Crescendo:0}   {(OnBeat ? "( o )" : "  .  ")}   {Sung(_line)}   {Names[_picked]}: {Sung(Notes[_picked])}, {Does[_picked]}";

    public override void Equip() { (Crescendo, _beat, _line) = (0f, 0f, ""); }
    public override void Exit() => (_line, _drums) = ("", 0f);

    protected override string WhyNot(string action) => action switch
    {
        "bard_finale" when Crescendo < 10f => "Needs 10 crescendo",
        "bard_replay" when !_known[_picked] => $"Play {Names[_picked]} once first",
        "bard_replay" when Crescendo < ReplayCost => $"Needs {ReplayCost:0} crescendo",
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        if ((_beat += dt) >= Beat) { _beat -= Beat; OnTheBeat(); }
        _picked = Choose("bard_song", _picked, 4, dt);
        Crescendo = Mathf.Max(0f, Crescendo - 0.8f * dt);
        Moves();
        if (Choosing) return;
        if (Dodge("bard_dodge", wishDir, d => Host.Motor.TryDodgeRoll(d, 3f), 0.22f)) { Gain(OnBeat ? MoveGain : 0f); return; }
        if (!CanActAnywhere) return;
        if (Crescendo >= 10f && Pressed("bard_finale")) { Finale(); return; }
        if (_known[_picked] && Crescendo >= ReplayCost && Pressed("bard_replay")) { Crescendo -= ReplayCost; Perform(_picked); Host.Recover(0.25f); return; }
        if (!Host.CanAct) return;
        if (Pressed("bard_high")) Play('X');
        else if (Pressed("bard_middle")) Play('Y');
        else if (Pressed("bard_low")) Play('B');
    }

    protected override string BlastSound => "spell_burst";

    private void OnTheBeat()
    {
        Vector3 feet = Self.Body.GlobalPosition + Vector3.Up * 0.05f;
        CombatFx.Ring(Self.Body, feet, 1.1f, new Color(Crescendo > 66f ? CombatFx.Gold : CombatFx.Arcane, 0.7f), Beat * 0.6f);
        Host.Sound("beat", feet, -3f);
        if (_drums <= 0f) return;
        _drums -= Beat;
        Blast(feet + Vector3.Up, 6f, new HitInfo { Damage = 4f, Poise = 8f }, CombatFx.Fire);
    }

    // Off into a parkour move, or up into the air, on the beat
    private void Moves()
    {
        bool free = Host.Motor.FreeToAct && Self.Body.IsOnFloor();
        if (_wasFree && !free && OnBeat) { Gain(MoveGain); CombatFx.Burst(Self.Body.GetParent(), Host.Chest, CombatFx.Gold, 14, 2f); }
        _wasFree = free;
    }

    private void Gain(float amount) => Crescendo = Mathf.Clamp(Crescendo + amount, 0f, 100f);

    private void Play(char note)
    {
        bool on = OnBeat;
        float mult = (on ? 1.5f : 0.5f) * (1f + Crescendo * 0.003f);
        Gain(on ? NoteGain : -NoteLoss);
        Host.Recover(0.28f);
        Host.Sound("note", Host.Chest, on ? 1f : -6f, note == 'X' ? 1.5f : note == 'Y' ? 1.189f : 0.749f);
        var color = on ? CombatFx.Gold : CombatFx.Arcane;
        if (note == 'X') Shoot(new HitInfo { Damage = 7f * mult, Poise = 4f }, 26f, color, 0.07f);
        else if (note == 'Y') Blast(Host.Chest, 3.4f, new HitInfo { Damage = 9f * mult, Poise = 8f, Knockback = 3f }, color, 1.4f);
        else Blast(Self.Body.GlobalPosition + Vector3.Up * 0.5f, 2.6f, new HitInfo { Damage = 6f * mult, Poise = 20f, Knockback = 5f }, color);

        // Three in a row on the beat, the last of any longer run
        _line = on ? _line + note : "";
        if (_line.Length > 3) _line = _line[^3..];
        for (int i = 0; i < 4; i++) if (_line == Notes[i]) { _known[i] = true; _picked = i; _line = ""; Perform(i); return; }
    }

    private void Perform(int song)
    {
        Vector3 here = Self.Body.GlobalPosition + Vector3.Up * 0.1f;
        CombatFx.Ring(Self.Body.GetParent(), here, SongReach, Paints[song], 0.9f);
        Host.Sound("song", here, 2f);
        Host.StayInCombat();
        var friends = Area.Within(Self, here, SongReach, true);
        float For(Combatant c) => c == Self ? SongTime * 0.5f : SongTime;      // the Bard gets half of it
        switch ((Song)song)
        {
            case Song.March: foreach (var c in friends) c.Hasted = Mathf.Max(c.Hasted, For(c)); break;
            case Song.Anthem: foreach (var c in friends) c.Buffed = Mathf.Max(c.Buffed, For(c)); break;
            case Song.Lullaby: foreach (var c in Area.Within(Self, here, SongReach)) c.Slowed = Mathf.Max(c.Slowed, SongTime * 0.5f); break;
            default: _drums = SongTime * 0.5f; break;
        }
        foreach (var c in friends) CombatFx.Burst(Self.Body.GetParent(), Area.Middle(c), Paints[song], 20, 2f);
    }

    private void Finale()
    {
        float part = Crescendo / 100f, reach = 4f + 8f * part;
        Crescendo = 0f;
        Host.Recover(0.4f);
        Vector3 here = Self.Body.GlobalPosition + Vector3.Up * 0.5f;
        for (int i = 1; i <= 3; i++) CombatFx.Ring(Self.Body.GetParent(), here, reach * i / 3f, CombatFx.Gold, 0.3f + 0.2f * i);
        foreach (var friend in Area.Within(Self, here, reach, true)) { friend.Heal(friend == Self ? 20f * part : 40f * part); CombatFx.Burst(Self.Body.GetParent(), Area.Middle(friend), CombatFx.Life, 24, 2f); }
        Blast(here, reach, new HitInfo { Damage = 30f * part, Poise = 40f * part, Knockback = 6f + 8f * part, Stun = 0.4f * part }, CombatFx.Gold);
        Host.Sound("song", here, 3f, 0.749f);
    }
}
