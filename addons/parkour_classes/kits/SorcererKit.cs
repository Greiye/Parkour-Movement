using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Gathers raw power while moving, faster at speed, and lets it go at the right moment. Held too long it bursts in the hand.
public class SorcererKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Sorcerer", 12, 1f, MoveSet.All, [], 90f, 0.9f) { Shirt = new(0.42f, 0.12f, 0.65f) };

    public override KitAction[] Actions { get; } =
    [
        new("sorcerer_bolt", PadSlot.X), new("sorcerer_ignite", PadSlot.Y), new("sorcerer_push", PadSlot.B), new("sorcerer_step", PadSlot.RB),
        new("sorcerer_shape", PadSlot.LB), new("sorcerer_blink", PadSlot.LT), new("sorcerer_gather", PadSlot.RT),
    ];

    public enum Form { Bolt, Nova, Cone }
    private static readonly string[] Names = ["Bolt", "Nova", "Cone"];
    private const float MostMana = 100f, Regrowth = 9f, GatherTime = 1.2f, SweetFrom = 0.85f, Over = 1.5f, Burst = 2f, BlinkReach = 3.25f, BlinkWait = 1.2f, BoltSpeed = 30f;

    private int _form;
    private float _burning;
    private bool _gathering, _magic;
    private MeshInstance3D _ring, _goal;
    private StandardMaterial3D _paint;

    public Form Now => (Form)_form;
    public float Mana { get; private set; } = MostMana;
    public float Ring { get; private set; }         // 1 is full. On to 1.5 is overcharged, 2 bursts
    public bool Sweet => Ring is >= SweetFrom and <= 1f;
    public bool Overcharged => Ring >= Over;

    public override bool TriggersInMotion => true;
    public override float MoveScale => _gathering ? 0.9f : 1f;
    public override KitPose Pose => _gathering ? new(KitPoseKind.Cast, Mathf.Min(1f, 0.4f + Ring)) : default;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X when Choosing => Names[0],
        PadSlot.Y when Choosing => Names[1],
        PadSlot.B when Choosing => Names[2],
        PadSlot.X => "Quick bolt",
        PadSlot.Y => "Set alight",
        PadSlot.B => "Push",
        PadSlot.RB => "Sidestep",
        PadSlot.LB => $"Next shape: {Names[(_form + 1) % 3]}",
        PadSlot.LT => "Blink",
        PadSlot.RT => _gathering ? $"Release: {Names[_form].ToLower()}" : "Gather (hold)",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Quick bolt: feeds the ring"), (PadSlot.Y, "Set alight: the next spell burns"), (PadSlot.B, "Push"), (PadSlot.RB, "Sidestep"),
            (PadSlot.LB, "Next shape: tap. Hold to pick"), (PadSlot.LT, "Blink"), (PadSlot.RT, "Gather (hold), let go to cast")),
        PadLayer.Of("+LB", "while LB is held", (PadSlot.X, Names[0]), (PadSlot.Y, Names[1]), (PadSlot.B, Names[2])),
    ];
    public override string SheetNote => "The ring fills faster the faster you go. Let go on the gold.";
    public override string Status => $"Mana {Mana:0}   {Names[_form]}{(Ring > 0f ? $"   Ring {Ring * 100f:0}%{(Overcharged ? " OVERCHARGED" : Sweet ? " NOW" : "")}" : "")}{(_burning > 0f ? "   ALIGHT" : "")}";

    public override void Equip()
    {
        Mana = MostMana;
        _paint = CombatFx.Glow(CombatFx.Arcane);
        _ring = CombatFx.Shape(new TorusMesh { InnerRadius = 0.93f, OuterRadius = 1f }, _paint, Vector3.Up * 0.08f);
        _goal = CombatFx.Shape(new TorusMesh { InnerRadius = 0.97f, OuterRadius = 1f }, CombatFx.Glow(new Color(CombatFx.Gold, 0.5f)), Vector3.Up * 0.07f);
        Self.Body.AddChild(_ring);
        Self.Body.AddChild(_goal);
        _ring.Visible = _goal.Visible = false;
    }

    public override void Unequip() { Drop(); _ring.QueueFree(); _goal.QueueFree(); }
    public override void Exit() => Drop();

    private void Drop()
    {
        if (_gathering) Host.Motor.AllowMagic = _magic;
        (_gathering, Ring) = (false, 0f);
        if (_ring != null) _ring.Visible = _goal.Visible = false;
    }

    private string Needs(float mana) => Mana < mana ? $"Needs {mana:0} mana" : "";
    protected override string WhyNot(string action) => action switch
    {
        "sorcerer_blink" => !Ready("blink") ? Wait("Blink", "blink") : Needs(12f),
        "sorcerer_push" => !Ready("push") ? Wait("Push", "push") : Needs(10f),
        "sorcerer_bolt" => Needs(4f),
        "sorcerer_ignite" => Needs(15f),
        "sorcerer_gather" => Needs(8f),
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        _form = Choose("sorcerer_shape", _form, 3, dt);
        Mana = Mathf.Min(MostMana, Mana + (_gathering ? 0f : Regrowth) * dt);
        _burning = Mathf.Max(0f, _burning - dt);
        if (Self.Stunned > 0f) { Drop(); return; }
        if (Ready("blink") && Mana >= 12f && Host.TriggersLive && Pressed("sorcerer_blink")) { Blink(wishDir); return; }

        if (Held("sorcerer_gather") && !Choosing && (_gathering || (CanActAnywhere && Mana >= 8f))) { Gather(dt); }
        else if (_gathering) { Release(); return; }

        if (Choosing) return;
        if (Dodge("sorcerer_step", wishDir, DodgeRules.Robes, 0.18f)) return;
        if (!Host.CanAct) return;
        if (Mana >= 4f && Pressed("sorcerer_bolt"))
        {
            Mana -= 4f;
            Host.Recover(0.24f);
            Host.Sound("spell_bolt", Host.Chest, -3f);
            Shoot(new HitInfo { Damage = 4f, Poise = 3f, Burn = _burning > 0f ? 1.5f : 0f }, BoltSpeed, _burning > 0f ? CombatFx.Fire : CombatFx.Arcane, 0.06f);
            if (_gathering) Ring = Mathf.Min(1f, Ring + 0.1f);
        }
        else if (Mana >= 15f && Pressed("sorcerer_ignite"))
        {
            (Mana, _burning) = (Mana - 15f, 6f);
            CombatFx.Burst(Self.Body, Host.Chest, CombatFx.Fire, 24, 2f);
        }
        else if (Ready("push") && Mana >= 10f && Pressed("sorcerer_push"))
        {
            Mana -= 10f;
            Cool("push", 4f);
            Host.Recover(0.3f);
            Blast(Host.Chest, 3f, new HitInfo { Damage = 3f, Poise = 15f, Knockback = 11f, Stun = 0.2f }, CombatFx.Wind, 2f);
        }
    }

    private void Gather(float dt)
    {
        var motor = Host.Motor;
        if (!_gathering) { (_gathering, _magic, Ring) = (true, motor.AllowMagic, 0f); motor.AllowMagic = true; }
        Host.StayInCombat();
        float rate = 1f + Mathf.Clamp((Self.Body.Velocity.Length() - 2f) / 2f, 0f, 2.5f);   // moving gathers faster: a wall run fills it before the run ends
        Ring += dt / GatherTime * (Ring < 1f ? rate : 0.7f);
        if (Ring >= Burst)
        {
            CombatFx.Burst(Self.Body.GetParent(), Host.Chest, CombatFx.Arcane, 60, 7f);
            Host.Sound("spell_burst", Host.Chest, 2f, 0.85f);
            Mana = Mathf.Max(0f, Mana - 40f);
            Drop();
            Self.Suffer(Mathf.Min(15f, Self.Health - 1f));
            Self.Stunned = 0.6f;
            return;
        }
        _ring.Visible = _goal.Visible = true;
        _ring.Scale = Vector3.One * Mathf.Lerp(0.3f, 1f, Ring);
        _paint.AlbedoColor = Overcharged ? CombatFx.Blood : Sweet ? CombatFx.Gold : _burning > 0f ? CombatFx.Fire : CombatFx.Arcane;
    }

    private void Release()
    {
        float ring = Mathf.Min(Ring, 1f), power = Mathf.Lerp(6f, 28f, ring) * (Sweet ? 1.25f : 1f);
        bool over = Overcharged, sweet = Sweet;
        Drop();
        Mana = Mathf.Max(0f, Mana - 6f - 18f * ring);
        Host.Recover(0.25f);
        var color = _burning > 0f ? CombatFx.Fire : over ? CombatFx.Blood : sweet ? CombatFx.Gold : CombatFx.Arcane;
        var hit = new HitInfo { Damage = power, Poise = power * 0.7f, Knockback = 2f + 4f * ring, Burn = _burning > 0f ? 3f : 0f };
        Host.Sound(_burning > 0f ? "spell_fire" : "spell_cast", Host.Chest, sweet ? 1f : -1f, sweet ? 1.12f : 0.95f);
        _burning = 0f;
        switch (Now)
        {
            case Form.Bolt: Shoot(hit, BoltSpeed, color, 0.08f + 0.12f * ring, pierces: over ? 3 : 0); break;
            case Form.Nova: Blast(Self.Body.GlobalPosition + Vector3.Up * 0.8f, 2f + 2f * ring, hit with { Damage = power * 0.7f, Knockback = 8f, Floor = over ? 1.3f : 0f }, color); break;
            default: Blast(Host.Chest, (over ? 9f : 4.5f) * (0.6f + 0.4f * ring), hit with { Damage = power * 0.85f }, color, 1.1f); break;
        }
        if (over) Self.Suffer(Mathf.Min(6f, Self.Health - 1f));
    }

    // A short hop through the air that keeps all of its speed, and makes the next wall run fresh
    private void Blink(Vector3 wishDir)
    {
        var motor = Host.Motor;
        var body = Self.Body;
        Mana -= 12f;
        Cool("blink", BlinkWait);
        Vector3 from = body.GlobalPosition, speed = body.Velocity;
        if (motor.IsOnLedge || motor.IsHolding)
        {
            Vector3 over = -motor.LedgeNormal;
            motor.Launch(Vector3.Up, 0.05f);
            body.MoveAndCollide(Vector3.Up * 2.5f);
            body.MoveAndCollide((over with { Y = 0f }).Normalized() * 1f);
        }
        else
        {
            Vector3 way = wishDir.LengthSquared() > 0.01f ? wishDir : (speed with { Y = 0f }).Length() > 3f ? speed with { Y = 0f } : Host.LookFlat;
            body.MoveAndCollide(way.Normalized() * BlinkReach);
            body.Velocity = speed;
        }
        motor.ResetAirCounters();
        Self.Invulnerable = Mathf.Max(Self.Invulnerable, 0.15f);
        Host.StayInCombat();
        CombatFx.Beam(body.GetParent(), from + Vector3.Up, body.GlobalPosition + Vector3.Up, CombatFx.Arcane, 0.4f, 0.12f);
        CombatFx.Burst(body.GetParent(), from + Vector3.Up, CombatFx.Arcane, 30, 3f);
        CombatFx.Burst(body.GetParent(), body.GlobalPosition + Vector3.Up, CombatFx.Arcane, 30, 3f);
        Host.Sound("spell_blink", body.GlobalPosition + Vector3.Up);
    }
}
