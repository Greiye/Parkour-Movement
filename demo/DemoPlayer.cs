using System;
using Godot;
using ParkourMovement;

// Third-person test controller for ParkourMotor. Not part of the module.
public partial class DemoPlayer : CharacterBody3D
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public Node3D CameraPivot { get; set; }
    [Export] public Node3D Visual { get; set; }
    [Export] public Label Hud { get; set; }
    [Export] public CaptureTool.CaptureTool Capture { get; set; }

    [Export] public float BaseRunSpeed { get; set; } = 7f;
    [Export] public float BaseAirLerp { get; set; } = 3f;
    [Export] public float GroundLerp { get; set; } = 12f;
    [Export] public float JumpVelocity { get; set; } = 5f;
    [Export] public float MouseSensitivity { get; set; } = 0.003f;
    [Export] public float VisualHeight { get; set; } = 1.8f;
    [Export] public float ModelHeight { get; set; } = 2.79f; // height of the imported model, feet at its origin

    public event Action Jumped;

    private float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private Vector3 _spawn;
    private string _lastEvent = "-";
    private float _eventTimer;

    public override void _Ready()
    {
        _spawn = GlobalPosition;
        Motor.Agility ??= new ParkourAgility();
        Input.MouseMode = Input.MouseModeEnum.Captured;
        // Skinned mesh AABBs ignore the skeleton's scale, so size from the known model height
        Visual.Scale = Vector3.One * (VisualHeight / ModelHeight);
        CameraPivot.GetNode<SpringArm3D>("SpringArm").AddExcludedObject(GetRid());

        if (Capture != null)
            Capture.Tag = () => $"agility{Motor.Row.Rating}" + (_eventTimer > 0f ? "-" + _lastEvent.ToLower().Replace(' ', '-') : "");

        Motor.Dashed += () => Flash("Dash");
        Motor.WallKicked += () => Flash("Wall kick");
        Motor.MantleStarted += () => Flash("Mantle");
        Motor.SlideStarted += () => Flash("Slide");
        Motor.WallRunStarted += () => Flash("Wall run");
        Motor.Rolled += () => Flash("Roll");
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseMotion m && Input.MouseMode == Input.MouseModeEnum.Captured)
        {
            RotateY(-m.Relative.X * MouseSensitivity);
            Vector3 r = CameraPivot.Rotation;
            r.X = Mathf.Clamp(r.X - m.Relative.Y * MouseSensitivity, -1.2f, 0.6f);
            CameraPivot.Rotation = r;
        }
        if (e.IsActionPressed("ui_cancel"))
            Input.MouseMode = Input.MouseModeEnum.Visible;
        if (e is InputEventMouseButton { Pressed: true })
            Input.MouseMode = Input.MouseModeEnum.Captured;

        if (e.IsActionPressed("agility_up")) Motor.Agility.Rating = Mathf.Min(Motor.Agility.Rating + 1, AgilityTable.Max);
        if (e.IsActionPressed("agility_down")) Motor.Agility.Rating = Mathf.Max(Motor.Agility.Rating - 1, AgilityTable.Min);
        if (e.IsActionPressed("reset")) Respawn();
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Vector2 input = Input.GetVector("left", "right", "forward", "backward");
        Vector3 wishDir = (GlobalBasis * new Vector3(input.X, 0f, input.Y)).Normalized();

        Vector3 v = Velocity;
        float speed = Motor.ScaleGroundSpeed(BaseRunSpeed);
        float lerp = IsOnFloor() ? GroundLerp : Motor.ScaleAirControl(BaseAirLerp);
        Vector3 target = wishDir * speed;
        v.X = Mathf.Lerp(v.X, target.X, 1f - Mathf.Exp(-lerp * dt));
        v.Z = Mathf.Lerp(v.Z, target.Z, 1f - Mathf.Exp(-lerp * dt));
        if (!IsOnFloor()) v.Y -= _gravity * dt;

        var step = Motor.Step(delta, v, wishDir);
        if (!step.TookOver)
        {
            v = step.Velocity;
            if (!step.JumpConsumed && Input.IsActionJustPressed("jump") && IsOnFloor())
            {
                v.Y = JumpVelocity;
                Jumped?.Invoke();
            }
            Velocity = v;
            MoveAndSlide();
        }

        if (GlobalPosition.Y < -20f) Respawn();
        UpdateHud(dt);
    }

    private void Respawn()
    {
        GlobalPosition = _spawn;
        Velocity = Vector3.Zero;
        Motor.CancelAll();
    }

    private void UpdateHud(float dt)
    {
        if (Hud == null) return;
        if (_eventTimer > 0f) _eventTimer -= dt;
        var row = Motor.Row;
        Vector3 flat = new Vector3(Velocity.X, 0f, Velocity.Z);
        Hud.Text =
            $"Agility {row.Rating} ({row.Label})   [ / ] to change\n" +
            $"Unlocked: {string.Join(", ", row.Unlocked)}\n" +
            $"Speed {flat.Length():0.0} m/s   Mantle reach {row.MantleMaxHeight:0.00} m above feet\n" +
            $"Wall kicks {row.WallKicks}   Air dashes {row.AirDashes}   Dash cooldown {row.DashCooldown:0.0}s\n" +
            $"Slide {row.SlideTime:0.00}s   Wall runs {row.WallRuns} x {row.WallRunTime:0.0}s\n" +
            $"Last: {(_eventTimer > 0f ? _lastEvent : "-")}\n" +
            "WASD move, Space jump, E dash, C or Ctrl slide (while running), R reset, Esc free mouse\n" +
            "P photo, V record, H hide this";
    }

    private void Flash(string name) { _lastEvent = name; _eventTimer = 1.2f; }
}
