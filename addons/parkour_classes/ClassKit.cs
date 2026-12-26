using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

public sealed record ClassDefinition(string Name, int Agility, float SpeedScale, MoveSet Moves, Maneuver[] AlsoAllow, float Health, float Weight = 1f)
{
    public Dictionary<ParkourWeapons.WeaponFamily, float> Learns { get; init; } = new();    // how much faster than others it gets used to weapons
    public Dictionary<string, float> LearnsKind { get; init; } = new();                     // and to one kind among them, on top
    public Color Shirt { get; init; } = Colors.Gray;    // what tells the class apart
}

// A way of standing: the clip, how far through it is, how many times a second it goes round, and whether it walks in it
public readonly record struct KitStance(string Clip, float At, float Rate, bool Walks = false);

// What the arms are held in. Amount is how far along, 0..1
public enum KitPoseKind { None, Bow, Cast, CastBoth, Guard, Play, Shield }
public readonly record struct KitPose(KitPoseKind Kind, float Amount = 1f);
public enum KitProp { None, Bow, Hatchet, Staff, Lute, Cards, Flute, Violin, Harp, Drum, Pistol, Shield, Sticks }

// How one class fights: its buttons, and what they do. Make one per player.
public abstract partial class ClassKit
{
    public const float PressMemory = 0.18f;     // seconds an early press waits for its chance
    public const float DodgeCost = 18f, DodgeCooldown = DodgeRules.Cooldown;

    public ClassController Host { get; internal set; }
    public abstract ClassDefinition Definition { get; }
    public abstract KitAction[] Actions { get; }

    // What a button does at this moment, for the screen. Empty when nothing.
    public abstract string Label(PadSlot slot);
    // The same for the reference sheet, every situation at once. The words begin as Label's do.
    public virtual PadLayer[] Sheet => [];
    public virtual string SheetNote => "";
    public virtual string WeaponInHand => ParkourWeapons.WeaponFamiliarity.Unarmed;     // whose familiarity counts just now
    public virtual string Status => "";                 // one line for the screen
    public virtual bool ClaimsSprintToggle => false;    // L3 is the class's in combat
    public virtual float MoveScale => 1f;
    public virtual bool BlocksJump => false;
    public virtual bool ClaimsFlick => false;           // flicking the right stick is the class's
    public virtual bool TakesLook => false;             // the camera leaves the right stick and mouse alone, and Swept hears the mouse
    public virtual void Swept(Vector2 by) { }
    public virtual Hold Hold => null;                   // for a class that takes hold of people
    public virtual bool HandsFull => false;             // holding someone, so there is no hand for a sword

    public virtual bool TwoHanded => Prop is KitProp.Bow or KitProp.Staff or KitProp.Sticks;      // no hand free while the weapon is out

    // How it stands with its weapons out, where that isn't as anyone does: a clip a second long that loops, how far through it is, and whether it walks in it too
    public virtual KitStance? StandsIn => null;
    public virtual float? ReadyHands => null;           // how high it keeps the hands when the legs walk out of that stance, 0 at the belt to 1 at the chin
    // Dodges to the _left or _right with a clip of its own
    public virtual string StepClip => null;     // "": too small a step for a clip

    public virtual bool KeepsButtons => false;          // still the class's in the parkour move it is in, rather than the motor's
    protected virtual float Memory => PressMemory;      // seconds a press waits for its chance
    public virtual bool UsesProps => false;             // fights with what it picks up, and gives PropHands its orders in combat
    public virtual bool Fences => false;                // the sword is this class's own weapon, so it is out whenever the class is ready to fight
    public virtual PadSlot? Counter => null;            // the button that answers a blow just stopped, for an enemy of this class

    public virtual bool TriggersInMotion => false;      // LT and RT stay the class's during every parkour move
    public virtual KitPose Pose => default;             // what the arms are doing, beyond striking
    public virtual BodyLean Lean => default;            // how far the upper body is out of the way of something
    public virtual bool Aims => Pose.Kind is KitPoseKind.Bow or KitPoseKind.Cast or KitPoseKind.CastBoth;     // shows where a shot would go
    public virtual KitProp Prop => KitProp.None;        // what is in the hand
    public virtual Control Overlay => null;             // something of its own on the screen. The kit makes it and frees it
    public virtual bool MakesMusic => false;           // keeps a beat of its own, so no other music plays over it
    public virtual bool Performing => false;            // the buttons are an instrument just now, so none of them slides or swings

