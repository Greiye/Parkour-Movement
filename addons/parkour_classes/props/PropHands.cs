using System;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Lets a fighter use what stands about, with empty hands and out of the class's stance: the interact button picks up the prop in front (for whoever has a Pad, attack does).
// A light one is swung with attack, thrown with aim held and attack (the longer attack is held, the further), put down with a tap of aim. A heavy one is only thrown, on letting attack go.
// Whoever else wants it done, such as a class of its own or an enemy, calls Take, Swing, Throw and PutDown.
// Add it after StrikeArms: both write to the same HandIK.
public partial class PropHands : Node
{
    public ClassController Classes { get; set; }
    public HandIK Ik { get; set; }
    public Skeleton3D Skeleton { get; set; }
    public ShaderMaterial Glow { get; set; }                // put over the one in reach

    [Export] public float Reach { get; set; } = 1.3f;       // metres from the middle of the body to the prop's edge
    [Export] public float CatchReach { get; set; } = 1.1f;  // metres from the chest, and seconds ahead of it, at which something thrown can be caught
    [Export] public float CatchTime { get; set; } = 0.14f;
    [Export] public float HeavyPace { get; set; } = 0.6f;
    [Export] public float ChargeTime { get; set; } = 0.8f;      // seconds of attack held, past a tap, to a full charge
    [Export] public float ChargeSpeed { get; set; } = 1.35f;    // and how much faster it then leaves the hand
    public StringName AttackAction { get; set; } = "attack";
    public StringName AimAction { get; set; } = "aim";

    public Prop Held { get; private set; }
    public Prop Near { get; private set; }                  // what attack would pick up
    public bool IsAiming { get; private set; }
    public bool IsThrowing => _throw > 0f;
    public bool IsCharging => _held >= 0f;
    public float Charge => Mathf.Clamp((_held - Tap) / ChargeTime, 0f, 1f);     // 0 to 1, a tap is 0
    public bool ChargeShown => _meter is { Visible: true };
    public float ChargeFill => _meter?.Fill ?? 0f;
    public bool Listens { get; set; } = true;               // to the buttons. Off when something else decides
    public bool Listening => Listens && !Ordered;
    private bool Ordered => Classes is { InCombat: true, Kit.UsesProps: true };     // by a class that fights with props
    public bool Raised { get; set; }                        // held up in front as a shield
    public float MoveScale => Held is { Kind.Heavy: true } ? HeavyPace : 1f;

    public event Action<Prop> Taken, Thrown, Dropped;

    private const float WindUp = 0.26f, Tap = 0.22f;
    private readonly int[] _shoulder = new int[2];
    private Node3D _anchor;
    private Transform3D _from;          // where the skin was when it was picked up, to its place in the hand
    private float _arm, _taking, _weight, _aimFor, _throw, _raise, _follow, _screen;
    private Prop _lit;
    private AimCircle _meter;           // how far the throw is charged, round what is aimed at
    private Strike _swing;

    private Combatant Self => Classes.Self;
    private ParkourMotor Motor => Classes.Motor;

    public override void _Ready()
    {
        ProcessPriority = 1;
        Classes.Props = this;
        // Ahead of the class, which would draw its weapons at the same press
        Classes.Taken = slot => Listens && slot switch { PadSlot.RT => Held != null || Incoming() != null || IncomingKnife() != null, PadSlot.LT => Held != null, _ => false };
    }

    // Nothing else in them
    public bool HandsFree => Self.IsAlive && Self.LimpArms == 0 && !Self.Crawling && Self.HeldBy == null && Self.Stunned <= 0f && Self.Floored <= 0f && (!Classes.InCombat || Ordered) && Classes.Weapons is not { Current: not Weapon.None }
        && !(Motor.IsRagdolling || Motor.IsOnLedge || Motor.IsHolding || Motor.IsLimbClimbing || Motor.IsFallen || Motor.IsCrawling);

