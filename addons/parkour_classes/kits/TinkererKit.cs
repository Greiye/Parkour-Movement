using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// A Trapper whose traps walk: a scout that flies along and a squire that holds the spot it is thrown at. The Tinkerer alone has only a shove.
public class TinkererKit : TrapperKit
{
    public override ClassDefinition Definition { get; } = new("Tinkerer", 10, 1f, MoveSet.All, [], 90f, 0.9f) { Shirt = new(0.03f, 0.55f, 0.52f) };
    private static readonly Strike Shove = new(1.7f, 1.4f, 2f, 0.1f, 0.25f) { Poise = 14f, Knockback = 7f, Both = true };
    private static readonly AllyStats
        ScoutStats = new("Scout", 40f, 5f, 8f, 1.1f, 6f, CombatFx.Frost) { Flies = true, Shoots = true, Life = 60f, Weight = 0.5f },
        SquireStats = new("Squire", 90f, 11f, 2f, 1.3f, 0f, CombatFx.Gold) { Holds = true, Life = 45f, Weight = 1.6f, Poise = 18f, Knockback = 5f };
    private static readonly string[] Upgrades = ["Shock", "Trap drop", "Shield"];

    private Ally _scout, _squire;
    private bool _drops;
    private float _drop;

    private static bool Up(Ally ally) => GodotObject.IsInstanceValid(ally) && !ally.IsQueuedForDeletion();
    public Ally Scout => Up(_scout) ? _scout : null;
    public Ally Squire => Up(_squire) ? _squire : null;
    public override KitProp Prop => KitProp.None;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X when Choosing => Upgrades[0],
        PadSlot.Y when Choosing => Upgrades[1],
        PadSlot.B when Choosing => Upgrades[2],
        PadSlot.RB when Choosing => "",
        PadSlot.X => "Shove",
        PadSlot.Y => Scout != null ? "Call the scout back" : "Scout",
        PadSlot.B => $"Fit: {Upgrades[Picked].ToLower()}",
        PadSlot.LB => $"Next part: {Upgrades[(Picked + 1) % 3]}",
        PadSlot.RT => "Squire",
        _ => base.Label(slot),
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Shove"), (PadSlot.Y, "Scout: flies along and shoots. Again: call it back"), (PadSlot.B, "Fit: the picked part to the nearest machine"), (PadSlot.RB, "Dodge"),
            (PadSlot.LB, "Next part: tap. Hold to pick"), (PadSlot.LT, "Lure"), (PadSlot.RT, "Squire: throw it where it should stand")),
        PadLayer.Of("+LB", "while LB is held", (PadSlot.X, Upgrades[0]), (PadSlot.Y, Upgrades[1]), (PadSlot.B, Upgrades[2])),
    ];
    public override string SheetNote => "A trap drop leaves a bear trap at the squire's feet every six seconds.";
    public override string Status => $"Materials {Materials:0}/{MostMaterials:0}   Part {Upgrades[Picked]}   Scout {(Scout != null ? $"{Scout.Combatant.Health:0}" : "no")}   Squire {(Squire != null ? $"{Squire.Combatant.Health:0}" : "no")}   {Cooling("lure")}";

    public override void Unequip()
    {
        base.Unequip();
        Scout?.QueueFree();
        Squire?.QueueFree();
    }

    public override void Tick(float dt, Vector3 wishDir)
    {
        if (_drops && Squire is { } squire && (_drop -= dt) <= 0f)
        {
            _drop = 6f;
            Lay(Trap.Bear, Area.Floor(Self, squire.GlobalPosition + squire.Combatant.Facing * 1.3f), Vector3.Up, 0f);
        }
        base.Tick(dt, wishDir);
    }

    protected override void Pick(float dt) => Picked = Choose("trapper_next", Picked, 3, dt);
    protected override void Hit() { if (Self.Spend(8f)) Striker.Begin(Shove); }

    protected override void SetDown()
    {
        Host.Recover(0.35f);
        if (Scout != null) 
        {
            Scout.GlobalPosition = Self.Body.GlobalPosition + Vector3.Up * 1.9f - Self.Facing;
            CombatFx.Beam(Self.Body.GetParent(), Host.Chest, Scout.GlobalPosition, CombatFx.Gold, 0.3f, 0.02f);
            Host.Sound("ring", Scout.GlobalPosition, -10f, 1.6f);
            return;
        }
        if (!Afford(5f)) return;
        Materials -= 5f;
        _scout = Ally.Call(Self, ScoutStats, Self.Body.GlobalPosition + Vector3.Up * 1.9f + Self.Facing);
    }

    protected override void Throw()
    {
        if (!Afford(6f)) { Host.Recover(0.15f); return; }
        Materials -= 6f;
        Host.Recover(0.3f);
        var can = new Node3D();
        can.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.1f, BottomRadius = 0.1f, Height = 0.28f, RadialSegments = 8 }, CombatFx.Matt(CombatFx.Gold.Darkened(0.3f), 0.7f)));
        Shoot(new HitInfo { Damage = 4f, Poise = 15f, Stun = 0.3f }, 14f, CombatFx.Gold, 0.12f, 12f, look: can, ends: (at, normal, _) =>
        {
            Squire?.QueueFree();
            _drops = false;
            _squire = Ally.Call(Self, SquireStats, Area.Floor(Self, at + normal * 0.5f));
        });
    }
    protected override void StickHere() => Throw();

    protected override void Fit()
    {
        var ally = new[] { Scout, Squire }.Where(a => a != null).OrderBy(a => a.GlobalPosition.DistanceTo(Self.Body.GlobalPosition)).FirstOrDefault();
        if (ally == null) { Host.Say("No scout or squire to fit"); return; }
        if (!Afford(3f)) return;
        Materials -= 3f;
        Host.Recover(0.4f);
        CombatFx.Beam(Self.Body.GetParent(), Host.Chest, ally.GlobalPosition + Vector3.Up, CombatFx.Gold);
        CombatFx.Ring(Self.Body.GetParent(), ally.GlobalPosition + Vector3.Up * 0.1f, 1.2f, CombatFx.Gold);
        if (Picked == 0) ally.OnHit = foe => { foe.Stunned = Mathf.Max(foe.Stunned, 0.5f); CombatFx.Burst(Self.Body.GetParent(), Area.Middle(foe), CombatFx.Frost, 24); };
        else if (Picked == 1) (_drops, _drop) = (true, 0f);
        else { ally.Combatant.Shield = 40f; Self.Shield = Mathf.Max(Self.Shield, 20f); }
    }
}
