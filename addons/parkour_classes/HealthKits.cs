using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// How something is used on oneself: how long it takes, how many hands, how far it is heard, and what cuts it short.
public readonly record struct UseRow(float Time, int Hands, float Noise, bool HitStops, bool MoveStops);

// Bandages carried along. Using one takes a few seconds on foot at half pace, and heals evenly all the while. A hit, a dodge or a
// blow of one's own stops it, and what is left of the kit is kept for the next time. Add it to the body; ClassController says who.
[GlobalClass]
public partial class HealthKits : Node
{
    public ClassController Classes { get; set; }

    [Export] public int Count { get; set; } = 1;
    [Export] public int Most { get; set; } = 3;
    [Export] public bool Infinite { get; set; }
    [Export] public float Heals { get; set; } = 40f;
    [Export] public float UseTime { get; set; } = 2.5f;
    [Export] public float Slows { get; set; } = 0.5f;           // times walking speed meanwhile
    [Export] public bool Delve { get; set; }                    // down in a dungeon it only stops bleeding and splints a break
    [Export] public StringName Action { get; set; } = "heal";

    public UseRow Row => new(UseTime, 1, 3f, true, true);
    public bool IsUsing => _left > 0f;
    public float Progress => IsUsing ? 1f - _left / UseTime : 0f;
    public float MoveScale => IsUsing ? Slows : 1f;

    public event Action Started, Finished;
    public event Action<string> Stopped, Refused;       // and why
    public event Action<Vector3, float> Noise;          // where, and how far off it is heard

    private Combatant Self => Classes.Self;
    private float _left, _kept;      // seconds to go; seconds left in a kit already opened, 0 for none

    public override void _Ready()
    {
        Self.Struck += (_, result, damage) => { if (result == HitResult.Hit && damage > 0f && Row.HitStops) Stop("Hit"); };
        Classes.Striker.Started += _ => { if (Row.MoveStops) Stop("Attacking"); };
    }

    // Empty when one can be used now
    public string WhyNot()
    {
        if (IsUsing) return "Already patching up";
        if (!Self.IsAlive || Self.HeldBy != null || Self.Stunned > 0f || Self.Floored > 0f) return "Not now";
        if (!Infinite && Count <= 0) return "No health kits";
        if (Delve ? !Self.Wounds.Bleeding && Self.Wounds.BrokenOf(Wounds.All) == 0 : Self.Health >= Self.MaxHealth && !Self.Wounds.Bleeding) return Delve ? "Nothing to dress" : "Not hurt";
        if (2 - Self.LimpArms < Row.Hands || Classes.Kit is { HandsFull: true }) return "No free hand";
        return Moving ? "Not in the middle of a move" : "";
    }

    private bool Moving => !Self.Body.IsOnFloor() || !(Classes.Motor.FreeToAct || Classes.Motor.IsCrouching) || Classes.Motor.IsDashing || Classes.Striker.IsBusy;

    public bool TryUse()
    {
        if (WhyNot() is { Length: > 0 } why) { Refused?.Invoke(why); return false; }
        if (Classes is { InCombat: true, Kit.TwoHanded: true }) Classes.StandDown();
        Self.Guarding = false;
        _left = _kept > 0f ? _kept : UseTime;
        Started?.Invoke();
        Noise?.Invoke(Self.Body.GlobalPosition, Row.Noise);
        return true;
    }

    public void Stop(string why)
    {
        if (!IsUsing) return;
        (_kept, _left) = (_left, 0f);
        Stopped?.Invoke(why);
    }

    public void Refill() => (Count, _kept, _left) = (Most, 0f, 0f);

    // False when there is no room for another
    public bool Take()
    {
        if (Infinite || Count >= Most) return false;
        Count++;
        return true;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (InputMap.HasAction(Action) && Input.IsActionJustPressed(Action)) TryUse();
        if (!IsUsing) return;
        if (!Self.IsAlive || Self.HeldBy != null) { Stop("Not now"); return; }
        if (Row.MoveStops && Moving) { Stop("Moved off"); return; }
        float dt = Mathf.Min((float)delta, _left);
        if (!Delve) Self.Heal(Heals * dt / UseTime);
        if ((_left -= dt) > 0.0001f) return;
        (_left, _kept) = (0f, 0f);
        if (!Infinite) Count--;
        Self.Wounds.Dress(Delve);
        Finished?.Invoke();
    }
}
