using System;

namespace ParkourClasses;

public enum LockEnd { Break, Choke, Twist }

// One joint lock or choke, whole: where it can be put on, how long it takes and what it does. Everything a skill made of it needs is here
// and in Hold.Lock, so any class with a Hold can be given one. Seconds are against someone of normal weight.
public sealed record Submission(string Name, float Seconds, LockEnd Ends)
{
    public BodyZone[] On { get; init; } = [];               // one of these breaks
    public GroundPosition[] From { get; init; } = [];       // on the floor. None of them is one for standing
    public BodyPart By { get; init; }                       // standing: what they are held by
    public bool Behind { get; init; }                       // standing: only at their back
    public float Stamina { get; init; } = 10f;              // per second
    public float Damage { get; init; } = 14f;               // overall, on top of the break
    public string Clip { get; init; }                       // the holder's, and the held one's. With a limb, theirs ends in _left or _right
    public string Held { get; init; }

    // On the floor: metres from their hips toward the head and out past the limb, and whether the holder lies across them
    public float Along { get; init; } = 0.1f;
    public float Aside { get; init; }
    public bool Across { get; init; }
    public float Apart { get; init; } = 0.45f;              // standing: from the holder to them
    public bool Turns { get; init; }                        // standing: brings them round to face away

    public static readonly Submission
        ArmBar = new("Arm bar", 1.3f, LockEnd.Break) { On = Wounds.Arms, From = [GroundPosition.FullMount, GroundPosition.SideControl], Clip = "mount_arm_bar", Held = "held_arm_bar", Along = 0.42f, Aside = 0.5f, Across = true },
        ShoulderLock = new("Shoulder lock", 1.2f, LockEnd.Break) { On = Wounds.Arms, From = [GroundPosition.SideControl], Clip = "mount_shoulder", Held = "held_shoulder", Along = 0.42f, Aside = 0.45f, Across = true },
        KneeBar = new("Knee bar", 1.4f, LockEnd.Break) { On = Wounds.Legs, From = [GroundPosition.HalfGuard], Damage = 16f, Clip = "mount_knee_bar", Held = "held_knee_bar", Along = -0.5f, Aside = 0.12f },
        HeelHook = new("Heel hook", 1.1f, LockEnd.Break) { On = Wounds.Legs, By = BodyPart.Ankles, Damage = 16f, Clip = "mount_knee_bar", Held = "held_knee_bar", Along = -0.5f, Aside = 0.12f },
        ArmTwist = new("Arm twist", 1.1f, LockEnd.Break) { On = Wounds.Arms, By = BodyPart.Wrists, Clip = "lock_arm_twist", Held = "held_arm_twist", Apart = 0.42f, Turns = true },
        RearChoke = new("Rear choke", 3f, LockEnd.Choke) { From = [GroundPosition.BackControl], Clip = "mount_choke", Held = "held_choke" },
        StandingChoke = new("Standing choke", 3.2f, LockEnd.Choke) { By = BodyPart.Torso, Behind = true, Clip = "lock_choke", Held = "held_choke_standing", Apart = 0.27f },
        Guillotine = new("Guillotine", 2.8f, LockEnd.Choke) { By = BodyPart.Head, Clip = "lock_guillotine", Held = "held_guillotine", Apart = 0.42f },
        NeckTwist = new("Neck twist", 1f, LockEnd.Twist) { From = [GroundPosition.FullMount, GroundPosition.BackControl], Stamina = 22f, Clip = "mount_neck", Held = "held_neck", Along = 0.18f },
        StandingNeckTwist = new("Neck twist", 1f, LockEnd.Twist) { By = BodyPart.Head, Stamina = 22f, Clip = "lock_neck", Held = "held_neck_standing", Apart = 0.4f };

    public static readonly Submission[] All = [ArmBar, ShoulderLock, KneeBar, HeelHook, ArmTwist, RearChoke, StandingChoke, Guillotine, NeckTwist, StandingNeckTwist];

    public bool Standing => From.Length == 0;
    public bool Fits(Hold hold) => hold.Ground != GroundPosition.None ? Array.IndexOf(From, hold.Ground) >= 0 : Standing && hold.Part == By && (hold.Behind || !Behind);
}
