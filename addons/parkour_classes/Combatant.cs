using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Someone who can fight and be hit. A child of the body, at its feet. The host calls Tick every physics frame.
[GlobalClass]
public partial class Combatant : Node3D
{
    public const string Group = "combatants";

    // Everyone in the tree, kept by hand so hot paths need no GetNodesInGroup scan or array.
    // Same membership as the group: in on _EnterTree, out on _ExitTree.
    private static readonly List<Combatant> _all = new();
    public static IReadOnlyList<Combatant> All => _all;
    public const uint FighterLayer = 4;     // physics layer 3. Not layer 1: the motor climbs and vaults whatever is on that

    [Export] public CharacterBody3D Body { get; set; }      // defaults to the parent
    [Export] public int Team { get; set; }
    // An ally's leader: its looks and shots go past them
    public Combatant Leader { get; set; }
    internal Godot.Collections.Array<Rid> Own => Leader == null ? new() { Body.GetRid() } : new() { Body.GetRid(), Leader.Body.GetRid() };
    [Export] public float MaxHealth { get; set; } = 100f;
    [Export] public float Radius { get; set; } = 0.35f;
    [Export] public float Size { get; set; } = 1f;                 // next to a grown person of 1.8 m
    [Export] public float Weight { get; set; } = 1f;               // heavy ones are hard to push and stagger, and push harder
    [Export] public float Might { get; set; } = 1f;                // multiplies the damage it deals
    [Export] public float StaminaRegrowth { get; set; } = 24f;      // per second
    [Export] public float GuardRegrowth { get; set; } = 8f;
    [Export] public float GuardBreakStun { get; set; } = 0.9f;
    [Export] public CharacterStats Stats { get; set; } = new();     // strength, endurance, wisdom, charisma, intellect, willpower

    public float Health { get; set; } = 100f;
    public float Stamina { get; set; } = 100f;
    public float MostStamina { get; set; } = StaminaPool;       // the character's own: see DodgeRules for how it grows
    public const float StaminaPool = 100f, StaminaCeiling = 150f;
    public float StaminaCap { get; set; } = 1f;                 // the share of it that can be had just now
    public float FullStamina => MostStamina * StaminaCap;
    public bool Endless { get; set; }                           // health and stamina stay full, and nothing is ever broken
    public bool Guarding { get; set; }
    public Func<HitInfo, bool> Covers { get; set; }             // which blows from the front a guard stops. Null is all of them
    public float Leak { get; set; } = CombatRules.BlockedDamage;    // the share of a blocked blow's damage that still hurts
    public float BlockCost { get; set; } = 1f;      // times the stamina a block takes
    public Sword Sword { get; set; }                // with one drawn, only its blade stops a blow
    public bool Resting { get; set; } = true;       // false stops stamina growing back

    // Seconds left of each
    public float Stunned { get; set; }
    public float Invulnerable { get; set; }
    public bool Ducking { get; set; }               // blows pass overhead, but not one at the legs, a shot or a blade that reaches down
    public float Marked { get; set; }               // takes more damage
    public float Buffed { get; set; }               // deals more damage

    public float Exposed { get; set; }              // off balance after a shove: blows hurt far more
    public float Floored { get; set; }              // on their back after a throw. For the body's owner to show and to get up from
    public bool FaceDown { get; set; }              // on their front instead
    public float Yielded { get; set; }              // has given up for now
    public const float Surrender = 60f;             // seconds of it, once spared
    public bool Tough { get; set; }                 // ordinary blows wear it down but don't end it. Off balance, it can be finished
    public const float ToughLeft = 0.1f;            // the share of health they leave it
    private float Least => Endless ? 1f : Tough ? Mathf.Min(Health, MaxHealth * ToughLeft) : 0f;
    public bool Armed { get; set; }                 // has a blade that can be taken away
    public ParkourWeapons.WeaponItem Holding { get; set; }     // which one. Null is a knife of no note
    public float BlowIn { get; set; }               // seconds until the attack it is winding up lands. 0 when it isn't
    public (StrikeHeight Height, bool Round) Coming { get; set; }   // what that attack looks like
    public int Agility { get; set; } = CharacterStats.Normal;
    public bool Tired { get; private set; }         // spent more than there was, and hasn't got its breath back
    public Avoid Avoiding { get; set; }             // out of the way of one kind of blow just now
    private bool Avoids(HitInfo hit) => hit is { Height: { } height, Ranged: false, OnBlade: false } && Avoiding switch
    {
        Avoid.Duck => height == StrikeHeight.High,
        Avoid.LegLift => height == StrikeHeight.Low,
        Avoid.Lean => height != StrikeHeight.Low && !hit.Round,
        _ => false,
    };

