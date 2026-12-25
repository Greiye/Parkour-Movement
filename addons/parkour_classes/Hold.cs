using System;
using Godot;

namespace ParkourClasses;

public enum Landing { Splat, Crash, Thud, Suplex, Slam }

public enum BodyPart { Torso, Head, Wrists, Ankles }

// How soon whoever is held gets out. Never is for trying things out
public enum EscapeTime { Never, Slow, Normal, Fast }

// Just held, or on the way through one of these
public enum HoldMove { Front, Suplex, Overhead, BellyToBack, Spinebuster, RockBottom, Takeover, Snapdown, Tackle, AnklePick, ArmDrag, Ram, Swing, FaceSmash, Powerbomb, Hurricanrana }

// Keeps a grabbed body in its owner's arms, and flies it when thrown. Put it below the owner's body in the tree, so it runs
// after the owner has moved.
public partial class Hold : Node
{
    [Export] public float EscapeAt { get; set; } = 6f;
    [Export] public float EscapeRate { get; set; } = 1.5f;          // per second at full stamina, halved while pinned
    [Export] public float LongestHold { get; set; } = 6f;           // seconds without pinning
    [Export] public float PinCost { get; set; } = 22f;              // stamina per second
    [Export] public float GripBreakDamage { get; set; } = 12f;
    [Export] public float ThrowSpeed { get; set; } = 14.4f;
    [Export] public float ThrowTime { get; set; } = 0.4f;
    [Export] public float SuplexTime { get; set; } = 0.55f;         // from the lift to the ground
    [Export] public float SuplexDamage { get; set; } = 24f;
    [Export] public float LiftTime { get; set; } = 0.5f;
    [Export] public float WhipPower { get; set; } = 1.2f;           // by the wrists they run on further, and hit harder
    [Export] public float WhipTime { get; set; } = 0.6f;
    [Export] public float SafeDrop { get; set; } = 1.5f;            // thrown off something higher than this, the fall hurts too
    [Export] public float DropDamage { get; set; } = 6f;            // for each metre past that
    [Export] public float OverheadPower { get; set; } = 1.5f;       // what a throw from overhead does, compared with one from the chest

    public Combatant Fighter { get; set; }
    public Combatant Victim { get; private set; }
    public bool Pinning { get; set; }
    public BodyPart Part { get; private set; }

    // Tied up, leaning on each other: the holder gets breath back and the held one loses it
    public bool Clinching { get => _clinching && Victim != null && Move == HoldMove.Front && Ground == GroundPosition.None; set => _clinching = value; }
    private bool _clinching;
    public static float ClinchRest { get; set; } = 20f;             // stamina a second, on top of what grows back anyway
    public static float ClinchDrain { get; set; } = 14f;
    public bool Behind { get; private set; }                        // at their back
    public EscapeTime EscapeTime { get; set; } = EscapeTime.Normal;
    public HoldMove Move { get; private set; }
    public float MoveProgress => Mathf.Clamp(_moveTime / TimeOf(Move), 0f, 1f);
    public bool IsBusy => Move is not (HoldMove.Front or HoldMove.Overhead);    // nothing else can be started until it is over
    public bool IsLifted => Move == HoldMove.Overhead && MoveProgress >= 1f;
    public float Escape { get; private set; }
    public float HeldFor { get; private set; }

    public event Action Taken;
    public event Action Released;               // for any reason, throws included
    public event Action Broke;                  // the victim escaped
    public event Action<Landing> Landed;
    public event Action<HoldMove> MoveStarted;

    private readonly float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private Combatant _thrown;
    private Vector3 _flight;
    private float _flown, _moveTime, _power = 1f, _flightTime, _from;

    public override void _Ready() => Fighter.Struck += OnStruck;
    public override void _ExitTree() { Fighter.Struck -= OnStruck; Release(); EndFlight(); }

    private void OnStruck(HitInfo hit, HitResult result, float damage) { if (Victim != null && damage >= GripBreakDamage) Release(); }

