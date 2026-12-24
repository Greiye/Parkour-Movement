using System;
using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// Climbing a wall limb by limb, in the manner of Cairn. Off by default. Pushing in a direction moves whichever limb lags behind
// most; holding a limb's button moves that one alone with the stick, and letting go puts it down.
//
// Bare wall can't be held. It takes a hold, a Node3D in the HoldGroup with an optional "quality" metadata of 0 to 1, or a small
// ledge standing out from the wall, which needs no marking. What tires the hands is how little the feet carry, how poor the
// holds are and how the body hangs, so the way to last is to find good feet and stay over them.
public partial class ParkourMotor
{
    public sealed class ClimbLimb
    {
        public bool IsHand { get; init; }
        public float Side { get; init; }            // -1 left, 1 right
        public bool On { get; internal set; }       // has hold of the wall
        public Vector3 Point { get; internal set; } // where it is now
        public Vector3 Normal { get; internal set; }
        public float Quality { get; internal set; } // 0..1, of the hold it is on or going to
        internal Vector3 From, To;
        internal float Moved = 1f;                  // 0..1 through a move
    }

    [ExportGroup("Limb climbing")]
    [Export] public bool LimbClimbing { get; set; }
    [Export] public bool AutoLimbs { get; set; } = true;            // off: only the limb buttons move limbs
    [Export] public string HoldGroup { get; set; } = "climb_hold";
    [Export] public float LedgeQuality { get; set; } = 0.75f;       // of a ledge with no holds marked; a thin one is worse
    [Export] public float HoldReach { get; set; } = 0.32f;          // how far from where it wants to be a limb looks for a hold
    [Export] public float LimbMoveTime { get; set; } = 0.3f;        // seconds, before agility
    [Export] public float ClimbDrain { get; set; } = 1.5f;          // how fast the hands tire, compared with hanging from a ledge

    public event Action LimbClimbStarted;
    public event Action LimbClimbEnded;
    public event Action<int> LimbPlaced;

    // Left hand, right hand, left leg, right leg: the order of ParkourRagdoll.LimbActions, whose buttons these use
    public IReadOnlyList<ClimbLimb> Limbs => _limbs;
    public bool IsLimbClimbing { get; private set; }
    public int FreeLimb { get; private set; } = -1;                 // the one being moved by its button
    public Vector3 FreeLimbGoal { get; private set; }               // where it would be put down
    public Vector3 ClimbNormal { get; private set; }
    public float ClimbStrain { get; private set; }                  // 0 = resting, 1 = like hanging from a ledge

    private const float ClimbDistance = 0.38f, ShoulderHeight = 1.42f, HipHeight = 0.95f, ArmReach = 0.74f, LegReach = 0.88f;

    private readonly ClimbLimb[] _limbs = { new() { IsHand = true, Side = -1f }, new() { IsHand = true, Side = 1f }, new() { Side = -1f }, new() { Side = 1f } };
    private Vector3 _limbAim;
    private float _climbCooldown;

    private Vector3 ClimbRight => Vector3.Up.Cross(ClimbNormal).Normalized();

    // Where a limb is at ease, and the joint it reaches from, for a body standing at feet
    private Vector3 AtEase(ClimbLimb limb, Vector3 feet) => feet - ClimbNormal * ClimbDistance + ClimbRight * limb.Side * (limb.IsHand ? 0.26f : 0.2f) + Vector3.Up * (limb.IsHand ? 1.72f : 0.22f);
    private Vector3 JointOf(ClimbLimb limb, Vector3 feet) => feet + ClimbRight * limb.Side * (limb.IsHand ? 0.17f : 0.1f) + Vector3.Up * (limb.IsHand ? ShoulderHeight : HipHeight);