    // Little enough left that this one could talk them out of fighting
    public bool Cows(Combatant other) => other.Health < other.MaxHealth * Stats.YieldBelow;

    // Balance. Heavy blows wear it down, and at nothing they stagger: open to a finisher until it is back
    public float Poise { get; set; } = CombatRules.PoisePool;
    public float MostPoise => CombatRules.PoisePool * Mathf.Sqrt(Weight);
    public float Breathless { get; set; }           // seconds until stamina grows back again
    public bool FallsForFeints { get; set; }        // its guard goes to where the feint was, so the blow after one gets past
    public float Rebuffs { get; set; }              // balance it costs whoever hits its guard hand to hand
    public bool KickOpens { get; set; }             // a kick at its guard throws it open
    public Func<HitInfo, BodyZone[], (float Damage, float Poise)> Build { get; set; }      // what the body it has makes of a blow, by where that lands
    public float Bulk { get; set; }                 // Armour that is part of the body
    public float Fooled { get; private set; }       // seconds left of guarding against a blow that isn't coming
    private float _wary;
    public const float WindedStun = 0.9f, Wary = 2.5f;

    // Falls for a feint, but not twice running
    public bool Fool(float seconds)
    {
        if (!IsAlive || Stunned > 0f || HeldBy != null || _wary > 0f) return false;
        (Fooled, _wary) = (seconds, seconds + Wary);
        return true;
    }

    // Loses this much breath. The last of it leaves them bent over
    public void Wind(float stamina)
    {
        Breathless = Mathf.Max(Breathless, 1.5f);
        if (Stamina <= 0f || (Stamina = Mathf.Max(0f, Stamina - stamina)) > 0f) return;
        Stunned = Mathf.Max(Stunned, WindedStun);
        Guarding = false;
    }

    public float Armour { get; set; }               // blows with less poise than this don't interrupt or unbalance
    public float Staggered { get; private set; }

    // Seconds left of each, as above
    public float Parrying { get; set; }             // turns aside one attack from the front
    public float Slowed { get; set; }
    public float Rooted { get; set; }
    public float Hasted { get; set; }
    public float Burning { get; set; }
    public float Lured { get; set; }                // drawn to a noise. Players needn't mind it
    public Vector3 LuredTo { get; set; }

    public float Shield { get; set; }               // taken before health
    public float Height { get; set; } = 1.8f;       // how tall it stands just now, for what passes over the low
    public float Pace => Rooted > 0f ? 0f : (Slowed > 0f ? CombatRules.SlowPace : 1f) * (Hasted > 0f ? CombatRules.HastePace : 1f) * (Crawling ? 1f : Wounds.Pace);
    private float _burn;

    public Vector3 HeadShift { get; set; }          // how far a slip has the head from where it would be, metres
    public bool HeadOffLine => HeadShift.Length() > 0.2f;

    public Wounds Wounds { get; } = new();          // the state of each part of the body

    // What breaks do to it: a limb that hangs loose, and no standing on a broken leg
    public bool IsPlayer { get; set; }
    private bool Maimed => !IsPlayer || Wounds.Rules.PlayerToo;
    public bool Limp(BodyZone zone) => Wounds.Rules.LimpLimbs && Maimed && Wounds.Broken(zone) && (zone < BodyZone.LeftLeg || OffLegs);
    public bool Limping => IsAlive && Maimed && !OffLegs && Wounds.BrokenOf(Wounds.Legs) == 1;      // still up, on the other one
    private bool OffLegs => Crawling || !IsAlive || Floored > 0f || HeldBy != null || Carried;
    public bool Crawling => IsAlive && Wounds.Rules.Crawl && Maimed && Wounds.BrokenOf(Wounds.Legs) >= Wounds.Rules.CrawlLegs;
    public int LimpArms => (Limp(BodyZone.LeftArm) ? 1 : 0) + (Limp(BodyZone.RightArm) ? 1 : 0);

    public bool Hidden { get; set; }                // opponents shouldn't notice it from a distance

    public Combatant HeldBy { get; set; }
    public bool Carried { get; set; }               // held or thrown: something else moves the body, so the host shouldn't