    public bool CanTake(Combatant victim) => Victim == null && victim.IsAlive && victim.HeldBy == null && !victim.Carried && Fighter.Stunned <= 0f;

    public bool Take(Combatant victim, BodyPart part = BodyPart.Torso)
    {
        if (!CanTake(victim)) return false;
        Victim = victim;
        (Part, Ground) = (part, GroundPosition.None);
        Behind = CombatRules.IsBehind(Fighter.Body.GlobalPosition, victim.Body.GlobalPosition, victim.Facing);
        victim.HeldBy = Fighter;
        victim.Carried = true;
        victim.Guarding = false;
        (victim.Floored, victim.FaceDown, victim.Yielded) = (0f, false, 0f);
        Pinning = Follow = Clinching = false;
        Unpress();
        Escape = HeldFor = _moveTime = _yanked = _live = _stumbling = 0f;
        (_where, _pull, _tip, _tipping) = (Flat(victim.Body.GlobalPosition), Vector3.Zero, Vector3.Zero, Vector3.Zero);
        Move = HoldMove.Front;
        Ignore(victim, true);
        Taken?.Invoke();
        return true;
    }

    public void Release() { if (Victim is { IsAlive: true } && Pressed == Against.Edge && _press > 0.3f) LetThemFall(); else LetGo(false); }

    // Over backward, onto their neck and shoulders
    public bool Suplex() => Begin(Behind ? HoldMove.BellyToBack : HoldMove.Suplex);

    // Up over the head, to throw or slam from there
    public bool Lift() => Begin(HoldMove.Overhead);

    public bool Begin(HoldMove move)
    {
        if (Victim == null || Move != (move == HoldMove.Powerbomb ? HoldMove.Overhead : HoldMove.Front) || Ground != GroundPosition.None) return false;
        if (move == HoldMove.Swing) (_out, _turned, _letGo) = (Fighter.Facing, 0f, null);
        Unpress();
        (Move, _moveTime, Pinning) = (move, 0f, false);
        MoveStarted?.Invoke(move);
        return true;
    }

    public void Throw(Vector3 dir)
    {
        if (Move == HoldMove.Swing) { _letGo = dir; return; }
        if (Move == HoldMove.Overhead) Fling(dir, OverheadPower, ThrowTime, 2.5f);
        else if (Part == BodyPart.Wrists) Fling(dir, WhipPower, WhipTime, 0f);
        else Fling(dir, 1f, ThrowTime, 0f);
    }

    private void Fling(Vector3 dir, float power, float time, float rise)
    {
        var body = Victim;
        if (body == null) return;
        LetGo(true);
        EndFlight();
        float strength = Fighter.Stats.ThrowPower;
        _power = power * strength;
        _thrown = body;
        _flight = new Vector3(dir.X, 0f, dir.Z).Normalized() * ThrowSpeed * strength + Vector3.Up * rise;
        (_flown, _flightTime, _from) = (0f, time, body.Body.GlobalPosition.Y);
        body.Stunned = Mathf.Max(body.Stunned, time + 0.1f);
    }

    private void LetGo(bool flying)
    {
        if (Victim is not { } victim) return;
        (Victim, Locked) = (null, null);
        Unpress();
        (Pinning, Ground) = (false, GroundPosition.None);
        Fighter.Resting = true;
        if (IsInstanceValid(victim))
        {
            (victim.HeldBy, victim.HeldClip, victim.HeldPace) = (null, "", 0f);
            victim.Carried = flying;
            Move = HoldMove.Front;
            if (!flying) Ignore(victim, false);
        }
        Released?.Invoke();
    }

