using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// Fights from the air: off walls, ledges, furniture and people. The higher it comes down from, the harder it lands, and a dive that
// finds nobody leaves it on the floor. What each move does is in LuchadorKit.Moves.cs, one after another.
public partial class LuchadorKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Luchador", 13, 1f, MoveSet.All, [], 95f, 0.9f)
    {
        Shirt = new(0.85f, 0f, 0.45f), Learns = new() { [WeaponFamily.Unarmed] = 1.3f },
    };

    private static LuchaRules Rules => LuchaRules.Now;

    public override KitAction[] Actions { get; } =
    [
        new("lucha_chop", PadSlot.X), new("lucha_rana", PadSlot.Y), new("lucha_dropkick", PadSlot.B), new("lucha_tumble", PadSlot.RB),
        new("lucha_spring", PadSlot.LB), new("lucha_moonsault", PadSlot.LT), new("lucha_dive", PadSlot.RT),
    ];

    public override bool TriggersInMotion => true;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X => _chops == 2 ? "Big chop" : "Chop",
        PadSlot.Y => "Hurricanrana",
        PadSlot.B => Grounded ? "Dropkick" : "Missile dropkick",
        PadSlot.RB => "Tumble",
        PadSlot.LB => SpringName,
        PadSlot.LT => MoonsaultName,
        PadSlot.RT => High ? "Frog splash" : DiveName,
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat", (PadSlot.X, "Chop, chop, big chop"), (PadSlot.Y, "Hurricanrana: over they go, legs round the neck"), (PadSlot.B, "Dropkick. At a run or in the air it flies further"), (PadSlot.RB, "Tumble"),
            (PadSlot.LB, "Leap. By a wall, a table or somebody: springboard off them"), (PadSlot.LT, "Shooting star. By a wall or a ledge: moonsault off it"), (PadSlot.RT, "Plancha: a flying body press")),
        PadLayer.Of("High", "over 1.5 m up", (PadSlot.RT, "Frog splash")),
        PadLayer.Of("Move", "in a parkour move", (PadSlot.LT, "Moonsault off the wall or the ledge"), (PadSlot.RT, "Plancha out of the wall run, vault, slide or ledge")),
    ];
    public override string SheetNote => "The further a dive comes down, the harder it lands. One that finds nobody leaves you on the floor.";

    public override string Status => $"{(Grounded ? "" : $"{Drop:0.0} m up   ")}{(_plancha.Going || _splash.Going || _moonsault.Going ? "Flying" : _sprung > 0 && !Grounded ? "Sprung: dive or moonsault down on them" : "")}";

    private bool Grounded => Self.Body.IsOnFloor();
    private float Drop => Area.Ray(Self, Self.Body.GlobalPosition + Vector3.Up * 0.3f, Self.Body.GlobalPosition + Vector3.Down * 30f, out var floor, out _, out _) ? Self.Body.GlobalPosition.Y - floor.Y : 30f;

    public override void Equip()
    {
        (_plancha, _splash, _moonsault) = (new(Host), new(Host), new(Host));
        Host.AddChild(_legs = new Hold { Fighter = Self });
        _legs.Landed += _ => { Host.Sound("slam", Self.Body.GlobalPosition, 2f); Host.Sound("body_fall", Self.Body.GlobalPosition, -2f); };
    }

    public override void Unequip() { Stop(); _legs.QueueFree(); }
    public override void Exit() => Stop();

    private void Stop()
    {
        _plancha.Stop();
        _splash.Stop();
        _moonsault.Stop();
        _legs.Release();
        (_chops, _chopLeft, _sprung, _past) = (0, 0f, 0, Vector3.Zero);
    }

    protected override string WhyNot(string action) => action switch
    {
        "lucha_rana" => Wait("Hurricanrana", "rana"),
        "lucha_dropkick" => Wait("Dropkick", "dropkick"),
        "lucha_spring" => Ready("spring") ? SpringBlocked : Wait("Springboard", "spring"),
        "lucha_moonsault" => Wait("Moonsault", "moonsault"),
        "lucha_dive" => High ? Wait("Frog splash", "splash") : Wait("Plancha", "plancha"),
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        ChopTick(dt);
        SpringTick();
        _plancha.Tick(dt);
        _splash.Tick(dt);
        _moonsault.Tick(dt);

        if (Dodge("lucha_tumble", wishDir, d => Host.Motor.TryDodgeRoll(d, 3.5f), 0.24f)) return;
        if (Spring(wishDir) || !CanActAnywhere) return;
        if (Splash() || Plancha() || Moonsault(wishDir) || !Host.CanAct) return;
        if (Rana() || Dropkick()) return;
        Chop();
    }
}
