using System.Linq;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// The next-weapon button: a tap draws the next one, holding it opens a wheel. The right stick picks and letting go draws. Nothing pauses.
public partial class DemoPlayer
{
    private const float HoldForWheel = 0.25f;
    private float _wheelHeld = -1f;
    public WeaponWheel Wheel { get; private set; }

    private void ReadWheel(float dt)
    {
        Weapons.HostStepsThrough = Classes.Kit == null;
        if (Classes.Kit != null || !InputMap.HasAction(Weapons.NextAction)) { Wheel.Close(); _wheelHeld = -1f; return; }
        if (Input.IsActionJustPressed(Weapons.NextAction)) _wheelHeld = 0f;
        if (_wheelHeld < 0f) return;
        if (Input.IsActionPressed(Weapons.NextAction))
        {
            if ((_wheelHeld += dt) >= HoldForWheel && !Wheel.IsOpen) Wheel.Open([null, .. Weapons.Items.Where(i => i.Slot != Weapon.Knife || i.Count > 0)], Weapons.Item);
            if (Wheel.IsOpen) Wheel.Point(Classes.LookStick);
            return;
        }
        _wheelHeld = -1f;
        if (!Wheel.IsOpen) { Weapons.DrawNext(); return; }
        if (Wheel.Picked is { } item) Weapons.Draw(item); else Weapons.Draw(Weapon.None);
        Wheel.Close();
    }
}

public partial class WeaponWheel : Control
{
    private const float Inner = 60f, Outer = 150f;

    public bool IsOpen { get; private set; }
    public WeaponItem[] Items { get; private set; } = [];       // null is empty hands, at the top
    public int Index { get; private set; }
    public WeaponItem Picked => IsOpen ? Items[Index] : null;

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
    }

    public void Open(WeaponItem[] items, WeaponItem now)
    {
        (Items, IsOpen, Visible) = (items, true, true);
        Index = Mathf.Max(0, System.Array.IndexOf(items, now));
        QueueRedraw();
    }

    public void Close() => IsOpen = Visible = false;

    // The stick, up being -Y. At rest the pick stays
    public void Point(Vector2 stick)
    {
        if (stick.Length() < 0.5f) return;
        int index = Mathf.PosMod(Mathf.RoundToInt(Mathf.Atan2(stick.X, -stick.Y) / Mathf.Tau * Items.Length), Items.Length);
        if (index == Index) return;
        Index = index;
        QueueRedraw();
    }

    public override void _Draw()
    {
        Vector2 middle = Size * 0.5f;
        float each = Mathf.Tau / Items.Length;
        for (int i = 0; i < Items.Length; i++)
        {
            float at = i * each - Mathf.Pi * 0.5f, half = each * 0.5f - 0.03f;
            var color = i == Index ? new Color(0.35f, 0.75f, 1f, 0.85f) : new Color(0.05f, 0.07f, 0.1f, 0.72f);
            DrawArc(middle, (Inner + Outer) * 0.5f, at - half, at + half, 32, color, Outer - Inner, true);
            string name = Items[i] == null ? "Empty hands" : Items[i].Name;
            DrawString(ThemeDB.FallbackFont, middle + Vector2.FromAngle(at) * (Inner + Outer) * 0.5f + new Vector2(-60f, 5f), name, HorizontalAlignment.Center, 120f, 15, i == Index ? Colors.Black : Colors.White);
        }
    }
}
