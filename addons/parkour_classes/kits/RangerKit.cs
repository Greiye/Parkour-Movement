using System.Collections.Generic;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// A bow that works in every parkour move, and arrows that make somewhere to climb. Stay low and still for the longest shots, or run for the quickest.
public class RangerKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Ranger", 11, 1f, MoveSet.All, [], 95f, 0.9f) { Shirt = new(0.1f, 0.42f, 0.12f) };

    public override KitAction[] Actions { get; } =
    [
        new("ranger_shove", PadSlot.X), new("ranger_kickoff", PadSlot.Y), new("ranger_read", PadSlot.B), new("ranger_roll", PadSlot.RB),
        new("ranger_arrow", PadSlot.LB), new("ranger_draw", PadSlot.LT), new("ranger_loose", PadSlot.RT),
    ];

    public enum Arrow { Broadhead, Piton, Line, Blunt }
    private static readonly string[] Names = ["Broadhead", "Piton", "Line", "Blunt"];
    private static readonly int[] Most = [12, 6, 3, 4];
    private static readonly Color[] Paints = [CombatFx.Steel, CombatFx.Stone, CombatFx.Life, CombatFx.Gold];

    private const float ArrowSpeed = 45f, ArrowGravity = 4f, DrawTime = 0.9f, DrawTimeMoving = 0.6f, PerchTime = 0.9f, PerchMult = 1.25f, LineReach = 20f, Fletching = 8f;
    private static readonly Strike
        Shove = new(2f, 1.4f, 0f, 0.08f, 0.25f) { Poise = 15f, Knockback = 6f, Stun = 0.3f, Both = true },
        KickOff = new(2.1f, 1.6f, 10f, 0.1f, 0.2f) { Poise = 14f, Knockback = 6f, Clip = "front_kick", Moving = true };

    public static bool EndlessArrows { get; set; } = true;      // for the player: new ones made as they go. Off, only those picked up again
    private readonly int[] _left = [.. Most];
    private readonly List<(Projectile Arrow, Handhold Hold)> _pitons = new();
    private readonly List<Projectile> _spentHeads = new();
    private Node3D _line;
    private int _now;
    private float _draw, _perch, _fletch;

    public Arrow Nocked => (Arrow)_now;
    public int Left(Arrow arrow) => _left[(int)arrow];
    public bool Perched => _perch >= PerchTime;
    public float Drawn => _draw;

    public override bool TriggersInMotion => true;
    internal protected override bool TakesOver(PadSlot slot) => (slot == PadSlot.RT && (_draw > 0f || Held("ranger_draw"))) || base.TakesOver(slot);
    public override float MoveScale => _draw > 0f ? 0.6f : 1f;
    public override KitPose Pose => _draw > 0f ? new(KitPoseKind.Bow, _draw) : default;
    public override KitProp Prop => KitProp.Bow;

    public override string Label(PadSlot slot) => slot switch
    {
        PadSlot.X when Choosing => Names[0],
        PadSlot.Y when Choosing => Names[1],
        PadSlot.B when Choosing => Names[2],
        PadSlot.RB when Choosing => Names[3],
        PadSlot.X => "Bow shove",
        PadSlot.Y => "Kick off",
        PadSlot.B => "Read the ground",
        PadSlot.RB => "Dodge roll",
        PadSlot.LB => $"Next arrow: {Names[(_now + 1) % 4]}",
        PadSlot.LT => "Draw (hold)",
        PadSlot.RT => _draw > 0f ? "Loose" : "Snap shot",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Bow shove"), (PadSlot.Y, "Kick off: spring back"), (PadSlot.B, "Read the ground"), (PadSlot.RB, "Dodge roll"),
            (PadSlot.LB, "Next arrow: tap. Hold to pick"), (PadSlot.LT, "Draw (hold)"), (PadSlot.RT, "Snap shot")),
        PadLayer.Of("+LT", "while LT is held", (PadSlot.RT, "Loose")),
        PadLayer.Of("+LB", "while LB is held", (PadSlot.X, Names[0]), (PadSlot.Y, Names[1]), (PadSlot.B, Names[2]), (PadSlot.RB, Names[3])),
    ];
    public override string SheetNote => "Piton arrows are holds and line arrows are zip lines, for anyone.";
    public override string Status => $"{Names[_now]} {_left[_now]}/{Most[_now]}{(_draw > 0f ? $"   Draw {_draw * 100f:0}%" : "")}{(Perched ? "   PERCHED" : "")}";

    public override void Equip() { for (int i = 0; i < 4; i++) _left[i] = Most[i]; }
    public override void Exit() => (_draw, _perch) = (0f, 0f);

    public override void Unequip()
    {
        while (_pitons.Count > 0) DropPiton();
        foreach (var head in _spentHeads) if (GodotObject.IsInstanceValid(head)) head.QueueFree();
        _spentHeads.Clear();
        if (GodotObject.IsInstanceValid(_line)) _line.QueueFree();
    }

    protected override string WhyNot(string action) => action switch
    {
        "ranger_kickoff" => Wait("Kick off", "kick off"),
        "ranger_read" => Wait("Read the ground", "read"),
        _ => "",
    };

    public override void Tick(float dt, Vector3 wishDir)
    {
        _now = Choose("ranger_arrow", _now, 4, dt);
        PickUp();
        if ((EndlessArrows || !Self.IsPlayer) && (_fletch += dt) >= Fletching) { _fletch = 0f; for (int i = 0; i < 4; i++) _left[i] = Mathf.Min(_left[i] + 1, Most[i]); }

        var motor = Host.Motor;
        bool low = motor.IsProne || motor.IsCrouching || motor.IsOnLedge || motor.IsHolding;
        _perch = low && Still ? _perch + dt : 0f;

        if (Choosing) return;
        if (Dodge("ranger_roll", wishDir, d => motor.TryDodgeRoll(d, 3.5f), 0.24f)) { _draw = 0f; return; }
        if (!CanActAnywhere) { if (Self.Stunned > 0f) _draw = 0f; return; }

        if (Held("ranger_draw"))
        {
            if (_draw <= 0f && _left[_now] > 0) Host.Sound("bow_draw", Host.Chest);
            _draw = Mathf.Min(1f, _draw + dt / (motor.FreeToAct && Self.Body.IsOnFloor() ? DrawTime : DrawTimeMoving));
            Host.StayInCombat();
        }
        else _draw = 0f;
        if (Pressed("ranger_loose")) { Loose(); return; }
        if (!Host.CanAct) return;
        if (Pressed("ranger_shove")) { _draw = 0f; Striker.Begin(Shove); }
        else if (Ready("kick off") && Pressed("ranger_kickoff"))
        {
            Cool("kick off", 6f);
            _draw = 0f;
            Striker.Begin(KickOff with { OnSwing = () => motor.Launch(-Self.Facing * 7f + Vector3.Up * 4.5f, 0.25f) });
        }
        else if (Ready("read") && Pressed("ranger_read")) ReadGround();
    }

    private void Loose()
    {
        var arrow = Nocked;
        if (_left[_now] <= 0) { Host.Say($"No {arrow.ToString().ToLower()} arrows left"); Host.Recover(0.15f); return; }
        _left[_now]--;
        float draw = _draw, damage = Mathf.Lerp(8f, 26f, draw) * (Perched ? PerchMult : 1f);
        _draw = 0f;
        Host.StayInCombat();
        Host.Recover(0.22f);
        HitInfo hit = arrow switch
        {
            Arrow.Broadhead => new() { Damage = damage, Cuts = true, Poise = 6f + 10f * draw, Knockback = 1f + 2f * draw, Ranged = true },
            Arrow.Blunt => new() { Damage = 3f, Poise = 35f, Knockback = 6f + 8f * draw, Stun = 0.3f, Ranged = true },
            _ => new() { Damage = damage * 0.4f, Poise = 6f, Ranged = true },
        };
        Vector3 from = Host.Chest + Self.Facing * 0.35f, way = (Host.AimPoint(from, ArrowSpeed, ArrowGravity) - from).Normalized();
        Host.Sound("bow_shot", from, Mathf.Lerp(-3f, 2f, draw), Mathf.Lerp(1.06f, 0.96f, draw));
        Projectile.Fire(new Projectile
        {
            Source = Self, Velocity = way * ArrowSpeed, Gravity = ArrowGravity, Hit = hit, Sticks = true, Trail = Perched ? CombatFx.Gold : arrow == Arrow.Broadhead ? null : Paints[_now],
            Struck = (_, foe, result) =>
            {
                Host.Sound(result == HitResult.Hit ? "cut" : "clang", Area.Middle(foe), -2f);
                // Nothing under the feet to brace on
                if (arrow == Arrow.Blunt && result == HitResult.Hit && !foe.Body.IsOnFloor()) (foe.Floored, foe.Stunned) = (1.4f, 1.4f);
            },
            Landed = (shot, at, normal, what) => { Host.Sound(HitSounds.SurfaceOf(what) == "wood" ? "stick_wood" : "arrow_stone", at); Lodge(shot, arrow, at, normal); },
        }, from, Look(Paints[_now]));
    }

    private void Lodge(Projectile shot, Arrow arrow, Vector3 at, Vector3 normal)
    {
        if (arrow == Arrow.Piton && Mathf.Abs(normal.Y) < 0.5f)
        {
            shot.AddChild(CombatFx.Shape(new BoxMesh { Size = new Vector3(0.3f, 0.07f, 0.16f) }, CombatFx.Matt(CombatFx.Stone, 0.4f), Vector3.Back * 0.06f));
            var hold = new Handhold(at + normal * 0.02f, (normal with { Y = 0f }).Normalized());
            ParkourMotor.SharedHandholds.Add(hold);
            _pitons.Add((shot, hold));
            if (_pitons.Count > Most[1]) DropPiton();
            CombatFx.Ring(shot.GetParent(), at, 0.5f, CombatFx.Stone, 0.4f, normal);
        }
        else if (arrow == Arrow.Line) StringLine(at + normal * 0.1f);
        else if (arrow == Arrow.Broadhead) { _spentHeads.Add(shot); return; }
        if (arrow is not Arrow.Piton || Mathf.Abs(normal.Y) >= 0.5f) shot.GetTree().CreateTimer(6f).Timeout += () => { if (GodotObject.IsInstanceValid(shot)) shot.QueueFree(); };
    }

    private void DropPiton()
    {
        var (arrow, hold) = _pitons[0];
        _pitons.RemoveAt(0);
        ParkourMotor.SharedHandholds.Remove(hold);
        if (GodotObject.IsInstanceValid(arrow)) arrow.QueueFree();
    }

    // From the arrow to above where the Ranger stands
    private void StringLine(Vector3 far)
    {
        Vector3 near = Area.Floor(Self, Self.Body.GlobalPosition) + Vector3.Up * 2.35f;
        if (near.DistanceTo(far) > LineReach || Mathf.Abs(near.Y - far.Y) < near.DistanceTo(far) * 0.08f)
        {
            _left[(int)Arrow.Line]++;
            Host.Say(near.DistanceTo(far) > LineReach ? "Too far for a line" : "Too level for a line");
            CombatFx.Burst(Self.Body.GetParent(), far, CombatFx.Blood, 10);
            return;
        }
        if (GodotObject.IsInstanceValid(_line)) _line.QueueFree();
        var line = new ZipLine { End = far - near, Paint = new Color(0.55f, 0.75f, 0.4f) };
        line.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.03f, BottomRadius = 0.04f, Height = 2.35f, RadialSegments = 6 }, CombatFx.Matt(CombatFx.Stone), Vector3.Down * 1.18f));
        _line = line;
        line.Position = near;
        Self.Body.GetParent().AddChild(line);
        CombatFx.Beam(Self.Body.GetParent(), near, far, CombatFx.Life, 0.5f);
    }

    // Arrows that missed can be had back
    private void PickUp()
    {
        _spentHeads.RemoveAll(a => !GodotObject.IsInstanceValid(a) || a.IsQueuedForDeletion());
        for (int i = _spentHeads.Count - 1; i >= 0; i--)
        {
            if (_spentHeads[i].GlobalPosition.DistanceTo(Host.Chest) > 1.6f || _left[0] >= Most[0]) continue;
            _spentHeads[i].QueueFree();
            _left[0]++;
        }
    }

    // Everyone near and everything left lying for them shows through walls for a while
    private void ReadGround()
    {
        Cool("read", 8f);
        Host.Recover(0.3f);
        Vector3 here = Self.Body.GlobalPosition;
        CombatFx.Ring(Self.Body.GetParent(), here + Vector3.Up * 0.1f, 18f, CombatFx.Life, 0.9f);
        void Show(Node3D on, string text, float up)
        {
            var mark = new Label3D { Text = text, Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, FixedSize = true, PixelSize = 0.0012f, FontSize = 40, Modulate = CombatFx.Life, OutlineSize = 10, Position = Vector3.Up * up };
            on.AddChild(mark);
            mark.GetTree().CreateTimer(6f).Timeout += () => { if (GodotObject.IsInstanceValid(mark)) mark.QueueFree(); };
        }
        foreach (var foe in Host.Foes(18f)) { foe.Marked = 6f; Show(foe.Body, $"{foe.Body.GlobalPosition.DistanceTo(here):0} m", 2.4f); }
        foreach (var node in Self.GetTree().GetNodesInGroup(Placed.Group))
            if (node is Placed placed && placed.Source.Team != Self.Team && placed.GlobalPosition.DistanceTo(here) < 18f) Show(placed, "trap", 0.5f);
    }

    internal static Node3D Look(Color head)
    {
        var arrow = new Node3D();
        arrow.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0.012f, BottomRadius = 0.012f, Height = 0.75f, RadialSegments = 5 }, CombatFx.Matt(new Color(0.75f, 0.6f, 0.4f)), Vector3.Back * 0.37f, new Vector3(90f, 0f, 0f)));
        arrow.AddChild(CombatFx.Shape(new CylinderMesh { TopRadius = 0f, BottomRadius = 0.035f, Height = 0.12f, RadialSegments = 5 }, CombatFx.Matt(head, 0.6f), Vector3.Forward * 0.04f, new Vector3(-90f, 0f, 0f)));
        arrow.AddChild(CombatFx.Shape(new BoxMesh { Size = new Vector3(0.09f, 0.004f, 0.14f) }, CombatFx.Matt(new Color(0.9f, 0.9f, 0.88f)), Vector3.Back * 0.68f));
        return arrow;
    }
}
