using System;
using Godot;

namespace ParkourMovement;

// Landing rolls, in the direction the body is falling.
public partial class ParkourMotor
{
    [ExportGroup("Roll")]
    [Export] public float RollMinFallSpeed { get; set; } = 6f;
    [Export] public float RollSpeed { get; set; } = 5f;         // slowest a roll travels
    [Export] public float RollBaseDuration { get; set; } = 0.6f;
    [Export] public float RollFollowSpeed { get; set; } = 2.5f;  // slower than this, the held direction picks the roll

    public bool StaysUp { get; set; }                           // lands on the feet however hard, for whoever wants to stick it

    public event Action Rolled;
    public event Action RollEnded;

    public bool IsRolling { get; private set; }
    public RollKind Roll { get; private set; }
    public Vector3 RollFacing { get; private set; }             // the way the character looks; a back or side roll doesn't travel that way
    public float RollProgress => IsRolling ? Mathf.Clamp(1f - _rollTimer / RollDuration, 0f, 1f) : 0f;

    public float RollDuration { get; private set; } = 0.6f;     // of this roll, or the last

    private float _rollTimer;
    private float _rollAirTime;
    private Vector3 _rollVelocity;

    // A roll always travels the way the body is falling: over the shoulder when that is backward, sideways when it is to
    // the side. Coming down nearly straight, the held direction decides; with none it goes forward, or back from a wall.
    private void TryStartRoll(Vector3 velocity, Vector3 wishDir, AgilityRow row)
    {
        Vector3 move = Flat(velocity), wish = Flat(wishDir), facing = AirFacing, dir;
        if (move.Length() >= RollFollowSpeed) dir = move.Normalized();
        else if (wish.LengthSquared() > 0.01f) dir = wish.Normalized();
        else if (move.Length() >= 1.5f) dir = move.Normalized();
        else dir = RoomToRoll(facing) ? facing : -facing;
        StartRoll(dir, facing, Mathf.Max(0f, move.Dot(dir)), row);
    }

    private bool RoomToRoll(Vector3 dir) => !Hit(Body.GlobalPosition + Vector3.Up * ChestHeight, dir, 1.2f, out _);

    private void StartRoll(Vector3 dir, Vector3 facing, float speed, AgilityRow row, float seconds = 0f)
    {
        if (!RoomToRoll(dir)) return; // land normally
        float ahead = dir.Dot(facing);
        Vector3 side = Vector3.Up.Cross(dir);
        if (ahead < -0.7f) (Roll, RollFacing) = (RollKind.Back, -dir);
        else if (ahead < 0.5f) (Roll, RollFacing) = dir.Dot(facing.Cross(Vector3.Up)) > 0f ? (RollKind.Right, side) : (RollKind.Left, -side);
        else (Roll, RollFacing) = (RollKind.Forward, dir);

        IsRolling = true;
        _rollTimer = RollDuration = seconds > 0f ? seconds : ScaleDuration(RollBaseDuration);
        _rollAirTime = 0f;
        _rollVelocity = seconds > 0f ? dir * speed : dir * (Mathf.Max(speed, RollSpeed * row.MoveSpeed) + _lastFallSpeed * row.RollMomentum) / CadenceScale;   // slower roll, same distance
        _jumpLock = 0f;
        _dashTimer = 0f;
        Rolled?.Invoke();
    }

    // Returns true while the roll still controls the velocity. Steering, jumping and dashing wait until it ends.
    private bool StepRoll(float dt, bool onFloor, ref StepResult result)
    {
        _rollTimer -= dt;
        _rollAirTime = onFloor ? 0f : _rollAirTime + dt;
        bool blocked = Body.IsOnWall() && _rollVelocity.Normalized().Dot(Body.GetWallNormal()) < -0.7f;
        if (blocked && onFloor && CrashInto(_rollVelocity, ScaleGroundSpeed(CrashSpeed), 0.45f, ref result)) return true;
        if (_rollTimer <= 0f || _rollAirTime > 0.1f || blocked)
        {
            bool prone = _rollTimer <= 0f && onFloor && Input.IsActionPressed(SlideAction);
            EndRoll();
            if (prone) StartCrouch(true, ref result);
            return prone;
        }
        result.Velocity = new Vector3(_rollVelocity.X, result.Velocity.Y, _rollVelocity.Z);
        result.JumpConsumed = JumpPressed;
        return true;
    }

    private void EndRoll()
    {
        if (!IsRolling) return;
        IsRolling = false;
        RollEnded?.Invoke();
    }
}
