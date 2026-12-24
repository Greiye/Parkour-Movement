using Godot;

namespace ParkourClasses;

// What is left to someone who can't stand, or has no arm to hit with: grabbing at ankles, biting them, or the head.
public static class LowBlow
{
    public const float Close = 1.3f;    // metres, to do any of it

    public static Strike For(Combatant self)
    {
        BodyZone leg = GD.Randf() < 0.5f ? BodyZone.LeftLeg : BodyZone.RightLeg;
        bool noArms = self.LimpArms == 2, left = self.Limp(BodyZone.RightArm) || (!self.Limp(BodyZone.LeftArm) && GD.Randf() < 0.5f);
        if (!self.Crawling) return new(1.35f, 1.4f, 9f, 0.45f, 0.5f) { On = [BodyZone.Head], Clip = "headbutt", Poise = 18f };
        if (noArms) return new(1.4f, 1.6f, 6f, 0.4f, 0.6f) { On = [leg], Clip = "prone_bite", Poise = 8f, Knockback = 0f };
        // An ankle caught is an ankle held, for a moment
        return GD.Randf() < 0.5f
            ? new(1.55f, 1.5f, 5f, 0.5f, 0.7f) { On = [leg], Clip = left ? "prone_grab_left" : "prone_grab_right", Left = left, Root = 0.9f, Poise = 12f, Knockback = 0f }
            : new(1.55f, 1.7f, 9f, 0.4f, 0.5f) { On = [leg], Clip = left ? "prone_swipe_left" : "prone_swipe_right", Left = left, Slow = 1.2f, Poise = 22f, Knockback = 0.5f };
    }

    // A blow meant for a hand that hangs loose goes to the other one. With neither, it is the head or nothing
    public static Strike Able(Combatant self, Strike strike)
    {
        if (strike.Whole || strike.Cry || strike.Clip != null || self.LimpArms == 0) return strike;
        if (self.LimpArms == 2) return strike.Blade || strike.Damage <= 0f ? strike with { Damage = 0f } : strike with { Clip = "headbutt", Both = false, Damage = strike.Damage * 0.6f, On = [BodyZone.Head] };
        bool left = self.Limp(BodyZone.RightArm);
        return strike.Both ? strike with { Both = false, Left = left, Damage = strike.Damage * 0.6f } : strike with { Left = left };
    }
}