    // While someone else moves this body about: where its model should be (feet at the origin, facing +Z), and how far it is there
    public Transform3D HeldPose { get; set; }
    public float HeldPoseWeight { get; set; }
    public Combatant Cover { get; set; }            // someone held in front, who takes what comes from ahead
    public Func<HitInfo, bool> Screen { get; set; } // something held up in front that stops this one, if it answers true
    public Vector3 Lean { get; set; }               // the way someone being dragged is tipped, in radians

    // A model standing here, tipped about its chest with the feet still on the floor
    public Transform3D Leaning(Transform3D model)
    {
        float tip = Lean.Length();
        if (tip < 0.01f) return model;
        var turn = new Basis(Vector3.Up.Cross(Lean / tip), tip);
        Vector3 chest = model.Origin + Vector3.Up;
        return new(turn * model.Basis, chest - turn * Vector3.Up - Vector3.Up * (1f - Mathf.Cos(tip)));
    }
    public float HeldPace { get; set; }             // how fast that plays. 0 is up to the host
    public string HeldClip { get; set; } = "";      // what its limbs do in the meantime. Empty is up to the host

    public bool IsAlive => Health > 0f;
    public Vector3 Facing => new Vector3(-Body.GlobalBasis.Z.X, 0f, -Body.GlobalBasis.Z.Z).Normalized();
    public Vector3 Push => _knocked + Lunge;        // for the host to add to its own velocity
    public Vector3 Lunge { get; set; }              // m/s, going into a blow of its own
    private Vector3 _knocked;
    private float _sinceHit;

    public event Action<HitInfo, HitResult, float> Struck;      // the last is the damage taken
    public event Action<HitInfo> Parried;
    public event Action Died;

    public override void _EnterTree()
    {
        Body ??= GetParent() as CharacterBody3D;
        AddToGroup(Group);
        if (!_all.Contains(this)) _all.Add(this);
    }

    public override void _ExitTree() => _all.Remove(this);

    public override void _Ready() => (Health, Poise) = (MaxHealth, MostPoise);

