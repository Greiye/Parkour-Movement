using System;
using Godot;

namespace ParkourMovement;

// What flip + left or right does. Auto takes the hardest one the agility is up to.
public enum SideMove { Auto, Cartwheel, OneHanded, Aerial }

// Moves that go over the hands: cartwheels, handsprings, kip-ups and handstands, plus the webster, which goes off one leg.
// Cartwheels and handsprings are flips whose hands (and feet) really stay on the ground, so they follow slopes and steps.
public partial class ParkourMotor
{
    [ExportGroup("Gymnastics")]
    [Export] public SideMove SideMove { get; set; } = SideMove.Auto;
    [Export] public float CartwheelSpeed { get; set; } = 2.9f;      // from standing; a run-up carries through
    [Export] public float CartwheelTravel { get; set; } = 2.7f;     // metres one turn covers at that speed
    [Export] public float GymnasticSpeed { get; set; } = 5.5f;      // most run-up speed carried over the hands, before agility
    [Export] public float HandspringUp { get; set; } = 2.6f;        // push off the hands
    [Export] public float HandspringTime { get; set; } = 0.38f;     // seconds from takeoff until the hands push off
    [Export] public float WebsterUp { get; set; } = 3.4f;
    [Export] public float KipUpTime { get; set; } = 0.75f;
    [Export] public float HandstandSpeed { get; set; } = 0.9f;
    [Export] public float HandstandTurnSpeed { get; set; } = 2.6f;
    [Export] public float HandstandTire { get; set; } = 0.05f;      // stamina a second

    public event Action HandstandStarted;
    public event Action HandstandEnded;
    public event Action<int> HandPlanted;       // 0 left, 1 right: a palm meets the ground

    public bool IsHandstanding { get; private set; }
    public Vector3 HandstandFacing { get; private set; }            // the way the fingers point and the hands walk
    public float HandstandWalked { get; private set; }              // metres, for the hands' steps
    public bool OnOneHand { get; private set; }                     // this cartwheel is on one hand
    public bool HandSide { get; private set; }                      // and that hand is the right one
    public bool IsCartwheelKick => IsCartwheel && _kick;
    private bool _kick;
    public int BadHand { get; set; } = -1;                          // 0 left or 1 right: the one that can't bear the body
    public bool FreeRightHand { get; set; } = true;                 // the host clears it while that hand holds a weapon

    public bool IsCartwheel => IsFlipping && Flip is FlipKind.CartLeft or FlipKind.CartRight;
    // Over the hands rather than in the air
    public bool IsOverHands => IsCartwheel || IsFlipping && (Flip == FlipKind.KipUp || Flip == FlipKind.Handspring && !_pushedOff);

    private bool _pushedOff;
    private float _handstandTurn, _handstandOut;    // radians turned; the way out: 0 staying up, -1 back down, 1 on over
    private readonly Vector3[] _handPoints = new Vector3[2];
    private readonly bool[] _handDown = new bool[2];
    private int _gymHands;                          // hands this move puts down

    // Where each palm goes. Walking on them, one stays put while the other is lifted on to its next place.
    public Vector3 HandPoint(int hand)
    {
        if (!IsHandstanding) return _handPoints[hand];
        const float reach = 0.12f;
        float step = Mathf.PosMod(HandstandWalked / (4f * reach) + hand * 0.5f, 1f);
        bool planted = step < 0.5f;
        float along = planted ? 1f - 4f * step : Mathf.Lerp(-1f, 1f, Mathf.SmoothStep(0f, 1f, step * 2f - 1f));
        float settle = Mathf.Min(HandstandWalked / 0.2f, 1f); // starts from side by side
        return _handPoints[hand] + (HandstandFacing * along * reach + Vector3.Up * (planted ? 0f : 0.09f * Mathf.Sin((step * 2f - 1f) * Mathf.Pi))) * settle;
    }

    // Which way the fingers point on the ground
    public Vector3 HandFingers => IsHandstanding ? HandstandFacing : IsCartwheel ? -FlipFacing : FlipFacing;

    // The way the body goes over: the direction of travel
    public Vector3 GymHeading => IsHandstanding ? HandstandFacing : IsVaulting ? VaultDirection : IsCartwheel ? FlipFacing.Cross(Vector3.Up) * Side(Flip) : FlipFacing;

    public bool HasKipUp => Row.Has(Maneuver.KipUp) && Allows(Maneuver.KipUp);

