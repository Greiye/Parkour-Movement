using System;
using Godot;

namespace ParkourMovement;

public enum LocomotionMode { Default, Parkour, Freerun }

public enum FlipKind { Back, SideLeft, SideRight, RoundOff, Front, WallSpin, CartLeft, CartRight, Handspring, Webster, KipUp, Flyaway, KongSpring }

// Front flips, backflips, round-offs and side aerials, from the ground or off a wall. The direction can't be changed in the air.
public partial class ParkourMotor
{
    [ExportGroup("Flip")]
    [Export] public StringName FlipAction { get; set; } = "flip";
    [Export] public StringName FreerunAction { get; set; } = "freerun"; // optional
    [Export] public float FlipUp { get; set; } = 4.3f;       // rises 0.95 m, about the human limit
    [Export] public float BackflipSpeed { get; set; } = 2f;
    [Export] public float SideAerialSpeed { get; set; } = 3.5f;

    [Export] public float WallFlipUp { get; set; } = 4.3f;
    [Export] public float FlipMaxSpeed { get; set; } = 4.5f;        // most run-up speed a flip carries, before agility
    [Export] public float WallFlipOut { get; set; } = 3.5f;

    [Export] public float RoundOffUp { get; set; } = 2.8f;
    [Export] public float RoundOffMinSpeed { get; set; } = 3.5f;    // forward speed that turns a flip into a round-off
    [Export] public float LandingWindow { get; set; } = 0.2f;       // seconds before touchdown a press lands the flip; tightens along a chain
    [Export] public float LandingGrace { get; set; } = 0.1f;        // seconds after touchdown it still counts

    public event Action FlipTimed;                              // pressed in time: the next backflip follows
    public event Action FlipBotched;                            // pressed too early: stumbles on landing
    public event Action<FlipKind> FlipStarted;
    public event Action FlipEnded;

    public bool IsFlipping { get; private set; }
    public FlipKind Flip { get; private set; }
    public bool IsWallFlip { get; private set; }                // the current or last flip pushed off a wall
    public Vector3 FlipFacing { get; private set; }             // world direction the character faces throughout
    public float FlipDuration => _flipAirTime;
    public float FlipProgress => Mathf.Clamp(_flipTime / _flipAirTime, 0f, 1f); // reaches 1 on landing level with the takeoff

    // Free-running mode: while the button is held, jumps become stunts wherever one is unlocked, and vaults become flips.
    [Export] public bool FreerunToggle { get; set; } = true;           // press to switch it on and off; false: only while held

    public bool IsFreerunning
    {
        get => Allows(MoveSet.Freerunning) && (FreerunToggle ? Mode == LocomotionMode.Freerun : InputMap.HasAction(FreerunAction) && Input.IsActionPressed(FreerunAction));
        set { if (value) Mode = LocomotionMode.Freerun; else if (Mode == LocomotionMode.Freerun) Mode = LocomotionMode.Default; }
    }

    // Default vaults by itself, with AutoVault. Parkour takes a press for each, and free-running makes stunts of them
    [Export] public LocomotionMode Mode { get; set; }

    // Steps on to the next one, past free-running where it isn't allowed
    public void NextMode() => Mode = Mode switch
    {
        LocomotionMode.Default => LocomotionMode.Parkour,
        LocomotionMode.Parkour when Allows(MoveSet.Freerunning) => LocomotionMode.Freerun,
        _ => LocomotionMode.Default,
    };

    private void UpdateFreerun()
    {
        if (FreerunToggle && InputMap.HasAction(FreerunAction) && Input.IsActionJustPressed(FreerunAction)) NextMode();
    }

    private bool FreerunJump => IsFreerunning && JumpPressed;
    private bool FlipPressed => Input.IsActionJustPressed(FlipAction) || FreerunJump;

    public Vector3 SpinHandPoint { get; private set; }          // where the hands meet the wall in a wallspin

    // Flips in the current chain, not counting a round-off
    public int FlipChain { get; private set; }
    // Rises from 0 to 1 over the last moments before a landing that can be chained
    public float LandingCue { get; private set; }
    public bool IsLandingWindow { get; private set; }           // a press right now lands it
    public Vector3 LandingPoint { get; private set; }

