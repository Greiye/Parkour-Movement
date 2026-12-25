using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Writes spells a glyph at a time. The first says what it is made of, the second how it goes, the last what shape it takes. Good ones are written ahead of time.
public class WizardKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Wizard", 6, 0.95f, MoveSet.All, [Maneuver.Slide], 85f, 0.95f) { Shirt = new(0.05f, 0.11f, 0.38f) };

    public override KitAction[] Actions { get; } =
    [
        new("wizard_fire", PadSlot.X), new("wizard_air", PadSlot.Y), new("wizard_water", PadSlot.B), new("wizard_step", PadSlot.RB),
        new("wizard_earth", PadSlot.LB), new("wizard_store", PadSlot.LT), new("wizard_cast", PadSlot.RT),
    ];

    public enum Glyph { Fire, Air, Water, Earth }
    private static readonly string[] Hows = ["bursting", "swift", "seeking", "lasting"], Shapes = ["cone", "bolt", "ring", "ward"];
    private static readonly Color[] Paints = [CombatFx.Fire, CombatFx.Wind, CombatFx.Frost, CombatFx.Stone];
    private static readonly float[] Powers = [1f, 1f, 1.3f, 1.7f, 2.2f];
    private static readonly PadSlot[] Slots = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RB];
    private const float MostMana = 120f, Regrowth = 7f, GlyphMana = 9f, BaseDamage = 13f, FadeAfter = 10f, AgainTime = 3f;
    private const int Longest = 5, MostWards = 4;

    private readonly List<Glyph> _written = new();
    private readonly Glyph[][] _stored = new Glyph[4][];
    private Glyph[] _last;
    private float _fade, _again;
    private Node3D _row;

    public float Mana { get; private set; } = MostMana;
    public IReadOnlyList<Glyph> Written => _written;
    public int Prepared => _stored.Count(s => s != null);

    public override bool TriggersInMotion => true;
    internal protected override bool TakesOver(PadSlot slot) => Storing ? Array.IndexOf(Slots, slot) >= 0 : (slot == PadSlot.RT && _written.Count > 0) || base.TakesOver(slot);
    public override float MoveScale => _written.Count > 0 ? 0.85f : 1f;
    public override KitPose Pose => _written.Count > 0 ? new(KitPoseKind.Cast, 0.8f) : default;
    public override KitProp Prop => KitProp.Staff;
    private bool Storing => Host.KitHasButtons && Held("wizard_store");

    public static string NameOf(IReadOnlyList<Glyph> glyphs) => $"{glyphs[0]}, {(glyphs.Count > 1 ? Hows[(int)glyphs[1]] : "plain")} {Shapes[(int)glyphs[^1]]}";

    public override string Label(PadSlot slot) => slot switch
    {
        _ when Array.IndexOf(Slots, slot) is >= 0 and var i && Storing => _stored[i] is { } spell ? $"Cast: {NameOf(spell)}" : _written.Count > 0 ? "Prepare here" : "Empty",
        PadSlot.LB or PadSlot.RT when Storing => "",
        PadSlot.X => "Fire",
        PadSlot.Y => "Air",
        PadSlot.B => "Water",
        PadSlot.LB => "Earth",
        PadSlot.RB => "Sidestep",
        PadSlot.LT => "Prepared spells (hold)",
        PadSlot.RT => _written.Count > 0 ? $"Cast: {NameOf(_written)}" : _again > 0f ? "Cast again, half" : Prepared > 0 ? "Cast the next prepared" : "Cast",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Fire: burns, bursting, cone"), (PadSlot.Y, "Air: pushes, swift, bolt"), (PadSlot.B, "Water: slows, seeking, ring"), (PadSlot.RB, "Sidestep"),
            (PadSlot.LB, "Earth: stuns, lasting, ward"), (PadSlot.LT, "Prepared spells (hold)"), (PadSlot.RT, "Cast what is written, or the next prepared")),
        PadLayer.Of("+LT", "while LT is held", (PadSlot.X, "Prepare or cast 1"), (PadSlot.Y, "Prepare or cast 2"), (PadSlot.B, "Prepare or cast 3"), (PadSlot.RB, "Prepare or cast 4")),
    ];
    public override string SheetNote => "First glyph: what. Second: how. Last: shape. Up to five, each one stronger.";
    public override string Status => $"Mana {Mana:0}   {(_written.Count > 0 ? NameOf(_written) + $" x{Powers[_written.Count - 1]}" : "nothing written")}   Prepared {string.Join(" ", _stored.Select((s, i) => s != null ? $"{i + 1}" : "."))}";

    public override void Equip()
    {
        Mana = MostMana;
        Self.Body.AddChild(_row = new Node3D { Position = Vector3.Up * 2.15f });
    }

    public override void Unequip()
    {
        _row.QueueFree();
        foreach (var ward in Placed.Of(Self).ToList()) ward.QueueFree();
    }

    public override void Tick(float dt, Vector3 wishDir)
    {
        Mana = Mathf.Min(MostMana, Mana + Regrowth * dt);
        _again = Mathf.Max(0f, _again - dt);
        if (_written.Count > 0 && (_fade -= dt) <= 0f) Clear();
        _row.Rotation = new Vector3(0f, Self.Body.GetTree().GetFrame() * 0.01f, 0f);

        if (Storing) { Keep(); return; }
        if (Dodge("wizard_step", wishDir, d => Host.Motor.TryDodgeStep(d, 2.4f, 0.2f), 0.18f)) return;
        if (!CanActAnywhere) return;
        if (Pressed("wizard_cast"))
        {
            if (_written.Count > 0) { var spell = _written.ToArray(); Clear(); if (Cast(spell, 1f)) (_last, _again) = (spell, AgainTime); }
            else if (_again > 0f && _last != null) { _again = 0f; Cast(_last, 0.5f, free: true); }
            else if (Array.FindIndex(_stored, s => s != null) is >= 0 and var next) { var spell = _stored[next]; _stored[next] = null; Cast(spell, 1f, free: true); }
            else Host.Say("Nothing written");
            return;
        }
        if (!Host.CanAct) return;
        if (Pressed("wizard_fire")) Write(Glyph.Fire);
        else if (Pressed("wizard_air")) Write(Glyph.Air);
        else if (Pressed("wizard_water")) Write(Glyph.Water);
        else if (Pressed("wizard_earth")) Write(Glyph.Earth);
    }

    // Paid for when it is put away, so it costs nothing in the fight
    private void Keep()
    {
        for (int i = 0; i < 4; i++)
        {
            if (!Pressed(ActionOn(Slots[i]))) continue;
            if (_stored[i] is { } spell) { if (CanActAnywhere) { _stored[i] = null; Cast(spell, 1f, free: true); } }
            else if (_written.Count == 0) Host.Say("Write a spell to prepare it");
            else if (Pay(_written.Count)) { _stored[i] = [.. _written]; Clear(); Host.Sound("spell_cast", Host.Chest, -6f, 1.25f); }
        }
    }

    private bool Pay(int glyphs)
    {
        if (Mana < GlyphMana * glyphs) { Host.Say($"Needs {GlyphMana * glyphs:0} mana"); CombatFx.Burst(Self.Body, Host.Chest, CombatFx.Steel, 8, 1f); return false; }
        Mana -= GlyphMana * glyphs;
        return true;
    }

    protected override string BlastSound => "spell_burst";

    private void Write(Glyph glyph)
    {
        if (_written.Count >= Longest) { Host.Say($"{Longest} glyphs at most"); return; }
        _written.Add(glyph);
        _fade = FadeAfter;
        Host.StayInCombat();
        Host.Recover(0.16f);
        Host.Sound("glyph", Host.Chest, 0f, 0.84f + 0.12f * (int)glyph);
        var mark = CombatFx.Ball(Paints[(int)glyph], 0.07f);
        _row.AddChild(mark);
        for (int i = 0; i < _written.Count; i++) if (_row.GetChild(i) is Node3D orb) orb.Position = Vector3.Right.Rotated(Vector3.Up, Mathf.Tau * i / _written.Count) * (_written.Count > 1 ? 0.35f : 0f);
    }

    private void Clear()
    {
        _written.Clear();
        foreach (var orb in _row.GetChildren()) { _row.RemoveChild(orb); orb.QueueFree(); }
    }

    private bool Cast(Glyph[] glyphs, float share, bool free = false)
    {
        if (!free && !Pay(glyphs.Length)) return false;
        Host.Recover(0.3f);
        Host.StayInCombat();
        Glyph what = glyphs[0], shape = glyphs[^1];
        Glyph? how = glyphs.Length > 1 ? glyphs[1] : null;
        var color = Paints[(int)what];
        float power = Powers[glyphs.Length - 1] * share;
        var hit = new HitInfo { Damage = BaseDamage * power, Poise = 10f * power, Knockback = 2f };
        hit = what switch
        {
            Glyph.Fire => hit with { Burn = 3f }, Glyph.Air => hit with { Knockback = 10f }, Glyph.Water => hit with { Slow = 3f }, _ => hit with { Stun = 0.6f, Poise = hit.Poise + 12f },
        };
        Host.Sound(what switch { Glyph.Fire => "spell_fire", Glyph.Water => "spell_frost", _ => "spell_cast" }, Host.Chest);
        switch (shape)
        {
            case Glyph.Fire: After(how, Host.Chest + Self.Facing * 2.5f, hit, color); Blast(Host.Chest, how == Glyph.Air ? 7f : 5f, hit, color, how == Glyph.Water ? 1.8f : 1.1f); break;
            case Glyph.Air:
                Shoot(hit, how == Glyph.Air ? 45f : 28f, color, 0.1f + 0.03f * glyphs.Length, pierces: how == Glyph.Air ? 2 : 0, homing: how == Glyph.Water ? Host.Target ?? Ahead(20f, 40f) : null,
                    ends: (at, _, _) => After(how, at, hit, color));
                break;
            case Glyph.Water:
                Vector3 centre = how == Glyph.Water && (Host.Target ?? Ahead(12f, 40f)) is { } far ? Area.Middle(far) : Self.Body.GlobalPosition + Vector3.Up * 0.8f;
                After(how, centre, hit, color);
                Blast(centre, how == Glyph.Air ? 5f : 3.5f, hit, color);
                break;
            default: Ward(how, hit, color, power); break;
        }
        return true;
    }

    // What the second glyph leaves where a spell ends: a second burst, or ground that goes on working
    private void After(Glyph? how, Vector3 at, HitInfo hit, Color color)
    {
        if (how == Glyph.Fire) Self.GetTree().CreateTimer(0.25, false).Timeout += () => { if (GodotObject.IsInstanceValid(Self) && Host.Kit?.Includes(this) == true) Blast(at, 2.6f, hit with { Damage = hit.Damage * 0.4f }, color); };
        else if (how == Glyph.Earth)
            Placed.Put(new Placed { Source = Self, Kind = "ground", Radius = 2f, Every = 0.6f, Life = 5f, ArmTime = 0f, Color = color, Sprung = (_, who) => who.Take(hit with { Source = Self, Direction = Vector3.Up, Damage = hit.Damage * 0.2f, Knockback = 0f, Stun = 0f, On = Wounds.Legs }) }, Area.Floor(Self, at), null);
    }

    // On the wall or ledge being touched, or at the feet. It goes off on whoever comes near, and shields whoever wrote it.
    private void Ward(Glyph? how, HitInfo hit, Color color, float power)
    {
        if (!Touching(1.3f, out var at, out var normal)) (at, normal) = (Area.Floor(Self, Self.Body.GlobalPosition), Vector3.Up);
        var look = CombatFx.Shape(new TorusMesh { InnerRadius = 0.4f, OuterRadius = 0.45f, Rings = 6 }, CombatFx.Glow(color), Vector3.Up * 0.05f);
        Placed.Put(new Placed
        {
            Source = Self, Kind = "ward", Radius = how == Glyph.Air ? 2.2f : 1.4f, Life = how == Glyph.Earth ? 90f : 30f, Color = color,
            Sprung = (ward, _) => { After(how, ward.GlobalPosition, hit, color); Blast(ward.GlobalPosition + Vector3.Up * 0.5f, ward.Radius + 0.8f, hit with { Damage = hit.Damage * 1.3f }, color); },
        }, at, look, normal);
        Placed.Limit(Self, MostWards, "ward");
        Self.Shield = Mathf.Max(Self.Shield, 12f * power);
    }
}
