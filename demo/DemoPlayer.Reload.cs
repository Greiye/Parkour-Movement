using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Reloading by hand, and the sign for the way of moving.
public partial class DemoPlayer
{
    public const string ReloadAction = "reload";
    private const float HoldToCheck = 0.35f;
    private float _reloadHeld = -1f;
    public ModeLight ModeLight { get; private set; }

    private static void AddReload()
    {
        if (InputMap.HasAction(ReloadAction)) return;
        InputMap.AddAction(ReloadAction, 0.5f);
        InputMap.ActionAddEvent(ReloadAction, new InputEventKey { PhysicalKeycode = Key.R, Device = -1 });
        InputMap.ActionAddEvent(ReloadAction, new InputEventJoypadButton { ButtonIndex = JoyButton.B, Device = -1 });
    }

    // With the pistol out the button is the gun's: a tap reloads and holding it looks how full the magazine is. Otherwise it changes the mode
    private void ReadReload(float dt)
    {
        bool gun = Weapons.Current == Weapon.Pistol && Classes.Kit == null;
        if (Classes.Kit == null) Motor.FreerunAction = gun ? ClassController.Unused : "freerun";
        if (!gun) { _reloadHeld = -1f; return; }
        if (Input.IsActionJustPressed(ReloadAction)) _reloadHeld = 0f;
        if (_reloadHeld < 0f) return;
        if (!Input.IsActionPressed(ReloadAction)) { _reloadHeld = -1f; if (Weapons.TryReload()) Flash("Reload"); }
        else if ((_reloadHeld += dt) >= HoldToCheck) { _reloadHeld = -1f; Animator.PlayMove("mag_check", 0.6f); Flash(MagazineLook()); Classes.Say(MagazineLook()); }
    }

    private string MagazineLook() => ((float)Weapons.Ammo / Weapons.MagazineSize) switch
    {
        <= 0f => "Magazine: empty", < 0.3f => "Magazine: nearly empty", < 0.6f => "Magazine: about half", < 1f => "Magazine: nearly full", _ => "Magazine: full",
    };
}

// Top left of the screen's middle: nothing to see in Default, a chevron in Parkour, a ring in Free-running. Dim while jumping is off.
public partial class ModeLight : Control
{
    public DemoPlayer Player { get; init; }
    public string Shows => Player.Motor.Mode switch { LocomotionMode.Parkour => "PARKOUR", LocomotionMode.Freerun when Player.Motor.IsFreerunning => "FREE-RUNNING", _ => "" };
    public bool Dimmed => Player.Classes.BlocksJump || Player.Weapons.IsAiming;
    private (string, bool) _drawn = ("?", false);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.CenterTop);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    public override void _Process(double delta)
    {
        if (_drawn == (Shows, Dimmed)) return;
        _drawn = (Shows, Dimmed);
        QueueRedraw();
    }

    public override void _Draw()
    {
        var (word, dim) = _drawn;
        if (word is "" or "?") return;
        bool parkour = word == "PARKOUR";
        Color color = (parkour ? new Color(0.35f, 0.75f, 1f) : new Color(1f, 0.6f, 0.2f)) with { A = dim ? 0.3f : 1f };
        Vector2 at = new(-70f, 34f);
        if (parkour) DrawPolyline([at + new Vector2(-9f, 6f), at + new Vector2(0f, -7f), at + new Vector2(9f, 6f)], color, 4f, true);
        else DrawArc(at, 9f, 0f, Mathf.Tau, 24, color, 4f, true);
        DrawStringOutline(ThemeDB.FallbackFont, at + new Vector2(20f, 6f), word, HorizontalAlignment.Left, -1, 18, 6, Colors.Black);
        DrawString(ThemeDB.FallbackFont, at + new Vector2(20f, 6f), word, HorizontalAlignment.Left, -1, 18, color);
    }
}
