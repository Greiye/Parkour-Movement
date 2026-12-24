using System.Linq;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// Having the weapon knocked out of the hand. A class without its weapon can still move, dodge and shove, and has it back in a few seconds.
public partial class ClassController
{
    [Export] public float PickUpTime { get; set; } = 3f;            // seconds before a class's own weapon is back in its hands

    public float Disarmed { get; private set; }                     // seconds left without it

    // Bare fists and spells from the hands are nothing to take
    private bool KitIsArmed => InCombat && Kit != null && Disarmed <= 0f && (Kit.Prop != KitProp.None || WeaponFamiliarity.FamilyOf(Kit.WeaponInHand ?? "") is not (null or WeaponFamily.Unarmed));

    private static ClassController Of(Combatant fighter) => fighter.Body.GetChildren().OfType<ClassController>().FirstOrDefault();

    // A knife or sword to take, or a class's own weapon to knock away
    public static bool HasWeapon(Combatant foe) => foe.Armed || Of(foe) is { } theirs && (theirs.Sword.Drawn || theirs.KitIsArmed);

    // Takes theirs from them, or sends it flying if it is part of their class. What it was, or null if they had nothing
    public string Disarm(Combatant foe)
    {
        if (foe.Armed)
        {
            var item = TakeWeapon(foe);
            if (item.Slot == Weapon.Sword && InCombat) ToggleSword();      // put by, since the hands are full: drawn like any sword
            return item.Name.ToLower();
        }
        return HasWeapon(foe) ? Of(foe).LoseWeapon() : null;
    }

    private string LoseWeapon()
    {
        string what = "sword";
        if (Sword.Drawn) (SwordOut, SwordGone, Sword.Drawn) = (false, FetchTime, false);
        else
        {
            var prop = Kit.Prop;
            what = prop == KitProp.None ? WeaponFamiliarity.KindOf(Kit.WeaponInHand) : prop.ToString().ToLower();
            Weapons?.Draw(Weapon.None);
            Disarmed = PickUpTime;
            if (prop != KitProp.None) KitProps.Fling(prop, this, PickUpTime);
        }
        Striker.Cancel();
        Self.Guarding = false;
        Say($"Lost the {what}");
        return what;
    }
}