    public HitResult Take(HitInfo hit)
    {
        if (!IsAlive || (hit.Source != null && hit.Source != this && hit.Source.Team == Team)) return HitResult.None;
        bool atHead = hit.On is [BodyZone.Head] || (hit.On == null && hit.At is { } aimed && ZoneAt(aimed) == BodyZone.Head);
        if (Invulnerable > 0f || (HeadOffLine && atHead) || Avoids(hit) || (Ducking && hit is { Ranged: false, Swept: false, OnBlade: false } && hit.On is not [BodyZone.LeftLeg or BodyZone.RightLeg, ..])) { Struck?.Invoke(hit, HitResult.Evaded, 0f); return HitResult.Evaded; }

        Vector3 here = Body.GlobalPosition, from = hit.Source?.Body.GlobalPosition ?? here - hit.Direction;
        if (Cover is { IsAlive: true } cover && CombatRules.GuardCovers(from, here, Facing)) { cover.Take(hit with { Source = this, Unblockable = true, Knockback = 0f }); return HitResult.Blocked; }
        if (Screen != null && !hit.Unblockable && CombatRules.GuardCovers(from, here, Facing) && Screen(hit)) { Struck?.Invoke(hit, HitResult.Blocked, 0f); return HitResult.Blocked; }
        var (blade, turned) = hit.Swept || hit.Unblockable || Sword is not { Drawn: true } ? default : Sword.Answer(hit);
        bool opens = KickOpens && hit.Kick;
        if ((Parrying > 0f && !hit.Unblockable && !opens && CombatRules.GuardCovers(from, here, Facing)) || turned)
        {
            Parrying = 0f;
            if (!hit.Ranged) hit.Source?.Unbalance(CombatRules.ParryPoise, hit.Recover + CombatRules.ParryStun);
            Parried?.Invoke(hit);
            Struck?.Invoke(hit, HitResult.Evaded, 0f);
            return HitResult.Evaded;
        }
        bool blocked = hit.OnBlade || blade || (Guarding && !hit.Unblockable && !((hit.Drain > 0f || FallsForFeints) && Fooled > 0f) && CombatRules.GuardCovers(from, here, Facing) && (Covers?.Invoke(hit) ?? true));
        float damage = hit.OnBlade ? 0f : CombatRules.Damage(hit, CombatRules.IsBehind(from, here, Facing), blocked, hit.Source is { Buffed: > 0f }, Marked > 0f, blade ? CombatRules.BlockedDamage : Leak);
        if (hit.Source is { Might: not 1f }) damage = Mathf.Round(damage * hit.Source.Might);
        if (Exposed > 0f) damage = Mathf.Round(damage * CombatRules.ExposedMult);
        // A guard is held up with the arms, so they take what gets through
        var on = blocked ? Wounds.Arms : hit.On ?? [BodyZone.Torso];
        float costs = 1f;
        if (Wounds.Enabled && !blocked && hit.At is { } point && ZoneAt(point, hit.Along == null ? hit.Direction : default) is { } zone) (on, costs) = ([zone], Wounds.Costs(zone));
        var (hurts, shakes) = blocked ? (1f, 1f) : Build?.Invoke(hit, on) ?? (1f, 1f);
        damage = Mathf.Round(damage * costs * hurts);
        float poise = hit.Poise * shakes, armour = Mathf.Max(Armour, Bulk);
        float soaked = Mathf.Min(Shield, damage);
        (Shield, damage) = (Shield - soaked, damage - soaked);
        float least = Mathf.Max(hit.NeverKills ? 1f : 0f, Least);
        bool spent = Tough && !blocked && Health - damage < least;
        Health = Mathf.Max(least, Health - damage);
        LastHit = on.Length == 1 ? on[0] : null;
        Blow = blocked ? hit with { At = null, Along = null } : hit;
        if (Wounds.Enabled && !Endless) Wounds.Take(damage / costs, on, hit.Cuts && !blocked, false);
        _knocked = new Vector3(hit.Direction.X, 0f, hit.Direction.Z).Normalized() * hit.Knockback * (blocked ? 0.4f : 1f) * (hit.Source?.Weight ?? 1f) / Weight;
        (_passed, _sinceHit) = (false, 0f);
        if (blocked)
        {
            if (Rebuffs > 0f && !opens && !hit.Ranged) hit.Source?.Unbalance(Rebuffs, 0.3f);
            Stamina = Mathf.Max(0f, Stamina - hit.Damage * CombatRules.BlockStamina * (blade ? 1f : BlockCost));
            if (Stamina <= 0f) { Guarding = false; Stunned = Mathf.Max(Stunned, GuardBreakStun); }
            else if (opens) { Unbalance(0f, 0.9f); Exposed = Mathf.Max(Exposed, 1.4f); }
            // It shakes them too, and with none of their balance left the guard gives way
            else if (!blade && !hit.OnBlade && Staggered <= 0f && (Poise -= hit.Poise * CombatRules.BlockedPoise) <= 0f) Stagger(CombatRules.StaggerTime);
        }
        else
        {
            float stun = hit.Poise > 0f && poise < armour ? 0f : CombatRules.StunOn(Weight, hit.Stun, damage);
            Stunned = Mathf.Max(Stunned, stun);
            // With nothing left to take, the next one has them reeling
            if (spent) Unbalance(Poise, 0f); else if (poise >= armour) Unbalance(poise, 0f);
            Slowed = Mathf.Max(Slowed, hit.Slow);
            Rooted = Mathf.Max(Rooted, hit.Root);
            Burning = Mathf.Max(Burning, hit.Burn);
            if (hit.Floor > 0f) (Floored, Stunned) = (Mathf.Max(Floored, hit.Floor), Mathf.Max(Stunned, hit.Floor));
            if (stun > 0f) Guarding = false;
        }
        if (hit.Drain > 0f) Wind(hit.Drain * (blocked ? 0.5f : 1f));
        var result = blocked ? HitResult.Blocked : HitResult.Hit;
        Struck?.Invoke(hit, result, damage);
        if (!IsAlive) { Guarding = false; Died?.Invoke(); }
        return result;
    }

    // Pushed back this fast, m/s, and nothing else
    public void Shove(Vector3 way, float speed) => (_knocked, _passed) = ((way with { Y = 0f }).Normalized() * speed / Weight, false);

    // Takes this much balance away and stuns this long, damage or not
    public void Unbalance(float poise, float stun)
    {
        Stunned = Mathf.Max(Stunned, stun);
        if (stun > 0f) Guarding = false;
        if (Staggered > 0f || poise <= 0f || (Poise -= poise) > 0f) return;
        Stagger(IsPlayer || Leader != null ? CombatRules.StaggerTime : CombatRules.EnemyStaggerTime);
    }

