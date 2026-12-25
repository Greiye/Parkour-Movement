using System.Linq;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// The class whose own weapon is the sword. The blade is the guard: put it in the way, or move it into the cut, and the moment after belongs to
// the Duelist. Steering, cutting, parrying and breaking a bind are the sword's own and any class has them. The rest is here, one move to a section.
public class DuelistKit : ClassKit
{
    // The same for every Duelist, enemies too. The pause menu moves these
    public sealed class DuelistRules
    {
        public float BladeSpeed { get; set; } = 1.25f;      // how fast it follows the stick, times anyone else's
        public float ParryTime { get; set; } = 0.12f;       // seconds after the blade stops that it still parries
        public float RiposteTime { get; set; } = 0.9f;      // seconds
        public float RiposteDamage { get; set; } = 1.8f;    // times a cut's
        public float LungeReach { get; set; } = 2.6f;       // metres of the step
        public bool Disarms { get; set; } = true;           // a beat against someone open takes the weapon
    }
    public static DuelistRules Rules { get; set; } = new();

    public override ClassDefinition Definition { get; } = new("Duelist", 11, 1f, MoveSet.Climbing | MoveSet.Parkour, [], 100f)
    {
        Shirt = new(1f, 0.42f, 0.4f),
        LearnsKind = new() { [WeaponFamiliarity.Sword] = 2.5f },       // nobody learns the sword faster
    };

    public override KitAction[] Actions { get; } =
    [
        new("duel_steer", PadSlot.LT), new("duel_cut", PadSlot.X), new("duel_lunge", PadSlot.Y), new("duel_beat", PadSlot.B),
        new("duel_step", PadSlot.RB), new("duel_feint", PadSlot.LB), new("duel_riposte", PadSlot.RT),
    ];

    public override bool Fences => true;
    public override bool TriggersInMotion => true;
    public override PadSlot? Counter => Riposting ? PadSlot.RT : null;
    public override string WeaponInHand => Armed ? Blade.Item.Id : WeaponFamiliarity.Unarmed;
    public override KitPose Pose => Self.Parrying > 0f ? new(KitPoseKind.Guard) : default;

    private Sword Blade => Host.Sword;
    private bool Armed => Blade.Drawn;
    private bool InMotion => !Host.Motor.FreeToAct && !Host.Motor.IsDashing;