    // How firmly each hand is on its point: 0 left, 1 right
    public float HandHold(int hand)
    {
        if ((_gymHands & 1 << hand) == 0) return 0f;
        if (IsHandstanding) return _handstandAir > 0.05f ? 0f : Mathf.SmoothStep(1.4f, 2.2f, _handstandTurn) * (1f - Mathf.SmoothStep(3.9f, 4.6f, _handstandTurn));
        if (!IsFlipping) return 0f;
        float t = FlipProgress;
        if (IsCartwheel)
        {
            // The leading hand goes down first and comes up first
            float late = OnOneHand ? 0.03f : hand == (Flip == FlipKind.CartRight ? 1 : 0) ? 0f : 0.09f;
            return Mathf.SmoothStep(0.24f + late, 0.33f + late, t) * (1f - Mathf.SmoothStep(0.58f + late, 0.68f + late, t));
        }
        if (Flip != FlipKind.Handspring) return 0f;
        float s = _flipTime / HandspringTime;
        return Mathf.SmoothStep(0.35f, 0.6f, s) * (1f - Mathf.SmoothStep(1f, 1.25f, s));
    }

    // How far over the body has gone, in radians, about the way it is heading
    public float GymTurn
    {
        get
        {
            if (IsHandstanding) return _handstandTurn;
            if (IsVaulting) return VaultTurn;
            float t = FlipProgress;
            switch (Flip)
            {
                case FlipKind.CartLeft or FlipKind.CartRight: return Mathf.Tau * Mathf.Lerp(t, Mathf.SmoothStep(0f, 1f, t), 0.75f);
                case FlipKind.Handspring:
                    const float over = 3.75f;      // at the push: past upright on the hands
                    float s = _flipTime / HandspringTime;
                    if (s < 1f) return over * Mathf.Lerp(s, s * s, 0.6f);
                    return Mathf.Lerp(over, Mathf.Tau, Mathf.Sin(Mathf.Clamp((_flipTime - HandspringTime) / (_flipAirTime - HandspringTime), 0f, 1f) * Mathf.Pi * 0.5f));
                case FlipKind.KongSpring: return Mathf.Lerp(1f, Mathf.Tau, Mathf.Sin(t * Mathf.Pi * 0.5f)); // from the dive over the box
                case FlipKind.Webster: return Mathf.Tau * Mathf.Lerp(t, Mathf.SmoothStep(0f, 1f, t), 0.5f);
                default: return 0f;
            }
        }
    }

    private static float Side(FlipKind kind) => kind is FlipKind.SideRight or FlipKind.CartRight ? 1f : -1f;

    // The hardest sideways move this character does surely, or the one picked. Below them all it is a try at a cartwheel.
    private Maneuver PickSideMove(AgilityRow row)
    {
        var real = Row;
        bool Can(Maneuver m) => real.Has(m) && Allows(m);
        return SideMove switch
        {
            SideMove.Aerial => Maneuver.SideAerial,
            SideMove.Cartwheel => Maneuver.Cartwheel,
            SideMove.OneHanded => Can(Maneuver.OneHandCartwheel) || !Can(Maneuver.Cartwheel) ? Maneuver.OneHandCartwheel : Maneuver.Cartwheel,
            _ when HurtArms > 0 => HurtArms > 1 || !Can(Maneuver.OneHandCartwheel) ? Maneuver.SideAerial : Maneuver.OneHandCartwheel, // the other hand still bears it
            _ => Can(Maneuver.SideAerial) && !(IsFreerunning && !FreerunJump) ? Maneuver.SideAerial // free-running, jump is the one in the air and flip the one on the hands
                : Can(Maneuver.OneHandCartwheel) ? Maneuver.OneHandCartwheel : Maneuver.Cartwheel,
        };
    }

    // What flip and a sideways push would do now
    public Maneuver SideManeuver => PickSideMove(AttemptRow());

    // Room for a body going over its hands: a flip needs more
    private bool RoomOverhead => !Hit(Body.GlobalPosition + Vector3.Up * 1.7f, Vector3.Up, 0.6f, out _);

