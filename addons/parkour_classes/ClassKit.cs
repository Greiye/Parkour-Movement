using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

public sealed record ClassDefinition(string Name, int Agility, float SpeedScale, MoveSet Moves, Maneuver[] AlsoAllow, float Health, float Weight = 1f)
{
    public Dictionary<ParkourWeapons.WeaponFamily, float> Learns { get; init; } = new();    // how much faster than others it gets used to weapons
}

// What the arms are held in. Amount is how far along, 0..1
public enum KitPoseKind { None, Bow, Cast, CastBoth, Guard, Play }
public readonly record struct KitPose(KitPoseKind Kind, float Amount = 1f);
public enum KitProp { None, Bow, Hatchet, Staff, Lute, Cards }

// How one class fights: its buttons, and what they do. Make one per player.
public abstract class ClassKit
{
    public const float PressMemory = 0.18f;     // seconds an early press waits for its chance
    public const float DodgeCost = 18f, DodgeCooldown = 0.35f;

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

    public virtual bool TriggersInMotion => false;      // LT and RT stay the class's during every parkour move
    public virtual KitPose Pose => default;             // what the arms are doing, beyond striking
    public virtual bool Aims => Pose.Kind is KitPoseKind.Bow or KitPoseKind.Cast or KitPoseKind.CastBoth;     // shows where a shot would go
    public virtual KitProp Prop => KitProp.None;        // what is in the hand

    public virtual void Equip() { }                     // this class is chosen
    public virtual void Unequip() { }                   // another one is
    public virtual void Enter() { }                     // the combat stance begins
    public virtual void Exit() { }                      // it ends, or the class changes
    public abstract void Tick(float dt, Vector3 wishDir);   // every physics frame of the combat stance

    protected Combatant Self => Host.Self;
    protected Striker Striker => Host.Striker;

    private readonly Dictionary<string, float> _cooldowns = new(), _presses = new();

    protected bool Ready(string key) => CooldownLeft(key) <= 0f;
    protected float CooldownLeft(string key) => _cooldowns.GetValueOrDefault(key);
    protected void Cool(string key, float seconds) => _cooldowns[key] = seconds;

    protected bool Held(string action) => Live(SlotOf(action)) && Input.IsActionPressed(action);
    protected bool Live(PadSlot slot) => Host.KitHasButtons || (TriggersInMotion && Host.TriggersLive && slot is PadSlot.LT or PadSlot.RT);
    private PadSlot SlotOf(string action) => Array.Find(Actions, a => a.Name == action).Slot;
    internal string ActionOn(PadSlot slot) => Array.Find(Actions, a => a.Slot == slot)?.Name;

    // True once per press. It uses the press up for every action on the same button.
    protected bool Pressed(string action)
    {
        if (_presses.GetValueOrDefault(action) <= 0f) return false;
        Forget(SlotOf(action));
        return true;
    }

    internal void Forget(PadSlot slot) { foreach (var other in Actions) if (other.Slot == slot) _presses[other.Name] = 0f; }

    // One button for a list of things. A tap steps on to the next; while it is held, Choices pick one directly. Returns the new index.
    protected static readonly PadSlot[] Choices = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RB, PadSlot.LT, PadSlot.RT];
    protected bool Choosing => _chooseTime > ChooseAfter;
    private const float ChooseAfter = 0.2f;
    private float _chooseTime;
    private bool _chose;

    protected int Choose(string action, int now, int count, float dt)
    {
        if (Held(action))
        {
            _chooseTime += dt;
            if (!Choosing) return now;
            for (int i = 0; i < Mathf.Min(count, Choices.Length); i++)
                if (ActionOn(Choices[i]) is { } name && Pressed(name)) { _chose = true; return i; }
            return now;
        }
        bool tapped = _chooseTime > 0f && !Choosing && !_chose && Host.KitHasButtons;
        (_chooseTime, _chose) = (0f, false);
        if (tapped) Pressed(action);
        return tapped ? (now + 1) % count : now;
    }

    internal void ForgetPresses() => _presses.Clear();

    internal void Advance(float dt)
    {
        foreach (var key in _cooldowns.Keys) _cooldowns[key] = Mathf.Max(0f, _cooldowns[key] - dt);
        foreach (var action in Actions)
        {
            float left = _presses.GetValueOrDefault(action.Name) - dt;
            _presses[action.Name] = Live(action.Slot) && Input.IsActionJustPressed(action.Name) ? PressMemory : left;
        }
    }

    // Toward the stick, or straight back. It can cut an attack short once that has landed.
    protected bool Dodge(string action, Vector3 wishDir, Func<Vector3, bool> move, float untouchable)
    {
        if (!Host.CanDodge || !Ready("dodge") || Self.Stamina < DodgeCost * 0.5f || !Pressed(action)) return false;
        if (!move(wishDir.LengthSquared() > 0.01f ? wishDir : -Self.Facing)) return false;
        Striker.Cancel();
        Self.Spend(DodgeCost);
        Self.Guarding = false;
        Self.Invulnerable = Mathf.Max(Self.Invulnerable, untouchable);
        Cool("dodge", DodgeCooldown);
        return true;
    }

    // On foot or in the middle of a parkour move
    protected bool CanActAnywhere => Host.CanAct || Host.CanActMoving;
    protected float Speed => (Self.Body.Velocity with { Y = 0f }).Length();
    protected bool Still => Self.Body.Velocity.LengthSquared() < 0.3f;

    // The locked target if it is near enough, or whoever is most nearly ahead
    protected Combatant Ahead(float range, float degrees)
    {
        Vector3 here = Self.Body.GlobalPosition, way = Host.LookFlat;
        if (Host.Target is { } locked && Area.Middle(locked).DistanceTo(Area.Middle(Self)) <= range + locked.Radius) return locked;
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

    protected string Cooling(params string[] keys)
        => string.Join("   ", Array.ConvertAll(keys, k => Ready(k) ? $"{k} ready" : $"{k} {CooldownLeft(k):0.0}"));
}
