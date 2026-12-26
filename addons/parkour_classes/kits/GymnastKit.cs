using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// A floor routine that hits. Every different move linked onto the last raises the score, whether it is a kick, a flip, a bar or a wall.
// Repeating one, stopping or being hurt lets it drop. Sticking a landing spends it all on whoever stands around.
public class GymnastKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Gymnast", 17, 1.05f, MoveSet.All, [], 80f, 0.85f) { Shirt = new(0.35f, 0.75f, 1f), Learns = new() { [WeaponFamily.Unarmed] = 1.3f } };

    public override KitAction[] Actions { get; } =
    [
        new("gym_cartwheel", PadSlot.X), new("gym_handspring", PadSlot.Y), new("gym_circles", PadSlot.B), new("gym_flip", PadSlot.RB),
        new("gym_stand", PadSlot.LB), new("gym_over", PadSlot.LT), new("gym_stick", PadSlot.RT),
    ];

    private const string Fists = WeaponFamiliarity.Unarmed;
    private const float Perfect = 10f, Linger = 2f, Drain = 1.4f, StickWindow = 0.3f, OverRange = 3.6f;
    private static readonly Color Sky = new(0.45f, 0.82f, 1f);
    private static readonly Strike
        TwoFeet = new(2.1f, 1.8f, 15f, 0.3f, 0.15f) { Poise = 22f, Knockback = 8f, Floor = 1.1f, Weapon = Fists, Moving = true, Whole = true },
        Circle = new(1.9f, 7f, 6f, 0.3f, 0.2f) { Poise = 12f, Knockback = 1f, Weapon = Fists, Clip = "leg_circles", On = Wounds.Legs },
        Heels = new(2f, 1.8f, 18f, 0.34f, 0.15f) { Poise = 24f, Knockback = 3f, Floor = 1f, Weapon = Fists, Moving = true, Whole = true };

    // The routine: what was linked, newest last, and what it is worth out of ten
    public float Score => Mathf.Max(0f, _score - Mathf.Max(0f, Now - _last - Linger) * Drain);
    public IReadOnlyList<string> Routine => _routine;
    public bool Sticking => _stick >= 0f;           // the next landing will be stuck
    public event Action<string> Linked;
    public event Action<float, bool> Stuck;         // the score spent, and whether it was timed

    private readonly List<string> _routine = [];
    private float _score, _last = -99f, _stick = -1f, _over, _wait;
    private bool _air, _straight, _twisted, _again;
    private Combatant _under;

    private ParkourMotor Motor => Host.Motor;
    private static float Now => Engine.GetPhysicsFrames() / (float)Engine.PhysicsTicksPerSecond;
    private float Flair => 1f + 0.05f * Score;

    public override bool TriggersInMotion => true;
    public override bool KeepsButtons => Motor.IsFlipping || Motor.IsHandstanding;
    internal protected override bool TakesOver(PadSlot slot) => base.TakesOver(slot) || (Motor.IsHandstanding && slot is PadSlot.X or PadSlot.Y or PadSlot.LB);
    protected override float Memory => Motor.IsFlipping || Striker.IsBusy ? 0.4f : 0.2f;        // a press in one move is for the next
    public override string WeaponInHand => Fists;
    public override string Status => $"Routine {Score:0.0}{(Sticking ? "   STICK IT" : "")}   {(Score > 0f ? string.Join(", ", _routine.TakeLast(3)) : "")}";

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => Motor.IsHandstanding ? "Heels down" : "Cartwheel kick",
        PadSlot.Y => Motor.IsHandstanding ? "Heels down" : "Handspring kick",
        PadSlot.B or PadSlot.RB or PadSlot.LT or PadSlot.RT when Motor.IsHandstanding => "",
        PadSlot.B => "Leg circles",
        PadSlot.RB => Motor.IsFlipping ? "Hold: straight, sideways twists" : "Flip dodge",
        PadSlot.LB => Motor.OnBack ? "Kip-up" : Motor.IsHandstanding ? "Come down" : "Handstand",
        PadSlot.LT => Ahead(OverRange, 50f) != null ? "Spring over" : "High flip",
        PadSlot.RT => "Stick the landing",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Cartwheel kick, toward the stick"), (PadSlot.Y, "Handspring kick: both feet"), (PadSlot.B, "Leg circles (hold to go on): trips"),
            (PadSlot.RB, "Flip dodge toward the stick. Hold for straight, sideways adds a twist"), (PadSlot.LB, "Handstand. On your back: kip-up"),
            (PadSlot.LT, "High flip. With someone ahead: spring over them, off their shoulders"), (PadSlot.RT, "Stick the landing: spends the routine")),
        PadLayer.Of("!", "in a handstand", (PadSlot.X, "Heels down on whoever is in front"), (PadSlot.LB, "Come down")),
        PadLayer.Of("Now", "when it comes up", (PadSlot.LB, "In a side aerial: tuck (hold). On a bar: flyaway kick")),
    ];
    private bool _tuck;
    public override Strike FinishingBlow { get; } = new(2f, 1.8f, 22f, 0.3f, 0.45f) { Clip = "round_kick", Weapon = Fists };
    public override ContextMove ContextFor(Situation now, Combatant foe) => now switch
    {
        Situation.SideAerial => new("Tuck (hold)", () => _tuck = true),
        Situation.Bar => new("Flyaway kick", () => { Link("Flyaway kick"); FlyWith(new Strike(2f, 1.8f, 17f * Flair, 0.2f, 0.25f) { Poise = 24f, Knockback = 8f, Floor = 1f, Weapon = Fists, Clip = "flying_kick" }, 12f, 10f, 6f); }),
        _ => null,
    };

    public override string SheetNote => $"Link different moves to raise the routine. Bars, walls, vaults and ledges count. Press {PadLayout.Name(PadSlot.RT, true)} just before you touch down for half as much again.";

    // Hurt limbs and tight places
    private string No => Motor.HurtLegs > 1 ? "Not on those legs" : Motor.HurtArms > 0 ? "Not on that arm" : "No room";
    protected override string WhyNot(string action) => action == "gym_over" && !Motor.FreeToAct ? "Only off your feet" : "";

    public override void Equip()
    {
        Self.Struck += OnStruck;
        Striker.Landed += OnLanded;
        Motor.FlipStarted += OnFlip;
        Motor.FlipEnded += OnFlipEnded;
        Motor.Fell += OnFell;
        Motor.RagdollStarted += Lose;
        foreach (var (add, _, how) in Elements) add(Motor, how(this));
    }

    public override void Unequip()
    {
        Self.Struck -= OnStruck;
        Striker.Landed -= OnLanded;
        Motor.FlipStarted -= OnFlip;
        Motor.FlipEnded -= OnFlipEnded;
        Motor.Fell -= OnFell;
        Motor.RagdollStarted -= Lose;
        foreach (var (_, remove, how) in Elements) remove(Motor, how(this));
        Motor.FlipHeld = Motor.StaysUp = false;
        Lose();
    }

    public override void Exit() { (_stick, _over, _under, _again) = (-1f, 0f, null, false); Motor.TuckHeld = _tuck = false; Motor.FlipHeld = Motor.StaysUp = false; }

    // What else in the motor is a move of the routine
    private Action _handstand, _bar, _giant, _wall, _vault, _ledge, _kick, _climb, _roll, _balance;
    private static readonly (Action<ParkourMotor, Action> Add, Action<ParkourMotor, Action> Remove, Func<GymnastKit, Action> How)[] Elements =
    [
        ((m, a) => m.HandstandStarted += a, (m, a) => m.HandstandStarted -= a, k => k._handstand ??= () => k.Link("Handstand")),
        ((m, a) => m.BarGrabbed += a, (m, a) => m.BarGrabbed -= a, k => k._bar ??= () => k.Link("Bar")),
        ((m, a) => m.GiantTurned += a, (m, a) => m.GiantTurned -= a, k => k._giant ??= () => k.Link("Giant swing")),
        ((m, a) => m.WallRunStarted += a, (m, a) => m.WallRunStarted -= a, k => k._wall ??= () => k.Link("Wall run")),
        ((m, a) => m.VaultStarted += a, (m, a) => m.VaultStarted -= a, k => k._vault ??= () => k.Link("Vault")),
        ((m, a) => m.LedgeGrabbed += a, (m, a) => m.LedgeGrabbed -= a, k => k._ledge ??= () => k.Link("Ledge")),
        ((m, a) => m.WallKicked += a, (m, a) => m.WallKicked -= a, k => k._kick ??= () => k.Link("Wall kick")),
        ((m, a) => m.WallClimbStarted += a, (m, a) => m.WallClimbStarted -= a, k => k._climb ??= () => k.Link("Wall climb")),
        ((m, a) => m.Rolled += a, (m, a) => m.Rolled -= a, k => k._roll ??= () => k.Link("Roll", 0.4f)),
        ((m, a) => m.BalanceStarted += a, (m, a) => m.BalanceStarted -= a, k => k._balance ??= () => k.Link("Beam", 0.4f)),
    ];

    public void Link(string move, float worth = 0.9f)
    {
        bool fresh = Score > 0f || Now - _last < Linger;
        float score = Score;
        if (!fresh) _routine.Clear();
        int ago = _routine.Count - 1 - _routine.LastIndexOf(move);
        bool seen = _routine.Contains(move);
        // Again at once costs, again after three others is worth something, and a new one everything
        score += !seen ? worth : ago < 1 ? -1f : ago < 3 ? 0f : worth * 0.5f;
        (_score, _last) = (Mathf.Clamp(score, 0f, Perfect), Now);
        _routine.Add(move);
        if (_routine.Count > 12) _routine.RemoveAt(0);
        Linked?.Invoke(move);
    }

    private void Lose() { _score = 0f; _stick = -1f; _routine.Clear(); }
    private void OnFell(bool _) => Lose();
    private void OnStruck(HitInfo hit, HitResult result, float damage) { if (damage > 0f) (_score, _last) = (Score * 0.5f, Now); }
    private void OnLanded(Strike strike, Combatant foe, HitResult result) { if (result == HitResult.Hit) _score = Mathf.Min(Score + 0.4f, Perfect); }

    private void OnFlip(FlipKind kind)
    {
        (_straight, _twisted) = (false, false);
        Link(kind switch
        {
            _ when Motor.IsCartwheelKick => "Cartwheel kick", _ when Motor.IsReleaseMove => "Release move", FlipKind.Back => "Backflip", FlipKind.Front => "Front flip",
            FlipKind.CartLeft or FlipKind.CartRight => "Cartwheel", FlipKind.SideLeft or FlipKind.SideRight => "Side aerial", FlipKind.WallSpin => "Wallspin", FlipKind.RoundOff => "Round-off",
            FlipKind.KipUp => "Kip-up", FlipKind.KongSpring => "Kong handspring", _ => kind.ToString(),
        });
    }

    private void OnFlipEnded()
    {
        if (_twisted) Link("Twist", 1.3f);
        else if (_straight) Link("Layout", 0.7f);
        (_straight, _twisted) = (false, false);
    }

    public override void Tick(float dt, Vector3 wishDir)
    {
        _wait -= dt;
        Motor.TuckHeld = _tuck &= Motor.IsFlipping && Host.ContextTakes;
        Motor.FlipHeld = Held("gym_flip");
        _straight |= Motor.IsLayout;
        _twisted |= Motor.FlipTwist != 0f;
        Motor.StaysUp = Sticking || Motor.IsFlipping && Self.Body.Velocity.Y > -7.5f;   // flips end on the feet, short of a real drop
        Overhead(dt);
        Touchdown(dt);

        if (Motor.OnBack && Host.IsJustPressed(InputOf("gym_stand"))) { Motor.TryKipUp(); return; }
        if (Pressed("gym_stick")) { Stick(); return; }
        if (Motor.IsHandstanding) { OnHands(); return; }
        if (Dodge("gym_flip", wishDir, FlipToward, 0.4f)) return;
        if (_again && Striker.HasLanded && !Held("gym_circles")) _again = false;
        if (!Host.CanAct) return;
        Vector3 way = Toward(wishDir, 5f);
        if (Pressed("gym_cartwheel")) { if (CartwheelKick(way, Flair)) Self.Spend(9f); else Host.Say(No); }
        else if (Pressed("gym_handspring")) Handspring(way);
        else if (Pressed("gym_circles") || _again) Circles();
        else if (Pressed("gym_over")) Over();
        else if (Pressed("gym_stand") && !Motor.TryHandstand()) Host.Say(No);
    }

    // Where the stick points, or at whoever is ahead, or straight on
    private Vector3 Toward(Vector3 wishDir, float range)
        => wishDir.LengthSquared() > 0.01f ? wishDir.Normalized() : Ahead(range, 60f) is { } foe ? (foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f } : Self.Facing;

    private void Handspring(Vector3 way)
    {
        if (!Self.Spend(12f)) return;
        if (!Motor.TryHandspring(way)) { Host.Say(No); return; }
        float time = Motor.FlipDuration;
        Striker.Begin(TwoFeet with { Damage = TwoFeet.Damage * Flair, WindUp = time * 0.7f, Recover = time * 0.25f });
    }

    // Low round and round on the hands. Held, it goes on until the breath runs out.
    private void Circles()
    {
        _again = false;
        if (!Self.Spend(8f)) return;
        Link("Leg circles");
        Striker.Begin(Circle with { Damage = Circle.Damage * Flair, OnHit = Trip });
        _again = true;
    }

    private static void Trip(Combatant foe)
    {
        if (foe.Poise < foe.MostPoise * 0.6f) (foe.Floored, foe.Stunned) = (Mathf.Max(foe.Floored, 1.1f), Mathf.Max(foe.Stunned, 1.1f));
    }

    private bool FlipToward(Vector3 dir)
    {
        Vector3 facing = Self.Facing, right = facing.Cross(Vector3.Up);
        float ahead = dir.Dot(facing), side = dir.Dot(right);
        var (kind, speed) = Mathf.Abs(side) > 0.7f ? (side > 0f ? FlipKind.SideRight : FlipKind.SideLeft, 4.4f) : ahead > 0f ? (FlipKind.Front, 4.2f) : (FlipKind.Back, 4f);
        if (Motor.TryFlip(kind, dir.Normalized() * speed, 3.9f, facing)) return true;
        Host.Say(No);
        return false;
    }

    private void OnHands()
    {
        if (Pressed("gym_stand")) { Motor.LeaveHandstand(false); return; }
        if ((!Pressed("gym_cartwheel") && !Pressed("gym_handspring")) || !Motor.LeaveHandstand(true) || !Self.Spend(8f)) return;
        Link("Walkover");
        Striker.Begin(Heels with { Damage = Heels.Damage * Flair });
    }

    // Up off the shoulders of whoever is ahead and down behind them, or a high flip where they would have been
    private void Over()
    {
        const float up = 6.4f;
        if (!Self.Spend(14f)) return;
        float air = 2f * up / ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
        var foe = Ahead(OverRange, 50f);
        Vector3 to = foe != null ? (foe.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f } : Self.Facing;
        float far = foe != null ? to.Length() : 1.5f;
        if (!Motor.TryFlip(FlipKind.Front, to.Normalized() * Mathf.Min((far + 1.7f) / air, 5f), up, to.Normalized())) { Host.Say(No); return; }
        Self.Invulnerable = Mathf.Max(Self.Invulnerable, air * 0.7f);
        if (foe == null) return;
        (_under, _over) = (foe, air * Mathf.Clamp(far / (far + 1.7f), 0.25f, 0.6f));
        Self.Body.AddCollisionExceptionWith(foe.Body);
    }

    private void Overhead(float dt)
    {
        if (_under == null) return;
        bool here = GodotObject.IsInstanceValid(_under) && GodotObject.IsInstanceValid(_under.Body);
        if (_over > 0f && (_over -= dt) <= 0f && here)
        {
            CombatFx.Burst(Self.Body.GetParent(), Area.Middle(_under) + Vector3.Up * 0.5f, Sky, 14);
            Host.Sound("punch", Area.Middle(_under), -4f, 0.8f);
            _under.Take(new HitInfo { Source = Self, Direction = Self.Facing, Damage = 5f * Flair, Poise = 0f, Stun = 0.9f, Knockback = 4.5f, On = [BodyZone.Torso] });     // reels back, and stays on their feet
        }
        if (Motor.IsFlipping) return;
        if (here) Self.Body.RemoveCollisionExceptionWith(_under.Body);
        _under = null;
    }

    // From the ground it is a tuck jump first
    private void Stick()
    {
        if (_wait > 0f) { Host.Say("Already stuck"); return; }
        bool up = !Self.Body.IsOnFloor() || Motor.IsFlipping;
        if (!up && (!Host.CanAct || !Motor.TryFlip(FlipKind.Back, Vector3.Zero, 4f, Self.Facing))) { Host.Say(Motor.FreeToAct ? No : "Only from a landing"); return; }
        Host.Sound("swing", Host.Chest, -14f, 1.7f);
        _stick = up ? 0f : StickWindow * 2f;
        _air = true;
    }

    private void Touchdown(float dt)
    {
        bool air = !Self.Body.IsOnFloor() || Motor.IsFlipping;
        if (Sticking)
        {
            _stick += dt;
            if (!Motor.FreeToAct && !Motor.IsFlipping && Self.Body.IsOnFloor()) _stick = -1f;       // landed in something else
            else if (_air && !air) Land(_stick <= StickWindow);
        }
        _air = air;
    }

    private void Land(bool timed)
    {
        float score = Score * (timed ? 1.5f : 1f);
        (_stick, _wait) = (-1f, 0.6f);
        (_score, _last) = (0f, Now);
        _routine.Clear();
        Striker.Begin(new Strike(0f, 0f, 0f, 0.04f, 0.45f)
        {
            Only = Self, Clip = "stick_landing", OnSwing = () => Blast(Self.Body.GlobalPosition + Vector3.Up * 0.1f, 1.8f + 0.16f * score, new HitInfo
            {
                Damage = 6f + 3f * score, Poise = 10f + 4f * score, Knockback = 2f + 0.4f * score, Floor = score >= 4f ? 1.4f : 0f, Stun = 0.3f,
            }, timed ? CombatFx.Gold : Sky),
        });
        Stuck?.Invoke(score, timed);
    }
}
