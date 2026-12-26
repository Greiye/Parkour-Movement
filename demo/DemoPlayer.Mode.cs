using System;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Debug and normal play, and the health kits.
public partial class DemoPlayer
{
    public HealthKits Kits { get; private set; }
    public const string HealAction = "heal";
    private static readonly Stat[] AllStats = Enum.GetValues<Stat>();
    private static readonly Vector3[] KitSpots = [Arena + new Vector3(8f, -0.1f, 2f), SwordYard + new Vector3(4.5f, -0.1f, 1f)];

    private (int Agility, int[] Stats)? _own;       // what they were before debug mode
    private CanvasLayer _debugMark;

    private void SetUpMode()
    {
        GameMode.StartIn(GetTree().CurrentScene);
        if (GameMode.Debug) _lineUp = EveryWeapon;
        if (!InputMap.HasAction(HealAction))
        {
            InputMap.AddAction(HealAction, 0.5f);
            InputMap.ActionAddEvent(HealAction, new InputEventKey { PhysicalKeycode = Key.J, Device = -1 });
            InputMap.ActionAddEvent(HealAction, new InputEventJoypadButton { ButtonIndex = JoyButton.DpadUp, Device = -1 });
        }
        AddChild(Kits = new HealthKits { Classes = Classes, Action = HealAction });
        Kits.Started += () => { Flash("Patching up"); HitSounds.Play("seize", GlobalPosition + Vector3.Up, -8f, 1.3f); };
        Kits.Finished += () => Flash("Patched up");
        Kits.Refused += why => { Flash(why); Classes.Say(why); };
        Kits.Stopped += why => Flash($"Kit put away: {why.ToLower()}");
        AddChild(new KitInHand { Kits = Kits, Ik = Weapons.Ik, Skeleton = Weapons.Skeleton });
        foreach (var at in KitSpots) GetParent().CallDeferred(Node.MethodName.AddChild, new HealthKitPickup { Position = at, Player = this });

        AddChild(_debugMark = new CanvasLayer { Layer = 5 });
        var mark = new Label { Text = "DEBUG", HorizontalAlignment = HorizontalAlignment.Right };
        mark.AddThemeFontSizeOverride("font_size", 20);
        mark.AddThemeColorOverride("font_color", new Color(1f, 0.78f, 0.2f));
        mark.AddThemeColorOverride("font_outline_color", Colors.Black);
        mark.AddThemeConstantOverride("outline_size", 6);
        _debugMark.AddChild(mark);
        mark.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.TopRight, Control.LayoutPresetMode.Minsize, 16);
        mark.GrowHorizontal = Control.GrowDirection.Begin;
        mark.OffsetTop += 48f;      // under the capture buttons

        GameMode.Changed += ApplyMode;
        TreeExiting += () => GameMode.Changed -= ApplyMode;
        ApplyMode();
    }

    public bool ShowsDebug => _debugMark.Visible;

    private void ApplyMode()
    {
        bool debug = GameMode.Debug;
        var self = Classes.Self;
        if (debug)
        {
            _own ??= (Classes.Kit != null ? Classes.PlainAgility : Motor.Agility.Rating, AllStats.Select(s => self.Stats[s]).ToArray());
            self.Wounds.Reset();
            Motor.Agility.Rating = AgilityTable.Max;
            foreach (var stat in AllStats) self.Stats[stat] = CharacterStats.Max;
        }
        else if (_own is { } own)
        {
            Classes.PlainAgility = own.Agility;
            Motor.Agility.Rating = Classes.Kit?.Definition.Agility ?? own.Agility;
            for (int i = 0; i < AllStats.Length; i++) self.Stats[AllStats[i]] = own.Stats[i];
            _own = null;
        }
        self.Endless = Kits.Infinite = Weapons.InfiniteAmmo = Weapons.InfiniteKnives = RangerKit.EndlessArrows = debug;
        if (!debug) Weapons.Restock();
        Pad.ShowStatus = _debugMark.Visible = debug;
    }

    private void HoldMode()
    {
        if (GameMode.Debug) Motor.RestoreStamina();
        Pad.HideBars = GameMode.InCity;
        Animator.Meter.Always = !GameMode.InCity;
        Animator.Meter.Hidden = GameMode.InCity;
    }
}
