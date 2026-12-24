using Godot;

namespace ParkourClasses;

// What a Grappler does at a run, off a dodge, off a height and with nobody in reach.
public partial class GrapplerKit
{
    private const float OffDodge = 0.35f, HighEnough = 1.5f, TauntRange = 8f;

    private static readonly Strike
        Clothesline = new(1.6f, 2f, 14f, 0.1f, 0.35f) { Knockback = 3f, Stun = 1f, Whole = true, Weapon = ParkourWeapons.WeaponFamiliarity.Unarmed, Xp = 15f },
        RunningTackle = new(1.6f, 1.2f, 2f, 0.1f, 0.5f) { Knockback = 0f, Unblockable = true, Whole = true },
        Dropkick = new(1.7f, 1.1f, 18f, 0.24f, 0.75f) { Knockback = 12f, Stun = 0.9f, Whole = true, Weapon = ParkourWeapons.WeaponFamiliarity.Unarmed, Xp = 20f };

    private static readonly Strike RockBottom = Grab with { Range = 1.7f, Arc = 2.4f, WindUp = 0.06f };
    private const float TackleCost = 15f;

    private float _dodged;          // seconds left in which a grab off a dodge is something else
    private bool _elbow;            // on the way down onto somebody
    private float _from;

    private bool High => !Self.Body.IsOnFloor() && Drop() > HighEnough;

    private float Drop()
    {
        Vector3 at = Self.Body.GlobalPosition;
        using var query = PhysicsRayQueryParameters3D.Create(at, at + Vector3.Down * 30f, Striker.WorldMask, new Godot.Collections.Array<Rid> { Self.Body.GetRid() });
        using var hit = Self.Body.GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0 ? 30f : at.Y - hit["position"].AsVector3().Y;
    }

    // Someone on the floor within a step, ahead
    private Combatant Downed()
    {
        foreach (var foe in Host.Foes(2.4f))
        {
            if (foe.Floored <= 0.15f || foe.HeldBy != null) continue;
            Vector3 middle = foe.Body.GlobalPosition + (foe.FaceDown ? foe.Facing : -foe.Facing) * 0.75f;
            if (CombatRules.InReach(Self.Body.GlobalPosition, Self.Facing, 1.6f, 2.6f, middle, foe.Radius)) return foe;
        }
        return null;
    }

    // True when a button did something out of the ordinary
    private bool Special()
    {
        if (High)
        {
            if (!Pressed("grap_charge")) return false;
            (_elbow, _from) = (true, Self.Body.GlobalPosition.Y);
            Performed?.Invoke("elbow_drop", 2f);
            return true;
        }
        if (_dodged > 0f && Pressed("grap_grab"))
        {
            _dodged = 0f;
            Striker.Begin(RockBottom with { OnHit = v => { if (Seize(v)) Start(HoldMove.RockBottom, "grap_grab", 15f); } });
            return true;
        }
        if (Host.Running && Self.Body.IsOnFloor())
        {
            if (Pressed("grap_palm")) { if (Self.Spend(10f)) Do(Clothesline with { OnHit = v => Fell(v, 1.5f) }, "clothesline"); return true; }
            if (Pressed("grap_grab")) { if (Self.Spend(TackleCost)) Do(RunningTackle with { OnHit = v => { if (Seize(v)) Hold.Begin(HoldMove.Tackle); } }, "tackle"); return true; }
            if (Pressed("grap_charge"))
            {
                if (!Self.Spend(18f)) return true;
                Host.Motor.TryDodgeStep(Host.Aim, 3f, 0.24f);
                Do(Dropkick with { OnHit = v => Fell(v, 1.6f) }, "dropkick");
                return true;
            }
        }
        if (Downed() is { } down && Pressed("grap_grab"))
        {
            if (AimedPart == BodyPart.Ankles) Seize(down, BodyPart.Ankles);
            else if (Hold.Mount(down)) Carry();
            return true;
        }
        if (Pressed("grap_taunt")) { Taunt(); return true; }
        return false;
    }

    private void Do(Strike strike, string clip)
    {
        Striker.Begin(strike);
        Performed?.Invoke(clip, Striker.Current.WindUp + Striker.Current.Recover);
    }

    private static void Fell(Combatant foe, float seconds) => (foe.Floored, foe.FaceDown) = (Mathf.Max(foe.Floored, seconds), false);

    // Elbow first onto whoever is nearest below, harder from higher up
    private void Dropping(float dt)
    {
        Host.StayInCombat();
        Combatant under = null;
        float best = 3.5f;
        Vector3 Flat(Combatant foe) => (foe.Body.GlobalPosition + (foe.Floored > 0f ? -foe.Facing * 0.75f : Vector3.Zero) - Self.Body.GlobalPosition) with { Y = 0f };
        foreach (var foe in Host.Foes(30f)) if (Flat(foe).Length() < best) (under, best) = (foe, Flat(foe).Length());
        if (!Self.Body.IsOnFloor() && Host.KitHasButtons)
        {
            if (under == null) return;
            Self.Body.Velocity = Self.Body.Velocity with { X = 0f, Z = 0f };
            Self.Body.MoveAndCollide(Flat(under).LimitLength(5f * dt));
            return;
        }
        _elbow = false;
        Performed?.Invoke("elbow_land", 0.7f);
        Host.Recover(0.7f);
        float fall = _from - Self.Body.GlobalPosition.Y;
        foreach (var foe in Host.Foes(3f))
        {
            if (Flat(foe).Length() > 1.5f) continue;
            foe.Take(new HitInfo { Source = Self, Direction = Self.Facing, Damage = Mathf.Round(Mathf.Min(26f + 6f * Mathf.Max(0f, fall - HighEnough), 50f) * Self.Stats.ThrowPower), Stun = 1.2f, Unblockable = true });
            Fell(foe, 1.8f);
            Slammed?.Invoke(foe);
        }
    }

    // Everyone in earshot loses their composure, and the beaten give up
    private void Taunt()
    {
        if (!Ready("taunt")) { Host.Say(Wait("Taunt", "taunt")); return; }
        Cool("taunt", 6f);
        Performed?.Invoke("taunt", 1.1f);
        Host.Recover(0.8f);
        foreach (var foe in Host.Foes(TauntRange))
        {
            if (Self.Cows(foe)) { foe.Yielded = 8f; foe.Guarding = false; }
            else foe.Exposed = Mathf.Max(foe.Exposed, 0.25f * Self.Stats.Charisma);
        }
    }
}
