using System;
using System.Linq;
using Godot;
using ParkourClasses;

// How the player looks: which body, and what it has on. The closet changes it
public partial class DemoPlayer
{
    public Person Person { get; set; }       // whose body it is while it isn't the dog's
    public Outfit Outfit { get; set; }      // the last one picked
    public Outfit Worn => Outfits.Of(Person).Contains(Outfit) ? Outfit : Outfits.Of(Person)[0];
    public int Top { get; set; }            // in Outfits.Tops
    public int Leggings { get; set; }       // in Outfits.Leggings
    public bool HumanOnly { get; set; }     // while riding and the like, which only the human body can

    // Call it after changing any of these, PlayAsDog or the class
    public void Dress()
    {
        if (Outfits.Wear(Visual, Worn, Top, Leggings, Classes.Kit?.Definition.Shirt) && Classes.Self.Worn is { Length: > 0 } armor) PlateArmor.Wear(Weapons.Skeleton, armor);       // cut to the new body
        if (Visual.GetNodeOrNull<Expressions>("Expressions") is { } face) (face.Feels, face.Squint) = (Feeling, () => _marks.Squint);
        Camera?.Redress();
        bool dog = PlayAsDog && !HumanOnly;
        if (dog && Dog == null) AddChild(Dog = new DogBody { Name = "DogBody", Player = this });
        if (Dog != null) (Dog.Visible, Dog.ProcessMode) = (dog, dog ? ProcessModeEnum.Inherit : ProcessModeEnum.Disabled);
        Visual.Visible = !dog;
    }

    // What the closet has, in its order
    public static readonly string[] Bodies = ["Kori", "Dog", "Soldier Woman"];
    public int Body
    {
        get => PlayAsDog ? 1 : Person == Person.SoldierWoman ? 2 : 0;
        set { PlayAsDog = value == 1; if (!PlayAsDog) Person = value == 2 ? Person.SoldierWoman : Person.Kori; }
    }

    // What shows on a face that can show it
    private (string, bool) Feeling()
    {
        var self = Classes.Self;
        if (Conversation.Now?.Hero is { } talk) return (talk.Mood switch { "pleased" => "happy", "worried" => "sad", "suspicious" or "thinking" => "smug", var mood => mood }, talk.Speaking);
        if (!self.IsAlive) return ("out", false);
        if (_sinceHurt < 0.5f) return ("shout", false);
        if (Motor.IsRagdolling || !Motor.Body.IsOnFloor() && Velocity.Y < -9f) return ("surprised", false);
        if (self.Stamina < self.FullStamina * 0.2f) return ("sleepy", false);
        return (Classes.InCombat || Weapons.IsRaised ? "angry" : "neutral", false);
    }

    // Kept with the pause menu's options
    public void KeepLooks()
    {
        void Keep(string key, Func<int> now, Action<int> set, int count) => OptionsStore.Register("closet." + key, () => now(), v =>
        {
            if (v.AsInt32() is var i && i >= 0 && i < count) { set(i); Dress(); }
        });
        Keep("body", () => Body, i => Body = i, Bodies.Length);
        Keep("outfit", () => (int)Outfit, i => Outfit = (Outfit)i, Outfits.Names.Length);
        Keep("top", () => Top, i => Top = i, Outfits.Tops.Length);
        Keep("leggings", () => Leggings, i => Leggings = i, Outfits.Leggings.Length);
    }
}