    private bool TryStartLimbClimb(float dt, Vector3 wishDir, ref StepResult result)
    {
        if (_climbCooldown > 0f) { _climbCooldown -= dt; return false; }
        if (!LimbClimbing || _peeking || !JumpPressed || !Allows(MoveSet.Climbing) || Grip < 0.1f) return false;
        Vector3 dir = Flat(wishDir).LengthSquared() > 0.01f ? Flat(wishDir).Normalized() : Flat(-Body.GlobalBasis.Z).Normalized();
        if (!TallWall(dir, 0.95f, out Vector3 point, out Vector3 normal)) return false;
        normal = Flat(normal).Normalized();
        if (dir.Dot(normal) > -0.6f) return false;
        Vector3 feet = (point + normal * ClimbDistance) with { Y = Body.GlobalPosition.Y + (Body.IsOnFloor() ? 0.2f : 0f) };
        ClimbNormal = normal;
        if (!Fits(feet)) return false;
        _holds.Clear();
        foreach (var node in Body.GetTree().GetNodesInGroup(HoldGroup)) if (node is Node3D hold) _holds.Add(hold);
        int hands = 0;
        foreach (var limb in _limbs)
        {
            limb.On = FindHold(AtEase(limb, feet), limb, JointOf(limb, feet), out Vector3 at, out Vector3 up, out float quality);
            limb.Moved = 0f;
            limb.From = limb.Point = Body.GlobalPosition + Body.GlobalBasis.X.Normalized() * limb.Side * 0.2f + Vector3.Up * (limb.IsHand ? 1f : 0.15f);
            (limb.To, limb.Normal, limb.Quality) = limb.On ? (at, up, quality) : (AtEase(limb, feet) + normal * 0.1f, normal, 0f);
            if (limb.On && limb.IsHand) hands++;
        }
        if (hands == 0) return false;
        EndCrouch();
        EndWallClimb();
        EndWallRun();
        ResetAirCounters();
        _dashTimer = _jumpLock = 0f;
        FreeLimb = -1;
        IsLimbClimbing = true;
        LimbClimbStarted?.Invoke();
        result.Velocity = Body.Velocity = Vector3.Zero;
        result.JumpConsumed = result.TookOver = true;
        return true;
    }

    private void EndLimbClimb(float cooldown = 0.35f)
    {
        if (!IsLimbClimbing) return;
        IsLimbClimbing = false;
        FreeLimb = -1;
        _climbCooldown = cooldown;
        LimbClimbEnded?.Invoke();
    }

    // The best thing to hold near a point: a hold within a hand's breadth or two, or a small ledge. Never the bare wall.
    private bool FindHold(Vector3 near, ClimbLimb limb, Vector3 joint, out Vector3 point, out Vector3 normal, out float quality)
    {
        (point, normal, quality) = (near, ClimbNormal, 0f);
        float best = 0f, reach = limb.IsHand ? ArmReach : LegReach;
        foreach (var hold in _holds)
        {
            if (!IsInstanceValid(hold)) continue;
            Vector3 at = hold.GlobalPosition;
            float off = at.DistanceTo(near);
            if (off > HoldReach || at.DistanceTo(joint) > reach) continue;
            float good = hold.HasMeta("quality") ? hold.GetMeta("quality").AsSingle() : 0.9f;
            if (good - off < best || Taken(at, limb)) continue;
            (best, point, quality) = (good - off, at, good);
        }
        if (FindLip(near, out Vector3 lip, out float sound) && sound - lip.DistanceTo(near) > best && lip.DistanceTo(joint) <= reach && !Taken(lip, limb)) (point, quality) = (lip, sound);
        if (quality <= 0f) return false;
        if (!Cast(point + ClimbNormal * 0.5f + Vector3.Down * 0.06f, point - ClimbNormal * 0.3f + Vector3.Down * 0.06f, out _, out Vector3 face, out _)) return true;
        if (Mathf.Abs(face.Y) < 0.75f && face.Dot(ClimbNormal) > 0.4f) normal = face;
        return true;
    }

    // The top of something that sticks out of the wall near a point
    private bool FindLip(Vector3 near, out Vector3 lip, out float quality)
    {
        (lip, quality) = (near, 0f);
        // Where the wall itself is: the furthest in of three looks, as one may meet the front of the ledge
        float depth = -1f;
        for (int i = -1; i <= 1; i++)
        {
            Vector3 from = near + Vector3.Up * i * 0.2f + ClimbNormal * 0.5f;
            if (Cast(from, from - ClimbNormal * 0.85f, out Vector3 face, out _, out _)) depth = Mathf.Max(depth, (from - face).Dot(ClimbNormal) - 0.5f);
        }
        if (depth <= -1f) return false;
        Vector3 wall = near - ClimbNormal * depth;
        foreach (float way in LipDepths)
        {
            Vector3 over = wall + ClimbNormal * way + Vector3.Up * HoldReach;
            if (!Cast(over, over + Vector3.Down * HoldReach * 2f, out Vector3 top, out Vector3 up, out _) || up.Y < 0.7f) break;
            (lip, quality) = (top - ClimbNormal * (way - 0.02f), way > 0.04f ? LedgeQuality : LedgeQuality * 0.7f);
        }
        return quality > 0f;
    }

    private static readonly float[] LipDepths = { 0.02f, 0.05f };
    private readonly List<Node3D> _holds = new();

    private bool Taken(Vector3 at, ClimbLimb by) => Array.Exists(_limbs, l => l != by && l.IsHand == by.IsHand && l.On && l.To.DistanceTo(at) < 0.09f);

