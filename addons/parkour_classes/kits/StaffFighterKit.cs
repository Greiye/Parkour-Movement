using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// A long wooden staff in both hands: wide sweeps on the ground, and pole vaults out of any parkour move and into the next.
// Every move is a method with its own state, cooldown, label and reason not to, so each can stand alone. All they share is the staff.
public class StaffFighterKit : ClassKit, IStaffUser
{
    public override ClassDefinition Definition { get; } = new("Staff Fighter", 12, 1f, MoveSet.All, [], 105f)
        { Shirt = new(0.94f, 0.82f, 0.6f), Learns = new() { [WeaponFamily.Staffs] = 1.5f } };

    public override KitAction[] Actions { get; } =
    [
        new("staff_sweep", PadSlot.X), new("staff_smash", PadSlot.Y), new("staff_low", PadSlot.A), new("staff_kick", PadSlot.B), new("staff_dodge", PadSlot.RB),
        new("staff_whirl", PadSlot.LB), new("staff_block", PadSlot.LT), new("staff_vault", PadSlot.RT),
    ];

    private const string Wood = WeaponFamiliarity.Staff;
    public StaffState Staff { get; } = new();
    public override string WeaponInHand => Wood;
    public override bool TriggersInMotion => true;
    public override PadSlot? LeapSlot => PadSlot.Y;

