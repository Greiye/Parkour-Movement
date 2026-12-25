using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourMovement;

// Moves above the character's agility can still be tried. A little out of reach, they work briefly and end in a
// stumble; far out of reach, or in any flip, they end in a ragdoll. Grip limits how long anyone can hang.
public partial class ParkourMotor
{
    [ExportGroup("Attempts")]
    [Export] public bool AttemptBeyondSkill { get; set; } = true;   // off: moves that aren't unlocked do nothing
    [Export] public int NearlyThere { get; set; } = 3;              // this many ratings short still only stumbles
    [Export] public bool LimitedGrip { get; set; } = true;
    [Export] public float GripRecovery { get; set; } = 3f;          // seconds on the ground for a full grip

    public event Action<Maneuver> MoveFailed;

    public float Grip { get; private set; } = 1f;                   // 1 = fresh, 0 = slips off
    [Export] public float OneHandedDrain { get; set; } = 1.6f;     // how much faster one hand tires
    public bool OneHanded { get; set; }                             // set while the other hand is busy, e.g. aiming
    public bool IsGripping => IsHanging || IsLedgeJumping || IsHolding || IsLimbClimbing;

    private bool _stumbleOnLanding;
    private AgilityRow _attemptRow, _attemptRowOf;

    // What the character will try, whether or not it can be done
    private AgilityRow AttemptRow()
    {
        var row = Row;
        if (!AttemptBeyondSkill) return row;
        if (_attemptRowOf == row) return _attemptRow;
        _attemptRowOf = row;
        var all = Enum.GetValues<Maneuver>().Where(m => m != Maneuver.Roll && Allows(m)).ToHashSet();
        if (row.Has(Maneuver.Roll)) all.Add(Maneuver.Roll);
        return _attemptRow = row with
        {
            Unlocked = all,
            MantleMaxHeight = Mathf.Max(row.MantleMaxHeight, 0.85f),
            WallClimbHeight = row.Has(Maneuver.WallClimb) ? row.WallClimbHeight : 0.4f + 0.08f * row.Rating,
            SlideTime = row.Has(Maneuver.Slide) ? row.SlideTime : 0.35f,
            WallRunTime = row.Has(Maneuver.WallRun) ? row.WallRunTime : 0.2f + 0.04f * row.Rating,
            WallRuns = Math.Max(row.WallRuns, 1),
            WallKicks = Math.Max(row.WallKicks, 1),
            AirDashes = Math.Max(row.AirDashes, 1),
            DashCooldown = row.Has(Maneuver.Dash) ? row.DashCooldown : 2f,
            LedgeJumpReach = Mathf.Max(row.LedgeJumpReach, 1.5f),
        };
    }

    private bool Beyond(Maneuver m) => !Row.Has(m);
    private bool FarBeyond(Maneuver m) => Beyond(m) && AgilityTable.UnlockRating(m) - Row.Rating > NearlyThere;

    // The attempt goes wrong. velocity: how the body is moving; spin: which way it tips over.
    private void Fail(Maneuver move, bool badly, Vector3 velocity, Vector3 spin, ref StepResult result)
    {
        MoveFailed?.Invoke(move);
        if (!badly) { _stumbleOnLanding = true; result.Velocity = velocity; return; }
        Topple(velocity, spin, ref result);
    }

    // Out of control: limp if there is a ragdoll, otherwise an ordinary fall
    private void Topple(Vector3 velocity, Vector3 spin, ref StepResult result)
    {
        Body.Velocity = velocity;
        result.JumpConsumed = true;
        StartRagdoll(spin);
        result.TookOver = IsRagdolling;
        result.Velocity = IsRagdolling ? Vector3.Zero : velocity;
        if (!IsRagdolling) FallOver(spin.Dot(Vector3.Up.Cross(-Body.GlobalBasis.Z)) >= 0f);
    }

    // For hands that hold on in a ragdoll. False once there is nothing left.
    internal bool TireGrip(float seconds)
    {
        if (!LimitedGrip) return true;
        Grip = Mathf.Max(0f, Grip - seconds / Row.GripTime);
        return Grip > 0f;
    }

    // Returns true when the hands have just given out.
    private bool UpdateGrip(float dt, ref StepResult result)
    {
        if (!LimitedGrip) { Grip = 1f; return false; }
        if (IsLimbClimbing) return false; // sees to its own
        if (!IsGripping)
        {
            if (!IsLedgeClimbing && Body.IsOnFloor()) Grip = Mathf.Min(1f, Grip + dt / GripRecovery);
            return false;
        }
        if (WorksAlongLine) return false;
        Grip -= dt * (OneHanded ? OneHandedDrain : 1f) / Row.GripTime;
        if (Grip > 0f) return false;
        Grip = 0f;
        Vector3 away = IsOnLedge ? LedgeNormal : IsOnPole ? -SwingForward : Vector3.Zero, forward = IsOnLedge ? -LedgeNormal : IsOnZip || IsOnPipe ? Flat(LineDirection).Normalized() : SwingForward;
        if (IsOnZip) away = Flat(LineDirection) * ZipSpeed;
        ReleaseLedge();
        ReleaseBar();
        ReleasePole();
        ReleaseZip();
        ReleasePipe();
        _ledgeCooldown = _barCooldown = 1f;
        LedgeSlipped?.Invoke();
        Topple(away * 1.2f, Vector3.Up.Cross(forward) * -1.2f, ref result);
        return true;
    }
}