    [Export] public float FlipCrashSpeed { get; set; } = 2f;            // turning over into a wall this fast ends in a heap
    [Export] public bool BotchedFlipRagdolls { get; set; } = true;     // a mistimed landing press ends in a ragdoll, not a stumble

    private bool _flipTimed, _flipBotched;
    private float _landGrace;

    private static readonly float Gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private float _flipTime;
    private float _flipAirTime = 1f;
    private Vector3 _flipVelocity;

    private Maneuver FlipManeuver(FlipKind kind) => kind switch
    {
        FlipKind.RoundOff => Maneuver.RoundOff,
        FlipKind.Front => Maneuver.FrontFlip,
        FlipKind.WallSpin => Maneuver.WallSpin,
        FlipKind.SideLeft or FlipKind.SideRight => Maneuver.SideAerial,
        FlipKind.CartLeft or FlipKind.CartRight => OnOneHand ? Maneuver.OneHandCartwheel : Maneuver.Cartwheel,
        FlipKind.Handspring => Maneuver.Handspring,
        FlipKind.Webster => Maneuver.Webster,
        FlipKind.KipUp => Maneuver.KipUp,
        FlipKind.Flyaway => Maneuver.Flyaway,
        FlipKind.KongSpring => Maneuver.KongSpring,
        _ => Maneuver.Backflip,
    };

    // Not enough height and not enough turn: goes limp on the way up
    private void FailFlip(FlipKind kind, Vector3 velocity, float up, Vector3 facing, ref StepResult result)
    {
        float skill = Mathf.Clamp(Row.Rating / (float)AgilityTable.UnlockRating(FlipManeuver(kind)), 0f, 1f);
        Fail(FlipManeuver(kind), true, velocity * 0.7f + Vector3.Up * up * Mathf.Lerp(0.5f, 0.85f, skill), FlipAxis(kind, facing) * Mathf.Lerp(2.5f, 5f, skill), ref result);
    }

    private static Vector3 FlipAxis(FlipKind kind, Vector3 facing) => kind is FlipKind.SideLeft or FlipKind.SideRight or FlipKind.CartLeft or FlipKind.CartRight
        ? facing * Side(kind) : Vector3.Up.Cross(facing) * (kind is FlipKind.Back or FlipKind.Flyaway ? -1f : 1f);

    // Sideways input gives a cartwheel or a side aerial, anything else a backflip.
    private bool TryStartFlip(AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!FlipPressed) return false;
        if (_landGrace > 0f) { FlipTimed?.Invoke(); return TryChain(row, ref result); }
        Vector3 forward = Flat(-Body.GlobalBasis.Z).Normalized();
        if (!FreerunJump && IsFreerunning && wishDir.Dot(forward) > 0.6f && result.Velocity.Dot(forward) > RoundOffMinSpeed && StartHandspring(row, forward, ref result)) return true;
        if (!FreerunJump && row.Has(Maneuver.RoundOff) && wishDir.Dot(forward) > 0.6f && result.Velocity.Dot(forward) > RoundOffMinSpeed)
        {
            StartFlip(FlipKind.RoundOff, forward * Mathf.Min(result.Velocity.Dot(forward), FlipMaxSpeed * row.MoveSpeed), RoundOffUp, forward, false, ref result);
            if (IsFlipping) FlipStarted?.Invoke(Flip);
            return true;
        }
        if (FreerunJump && row.Has(Maneuver.FrontFlip) && wishDir.Dot(forward) > 0.6f)
        {
            if (Hit(Body.GlobalPosition + Vector3.Up * 1.7f, Vector3.Up, 1.6f, out _)) return false;
            if (Row.Has(Maneuver.Webster) && Allows(Maneuver.Webster) && result.Velocity.Dot(forward) > ScaleGroundSpeed(CrashSpeed)) return StartWebster(row, forward, ref result);
            float speed = Mathf.Clamp(result.Velocity.Dot(forward), BackflipSpeed * row.MoveSpeed, FlipMaxSpeed * row.MoveSpeed);
            StartFlip(FlipKind.Front, forward * speed, FlipUp, forward, false, ref result);
            if (IsFlipping) FlipStarted?.Invoke(Flip);
            return true;
        }
        Vector3 right = Flat(Body.GlobalBasis.X).Normalized();
        float side = wishDir.Dot(right);
        bool aerial = Mathf.Abs(side) > 0.6f;
        if (aerial && PickSideMove(row) is var how && how != Maneuver.SideAerial) return StartCartwheel(row, right * Mathf.Sign(side), side > 0f, how, false, ref result);
        if (!row.Has(aerial ? Maneuver.SideAerial : Maneuver.Backflip)) return false;
        if (Hit(Body.GlobalPosition + Vector3.Up * 1.7f, Vector3.Up, 1.6f, out _)) return false; // needs headroom

