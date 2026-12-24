using Godot;
using ParkourWeapons;

// Two wheels of five paddles on a turning arm. A hit folds a paddle back and counts on its wheel;
// once all five are down, that wheel stands them up again.
public partial class SpinnerTarget : Node3D
{
    [Export] public float ArmSpeed { get; set; } = 0.35f;       // radians per second
    [Export] public float WheelSpeed { get; set; } = 1.1f;

    public int[] Score { get; } = new int[2];
    public Paddle[][] Paddles { get; } = { new Paddle[5], new Paddle[5] };

    private Node3D _arm;
    private readonly Node3D[] _wheels = new Node3D[2];
    private readonly Label3D[] _counts = new Label3D[2];
    private static readonly Color[] Paints = { new(0.15f, 0.4f, 0.9f), new(0.85f, 0.15f, 0.15f) };

    public override void _Ready()
    {
        var black = new StandardMaterial3D { AlbedoColor = new Color(0.08f, 0.08f, 0.09f), Roughness = 0.6f };
        var post = new StaticBody3D();
        AddChild(post);
        post.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.16f, 2f, 0.12f) }, Position = new Vector3(0f, 1f, 0.12f) });
        post.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.16f, 2f, 0.12f), Material = black }, Position = new Vector3(0f, 1f, 0.12f) });
        post.AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.4f, BottomRadius = 0.45f, Height = 0.12f, Material = black }, Position = new Vector3(0f, 0.06f, 0.12f) });

        AddChild(_arm = new Node3D { Position = Vector3.Up * 2f, Rotation = new Vector3(0f, 0f, 0.5f) });
        _arm.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(1.4f, 0.12f, 0.06f), Material = black } });
        for (int i = 0; i < 2; i++)
        {
            _arm.AddChild(_wheels[i] = new Node3D { Position = new Vector3(i == 0 ? -0.8f : 0.8f, 0f, -0.05f) });
            _wheels[i].AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = 0.22f, BottomRadius = 0.22f, Height = 0.08f, Material = black }, Rotation = new Vector3(Mathf.Pi / 2f, 0f, 0f) });
            for (int k = 0; k < 5; k++)
            {
                var spoke = new Node3D { Rotation = new Vector3(0f, 0f, Mathf.Tau * k / 5f) };
                _wheels[i].AddChild(spoke);
                spoke.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.05f, 0.2f, 0.03f), Material = black }, Position = Vector3.Up * 0.28f });
                int wheel = i;
                Paddles[i][k] = new Paddle { Position = Vector3.Up * 0.36f, Paint = Paints[i], Struck = () => Count(wheel) };
                spoke.AddChild(Paddles[i][k]);
            }
            AddChild(_counts[i] = new Label3D { Text = "0", PixelSize = 0.004f, FontSize = 48, OutlineSize = 0, Modulate = new Color(1f, 0.35f, 0.25f), Rotation = new Vector3(0f, Mathf.Pi, 0f) });
        }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        _arm.RotateZ(ArmSpeed * dt);
        for (int i = 0; i < 2; i++)
        {
            _wheels[i].RotateZ((i == 0 ? -1f : 1f) * WheelSpeed * dt);
            _counts[i].Position = _arm.Transform * _wheels[i].Position + Vector3.Forward * 0.05f; // the number stays upright
        }
    }

    private void Count(int wheel)
    {
        _counts[wheel].Text = (++Score[wheel]).ToString();
        if (System.Array.Exists(Paddles[wheel], p => !p.IsDown)) return;
        var wait = CreateTween();
        wait.TweenInterval(1.5);
        wait.TweenCallback(Callable.From(() => { foreach (var p in Paddles[wheel]) p.StandUp(); }));
    }
}

// On physics layer 2, so shots and knives hit it but nobody bumps into it or grabs it.
public partial class Paddle : AnimatableBody3D, IDamageable
{
    public Color Paint { get; set; }
    public System.Action Struck { get; set; }
    public bool IsDown { get; private set; }

    private CollisionShape3D _shape;

    public override void _Ready()
    {
        SetMeta("surface", "metal");
        SyncToPhysics = false; // moved by the wheel it is on
        CollisionLayer = 2;
        CollisionMask = 0;
        var flat = new Vector3(Mathf.Pi / 2f, 0f, 0f);
        AddChild(_shape = new CollisionShape3D { Shape = new CylinderShape3D { Radius = 0.17f, Height = 0.05f }, Position = Vector3.Up * 0.17f, Rotation = flat });
        var rings = new[] { (0.17f, Paint), (0.13f, Colors.White), (0.09f, Paint), (0.045f, new Color(1f, 0.8f, 0.1f)) };
        for (int i = 0; i < rings.Length; i++)
        {
            var paint = new StandardMaterial3D { AlbedoColor = rings[i].Item2 };
            AddChild(new MeshInstance3D { Mesh = new CylinderMesh { TopRadius = rings[i].Item1, BottomRadius = rings[i].Item1, Height = 0.03f + i * 0.006f, Material = paint }, Position = Vector3.Up * 0.17f, Rotation = flat });
        }
    }

    public Vector3 Centre => GlobalTransform * _shape.Position;

    public float TakeHit(float damage, Vector3 point, Vector3 direction)
    {
        if (IsDown) return 0f;
        IsDown = true;
        float back = GlobalBasis.Z.Dot(direction) > 0f ? 1f : -1f;
        CreateTween().TweenProperty(this, "rotation:x", back * 1.4f, 0.12);
        Struck?.Invoke();
        return damage;
    }

    public void StandUp()
    {
        CreateTween().TweenProperty(this, "rotation:x", 0f, 0.3);
        IsDown = false;
    }
}
