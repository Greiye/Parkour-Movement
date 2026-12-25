using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// A pistol that is best in the middle of a move. Hold LT in a slide, a dive or the air and time slows for as long as the focus lasts.
public class GunslingerKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Gunslinger", 11, 1f, MoveSet.All, [], 90f, 0.9f) { Shirt = new(0.76f, 0.67f, 0.45f), Learns = new() { [WeaponFamily.Handguns] = 1.5f } };

    public override KitAction[] Actions { get; } =
    [
        new("gunslinger_whip", PadSlot.X), new("gunslinger_fan", PadSlot.Y), new("gunslinger_dive", PadSlot.B), new("gunslinger_roll", PadSlot.RB),
        new("gunslinger_reload", PadSlot.LB), new("gunslinger_aim", PadSlot.LT), new("gunslinger_shoot", PadSlot.RT),
    ];

    private const string Gun = WeaponFamiliarity.Pistol;
    private const int Rounds = 12;

    // What every move shares: the pistol. The player's is the real one. An enemy's is kept count of here, and shot from the kit.
    private int _rounds = Rounds;
    private float _raised;

    private ParkourWeapons.ParkourWeapons Weapons => Host.Weapons;
    private int Loaded => Weapons?.Ammo ?? _rounds;
    private bool Reloading => Weapons != null ? Weapons.IsReloading : !Ready("reload");
    public override string WeaponInHand => Weapons?.IdOf(Weapon.Pistol) ?? Gun;
    public override bool TriggersInMotion => true;
    public override KitProp Prop => Weapons == null ? KitProp.Pistol : KitProp.None;
    public override KitPose Pose => Weapons == null && _raised > 0f ? new(KitPoseKind.Cast) : default;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => "Pistol-whip",
        PadSlot.Y => "Fan the hammer",
        PadSlot.B => "Dive",
        PadSlot.RB => "Dodge roll",
        PadSlot.LB => "Reload",
        PadSlot.LT => CanSlow ? "Slow time (hold)" : "Aim",
        PadSlot.RT => "Shoot",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Pistol-whip"), (PadSlot.Y, "Fan the hammer: 6 fast shots"), (PadSlot.B, "Dive the way you push"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "Reload"), (PadSlot.LT, "Aim"), (PadSlot.RT, "Shoot")),
        PadLayer.Of("+Move", "in a slide, a dive or the air", (PadSlot.LT, "Slow time (hold)"), (PadSlot.RT, "Shoot")),
    ];
    public override string SheetNote => "A dive ends lying down, the steadiest place to shoot from. Hits give focus back.";
    public override string Status => $"Focus {Focus * 100f:0}%{(IsSlowing ? "   SLOW" : "")}";

    protected override string WhyNot(string action) => action switch
    {
        "gunslinger_dive" => WhyNoDive(),
        "gunslinger_shoot" or "gunslinger_fan" when Reloading => "Reloading",
        "gunslinger_shoot" or "gunslinger_fan" or "gunslinger_reload" when Weapons is { OutOfAmmo: true, Ammo: 0 } => "No rounds left",
        _ => "",
    };

    public override void Enter()
    {
        if (Weapons == null) return;
        Weapons.Hit += Refocus;
        if (Leads && !Host.Sword.Drawn) Weapons.Draw(Weapon.Pistol);
    }

    public override void Exit()
    {
        Slow(false);
        (_fan, _raised) = (0, 0f);
        if (Weapons == null) return;
        Weapons.Hit -= Refocus;
        (Weapons.AimOverride, Weapons.Loose, Weapons.AimAction) = (null, 1f, ClassController.Unused);
        Weapons.Draw(Weapon.None);
    }

    public override void Tick(float dt, Vector3 wishDir)
    {
        HoldGun(dt);
        SlowTime(dt);
        KeepFanning();
        GetUp(dt);
        if (Dodge("gunslinger_roll", wishDir, DodgeRules.Roll, 0.24f) || Dive(wishDir)) return;
        if (!CanActAnywhere) return;
        Shoot();
        if (!Host.CanAct) return;
        PistolWhip();
        FanTheHammer();
        Reload();
    }

    // --- the pistol itself

    private bool _led;      // the pistol was in hand, and not another class's weapon

    private void HoldGun(float dt)
    {
        _raised = Held("gunslinger_aim") ? 0.7f : _raised - dt;
        if (Held("gunslinger_aim")) { Host.StayInCombat(); Mix?.Acted(this); }
        if (Weapons == null) return;
        if (!Leads)
        {
            if (_led) (Weapons.AimOverride, Weapons.AimAction) = (null, ClassController.Unused);
            _led = false;
            return;
        }
        _led = true;
        Weapons.AimAction = InputOf("gunslinger_aim");
        if (Host.Sword.Drawn || Host.Disarmed > 0f) { if (Weapons.Current == Weapon.Pistol) Weapons.Draw(Weapon.None); }
        else if (Weapons.Current != Weapon.Pistol) Weapons.Draw(Weapon.Pistol);
        Weapons.AimOverride = Host.Target != null ? Host.AimPoint(Host.Chest) : null;
    }

    // Every is the time to the next shot, 0 for the usual. Wide is how far off an enemy's goes, in degrees.
    private void Fire(float every, float wide)
    {
        Host.StayInCombat();
        if (Weapons != null) { TakeUp(); if (Weapons.Ammo <= 0 && Weapons.OutOfAmmo) Host.Say("No rounds left"); else Weapons.TryShoot(every); return; }
        if (!Ready("shot")) return;
        Cool("shot", every > 0f ? every : 0.22f);
        _raised = 0.7f;
        Shoot(new HitInfo { Damage = 7f, Cuts = true, Poise = 5f, Knockback = 0.5f }, 60f, CombatFx.Gold, 0.035f, aside: (float)GD.RandRange(-wide, wide));
        Host.Sound("shot", Host.Chest, -3f, 1f);
        if (--_rounds <= 0) FillUp();
    }

    // Among other classes' skills it may not be out yet
    private void TakeUp() { if (Mix != null && !Host.Sword.Drawn && Host.Disarmed <= 0f) Weapons.Draw(Weapon.Pistol); }

    private bool FillUp()
    {
        if (Weapons != null) { TakeUp(); return Weapons.TryReload(); }
        (_rounds, bool any) = (Rounds, _rounds < Rounds);
        Cool("reload", 1.6f);
        return any;
    }

    // --- RT, shoot: in every move there is

    private void Shoot()
    {
        if (!Reloading && Pressed("gunslinger_shoot")) Fire(0f, 2.5f);
    }

    // --- LT, slow time: held in the middle of a move, for as long as the focus lasts

    // For the player's own taste, whichever Gunslinger it is
    public static bool SlowsTime { get; set; } = true;
    public static float FocusSeconds { get; set; } = 4f;        // of real time, from full to empty
    public static float RefillSeconds { get; set; } = 8f;       // of game time, from empty to full
    private const float FocusPerHit = 0.06f, LeastFocus = 0.12f;

    public SlowMotion Time { get; set; }        // the player's. Without it, as for an enemy, time is left alone
    public float Focus { get; private set; } = 1f;
    public bool IsSlowing { get; private set; }

    private bool CanSlow => SlowsTime && Time is { Allowed: true } && InStunt;

    // In the middle of something where a second is worth having
    public bool InStunt
    {
        get
        {
            var motor = Host.Motor;
            return motor.IsDiving || motor.IsSliding || motor.IsRolling || motor.IsLunging || motor.IsVaulting || (!Self.Body.IsOnFloor() && !motor.IsOnLedge);
        }
    }

    private void Refocus(GodotObject what, float damage) => Focus = Mathf.Min(1f, Focus + FocusPerHit);

    // Drains by the clock on the wall, whatever the game's own is doing
    private void SlowTime(float dt)
    {
        bool want = CanSlow && Held("gunslinger_aim") && Focus > (IsSlowing ? 0f : LeastFocus);
        if (want != IsSlowing) Slow(want);
        Focus = Mathf.Clamp(IsSlowing ? Focus - dt / (float)Engine.TimeScale / FocusSeconds : Focus + dt / RefillSeconds, 0f, 1f);
    }

    // Only ends slow motion that it began
    private void Slow(bool on)
    {
        if (on == IsSlowing || (on && Time.IsSlow)) return;
        IsSlowing = Time.IsSlow = on;
        if (on) Host.Sound("ring", Host.Chest, -10f, 0.5f);
    }

    // --- B, dive: the way the stick points, or ahead, to come down lying. Backward it is onto the back.

    public static float DiveSpeed { get; set; } = 7f;
    private const float DiveUp = 3.6f, FoeRise = 0.5f;
    private float _lying;

    private string WhyNoDive() => !Ready("dive") ? Wait("Dive", "dive") : "";

    private bool Dive(Vector3 wishDir)
    {
        if (!Host.CanDodge || WhyNoDive() != "" || !Pressed("gunslinger_dive")) return false;
        Vector3 way = wishDir.LengthSquared() > 0.01f ? (wishDir with { Y = 0f }).Normalized() : Host.LookFlat;
        if (!Host.Motor.Dive(way * Mathf.Max(DiveSpeed, Speed) + Vector3.Up * DiveUp, way.Dot(Host.LookFlat) < -0.5f)) return false;
        Striker.Cancel();
        Self.Spend(DodgeCost);
        Self.Guarding = false;
        Self.Invulnerable = Mathf.Max(Self.Invulnerable, 0.2f);
        Cool("dive", 0.8f);
        Host.StayInCombat();
        Host.Sound("swing", Host.Chest, -2f, 0.7f);
        return true;
    }

    // An enemy doesn't lie about after one
    private void GetUp(float dt)
    {
        _lying = Host.Pad != null && Host.Motor.IsProne && !Host.Motor.IsDiving ? _lying + dt : 0f;
        if (_lying > FoeRise) Host.Motor.TryStand();
    }

    // --- Y, fan the hammer: shots too fast to aim. It goes on through a dive.

    private const float FanEvery = 0.075f, FanLoose = 2.2f;
    private const int FanShots = 6;
    private int _fan, _fanLoaded;
    public bool IsFanning => _fan > 0;

    private void FanTheHammer()
    {
        if (!Reloading && Pressed("gunslinger_fan")) (_fan, _fanLoaded) = (FanShots, Loaded);
    }

    private void KeepFanning()
    {
        if (_fan > 0 && Loaded < _fanLoaded) _fan--;
        _fanLoaded = Loaded;
        if (!Leads || Reloading || Self.Stunned > 0f || Striker.IsBusy || Host.Motor.IsRolling || Host.Motor.IsFallen || Host.Motor.IsRagdolling) _fan = 0;
        if (Weapons != null) Weapons.Loose = _fan > 0 ? FanLoose : 1f;
        if (_fan > 0) Fire(FanEvery, 6f);
    }

    // --- X, pistol-whip

    private static readonly Strike Whip = new(1.35f, 1.4f, 12f, 0.09f, 0.26f) { Poise = 16f, Knockback = 3f, Stun = 0.25f, Clip = "elbow_strike" };

    private void PistolWhip()
    {
        if (Pressed("gunslinger_whip")) Striker.Begin(Whip);
    }

    // --- LB, reload

    private void Reload()
    {
        if (!Pressed("gunslinger_reload")) return;
        if (FillUp()) Host.StayInCombat();
        else Host.Say(Reloading ? "Reloading" : "Fully loaded");
    }
}