    private bool StartCartwheel(AgilityRow row, Vector3 dir, bool right, Maneuver how, bool kick, ref StepResult result)
    {
        if (!row.Has(how) || !RoomOverhead || Hit(Body.GlobalPosition + Vector3.Up, dir, 1f, out _)) return false;
        float speed = Mathf.Clamp(result.Velocity.Dot(dir), CartwheelSpeed * row.MoveSpeed, GymnasticSpeed * row.MoveSpeed);
        FlipKind kind = right ? FlipKind.CartRight : FlipKind.CartLeft;
        OnOneHand = how == Maneuver.OneHandCartwheel;
        _kick = kick;
        Vector3 facing = right ? Vector3.Up.Cross(dir) : dir.Cross(Vector3.Up);
        if (Beyond(how)) { FailFlip(kind, dir * speed, 2.2f, facing, ref result); return true; }
        StartFlip(kind, dir * speed, 0f, facing, false, ref result);
        _flipAirTime = Mathf.Clamp(CartwheelTravel / speed, 0.6f, 1f);
        HandSide = BadHand == 0 || BadHand != 1 && right && FreeRightHand; // leads with the hand on that side, unless it is full
        _gymHands = OnOneHand ? HandSide ? 2 : 1 : 3;
        Vector3 middle = Body.GlobalPosition + dir * speed * _flipAirTime * 0.47f;
        float gap = OnOneHand ? 0f : 0.2f;
        // Going over, the leading hand ends up behind the other
        _handPoints[right ? 1 : 0] = Ground(middle - dir * gap);
        _handPoints[right ? 0 : 1] = Ground(middle + dir * gap);
        FlipStarted?.Invoke(Flip);
        return true;
    }

    private bool StartHandspring(AgilityRow row, Vector3 dir, ref StepResult result)
    {
        if (!row.Has(Maneuver.Handspring) || !RoomOverhead || Hit(Body.GlobalPosition + Vector3.Up, dir, 1.2f, out _)) return false;
        float speed = Mathf.Clamp(result.Velocity.Dot(dir), 2.5f * row.MoveSpeed, GymnasticSpeed * row.MoveSpeed);
        if (Beyond(Maneuver.Handspring)) { FailFlip(FlipKind.Handspring, dir * speed, 2.2f, dir, ref result); return true; }
        StartFlip(FlipKind.Handspring, dir * speed, 0f, dir, false, ref result);
        FlipChain = 0;
        _flipAirTime = HandspringTime + 2f * HandspringUp / Gravity;
        PlaceHands(Body.GlobalPosition + dir * (speed * HandspringTime * 0.72f + 0.1f), dir);
        FlipStarted?.Invoke(Flip);
        return true;
    }

    private void PlaceHands(Vector3 at, Vector3 dir)
    {
        _gymHands = 3;
        Vector3 across = Vector3.Up.Cross(dir) * 0.2f; // to the left
        _handPoints[0] = Ground(at + across);
        _handPoints[1] = Ground(at - across);
    }

    // The ground at this place, a step up or down included
    private Vector3 Ground(Vector3 at) =>
        Cast(at + Vector3.Up * 0.9f, at + Vector3.Down * 0.7f, out Vector3 point, out _, out _) ? point : at;

    // Off one leg at a sprint, the other swinging back over. Keeps the run's speed.
    private bool StartWebster(AgilityRow row, Vector3 forward, ref StepResult result)
    {
        float speed = Mathf.Max(result.Velocity.Dot(forward), FlipMaxSpeed * row.MoveSpeed);
        StartFlip(FlipKind.Webster, forward * speed, WebsterUp, forward, false, ref result);
        if (IsFlipping) FlipStarted?.Invoke(Flip);
        return true;
    }

    // One step of a move over the hands, along the ground
    private bool StepOverHands(float dt, bool onFloor, AgilityRow row, ref StepResult result)
    {
        TouchHands();
        result.JumpConsumed = true;
        _lastFallSpeed = 0f;
        if (_flipTime > 0.05f && CrashInto(_flipVelocity, FlipCrashSpeed, 0.9f, ref result)) return true;
        float y = result.Velocity.Y;
        if (Flip == FlipKind.KipUp)
        {
            // Off the shoulders and forward onto the feet; the last of it can be the first step of a run
            result.Velocity = Flat(_wish) * (FlipProgress > 0.6f ? 2f * row.MoveSpeed : 0f) + Vector3.Up * y;
            if (_flipTime >= _flipAirTime) EndFlip();
            return IsFlipping;
        }
        if (Flip == FlipKind.Handspring && _flipTime >= HandspringTime)
        {
            _pushedOff = true;
            result.Velocity = _flipVelocity + Vector3.Up * HandspringUp;
            return true;
        }
        // A step in the way: the hips are carried up over it
        Vector3 ahead = Body.GlobalPosition + _flipVelocity.Normalized() * 0.5f;
        if (onFloor && Cast(ahead + Vector3.Up * 0.8f, ahead + Vector3.Down * 0.02f, out Vector3 top, out Vector3 normal, out _) && normal.Y > 0.9f)
        {
            float rise = top.Y - Body.GlobalPosition.Y;
            if (rise > 0.05f && rise <= Mathf.Max(row.StepUpHeight, 0.35f)) y = Mathf.Sqrt(2f * Gravity * (rise + 0.06f));
        }
        result.Velocity = new Vector3(_flipVelocity.X, y, _flipVelocity.Z);
        if (_flipTime >= _flipAirTime) { EndFlip(); return false; }
        return true;
    }

