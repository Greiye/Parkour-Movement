using System;
using System.Linq;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Hands, feet and timing. Slip or parry a blow and the next X, Y or B becomes an elbow, a knee or a palm. RT in any parkour move is a kick.
// Boxer, Karate and Taekwondo are the same body with other strikes.
public class MonkKit : ClassKit
{
    public override ClassDefinition Definition { get; } = Body("Monk", 13, new(0.95f, 0.42f, 0.03f));
    protected static ClassDefinition Body(string name, int agility, Godot.Color shirt) => new(name, agility, 1f, MoveSet.All, [], 100f) { Shirt = shirt, Learns = new() { [WeaponFamily.Unarmed] = 1.5f } };

    public override KitAction[] Actions { get; } =
    [
        new("monk_left", PadSlot.X), new("monk_right", PadSlot.Y), new("monk_kick", PadSlot.B), new("monk_parry", PadSlot.LT),
        new("monk_power", PadSlot.RT), new("monk_slip", PadSlot.RB), new("monk_stance", PadSlot.LB),
    ];

    protected const string Fists = WeaponFamiliarity.Unarmed;
    protected static readonly Strike
        LeftHand = new(1.3f, 1.4f, 6f, 0.06f, 0.13f) { Poise = 4f, Left = true, Weapon = Fists },
        RightHand = new(1.35f, 1.4f, 9f, 0.09f, 0.2f) { Poise = 7f, Weapon = Fists },
        FrontKick = new(1.8f, 1.2f, 13f, 0.17f, 0.3f) { Poise = 10f, Knockback = 3f, Weapon = Fists, Clip = "front_kick" },
        PushKick = new(1.9f, 1.2f, 11f, 0.16f, 0.3f) { Poise = 10f, Knockback = 8f, Weapon = Fists, Clip = "front_kick" },
        Sweep = new(1.7f, 2.4f, 7f, 0.14f, 0.3f) { Poise = 8f, Stun = 0.5f, Weapon = Fists, Clip = "leg_sweep", On = Wounds.Legs },
        Elbow = new(1.15f, 1.6f, 11f, 0.08f, 0.2f) { Poise = 25f, Weapon = Fists, Clip = "elbow_strike" },
        Knee = new(1.1f, 1.4f, 9f, 0.1f, 0.18f) { Poise = 15f, Stun = 0.35f, Weapon = Fists, Clip = "knee_strike" },
        Palm = new(1.25f, 1.4f, 7f, 0.08f, 0.18f) { Poise = 12f, Knockback = 5f, Both = true, Weapon = Fists },
        Finisher = new(2.25f, 1.6f, 35f, 0.15f, 0.4f) { Floor = 1.6f, NeverKills = true, Knockback = 4f, Weapon = Fists, Clip = "round_kick" };

    private const float OpeningTime = 0.5f, ParryWindow = 0.16f, ParryMiss = 0.25f, StringTime = 0.9f, BounceTime = 0.25f;

    // Flow is quick and light, Iron slow, heavy and hard to interrupt
    public bool Iron { get; private set; }
    public bool Opening => _opening > 0f;
    private float _opening, _slipping, _parry, _stringLeft, _bounce;
    private string _string = "";

