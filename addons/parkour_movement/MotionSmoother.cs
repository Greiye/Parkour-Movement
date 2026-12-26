using Godot;

namespace ParkourMovement;

// Hides the joins between moves. The motor puts the body exactly where a move needs it, which can stop or turn it in
// one frame; this gives the model and camera an offset that carries the old motion on for a moment and settles.
// It also fills in the frames between physics ticks on fast screens. The collision body is never affected.
[GlobalClass]
public partial class MotionSmoother : Node
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float Stiffness { get; set; } = 10f;        // higher settles sooner
    [Export] public float MaxOffset { get; set; } = 0.2f;       // metres

    // World space: add it to where the model and camera would otherwise be
    public Vector3 Offset { get; private set; }

    // Radians to turn the view by, about the vertical: the part of the host's last turn that the screen hasn't come to yet
    public float YawOffset { get; private set; }
    private float _turn;

    // For a host that turns the body itself on physics ticks, e.g. to face a target: how far, every tick
    public void Turned(float radians) => _turn = radians;

    private Vector3 _last, _move, _drift, _lastDrift, _driftSpeed, _before;
    private int _state;
    private bool _joined, _placed;

    public override void _Ready()
    {
        ProcessPriority = -10;          // before whatever draws the model
        ProcessPhysicsPriority = 100;   // after the body has moved
    }

    private int State() => Motor.IsMantling ? 1 : Motor.IsLedgeJumping ? 2 : Motor.IsLedgeClimbing ? 3 : Motor.IsOnLedge ? 4
        : Motor.IsVaulting ? 5 : Motor.IsSteppingUp ? 6 : Motor.IsOnBar ? 7 : Motor.IsOnPole ? 8 : Motor.IsOnZip ? 9 : Motor.IsClimbingPipe ? 10 : Motor.IsOnPipe ? 11 : Motor.IsCornerSwinging ? 12 : 0;

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Vector3 at = Motor.Body.GlobalPosition, move = at - _last;
        _last = at;
        int state = State();
        if (!_placed || !Enabled || Motor.IsRagdolling || move.Length() > 0.8f) // a respawn is not a movement
        {
            _placed = true;
            _move = _drift = _lastDrift = _driftSpeed = Vector3.Zero;
            _joined = false;
            _state = state;
            return;
        }
        _lastDrift = _drift;
        if (_joined)
        {
            _joined = false;
            _driftSpeed += (_before - move / dt).LimitLength(8f);
        }
        if (state != _state)
        {
            // The first tick of a move may stand still, so its speed is only known on the next
            _state = state;
            _before = _move / dt;
            _drift += _move - move;
            _joined = true;
        }
        _move = move;
        _driftSpeed += (-2f * Stiffness * _driftSpeed - Stiffness * Stiffness * _drift) * dt;
        _drift = (_drift + _driftSpeed * dt).LimitLength(MaxOffset);
    }

    public override void _Process(double delta)
    {
        float left = 1f - Mathf.Clamp((float)Engine.GetPhysicsInterpolationFraction(), 0f, 1f);
        YawOffset = Enabled ? -_turn * left : 0f;
        Offset = Enabled ? _drift - (_move + _drift - _lastDrift) * left : Vector3.Zero; // both trail by the same part of a tick
    }
}
