using System;
using System.Collections.Generic;
using Godot;
using ParkourWeapons;

namespace ParkourClasses;

public enum SwordState { Ready, WindUp, Swing, Recover, Bounce, Bound }

// What a swing ran into
public enum BladeMeeting { Block, Parry, Lock, Catch, Wall, Beat }

// A sword its holder steers. The blade is really where it looks to be: a swing starts from there and sweeps through whatever is in its
// way, and only a blade in the way stops it. Players and enemies use the same one. The host sets Steering and Steer, calls Swing, Break and
// Tick (every physics frame, after the body has turned), and draws it from Pose.
[GlobalClass]
public partial class Sword : Node
{
    [Export] public float Damage { get; set; } = 18f;
    [Export] public float ThrustDamage { get; set; } = 14f;
    [Export] public float Knockback { get; set; } = 2.5f;
    [Export] public float WindUpTime { get; set; } = 0.14f;
    [Export] public float SwingTime { get; set; } = 0.2f;
    [Export] public float RecoverTime { get; set; } = 0.24f;
    [Export] public float Quickness { get; set; } = 1f;             // how fast the blade follows the stick
    [Export] public float Thickness { get; set; } = 0.1f;           // metres between two blades that still count as touching, more when both are cutting, or at a thrust
    [Export] public float ParrySpeed { get; set; } = 1.2f;          // m/s: a blade moving into a swing this fast knocks it away
    [Export] public float ParryTime { get; set; }                   // seconds after such a move that it still does, coming from anywhere
    [Export] public float HiltReach { get; set; } = 0.24f;          // share of the blade next to the crossguard that catches
    [Export] public float LockTime { get; set; } = 2.5f;
    [Export] public float CatchTime { get; set; } = 1.4f;
    [Export] public float ShoveCost { get; set; } = 20f;            // stamina, to break a lock
    [Export] public bool Parries { get; set; } = true;              // false: its holder only ever blocks
    [Export] public bool Catches { get; set; } = true;
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask { get; set; } = 1;

    public Combatant Fighter { get; set; }
    public WeaponFamiliarity Familiarity { get; set; }              // optional
    public WeaponItem Item { get; set; } = WeaponItem.Own(Weapon.Sword);

    public bool Steering { get; set; }          // the blade goes where Steer says
    public Vector2 Steer { get; set; }          // (1, 0) is the holder's right, (0, 1) overhead
    public (Vector2 From, BodyZone Part)? Called { get; set; }  // the part a swing goes for with Steering off, and the side to cut from
    public bool Able { get; set; } = true;      // false while its holder's hands or feet are busy with something else
    public float Pushing { get; set; } = 0.5f;  // how hard it leans into a blade lock, on top of the holder's strength

    public SwordState State { get; private set; }
    public Vector2 Spot { get; private set; }               // where the blade is, as Steer
    public Transform3D Pose { get; private set; } = BladePose.Slack;    // in the body's space, see BladePose
    public Transform3D WasPose { get; private set; } = BladePose.Slack;    // a physics frame ago
    public Sword Other => _bind?.Against(this);             // whose blade it is locked with, or holds, or is held by
    public bool IsLocked => _bind is { Catch: false };
    public bool HasCaught => _bind is { Catch: true } bind && bind.A == this;
    public bool IsCaught => _bind is { Catch: true } bind && bind.B == this;
    public float Lean => _bind == null ? 0f : _bind.A == this ? _bind.Lean : -_bind.Lean;    // 1 has won the lock
    public bool IsBusy => State != SwordState.Ready;
    public bool Drawn { get => _drawn; set { if (_drawn == value) return; _drawn = value; Cancel(); Spot = Vector2.Zero; if (value) Familiarity?.Drawn(Item.Id); DrawnChanged?.Invoke(value); } }

    public event Action<bool> DrawnChanged;                             // in the hand, or away or lost
    public event Action<bool> Swung;                                    // a thrust?
    public event Action<BladeMeeting, bool, Vector3> Met;               // was it this one's swing, and where
    public event Action<Combatant, HitResult, float> Cut;               // the damage
    public event Action<bool> LockEnded;                                // did this one win?
    public event Action<bool> Disarmed;                                 // did this one do it?

    private const int Steps = 5;        // the sweep is looked at this many times a frame
    private static readonly List<Sword> All = new();

    // Two blades held together
    private sealed class Bind
    {
        public Sword A, B;              // for a catch, A has hold of B's
        public bool Catch;
        public float Lean, Left;
        public Sword Against(Sword one) => one == A ? B : A;
    }