    private void MoveLimb(ClimbLimb limb, Vector3 to, Vector3 normal, float quality)
    {
        (limb.From, limb.To, limb.Normal, limb.Quality, limb.Moved, limb.On) = (limb.Point, to, normal, quality, 0f, false);
    }

    private void StepLimbClimb(float dt, AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        result.Velocity = Body.Velocity = Vector3.Zero;
        result.JumpConsumed = result.TookOver = true;
        Vector3 wish = Flat(wishDir), feet = Body.GlobalPosition;
        float side = wish.Dot(ClimbRight), up = -wish.Dot(ClimbNormal);

        if (Input.IsActionJustPressed(SlideAction)) { EndLimbClimb(); Drop(-ClimbNormal); return; }
        if (JumpPressed)
        {
            Vector3 wall = ClimbNormal;
            EndLimbClimb(0.25f);
            result.TookOver = false;
            if (up < -0.5f) StartWallJump(wall, LimitAngle(wall, wish.Normalized()) * WallKickOut, WallKickUp, ref result);
            else result.Velocity = Vector3.Up * WallKickUp * 0.85f + ClimbRight * side * 1.5f; // a spring to something higher; jump again to catch hold
            return;
        }

        int moving = -1;
        for (int i = 0; i < 4; i++)
        {
            var limb = _limbs[i];
            if (limb.Moved >= 1f) continue;
            limb.Moved = Mathf.Min(1f, limb.Moved + dt / ScaleDuration(LimbMoveTime));
            limb.Point = limb.From.Lerp(limb.To, Mathf.SmoothStep(0f, 1f, limb.Moved)) + ClimbNormal * 0.1f * Mathf.Sin(limb.Moved * Mathf.Pi);
            if (limb.Moved >= 1f) { limb.On = limb.Quality > 0f; if (limb.On) LimbPlaced?.Invoke(i); }
            else moving = i;
        }
        // With nothing to stand on or hold, a limb hangs by the wall and feels for something
        for (int i = 0; i < 4; i++)
        {
            if (_limbs[i] is not { Quality: <= 0f, Moved: >= 1f } idle || i == FreeLimb) continue;
            idle.Point = idle.Point.Lerp(AtEase(idle, feet) + ClimbNormal * 0.06f, 1f - Mathf.Exp(-8f * dt));
            if (AutoLimbs && moving < 0 && StepLimb(idle, Vector3.Zero, feet)) moving = i;
        }

        FreeByButton(dt, side, up, feet);
        if (FreeLimb < 0 && moving < 0 && AutoLimbs && new Vector2(side, up).Length() > 0.3f)
        {
            if (up < -0.5f && Hit(feet + Vector3.Up * 0.1f, Vector3.Down, 0.3f, out _)) { EndLimbClimb(); return; } // back on the ground
            Vector3 dir = (ClimbRight * side + Vector3.Up * up).Normalized();
            if (up > 0.5f && TryGrabLedge(0f, row, Vector3.Zero, -ClimbNormal)) { EndLimbClimb(); return; }
            // The limb that trails furthest goes first
            var order = new List<ClimbLimb>(_limbs);
            order.Sort((a, b) => (a.Point - AtEase(a, feet)).Dot(dir).CompareTo((b.Point - AtEase(b, feet)).Dot(dir)));
            foreach (var limb in order)
                if (StepLimb(limb, dir, feet)) break;
        }

        // The body settles between whatever holds it
        Vector3 middle = Vector3.Zero, faces = Vector3.Zero;
        int held = 0;
        foreach (var limb in _limbs)
        {
            if (limb.Quality <= 0f || (FreeLimb >= 0 && limb == _limbs[FreeLimb])) continue;
            middle += limb.Point - (AtEase(limb, feet) - feet);
            faces += limb.Normal;
            held++;
        }
        if (held > 0)
        {
            Vector3 flat = Flat(faces);
            if (flat.LengthSquared() > 0.01f) ClimbNormal = ClimbNormal.Slerp(flat.Normalized(), 1f - Mathf.Exp(-8f * dt)).Normalized();
            Body.MoveAndCollide((middle / held - feet) * (1f - Mathf.Exp(-9f * dt)));
        }
        if (TireLimbs(dt, moving >= 0 || FreeLimb >= 0)) return;
        Vector3 off = ClimbNormal;
        EndLimbClimb(1f);
        LedgeSlipped?.Invoke();
        Topple(off * 1.2f, Vector3.Up.Cross(off) * 1.2f, ref result);
    }

