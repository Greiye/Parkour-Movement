using System;
using System.Collections.Generic;
using Godot;

namespace WeaponCrafting;

// Works the bench with a gamepad: the left stick moves the cursor, and the buttons press what the mouse and keys would.
public partial class BenchPad : Node
{
    public WeaponBench Bench { get; set; }
    public Func<JoyButton, string> NameOf = b => b.ToString();     // for the help line
    public float Speed = 620;       // pixels a second at full tilt

    private Vector2 _at, _stick, _look;
    private readonly HashSet<Key> _walk = new();
    private float _wheel, _turn;
    private int _turning;

    public override void _Ready() => _at = GetViewport().GetVisibleRect().Size / 2;

    public override void _Input(InputEvent e)
    {
        switch (e)
        {
            case InputEventMouseMotion m: _at = m.Position; break;
            case InputEventKey or InputEventMouseButton: if (!_mine) Bench.Pad = null; break;
            case InputEventJoypadMotion { Axis: JoyAxis.LeftX } x: _stick.X = x.AxisValue; break;
            case InputEventJoypadMotion { Axis: JoyAxis.LeftY } y: _stick.Y = y.AxisValue; break;
            case InputEventJoypadMotion { Axis: JoyAxis.RightX } x: _look.X = x.AxisValue; break;
            case InputEventJoypadMotion { Axis: JoyAxis.RightY } w: _look.Y = _wheel = w.AxisValue; break;
            case InputEventJoypadButton b: Button(b.ButtonIndex, b.Pressed); break;
        }
    }

    private void Button(JoyButton button, bool down)
    {
        Bench.Pad = this;
        if (button == JoyButton.A) { Send(new InputEventMouseButton { Position = _at, GlobalPosition = _at, ButtonIndex = MouseButton.Left, Pressed = down }); return; }
        bool pull = Bench.At == Station.Bow || Bench.At == Station.Bench && Bench.CanPull;
        if (pull && down && button is JoyButton.LeftShoulder or JoyButton.RightShoulder) { Send(new InputEventKey { PhysicalKeycode = button == JoyButton.LeftShoulder ? Key.Minus : Key.Equal, Pressed = true }); return; }
        if (button is JoyButton.LeftShoulder or JoyButton.RightShoulder) { _turning = !down ? 0 : button == JoyButton.LeftShoulder ? -1 : 1; _turn = 0; return; }
        if (!down) return;
        int station = button == JoyButton.DpadLeft ? -1 : button == JoyButton.DpadRight ? 1 : 0;
        Key key = station != 0 ? Key.Key1 + Mathf.PosMod((int)Bench.At + station, 6) : Bench.At == Station.Range ? button switch
        {
            JoyButton.X => Key.F, JoyButton.Y => Key.T, JoyButton.B => Key.C, JoyButton.RightStick => Key.R, _ => Key.None,
        } : button switch
        {
            JoyButton.X => Bench.At switch { Station.Bench => Key.S, Station.Stump => Key.H, _ => Key.F },
            JoyButton.Y => Bench.At == Station.Bench ? Key.Enter : Key.R,
            JoyButton.B => Bench.At == Station.Stump ? Key.X : Key.Z,
            JoyButton.LeftStick => Key.T,
            JoyButton.RightStick => Key.G,
            _ => Key.None,
        };
        if (key != Key.None) Send(new InputEventKey { PhysicalKeycode = key, Pressed = true });
    }

    // On the range the sticks walk and look
    private void Shoot(float dt)
    {
        foreach (var (key, on) in new[] { (Key.W, _stick.Y < -0.4f), (Key.S, _stick.Y > 0.4f), (Key.A, _stick.X < -0.4f), (Key.D, _stick.X > 0.4f) })
            if (on ? _walk.Add(key) : _walk.Remove(key)) Send(new InputEventKey { PhysicalKeycode = key, Pressed = on });
        if (_look.Length() > 0.18f) Send(new InputEventMouseMotion { Position = _at, GlobalPosition = _at, Relative = _look * _look.Length() * 1100 * dt * (Bench.Range.Drawing ? 0.4f : 1) });
    }

    public string Help(WeaponBench b)
    {
        string a = NameOf(JoyButton.A), x = NameOf(JoyButton.X), y = NameOf(JoyButton.Y), back = NameOf(JoyButton.B), roll = $"{NameOf(JoyButton.LeftShoulder)}/{NameOf(JoyButton.RightShoulder)}: roll.";
        return b.At switch
        {
            Station.Bench when b.CanPull && b.Current.Ops.Count == 0 => $"{NameOf(JoyButton.LeftShoulder)}/{NameOf(JoyButton.RightShoulder)}: pull it shorter or longer.  Then hold {a} and drag to shave.  {y}: finish it without a head.",
            Station.Bow => $"{NameOf(JoyButton.LeftShoulder)}/{NameOf(JoyButton.RightShoulder)}: pull the bow shorter or longer.  {a}: press the string and grip buttons on the right.",
            Station.Range => $"Hold {a} to draw, let go to loose, tap for a quick shot.  Sticks: walk and look.  {back}: crouch.  {y}: arrow.  {x}: pick up.  Right stick in: refill.",
            Station.Bench => $"Hold {a} and drag to shave ({(b.Current?.Grain == -1 ? "right to left" : "left to right")} follows the grain).  Right stick: pressure {b.Pressure * 100:F0}%.  {roll}  {x}: saw at the cursor.  {back}: undo.",
            Station.Mat when b.Current?.Blank == Blank.Cobble => $"Hold {a} on the stone to tap a groove.  {roll}  {back}: undo.",
            Station.Mat => $"Hold {a} near the edge, let go to strike.  Right stick: angle {b.Angle:F0} deg.  L3: {(b.Antler ? "antler tine" : "hammerstone")}.  {x}: turn over.  {y}: other edge.  {back}: undo.",
            Station.Bind => $"Hold {a} to pull the binding tight, let go to tie. Past the red mark it snaps.",
            _ => $"{a}: strike.  {y}: tighten.  {x}: rework the head.  {back}: take apart.",
        } + "  D-pad: next place.";
    }

    private bool _mine;
    private void Send(InputEvent e) { _mine = true; GetViewport().PushInput(e, true); _mine = false; }

    public override void _Process(double dt)
    {
        if (Bench.At == Station.Range) { Shoot((float)dt); return; }
        float tilt = Mathf.Min(1, _stick.Length());
        if (tilt > 0.18f)
        {
            // Slow near the middle, for small careful work
            Vector2 size = GetViewport().GetVisibleRect().Size;
            Bench.Pad = this;
            _at = (_at + _stick.Normalized() * tilt * tilt * Speed * (float)dt).Clamp(Vector2.Zero, size);
            GetViewport().WarpMouse(_at);
            Send(new InputEventMouseMotion { Position = _at, GlobalPosition = _at });
        }
        if (Mathf.Abs(_wheel) > 0.5f && (_turn -= (float)dt) <= 0)
        {
            _turn = 0.15f;
            Send(new InputEventMouseButton { Position = _at, GlobalPosition = _at, ButtonIndex = _wheel < 0 ? MouseButton.WheelUp : MouseButton.WheelDown, Pressed = true });
        }
        if (_turning != 0 && (_turn -= (float)dt) <= 0) { _turn = 0.12f; Send(new InputEventKey { PhysicalKeycode = _turning < 0 ? Key.Q : Key.E, Pressed = true }); }
    }
}