    private Bind _bind;
    private bool _drawn, _flipped, _queued, _hurt;
    private Vector2 _from;
    private BodyZone? _for;
    private float _time, _length, _pace = 1f, _rest, _bounced;
    private Transform3D _start;
    private readonly HashSet<Combatant> _struck = new();
    private PhysicsRayQueryParameters3D _ray;

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() { Release(); All.Remove(this); }

    private Transform3D Body => new(Fighter.Body.GlobalBasis.Orthonormalized(), Fighter.Body.GlobalPosition);
    private bool InTheWay => Usable && (Steering || IsBusy);        // held loosely it stops nothing
    public Vector3 On(float along) => Body * BladePose.On(Pose, along);
    private bool Usable => Drawn && Able && Fighter.IsAlive && Fighter.Stunned <= 0f && Fighter.HeldBy == null && Fighter.Floored <= 0f;

    // From wherever the blade is. Pressed early, it follows the swing before.
    public bool Swing()
    {
        if (!Usable) return false;
        if (IsLocked) { Heave(); return true; }
        if (IsCaught) { _bind.Left -= 0.12f * Fighter.Stats.Grip; return true; }
        if (HasCaught) Release();
        if (State is SwordState.WindUp or SwordState.Swing or SwordState.Bounce || (State == SwordState.Recover && _time < _length * 0.45f)) { _queued = true; return true; }
        // The stick in the middle thrusts. Let go of, the blade cuts down from the right, then back again
        return Begin(!Steering && Called is { } called ? called.From : Steering && Spot.Length() <= 0.35f ? Vector2.Zero : Side, Plain);
    }

    private bool Begin(Vector2 from, SwordWork work)
    {
        if (!Fighter.Spend(work.Stamina)) return false;
        (_from, _for, _work, _feint) = (from, Steering ? null : Called?.Part, work, false);
        _pace = work.Pace * (Familiarity?.Time(Item.Id) ?? 1f) / CharacterStats.Scale(Fighter.Stats.Strength, 0.9f, 1.1f) * (Fighter.Tired ? CombatTempo.Tired : 1f);
        Fighter.Coming = from == Vector2.Zero || Mathf.Abs(from.Y) > Mathf.Abs(from.X) ? (Low ? StrikeHeight.Low : StrikeHeight.Middle, false) : (Low ? StrikeHeight.Low : StrikeHeight.High, true);
        _queued = _hurt = false;
        _struck.Clear();
        _start = Pose;
        Enter(SwordState.WindUp, WindUpNow * _pace);
        return true;
    }

    // Seconds, with the weight of combat on them
    private float WindUpNow => CombatTempo.Sword(WindUpTime, 0.147f, Fighter);
    private float SwingNow => CombatTempo.Sword(SwingTime, 0.053f, Fighter);
    private float RecoverNow => CombatTempo.Sword(RecoverTime, 0.207f, Fighter);
    public float CutsIn => State == SwordState.WindUp ? _length - _time + SwingNow * _pace * 0.5f : 0f;
    private bool Low => _for is BodyZone.LeftLeg or BodyZone.RightLeg;

    private void Heave() => _bind.Lean += (_bind.A == this ? 0.14f : -0.14f) * Fighter.Stats.Grip;

    // Out of a blade lock with a shove, or with a caught blade, wrenching it from their hand. False when there is nothing to break
    public bool Break()
    {
        if (!Usable || _bind == null || IsCaught) return false;
        var other = Other;
        if (HasCaught) { KnockAway(other.Fighter); return true; }
        if (!Fighter.Spend(ShoveCost)) return false;
        Release();
        other.Fighter.Shove(other.Fighter.Body.GlobalPosition - Fighter.Body.GlobalPosition, 6f);
        other.Fighter.Unbalance(0f, 0.25f);
        return true;
    }

    // Knocked out of the hand
    private void Lose()
    {
        Drawn = false;
        Disarm(Fighter);
    }

    public void Cancel()
    {
        Release();
        _queued = false;
        State = SwordState.Ready;
        Fighter.BlowIn = 0f;
    }

    private void Release()
    {
        if (_bind is not { } bind) return;
        bind.A._bind = bind.B._bind = null;
        bind.A.Enter(SwordState.Recover, 0.12f);
        bind.B.Enter(SwordState.Recover, bind.Catch ? 0.3f : 0.12f);
    }

    private void Enter(SwordState state, float seconds) => (State, _time, _length) = (state, 0f, seconds);