    // Moves a limb on to the next hold that way: straight ahead, or failing that a little nearer, further or to one side
    private bool StepLimb(ClimbLimb limb, Vector3 dir, Vector3 feet)
    {
        bool still = dir == Vector3.Zero; // anywhere close will do
        Vector3 along = still ? Vector3.Up : dir, across = ClimbNormal.Cross(along), joint = JointOf(limb, feet) + dir * 0.15f;
        foreach (var (ahead, aside) in LimbTries)
        {
            Vector3 goal = AtEase(limb, feet) + along * (still ? ahead - 0.3f : ahead) + across * aside;
            if (!FindHold(goal, limb, joint, out Vector3 at, out Vector3 normal, out float quality) || (!still && (at - limb.Point).Dot(dir) < 0.05f)) continue;
            MoveLimb(limb, at, normal, quality);
            return true;
        }
        return false;
    }

    private static readonly (float Ahead, float Aside)[] LimbTries = { (0.3f, 0f), (0.15f, 0f), (0.45f, 0f), (0.25f, 0.25f), (0.25f, -0.25f) };

    // While a limb's button is held, the stick moves it instead of the body
    private void FreeByButton(float dt, float side, float up, Vector3 feet)
    {
        if (FreeLimb >= 0 && !LimbHeld(FreeLimb))
        {
            var limb = _limbs[FreeLimb];
            FreeLimb = -1;
            // Onto what's there, or the nearest thing on the way back
            for (float back = 0f; back < 0.9f; back += 0.2f)
                if (FindHold(FreeLimbGoal.Lerp(AtEase(limb, feet), back), limb, JointOf(limb, feet), out Vector3 at, out Vector3 normal, out float quality)) { MoveLimb(limb, at, normal, quality); break; }
            return;
        }
        for (int i = 0; i < 4 && FreeLimb < 0; i++)
        {
            if (!LimbHeld(i) || _limbs[i].Moved < 1f) continue;
            FreeLimb = i;
            _limbs[i].On = false;
            _limbAim = _limbs[i].Point;
        }
        if (FreeLimb < 0) return;
        var free = _limbs[FreeLimb];
        Vector3 joint = JointOf(free, feet);
        _limbAim += (ClimbRight * side + Vector3.Up * up) * 1.3f * dt;
        _limbAim = joint + (_limbAim - joint).LimitLength((free.IsHand ? ArmReach : LegReach) * 0.97f);
        FreeLimbGoal = FindHold(_limbAim, free, joint, out Vector3 near, out _, out float good) ? near : _limbAim;
        free.Quality = good;
        free.Point = free.Point.Lerp(_limbAim.Lerp(FreeLimbGoal, 0.5f) + ClimbNormal * 0.1f, 1f - Mathf.Exp(-14f * dt));
        free.To = free.Point;
    }

    private static bool LimbHeld(int limb) => InputMap.HasAction(ParkourRagdoll.LimbActions[limb]) && Input.IsActionPressed(ParkourRagdoll.LimbActions[limb]);

    // False when the hands can't hold any longer
    private bool TireLimbs(float dt, bool moving)
    {
        int hands = 0;
        float held = 0f, feet = 0f, bent = 0f;
        Vector3 under = Vector3.Zero;
        int feetOn = 0;
        foreach (var limb in _limbs)
        {
            bool on = limb.On || limb.Moved < 1f; // a limb on its way still counts, or every step would be a scare
            if (!on || (FreeLimb >= 0 && limb == _limbs[FreeLimb])) continue;
            if (limb.IsHand)
            {
                hands++;
                held += limb.Quality;
                bent = Mathf.Max(bent, 1f - Mathf.SmoothStep(0.3f, 0.5f, limb.Point.DistanceTo(JointOf(limb, Body.GlobalPosition))));
            }
            else { feet += limb.Quality; under += limb.Point; feetOn++; }
        }
        if (hands == 0) return false;
        float lean = feetOn == 0 ? 0f : Mathf.Abs((Body.GlobalPosition - under / feetOn).Dot(ClimbRight));
        float share = 1f - 0.36f * feet;                                                // what the feet don't carry
        ClimbStrain = share * (1.5f - held / hands) * (hands == 1 ? 1.7f : 1f) + 0.2f * bent + 0.5f * Mathf.Max(0f, lean - 0.15f);
        if (!LimitedGrip) { Grip = 1f; return true; }
        if (ClimbStrain < 0.32f && !moving) Grip = Mathf.Min(1f, Grip + dt / (GripRecovery * 4f)); // a rest: shaking the arms out
        else Grip = Mathf.Max(0f, Grip - dt * ClimbStrain * ClimbDrain / Row.GripTime);
        return Grip > 0f;
    }
}
