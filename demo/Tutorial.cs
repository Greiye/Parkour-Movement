using System;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// Eight short lessons. Each waits until the player has done it, then the next begins.
public partial class Tutorial : CanvasLayer
{
    public DemoPlayer Player { get; init; }

    private sealed record Lesson(string Text, string Station, string Class, Func<bool> Done, LocomotionMode? Mode = null);

    public int Step { get; private set; }
    public int Count => _lessons.Length;
    public bool Finished => Step >= _lessons.Length;
    public string Text => _text.Text;

    private Lesson[] _lessons;
    private Label _text;
    private Vector3 _from;
    private float _turned, _yaw, _praise;
    private bool _vaulted, _jumped, _climbed, _slid, _struck, _dodged, _shoved, _tried, _reloaded, _parkour, _freerun;

    public override void _Ready()
    {
        Layer = 40;
        AddChild(_text = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        _text.AnchorLeft = 0.2f; _text.AnchorRight = 0.8f; _text.OffsetTop = 70f;
        _text.AddThemeFontSizeOverride("font_size", 24);
        _text.AddThemeConstantOverride("outline_size", 8);
        _text.AddThemeColorOverride("font_outline_color", Colors.Black);

        var motor = Player.Motor;
        motor.VaultStarted += OnVault; motor.MantleStarted += OnClimb; motor.LedgeGrabbed += OnClimb; motor.SlideStarted += OnSlide;
        Player.Jumped += OnJump;
        Player.Classes.Striker.Started += OnStrike;
        Player.Classes.Shover.Shoved += OnShove;
        _lessons =
        [
            new("Move with the left stick and look round with the right", "Walk, run, sprint", "None", () => Player.GlobalPosition.DistanceTo(_from) > 3f && _turned > 0.8f, LocomotionMode.Default),
            new("Run at the low walls. In Default mode you vault by yourself", "Vault", "None", () => _vaulted, LocomotionMode.Default),
            new("{freerun} changes the mode. Go through Parkour and Free-running: the sign at the top shows which is on", "Walk, run, sprint", "None", () => _parkour && _freerun, LocomotionMode.Default),
            new("In Parkour mode every move is yours to make. {jump} jumps", "Walk, run, sprint", "None", () => _jumped, LocomotionMode.Parkour),
            new("Climb a box with {jump}, then run and slide with {slide}", "Mantle", "None", () => _climbed && _slid),
            new("{shared_lock} draws your weapons and locks on. Then try {jump}: in a fight nobody jumps", "Class arena", "Fighter", () => _tried),
            new("Strike, duck with {class_a} or dodge, and run into them to push. Watch stamina, and balance on the yellow line", "Class arena", "Fighter", () => _struck && _dodged && _shoved),
            new("Hold {weapon_next}, point at the pistol and let go. Fire, then {reload} reloads; hold it to look at the magazine", "Pistol", "None", () => _reloaded),
        ];
        Begin(0);
    }

    public override void _ExitTree()
    {
        var motor = Player.Motor;
        motor.VaultStarted -= OnVault; motor.MantleStarted -= OnClimb; motor.LedgeGrabbed -= OnClimb; motor.SlideStarted -= OnSlide;
        Player.Jumped -= OnJump;
        if (!IsInstanceValid(Player.Classes)) return;
        Player.Classes.Striker.Started -= OnStrike;
        Player.Classes.Shover.Shoved -= OnShove;
    }

    private void OnVault() => _vaulted = true;
    private void OnClimb() => _climbed = true;
    private void OnSlide() => _slid = true;
    private void OnJump() => _jumped = true;
    private void OnStrike(Strike strike) => _struck = true;
    private void OnShove(Combatant foe) => _shoved = true;

    public void Begin(int step)
    {
        Step = step;
        _vaulted = _jumped = _climbed = _slid = _struck = _dodged = _shoved = _tried = _reloaded = _parkour = _freerun = false;
        _turned = 0f;
        if (Finished) { _text.Text = "That is all of it. The pause menu has the map, every station and every move"; _praise = 5f; Player.UseClass("None"); return; }
        var lesson = _lessons[step];
        Player.UseClass(lesson.Class);
        GetParent().GetNode<TestStations>("Stations").Go(Math.Max(0, Array.FindIndex(TestStations.All, s => s.Title.StartsWith(lesson.Station))));
        Player.Task = "";
        if (lesson.Mode is { } mode) Player.Motor.Mode = mode;
        (_from, _yaw) = (Player.GlobalPosition, Player.Rotation.Y);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_praise > 0f)
        {
            if ((_praise -= (float)delta) > 0f) return;
            if (Finished) { QueueFree(); return; }
            Begin(Step + 1);
            return;
        }
        if (Finished) return;
        _text.Text = $"{Step + 1} of {Count}: {MoveList.Fill(_lessons[Step].Text, Player.UsingPad)}";
        _turned += Mathf.Abs(Mathf.AngleDifference(_yaw, Player.Rotation.Y));
        _yaw = Player.Rotation.Y;
        _parkour |= Player.Motor.Mode == LocomotionMode.Parkour;
        _freerun |= Player.Motor.Mode == LocomotionMode.Freerun;
        _dodged |= Player.Classes.Avoiding != Avoid.None;
        _tried |= Player.Classes.InCombat && Player.Classes.BlocksJump && Input.IsActionJustPressed("jump");
        _reloaded |= Player.Weapons.Current == Weapon.Pistol && Player.Weapons.IsReloading;
        if (!_lessons[Step].Done()) return;
        _text.Text = "Good";
        _praise = 1.2f;
    }
}