    public void Tick(float dt)
    {
        WasPose = Pose;
        if (!Drawn) return;
        if (!Usable) { if (State != SwordState.Ready) Cancel(); Follow(BladePose.Slack, dt, 0.8f); return; }
        if (_bind != null) { Hold(dt); return; }

        _time += dt;
        float t = Mathf.Clamp(_time / Mathf.Max(_length, 0.001f), 0f, 1f);
        Fighter.BlowIn = State == SwordState.WindUp ? _length - _time + SwingNow * _pace * 0.4f : 0f;
        switch (State)
        {
            case SwordState.WindUp:
                Pose = _start.InterpolateWith(BladePose.Cut(_from, 0f), Mathf.SmoothStep(0f, 1f, t));
                if (t < 1f) break;
                if (_feint) { CallOff(); break; }
                Enter(SwordState.Swing, SwingNow * _pace);
                Clear();
                Swung?.Invoke(_from == Vector2.Zero);
                break;
            case SwordState.Swing:
                float was = Mathf.Clamp((_time - dt) / _length, 0f, 1f);
                Sweep(was, t, dt);
                if (State != SwordState.Swing || t < 1f) break;
                Finish(-_from.LimitLength(0.9f), RecoverNow * _pace);
                break;
            case SwordState.Bounce:
                Pose = BladePose.Cut(_from, Mathf.Max(0f, _bounced - 0.45f * Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, t * 2.5f))));
                if (t >= 1f) Finish(_from, 0.08f);
                break;
            default:
                if (State == SwordState.Recover && t >= 1f) State = SwordState.Ready;
                if (_queued && (State == SwordState.Ready || t >= 0.45f) && Swing()) break;
                Rest(dt);
                break;
        }
    }

    private void Finish(Vector2 spot, float recover)
    {
        (Spot, _rest) = (spot, 0.7f);
        _flipped = spot.X < 0f;
        Familiarity?.Earn(Item.Id, 12f, _hurt);
        Enter(SwordState.Recover, recover);
    }

    // To where it is steered, or for a moment where the last swing left it, then in front
    private void Rest(float dt)
    {
        Vector2 goal = Steering ? Steer.LimitLength(1f) : (_rest -= dt) > 0f ? Spot : Vector2.Zero;
        float quick = Quickness / Mathf.Max(Familiarity?.Time(Item.Id) ?? 1f, 0.1f);
        Spot = Spot.MoveToward(goal, 7f * quick * dt);
        Follow(BladePose.At(Spot, ref _flipped), dt, quick);
        _swept = Steering && SpeedAt(1f, dt).Length() > ParrySpeed ? ParryTime : _swept - dt;
    }

    // The hands only move so fast
    private void Follow(Transform3D goal, float dt, float quick)
    {
        Quaternion now = Pose.Basis.GetRotationQuaternion(), then = goal.Basis.GetRotationQuaternion();
        float off = now.AngleTo(then), turn = off < 0.001f ? 1f : Mathf.Min(1f, 13f * quick * dt / off);
        Pose = new Transform3D(new Basis(now.Slerp(then, turn).Normalized()), Pose.Origin.MoveToward(goal.Origin, 4.5f * quick * dt));
    }

    // --- what the blade runs into

    private void Sweep(float from, float to, float dt)
    {
        var body = Body;
        for (int i = 1; i <= Steps; i++)
        {
            float t = Mathf.Lerp(from, to, i / (float)Steps);
            Pose = BladePose.Cut(_from, t);
            Vector3 hilt = body * BladePose.On(Pose, 0f), tip = body * BladePose.On(Pose, 1f);
            foreach (var other in All)
            {
                if (other == this || !other.InTheWay || other.Fighter.Team == Fighter.Team || other.Fighter.Body.GlobalPosition.DistanceTo(body.Origin) > 3.5f) continue;
                if (BladePose.Gap(hilt, tip, other.On(0f), other.On(1f), out float mine, out float theirs) > Thickness * (other.State is SwordState.WindUp or SwordState.Swing || _from == Vector2.Zero ? 2.5f : 1f)) continue;
                _bounced = t;
                Meet(other, mine, theirs, dt);
                return;
            }
            foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
            {
                if (node is not Combatant foe || foe == Fighter || foe.Team == Fighter.Team || !foe.IsAlive || _struck.Contains(foe)) continue;
                Vector3 feet = foe.Body.GlobalPosition;
                if (feet.DistanceTo(body.Origin) > 3.5f || BladePose.Gap(hilt, tip, feet + Vector3.Up * 0.25f, feet + Vector3.Up * Mathf.Max(0.3f, foe.Height - 0.2f), out float along, out _) > foe.Radius * 0.85f) continue;
                Strike(foe, body * BladePose.On(Pose, along), _from == Vector2.Zero ? null : body.Basis * (BladePose.On(Pose, along) - BladePose.On(BladePose.Cut(_from, t - 0.05f), along)));
            }
            if (!Wall(body * Pose.Origin, tip, out Vector3 at, out Vector3 normal)) continue;
            if (_met is Prop prop) { prop.TakeBlow(_from == Vector2.Zero ? ThrustDamage : Damage, at, -normal); if (prop.IsBroken || !prop.Kind.Solid) continue; }
            _bounced = t;
            CombatFx.Burst(Fighter.Body.GetParent(), at, CombatFx.Gold, 14, 3f, 0.08f, normal);
            Met?.Invoke(BladeMeeting.Wall, true, at);
            Rebound(0.4f);
            return;
        }
    }

    // People aren't walls
    private void Clear()
    {
        var bodies = new Godot.Collections.Array<Rid>();
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
            if (node is Combatant { Body: CollisionObject3D body }) bodies.Add(body.GetRid());
        _ray = new PhysicsRayQueryParameters3D { Exclude = bodies };
    }

    private GodotObject _met;

    private bool Wall(Vector3 from, Vector3 to, out Vector3 at, out Vector3 normal)
    {
        (_ray.From, _ray.To, _ray.CollisionMask) = (from, to, WorldMask | 2);     // small props are only on the second
        using var hit = Fighter.Body.GetWorld3D().DirectSpaceState.IntersectRay(_ray);
        (at, normal) = hit.Count > 0 ? (hit["position"].AsVector3(), hit["normal"].AsVector3()) : (default, default);
        _met = hit.Count > 0 ? hit["collider"].AsGodotObject() : null;
        return hit.Count > 0 && (_met is Prop || _met is CollisionObject3D body && (body.CollisionLayer & WorldMask) != 0 || _met is not CollisionObject3D);
    }

    private HitInfo Blow(Combatant foe) => new()
    {
        Source = Fighter, Direction = ((foe.Body.GlobalPosition - Fighter.Body.GlobalPosition) with { Y = 0f }).Normalized(), Swept = true, Poise = _work.Poise, Recover = RecoverNow * _pace, Height = Fighter.Coming.Height, Round = Fighter.Coming.Round,
        Damage = (_from == Vector2.Zero ? ThrustDamage : Damage) * _work.Damage * Fighter.Wounds.Force * (Familiarity?.Damage(Item.Id) ?? 1f), Knockback = Knockback * _work.Knockback, Stun = 0.15f, BackstabMult = _from == Vector2.Zero ? 2f : 1f,
    };

    private void Strike(Combatant foe, Vector3 at, Vector3? way)
    {
        _struck.Add(foe);
        float health = foe.Health;
        if (_for is { } part && foe.PointOn(part) is var mark && mark.DistanceTo(at) < 0.45f) at = mark;
        bool open = IsOpen(foe);
        var result = foe.Take(Blow(foe) with { At = at, Cuts = true, Along = way });
        if (_work.Beats && result != HitResult.Evaded) Beat(foe, open);
        _hurt |= foe.Health < health;
        CombatFx.Burst(Fighter.Body.GetParent(), at, result == HitResult.Hit ? CombatFx.Blood : CombatFx.Steel, 12, 3f, 0.09f);
        Cut?.Invoke(foe, result, health - foe.Health);
    }

    private float _swept;
    // m/s through the world of a point on the blade, from the hands alone
    private Vector3 SpeedAt(float along, float dt) => Body.Basis * (BladePose.On(Pose, along) - BladePose.On(WasPose, along)) / dt;

    private void Meet(Sword other, float mine, float theirs, float dt)
    {
        var foe = other.Fighter;
        Vector3 at = (On(mine) + other.On(theirs)) * 0.5f;
        Vector3 my = Body.Basis * (BladePose.On(BladePose.Cut(_from, _bounced), mine) - BladePose.On(BladePose.Cut(_from, _bounced - 0.05f), mine));
        bool ready = other.State is SwordState.Ready or SwordState.Recover;
        BladeMeeting kind = _work.Beats && other.State != SwordState.Swing ? BladeMeeting.Beat : other.State is SwordState.Swing or SwordState.WindUp ? BladeMeeting.Lock
            : ready && other.Parries && other.Steering && (other._swept > 0f || other.SpeedAt(theirs, dt).Dot(-my.Normalized()) > other.ParrySpeed) ? BladeMeeting.Parry
            : ready && other.Catches && other.Steering && theirs < other.HiltReach && other._bind == null ? BladeMeeting.Catch : BladeMeeting.Block;
        CombatFx.Burst(Fighter.Body.GetParent(), at, kind == BladeMeeting.Parry ? CombatFx.Steel : CombatFx.Gold, kind == BladeMeeting.Block ? 18 : 32, 4.5f, 0.1f);
        _struck.Add(foe);
        switch (kind)
        {
            case BladeMeeting.Lock:
                Join(other, false, LockTime);
                break;
            case BladeMeeting.Catch:
                other.Join(this, true, CatchTime * foe.Stats.Grip / Fighter.Stats.Grip);
                break;
            case BladeMeeting.Parry:
                Rebound(0.75f);
                Fighter.Unbalance(CombatRules.ParryPoise, 0.55f);
                Fighter.Exposed = Mathf.Max(Fighter.Exposed, 1.2f);
                other.Familiarity?.Earn(other.Item.Id, 15f, true);
                break;
            case BladeMeeting.Beat:
                Beat(foe, IsOpen(foe));
                Rebound(0.15f);
                break;
            default:
                foe.Take(Blow(foe) with { OnBlade = true });
                Rebound(0.3f);
                break;
        }
        Met?.Invoke(kind, true, at);
        other.Met?.Invoke(kind, false, at);
    }

    private void Rebound(float seconds)
    {
        _queued = false;
        Enter(SwordState.Bounce, seconds * _pace);
    }

    // --- locked and caught blades

    private void Join(Sword other, bool caught, float seconds)
    {
        other._bind?.Against(other).Release();
        _bind = other._bind = new Bind { A = this, B = other, Catch = caught, Left = seconds };
        _queued = other._queued = false;
        Enter(SwordState.Bound, seconds);
        other.Enter(SwordState.Bound, seconds);
    }

    // Each moves its own blade, and the first of the two decides
    private void Hold(float dt)
    {
        var bind = _bind;
        var other = Other;
        _time += dt;
        Fighter.BlowIn = 0f;
        if (!IsInstanceValid(other) || !other.Usable || other.Fighter.Body.GlobalPosition.DistanceTo(Fighter.Body.GlobalPosition) > 2.6f) { Release(); return; }
        if (!bind.Catch)
        {
            var pose = BladePose.Crossed;
            pose.Origin += new Vector3(0f, 0.008f * Mathf.Sin(_time * 30f), -0.12f * Mathf.Clamp(Lean, -1f, 1f));
            Follow(pose, dt, 1f);
        }
        if (bind.A != this) return;
        bind.Left -= dt;
        if (bind.Catch) { if (bind.Left <= 0f) Release(); return; }
        bind.Lean += (Pushing * Fighter.Stats.Grip - other.Pushing * other.Fighter.Stats.Grip) * dt;
        if (Mathf.Abs(bind.Lean) < 1f && bind.Left > 0f) return;
        var (won, lost) = bind.Lean >= 0f ? (this, other) : (other, this);
        Release();
        lost.Fighter.Unbalance(45f, 0.7f);
        lost.Fighter.Exposed = Mathf.Max(lost.Fighter.Exposed, 1.2f);
        lost.Fighter.Shove(lost.Fighter.Body.GlobalPosition - won.Fighter.Body.GlobalPosition, 4f);
        won.LockEnded?.Invoke(true);
        lost.LockEnded?.Invoke(false);
    }

    // --- a blow that isn't a sword's

    // Whether the blade is between the two chests just now, and moving to meet it
    public (bool Blocks, bool Parries) Answer(HitInfo hit)
    {
        if (!InTheWay || State is SwordState.Swing or SwordState.Bounce or SwordState.Bound) return default;
        Vector3 chest = Fighter.Body.GlobalPosition + Vector3.Up * 1.25f, from = hit.Source != null ? hit.Source.Body.GlobalPosition + Vector3.Up * 1.25f : chest - hit.Direction * 1.5f;
        if ((from - chest).Dot(Fighter.Facing) <= 0f || BladePose.Gap(from, chest, On(0f), On(1f), out _, out float along) > 0.28f) return default;
        return (true, Parries && Steering && (_swept > 0f || SpeedAt(along, 1f / Engine.PhysicsTicksPerSecond).Length() > ParrySpeed * 1.5f));
    }
}