    public override bool TriggersInMotion => true;
    public override PadSlot? LeapSlot => PadSlot.B;
    public override string WeaponInHand => Fists;
    public override KitPose Pose => Self.Parrying > 0f || (Held("monk_parry") && Host.KitHasButtons) || (Power && !InMotion) ? new(KitPoseKind.Guard) : default;
    // Power is for its own strikes, so it brings them along to a mix that has none
    internal protected override bool TakesOver(PadSlot slot) => (slot is PadSlot.X or PadSlot.Y or PadSlot.B && HasNone(PadSlot.X, PadSlot.Y, PadSlot.B) && !InMotion && Held("monk_power")) || base.TakesOver(slot);
    public override float MoveScale => Held("monk_power") ? 0.8f : 1f;
    protected bool Power => Host.KitHasButtons && Held("monk_power");
    protected bool InMotion => !Host.Motor.FreeToAct || !Self.Body.IsOnFloor();
    protected virtual string Combo => Iron ? "XYB" : "XXY";

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => Opening ? "Elbow" : "Left hand",
        PadSlot.Y => Opening ? "Knee" : Power && Staggered() != null ? "Finisher" : "Right hand",
        PadSlot.B => Opening ? "Palm" : InMotion ? "Flying kick" : "Front kick",
        PadSlot.RB => "Slip",
        PadSlot.LT => "Parry",
        PadSlot.RT => InMotion ? MotionName : "Power (hold)",
        PadSlot.LB => Iron ? "Flow stance" : "Iron stance",
        _ => "",
    };

    public override Strike FinishingBlow => Finisher;
    // The Monk's own. The classes built on this one have theirs, or none
    public override ContextMove ContextFor(Situation now, Combatant foe) => GetType() != typeof(MonkKit) ? null : now switch
    {
        Situation.Wall => new("Springing kick", () => FlyWith(FlyingStrike with { Damage = 18f, Poise = 28f, Knockback = 7f, Floor = 1.1f }, 14f, 11f, 6f)),
        Situation.Parried => new("Palm", () => Throw(Palm with { Only = foe, Damage = 14f, Poise = 30f, Knockback = 8f }, 8f, false)),
        _ => null,
    };

    private string MotionName => Host.Motor.IsSliding ? "Slide sweep" : Host.Motor.IsVaulting ? "Vault kick" : Host.Motor.IsOnLedge ? "Ankle sweep" : "Flying kick";

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Left hand"), (PadSlot.Y, "Right hand"), (PadSlot.B, "Front kick. Forward: push kick. Back: sweep. Sideways: cartwheel kick"), (PadSlot.RB, "Slip toward the stick"),
            (PadSlot.LT, "Parry"), (PadSlot.RT, "Power (hold). In a parkour move: kick"), (PadSlot.LB, "Iron stance or flow stance")),
        PadLayer.Of("!", "after a slip or a parry", (PadSlot.X, "Elbow"), (PadSlot.Y, "Knee"), (PadSlot.B, "Palm")),
        PadLayer.Of("Now", "when it comes up", (PadSlot.LB, "In a wall run: springing kick. Just parried: palm")),
    ];
    public override string SheetNote => $"Hold RT and press {PadLayout.Name(PadSlot.Y, true)} on someone staggered for the finisher.";

    public override string Status => $"{(Iron ? "Iron" : "Flow")}   String {Combo}: {_string}{(Power && !InMotion ? "   POWER" : "")}{(Opening ? "   OPENING" : "")}{(_bounce > 0f ? "   JUMP to bounce" : "")}";

    public override void Equip() { base.Equip(); Self.Struck += OnStruck; Self.Parried += OnParried; }
    public override void Unequip() { base.Unequip(); Self.Struck -= OnStruck; Self.Parried -= OnParried; Self.Armour = 0f; }
    public override void Exit() { (_opening, _parry, _bounce, _string) = (0f, 0f, 0f, ""); Self.Armour = 0f; Self.Guarding = false; }

    // Only a blow that would have landed opens them up
    private void OnStruck(HitInfo hit, HitResult result, float damage)
    {
        if (result == HitResult.Evaded && (_slipping > 0f || Self.HeadOffLine)) Open();
        if (damage > 0f) WasHurt();
    }

    private void OnParried(HitInfo hit)
    {
        _parry = 0f;
        CombatFx.Burst(Self.Body.GetParent(), Host.Chest + Self.Facing * 0.5f, CombatFx.Gold, 14, 3f, 0.07f);
        Open();
    }

    protected virtual void Open() => _opening = OpeningTime;
    protected virtual void WasHurt() { }
    protected virtual bool CanDefend => true;

    protected override string WhyNot(string action) => action switch
    {
        "monk_slip" when Iron => "No slipping in iron stance",
        "monk_slip" or "monk_parry" when !CanDefend => "Not while the kick is held ready",
        "monk_slip" => Wait("Slip", "slip"),
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        _opening = Mathf.Max(0f, _opening - dt);
        _slipping = Mathf.Max(0f, _slipping - dt);
        if (_stringLeft > 0f && (_stringLeft -= InTempo(dt)) <= 0f) _string = "";
        if (_parry > 0f && (_parry -= dt) <= 0f) { Self.Spend(8f); Host.Recover(ParryMiss); }
        Self.Armour = Armoured ? 15f : 0f;
        Bounce(dt);
        Toward = Host.KitHasButtons ? wishDir.Dot(Host.LookFlat) : 0f;
        Always(dt);

        if (Slip(wishDir)) return;
        if (Defend()) return;
        if (HasStances && Host.KitHasButtons && Pressed("monk_stance")) Stance();
        if (Striker.IsBusy && Striker.HasLanded && !Iron && !Host.BlocksJump && Host.IsJumpJustPressed) Striker.Cancel();
        if (!CanActAnywhere) return;
        if (InMotion && Pressed("monk_power")) { MotionStrike(); return; }
        if (!Host.CanAct) return;
        if (InMotion && Pressed("monk_kick")) { Fly(5f); return; }
        Fight(wishDir);
    }

    protected virtual bool Armoured => Iron && Striker.IsBusy;
    protected virtual void Always(float dt) { }
    protected float Toward { get; private set; }    // how far the stick is pushed the way they look. Under 0 is back
    protected virtual void Stance() { Swap(); _string = ""; }
    protected virtual void Swap() => Iron = !Iron;
    protected virtual bool HasStances => true;      // otherwise LB is free for something else

    protected virtual float ParryTime => ParryWindow;

    protected virtual bool Defend()
    {
        if (!CanDefend || !(Host.CanAct || Host.CanActMoving) || !Pressed("monk_parry")) return false;
        (Self.Parrying, _parry) = (ParryTime, ParryTime);
        Host.Sound("swing", Host.Chest, -14f, 1.8f);
        Host.StayInCombat();
        return true;
    }

    protected virtual (float Distance, float Time, float Untouchable, float Wait) SlipStep(Vector3 wishDir) => (DodgeRules.Slip.Distance, DodgeRules.Slip.Time, 0.2f, DodgeRules.Cooldown);

    private bool Slip(Vector3 wishDir)
    {
        if (!CanDefend || Iron || !Host.CanDodge || !Ready("slip") || !Pressed("monk_slip")) return false;
        if (AvoidOnTheSpot(wishDir)) { Cool("slip", DodgeRules.AvoidWait); return true; }
        Host.Strain();
        var (distance, time, untouchable, wait) = SlipStep(wishDir);
        bool step = wishDir.LengthSquared() > 0.01f;
        if (step && !Go(new(distance, time), wishDir)) return false;
        if (!Self.Spend(SlipCost)) return false;
        Striker.Cancel();
        Self.Guarding = false;
        Host.JustDodged();
        Self.Invulnerable = Mathf.Max(Self.Invulnerable, untouchable);
        _slipping = untouchable + 0.02f;
        Cool("slip", wait);
        Slipping(wishDir);
        Host.Sound("swing", Host.Chest, -14f, 1.5f);
        return true;
    }
    protected virtual void Slipping(Vector3 wishDir) { }
    protected virtual float SlipCost => 5f;
    protected void Untouchable(float seconds) => (Self.Invulnerable, _slipping) = (Mathf.Max(Self.Invulnerable, seconds), seconds + 0.02f);
    protected void DropParry() => Self.Parrying = _parry = 0f;
    protected bool Slipped => _slipping > 0f;

    protected virtual void Fight(Vector3 wishDir)
    {
        bool x = Pressed("monk_left"), y = !x && Pressed("monk_right"), b = !x && !y && Pressed("monk_kick");
        if (!x && !y && !b) return;
        if (Opening)
        {
            _opening = 0f;
            Throw(x ? Elbow : y ? Knee : Palm, 8f, false);
            return;
        }
        if (y && Power && Staggered() is { } victim) { Finish(victim); return; }
        float lean = wishDir.Dot(Self.Facing);
        if (b && Mathf.Abs(wishDir.Dot(Self.Body.GlobalBasis.X)) > 0.8f && CartwheelKick(wishDir)) { Self.Spend(10f); _string = ""; return; }
        var strike = x ? LeftHand : y ? RightHand : lean > 0.5f ? PushKick : lean < -0.5f ? Sweep with { OnHit = Trip } : FrontKick;
        Throw(Stringed(strike, x ? 'X' : y ? 'Y' : 'B'), x ? 4f : y ? 6f : 10f, Power);
    }

    protected static void Trip(Combatant foe) { if (foe.Poise < foe.MostPoise * 0.5f) Knock(foe, 1.3f); }
    protected static void Knock(Combatant foe, float seconds) => (foe.Floored, foe.Stunned) = (Mathf.Max(foe.Floored, seconds), Mathf.Max(foe.Stunned, seconds));

    protected Combatant Staggered() => Host.Foes(Finisher.Range).FirstOrDefault(f => f.Staggered > 0f);
    protected void Finish(Combatant victim)
    {
        Striker.Begin(Finisher with { Only = victim, Arc = 7f });
        CombatFx.Burst(Self.Body.GetParent(), Area.Middle(victim), CombatFx.Gold, 30, 5f);
    }

    // The last of the string hits harder
    protected Strike Stringed(Strike strike, char button)
    {
        _string += button;
        _stringLeft = StringTime;
        while (_string.Length > 0 && !Combo.StartsWith(_string)) _string = _string[1..];
        if (_string != Combo) return strike;
        _string = "";
        return strike with { Damage = strike.Damage * 1.4f, Poise = strike.Poise * 1.3f, OnHit = foe => { strike.OnHit?.Invoke(foe); CombatFx.Burst(Self.Body.GetParent(), Area.Middle(foe), CombatFx.Gold, 16); } };
    }

    // Stance and power on top of the strike as written
    protected virtual bool Throw(Strike strike, float stamina, bool power)
    {
        if (!Self.Spend(stamina * (power ? 2.5f : 1f) * (Iron ? 1.25f : 1f))) return false;
        strike = Iron ? strike with { Damage = strike.Damage * 1.1f, WindUp = strike.WindUp * 1.15f, Poise = strike.Poise * 1.4f }
            : strike with { Damage = strike.Damage * 0.85f, WindUp = strike.WindUp * 0.8f };
        if (power) strike = strike with { Damage = strike.Damage * 1.7f, Poise = strike.Poise * 1.8f, WindUp = Mathf.Max(0.25f, strike.WindUp * 1.6f) };
        Striker.Begin(strike);
        return true;
    }

    // Out of a parkour move. The faster it was going, the harder.
    private void MotionStrike()
    {
        var motor = Host.Motor;
        float force = Mathf.Clamp(Speed / 8f, 0.75f, 1.5f);
        if (motor.IsSliding)
        {
            if (!Self.Spend(8f)) return;
            bool floors = Speed >= 6.5f * Self.Weight;
            Striker.Begin(new Strike(1.8f, 3.4f, 7f * force, 0.1f, 0.3f)
            {
                Poise = 10f * force, Knockback = 1f, Floor = floors ? 1.3f : 0f, Clip = "leg_sweep", Moving = true, Weapon = Fists,
                OnHit = _ => { motor.Launch(Self.Facing * 3f + Vector3.Up * 1.5f); motor.TryStand(); },
            });
        }
        else if (motor.IsVaulting)
        {
            if (Self.Spend(8f)) Striker.Begin(new Strike(1.9f, 2f, 12f, 0.06f, 0.2f) { Poise = 12f, Knockback = 5f, Clip = "front_kick", Moving = true, Weapon = Fists });
        }
        else if (motor.IsOnLedge)
        {
            if (!Self.Spend(8f)) return;
            // Whoever stands at the edge above
            Host.Recover(0.45f);
            Vector3 at = motor.LedgePoint - motor.LedgeNormal * 0.6f + Vector3.Up * 0.7f;
            CombatFx.Ring(Self.Body.GetParent(), motor.LedgePoint + Vector3.Up * 0.1f, 1.2f, CombatFx.Gold, 0.25f);
            Area.Hit(Self, at, 1.5f, new HitInfo { Damage = 7f, Poise = 8f, Stun = 0.5f, Knockback = 2f, Direction = motor.LedgeNormal }, each: foe => { Trip(foe); Host.Sound("punch", Area.Middle(foe)); });
        }
        else Fly(motor.IsWallRunning ? 6f : 4.5f);
    }

    protected virtual void Fly(float range)
    {
        if (!Self.Spend(15f)) return;
        var foe = Ahead(range, 60f);
        float speed = Mathf.Max(Self.Body.Velocity.Length(), 12f), force = Mathf.Clamp(speed / 8f, 0.75f, 1.5f), time = FlyAt(foe, speed, range);
        bool hit = false;
        Striker.Begin(FlyingStrike with
        {
            Damage = FlyingStrike.Damage * force, Poise = FlyingStrike.Poise * force, Knockback = speed * 0.6f, WindUp = time, Only = foe, Arc = foe != null ? 7f : 1.6f,
            OnHit = _ => { hit = true; _bounce = BounceTime; Host.Motor.Launch(-Self.Facing * 2f + Vector3.Up * 2.5f, 0.15f); },
        });
        _missed = () => { if (!hit) Host.Recover(0.45f); };
        _flight = time + 0.05f;
    }
    protected virtual Strike FlyingStrike => new(1.9f, 1.6f, 14f, 0.2f, 0.25f) { Poise = 20f, Clip = "flying_kick", Moving = true, Weapon = Fists };
    private Action _missed;
    private float _flight;

    // Jump in the moment after a flying kick lands springs off whoever it hit, with a fresh wall run and air dash
    private void Bounce(float dt)
    {
        if (_flight > 0f && (_flight -= dt) <= 0f) _missed?.Invoke();
        if (_bounce <= 0f) return;
        _bounce -= dt;
        if (!Host.IsJumpJustPressed) return;
        _bounce = 0f;
        Forget(PadSlot.Y);        // the same button
        Striker.Cancel();
        Host.Motor.ResetAirCounters();
        Host.Motor.Launch(Host.LookFlat * 4.5f + Vector3.Up * 6.5f, 0.1f);
    }
}