        FlipKind kind = !aerial ? FlipKind.Back : side > 0f ? FlipKind.SideRight : FlipKind.SideLeft;
        Vector3 velocity = aerial ? right * Mathf.Sign(side) * SideAerialSpeed * row.MoveSpeed
            : Flat(Body.GlobalBasis.Z).Normalized() * BackflipSpeed * row.MoveSpeed;
        StartFlip(kind, velocity, FlipUp, Flat(-Body.GlobalBasis.Z), false, ref result);
        if (IsFlipping) FlipStarted?.Invoke(Flip);
        return true;
    }

    // Facing a wall: backflip off it, from the air or the ground. Wall beside you in the air: side aerial away from it.
    // In the air this counts as a wall kick, so it shares the wall kicks' limit and needs a different wall each time.
    private bool TryStartWallFlip(bool onFloor, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!FlipPressed) return false;
        Vector3 forward = Flat(-Body.GlobalBasis.Z).Normalized();
        Vector3 right = Flat(Body.GlobalBasis.X).Normalized();
        bool back = FindRunWall(forward, out Vector3 normal);
        if (onFloor && FreerunJump && row.Has(Maneuver.WallSpin) && Flat(result.Velocity).Length() > 2.5f
            && (back || FindRunWall(right, out normal) || FindRunWall(-right, out normal)))
        {
            normal = Flat(normal).Normalized();
            Vector3 along = Along(normal, forward);
            if (along.Dot(forward) > 0.6f) return StartWallSpin(row, normal, along, Flat(result.Velocity).Length(), ref result);
        }
        if (onFloor && (!back || Mathf.Abs(wishDir.Dot(right)) > 0.6f)) return false; // an ordinary flip
        if (!back && !FindRunWall(right, out normal) && !FindRunWall(-right, out normal)) return false;
        normal = Flat(normal).Normalized();
        if (!row.Has(back ? Maneuver.Backflip : Maneuver.SideAerial)) return false;
        if (!onFloor && (_wallKicksUsed >= row.WallKicks || normal.Dot(_lastKickNormal) >= 0.7f)) return false;
        if (Hit(Body.GlobalPosition + Vector3.Up * 1.7f, Vector3.Up, 1.6f, out _)) return false;

        float up = onFloor ? FlipUp : WallFlipUp * Mathf.Pow(WallKickFade, _wallKicksUsed);
        if (!onFloor) _wallKicksUsed++;
        _lastKickNormal = _lastRunNormal = normal;
        FlipKind kind = back ? FlipKind.Back : normal.Dot(right) > 0f ? FlipKind.SideRight : FlipKind.SideLeft;
        StartFlip(kind, normal * WallFlipOut * row.MoveSpeed, up, back ? -normal : forward, true, ref result);
        if (IsFlipping) FlipStarted?.Invoke(Flip);
        if (_wallKicksUsed > RealWallKicks) Burst(result.Velocity);
        return true;
    }

    // Hands on the wall, legs over the top: a full turn flat against it while travelling along.
    private bool StartWallSpin(AgilityRow row, Vector3 normal, Vector3 along, float speed, ref StepResult result)
    {
        if (Hit(Body.GlobalPosition + Vector3.Up * 1.7f, Vector3.Up, 1.6f, out _)) return false;
        Vector3 feet = Body.GlobalPosition;
        speed = Mathf.Min(speed, 4f * row.MoveSpeed);
        StartFlip(FlipKind.WallSpin, along * speed, WallFlipUp, along, true, ref result);
        Vector3 middle = feet + along * speed * _flipAirTime * 0.5f + Vector3.Up * 1.05f;
        if (!Cast(middle, middle - normal * 1.2f, out Vector3 point, out _, out _)) point = middle - normal * 0.4f;
        SpinHandPoint = point + normal * 0.04f;
        WallNormal = _lastKickNormal = _lastRunNormal = normal;
        if (IsFlipping) FlipStarted?.Invoke(Flip);
        return true;
    }

    // From a wall-run: aerial away from the wall, keeping the run's speed along it.
    private bool TryStartRunAerial(AgilityRow row, Vector3 along, ref StepResult result)
    {
        if (!FlipPressed) return false;
        if (IsFreerunning && !FreerunJump && row.Has(Maneuver.WallSpin))
        {
            Vector3 normal = WallNormal;
            EndWallRun();
            return StartWallSpin(row, normal, along, _wallRunSpeed, ref result);
        }
        if (!row.Has(Maneuver.SideAerial)) return false;
        if (Hit(Body.GlobalPosition + Vector3.Up * 1.7f, Vector3.Up, 1.6f, out _)) return false;
        EndWallRun();
        _lastKickNormal = _lastRunNormal = WallNormal;
        FlipKind kind = along.Cross(Vector3.Up).Dot(WallNormal) > 0f ? FlipKind.SideRight : FlipKind.SideLeft;
        StartFlip(kind, along * Mathf.Min(_wallRunSpeed, FlipMaxSpeed * row.MoveSpeed) + WallNormal * WallFlipOut * row.MoveSpeed, WallFlipUp, along, true, ref result);
        if (IsFlipping) FlipStarted?.Invoke(Flip);
        return true;
    }

    // The next flip of a chain: carries on the way the last one was travelling. Front flips lead to front flips.
    private bool TryChain(AgilityRow row, ref StepResult result)
    {
        _landGrace = 0f;
        Vector3 dir = _flipVelocity.Normalized();
        if (!row.Has(Maneuver.Backflip) || Hit(Body.GlobalPosition + Vector3.Up * 1.7f, Vector3.Up, 1.6f, out _)
            || Hit(Body.GlobalPosition + Vector3.Up, dir, 1.5f, out _)) return false;
        float speed = Mathf.Clamp(_flipVelocity.Length(), BackflipSpeed * row.MoveSpeed * 1.4f, 2.8f * row.MoveSpeed);
        int chain = FlipChain;
        bool front = Flip is FlipKind.Front or FlipKind.Handspring or FlipKind.KongSpring;
        StartFlip(front ? FlipKind.Front : FlipKind.Back, dir * speed, FlipUp, front ? dir : -dir, false, ref result);
        FlipChain = chain + 1;
        if (IsFlipping) FlipStarted?.Invoke(Flip);
        return true;
    }

    // Watches for the press that lands this flip, and works out the cue for it.
    private void TimeLanding(AgilityRow row)
    {
        LandingCue = 0f;
        IsLandingWindow = false;
        if (Flip is FlipKind.SideLeft or FlipKind.SideRight or FlipKind.WallSpin or FlipKind.Webster || _nextBar != null || Beyond(Maneuver.Backflip) || _flipTimed || _flipBotched) return;

        Vector3 feet = Body.GlobalPosition;
        float left = float.MaxValue, vy = Body.Velocity.Y;
        if (Cast(feet + Vector3.Up * 0.2f, feet + Vector3.Down * 4f, out Vector3 ground, out _, out _))
            left = (vy + Mathf.Sqrt(vy * vy + 2f * Gravity * Mathf.Max(feet.Y - ground.Y, 0f))) / Gravity;
        bool lands = _flipTime + left <= _flipAirTime + 0.15f; // from higher up the flip is over before touchdown
        if (lands)
        {
            LandingCue = Mathf.Clamp(1f - left / 0.45f, 0f, 1f);
            LandingPoint = new Vector3(feet.X, ground.Y, feet.Z) + _flipVelocity * left;
            IsLandingWindow = left <= Mathf.Max(LandingWindow * Mathf.Pow(0.94f, FlipChain), 0.1f);
        }
        if (_flipTime < 0.05f || !FlipPressed) return;
        if (IsLandingWindow) { _flipTimed = true; FlipTimed?.Invoke(); }
        else if (lands) _flipBotched = true;
        LandingCue = 0f;
        IsLandingWindow = false;
    }

    private void StartFlip(FlipKind kind, Vector3 velocity, float up, Vector3 facing, bool offWall, ref StepResult result)
    {
        if (Beyond(FlipManeuver(kind))) { FailFlip(kind, velocity, up, facing.Normalized(), ref result); return; }
        Flip = kind;
        FlipChain = kind is FlipKind.Back or FlipKind.Front ? 1 : 0;
        _flipTimed = _flipBotched = false;
        _landGrace = 0f;
        IsWallFlip = offWall;
        FlipFacing = facing.Normalized();
        _flipVelocity = velocity;
        _flipTime = 0f;
        _flipAirTime = Mathf.Max(2f * up / Gravity, 0.1f);
        _dashTimer = _jumpLock = _contactTimer = _lastFallSpeed = 0f;
        IsFlipping = true;
        _pushedOff = IsLayout = false;
        _twistWay = 0f;
        _nextBar = null;
        if (up > 0f) _gymHands = 0;
        result.Velocity = _flipVelocity + Vector3.Up * up;
        result.JumpConsumed = true;
    }

    private bool StepFlip(float dt, bool onFloor, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        _flipTime += dt;
        if (IsOverHands) return StepOverHands(dt, onFloor, row, ref result);
        if (_flipUp > 0f) (result.Velocity, _flipUp) = (_flipVelocity + Vector3.Up * _flipUp, 0f);
        TouchHands();
        ShapeFlip(row, wishDir);
        if (CatchNextBar(ref result)) return true;
        if (onFloor && _flipTime > (Flip == FlipKind.Handspring ? HandspringTime : 0f) + 0.1f) return LandFlip(row, ref result);
        if (_flipTime > 0.05f && CrashInto(_flipVelocity, FlipCrashSpeed, 0.9f, ref result)) return true;
        TimeLanding(row);
        if (_flipTime > _flipAirTime + 0.15f) { EndFlip(); return false; } // dropping off an edge: hand control back
        result.Velocity = new Vector3(_flipVelocity.X, result.Velocity.Y, _flipVelocity.Z);
        if (IsWallFlip && !onFloor && FlipProgress > 0.8f && TryStartWallRun(row, wishDir, ref result))
        {
            EndFlip(); // reached another wall: run on along it
            return true;
        }
        result.JumpConsumed = true;
        _lastFallSpeed = Mathf.Max(_lastFallSpeed, -result.Velocity.Y);
        return true;
    }

    // Returns true if the landing leads straight into the next backflip.
    private bool LandFlip(AgilityRow row, ref StepResult result)
    {
        if (FlipProgress is > 0.25f and < 0.75f && Ragdoll != null)
        {
            // Met the ground upside down
            Vector3 axis = FlipAxis(Flip, FlipFacing);
            Body.Velocity = _flipVelocity + Vector3.Up;
            StartRagdoll(axis * 4f);
            result.Velocity = Vector3.Zero;
            result.TookOver = true;
            return true;
        }
        bool chains = Flip is FlipKind.Back or FlipKind.RoundOff or FlipKind.Front or FlipKind.Handspring or FlipKind.KongSpring or FlipKind.Flyaway;
        EndFlip();
        if (!chains) return false;
        if (_flipTimed) return TryChain(row, ref result);
        if (_flipBotched)
        {
            FlipBotched?.Invoke();
            if (!BotchedFlipRagdolls || Ragdoll == null) { Stumble(_flipVelocity); return false; }
            Topple(_flipVelocity + Vector3.Up * 1.2f, FlipAxis(Flip, FlipFacing) * 3f, ref result);
            return true;
        }
        else if (!Beyond(Maneuver.Backflip)) _landGrace = LandingGrace;
        return false;
    }

    private void EndFlip()
    {
        LandingCue = 0f;
        IsLandingWindow = false;
        if (!IsFlipping) return;
        IsFlipping = IsLayout = false;
        _nextBar = null;
        FlipEnded?.Invoke();
    }
}