    private void Stagger(float seconds)
    {
        (Poise, Staggered, Guarding) = (0f, seconds, false);
        Stunned = Mathf.Max(Stunned, seconds);
    }

    // Already off balance, and for at least this much longer
    public void StayStaggered(float seconds) { if (Staggered > 0f) (Staggered, Stunned) = (Mathf.Max(Staggered, seconds), Mathf.Max(Stunned, seconds)); }

    // Knocked back into somebody else, they pass half of it on, and both lose their footing. Once for each push
    private bool _passed;
    public void PassedOn() => _passed = true;       // whoever pushed sees to it

    private void Collide()
    {
        float speed = _knocked.Length();
        if (_passed || speed < CombatRules.PushPasses || HeldBy != null || Carried) return;
        Vector3 way = _knocked / speed, here = Body.GlobalPosition;
        foreach (var other in _all)
        {
            if (other == this || other == Blow?.Source || !other.IsAlive || other.HeldBy != null || other.Carried || other.Invulnerable > 0f || other.Floored > 0f) continue;
            Vector3 to = other.Body.GlobalPosition - here;
            if (Mathf.Abs(to.Y) > 1f || (to with { Y = 0f }).Length() > Radius + other.Radius + 0.15f || (to with { Y = 0f }).Normalized().Dot(way) < 0.5f) continue;
            (_passed, other._passed) = (true, true);
            other._knocked = way * speed * 0.5f * Weight / other.Weight;
            _knocked *= 0.5f;
            foreach (var one in new[] { this, other })
            {
                if (!one.IsAlive) continue;
                one.Unbalance(CombatRules.PushPoise, CombatRules.PushStun);
                if (speed > CombatRules.PushFells) (one.Floored, one.Stunned) = (Mathf.Max(one.Floored, 1.2f), Mathf.Max(one.Stunned, 1.2f));
            }
            Bumped?.Invoke(this, other);
            return;
        }
    }
    public static event Action<Combatant, Combatant> Bumped;       // for sounds

    public void Heal(float amount) { if (IsAlive) Health = Mathf.Min(MaxHealth, Health + amount); }

    public BodyZone? LastHit { get; private set; }  // null when it was more than one part
    public Vector3 Shiver { get; set; }            // HitImpact's: how far to draw the body from where it is
    public HitInfo Blow { get; private set; }           // the one that hurt last, none after a fall

    // The body as if it stood upright, 1.8 m tall, feet at the origin and facing -Z: from there to where it really is
    private Transform3D Frame()
    {
        if (HeldPoseWeight > 0.5f) return HeldPose.Orthonormalized() * new Transform3D(new Basis(Vector3.Up, Mathf.Pi), Vector3.Zero);
        Vector3 feet = Body.GlobalPosition, ahead = Facing;
        Transform3D Lying(Vector3 head, Vector3 chest, Vector3 from) => new(new Basis(chest.Cross(head), head, -chest), from);
        if (Floored > 0f) return FaceDown ? Lying(ahead, Vector3.Down, feet) : Lying(-ahead, Vector3.Up, feet);
        if (Height < 0.7f) return Lying(ahead, Vector3.Down, feet - ahead * 0.9f);
        return new(new Basis(ahead.Cross(Vector3.Up), Vector3.Up * Height / 1.8f, -ahead), feet);
    }

    // The part a point is on, or null when it is nowhere near the body. A shot lands on the skin of the capsule, so say which way
    // it was going: at an angle, one at the middle of the chest comes in over an arm. From the side, the arm is in the way.
    public BodyZone? ZoneAt(Vector3 point, Vector3 way = default)
    {
        var body = Frame().AffineInverse();
        Vector3 p = body * point, on = (body.Basis * way).Normalized();
        if (Mathf.Abs(on.Z) > 0.5f && -p.Z / on.Z is > 0f and < 1f and var far) p += on * far;
        return new Vector2(p.X, p.Z).Length() > 0.9f || p.Y is < -0.4f or > 2.3f ? null : Wounds.At(p);
    }

    public Vector3 PointOn(BodyZone zone) => Frame() * Wounds.Middle(zone);

    // Harm that is no one's attack, such as a fall. Nothing blocks it. Over the whole body, unless it says where.
    public void Suffer(float damage, BodyZone[] on = null, bool fall = false)
    {
        if (!IsAlive || damage <= 0f) return;
        Blow = null;
        if (Wounds.Enabled && !Endless) Wounds.Take(damage, on ?? Wounds.All, false, fall);
        Lose(damage, fall);
    }

