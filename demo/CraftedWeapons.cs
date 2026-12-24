using System;
using System.Collections.Generic;
using Godot;
using ParkourWeapons;
using WeaponCrafting;
using Made = WeaponCrafting.Weapon;
using Slot = ParkourWeapons.Weapon;

// Puts the weapons made at the bench in the player's hands, with the numbers they were made with. Fighting wears them too.
public partial class CraftedWeapons : Node
{
    public const int Most = 6;      // the last ones used, so the next-weapon button isn't a long way round
    // At a swing this fast, m/s at the head, one takes as long as the game's own knife or hammer
    public const float KnifeSpeed = 11.5f, ClubSpeed = 14f;

    public DemoPlayer Player { get; init; }
    public static string Folder = "user://weapons";     // shared with the bench
    public Dictionary<Made, WeaponItem> Carried { get; } = new();

    private readonly HashSet<Made> _worn = new();

    public override void _Ready()
    {
        foreach (var file in WeaponBench.Newest(Folder, Most))
        {
            try { Carry(WeaponFile.Read(FileAccess.GetFileAsString(file))); }
            catch (Exception e) { GD.PushWarning($"{file}: {e.Message}"); }
        }
    }

    public WeaponItem Carry(Made w)
    {
        bool knife = w.Kind == WeaponKind.Knife;
        var item = new WeaponItem
        {
            Id = $"{(knife ? WeaponFamiliarity.Knife : WeaponFamiliarity.Hammer)}#{w.Id}", Name = w.Name, Slot = knife ? Slot.Knife : Slot.Hammer,
            Made = new MadeWeapon { Struck = what => Wear(w, what) },
        };
        Fit(w, item);
        item.Made.Mesh = Meshes.InHand(w);
        Carried[w] = item;
        Player.Weapons.Items.Add(item);
        return item;
    }

    // The bench's numbers in the game's terms
    private void Fit(Made w, WeaponItem item)
    {
        var s = w.Measure();
        bool knife = w.Kind == WeaponKind.Knife;
        float swing = (float)Math.Max(s.Cut, s.Blunt), tip = (float)(w.Handle.Ends.lo + s.Length - w.GripY);
        var made = item.Made;
        (made.Swing, made.Stab, made.Throw) = (swing, swing * 5f / 3f, swing * 2f);     // as the game's own knife does
        made.Reach = knife ? Player.Weapons.KnifeReach + tip - 0.245f : Player.Weapons.HammerReach + tip - 0.565f;      // longer than theirs, or shorter
        made.Pace = Mathf.Clamp((knife ? KnifeSpeed : ClubSpeed) / (float)s.Speed, 0.75f, 1.6f);
        Player.Familiarity.SetWeight(item.Id, (float)s.Mass);
        // A changed handle or head takes getting used to
        foreach (var (slot, part) in new[] { ("handle", w.Handle), ("head", w.Head) }) Player.Familiarity.SetPart(item.Id, slot, $"{part.Material.Id} {part.Seed}");
    }

    // Bodies are softer than wood, and walls harder
    private void Wear(Made w, GodotObject what)
    {
        int cuts = w.Head.Ops.Count;
        var hit = w.Strike(what is CharacterBody3D ? 0.5 : what is IDamageable ? 1 : 1.4);
        _worn.Add(w);
        Fit(w, Carried[w]);
        // Most blows leave the shape alone
        if (hit is Hit.HeadOff or Hit.Snapped || w.Head.Ops.Count != cuts) Carried[w].Made.Mesh = Meshes.InHand(w);
        if (hit == Hit.Fine) return;
        Player.Flash(hit switch
        {
            Hit.Loose => $"{w.Name} is working loose",
            Hit.HeadOff => $"The head came off the {w.Name.ToLowerInvariant()}. Bind it again at the bench",
            Hit.Snapped => $"The handle of the {w.Name.ToLowerInvariant()} snapped. Fit a new one at the bench",
            _ => $"{w.Name} is broken",
        });
    }

    public override void _ExitTree()
    {
        foreach (var w in _worn) WeaponBench.Write(Folder, w);
    }
}