    // This class is chosen
    public virtual void Equip()
    {
        if (Hold == null) return;
        Hold.Fighter = Self;
        Hold.Released += OnReleased;
        Host.AddChild(Hold);
    }

    // Another one is
    public virtual void Unequip()
    {
        if (Hold == null) return;
        Hold.Released -= OnReleased;
        Hold.QueueFree();
        Host.RemoveChild(Hold);
    }

    // Nobody vaults or climbs with a body in their arms
    protected bool Seize(Combatant victim, BodyPart part = BodyPart.Torso) => Hold.Take(victim, part) && Carry();

    protected bool Carry()
    {
        Striker.Cancel();
        Host.Motor.TryStand();
        Host.Motor.Moves = MoveSet.Movement;
        Host.Motor.AlsoAllow = new Godot.Collections.Array<Maneuver>();
        return true;
    }

    protected virtual void OnReleased() => Host.ApplyMoves();

    public virtual void Enter() { }                     // the combat stance begins
    public virtual void Exit() { }                      // it ends, or the class changes
    public abstract void Tick(float dt, Vector3 wishDir);   // every physics frame of the combat stance

    protected Combatant Self => Host.Self;
    protected Striker Striker => Host.Striker;

    private readonly Dictionary<string, float> _cooldowns = new(), _presses = new();

    // Why a press of this did nothing, or "" when there is nothing to say
    protected virtual string WhyNot(string action) => "";
    protected string Wait(string what, string key) => Ready(key) ? "" : $"{what} again in {CooldownLeft(key):0.0} s";

    protected bool Ready(string key) => CooldownLeft(key) <= 0f;
    protected float CooldownLeft(string key) => _cooldowns.GetValueOrDefault(key);
    protected float InTempo(float dt) => Striker.InTempo(dt);      // for whatever counts the seconds between blows
    protected void Cool(string key, float seconds) => _cooldowns[key] = seconds;

    // In a mix only some of its buttons are its own, and perhaps not where the class has them. Null when it stands alone
    internal MixKit Mix { get; set; }
    // This class if it is a T, or the part of a mix that is
    public virtual T As<T>() where T : class => this as T;
    public virtual bool Includes(ClassKit kit) => kit == this;
    public virtual string Title => Definition.Name;
    // Whatever this is in the middle of needs that button of its own, also in a mix that has another class's skill there
    internal protected virtual bool TakesOver(PadSlot slot) => Choosing ? Array.IndexOf(Choices, slot) is >= 0 and var i && i < _among : HandsFull;
    protected bool HasNone(params PadSlot[] slots) => Mix != null && !Array.Exists(slots, s => Mix.Picked(this, s));
    // The one whose weapon is in the hands
    protected bool Leads => Mix == null || Mix.Front == this;
    // Where the sword listens for what others have on LT, X and B, or null when it has no button for it
    internal protected virtual PadSlot? SwordOn(PadSlot verb) => verb;
    public virtual ClassKit InHand => this;             // whose weapon to show
    // Made only to be asked about, never used
    public virtual void Discard() => Hold?.Free();

    protected bool Held(string action) => Heard(action) is { } input && Host.IsHeld(input) && !(Mix?.IsStale(input) ?? false);
    protected bool JustPressed(string action) => Heard(action) is { } input && Host.IsJustPressed(input);
    // The input an action listens to, wherever its button is. For handing to the weapons module
    protected string InputOf(string action) => Mix == null ? action : SlotOf(action) is { } home && Mix.ButtonOf(this, home) is { } slot ? Mix.ActionOn(slot) : ClassController.Unused;
    private string Heard(string action)
    {
        if (SlotOf(action) is not { } home) return null;
        if (Mix == null) return Live(home) ? action : null;
        return Mix.ButtonOf(this, home) is { } slot && Live(slot) && (Listens || home is PadSlot.LT or PadSlot.RT) ? Mix.ActionOn(slot) : null;
    }
    private bool Listens => Host.KitHasButtons || (KeepsButtons && Host.TriggersLive);
    protected bool Live(PadSlot slot) => !Host.SwordTakes(slot) && !(slot == ClassController.ContextSlot && Host.ContextTakes) && (Listens || (TriggersInMotion && Host.TriggersLive && slot is PadSlot.LT or PadSlot.RT));
    internal PadSlot? SlotOf(string action) => Array.Find(Actions, a => a.Name == action)?.Slot;
    internal string ActionOn(PadSlot slot) => Array.Find(Actions, a => a.Slot == slot)?.Name;

