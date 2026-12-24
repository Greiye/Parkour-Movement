using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Fights with the ground, and with the walls and ledges: a trap goes on whatever is being climbed. Traps that catch the same foe in a row hurt more.
public class TrapperKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Trapper", 10, 1f, MoveSet.All, [], 100f) { Shirt = new(0.42f, 0.26f, 0.13f) };

    public override KitAction[] Actions { get; } =
    [
        new("trapper_hatchet", PadSlot.X), new("trapper_set", PadSlot.Y), new("trapper_spring", PadSlot.B), new("trapper_dodge", PadSlot.RB),
        new("trapper_next", PadSlot.LB), new("trapper_lure", PadSlot.LT), new("trapper_throw", PadSlot.RT),
    ];

    public enum Trap { Bear, Tripwire, Launcher, Grease }
    private static readonly string[] Names = ["Bear trap", "Tripwire", "Launcher", "Grease"];
    private static readonly int[] Costs = [3, 3, 3, 2];
    protected const float MostMaterials = 12f, Scavenge = 0.35f, LinkTime = 4f, WireLength = 6f, Reach = 1.8f, LureWait = 8f;
    protected const int MostOut = 6;

    private static readonly Strike
        Hatchet = new(1.6f, 1.6f, 11f, 0.13f, 0.27f) { Poise = 9f, Blade = true },
        Snare = new(1.6f, 1.6f, 11f, 0.13f, 0.27f) { Poise = 9f, Blade = true, Root = 0.8f };

    protected int Picked;
    private int _snares;
    private readonly Dictionary<Combatant, (int Count, float Left)> _links = new();

    public float Materials { get; protected set; } = MostMaterials;
    public Trap Next => (Trap)Picked;
    public int Snares => _snares;
    protected IEnumerable<Placed> Mine => Placed.Of(Self).Where(p => Names.Contains(p.Kind));
    public int Out => Mine.Count();

    public override bool TriggersInMotion => true;
    public override KitProp Prop => KitProp.Hatchet;
    protected bool InMotion => !Host.Motor.FreeToAct || !Self.Body.IsOnFloor();
    private Placed Close => Mine.Where(p => p.Middle.DistanceTo(Self.Body.GlobalPosition) < Reach).OrderBy(p => p.Middle.DistanceTo(Self.Body.GlobalPosition)).FirstOrDefault();
    private Placed Ripe => Mine.FirstOrDefault(p => p.IsArmed && p.Near(0.8f).Count > 0);

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X when Choosing => Names[0],
        PadSlot.Y when Choosing => Names[1],
        PadSlot.B when Choosing => Names[2],
        PadSlot.RB when Choosing => Names[3],
        PadSlot.X => "Hatchet",
        PadSlot.Y => $"Set: {Names[Picked].ToLower()}",
        PadSlot.B => Ripe != null ? "Spring" : Close is { } near ? near.Kind == Names[2] ? "Launch yourself" : "Recover" : "Spring",
        PadSlot.RB => "Dodge",
        PadSlot.LB => $"Next trap: {Names[(Picked + 1) % 4]}",
        PadSlot.LT => "Lure",
        PadSlot.RT => InMotion && Touching(StickReach, out _, out _) ? "Stick it here" : "Throw it",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Hatchet"), (PadSlot.Y, "Set: the picked trap"), (PadSlot.B, "Spring a trap by hand, or take back one close by"), (PadSlot.RB, "Dodge"),
            (PadSlot.LB, "Next trap: tap. Hold to pick"), (PadSlot.LT, "Lure: foes walk to your newest trap"), (PadSlot.RT, "Throw it. In a parkour move: stick it here")),
        PadLayer.Of("+LB", "while LB is held", (PadSlot.X, Names[0]), (PadSlot.Y, Names[1]), (PadSlot.B, Names[2]), (PadSlot.RB, Names[3])),
    ];
    public override string SheetNote => $"Stand on your own launcher and press {PadLayout.Name(PadSlot.B, true)} to use it yourself.";
    public override string Status => $"{Names[Picked]}   Materials {Materials:0}/{MostMaterials:0}   Out {Out}/{MostOut}{(_snares > 0 ? $"   Snares {_snares}" : "")}   {Cooling("lure")}";

    public override void Equip() => (Materials, _snares) = (MostMaterials, 0);
    public override void Unequip() { foreach (var trap in Placed.Of(Self).ToList()) trap.QueueFree(); }

    protected override string WhyNot(string action) => action switch
    {
        "trapper_lure" => Wait("Lure", "lure"),
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        Materials = Mathf.Min(MostMaterials, Materials + Scavenge * dt);
        foreach (var foe in _links.Keys.ToList())
            if (_links[foe] is var link && link.Left > dt && GodotObject.IsInstanceValid(foe)) _links[foe] = (link.Count, link.Left - dt); else _links.Remove(foe);
        Pick(dt);
        if (Choosing) return;
        if (Dodge("trapper_dodge", wishDir, d => Host.Motor.TryDodgeRoll(d, 3f), 0.22f)) return;
        if (!CanActAnywhere) return;
        if (Pressed("trapper_throw")) { if (InMotion) StickHere(); else Throw(); return; }
        if (Ready("lure") && Pressed("trapper_lure")) { Lure(); return; }
        if (!Host.CanAct) return;
        if (Pressed("trapper_hatchet")) Hit();
        else if (Pressed("trapper_set")) SetDown();
        else if (Pressed("trapper_spring")) Fit();
    }

    protected virtual void Pick(float dt) => Picked = Choose("trapper_next", Picked, 4, dt);

    protected virtual void Hit()
    {
        if (!Self.Spend(8f)) return;
        Striker.Begin(_snares > 0 ? Snare with { OnHit = _ => _snares-- } : Hatchet);
    }

    protected virtual void SetDown()
    {
        Vector3 at = Self.Body.GlobalPosition + Self.Facing * 1.1f;
        if (Area.Ray(Self, Host.Chest, Host.Chest + Self.Facing * 1.2f, out var wall, out var normal, out _)) Lay(Next, wall, normal);
        else Lay(Next, Area.Floor(Self, at), Vector3.Up);
        Host.Recover(0.35f);
    }

    protected virtual void Throw()
    {
        var trap = Next;
        if (!Afford(Costs[(int)trap])) { Host.Recover(0.15f); return; }
        Host.Recover(0.3f);
        Host.Sound("swing", Host.Chest, -3f, 0.8f);
        Shoot(new HitInfo { Damage = 2f, Poise = 5f }, 14f, CombatFx.Stone, 0.1f, 12f, look: Look(trap), ends: (at, normal, foe) => Lay(trap, foe != null ? Area.Floor(Self, at) : at, foe != null ? Vector3.Up : normal));
    }

    protected virtual void StickHere()
    {
        if (!Touching(StickReach, out var at, out var normal)) { Throw(); return; }
        Lay(Next, at, normal);
        Host.Recover(0.2f);
    }

    private const float StickReach = 1.3f;
    protected bool Afford(float cost)
    {
        if (Materials < cost) Host.Say($"Needs {cost:0} materials");
        return Materials >= cost;
    }

    // Puts one on whatever surface is there. On a wall the ground kinds work just the same: they catch whoever comes past.
    protected Placed Lay(Trap trap, Vector3 at, Vector3 up, float cost = -1f)
    {
        if (cost < 0f) cost = Costs[(int)trap];
        if (!Afford(cost)) return null;
        Materials -= cost;
        Host.StayInCombat();
        Host.Sound("trap_set", at);
        CombatFx.Burst(Self.Body.GetParent(), at, CombatFx.Stone, 10, 2f, 0.08f, up);
        var placed = Placed.Put(trap switch
        {
            Trap.Bear => new Placed { Source = Self, Kind = Names[0], Radius = 0.7f, Color = CombatFx.Steel, Sprung = (p, who) => Catch(p, who, new HitInfo { Damage = 14f, Poise = 15f, Root = 2f }) },
            Trap.Tripwire => Wire(ref at, up),
            Trap.Launcher => new Placed { Source = Self, Kind = Names[2], Radius = 0.8f, Color = CombatFx.Gold, Sprung = (p, who) => Catch(p, who, new HitInfo { Damage = 6f, Poise = 20f, Knockback = 22f, Floor = 1.4f }, Away(p, who)) },
            _ => new Placed { Source = Self, Kind = Names[3], Radius = 1.8f, Every = 0.5f, Life = 20f, Color = CombatFx.Life, Sprung = (_, who) => who.Slowed = Mathf.Max(who.Slowed, 1.5f) },
        }, at, trap == Trap.Tripwire ? null : Look(trap), up);
        while (Out > MostOut) { var oldest = Mine.First(); oldest.Free(); }
        return placed;
    }

    // Off a wall, straight out from it. On the ground, the way the Trapper faces.
    private Vector3 Away(Placed trap, Combatant who) => Mathf.Abs(trap.GlobalBasis.Y.Y) < 0.5f ? trap.GlobalBasis.Y : ((who.Body.GlobalPosition - Self.Body.GlobalPosition) with { Y = 0f }).Normalized();

    // Across the way the Trapper faces, up to whatever is on either side
    private Placed Wire(ref Vector3 at, Vector3 up)
    {
        bool wall = Mathf.Abs(up.Y) < 0.5f;
        Vector3 along = wall ? up : Self.Facing.Cross(Vector3.Up).Normalized(), middle = at + (wall ? up * 0.05f : Vector3.Up * 0.3f), a = middle, b;
        Area.Ray(Self, middle, middle + along * (wall ? WireLength : WireLength * 0.5f), out b, out _, out _);
        if (!wall) Area.Ray(Self, middle, middle - along * WireLength * 0.5f, out a, out _, out _);
        at = a;
        return new Placed
        {
            Source = Self, Kind = Names[1], End = b, Color = new Color(0.9f, 0.9f, 0.8f, 0.7f),
            Sprung = (p, who) => { bool fast = (who.Body.Velocity with { Y = 0f }).Length() > 2.5f; Catch(p, who, new HitInfo { Damage = fast ? 8f : 4f, Poise = 20f, Floor = fast ? 1.5f : 1f }); },
        };
    }

    // Each trap that follows another on the same foe holds and hurts more
    private void Catch(Placed trap, Combatant foe, HitInfo hit, Vector3 way = default)
    {
        int links = _links.GetValueOrDefault(foe).Count;
        if (foe.Take(hit with { Source = Self, Direction = way == Vector3.Zero ? Vector3.Up : way, Damage = hit.Damage * (1f + 0.25f * links), Root = hit.Root + 0.4f * links, Unblockable = true, On = hit.On ?? Wounds.Legs }) != HitResult.Hit) return;
        _links[foe] = (links + 1, LinkTime);
        Host.Sound("trap_snap", trap.GlobalPosition);
        CombatFx.Burst(Self.Body.GetParent(), Area.Middle(foe), links > 0 ? CombatFx.Gold : CombatFx.Steel, 20 + links * 15);
    }

    protected virtual void Fit()
    {
        if (Ripe is { } trap)
        {
            Host.Recover(0.2f);
            CombatFx.Beam(Self.Body.GetParent(), Host.Chest, trap.Middle, CombatFx.Gold, 0.2f, 0.02f);
            if (trap.Every <= 0f) trap.Spring(trap.Near(0.8f)[0]);
            return;
        }
        if (Close is not { } near) { Host.Say(Out == 0 ? "No trap is out" : "Nobody is near a trap"); return; }     // so it stays set
        if (near.Kind == Names[2])
        {
            near.Free();
            Host.Motor.Launch(Self.Facing * 5f + Vector3.Up * 9.5f, 0.2f);
            CombatFx.Ring(Self.Body.GetParent(), Self.Body.GlobalPosition, 1.6f, CombatFx.Gold);
            Host.Sound("trap_spring", Self.Body.GlobalPosition, 2f);
            return;
        }
        Materials = Mathf.Min(MostMaterials, Materials + Costs[Array.IndexOf(Names, near.Kind)]);
        _snares = Mathf.Min(3, _snares + 1);
        near.Free();
        Host.Recover(0.3f);
    }

    // A noise that foes turn and walk to. It comes from the newest trap that is out, and is thrown when there is none.
    private void Lure()
    {
        Cool("lure", LureWait);
        Host.Recover(0.25f);
        if (Mine.LastOrDefault(p => p.IsArmed) is { } trap) { Ring(trap.Middle); return; }
        Shoot(new HitInfo { Damage = 1f }, 14f, CombatFx.Gold, 0.07f, 12f, ends: (at, normal, _) => Ring(at + normal * 0.2f));
    }

    private void Ring(Vector3 at)
    {
        at = Area.Floor(Self, at);
        CombatFx.Ring(Self.Body.GetParent(), at + Vector3.Up * 0.05f, 9f, CombatFx.Gold, 0.8f);
        Host.Sound("lure", at, 2f);
        foreach (var foe in Area.Within(Self, at, 9f)) (foe.Lured, foe.LuredTo) = (6f, at);
    }

    protected static Node3D Look(Trap trap)
    {
        var look = new Node3D();
        var steel = CombatFx.Matt(new Color(0.45f, 0.45f, 0.48f), 0.8f);
        switch (trap)
        {
            case Trap.Bear:
                look.AddChild(CombatFx.Shape(new TorusMesh { InnerRadius = 0.24f, OuterRadius = 0.3f }, steel, Vector3.Up * 0.04f));
                for (int i = 0; i < 10; i++) look.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.025f, Height = 0.12f, RadialSegments = 4 }, steel, new Vector3(Mathf.Cos(i * Mathf.Tau / 10f), 0f, Mathf.Sin(i * Mathf.Tau / 10f)) * 0.27f + Vector3.Up * 0.1f));
                break;
            case Trap.Launcher:
                look.AddChild(CombatFx.Shape(new BoxMesh { Size = new Vector3(0.8f, 0.06f, 0.8f) }, CombatFx.Matt(CombatFx.Gold.Darkened(0.4f)), Vector3.Up * 0.12f));
                look.AddChild(CombatFx.Shape(new TorusMesh { InnerRadius = 0.12f, OuterRadius = 0.18f }, steel, Vector3.Up * 0.05f));
                break;
            case Trap.Grease:
                look.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 1.5f, BottomRadius = 1.7f, Height = 0.02f, Rings = 0 }, new StandardMaterial3D { AlbedoColor = new Color(0.12f, 0.1f, 0.05f), Roughness = 0.1f, Metallic = 0.3f }, Vector3.Up * 0.02f));
                break;
        }
        return look;
    }
}
