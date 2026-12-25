using System;
using Godot;

namespace ParkourClasses;

public abstract partial class ClassKit
{
    // What the context button does in this situation, or null to leave it alone. The foe is the one it is about, where there is one
    public virtual ContextMove ContextFor(Situation now, Combatant foe) => null;

    // What ends someone who has lost their balance, with nothing round about to do it with
    public virtual Strike FinishingBlow { get; } = new(2f, 1.6f, 25f, 0.28f, 0.45f) { Clip = "round_kick" };

    // Out of a parkour move and at whoever is ahead, or straight on
    protected void FlyWith(Strike strike, float stamina, float speed, float range)
    {
        Self.Spend(stamina);
        var foe = Ahead(range, 70f);
        float time = FlyAt(foe, speed, range);
        Host.Motor.TryStand();      // up from a slide
        Striker.Begin(strike with { WindUp = time, Moving = true, Only = foe, Arc = foe != null ? 7f : strike.Arc });
    }

    // Whoever stands at the edge above goes over it
    protected void PullOff()
    {
        if (!Self.Spend(12f)) return;
        var motor = Host.Motor;
        Host.Recover(0.45f);
        Host.Sound("seize", motor.LedgePoint);
        Vector3 at = motor.LedgePoint - motor.LedgeNormal * 0.6f + Vector3.Up * 0.7f;
        Vector3 past = (motor.LedgeNormal + motor.LedgeNormal.Cross(Vector3.Up)).Normalized();     // out over the edge, beside whoever hangs there
        CombatFx.Burst(Self.Body.GetParent(), motor.LedgePoint + Vector3.Up * 0.1f, CombatFx.Stone, 8, 1.5f, 0.06f);
        Area.Hit(Self, at, 1.4f, new HitInfo { Damage = 6f, Poise = 12f, Stun = 1f, Knockback = 11f, Direction = past, Floor = 1.3f, Unblockable = true }, each: foe => { foe.Shove(past, 13f); foe.PassedOn(); Host.Sound("punch", Area.Middle(foe)); });
    }

    // By the hair, into the wall behind them
    protected void SlamHead(Combatant foe)
    {
        if (!Self.Spend(12f)) return;
        Striker.Begin(new Strike(2f, 7f, 18f, 0.2f, 0.4f)
        {
            Only = foe, Unblockable = true, Poise = 35f, Stun = 0.6f, Knockback = 6f, On = [BodyZone.Head], Clip = "reach_in",
            OnHit = _ => { CombatFx.Burst(Self.Body.GetParent(), Area.Middle(foe) + Self.Facing * 0.4f, CombatFx.Stone, 14, 3f, 0.08f, -Self.Facing); Host.Sound("slam", Area.Middle(foe), -1f, 1.1f); },
        });
    }
}