    // Pressed a moment ago and not taken up yet
    protected bool Waits(string action) => _presses.GetValueOrDefault(action) > 0f;

    // True once per press. It uses the press up for every action on the same button.
    protected bool Pressed(string action)
    {
        if (_presses.GetValueOrDefault(action) <= 0f) return false;
        Forget(SlotOf(action).GetValueOrDefault());
        Mix?.Acted(this);
        return true;
    }

    internal virtual void Forget(PadSlot slot) { foreach (var other in Actions) if (other.Slot == slot) _presses[other.Name] = 0f; }

    // One button for a list of things. A tap steps on to the next; while it is held, Choices pick one directly. Returns the new index.
    protected static readonly PadSlot[] Choices = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RB, PadSlot.LT, PadSlot.RT];
    protected bool Choosing => _chooseTime > ChooseAfter;
    // The label as it is just now: while choosing, only what there is to choose
    public virtual string TextFor(PadSlot slot) => Choosing && slot != _chooser && Array.IndexOf(Choices, slot) >= _among ? "" : Label(slot);
    private PadSlot _chooser;
    private int _among;
    private const float ChooseAfter = 0.2f;
    private float _chooseTime;
    private bool _chose;

    protected int Choose(string action, int now, int count, float dt)
    {
        if (Held(action))
        {
            (_chooser, _among) = (SlotOf(action).GetValueOrDefault(), Mathf.Min(count, Choices.Length));
            _chooseTime += dt;
            if (!Choosing) return now;
            for (int i = 0; i < _among; i++)
                if (ActionOn(Choices[i]) is { } name && Pressed(name)) { _chose = true; Host.Say($"{Label(Choices[i])} picked"); return i; }
            return now;
        }
        bool tapped = _chooseTime > 0f && !Choosing && !_chose && Host.KitHasButtons;
        (_chooseTime, _chose) = (0f, false);
        if (tapped) Pressed(action);
        if (tapped && count < 2) Host.Say("Nothing else to pick");
        return tapped ? (now + 1) % count : now;
    }

    // As if its button had just been pressed
    internal void Hear(PadSlot slot) { if (ActionOn(slot) is { } action) _presses[action] = Memory; }
    // The button whose move, in the air, is this class's leaping attack. Null for a class that has none
    public virtual PadSlot? LeapSlot => null;

    // Straight down on the spot, under whatever swings at the head
    internal bool TryDuck()
    {
        if (!Ready("dodge")) return false;
        Host.Strain();
        Striker.Cancel();
        Host.Sword.Cancel();
        Self.Spend(DodgeRules.AvoidCost);
        Self.Guarding = false;
        Host.BeginAvoid(Vector3.Zero);
        Host.JustDodged();
        Cool("dodge", DodgeRules.AvoidWait);
        return true;
    }

    internal virtual void ForgetPresses() => _presses.Clear();

    internal virtual void Advance(float dt)
    {
        foreach (var key in _cooldowns.Keys) _cooldowns[key] = Mathf.Max(0f, _cooldowns[key] - dt);
        foreach (var action in Actions)
        {
            float was = _presses.GetValueOrDefault(action.Name);
            _presses[action.Name] = JustPressed(action.Name) ? Memory : was - dt;
            // Nothing took it up
            if (was > 0f && _presses[action.Name] <= 0f && !Choosing && Why(action.Name) is { Length: > 0 } why) Host.Say(why);
        }
    }

    public string Why(string action) => action != _dodge ? Host.Disarmed > 0f ? $"Weapon back in {Host.Disarmed:0.0} s" : WhyNot(action) : !Ready("dodge") ? Wait("Dodge", "dodge") : "";
    private string _dodge;

    public virtual bool Plants => true;                 // hardly any stick and it ducks, leans or lifts a leg on the spot

    // Hardly any stick: out of the way of one kind of blow, with the feet where they are
    protected bool AvoidOnTheSpot(Vector3 wishDir)
    {
        if (!Plants || !Host.Plants(wishDir)) return false;
        Host.Strain();
        Striker.Cancel();
        Host.Sword.Cancel();
        Self.Spend(DodgeRules.AvoidCost);
        Self.Guarding = false;
        Host.BeginAvoid(wishDir);
        Host.JustDodged();
        return true;
    }

    protected bool Go(DodgeMove move, Vector3 way)
    {
        float far = move.Distance * (Self.Tired || !Self.CanAfford(DodgeCost) ? DodgeRules.TiredReach : 1f);
        return move.Roll ? Host.Motor.TryDodgeRoll(way, far, move.Time) : Host.Motor.TryDodgeStep(way, far, move.Time, true);
    }

    protected bool Dodge(string action, Vector3 wishDir, DodgeMove move, float untouchable) => Dodge(action, wishDir, d => Go(move, d), untouchable);

    // Toward the stick. It can cut an attack short once that has landed.
    protected bool Dodge(string action, Vector3 wishDir, Func<Vector3, bool> move, float untouchable)
    {
        _dodge = action;
        if (!Host.CanDodge || !Ready("dodge") || !Pressed(action)) return false;
        if (AvoidOnTheSpot(wishDir)) { Cool("dodge", DodgeRules.AvoidWait); return true; }
        Host.Strain();
        if (!move(wishDir.LengthSquared() > 0.01f ? wishDir : -Self.Facing)) return false;
        Striker.Cancel();
        Host.Sword.Cancel();
        Self.Spend(DodgeCost);
        Self.Guarding = false;
        Self.Invulnerable = Mathf.Max(Self.Invulnerable, untouchable);
        Cool("dodge", DodgeCooldown);
        Host.JustDodged();
        return true;
    }

    // Over the hands, the legs sweeping whoever it passes. The stick aims it.
    protected bool CartwheelKick(Vector3 way, float mult = 1f)
    {
        if (!Host.Motor.TryCartwheel(way, true)) return false;
        Striker.Begin(CartwheelBlow(mult));
        return true;
    }

    // What its legs do from here to the end of it
    protected Strike CartwheelBlow(float mult = 1f)
    {
        float time = Host.Motor.FlipDuration, at = Host.Motor.FlipProgress;
        return new Strike(1.9f, 7f, 12f * mult, time * Mathf.Max(0.4f - at, 0.08f), time * Mathf.Min(0.45f, 0.85f - at)) { Poise = 18f, Knockback = 3f, Stun = 0.3f, Weapon = ParkourWeapons.WeaponFamiliarity.Unarmed, Moving = true, Whole = true };
    }

    // On foot or in the middle of a parkour move
    protected bool CanActAnywhere => Host.CanAct || Host.CanActMoving;
    protected float Speed => (Self.Body.Velocity with { Y = 0f }).Length();
    protected bool Still => Self.Body.Velocity.LengthSquared() < 0.3f;

    // The locked target if it is near enough, or whoever is most nearly ahead
    protected Combatant Ahead(float range, float degrees)
    {
        Vector3 here = Self.Body.GlobalPosition, way = Host.LookFlat;
        if (Host.Target is { } locked && GodotObject.IsInstanceValid(locked.Body) && Area.Middle(locked).DistanceTo(Area.Middle(Self)) <= range + locked.Radius) return locked;
        Combatant best = null;
        float least = Mathf.DegToRad(degrees);
        foreach (var foe in Host.Foes(range))
        {
            float off = way.AngleTo((foe.Body.GlobalPosition - here) with { Y = 0f });
            if (off < least) (best, least) = (foe, off);
        }
        return best;
    }

    // Leaves whatever parkour move it is in and flies at someone, or straight ahead. Seconds until it is there.
    protected float FlyAt(Combatant foe, float speed, float range)
    {
        Vector3 here = Self.Body.GlobalPosition, to = foe != null ? foe.Body.GlobalPosition - here : Host.LookFlat * range;
        float flat = (to with { Y = 0f }).Length(), time = Mathf.Clamp((flat - 0.9f) / speed, 0.08f, 0.6f);
        float gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
        Vector3 velocity = flat > 0.05f ? (to with { Y = 0f }).Normalized() * Mathf.Min(speed, Mathf.Max(flat - 0.9f, 0.3f) / time) : Self.Facing;
        Host.Motor.Launch(velocity with { Y = Mathf.Clamp(((foe != null ? to.Y + 0.35f : 0.1f) + 0.5f * gravity * time * time) / time, -8f, 7f) }, time);
        return time;
    }

    // Anything cast or thrown from the hand toward what the eye is on. Ends is told where it stopped, and on whom.
    protected Projectile Shoot(HitInfo hit, float speed, Color color, float size = 0.09f, float gravity = 0f, int pierces = 0, Node3D look = null, Combatant homing = null, float aside = 0f, Action<Vector3, Vector3, Combatant> ends = null)
    {
        Vector3 from = Host.Chest + Self.Facing * 0.45f, way = (Host.AimPoint(from, speed, gravity) - from).Normalized().Rotated(Vector3.Up, Mathf.DegToRad(aside));
        Host.StayInCombat();
        return Projectile.Fire(new Projectile
        {
            Source = Self, Velocity = way * speed, Gravity = gravity, Hit = hit with { Ranged = true }, Thickness = Mathf.Max(0.12f, size), Pierces = pierces, Homing = homing, HomesOn = homing == Host.Target ? Host.Called : null, Trail = color,
            Struck = (shot, foe, result) =>
            {
                CombatFx.Burst(shot.GetParent(), Area.Middle(foe), color, 18);
                Host.Sound(result == HitResult.Hit ? "punch" : "clang", Area.Middle(foe), -3f, 1.3f);
                if (shot.Pierces <= 0) ends?.Invoke(Area.Middle(foe), Vector3.Up, foe);
            },
            Landed = (shot, at, normal, _) => { CombatFx.Burst(shot.GetParent(), at, color, 14, 3f, 0.1f, normal); ends?.Invoke(at, normal, null); },
        }, from, look ?? CombatFx.Ball(color, size));
    }

    protected virtual string BlastSound => "slam";      // of magic, or of fists and feet

    // A ring of force round a point, or a cone of it when there is an arc
    protected List<Combatant> Blast(Vector3 at, float radius, HitInfo hit, Color color, float arc = 7f, Action<Combatant> each = null, float volume = -4f)
    {
        Host.StayInCombat();
        var host = Self.Body.GetParent();
        if (arc > 6.2f) CombatFx.Ring(host, at, radius, color);
        else for (int i = -2; i <= 2; i++) CombatFx.Beam(host, at, at + Self.Facing.Rotated(Vector3.Up, arc * 0.25f * i) * radius, color, 0.35f, 0.07f);
        CombatFx.Burst(host, at, color, 40, radius * 2.2f, 0.16f, arc > 6.2f ? null : Self.Facing);
        Host.Sound(BlastSound, at, BlastSound == "slam" ? volume : volume + 4f, BlastSound == "slam" ? 1.2f : 1f);
        return Area.Hit(Self, at, radius, hit, arc, Self.Facing, foe => { CombatFx.Burst(host, Area.Middle(foe), color, 12); each?.Invoke(foe); });
    }

    // The nearest solid thing to the hands and feet: the wall being run along, the ledge being hung from, the ground
    protected bool Touching(float reach, out Vector3 point, out Vector3 normal)
    {
        Vector3 from = Host.Chest, best = Vector3.Zero, up = Vector3.Up;
        float least = float.MaxValue;
        for (int i = 0; i < 9; i++)
        {
            Vector3 way = i == 8 ? Vector3.Down * (reach + 0.6f) : Self.Facing.Rotated(Vector3.Up, Mathf.Tau * i / 8f) * reach;
            if (!Area.Ray(Self, from, from + way, out var at, out var n, out _)) continue;
            float far = at.DistanceTo(from) + (i == 8 ? 0.4f : 0f);
            if (far < least) (least, best, up) = (far, at, n);
        }
        (point, normal) = (best, up);
        return least < float.MaxValue;
    }

    protected string Cooling(params string[] keys)
        => string.Join("   ", Array.ConvertAll(keys, k => Ready(k) ? $"{k} ready" : $"{k} {CooldownLeft(k):0.0}"));
}
