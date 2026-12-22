using Godot;
using ParkourMovement;

// Plays the soldier's clips from the demo player's movement and ParkourMotor events.
public partial class SoldierAnimator : Node
{
    [Export] public DemoPlayer Player { get; set; }
    [Export] public float TurnSpeed { get; set; } = 14f;

    public string Current { get; private set; } = "";

    private AnimationPlayer _anim;
    private float _lock;       // seconds a one-shot clip holds before movement clips resume
    private string _airClip = "jump_air";
    private float _airTime;
    private bool _wasAirborne;

    public override void _Ready()
    {
        _anim = (AnimationPlayer)Player.Visual.FindChildren("*", "AnimationPlayer", true, false)[0];
        foreach (var name in new[] { "idle", "slow_walk", "walk", "jog", "sprint", "jump_air", "wall_kick_air", "slide", "wall_run_left", "wall_run_right", "ledge_hang" })
            _anim.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;

        var motor = Player.Motor;
        SetUpHands(motor);
        motor.Dashed += () => OneShot("dash", 0.35f, 1.1f, motor.ScaleDuration(0.4f));
        motor.WallKicked += () => { OneShot("wall_kick", 0.12f, 0.96f, 0.5f); _airClip = "wall_kick_air"; };
        motor.SlideStarted += () => OneShot("slide_start", 0.2f, 0.45f, 0.18f);
        motor.SlideEnded += () => _lock = 0f;
        motor.WallRunStarted += () => { _lock = 0f; _airClip = "jump_air"; };
        motor.RollEnded += () => { if (Current == "roll") _lock = 0f; };
        motor.MantleStarted += () => OneShot("mantle", 0f, 0.62f, motor.ScaleDuration(motor.MantleBaseDuration));
        motor.MantleEnded += () => { _lock = 0f; _wasAirborne = false; _airTime = 0f; };
        motor.Rolled += () => { OneShot("roll", 0.5f, 1.3f, motor.ScaleDuration(motor.RollBaseDuration)); _wasAirborne = false; };
        motor.LedgeGrabbed += () => _lock = 0f;
        motor.LedgeJumped += () => OneShot("ledge_jump", 0f, 0.7f, motor.ScaleDuration(motor.LedgeJumpBaseDuration));
        motor.LedgeClimbStarted += () => OneShot("ledge_climb", 0f, 2.6f, motor.ScaleDuration(motor.LedgeClimbBaseDuration));
        motor.LedgeClimbEnded += () => { _lock = 0f; _wasAirborne = false; _airTime = 0f; };
        motor.LedgeReleased += () => { _lock = 0f; _airClip = "jump_air"; };
        Player.Jumped += () => OneShot("jump_start", 0.2f, 0.9f, 0.45f);
    }

    private void SetUpHands(ParkourMotor motor)
    {
        var skeleton = (Skeleton3D)Player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        var ik = new HandIK();
        skeleton.AddChild(ik);
        AddChild(new LedgeHands { Motor = motor, Ik = ik });
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        var motor = Player.Motor;
        Vector3 v = Player.Velocity;
        float speed = new Vector2(v.X, v.Z).Length();

        Turn(dt, v, speed, motor);
        LeanToWall(dt, motor);

        bool onFloor = Player.IsOnFloor();
        _airTime = onFloor || motor.IsMantling || motor.IsOnLedge ? 0f : _airTime + dt;
        if (_lock > 0f) _lock -= dt;

        if (motor.IsOnLedge)
        {
            if (motor.IsHanging) Play("ledge_hang", 1f, 0.15f);
            _wasAirborne = true;
            return;
        }
        if (motor.IsWallRunning)
        {
            bool wallOnRight = Player.Velocity.Cross(Vector3.Up).Dot(motor.WallNormal) < 0f;
            _wasAirborne = true;
            Play(wallOnRight ? "wall_run_right" : "wall_run_left", speed / 5f, 0.12f);
            return;
        }
        if (motor.IsSliding)
        {
            if (_lock <= 0f) Play("slide", 1f, 0.1f);
            return;
        }

        // Touching down ends a jump clip early, but not a roll or dash
        if (onFloor && Current == "wall_kick") _lock = 0f;
        if (_lock > 0f || motor.IsMantling) return;

        if (_airTime > 0.1f)
        {
            _wasAirborne = true;
            Play(_airClip, 1f, 0.2f);
            return;
        }
        if (!onFloor) return;

        _airClip = "jump_air";
        bool landed = _wasAirborne;
        _wasAirborne = false;

        // Each gait holds on a little past its threshold, so it doesn't flicker at the edge
        bool Above(float limit, params string[] faster) => speed > limit - (System.Array.IndexOf(faster, Current) >= 0 ? 0.15f : 0f);
        if (speed > 4f && (Player.IsSprinting || Above(6.8f, "sprint"))) Play("sprint", speed / 6.5f, 0.15f);
        else if (Above(2.4f, "jog", "sprint")) Play("jog", speed / 4.7f, 0.2f);
        else if (Above(1.1f, "walk", "jog", "sprint")) Play("walk", speed / 1.3f, 0.2f);
        else if (speed > 0.15f) Play("slow_walk", Mathf.Max(speed / 0.9f, 0.4f), 0.25f);
        else if (landed) OneShot("land", 0.15f, 1.3f, 0.6f);
        else Play("idle", 1f, 0.25f);
    }

    // The body hangs clear of the wall so its collider fits; the model itself hangs close to it.
    private void LeanToWall(float dt, ParkourMotor motor)
    {
        Vector3 goal = Vector3.Zero;
        if (motor.IsOnLedge)
        {
            float close = motor.IsLedgeClimbing ? 1f - motor.LedgeProgress : 1f;
            goal = Player.GlobalBasis.Inverse() * -motor.LedgeNormal * (motor.HangDistance - 0.17f) * close;
        }
        Player.Visual.Position = Player.Visual.Position.Lerp(goal, 1f - Mathf.Exp(-18f * dt));
    }

    // Face the direction of travel; face the ledge while mantling or hanging.
    private void Turn(float dt, Vector3 velocity, float speed, ParkourMotor motor)
    {
        bool mantling = motor.IsMantling || motor.IsOnLedge;
        if (!mantling && speed < 0.5f) return;
        Vector3 local = motor.IsOnLedge ? Player.GlobalBasis.Inverse() * -motor.LedgeNormal : mantling ? Vector3.Forward : Player.GlobalBasis.Inverse() * velocity;
        float yaw = Mathf.Atan2(local.X, local.Z);
        Vector3 r = Player.Visual.Rotation;
        r.Y = Mathf.LerpAngle(r.Y, yaw, 1f - Mathf.Exp(-TurnSpeed * dt));
        Player.Visual.Rotation = r;
    }

    private void Play(string clip, float rate, float blend)
    {
        if (Current != clip) _anim.Play(clip, blend);
        _anim.SpeedScale = rate;
        Current = clip;
    }

    // Play clip from..to (seconds in the clip) over the given duration.
    private void OneShot(string clip, float from, float to, float duration)
    {
        _anim.Play(clip, 0.08);
        _anim.Seek(from, true);
        _anim.SpeedScale = (to - from) / duration;
        _lock = duration;
        Current = clip;
    }
}