    public Prop Find()
    {
        Prop best = null;
        float least = float.MaxValue;
        Vector3 from = Self.Body.GlobalPosition;
        foreach (var prop in Prop.All)
        {
            if (prop is not { CanLift: true } || (prop.Kind.Heavy && !Motor.FreeToAct) || prop.LinearVelocity.LengthSquared() > 9f) continue;       // not out of the air
            Vector3 to = prop.GlobalPosition - from, flat = to with { Y = 0f };
            float gap = flat.Length() - prop.Radius, side = flat.LengthSquared() > 0.01f ? Self.Facing.AngleTo(flat) : 0f;
            if (gap > Reach || to.Y - prop.Extent.Y > 1.9f || to.Y + prop.Extent.Y < -0.3f || (side > 1f && gap > 0.1f)) continue;
            if (gap + side * 0.8f >= least) continue;
            (best, least) = (prop, gap + side * 0.8f);
        }
        return best;
    }

    // A light one on its way through the air to here, a moment off: attack catches it
    public Prop Incoming()
    {
        if (Held != null || !HandsFree) return null;
        foreach (var prop in Prop.All)
        {
            if (prop is not { CanLift: true, Kind.Heavy: false } || prop.Thrower == Self || prop.LinearVelocity.LengthSquared() <= 9f) continue;
            if (Catchable(prop.GlobalPosition, prop.LinearVelocity)) return prop;
        }
        return null;
    }

    // Someone else's knife, the same way. It goes to the hand that carries knives, so there has to be one
    public ThrownKnife IncomingKnife()
    {
        if (Held != null || !HandsFree || Classes.Weapons is not { } weapons) return null;
        foreach (var node in GetTree().GetNodesInGroup(ThrownKnife.Group))
        {
            if (node is not ThrownKnife { IsStuck: false, IsLying: false } knife || knife.IsQueuedForDeletion() || knife.Owner_ == weapons || knife.Velocity.LengthSquared() <= 36f) continue;
            if (Catchable(knife.GlobalPosition, knife.Velocity)) return knife;
        }
        return null;
    }

    private bool Catchable(Vector3 at, Vector3 velocity)
    {
        Vector3 to = Self.Body.GlobalPosition + Vector3.Up * 1.1f - at;
        return to.Length() < CatchReach + velocity.Length() * CatchTime && to.AngleTo(velocity) < 0.7f && Self.Facing.Dot(-to) > 0f;
    }

    // Somewhere to go and get one. Null when there is none this near
    public Prop Nearest(float within)
    {
        Prop best = null;
        if (Self.LimpArms > 0 || Self.Crawling) return null;       // couldn't pick it up
        foreach (var prop in Prop.All)
            if (prop is { CanLift: true } && prop.GlobalPosition.DistanceTo(Self.Body.GlobalPosition) is var far && far < within) (best, within) = (prop, far);
        return best;
    }

    // Context-button pickup (X/E): every class, even mid-fight. A drawn
    // weapon goes away first; ragdoll/ledge/limp still can't.
    public bool TakeContext(Prop prop)
    {
        if (prop is not { CanLift: true } || Held != null || !Self.IsAlive || Self.LimpArms > 0 || Self.Crawling
            || Self.HeldBy != null || Self.Stunned > 0f || Self.Floored > 0f
            || Motor.IsRagdolling || Motor.IsOnLedge || Motor.IsHolding || Motor.IsLimbClimbing) return false;
        if (prop is LooseWeapon weapon && weapon.ArmWith(Self)) return true;
        if (Classes.Weapons is { Current: not ParkourWeapons.Weapon.None } weapons) weapons.Draw(ParkourWeapons.Weapon.None);
        if (Classes.Sword.Drawn) Classes.Sword.Drawn = false;
        return TakeNow(prop);
    }

    public bool Take(Prop prop)
    {
        if (prop is not { CanLift: true } || Held != null || !HandsFree || (prop.Kind.Heavy && !Motor.FreeToAct)) return false;
        if (prop is LooseWeapon weapon && weapon.ArmWith(Self)) return true;
        return TakeNow(prop);
    }

    private bool TakeNow(Prop prop)
    {
        Held = prop;
        prop.PickUp(Self);
        prop.Broke += Gone;
        Light(null);
        _anchor = prop.Kind.Heavy ? new Node3D { TopLevel = true } : WeaponModels.InHand(Skeleton, new Node3D());
        if (prop.Kind.Heavy) { AddChild(_anchor); _anchor.GlobalTransform = InFront(0f); }
        prop.Skin.Reparent(_anchor);
        (_from, _taking, _throw, _raise, _aimFor) = (prop.Skin.Transform, 0f, 0f, 0f, 0f);
        Taken?.Invoke(prop);
        return true;
    }

