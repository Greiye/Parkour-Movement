using System;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Fights with whatever is around. A bottle, a chair or a barrel is picked up, swung, smashed, hidden behind and thrown.
// Bare-handed it is the walls, the tables and other people: everything it does sends someone into something.
public partial class BrawlerKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Brawler", 9, 1f, MoveSet.Climbing | MoveSet.Parkour, [], 120f, 1.2f)
        { Shirt = new(0.24f, 0.3f, 0.03f), Learns = new() { [WeaponFamily.Unarmed] = 1.5f } };

    public override KitAction[] Actions { get; } =
    [
        new("brawl_swing", PadSlot.X), new("brawl_haymaker", PadSlot.Y), new("brawl_boot", PadSlot.B), new("brawl_dodge", PadSlot.RB),
        new("brawl_grab", PadSlot.LB), new("brawl_guard", PadSlot.LT), new("brawl_rush", PadSlot.RT),
    ];

    private const string Fists = WeaponFamiliarity.Unarmed;
    private static readonly Strike
        Swing = new(1.45f, 2.3f, 8f, 0.12f, 0.2f) { Poise = 9f, Knockback = 1f, Weapon = Fists },      // wide enough for two of them
        Haymaker = new(1.6f, 1.7f, 20f, 0.36f, 0.42f) { Poise = 32f, Knockback = 4f, Weapon = Fists, Xp = 16f },
        Boot = new(1.9f, 1.2f, 11f, 0.18f, 0.32f) { Poise = 14f, Knockback = 10f, Weapon = Fists, Clip = "front_kick" },
        Scruff = new(1.35f, 1.4f, 2f, 0.12f, 0.35f) { Knockback = 0f, Unblockable = true, Left = true },
        Headbutt = new(1.6f, 7f, 12f, 0.14f, 0.24f) { Poise = 18f, Knockback = 0f, Unblockable = true, Weapon = Fists, Clip = "headbutt", On = [BodyZone.Head] },
        Knee = new(1.6f, 7f, 13f, 0.14f, 0.24f) { Poise = 16f, Knockback = 0f, Unblockable = true, Weapon = Fists, Clip = "knee_strike" },
        OffWall = new(1.7f, 1.8f, 22f, 0.2f, 0.3f) { Poise = 34f, Knockback = 8f, Moving = true, Weapon = Fists, Xp = 16f },
        Tackle = new(1.6f, 1.8f, 13f, 0.2f, 0.45f) { Poise = 20f, Knockback = 4f, Floor = 1.3f, Moving = true, Weapon = Fists, Clip = "tackle" };

    private const float StringTime = 0.8f, WallNear = 1.3f, RushTime = 0.55f, RushFar = 5f, Flying = 0.5f;

    private readonly Hold _hold = new();
    public override Hold Hold => _hold;
    private bool Holding => _hold.Victim != null;
    private PropHands Props => Host?.Props;
    private Prop Armed => Props?.Held;
    public override bool UsesProps => true;
    public override bool HandsFull => Holding || Armed != null;
    public override bool BlocksJump => Holding;
    public override bool TriggersInMotion => true;
    public override string WeaponInHand => Fists;
    public override float MoveScale => !Holding ? 1f : _hold.IsBusy ? 0f : 0.6f;

    private int _swings;                // in this string so far
    private float _stringLeft, _rush, _sent;
    private Vector3 _rushWay, _sentWay;
    private Combatant _caught, _booted;

    private bool InMotion => !Host.Motor.FreeToAct || !Self.Body.IsOnFloor();
    private bool Hanging => Host.Motor.IsOnLedge;

    public override string Label(PadSlot slot) => Armed is { } prop && ArmedLabel(slot, prop) is { } text ? text : (slot, Holding) switch
    {
        (PadSlot.X, true) => "Headbutt",
        (PadSlot.Y, true) => _hold.CanSmash ? "Face smash" : "Knee",
        (PadSlot.B, true) => "Boot them off",
        (PadSlot.RB, true) => "Throw",
        (PadSlot.LB, true) => "Let go",
        (PadSlot.RT, true) => "Bum's rush",
        (_, true) => "",
        (PadSlot.X, _) => "Wild swing",
        (PadSlot.Y, _) => WallBehind(out _) ? "Off the wall" : "Haymaker",
        (PadSlot.B, _) => "Boot",
        (PadSlot.RB, _) => "Dodge roll",
        (PadSlot.LB, _) => InReach() is { } near ? $"Pick up {near.Kind.Name}" : "Grab: scruff",
        (PadSlot.LT, _) => Hanging ? "Pull them off" : InMotion ? "Flying boot" : "Guard (hold)",
        (PadSlot.RT, _) => Hanging ? "Pull them off" : InMotion && Props?.Near is { } near ? $"Snatch {near.Kind.Name}" : InMotion ? "Diving tackle" : "Shoulder rush",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Wild swing"), (PadSlot.Y, "Haymaker. Back to a wall: off the wall"), (PadSlot.B, "Boot, into a wall or a person"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "Grab: scruff. By a prop: pick it up"), (PadSlot.LT, "Guard (hold)"), (PadSlot.RT, "Shoulder rush, into a wall")),
        PadLayer.Of("Motion", "in a parkour move", (PadSlot.LT, "Flying boot. From a ledge: pull them off"), (PadSlot.RT, "Diving tackle. By a prop: snatch it. From a ledge: pull them off")),
        PadLayer.Of("Armed", "a prop in the hands", (PadSlot.X, "Swing it"), (PadSlot.Y, "Smash it over them. A heavy one: slam it down"), (PadSlot.B, "Boot"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "Put down"), (PadSlot.LT, "Hide behind it (hold)"), (PadSlot.RT, "Throw it, also in a parkour move")),
        PadLayer.Of("Holding", "someone by the scruff", (PadSlot.X, "Headbutt"), (PadSlot.Y, "Face smash, at a table, rail, car or wall. Knee, away from them"), (PadSlot.B, "Boot them off"),
            (PadSlot.RB, "Throw"), (PadSlot.LB, "Let go"), (PadSlot.RT, "Bum's rush, head first")),
    ];
    public override string SheetNote => "Two swings and then the haymaker lands it much sooner. Swinging and rushing don't stop for light blows.";

    public override string Status => Holding ? $"Holding {_hold.HeldFor:0.0}/{_hold.LongestHold:0} s" : Armed is { } prop ? $"{prop.Kind.Name}: {Mathf.CeilToInt(prop.Health / prop.Kind.Health * 100f)}% whole" : $"String XXY: {new string('X', _swings)}{(WallBehind(out _) ? "   WALL BEHIND" : "")}";

    public override void Equip()
    {
        _hold.Fighter = Self;
        _hold.Released += Host.ApplyMoves;
        Host.AddChild(_hold);
        Self.Screen = Hidden;
    }

    public override void Unequip()
    {
        _hold.Released -= Host.ApplyMoves;
        _hold.QueueFree();
        Host.RemoveChild(_hold);
        (Self.Armour, Self.Screen) = (0f, null);
    }

    public override void Exit()
    {
        _hold.Release();
        (_swings, _stringLeft, _rush, _sent, _caught, _booted) = (0, 0f, 0f, 0f, null, null);
        (Self.Armour, Self.Guarding) = (0f, false);
        if (Props != null) Props.Raised = false;
    }

    public override void Tick(float dt, Vector3 wishDir)
    {
        _hold.EscapeTime = Host.EscapeTime;
        if (_stringLeft > 0f && (_stringLeft -= dt) <= 0f) _swings = 0;
        Self.Armour = _rush > 0f || Striker is { IsBusy: true, HasLanded: false } ? 12f : 0f;
        Follow(dt);
        if (Holding) { WhileHolding(wishDir); return; }
        if (_rush > 0f) { Rushing(dt); return; }
        if (Dodge("brawl_dodge", wishDir, d => Host.Motor.TryDodgeRoll(d, 3.5f), 0.24f)) return;
        if (Armed != null) { WhileArmed(); return; }
        if (InMotion && CanActAnywhere)
        {
            if (!Hanging && Props?.Near is { } near && Pressed("brawl_rush")) { PickUp(near); return; }
            bool boot = Pressed("brawl_guard");
            if (boot || Pressed("brawl_rush")) { if (Hanging) PullOff(); else if (boot) FlyingBoot(); else DivingTackle(); return; }
        }
        Self.Guarding = Held("brawl_guard") && Host.CanAct && !InMotion;
        if (!Host.CanAct || Self.Guarding) return;

        if (Pressed("brawl_swing")) WildSwing();
        else if (Pressed("brawl_haymaker")) { if (WallBehind(out var off)) OffTheWall(off); else ThrowHaymaker(); }
        else if (Pressed("brawl_boot")) KickAway();
        else if (Pressed("brawl_grab")) { if (InReach() is { } prop) PickUp(prop); else GrabScruff(); }
        else if (Pressed("brawl_rush")) StartRush();
    }

    // Every move below stands alone: it checks and pays for itself, so it can be handed to any class.
    // What they share: the string (swing, haymaker), Send (boot, rush, off the wall) the Hold (everything done to
    // someone held) and PropHands (everything done with a prop).

    private void WildSwing()
    {
        if (!Self.Spend(5f)) return;
        Striker.Begin(Swing with { Left = _swings % 2 == 0 });
        (_swings, _stringLeft) = (Mathf.Min(_swings + 1, 2), StringTime);
    }

    private void ThrowHaymaker()
    {
        if (!Self.Spend(12f)) return;
        Striker.Begin(_swings >= 2 ? Haymaker with { WindUp = 0.2f, Damage = 23f } : Haymaker);
        _swings = 0;
    }

    private void KickAway() { if (Self.Spend(9f)) Striker.Begin(Boot with { OnHit = Send }); }

    private void GrabScruff() => Striker.Begin(Scruff with { OnHit = Seize });

    // With a prop. It wears with every blow that it lands or stops, until it breaks

    // A person right in front goes first
    private Prop InReach() => Props?.Near is { } near && Striker.Reached(Scruff).Count == 0 ? near : null;

    private string ArmedLabel(PadSlot slot, Prop prop) => slot switch
    {
        PadSlot.X => prop.Kind.Heavy ? "" : $"Swing {prop.Kind.Name}",
        PadSlot.Y => prop.Kind.Heavy ? "Slam down" : "Smash over them",
        PadSlot.LB => "Put down",
        PadSlot.LT when !InMotion => $"Hide behind {prop.Kind.Name}",
        PadSlot.RT => $"Throw {prop.Kind.Name}",
        _ => null,
    };

    private void WhileArmed()
    {
        bool heavy = Armed.Kind.Heavy;
        if (InMotion && CanActAnywhere)
        {
            if (Pressed("brawl_rush")) ThrowProp();
            else if (Pressed("brawl_guard")) FlyingBoot();
            return;
        }
        Self.Guarding = Props.Raised = Held("brawl_guard") && Host.CanAct;
        if (!Host.CanAct || Props.IsThrowing) return;
        if (Pressed("brawl_rush")) ThrowProp();         // out from behind it too
        else if (Self.Guarding) return;
        else if (Pressed("brawl_grab")) Props.PutDown();
        else if (Pressed("brawl_haymaker")) { if (heavy) SlamProp(); else SmashProp(); }
        else if (!heavy && Pressed("brawl_swing")) SwingProp();
        else if (Pressed("brawl_boot")) KickAway();
    }

    private void PickUp(Prop prop)
    {
        var motor = Host.Motor;
        if (!Props.Take(prop) || !motor.IsSliding) return;
        motor.Launch((Self.Body.Velocity with { Y = 0f }) * 0.8f + Vector3.Up * 2f);     // up with it, or it would be dropped lying down
        motor.TryStand();
    }
    private void SwingProp() { if (Self.Stamina >= 5f && Props.Swing()) Self.Spend(5f); }
    private void SmashProp() { if (Self.Stamina >= 12f && Props.Swing(over: true)) Self.Spend(12f); }
    private void ThrowProp() { if (Self.Stamina >= 9f && Props.Throw()) Self.Spend(9f); }
    private void SlamProp() { if (Self.Stamina >= 12f && Props.Throw(Self.Body.GlobalPosition + Self.Facing * 1.2f)) Self.Spend(12f); }

    // Whatever it stops, it takes itself
    private bool Hidden(HitInfo hit)
    {
        if (!Self.Guarding || Armed is not { } prop) return false;
        prop.Wear(hit.Damage, hit.Direction * 3f);
        Host.Sound("clang", Area.Middle(Self), -6f, 0.6f);
        return true;
    }

    // Boots, throws and rushes: what someone is sent into hurts more than the boot did

    private void Send(Combatant foe) => (_booted, _sent, _sentWay) = (foe, Flying, ((foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f }).Normalized());

    private void Follow(float dt)
    {
        if (_sent <= 0f) return;
        _sent -= dt;
        if (!GodotObject.IsInstanceValid(_booted) || !_booted.IsAlive) { _sent = 0f; return; }
        if (Meets(_booted, _sentWay)) _sent = 0f;
    }

    // Something solid, or somebody else, right in front of a body on its way there
    private bool Meets(Combatant foe, Vector3 way)
    {
        using var touch = new KinematicCollision3D();
        // The whole body, not a ray from its middle: a table's top is thin and under it
        if (foe.Body.TestMove(foe.Body.GlobalTransform.Translated(Vector3.Up * 0.2f), way * 0.35f, touch) && Mathf.Abs(touch.GetNormal().Y) < 0.6f && touch.GetCollider() is var what and not CharacterBody3D)
        {
            ParkourClasses.Prop.Rammed(what, 70f, touch.GetPosition(), way);     // enough for a table
            Crash(foe, way, 14f, 1.3f);
            return true;
        }
        foreach (var other in Host.Foes(9f))
        {
            Vector3 to = (other.Body.GlobalPosition - foe.Body.GlobalPosition) with { Y = 0f };
            if (other == foe || other.HeldBy != null || to.Length() > foe.Radius + other.Radius + 0.3f || to.Dot(way) <= 0f) continue;
            Crash(other, way, 7f, 0.9f);
            Crash(foe, way, 7f, 0f);
            return true;
        }
        return false;
    }

    private void Crash(Combatant foe, Vector3 way, float damage, float floor)
    {
        Vector3 at = Area.Middle(foe);
        foe.Take(new HitInfo { Source = Self, Direction = way, Damage = Mathf.Round(damage * Self.Stats.ThrowPower), Poise = 25f, Stun = 0.7f, Floor = floor, Unblockable = true, On = Wounds.All });
        CombatFx.Burst(Self.Body.GetParent(), at + way * 0.3f, CombatFx.Stone, 18, 3f, 0.08f, -way);
        Host.Sound("slam", at, 0f, 1.1f);
    }

    // Head down and forward. Whoever is caught goes along, as far as the wall
    private void StartRush()
    {
        if (!Self.Spend(16f) || !Host.Motor.TryDodgeStep(Self.Facing, RushFar, RushTime)) return;
        (_rush, _rushWay, _caught) = (RushTime, Self.Facing, null);
        Striker.Begin(new Strike(0f, 0f, 0f, RushTime, 0.2f) { Clip = "shoulder_rush", Whole = true });     // only the look of it. Rushing decides who it hits
    }

    private void Rushing(float dt)
    {
        _rush -= dt;
        if (!Host.KitHasButtons || Self.Stunned > 0f) { _rush = 0f; return; }
        Vector3 here = Self.Body.GlobalPosition;
        if (_caught == null)
        {
            foreach (var foe in Host.Foes(1.8f))
                if (CombatRules.InReach(here, _rushWay, 1.1f, 1.6f, foe.Body.GlobalPosition, foe.Radius))
                {
                    if (foe.Take(new HitInfo { Source = Self, Direction = _rushWay, Damage = 6f, Poise = 12f, Stun = 0.5f, Unblockable = true }) == HitResult.Hit) _caught = foe;
                    Host.Sound("punch", Area.Middle(foe));
                    break;
                }
        }
        else if (!GodotObject.IsInstanceValid(_caught) || !_caught.IsAlive) _caught = null;
        else
        {
            _caught.Stunned = Mathf.Max(_caught.Stunned, 0.2f);
            _caught.Shove(_rushWay, RushFar / RushTime * 1.1f * _caught.Weight);
            if (Meets(_caught, _rushWay)) { StopRush(0.25f); return; }
        }
        if (_rush > 0f) return;
        if (_caught != null) { _caught.Unbalance(20f, 0.4f); _caught.Shove(_rushWay, 7f); Send(_caught); }
        StopRush(0.15f);
    }

    private void StopRush(float recover) { (_rush, _caught) = (0f, null); Host.Recover(recover); }

    // Walls

    private bool WallBehind(out Vector3 off)
    {
        off = default;
        if (Host == null || !Self.Body.IsOnFloor()) return false;
        Vector3 from = Host.Chest;
        if (!Area.Ray(Self, from, from - Self.Facing * WallNear, out _, out var normal, out _) || Mathf.Abs(normal.Y) > 0.4f) return false;
        off = normal;
        return true;
    }

    // One foot on it, and off it fist first
    private void OffTheWall(Vector3 off)
    {
        if (!Self.Spend(14f)) return;
        var foe = Ahead(5f, 60f);
        float time = FlyAt(foe, 11f, 4f);
        CombatFx.Burst(Self.Body.GetParent(), Host.Chest - off * 0.6f + Vector3.Down * 0.5f, CombatFx.Stone, 10, 2f, 0.07f, off);
        Host.Sound("body_fall", Host.Chest, -6f, 1.4f);
        Striker.Begin(OffWall with { WindUp = time, Only = foe, Arc = foe != null ? 7f : OffWall.Arc, OnHit = Send });
    }

    // Out of a parkour move, at whoever is ahead

    private void FlyingBoot() => FlyInto(Boot with { Moving = true, Knockback = 11f, OnHit = Send });
    private void DivingTackle() => FlyInto(Tackle);

    private void FlyInto(Strike strike)
    {
        if (!Self.Spend(12f)) return;
        var foe = Ahead(5f, 60f);
        float time = FlyAt(foe, Mathf.Max(Speed, 9f), 4f);
        Host.Motor.TryStand();      // up from a slide
        Striker.Begin(strike with { WindUp = time, Only = foe, Arc = foe != null ? 7f : strike.Arc });
    }

    // Whoever stands at the edge above goes over it
    private void PullOff()
    {
        if (!Self.Spend(12f)) return;
        var motor = Host.Motor;
        Host.Recover(0.45f);
        Host.Sound("seize", motor.LedgePoint);
        Vector3 at = motor.LedgePoint - motor.LedgeNormal * 0.6f + Vector3.Up * 0.7f;
        Vector3 past = (motor.LedgeNormal + motor.LedgeNormal.Cross(Vector3.Up)).Normalized();     // out over the edge, beside whoever hangs there
        CombatFx.Burst(Self.Body.GetParent(), motor.LedgePoint + Vector3.Up * 0.1f, CombatFx.Stone, 8, 1.5f, 0.06f);
        Area.Hit(Self, at, 1.4f, new HitInfo { Damage = 6f, Poise = 12f, Stun = 1f, Knockback = 11f, Direction = past, Floor = 1.3f, Unblockable = true }, each: foe => Host.Sound("punch", Area.Middle(foe)));
    }

    // Somebody by the scruff

    private void Seize(Combatant foe)
    {
        if (!_hold.Take(foe, BodyPart.Head)) return;
        Striker.Cancel();
        Host.Motor.TryStand();
        Host.Motor.Moves = MoveSet.Movement;    // nobody climbs with a hand full of collar
    }

    private void WhileHolding(Vector3 wishDir)
    {
        Host.StayInCombat();
        Self.Guarding = false;
        if (!Host.KitHasButtons) { _hold.Release(); return; }
        if (_hold.IsBusy) { Host.Recover(_hold.Move == HoldMove.Ram ? 0.2f : 0.4f); return; }
        if (!Host.CanAct || _hold.HeldFor < 0.2f) return;
        if (Pressed("brawl_grab")) _hold.Release();
        else if (Pressed("brawl_swing")) HeadbuttHeld();
        else if (Pressed("brawl_haymaker")) { if (_hold.CanSmash) FaceSmash(); else KneeHeld(); }
        else if (Pressed("brawl_boot")) BootOff();
        else if (Pressed("brawl_dodge")) ThrowHeld(wishDir);
        else if (Pressed("brawl_rush")) BumsRush();
    }

    private void HeadbuttHeld() { if (Self.Spend(8f)) Striker.Begin(Headbutt with { Only = _hold.Victim, OnHit = _ => _hold.Jolt(1f) }); }
    private void FaceSmash() { if (Self.Spend(12f)) _hold.Smash(); }
    private void KneeHeld() { if (Self.Spend(12f)) Striker.Begin(Knee with { Only = _hold.Victim, OnHit = _ => _hold.Jolt(0.5f) }); }

    private void BootOff()
    {
        if (!Self.Spend(9f)) return;
        var foe = _hold.Victim;
        _hold.Release();
        Striker.Begin(Boot with { Only = foe, Arc = 7f, Unblockable = true, OnHit = Send });
    }

    private void ThrowHeld(Vector3 wishDir)
    {
        if (!Self.Spend(12f)) return;
        _hold.Throw(wishDir.LengthSquared() > 0.01f ? wishDir : Self.Facing);
        Host.Recover(0.35f);
    }

    private void BumsRush() { if (Self.Spend(15f) && Host.Motor.TryDodgeStep(Self.Facing, 3.5f, 0.4f)) _hold.Begin(HoldMove.Ram); }

    protected override string WhyNot(string action) => action switch
    {
        "brawl_guard" when Holding => "Both hands are busy",
        "brawl_swing" when Armed is { Kind.Heavy: true } heavy => $"The {heavy.Kind.Name} is too heavy to swing",
        _ => "",
    };
}