    private void Ignore(Combatant other, bool ignore)
    {
        if (!IsInstanceValid(other.Body) || !IsInstanceValid(Fighter.Body)) return;
        if (ignore) { other.Body.AddCollisionExceptionWith(Fighter.Body); Fighter.Body.AddCollisionExceptionWith(other.Body); }
        else { other.Body.RemoveCollisionExceptionWith(Fighter.Body); Fighter.Body.RemoveCollisionExceptionWith(other.Body); }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Victim != null) Carry(dt);
        if (_thrown != null) Fly(dt);
    }

    private void Carry(float dt)
    {
        if (!IsInstanceValid(Victim) || Victim.IsQueuedForDeletion() || !Victim.IsAlive || !Fighter.IsAlive || Fighter.Stunned > 0f) { Release(); return; }
        HeldFor += dt;
        Fighter.Resting = !Pinning;
        bool tires = EscapeTime != EscapeTime.Never;
        if (Pinning)
        {
            if (tires) Fighter.Stamina = Mathf.Max(0f, Fighter.Stamina - PinCost * Fighter.Stats.StaminaCost * dt);
            Victim.Marked = Mathf.Max(Victim.Marked, 0.2f);
            if (Fighter.Stamina <= 0f) { if (Ground == GroundPosition.None) { Release(); return; } Pinning = false; }
        }
        else if (tires && !IsBusy && Ground == GroundPosition.None && Locked == null && HeldFor > LongestHold * Fighter.Stats.HoldTime) { Release(); return; }

        if (Clinching)
        {
            Fighter.Stamina = Mathf.Min(Fighter.FullStamina, Fighter.Stamina + ClinchRest * dt);
            Victim.Stamina = Mathf.Max(0f, Victim.Stamina - ClinchDrain * dt);
            Victim.Breathless = Mathf.Max(Victim.Breathless, 0.2f);
        }

        _moveTime += dt;
        (Victim.HeldClip, Victim.HeldPace) = (ClipHeld, Locked != null ? 1f / LockTime : 0f);
        if (!IsBusy && Struggle(dt)) return;
        if (Locked != null && Squeeze(dt)) return;
        Vector3 ahead = Fighter.Facing;
        if (Locked != null && Ground == GroundPosition.None) { StandLocked(ahead, dt); return; }
        if (Move == HoldMove.Front && Ground == GroundPosition.None) { if (!Pressing(ahead, dt)) Drag(ahead, dt); return; }
        (_where, _pull, _tip, _tipping, Victim.Lean) = (null, Vector3.Zero, Vector3.Zero, Vector3.Zero, Victim.Lean * Mathf.Exp(-12f * dt));
        if (Falls.TryGetValue(Move, out var fall)) { Falling(fall); return; }
        if (Move == HoldMove.FaceSmash) { Smashing(dt); return; }
        if (Move == HoldMove.Swing) { Swinging(dt); return; }
        if (Ground != GroundPosition.None) { OnGround(dt); return; }

        Stand(ahead, Behind);
        var hit = Victim.Body.MoveAndCollide(ahead * (Fighter.Radius + Victim.Radius - 0.15f + Reach));
        if (Move == HoldMove.Ram) { Ramming(ahead, hit); return; }
        if (Move == HoldMove.ArmDrag) { Dragged(ahead); return; }
        // Across the shoulders' line, face up, as high as the arms go
        float up = Mathf.SmoothStep(0f, 1f, MoveProgress);
        Vector3 right = ahead.Cross(Vector3.Up);
        Victim.HeldPose = Standing(ahead, 0.5f, 0f).InterpolateWith(Lying(Fighter.Body.GlobalPosition + Vector3.Up * 2.02f, -right), up);
        Victim.HeldPoseWeight = Mathf.Min(1f, _moveTime / 0.12f);
    }

    // Where the holder's arms keep each part, past a hug
    private float Reach => Clinching ? 0.12f : Part switch { BodyPart.Head => 0.25f, BodyPart.Wrists => 0.3f, BodyPart.Ankles => 0.65f, _ => 0f };

    // How they look meanwhile. Empty is their own business
    private string ClipHeld => Locked != null ? LockedClip : Ground switch
    {
        GroundPosition.BackControl => "held_front",
        GroundPosition.None when Clinching && !Behind => "tie_up",
        not GroundPosition.None => "held_guard",
        _ => Move switch
        {
            HoldMove.Suplex or HoldMove.BellyToBack or HoldMove.Overhead or HoldMove.Hurricanrana => "",
            HoldMove.Swing or HoldMove.AnklePick => "held_ankles",
            HoldMove.Powerbomb => "held_bomb",
            HoldMove.FaceSmash => _onTop ? "held_smash" : "held_loose",
            HoldMove.Front when Pressed != Against.None => Pressed == Against.Wall ? "held_wall" : "held_dangle",
            HoldMove.Front when Shielding => "held_shield",
            HoldMove.Front or HoldMove.Ram => Part switch { BodyPart.Head => "held_head", BodyPart.Wrists => "held_wrists", BodyPart.Ankles => "held_ankles", _ => _stumbling > 0f ? "held_stumble" : "" },
            _ => "held_loose",
        },
    };

    // How fast they are getting out just now, against EscapeAt. Strength on both sides decides, and the weak-willed barely try
    public float EscapePace
    {
        get
        {
            if (Victim == null || IsBusy || Pressed == Against.Edge) return 0f;      // nobody wants out of that
            float time = EscapeTime switch { EscapeTime.Never => 0f, EscapeTime.Slow => 0.5f, EscapeTime.Fast => 2f, _ => 1f };
            float place = Ground switch
            {
                GroundPosition.HalfGuard => 1.2f, GroundPosition.FullMount => 0.8f, GroundPosition.BackControl => 0.75f, GroundPosition.SideControl => 1f,
                _ => Move == HoldMove.Overhead ? 0.6f : Part switch { BodyPart.Head => 0.9f, BodyPart.Wrists => 1.3f, BodyPart.Ankles => 0.8f, _ => Behind ? 0.7f : 1f },
            };
            return EscapeRate * time * place * (Pinning ? 0.5f : 1f) * (Locked != null ? LockedEscape : 1f) * (0.6f + 0.4f * Victim.Stamina / Victim.MostStamina) * Victim.Stats.Grip / Fighter.Stats.Grip * (Fighter.Cows(Victim) ? 0.35f : 1f);
        }
    }

    public float BreaksIn => EscapePace > 0f ? (EscapeAt - Escape) / EscapePace : float.PositiveInfinity;
    public bool SeesEscape => BreaksIn < Fighter.Stats.Warning;      // the holder is wise enough to feel it coming

    // Takes the fight out of them, or with less than nothing gives it back
    public void Jolt(float amount) => Escape = Mathf.Clamp(Escape - amount, 0f, EscapeAt);

    // True once they are out
    private bool Struggle(float dt)
    {
        Escape += dt * EscapePace;
        if (Escape < EscapeAt) return false;
        if (Bucked()) return false;
        Victim.Invulnerable = Mathf.Max(Victim.Invulnerable, 0.4f);
        Fighter.Stunned = Mathf.Max(Fighter.Stunned, 0.35f);
        if (Lies) Victim.Floored = 0.3f;
        Release();
        Broke?.Invoke();
        return true;
    }

    private bool Lies => Ground != GroundPosition.None || (Part == BodyPart.Ankles && Move == HoldMove.Front);

    private void Stand(Vector3 ahead, bool turned)
    {
        Victim.Body.GlobalPosition = Fighter.Body.GlobalPosition + Vector3.Up * 0.02f;
        Victim.Body.Rotation = new Vector3(0f, Mathf.Atan2(ahead.X, ahead.Z) + (turned ? Mathf.Pi : 0f), 0f);
    }

    // Goes over to a new pose rather than jumping there
    private void Show(Transform3D pose, float dt)
    {
        Victim.HeldPose = Victim.HeldPoseWeight > 0f ? Victim.HeldPose.InterpolateWith(pose, 1f - Mathf.Exp(-18f * dt)) : pose;
        Victim.HeldPoseWeight = Mathf.MoveToward(Victim.HeldPoseWeight, 1f, dt * 8f);
    }

    // The victim's model on its feet this far ahead, facing the holder or away
    private Transform3D Standing(Vector3 ahead, float distance, float lift, bool turned = false)
    {
        Vector3 face = turned ? ahead : -ahead;
        return new(new Basis(Vector3.Up.Cross(face), Vector3.Up, face), Fighter.Body.GlobalPosition + ahead * distance + Vector3.Up * lift);
    }

    private void Fly(float dt)
    {
        if (!IsInstanceValid(_thrown) || _thrown.IsQueuedForDeletion() || !_thrown.IsAlive || (_flown += dt) > 6f) { EndFlight(); return; }
        var body = _thrown.Body;
        if (_flown > _flightTime) _flight = new Vector3(_flight.X * Mathf.Exp(-2f * dt), _flight.Y, _flight.Z * Mathf.Exp(-2f * dt));
        _flight.Y -= _gravity * dt;

        Vector3 along = new Vector3(_flight.X, 0f, _flight.Z) * dt;
        if (body.MoveAndCollide(along) is { } hit)
        {
            if (FighterOf(hit.GetCollider()) is { } other) { Crash(other); return; }
            // Through what breaks, only slower
            if (Prop.Rammed(hit.GetCollider(), 80f, hit.GetPosition(), along.Normalized())) { _flight = _flight with { X = _flight.X * 0.6f, Z = _flight.Z * 0.6f }; Hurt(_thrown, 6f, 0f, -along.Normalized()); return; }
            if (hit.GetNormal().Y < 0.5f) { Land(Landing.Splat, 14f, 0.8f); return; }
            body.MoveAndCollide(hit.GetRemainder().Slide(hit.GetNormal())); // up a slope
        }
        if (body.MoveAndCollide(Vector3.Up * _flight.Y * dt) is not { } ground) return;
        if (FighterOf(ground.GetCollider()) is { } under) { Crash(under); return; }
        if (_flight.Y < -3f && Prop.Rammed(ground.GetCollider(), 80f, ground.GetPosition(), Vector3.Down)) { _flight.Y *= 0.5f; return; }
        _flight.Y = 0f;
        if (_flown >= _flightTime) Land(Landing.Thud, 10f + Mathf.Max(0f, _from - body.GlobalPosition.Y - SafeDrop) * DropDamage / _power, 0.4f);
    }

    private void Crash(Combatant other)
    {
        Vector3 way = (other.Body.GlobalPosition - _thrown.Body.GlobalPosition) with { Y = 0f };
        Land(Landing.Crash, 8f, 0.5f);
        other.Take(new HitInfo { Source = Fighter, Direction = way.Normalized(), Damage = 8f, Stun = 0.5f, Knockback = 6f, Unblockable = true, On = Wounds.All });
    }

    private void Land(Landing how, float damage, float stun)
    {
        var body = _thrown;
        EndFlight();
        body.Take(new HitInfo { Source = Fighter, Damage = Mathf.Round(damage * _power), Stun = stun * _power, Knockback = 0f, Unblockable = true, On = Wounds.All });
        body.Floored = 1.6f;
        if (how == Landing.Splat) Slump(body, _flight);
        Landed?.Invoke(how);
    }

    // Off a wall they go down away from it, not through it
    private static void Slump(Combatant who, Vector3 into) => who.FaceDown = who.Facing.Dot(into) < 0f;

    private void EndFlight()
    {
        if (_thrown == null) return;
        if (IsInstanceValid(_thrown)) { _thrown.Carried = false; Ignore(_thrown, false); }
        _thrown = null;
    }

    private Combatant FighterOf(GodotObject body)
    {
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
            if (node is Combatant c && c.Body == body) return c;
        return null;
    }
}
