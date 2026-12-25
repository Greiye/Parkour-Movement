using Godot;
using ParkourClasses;

// A health kit lying about. Walking over it takes it, if there is room for one, and another is there after a while.
public partial class HealthKitPickup : Node3D
{
    public DemoPlayer Player { get; init; }
    [Export] public float Reach { get; set; } = 1f;
    [Export] public float Back { get; set; } = 30f;     // seconds until the next

    public bool IsThere => _gone <= 0f;
    private float _gone;
    private Node3D _box;

    public override void _Ready() { AddChild(_box = Box(1f)); _box.Position = Vector3.Up * 0.12f; }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsThere) { _gone -= (float)delta; _box.Visible = IsThere; return; }
        if (!IsInstanceValid(Player) || Player.GlobalPosition.DistanceTo(GlobalPosition) > Reach || !Player.Kits.Take()) return;
        _gone = Back;
        _box.Visible = false;
        Player.Found("Health kit");
    }

    // A white box with a red cross on top and in front
    public static Node3D Box(float size)
    {
        var box = new Node3D();
        void Part(Vector3 at, Vector3 extent, Color color) => box.AddChild(new MeshInstance3D { Position = at * size, Mesh = new BoxMesh { Size = extent * size, Material = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.6f } } });
        Color white = new(0.92f, 0.92f, 0.9f), red = new(0.8f, 0.1f, 0.1f);
        Part(Vector3.Zero, new(0.36f, 0.2f, 0.26f), white);
        Part(Vector3.Up * 0.1f, new(0.18f, 0.012f, 0.055f), red);
        Part(Vector3.Up * 0.1f, new(0.055f, 0.012f, 0.18f), red);
        Part(Vector3.Back * 0.13f, new(0.13f, 0.045f, 0.012f), red);
        Part(Vector3.Back * 0.13f, new(0.045f, 0.13f, 0.012f), red);
        return box;
    }
}

// While a kit is being used: a small one held to the belly in the left hand, moving as it winds the bandage
public partial class KitInHand : Node3D
{
    public HealthKits Kits { get; init; }
    public ParkourMovement.HandIK Ik { get; init; }
    public Skeleton3D Skeleton { get; init; }

    private float _weight, _wind;
    private int _chest = -1;
    private Node3D _box;

    public override void _Ready()
    {
        TopLevel = true;
        ProcessPriority = 60;       // after whatever else has the hands
        for (int i = 0; i < Skeleton.GetBoneCount(); i++) if (Skeleton.GetBoneName(i).EndsWith("Spine1")) _chest = i;
        AddChild(_box = HealthKitPickup.Box(0.4f));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _weight = Mathf.MoveToward(_weight, Kits.IsUsing ? 1f : 0f, dt * 5f);
        Visible = _weight > 0f && _chest >= 0;
        if (!Visible) return;
        _wind += dt * 7f;
        var self = Kits.Classes.Self;
        Vector3 ahead = self.Facing, at = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(_chest).Origin + ahead * 0.27f - Vector3.Up * 0.05f;
        Vector3 round = ahead.Cross(Vector3.Up) * Mathf.Cos(_wind) * 0.06f + Vector3.Up * Mathf.Sin(_wind) * 0.05f;
        int side = self.Limp(BodyZone.LeftArm) ? 1 : 0;
        var hand = new ParkourMovement.HandIK.Hand { Target = at + round, Weight = Mathf.SmoothStep(0f, 1f, _weight) };
        if (side == 0) Ik.Left = hand; else Ik.Right = hand;
        GlobalPosition = at + round + ahead * 0.08f;
        GlobalBasis = new Basis(Vector3.Up, Mathf.Atan2(ahead.X, ahead.Z));
    }
}
