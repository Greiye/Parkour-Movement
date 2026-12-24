using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// A bit of everyone: a bow, a blade, a bolt and a snare, each a lighter version of a specialist's. Using one tool right after another is what pays.
public class GeneralistKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Generalist", 9, 1f, MoveSet.All, [], 105f) { Shirt = new(0.5f, 0.5f, 0.52f) };

    public override KitAction[] Actions { get; } =
    [
        new("general_light", PadSlot.X), new("general_heavy", PadSlot.Y), new("general_shove", PadSlot.B), new("general_roll", PadSlot.RB),
        new("general_tool", PadSlot.LB), new("general_back", PadSlot.LT), new("general_use", PadSlot.RT),
    ];

    public enum Tool { Bow, Blade, Bolt, Snare }
    private static readonly string[] Names = ["Bow", "Blade", "Bolt", "Snare"], Lights = ["Quick shot", "Cut", "Bolt", "Snare"], Heavies = ["Power shot", "Heavy cut", "Nova", "Throw a snare"];
    private const float SwapTime = 0.4f, FollowTime = 1.5f, FollowMult = 0.3f, MostMaterials = 8f, SnareCost = 2f;
    private const int MostSnares = 4, MostFollow = 2;
    private static readonly Strike
        Cut = new(1.7f, 1.8f, 10f, 0.12f, 0.24f) { Poise = 8f, Blade = true },
        HeavyCut = new(1.85f, 1.6f, 18f, 0.26f, 0.36f) { Poise = 16f, Knockback = 3f, Blade = true },
        Shove = new(1.8f, 1.4f, 0f, 0.08f, 0.25f) { Poise = 14f, Knockback = 6f, Stun = 0.3f, Both = true };

    private int _tool = 1, _before, _last = -1, _follow;
    private float _followLeft;

    public Tool Now => (Tool)_tool;
    public int Follow => _follow;
    public float Materials { get; private set; } = MostMaterials;
    private float Mult(int tool) => 1f + FollowMult * (tool != _last && _followLeft > 0f ? Mathf.Min(_follow + 1, MostFollow) : 0);

    public override bool TriggersInMotion => true;
    public override KitProp Prop => Now switch { Tool.Bow => KitProp.Bow, Tool.Blade => KitProp.Hatchet, Tool.Bolt => KitProp.Staff, _ => KitProp.None };
    public override bool Aims => Now is Tool.Bow or Tool.Bolt;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X when Choosing => Names[0],
        PadSlot.Y when Choosing => Names[1],
        PadSlot.B when Choosing => Names[2],
        PadSlot.RB when Choosing => Names[3],
        PadSlot.X => Lights[_tool],
        PadSlot.Y => Heavies[_tool],
        PadSlot.B => "Shove",
        PadSlot.RB => "Dodge roll",
        PadSlot.LB => $"Next tool: {Names[(_tool + 1) % 4].ToLower()}",
        PadSlot.LT => $"Last tool: {Names[_before].ToLower()}",
        PadSlot.RT => $"Use: {Names[_tool].ToLower()}",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Quick shot, cut, bolt or snare"), (PadSlot.Y, "Power shot, heavy cut, nova or thrown snare"), (PadSlot.B, "Shove"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "Next tool: tap. Hold to pick"), (PadSlot.LT, "Last tool: swap back"), (PadSlot.RT, "Use: the tool in hand, in any move")),
        PadLayer.Of("+LB", "while LB is held", (PadSlot.X, Names[0]), (PadSlot.Y, Names[1]), (PadSlot.B, Names[2]), (PadSlot.RB, Names[3])),
    ];
    public override string SheetNote => "A different tool within a second and a half hits 30% harder, and the third 60%.";
    public override string Status => $"{Names[_tool]}   Materials {Materials:0}{(_followLeft > 0f ? $"   FOLLOW UP +{FollowMult * 100f * Mathf.Min(_follow + 1, MostFollow):0}% with another tool" : "")}";

    public override void Equip() => Materials = MostMaterials;
    public override void Unequip() { foreach (var snare in Placed.Of(Self).ToList()) snare.QueueFree(); }
    public override void Exit() => (_follow, _followLeft, _last) = (0, 0f, -1);

    public override void Tick(float dt, Vector3 wishDir)
    {
        Materials = Mathf.Min(MostMaterials, Materials + 0.25f * dt);
        if (_followLeft > 0f && (_followLeft -= dt) <= 0f) (_follow, _last) = (0, -1);
        Swap(Choose("general_tool", _tool, 4, dt));
        if (Choosing) return;
        if (Pressed("general_back")) Swap(_before);
        if (Dodge("general_roll", wishDir, d => Host.Motor.TryDodgeRoll(d, 3f), 0.22f)) return;
        if (!CanActAnywhere) return;
        if (Pressed("general_use")) { Use(false); return; }
        if (!Host.CanAct) return;
        if (Pressed("general_light")) Use(false);
        else if (Pressed("general_heavy")) Use(true);
        else if (Pressed("general_shove")) Striker.Begin(Shove);
    }

    private void Swap(int tool)
    {
        if (tool == _tool) return;
        (_before, _tool) = (_tool, tool);
        Host.Recover(SwapTime);
        Host.Sound("clang", Host.Chest, -14f, 1.6f);
    }

    private void Use(bool heavy)
    {
        float mult = Mult(_tool), cost = (heavy ? 14f : 7f) * (Now == Tool.Snare ? 0.5f : 1f);
        if (Now == Tool.Snare && Materials < SnareCost) { Host.Say($"Needs {SnareCost:0} materials"); Host.Recover(0.15f); return; }
        if (!Self.Spend(cost)) return;
        if (mult > 1f) CombatFx.Burst(Self.Body, Host.Chest, CombatFx.Gold, 16, 2f);
        (_follow, _last, _followLeft) = (_last >= 0 && _last != _tool ? Mathf.Min(_follow + 1, MostFollow) : 0, _tool, FollowTime);
        switch (Now)
        {
            case Tool.Bow:
                Host.Recover(heavy ? 0.6f : 0.35f);
                Host.Sound("swing", Host.Chest, -2f, 1.5f);
                Shoot(new HitInfo { Cuts = true, Damage = (heavy ? 17f : 8f) * mult, Poise = heavy ? 12f : 5f, Knockback = heavy ? 3f : 1f }, 42f, CombatFx.Steel, 0.07f, 4f, look: RangerKit.Look(CombatFx.Steel));
                break;
            case Tool.Blade:
                var strike = heavy ? HeavyCut : Cut;
                Striker.Begin(strike with { Damage = strike.Damage * mult, Moving = InMotion });
                break;
            case Tool.Bolt:
                Host.Recover(heavy ? 0.5f : 0.35f);
                if (heavy) Blast(Self.Body.GlobalPosition + Vector3.Up * 0.8f, 3f, new HitInfo { Damage = 10f * mult, Poise = 12f, Knockback = 8f }, CombatFx.Arcane);
                else Shoot(new HitInfo { Damage = 7f * mult, Poise = 5f, Burn = 1.5f }, 28f, CombatFx.Fire, 0.08f);
                break;
            default:
                Materials -= SnareCost;
                Host.Recover(0.35f);
                // Thrown when there is nothing to put it on
                Vector3 wall = default, up = default;
                if (heavy || (InMotion && !Touching(1.3f, out wall, out up))) Shoot(new HitInfo { Damage = 2f }, 14f, CombatFx.Stone, 0.09f, 12f, ends: (at, normal, foe) => Set(foe != null ? Area.Floor(Self, at) : at, foe != null ? Vector3.Up : normal, mult));
                else if (!InMotion) Set(Area.Floor(Self, Self.Body.GlobalPosition + Self.Facing * 1.1f), Vector3.Up, mult);
                else Set(wall, up, mult);
                break;
        }
    }

    private bool InMotion => !Host.Motor.FreeToAct || !Self.Body.IsOnFloor();

    private void Set(Vector3 at, Vector3 up, float mult)
    {
        Host.Sound("clang", at, -8f, 1.4f);
        var look = CombatFx.Shape(new TorusMesh { InnerRadius = 0.26f, OuterRadius = 0.3f }, CombatFx.Matt(CombatFx.Stone), Vector3.Up * 0.04f);
        Placed.Put(new Placed
        {
            Source = Self, Kind = "snare", Radius = 0.7f, Color = CombatFx.Stone,
            Sprung = (_, who) => { who.Take(new HitInfo { Source = Self, Damage = 7f * mult, Poise = 10f, Root = 1.5f, Direction = Vector3.Up, On = Wounds.Legs }); Host.Sound("clang", Area.Middle(who)); },
        }, at, look, up);
        Placed.Limit(Self, MostSnares, "snare");
    }
}