    // Choked out, or worse. Nothing stops it
    public void PassOut(HitInfo by)
    {
        if (!IsAlive) return;
        (Blow, LastHit) = (by, BodyZone.Head);
        float left = Health;
        Struck?.Invoke(by, HitResult.Hit, left);
        Lose(left, true);
    }

    // Sure: a fall, or a finish, that nobody is too tough for
    private void Lose(float damage, bool sure = false)
    {
        Health = Mathf.Max(sure && !Endless ? 0f : Least, Health - damage);
        if (!IsAlive) { Guarding = false; Died?.Invoke(); }
    }

    public Action TooTired { get; set; }

    // There is always enough to move, if only badly: what it can't afford leaves it worn out, with shorter dodges and slower blows
    public bool CanAfford(float stamina) => Endless || Stamina >= stamina * Stats.StaminaCost * 0.5f;
    public bool Spend(float stamina)
    {
        if (Endless) return true;
        if (!CanAfford(stamina))
        {
            if (!Tired) TooTired?.Invoke();
            Tired = true;
        }
        Stamina = Mathf.Max(0f, Stamina - stamina * Stats.StaminaCost);
        return true;
    }

    public void Tick(float dt)
    {
        if (Endless && IsAlive) (Health, Stamina) = (MaxHealth, FullStamina);
        Collide();
        _knocked *= Mathf.Exp(-8f * dt);
        _sinceHit += dt;
        if (_knocked.LengthSquared() < 0.01f) _knocked = Vector3.Zero;
        Stunned = Mathf.Max(0f, Stunned - dt);
        Invulnerable = Mathf.Max(0f, Invulnerable - dt);
        Marked = Mathf.Max(0f, Marked - dt);
        Buffed = Mathf.Max(0f, Buffed - dt);
        Exposed = Mathf.Max(0f, Exposed - dt);
        Floored = Mathf.Max(0f, Floored - dt);
        Parrying = Mathf.Max(0f, Parrying - dt);
        Slowed = Mathf.Max(0f, Slowed - dt);
        Rooted = Mathf.Max(0f, Rooted - dt);
        Hasted = Mathf.Max(0f, Hasted - dt);
        Lured = Mathf.Max(0f, Lured - dt);
        Breathless = Mathf.Max(0f, Breathless - dt);
        Fooled = Mathf.Max(0f, Fooled - dt);
        _wary = Mathf.Max(0f, _wary - dt);
        if (Stamina >= FullStamina * DodgeRules.TiredBelow) Tired = false;
        if (Staggered > 0f) { if ((Staggered = Mathf.Max(0f, Staggered - dt)) <= 0f) Poise = MostPoise; }
        else if (!Guarding) Poise = Mathf.Min(MostPoise, Poise + (_sinceHit > CombatRules.RestAfter ? CombatRules.RestedRegrowth : CombatRules.PoiseRegrowth) * dt);
        if (Burning > 0f)
        {
            Burning = Mathf.Max(0f, Burning - dt);
            if ((_burn += dt) >= CombatRules.BurnEvery) { _burn = 0f; Suffer(CombatRules.BurnDamage); }
        }
        if (Wounds.Enabled && IsAlive && Wounds.Tick(dt) is > 0f and var lost) Lose(lost);
        Yielded = Mathf.Max(0f, Yielded - dt);
        if (HeldBy == null) (HeldPoseWeight, Lean) = (Mathf.MoveToward(HeldPoseWeight, 0f, dt * 3.5f), Lean * Mathf.Exp(-8f * dt));
        if (Resting && Breathless <= 0f && IsAlive) Stamina = Mathf.Min(Mathf.Max(FullStamina, Stamina), Stamina + (Guarding ? GuardRegrowth : StaminaRegrowth) * Stats.Regrowth * dt);
    }

    public void Restore()
    {
        Health = MaxHealth;
        Wounds.Reset();
        Stamina = FullStamina;
        Guarding = false;
        Resting = true;
        Stunned = Invulnerable = Marked = Buffed = Exposed = Floored = Yielded = BlowIn = 0f;
        FaceDown = Tired = false;
        (Avoiding, Lunge) = (Avoid.None, Vector3.Zero);
        Parrying = Slowed = Rooted = Hasted = Lured = Burning = Staggered = Shield = 0f;
        Poise = MostPoise;
        HeldPoseWeight = 0f;
        _knocked = Vector3.Zero;
    }
}