    public void PutDown() => Let(Self.Body is CharacterBody3D body ? body.Velocity * 0.5f : Vector3.Zero, null);

    // Lands on their head, or on whatever else is there. Over: from above in both the arm and the prop, which seldom survives it
    public bool Swing(bool over = false)
    {
        if (Held is not { Kind.Heavy: false } || IsThrowing || Classes.Striker.IsBusy || _taking < 0.6f) return false;
        var kind = Held.Kind;
        float slow = (0.85f + kind.Heft * 0.05f) * (over ? 1.5f : 1f), hard = over ? 1.7f : 1f;
        _swing = new Strike(1.45f + kind.Length, over ? 1.2f : 1.9f, kind.Blow * hard * Self.Stats.ThrowPower * Prop.Rules.Hurt, 0.2f * slow, 0.34f * slow)
            { Whole = true, Knockback = 2f + kind.Heft * 0.5f, Poise = (18f + kind.Heft * 4f) * hard, Stun = 0.35f * hard, Floor = over && !(kind.Heft < 2f) ? 0.9f : 0f, OnHit = _ => _wear = over ? 5f : 0.9f };
        Classes.Striker.Begin(_swing);
        (_swing, _over) = (Classes.Striker.Current, over);
        return true;
    }

    private float _wear;        // of its own blow, that it takes itself
    private bool _over;

    // At this point, or at what is being looked at. Charge, 0 to 1, is how long the arm was held back
    public bool Throw(Vector3? at = null, float charge = 0f)
    {
        if (Held == null || IsThrowing || Classes.Striker.IsBusy || _taking < 0.6f) return false;
        (_throw, _target, _charged) = (0.001f, at, Mathf.Clamp(charge, 0f, 1f));
        return true;
    }

    private Vector3? _target;
    private float _charged, _held = -1f;        // of the throw under way; seconds attack has been held for one, or below 0

    private void Let(Vector3 velocity, Combatant thrower)
    {
        if (Held is not { } prop) return;
        Held = null;
        prop.Broke -= Gone;
        Transform3D at = prop.Skin.GlobalTransform.Orthonormalized();
        // Not into a wall, or the floor
        Vector3 chest = Self.Body.GlobalPosition + Vector3.Up * 1.1f, out_ = at.Origin - chest;
        if (Area.Ray(Self, chest, at.Origin + out_.Normalized() * prop.Extent.Z, out Vector3 wall, out _, out _)) at.Origin = wall - out_.Normalized() * (prop.Extent.Z + 0.05f);
        at.Origin.Y = Mathf.Max(at.Origin.Y, Self.Body.GlobalPosition.Y + Mathf.Min(prop.Extent.Y, 0.5f) + 0.05f);
        prop.GlobalTransform = at;
        prop.Skin.Reparent(prop, false);
        prop.Skin.Transform = Transform3D.Identity;
        prop.ForceUpdateTransform();
        prop.Release(velocity, thrower);
        Unhand();
        (thrower == null ? Dropped : Thrown)?.Invoke(prop);
    }

    private void Gone(Prop prop) { Held = null; Unhand(); }

    private void Unhand()
    {
        // The bone attachment it hangs from goes with it
        if (IsInstanceValid(_anchor)) (_anchor.GetParent() as BoneAttachment3D ?? _anchor).QueueFree();
        _anchor = null;
        (IsAiming, Raised, _swing, _throw, _held) = (false, false, null, 0f, -1f);      // knocked out of them in the middle of a throw too
    }

