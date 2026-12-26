using Godot;
using ParkourWeapons;

namespace ParkourClasses;

// The sword any class can draw in its combat stance. Holding LT gives the right stick, or the mouse, to the blade; X swings from where it is.
// While it is out it has those two buttons, and B when blades are locked. The class keeps the rest.
public partial class ClassController
{
    public const string SwordAction = "shared_sword", SteerAction = "sword_steer", SwingAction = "sword_swing", BreakAction = "sword_break";
    public const float MouseSteer = 0.006f;     // of the way from the middle to the edge, for each pixel

    [Export] public StringName LookUpAction { get; set; } = "look_up";
    [Export] public StringName LookDownAction { get; set; } = "look_down";
    [Export] public float FetchTime { get; set; } = 3f;             // seconds before a sword knocked away is back at the hip

    public Sword Sword { get; } = new();
    public bool SwordOut { get; private set; }                      // chosen over the class's own weapons
    public float SwordGone { get; private set; }                    // seconds
    public bool Steering => Sword.Drawn && Sword.Steering;          // the look belongs to the blade
    public bool SwordTakes(PadSlot slot) => VerbOn(slot) != null;
    private PadSlot? VerbOn(PadSlot slot)
    {
        if (!Sword.Drawn || !KitHasButtons || Kit.HandsFull) return null;
        foreach (var verb in Verbs) if (Kit.SwordOn(verb) == slot && Claims(verb)) return verb;
        return null;
    }
    private static readonly PadSlot[] Verbs = [PadSlot.LT, PadSlot.B, PadSlot.X];
    private bool Claims(PadSlot verb) => verb switch
    {
        PadSlot.LT => true,
        PadSlot.X => Kit.Fences || Sword.Steering || Sword.IsBusy || !(IsHeld(Kit.ActionOn(PadSlot.RT) ?? Unused) || IsHeld(Kit.ActionOn(PadSlot.LB) ?? Unused)),
        PadSlot.B => Sword.Other != null,
        _ => false,
    };

    // What to listen to for one of them, wherever the class has it
    private string ListensTo(PadSlot verb, string action) => Kit.SwordOn(verb) is not { } slot ? Unused : slot == verb ? action : Kit.ActionOn(slot);

    // In or out of the hand without a word, for a class whose own weapon it is
    internal void WearSword(bool on)
    {
        if (on ? SwordGone > 0f || !InCombat || SwordOut : !SwordOut) return;
        if (!on) Sword.Cancel();
        SwordOut = on;
    }

    private Vector2 _mouseSpot;
    private bool _byMouse;

    public static void BindSword()
    {
        PadLayout.Register(SwordAction, JoyButton.DpadRight, key: Key.Key4, use: ParkourMovement.ButtonUse.ClassMoving | ParkourMovement.ButtonUse.ClassFighting);
        PadLayout.Register(SteerAction, PadSlot.LT);
        PadLayout.Register(SwingAction, PadSlot.X);
        PadLayout.Register(BreakAction, PadSlot.B);
    }

    private void ReadySword()
    {
        BindSword();
        Sword.Fighter = Self;
        Self.Sword = Sword;
        AddChild(Sword);
        Sword.Disarmed += won => { if (!won) (SwordOut, SwordGone) = (false, FetchTime); };
        Sword.Swung += _ => _quiet = 0f;
        Sword.Met += (_, _, _) => _quiet = 0f;
    }

    // Swaps the class's own weapons for the sword, or back. Drawing it begins the combat stance
    public void ToggleSword()
    {
        if (Kit == null || !Able || SwordGone > 0f) return;
        SwordOut = !(SwordOut && InCombat);
        if (!SwordOut) { Perform("sword_away", 0.5f); return; }
        if (!InCombat) Draw();
        Striker.Cancel();
        Weapons?.Draw(Weapon.None);
    }

    // The host sends mouse movement here while Steering, instead of turning the camera
    public void SteerBy(Vector2 pixels)
    {
        _byMouse = true;
        _mouseSpot = (_mouseSpot + new Vector2(pixels.X, -pixels.Y) * MouseSteer).LimitLength(1f);
    }

