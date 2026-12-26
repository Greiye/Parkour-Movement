using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Running into an opponent with weapons away: both hands go to their chest and shove them off. It costs stamina, and until the
// arms are back up the shover is exposed, so a blow that lands in that time hurts more.
public partial class Shover : Node
{
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float Reach { get; set; } = 0.55f;          // gap between the bodies, metres
    [Export] public float MinSpeed { get; set; } = 2.2f;
    [Export] public float Duration { get; set; } = 0.6f;
    [Export] public float Knockback { get; set; } = 10f;
    [Export] public float Cost { get; set; } = 22f;             // of the fighter's stamina, out of 100
    [Export] public float RunnerCost { get; set; } = 0.12f;     // of the motor's, out of 1
    [Export] public float BalanceCost { get; set; } = 15f;      // of the fighter's balance, out of 100. All costs double when out of breath
    [Export] public float ObjectCost { get; set; } = 0.0005f;   // of the motor's stamina, for each kg m/s given to an object
    [Export] public float ObjectBalance { get; set; } = 0.05f;  // and of balance
    [Export] public float ExposedTime { get; set; } = 1.2f;

    public ParkourMotor Motor { get; set; }
    public ClassController Classes { get; set; }

    public Combatant Target { get; private set; }
    public bool IsShoving => _time < Duration;
    public float Progress => Mathf.Clamp(_time / Duration, 0f, 1f);
    public float MoveScale => IsShoving ? 0.3f : 1f;

    public event Action<Combatant> Shoved;

    private const float Contact = 0.3f;     // the arms are straight after this share of it
    private float _time = 10f, _cooldown;
    private bool _landed;

    private float Hard => Motor.IsWinded ? 2f : 1f;

    // Something heavy was pushed along by walking into it
    public void Pushed(float push)
    {
        if (push <= 0f || Classes.Self.Endless) return;
        float hard = Hard;
        Motor.Tire(push * ObjectCost * hard);
        Classes.Self.Unbalance(push * ObjectBalance * hard, 0f);
    }

    // Called by the host every physics frame, before the motor's step. velocity: how the body is moving
    public void Tick(float dt, Vector3 velocity, Vector3 wishDir)
    {
        _cooldown -= dt;
        var self = Classes.Self;
        if (IsShoving)
        {
            _time += dt;
            if (!Motor.FreeToAct || self.Stunned > 0f || !IsInstanceValid(Target) || !Target.IsAlive) { _time = 10f; return; }
            if (_landed || Progress < Contact) return;
            _landed = true;
            bool strong = self.Spend(Cost);
            float hard = Hard;
            Motor.Tire(RunnerCost * hard);
            if (!self.Endless) self.Unbalance(BalanceCost * hard, 0f);
            self.Exposed = ExposedTime;
            Vector3 way = (Target.Body.GlobalPosition - self.Body.GlobalPosition) with { Y = 0f };
            Target.Take(new HitInfo { Source = self, Direction = way.Normalized(), Damage = 2f, Knockback = strong ? Knockback : Knockback * 0.35f, Stun = strong ? 0.6f : 0f, Unblockable = true });
            Shoved?.Invoke(Target);
            return;
        }
        if (!Enabled || _cooldown > 0f || Classes.KitHasButtons || !Motor.FreeToAct || !self.Body.IsOnFloor() || !self.IsAlive || self.Stunned > 0f || self.HeldBy != null) return;
        Vector3 flat = velocity with { Y = 0f };
        if (flat.Length() < MinSpeed || wishDir.Dot(flat) <= 0f) return;
        foreach (var foe in Classes.Foes(2f))
        {
            Vector3 to = (foe.Body.GlobalPosition - self.Body.GlobalPosition) with { Y = 0f };
            if (to.Length() > self.Radius + foe.Radius + Reach || to.Normalized().Dot(flat.Normalized()) < 0.75f) continue;
            (Target, _time, _landed, _cooldown) = (foe, 0f, false, Duration + 0.35f);
            return;
        }
    }
}
