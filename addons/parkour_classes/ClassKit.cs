using System;
using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

public sealed record ClassDefinition(string Name, int Agility, float SpeedScale, MoveSet Moves, Maneuver[] AlsoAllow, float Health, float Weight = 1f)
{
    public Dictionary<ParkourWeapons.WeaponFamily, float> Learns { get; init; } = new();    // how much faster than others it gets used to weapons
}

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

    protected bool Held(string action) => Host.KitHasButtons && Input.IsActionPressed(action);

    // True once per press. It uses the press up for every action on the same button.
    protected bool Pressed(string action)
    {
        if (_presses.GetValueOrDefault(action) <= 0f) return false;
        PadSlot slot = Array.Find(Actions, a => a.Name == action).Slot;
        foreach (var other in Actions) if (other.Slot == slot) _presses[other.Name] = 0f;
        return true;
    }

    internal void ForgetPresses() => _presses.Clear();

    internal void Advance(float dt)
    {
        foreach (var key in _cooldowns.Keys) _cooldowns[key] = Mathf.Max(0f, _cooldowns[key] - dt);
        foreach (var action in Actions)
        {
            float left = _presses.GetValueOrDefault(action.Name) - dt;
            _presses[action.Name] = Host.KitHasButtons && Input.IsActionJustPressed(action.Name) ? PressMemory : left;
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

    protected string Cooling(params string[] keys)
        => string.Join("   ", Array.ConvertAll(keys, k => Ready(k) ? $"{k} ready" : $"{k} {CooldownLeft(k):0.0}"));
}
