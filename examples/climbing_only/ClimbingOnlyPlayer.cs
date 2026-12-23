using Godot;
using ParkourMovement;

// The smallest useful controller: walk, run, sprint, jump, crouch and climb. No vaults, dashes, wall moves or flips.
// Copy this file and addons/parkour_movement into a game to start from. It needs no model, animations or weapons.
public partial class ClimbingOnlyPlayer : CharacterBody3D
{
    [Export] public int Agility { get; set; } = 10;
    [Export] public float RunSpeed { get; set; } = 5.5f;
    [Export] public float JumpSpeed { get; set; } = 5f;

    public ParkourMotor Motor { get; private set; }

    private ParkourCamera _camera;
    private readonly float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

    public override void _Ready()
    {
        var collider = new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.35f, Height = 1.8f }, Position = Vector3.Up * 0.9f };
        AddChild(collider);
        var visual = new Node3D();  // put your character here
        AddChild(visual);
        visual.AddChild(new MeshInstance3D { Mesh = new CapsuleMesh { Radius = 0.3f, Height = 1.8f }, Position = Vector3.Up * 0.9f });

        // The one line that picks the layers
        AddChild(Motor = new ParkourMotor { Body = this, Collider = collider, Agility = new ParkourAgility { Rating = Agility }, Moves = MoveSet.Climbing });

        var smoother = new MotionSmoother { Motor = Motor };
        AddChild(smoother);
        var arm = new SpringArm3D { Margin = 0.2f };
        var lens = new Camera3D { Current = true };
        arm.AddChild(lens);
        _camera = new ParkourCamera { Body = this, Motor = Motor, Visual = visual, Arm = arm, Camera = lens, Smoother = smoother };
        _camera.AddChild(arm);
        AddChild(_camera);
        AddChild(new GripMeter { Motor = Motor });
        AddChild(new StaminaMeter { Motor = Motor });
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true }) Input.MouseMode = Input.MouseModeEnum.Captured;
        if (e.IsActionPressed("ui_cancel")) Input.MouseMode = Input.MouseModeEnum.Visible;
        if (e is not InputEventMouseMotion m || Input.MouseMode != Input.MouseModeEnum.Captured) return;
        RotateY(-m.Relative.X * 0.003f);
        _camera.AddPitch(-m.Relative.Y * 0.003f);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Vector2 stick = Input.GetVector("look_left", "look_right", "look_up", "look_down");
        RotateY(-stick.X * 3f * dt);
        _camera.AddPitch(-stick.Y * 2f * dt);

        Vector2 input = Input.GetVector("left", "right", "forward", "backward");
        Vector3 wish = Motor.Stagger((GlobalBasis * new Vector3(input.X, 0f, input.Y)).Normalized());
        bool sprint = input.Y < -0.3f && Input.IsActionPressed("sprint");
        float speed = sprint ? Motor.ScaleSprintSpeed(RunSpeed) : Motor.ScaleGroundSpeed(RunSpeed) * Mathf.Min(input.Length(), 1f);

        Vector3 v = Velocity;
        float follow = 1f - Mathf.Exp(-(IsOnFloor() ? 12f : Motor.ScaleAirControl(3f)) * dt);
        v.X = Mathf.Lerp(v.X, wish.X * speed, follow);
        v.Z = Mathf.Lerp(v.Z, wish.Z * speed, follow);
        if (!IsOnFloor()) v.Y -= _gravity * dt;

        var step = Motor.Step(delta, v, wish);
        if (step.TookOver) return;
        v = step.Velocity;
        if (step.Jump) v.Y = JumpSpeed * Motor.JumpScale();
        Velocity = v;
        MoveAndSlide();
    }
}