    public override string Label(PadSlot slot) => (slot, Armed || !Host.InCombat) switch
    {
        (PadSlot.LT, _) when InMotion => DeflectLabel,
        (PadSlot.RT, _) when InMotion => SlashLabel,
        (PadSlot.LT, true) => "Steer the blade (hold)",
        (PadSlot.X, true) => "Swing",
        (PadSlot.Y, true) => "Lunge",
        (PadSlot.B, true) => BeatLabel,
        (PadSlot.LB, true) => "Feint",
        (PadSlot.RT, true) => RiposteLabel,
        (PadSlot.RB, _) => "Step",
        (PadSlot.LT, _) => "Hand parry",
        (PadSlot.X, _) => "Punch",
        (PadSlot.Y, _) => "Front kick",
        (PadSlot.B, _) => "Take their weapon",
        (PadSlot.LB, _) => "",
        (PadSlot.RT, _) => Host.SwordGone > 0f ? $"Sword back in {Host.SwordGone:0} s" : "Draw the sword",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, sword drawn", (PadSlot.LT, "Steer the blade (hold): block, or parry by moving into the cut. In a parkour move: deflect"), (PadSlot.X, "Swing from where the blade is. In the middle: thrust"),
            (PadSlot.Y, "Lunge"), (PadSlot.B, "Beat their blade aside. On someone open: disarm. Blades bound: disarm or shove free"), (PadSlot.RB, "Step toward the stick"),
            (PadSlot.LB, "Feint: shows a cut, then the blade is on the other side"), (PadSlot.RT, "Step-in cut. After a block, a parry or a beat: riposte. In a parkour move: running slash")),
        PadLayer.Of("Bare", "sword put away or knocked away", (PadSlot.LT, "Hand parry"), (PadSlot.X, "Punch"), (PadSlot.Y, "Front kick"), (PadSlot.B, "Take their weapon, when they are open"), (PadSlot.RT, "Draw the sword")),
        PadLayer.Of("Now", "when it comes up", (PadSlot.LB, "Just parried: disarm. Someone down: point at the throat, and they give up")),
    ];
    public override Strike FinishingBlow { get; } = new(2.4f, 1.6f, 25f, 0.22f, 0.45f) { Blade = true, Weapon = WeaponFamiliarity.Sword };
    public override ContextMove ContextFor(Situation now, Combatant foe) => now switch
    {
        Situation.Parried when ClassController.HasWeapon(foe) => new("Disarm", () => { if (!Self.Spend(8f)) return; Host.Disarm(foe); Host.Recover(0.3f); Host.Sound("ring", Host.Chest, -3f, 1.2f); }),
        Situation.Downed when Armed && foe is { IsPlayer: false, Yielded: <= 0f } => new("Point at the throat", () => AtTheThroat(foe)),
        _ => null,
    };

    // Whoever looks up at that doesn't get up to fight
    private void AtTheThroat(Combatant foe)
    {
        Host.Spare(foe);
        Host.Sound("ring", Host.Chest, -6f, 0.9f);
    }

    public override string SheetNote => "Stop a cut with the blade, then RT. Beat twice to disarm.";
    public override string Status => (Armed ? "Sword" : Host.SwordGone > 0f ? $"Sword back in {Host.SwordGone:0.0} s" : "Bare hands") + (Riposting ? "   RIPOSTE" : "");

    // --- the blade in this class's hands
    private (float Quickness, float ParryTime, float Thickness, float HiltReach, float CatchTime) _was;

    public override void Equip()
    {
        _was = (Blade.Quickness, Blade.ParryTime, Blade.Thickness, Blade.HiltReach, Blade.CatchTime);
        (Blade.Thickness, Blade.HiltReach, Blade.CatchTime) = (_was.Thickness * 1.3f, _was.HiltReach * 1.4f, _was.CatchTime * 1.4f);
        Blade.Met += OnMet;
        Blade.Cut += OnCut;
        Self.Struck += OnStruck;
        Self.Parried += OnParried;
    }

    public override void Unequip()
    {
        (Blade.Quickness, Blade.ParryTime, Blade.Thickness, Blade.HiltReach, Blade.CatchTime) = _was;
        Blade.Met -= OnMet;
        Blade.Cut -= OnCut;
        Self.Struck -= OnStruck;
        Self.Parried -= OnParried;
    }

    public override void Exit() => _riposte = 0f;

    private void OnMet(BladeMeeting kind, bool mine, Vector3 at) { if (mine ? kind == BladeMeeting.Beat : kind is BladeMeeting.Parry or BladeMeeting.Block) OpenRiposte(); }
    private void OnCut(Combatant foe, HitResult result, float damage) { if (Blade.Work == Beating && result != HitResult.Evaded) OpenRiposte(); }
    private void OnStruck(HitInfo hit, HitResult result, float damage) { if (result == HitResult.Blocked && Armed) OpenRiposte(); }
    private void OnParried(HitInfo hit) => OpenRiposte();

    protected override string WhyNot(string action) => action switch
    {
        _ when Armed && Blade.Other != null => "The blades are bound",
        "duel_lunge" when Armed => Wait("Lunge", "lunge"),
        "duel_feint" when !Armed => "No sword in hand to feint with",
        "duel_beat" when !Armed => SnatchWhy,
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        (Blade.Quickness, Blade.ParryTime) = (_was.Quickness * Rules.BladeSpeed, Rules.ParryTime);
        _riposte = Mathf.Max(0f, _riposte - dt);
        // Among other classes' skills the first press gets the sword out, and is still there for it a frame later
        if (Mix != null && !Armed && !Leads && Host.SwordGone <= 0f && (Waits("duel_steer") || Waits("duel_cut") || Waits("duel_lunge") || Waits("duel_beat") || Waits("duel_feint") || Waits("duel_riposte")))
        {
            Mix.Acted(this);
            return;
        }

        if (Host.CanActMoving)
        {
            if (Pressed("duel_steer")) Deflect();
            else if (Pressed("duel_riposte")) RunningSlash();
            return;
        }
        if (Step(wishDir)) return;
        if (!Armed) { if (Host.CanAct) BareHands(); return; }
        if (Blade.CanFeint && Pressed("duel_feint")) { Feint(); return; }
        if (!Blade.CanCut) return;
        if (Mix != null && Pressed("duel_cut")) { Host.StayInCombat(); Blade.Swing(); return; }
        if (Pressed("duel_riposte")) Riposte();
        else if (Ready("lunge") && Pressed("duel_lunge")) Lunge();
        else if (Pressed("duel_beat")) Beat();
    }

    // Toward someone near enough, stopping where the blade reaches them, or straight ahead when nobody is
    private void Advance(float reach)
    {
        var foe = Ahead(reach + BladeReach + 0.4f, 50f);
        Vector3 to = foe != null ? (foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f } : Host.Aim * (reach + BladeReach);
        float far = Mathf.Min(to.Length() - BladeReach, reach);
        if (far > 0.25f) Host.Motor.TryDodgeStep(to.Normalized(), far, Mathf.Max(Blade.CutsIn, 0.16f));     // there as the blade is
        Host.StayInCombat();
    }
    private const float BladeReach = 1.25f;

    // --- Lunge: a thrust with the whole body behind it
    private static readonly SwordWork Lunging = new() { Damage = 1.6f, Knockback = 1.4f, Stamina = 12f };
    private const float LungeWait = 0.8f;

    private void Lunge()
    {
        if (!Blade.Do(Vector2.Zero, Lunging)) return;
        Cool("lunge", LungeWait);
        Advance(Rules.LungeReach);
    }

    // --- Beat: the flat of the blade against theirs. It hardly cuts, but they are open after it, and already open they lose the weapon
    private static readonly SwordWork Beating = new() { Damage = 0.35f, Pace = 0.75f, Knockback = 0.4f, Stamina = 8f, Poise = 10f, Beats = true };
    private string BeatLabel => Rules.Disarms && Host.InCombat && Ahead(2f, 50f) is { } foe && Sword.IsOpen(foe) && (foe.Armed || foe.Sword is { Drawn: true }) ? "Disarm" : "Beat";

    private void Beat() { Blade.Disarms = Rules.Disarms; Blade.Do(Blade.Side, Beating); Host.StayInCombat(); }

    // --- Feint
    private void Feint() { Blade.Feint(); Host.StayInCombat(); }

    // --- Riposte: at once from the side they left open. Without an opening it is a step in and a plain cut
    private static readonly SwordWork StepIn = new() { Pace = 0.9f, Stamina = 8f };
    private float _riposte;
    private bool Riposting => _riposte > 0f;
    private string RiposteLabel => Riposting ? "Riposte" : "Step-in cut";
    private void OpenRiposte() => _riposte = Rules.RiposteTime;

    private void Riposte()
    {
        if (Riposting)
        {
            if (!Blade.Do(OpenSide(Ahead(3f, 60f)), new() { Damage = Rules.RiposteDamage, Pace = 0.55f, Stamina = 3f, Poise = 22f })) return;
            _riposte = 0f;
            CombatFx.Burst(Self.Body.GetParent(), Host.Chest + Self.Facing * 0.6f, CombatFx.Gold, 14, 3f, 0.07f);
        }
        else if (!Blade.Do(Blade.Side, StepIn)) return;
        Advance(1.2f);
    }

    private Vector2 OpenSide(Combatant foe)
        => foe?.Sword is { Drawn: true } theirs && (theirs.Steering || theirs.IsBusy) ? SwordDrill.AllSides.MaxBy(s => s.DistanceTo(new(-theirs.Spot.X, theirs.Spot.Y))) : Blade.Side;

    // --- Step: on the feet, so the blade stays up
    private bool Step(Vector3 wishDir) => Dodge("duel_step", wishDir, DodgeRules.Fence, 0.15f);

    // --- Deflect: LT in the middle of a parkour move
    private const float DeflectTime = 0.35f;
    private static string DeflectLabel => "Deflect";

    private void Deflect()
    {
        if (!Self.Spend(6f)) return;
        Self.Parrying = DeflectTime;
        Host.Sound("swing", Host.Chest, -10f, 1.5f);
        Host.StayInCombat();
    }

    // --- Running slash: RT in the middle of a parkour move, harder the faster it goes. A kick without the sword
    private static readonly Strike Slashing = new(2f, 2.6f, 14f, 0.09f, 0.25f) { Poise = 14f, Knockback = 3f, Blade = true, Moving = true, Weapon = WeaponFamiliarity.Sword, Xp = 15f };
    private static readonly Strike Kicking = new(1.8f, 1.6f, 11f, 0.12f, 0.25f) { Poise = 14f, Knockback = 5f, Moving = true, Weapon = WeaponFamiliarity.Unarmed, Clip = "flying_kick" };
    private string SlashLabel => Armed || !Host.InCombat ? "Running slash" : "Flying kick";

    private void RunningSlash()
    {
        if (!Self.Spend(10f)) return;
        var strike = Armed ? Slashing : Kicking;
        Striker.Begin(strike with { Damage = strike.Damage * Mathf.Clamp(Speed / 8f, 0.75f, 1.5f) });
        Host.StayInCombat();
    }

    // --- without the sword
    private static readonly Strike
        Punch = new(1.3f, 1.4f, 7f, 0.07f, 0.16f) { Poise = 6f, Weapon = WeaponFamiliarity.Unarmed },
        FrontKick = new(1.8f, 1.2f, 10f, 0.17f, 0.3f) { Poise = 12f, Knockback = 6f, Weapon = WeaponFamiliarity.Unarmed, Clip = "front_kick" };
    private const float HandParry = 0.18f;
    private Combatant Snatchable => Host.Foes(1.7f).FirstOrDefault(f => f.Armed && Sword.IsOpen(f));
    private string SnatchWhy => Host.Foes(1.7f).Any(f => f.Armed) ? "They aren't open. Parry first" : "Nobody near has a weapon to take";

    private void BareHands()
    {
        if (Pressed("duel_steer")) { if (Self.Spend(6f)) { Self.Parrying = HandParry; Host.Sound("swing", Host.Chest, -14f, 1.8f); Host.StayInCombat(); } }
        else if (Pressed("duel_cut")) { if (Self.Spend(4f)) Striker.Begin(Punch); }
        else if (Pressed("duel_lunge")) { if (Self.Spend(10f)) Striker.Begin(FrontKick); }
        else if (Snatchable is { } foe && Pressed("duel_beat")) Snatch(foe);
        else if (Pressed("duel_riposte")) { if (Host.SwordGone > 0f) Host.Say($"Sword back in {Host.SwordGone:0.0} s"); else if (!Host.SwordOut) Host.ToggleSword(); }
    }

    private void Snatch(Combatant foe)
    {
        Host.TakeWeapon(foe);
        Host.Recover(0.3f);
        Host.Sound("ring", Host.Chest, -3f, 1.2f);
    }
}