    private void TouchHands()
    {
        for (int i = 0; i < 2; i++)
        {
            bool down = HandHold(i) > 0.8f;
            if (down && !_handDown[i]) HandPlanted?.Invoke(i);
            _handDown[i] = down;
        }
    }

    // ---- Kip-up: from flat on the back to the feet in one spring

    public bool OnBack => IsSupine || IsFallen && _onBack;
    private bool _onBack;   // which way round the last fall ended

    private bool CanKipUp => OnBack && HasKipUp && Body.IsOnFloor() && (!IsFallen || !_gettingUp && _fallTimer >= 0.35f) && Fits(Body.GlobalPosition);

    // Straight up off the back. Refused when not lying on it, or not agile enough.
    public bool TryKipUp()
    {
        if (!CanKipUp) return false;
        var step = new StepResult { Velocity = Body.Velocity };
        StartKipUp(ref step);
        return true;
    }

    private void StartKipUp(ref StepResult result)
    {
        IsFallen = _gettingUp = IsPronedOut = _onBack = false;
        EndCrouch();
        StartFlip(FlipKind.KipUp, Vector3.Zero, 0f, Flat(-Body.GlobalBasis.Z), false, ref result);
        _flipAirTime = Mathf.Max(ScaleDuration(KipUpTime), 0.5f);
        _gymHands = 0;
        FlipStarted?.Invoke(Flip);
    }

    // ---- Handstand

    public bool TryHandstand()
    {
        if (!Body.IsOnFloor() || !(FreeToAct || IsBalancing || IsCrouching && !IsProne) || !Row.Has(Maneuver.Handstand) || !Allows(Maneuver.Handstand)) return false;
        var step = new StepResult { Velocity = Body.Velocity };
        return StartHandstand(Flat(-Body.GlobalBasis.Z).Normalized(), ref step);
    }

    // Out of it once it is up: on over onto the feet, or back down
    public bool LeaveHandstand(bool over)
    {
        if (!IsHandstanding || _handstandTurn < Mathf.Pi - 0.01f || _handstandOut != 0f) return false;
        _handstandOut = over ? 1f : -1f;
        return true;
    }

    private bool StartHandstand(Vector3 facing, ref StepResult result)
    {
        if (!Fits(Body.GlobalPosition) || !RoomOverhead) return false;
        EndCrouch();
        if (Beyond(Maneuver.Handstand)) { Fail(Maneuver.Handstand, FarBeyond(Maneuver.Handstand), facing * 1.5f + Vector3.Up * 1.5f, Vector3.Up.Cross(facing) * 3f, ref result); return true; }
        IsHandstanding = true;
        _handstandTurn = _handstandOut = HandstandWalked = 0f;
        _gymHands = 3;
        HandstandFacing = facing;
        if (FindBeam(out Vector3 along, out _) && along != Vector3.Zero) HandstandFacing = along * (along.Dot(facing) < 0f ? -1f : 1f);
        result.JumpConsumed = true;
        HandstandStarted?.Invoke();
        return true;
    }