    private void Light(Prop prop)
    {
        if (_lit == prop && (prop == null || prop.Skin.MaterialOverlay != null)) return;
        if (IsInstanceValid(_lit) && IsInstanceValid(_lit.Skin)) _lit.Skin.MaterialOverlay = null;
        _lit = prop;
        if (prop != null) prop.Skin.MaterialOverlay = Glow;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Classes.Kit == null) Classes.Striker.Tick(dt);      // otherwise the controller does
        bool free = HandsFree;
        if (Held != null)
        {
            if (!free || (Held.Kind.Heavy && !Motor.FreeToAct)) { PutDown(); return; }
            Held.GlobalPosition = Held.Skin.GlobalPosition;
            float worn = Held.Kind.Blow * _wear;
            _wear = 0f;
            if (Held.Wear(worn, Self.Facing * 3f)) return;
        }
        Near = Held == null && free && (Motor.FreeToAct || Ordered) && !Classes.Striker.IsBusy ? Find() : null;
        Light(Prop.Rules.Glow && (Listens || Ordered) && Classes.Pad == null ? Near : null);
        if (_throw > 0f && (_throw += dt) >= WindUp) { _throw = 0f; _follow = 1f; Fling(); }
        if (Listening) Buttons(dt); else (IsAiming, _held) = (false, -1f);
    }

    private void Buttons(float dt)
    {
        bool attack = Input.IsActionJustPressed(AttackAction), aim = Input.IsActionPressed(AimAction);
        if (Held == null)
        {
            IsAiming = false;
            _aimFor = 0f;
            if (!attack) return;
            if (Incoming() is { } flying) Take(flying);
            else if (IncomingKnife() is { } knife) Classes.Weapons.Catch(knife);
            else if (Near != null && Classes.Pad != null) Take(Near);     // the player picks up with the interact button
            return;
        }
        // A throw is let go with the button: the longer it is held, the further it goes
        if (attack && !IsThrowing) { if (aim || Held.Kind.Heavy) _held = 0f; else Swing(); }
        if (IsCharging)
        {
            _aimFor = Tap;      // aim let go of first is not a tap that puts it down
            if (Input.IsActionPressed(AttackAction)) _held += dt;
            else { Throw(charge: Charge); _held = -1f; }
        }
        if (aim) _aimFor += dt;
        else
        {
            if (_aimFor > 0f && _aimFor < Tap && !IsThrowing) { _aimFor = 0f; PutDown(); return; }
            _aimFor = 0f;
        }
        IsAiming = aim && _aimFor >= Tap * 0.5f && Held != null;
    }

    // As fast as its weight allows, on the low arc that comes down on the target
    private void Fling()
    {
        Vector3 from = Held.Skin.GlobalPosition, to = _target ?? Aimed(from, Mathf.Lerp(1f, ChargeSpeed * ChargeSpeed, _charged));
        float speed = ThrowSpeed(Held.Kind.Heft, Self.Stats.ThrowPower, _charged, ChargeSpeed) * Prop.Rules.Throw;
        Let(Lob(from, to, speed, Held.GravityScale * ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle()), Self);
    }

    // The chest of whoever is nearest the middle of the view, or what is looked at, no further off than it could fly fairly flat
    private Vector3 Aimed(Vector3 from, float further)
    {
        var (eye, look) = Classes.View;
        Vector3? best = null;
        float least = 0.16f;
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
        {
            if (node is not Combatant { IsAlive: true } c || c == Self || c.Team == Self.Team) continue;
            Vector3 chest = c.Body.GlobalPosition + Vector3.Up * Mathf.Min(1.1f, c.Height * 0.65f);
            float off = look.AngleTo(chest - eye);
            if (off >= least || chest.DistanceTo(from) > 16f || Area.Ray(Self, eye, chest, out _, out _, out var what) && what is not Prop && what != c.Body) continue;
            (best, least) = (chest, off);
        }
        return best ?? from + (Classes.AimPoint(from) - from).LimitLength(10f * further);      // range goes with speed squared
    }

    public static float ThrowSpeed(float heft, float power, float charge = 0f, float full = 1.35f) =>
        Mathf.Clamp(18f - heft * 0.36f, 7.5f, 16f) * Mathf.Sqrt(power) * Mathf.Lerp(1f, full, Mathf.Clamp(charge, 0f, 1f));

    // Out of reach it goes as far as it can
    public static Vector3 Lob(Vector3 from, Vector3 to, float speed, float gravity)
    {
        Vector3 flat = (to - from) with { Y = 0f };
        float x = flat.Length(), y = to.Y - from.Y, s = speed * speed, root = s * s - gravity * (gravity * x * x + 2f * y * s);
        if (x < 0.1f) return (to - from).Normalized() * speed;
        float angle = root < 0f ? Mathf.Pi * 0.17f : Mathf.Atan((s - Mathf.Sqrt(root)) / (gravity * x));
        return flat / x * Mathf.Cos(angle) * speed + Vector3.Up * Mathf.Sin(angle) * speed;
    }

    // --- how it looks

    private void Attach()
    {
        int Bone(string ending) { for (int i = 0; i < Skeleton.GetBoneCount(); i++) if (Skeleton.GetBoneName(i).EndsWith(ending)) return i; return 0; }
        (_shoulder[0], _shoulder[1]) = (Bone("LeftArm"), Bone("RightArm"));
        Vector3 At(string bone) => Skeleton.GetBoneGlobalRest(Bone(bone)).Origin;
        void Measure() => _arm = (At("RightArm").DistanceTo(At("RightForeArm")) + At("RightForeArm").DistanceTo(At("RightHand"))) * Skeleton.GlobalBasis.Scale.X;
        Measure();
        Skeleton.RestUpdated += Measure;        // another body has arms of its own length
    }

    private Vector3 Shoulder(int side) => Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_shoulder[side]).Origin;

    // A heavy one: against the chest, or over the head
    private Transform3D InFront(float raise)
    {
        Vector3 ahead = Self.Facing, e = Held.Extent;
        float down = Self.Height < 1.5f ? 0.35f : 0f;
        Vector3 chest = ahead * (0.24f + e.Z) + Vector3.Up * (0.82f + e.Y * 0.55f - down), over = ahead * 0.1f + Vector3.Up * (1.85f + e.Y - down);
        return new Transform3D(new Basis(ahead.Cross(Vector3.Up), Vector3.Up, -ahead), Skeleton.GlobalPosition + chest.Lerp(over, raise) + ahead * Mathf.Sin(raise * Mathf.Pi) * 0.15f);
    }

    // To the hand: the grip at the palm, and the far end along the fingers
    private Transform3D InGrip()
    {
        var kind = Held.Kind;
        var turn = new Basis(Vector3.Right, Mathf.Pi * 0.5f * kind.Up);
        return new Transform3D(turn, -(turn * (kind.Grip * Held.Extent)));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (_arm == 0f) Attach();
        ShowCharge();
        _follow = Mathf.MoveToward(_follow, 0f, dt * 4f);
        _weight = Mathf.MoveToward(_weight, Held != null ? 1f : 0f, dt * 7f);
        Vector3 ahead = Self.Facing, right = ahead.Cross(Vector3.Up);
        if (Held == null)
        {
            if (_follow > 0f && _follow > 0.2f) Ik.Right = new HandIK.Hand { Target = Shoulder(1) + (ahead * 0.9f - Vector3.Up * 0.2f) * _arm, Weight = _follow };
            return;
        }
        _taking = Mathf.MoveToward(_taking, 1f, dt * 4.5f);
        float took = Mathf.SmoothStep(0f, 1f, _taking);
        if (Held.Kind.Heavy) { Carry(dt, ahead, right, took); return; }

        Held.Skin.Transform = _from.InterpolateWith(InGrip(), took);
        // Up by the shoulder like a bat, across the body as it lands, and home again
        Vector3 at = ahead * 0.42f - Vector3.Up * 0.42f + right * 0.2f, way = (Vector3.Up * 0.75f + ahead * 0.5f + right * 0.15f).Normalized();
        Vector3 backAt = Vector3.Up * 0.35f + right * 0.55f - ahead * 0.1f, backWay = (Vector3.Up * 0.8f - ahead * 0.55f + right * 0.3f).Normalized();
        Vector3 outAt = ahead * 0.9f - Vector3.Up * 0.05f - right * 0.05f, outWay = (ahead - right * 0.15f).Normalized();
        Vector3 pastAt = ahead * 0.5f - Vector3.Up * 0.35f - right * 0.6f, pastWay = (ahead * 0.35f - right - Vector3.Up * 0.3f).Normalized();
        _raise = Mathf.MoveToward(_raise, IsAiming || IsCharging || IsThrowing ? 1f : 0f, dt * 7f);
        _screen = Mathf.MoveToward(_screen, Raised && !Classes.Striker.IsBusy ? 1f : 0f, dt * 8f);
        if (_over)
        {
            (backAt, backWay) = (Vector3.Up * 0.8f + right * 0.1f - ahead * 0.1f, (Vector3.Up * 0.5f - ahead).Normalized());
            (outAt, outWay) = (ahead * 0.85f + Vector3.Up * 0.05f, (ahead - Vector3.Up * 0.1f).Normalized());
            (pastAt, pastWay) = (ahead * 0.6f - Vector3.Up * 0.55f, (ahead * 0.6f - Vector3.Up).Normalized());
        }
        if (_swing != null && Classes.Striker.Current == _swing)
        {
            float time = Classes.Striker.Progress * (_swing.WindUp + _swing.Recover), t = time / _swing.WindUp, past = Mathf.Clamp((time - _swing.WindUp) / _swing.Recover, 0f, 1f);
            if (t < 0.55f) (at, way) = Between((at, way), (backAt, backWay), Mathf.SmoothStep(0f, 0.55f, t));
            else if (t < 1f) (at, way) = Between((backAt, backWay), (outAt, outWay), (t - 0.55f) / 0.45f);
            else if (past < 0.4f) (at, way) = Between((outAt, outWay), (pastAt, pastWay), Mathf.SmoothStep(0f, 0.4f, past));
            else (at, way) = Between((pastAt, pastWay), (at, way), Mathf.SmoothStep(0.4f, 1f, past));
        }
        else if (_raise > 0f)
        {
            (at, way) = Between((at, way), (backAt + Vector3.Up * 0.25f, backWay), Mathf.SmoothStep(0f, 1f, _raise));
            if (IsThrowing) (at, way) = Between((at, way), (outAt + Vector3.Up * 0.25f, outWay), Mathf.SmoothStep(WindUp * 0.55f, WindUp, _throw));
        }
        if (_screen > 0f) (at, way) = Between((at, way), (ahead * 0.62f - right * 0.1f - Vector3.Up * 0.1f, (Vector3.Up * 0.8f - right * 0.6f + ahead * 0.25f).Normalized()), Mathf.SmoothStep(0f, 1f, _screen));
        Ik.Right = new HandIK.Hand { Target = Shoulder(1) + at.LimitLength(0.96f) * _arm, Weight = _weight, Aim = way, Up = (Vector3.Up * 0.3f - ahead).Normalized(), AimWeight = _weight };
    }

    // Only once it is more than a tap, so a quick throw doesn't flash it
    private void ShowCharge()
    {
        bool show = Listening && Classes.Pad == null && Held != null && Charge > 0f;
        if (_meter == null)
        {
            if (!show) return;
            var layer = new CanvasLayer();
            AddChild(layer);
            layer.AddChild(_meter = new AimCircle());
        }
        _meter.Visible = show;
        Vector2 screen = _meter.GetViewportRect().Size;
        if (show) _meter.Set(screen * 0.5f, screen.Y * 0.03f, Charge);
    }

    private static (Vector3, Vector3) Between((Vector3 At, Vector3 Way) a, (Vector3 At, Vector3 Way) b, float t) => (a.At.Lerp(b.At, t), a.Way.Slerp(b.Way, t).Normalized());

    private void Carry(float dt, Vector3 ahead, Vector3 right, float took)
    {
        _raise = Mathf.MoveToward(_raise, IsThrowing || IsCharging || IsAiming ? 1f : 0f, dt / (WindUp * 0.75f));
        float lift = Mathf.SmoothStep(0f, 1f, _raise);
        _anchor.GlobalTransform = InFront(lift);
        Held.Skin.Transform = _from.InterpolateWith(Transform3D.Identity, took);
        Vector3 middle = _anchor.GlobalPosition, e = Held.Extent;
        for (int side = 0; side < 2; side++)
        {
            Vector3 out_ = right * (side == 0 ? -1f : 1f);
            // Under the near edge, further round the sides the narrower it is
            Vector3 low = middle + out_ * (Mathf.Min(e.X, 0.3f) + 0.03f) - ahead * (e.Z * 0.55f) - Vector3.Up * (e.Y * 0.55f), under = middle + out_ * Mathf.Min(e.X * 0.8f, 0.3f) - Vector3.Up * (e.Y + 0.03f);
            var palm = HandIK.Palm(low.Lerp(under, lift), _weight, (ahead + Vector3.Up * Mathf.Lerp(0.3f, 0f, lift)).Normalized(), (-out_).Lerp(Vector3.Up, lift).Normalized(), side == 1);
            palm.Joint = Vector3.Down + out_ * 0.7f;
            palm.Reach = 0.12f;
            if (side == 0) Ik.Left = palm; else Ik.Right = palm;
        }
    }

    // What the two buttons would do, for a panel. Empty when it is nothing
    public string AttackText => !Listening ? "" : Held != null ? Held.Kind.Heavy || IsAiming ? "Throw" : "Swing" : "";
    public string AimText => !Listening || Held == null ? "" : IsAiming ? "" : "Aim, tap: put down";
}