    private bool Airborne => Host.Motor.FreeToAct && !Self.Body.IsOnFloor();
    private float Ground => Area.Ray(Self, Self.Body.GlobalPosition + Vector3.Up * 0.3f, Self.Body.GlobalPosition + Vector3.Down * 30f, out var at, out _, out _) ? Self.Body.GlobalPosition.Y - at.Y : 30f;
    private static float Gravity => ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => "Long sweep",
        PadSlot.Y => Airborne ? "Drop smash" : "Overhead smash",
        PadSlot.B => Airborne ? "Vault kick" : "Push kick",
        PadSlot.A => "Low sweep",
        PadSlot.RB => "Dodge roll",
        PadSlot.LB => "Whirl",
        PadSlot.LT => BlockLabel,
        PadSlot.RT => VaultLabel,
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Long sweep, side to side. The third knocks back"), (PadSlot.Y, "Overhead smash"), (PadSlot.A, "Low sweep: takes the legs"), (PadSlot.B, "Push kick, to make room"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "Whirl: all round"), (PadSlot.LT, "Block (hold). In the air or a parkour move: spinning guard"), (PadSlot.RT, "Pole vault, toward the stick. Out of any parkour move too")),
        PadLayer.Of("air", "in the air", (PadSlot.Y, "Drop smash"), (PadSlot.B, "Vault kick"), (PadSlot.RT, "Chain vault, close to the ground")),
    ];
    public override string SheetNote => "Hold the stick toward a wall or a ledge as you vault: the hands catch it.";

    public override string Status => $"Sweep {_sweeps + 1}/3   {Cooling("whirl")}{(_chain > 1 ? $"   VAULT x{_chain}" : "")}";

    protected override string WhyNot(string action) => action switch
    {
        "staff_whirl" => Wait("Whirl", "whirl"),
        "staff_block" => Wait("Spinning guard", "twirl"),
        "staff_vault" => Wait("Vault", "vault"),
        _ => "",
    };

    public override void Exit() { (_sweeps, _chain, _vaultWanted, _plant) = (0, 0, 0f, 0f); Self.Guarding = false; Staff.Rest(); }

    public override void Tick(float dt, Vector3 wishDir)
    {
        Staff.Tick(dt);
        if (_sweepsLeft > 0f && (_sweepsLeft -= InTempo(dt)) <= 0f) _sweeps = 0;
        Block();
        if (Vault(dt, wishDir)) return;
        if (Airborne && Pressed("staff_dodge")) { Host.Say("Roll from the ground"); return; }
        if (Dodge("staff_dodge", wishDir, DodgeRules.Roll, 0.24f)) return;
        if (!Host.CanAct) return;
        if (Pressed("staff_sweep")) Sweep();
        else if (Pressed("staff_smash")) { if (Airborne) DropSmash(); else Smash(); }
        else if (Pressed("staff_kick")) { if (Airborne) VaultKick(); else PushKick(); }
        else if (!Airborne && Pressed("staff_low")) LowSweep();
        else if (Ready("whirl") && Pressed("staff_whirl")) Whirl();
    }

    // Any blow lets go of the block
    private bool Swing(Strike strike, float stamina)
    {
        if (!Self.Spend(stamina)) return false;
        Self.Guarding = false;
        Striker.Begin(strike with { Weapon = Wood });
        return true;
    }

    // --- Long sweep: from one side to the other and back, the third widest

    private const float SweepMemory = 1.1f;
    private int _sweeps;
    private float _sweepsLeft;

    private void Sweep()
    {
        bool last = _sweeps == 2, left = _sweeps == 1;
        var strike = new Strike(last ? 2.8f : 2.6f, last ? 3.2f : 2.5f, last ? 15f : 10f, last ? 0.24f : 0.18f, last ? 0.36f : 0.24f)
            { Poise = last ? 18f : 9f, Knockback = last ? 6f : 2f, Left = left, Clip = left ? "staff_sweep_left" : "staff_sweep_right", Aimed = true };
        if (!Swing(strike, last ? 9f : 6f)) return;
        _sweeps = (_sweeps + 1) % 3;
        _sweepsLeft = SweepMemory;
    }

    // --- Overhead smash: slow and heavy, goes through poise

    private void Smash() => Swing(new Strike(2.5f, 0.9f, 22f, 0.36f, 0.38f) { Poise = 30f, Stun = 0.3f, Clip = "staff_smash", Aimed = true, OnSwing = () => Thump(Self.Body.GlobalPosition + Self.Facing * 1.7f, 0.7f) }, 15f);

    // --- Low sweep: along the ground, and whoever it catches goes down

    private void LowSweep() => Swing(new Strike(2.5f, 2.6f, 8f, 0.24f, 0.36f) { Poise = 10f, Floor = 1.2f, Clip = "staff_low", On = Wounds.Legs }, 10f);

    // --- Push kick: straight out with the foot, the staff held back

    private void PushKick() => Swing(new Strike(1.9f, 1.2f, 9f, 0.16f, 0.3f) { Poise = 10f, Knockback = 8f, Clip = "front_kick" }, 8f);

    // --- Whirl: a full turn, everyone near is thrown off

    private const float WhirlWait = 4f;

    private void Whirl()
    {
        var strike = new Strike(2.5f, 7f, 13f, 0.3f, 0.4f) { Poise = 15f, Knockback = 7f, Clip = "staff_whirl", Aimed = true, OnSwing = () => CombatFx.Ring(Self.Body.GetParent(), Self.Body.GlobalPosition + Vector3.Up, 2.4f, Pale, 0.3f) };
        if (Swing(strike, 16f)) Cool("whirl", WhirlWait);
    }

    // --- Drop smash: from the air straight down, felt all round where it lands. The higher, the harder

    private const float DropSpeed = 7f, SafeDrop = 6f;     // the staff takes the fall from up to this high

    private void DropSmash()
    {
        float high = Mathf.Max(Ground, 0.1f), time = Mathf.Max((Mathf.Sqrt(DropSpeed * DropSpeed + 2f * Gravity * high) - DropSpeed) / Gravity - 0.03f, 0.16f), force = Mathf.Clamp(0.8f + high * 0.2f, 0.8f, 1.6f);
        var strike = new Strike(2.3f, 7f, 18f * force, time, 0.35f)
            { Poise = 25f * force, Knockback = 3f, Floor = high > 1.5f ? 1f : 0f, Clip = "staff_drop", Aimed = true, OnSwing = () =>
            {
                Thump(Self.Body.GlobalPosition + Self.Facing * 0.9f, 2f);
                if (high < SafeDrop) Host.Motor.Launch(Vector3.Down * 2f);
            } };
        if (Swing(strike, 14f)) Host.Motor.Launch((Self.Body.Velocity * 0.4f) with { Y = 0f } + Vector3.Down * DropSpeed);
    }

    // --- Vault kick: both feet, at whoever is ahead

    private void VaultKick()
    {
        float force = Mathf.Clamp(Speed / 7f, 0.8f, 1.4f), time = FlyAt(Ahead(6f, 40f), 9.5f, 3.5f);
        Swing(new Strike(1.8f, 1.8f, 14f * force, time, 0.25f) { Poise = 16f * force, Knockback = 6f, Clip = "flying_kick", Moving = true }, 10f);
        Host.Sound("swing", Host.Chest, -4f, 0.9f);
    }

    // --- Block: held across the body on the ground. Anywhere else a spin of the staff that turns one blow or shot aside

    private const float TwirlTime = 0.35f, TwirlWait = 0.9f;
    private string BlockLabel => Host.Motor.FreeToAct && Self.Body.IsOnFloor() ? "Block (hold)" : "Spinning guard";

    private void Block()
    {
        bool standing = Host.CanAct && Self.Body.IsOnFloor();
        Self.Guarding = standing && _plant <= 0f && Held("staff_block");
        if (Self.Guarding) { if (Pressed("staff_block")) Host.Sound("swing", Host.Chest, -12f, 1.4f); return; }
        if (standing || !CanActAnywhere || !Ready("twirl") || !Pressed("staff_block") || !Self.Spend(5f)) return;
        Self.Parrying = Staff.Twirling = TwirlTime;
        Cool("twirl", TwirlWait);
        Host.StayInCombat();
        Host.Sound("swing", Host.Chest, -5f, 1.5f);
    }

    // --- Pole vault: plants the end of the staff and goes over it. From a run or a stand, out of a slide, a wall run, a hang, a swing,
    // over an obstacle, or again just before landing. It leaves the body flying, so ledges, walls and bars catch it as after any jump.

    public static float VaultHeight { get; set; } = 3f;         // metres the feet rise from a stand
    public static float VaultDistance { get; set; } = 1f;       // share of the usual speed forward
    public static bool VaultFromMoves { get; set; } = true;     // off leaves only vaults from the ground
    public const float PlantReach = 1.1f;                       // how far under the feet the staff finds ground

    private const float VaultCost = 12f, VaultWait = 0.45f, PlantTime = 0.09f, Patience = 0.4f, MostSpeed = 10f;
    private float _plant, _vaultWanted;
    private int _chain;     // vaults since the feet last stood still
    private Vector3 _leap;

    private string VaultLabel => Host.Motor.IsWallRunning ? "Vault off the wall" : Host.Motor.IsOnLedge || Host.Motor.IsWallClimbing ? "Vault up" : Airborne ? "Chain vault" : "Pole vault";

    // True while it has the body
    private bool Vault(float dt, Vector3 wishDir)
    {
        if (_chain > 0 && Self.Body.IsOnFloor() && Ready("vault") && _plant <= 0f && Speed < 1.5f) _chain = 0;
        if (_plant > 0f) { if ((_plant -= dt) <= 0f) Spring(); return true; }
        if (Ready("vault") && Host.Disarmed <= 0f && Pressed("staff_vault") && MayVault()) _vaultWanted = Patience;
        if (_vaultWanted <= 0f) return false;
        _vaultWanted -= dt;
        if (!Plant(wishDir)) return false;
        _vaultWanted = 0f;
        bool foot = Host.Motor.FreeToAct && Self.Body.IsOnFloor();
        if (foot) { _plant = PlantTime; Host.Recover(PlantTime + 0.05f); Self.Guarding = false; }
        else Spring();
        return true;
    }

    private bool MayVault()
    {
        bool moving = !Host.Motor.FreeToAct || Airborne;
        string why = moving && !VaultFromMoves ? "Only from the ground" : Airborne && Ground > 1.2f + Patience * Mathf.Max(3f, -Self.Body.Velocity.Y) ? "Too high to plant the staff" : "";
        if (why != "") { Host.Say(why); return false; }
        Host.Sound("swing", Host.Chest, -10f, 0.8f);
        return true;
    }

    // Where the staff goes down and which way the body leaves. False while there is nowhere, or the move it is in won't let go yet
    private bool Plant(Vector3 wishDir)
    {
        var motor = Host.Motor;
        Vector3 here = Self.Body.GlobalPosition, flat = Self.Body.Velocity with { Y = 0f }, stick = wishDir with { Y = 0f };
        Vector3 way = stick.LengthSquared() > 0.01f ? stick.Normalized() : flat.Length() > 2f ? flat.Normalized() : Self.Facing;
        float up = Mathf.Sqrt(2f * Gravity * VaultHeight), pace = Mathf.Clamp(Mathf.Max(flat.Dot(way), 0f) + 2f, stick.LengthSquared() > 0.01f ? 5f : 3.5f, MostSpeed) * VaultDistance;
        if (motor.IsWallRunning)
        {
            Staff.Plant(here - motor.WallNormal * 0.4f + Vector3.Up * 0.2f);
            _leap = motor.WallNormal * 4.5f * VaultDistance + flat * 0.9f + Vector3.Up * up * 0.85f;
        }
        else if (motor.IsOnLedge)
        {
            if (!motor.IsHanging) return false;
            Staff.Plant(motor.LedgePoint + Vector3.Down * 1.5f);
            _leap = Vector3.Up * up - motor.LedgeNormal * 2.5f;
        }
        else if (motor.IsWallClimbing)
        {
            Staff.Plant(here + way * 0.3f);
            _leap = Vector3.Up * up * 0.85f + way * 1.5f;
        }
        else if (motor.IsHolding)
        {
            Staff.Plant(Host.Chest + Vector3.Up * 0.8f);
            _leap = way * Mathf.Max(pace, 5f) + Vector3.Up * up * 0.75f;
        }
        else if (motor.FreeToAct || motor.IsSliding || motor.IsVaulting)
        {
            // Ahead of the feet, or under them where there is a wall or a drop ahead
            Vector3 from = Host.Chest;
            float down = Host.Chest.Y - here.Y + PlantReach;
            if (Area.Ray(Self, from, from + way * 0.9f, out _, out _, out _) || !Area.Ray(Self, from + way * 0.9f, from + way * 0.9f + Vector3.Down * down, out var at, out _, out _))
                if (!Area.Ray(Self, from, from + Vector3.Down * down, out at, out _, out _)) return false;
            if (Airborne && Self.Body.Velocity.Y > 1f) return false;
            Staff.Plant(at);
            _leap = way * pace + Vector3.Up * up;
        }
        else return false;
        return true;
    }

    private void Spring()
    {
        _plant = 0f;
        if (!Host.Motor.Launch(_leap, 0.12f)) { Staff.Rest(); Host.Say("No room to vault"); return; }
        Host.Motor.ResetAirCounters();
        Self.Spend(VaultCost);
        Striker.Cancel();
        Host.StayInCombat();
        Host.Perform("pole_vault", 0.85f);
        Host.Sound("clang", Staff.Planted, -8f, 0.55f);
        Host.Sound("swing", Host.Chest, -3f, 0.7f);
        CombatFx.Burst(Self.Body.GetParent(), Staff.Planted, Pale, 14, 2.5f, 0.08f);
        _chain++;
        Cool("vault", VaultWait);
    }

    // --- what the moves share besides the staff

    private static readonly Color Pale = new(0.9f, 0.8f, 0.6f);

    private void Thump(Vector3 at, float radius)
    {
        var host = Self.Body.GetParent();
        at = Area.Floor(Self, at) + Vector3.Up * 0.05f;
        CombatFx.Ring(host, at, radius, Pale, 0.35f);
        CombatFx.Burst(host, at, Pale, 18, 3f, 0.09f, Vector3.Up);
        Host.Sound("slam", at, radius > 1f ? -2f : -6f, 1.1f);
    }
}