    // Steering turns it, the hands walk forward. Slide comes back down, jump or flip goes on over and out onto the feet.
    private bool StepHandstand(float dt, bool onFloor, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        result.JumpConsumed = true;
        TouchHands();
        bool up = _handstandTurn >= Mathf.Pi - 0.01f && _handstandOut == 0f;
        if (up)
        {
            Tire(HandstandTire * dt);
            if (FlipPressed || JumpPressed) _handstandOut = 1f;
            else if (Input.IsActionJustPressed(SlideAction) || UseStamina && Stamina <= 0f || !Fits(Body.GlobalPosition)) _handstandOut = -1f;
        }
        float to = _handstandOut == 0f ? Mathf.Pi : _handstandOut > 0f ? Mathf.Tau : 0f;
        _handstandTurn = Mathf.MoveToward(_handstandTurn, to, dt * (_handstandOut > 0f ? 6.4f : 5.6f) * Mathf.Lerp(0.55f, 1.25f, Mathf.Abs(Mathf.Sin(_handstandTurn * 0.5f + 0.5f))));
        if (_handstandOut != 0f && Mathf.IsEqualApprox(_handstandTurn, to))
        {
            bool down = _handstandOut < 0f;
            EndHandstand();
            if (down) StartCrouch(false, ref result);
            else result.Velocity = HandstandFacing * 2.2f * row.MoveSpeed + Vector3.Up * result.Velocity.Y;
            return true;
        }
        if (!onFloor && (_handstandAir += dt) > 0.05f) _handstandOut = 1f; // walked off an edge: over, and down onto the feet
        if (onFloor) _handstandAir = 0f;

        float speed = 0f;
        Vector3 wish = Flat(wishDir);
        if (up && wish.LengthSquared() > 0.01f)
        {
            float off = HandstandFacing.SignedAngleTo(wish.Normalized(), Vector3.Up);
            if (IsBalancing) { if (Mathf.Abs(off) > 2.2f) off = 0f; }   // on a rail it only goes on along it
            else HandstandFacing = HandstandFacing.Rotated(Vector3.Up, Mathf.Clamp(off, -HandstandTurnSpeed * dt, HandstandTurnSpeed * dt));
            speed = HandstandSpeed * row.MoveSpeed * Mathf.Max(Mathf.Cos(off), 0f);
        }
        else if (_handstandOut > 0f) speed = 1.6f;
        HandstandWalked += speed * dt;
        result.Velocity = HandstandFacing * speed + Vector3.Up * result.Velocity.Y;
        bool beam = StepBalance(dt, onFloor, row, wishDir, ref result);
        if (_tipTimer > 0f) { EndHandstand(); return true; } // off the side of the rail
        if (beam && BeamDirection != Vector3.Zero) HandstandFacing = BeamDirection * (BeamDirection.Dot(HandstandFacing) < 0f ? -1f : 1f);
        PlaceHands(Body.GlobalPosition, HandstandFacing);
        return true;
    }

    private float _handstandAir;

    private void EndHandstand()
    {
        if (!IsHandstanding) return;
        IsHandstanding = false;
        _handstandAir = 0f;
        HandstandEnded?.Invoke();
    }

    // ---- For a host or a class to call, whatever the buttons say

    // dir decides the side: left or right of the way the body faces
    public bool TryCartwheel(Vector3 dir, bool kick = false, SideMove how = SideMove.Cartwheel)
    {
        if (!Body.IsOnFloor() || !FreeToAct || Flat(dir).LengthSquared() < 0.01f || !TryStand()) return false;
        dir = Flat(dir).Normalized();
        var step = new StepResult { Velocity = Body.Velocity };
        return StartCartwheel(Row, dir, dir.Dot(Body.GlobalBasis.X) >= 0f, how == SideMove.OneHanded ? Maneuver.OneHandCartwheel : Maneuver.Cartwheel, kick, ref step);
    }

    public bool TryHandspring(Vector3 dir)
    {
        if (!Body.IsOnFloor() || !FreeToAct || Flat(dir).LengthSquared() < 0.01f || !TryStand()) return false;
        var step = new StepResult { Velocity = Body.Velocity };
        return StartHandspring(Row, Flat(dir).Normalized(), ref step);
    }

    public event Action CartwheelKicked;

    // A kick out of a cartwheel already on its way. Refused once the legs are coming down.
    public bool CanKickFromCartwheel => IsCartwheel && !_kick && !OnOneHand && FlipProgress < 0.45f;
    public bool TryKickFromCartwheel()
    {
        if (!CanKickFromCartwheel) return false;
        _kick = true;
        CartwheelKicked?.Invoke();
        return true;
    }

    private float _flipUp;  // still to be given to the next step

    // Any airborne flip, with the speed given
    public bool TryFlip(FlipKind kind, Vector3 velocity, float up, Vector3 facing)
    {
        if (!FreeToAct || !Row.Has(FlipManeuver(kind)) || !Allows(FlipManeuver(kind)) || !TryStand()) return false;
        var step = new StepResult { Velocity = Body.Velocity };
        StartFlip(kind, Flat(velocity), up, Flat(facing), false, ref step);
        if (!IsFlipping) return false;
        _flipUp = up;
        FlipStarted?.Invoke(Flip);
        return true;
    }
}