    private void TickSword(float dt)
    {
        if (Kit.Fences && Pad != null) Wear();
        if (SwordGone > 0f && (SwordGone = Mathf.Max(0f, SwordGone - dt)) <= 0f && Kit.Fences && InCombat) SwordOut = true;
        if (Pad == null && Input.IsActionJustPressed(SwordAction)) ToggleSword();
        // A broken sword arm, or crawling, puts it away
        if (SwordOut && (Self.Limp(BodyZone.RightArm) || Self.Crawling))
        {
            SwordOut = false;
            if (_worn) (_worn, Self.Armed, Self.Holding) = (false, false, null);
        }
        Sword.Drawn = SwordOut && InCombat && Self.IsAlive;
        if (!Sword.Drawn) { Sword.Steering = false; return; }
        if (Weapons is { IsRaised: false } && Weapons.Current != Weapon.None) Weapons.Draw(Weapon.None);

        Sword.Able = KitHasButtons && (Motor.FreeToAct || (Kit.Fences && Motor.IsDashing)) && !Striker.IsBusy && _recover <= 0f && !Kit.HandsFull && Shover is not { IsShoving: true };
        bool was = Sword.Steering;
        Sword.Steering = Sword.Able && (Pad?.IsHeld(PadSlot.LT) ?? Input.IsActionPressed(ListensTo(PadSlot.LT, SteerAction)));
        if (Sword.Steering)
        {
            StayInCombat();
            if (!was) _mouseSpot = Sword.Spot;
            Vector2 stick = Pad != null ? Pad.Look : InputMap.HasAction(LookUpAction) && InputMap.HasAction(LookLeftAction) ? Input.GetVector(LookLeftAction, LookRightAction, LookDownAction, LookUpAction) : Vector2.Zero;
            if (Pad != null || stick.Length() > 0.15f) _byMouse = false;
            Sword.Steer = _byMouse ? _mouseSpot : stick;
        }
        if (Sword.Able && Claims(PadSlot.X) && (Pad?.IsPressed(PadSlot.X) ?? Input.IsActionJustPressed(ListensTo(PadSlot.X, SwingAction)))) { StayInCombat(); Sword.Swing(); }
        if (Sword.Able && Claims(PadSlot.B) && (Pad?.IsPressed(PadSlot.B) ?? Input.IsActionJustPressed(ListensTo(PadSlot.B, BreakAction)))) Sword.Break();
        if (Sword.Other != null) StayInCombat();
        Self.Guarding = false;
        Sword.Tick(dt);
    }

    // An enemy's sword can be taken from its hand like any other. It has another at the hip
    private void Wear()
    {
        if (Self.Holding != null && Self.Holding == Sword.Item && Self.Armed && Self.IsAlive) return;
        if (_worn && Sword.Drawn && Self.IsAlive) (SwordOut, SwordGone, Sword.Item) = (false, FetchTime, ParkourWeapons.WeaponItem.Own(Weapon.Sword));
        _worn = SwordOut && InCombat && Self.IsAlive;
        (Self.Armed, Self.Holding) = _worn ? (true, Sword.Item) : (false, null);
    }
    private bool _worn;

    private float SwordPace => !Sword.Drawn ? 1f : Sword.Other != null ? 0.15f : Sword.IsBusy || Sword.Steering ? 0.6f : 1f;

    // What the sword has a button for, or null when it hasn't
    public string SwordLabel(PadSlot slot) => VerbOn(slot) switch
    {
        null => null,
        PadSlot.LT => "Hold: steer the blade",
        PadSlot.B => Sword.IsCaught ? "" : Sword.HasCaught ? "Disarm" : "Shove free",
        _ => Sword.IsLocked ? "Mash: push" : Sword.IsCaught ? "Mash: pull free" : Sword.Steering ? "Swing from there" : "Swing",
    };

    public string SwordStatus => Sword.IsLocked ? $"Blades locked, {(Sword.Lean >= 0f ? "winning" : "losing")}" : Sword.IsCaught ? "Your blade is caught" : Sword.HasCaught ? "Their blade is caught" : null;
}
