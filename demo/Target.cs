using Godot;
using ParkourWeapons;

// A practice target: falls back when it has taken enough, then stands up again.
public partial class Target : StaticBody3D, IDamageable
{
    [Export] public float Health { get; set; } = 60f;

    [Export] public float Travel { get; set; }              // slides this far to each side, metres
    [Export] public float Period { get; set; } = 4f;        // seconds there and back

    public int Hits { get; private set; }
    public bool IsDown { get; private set; }

    private float _left;
    private StandardMaterial3D _paint;

    public override void _Ready()
    {
        _left = Health;
        SetMeta("surface", "metal");
        _middle = Position;
        _side = Basis.X.Normalized();
        if (Travel > 0f)
        {
            var rail = new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(Travel * 2f + 0.6f, 0.04f, 0.2f), Material = new StandardMaterial3D { AlbedoColor = new Color(0.2f, 0.2f, 0.22f) } }, TopLevel = true };
            AddChild(rail);
            rail.GlobalTransform = GlobalTransform.Translated(Vector3.Up * 0.02f);
        }
        _paint = new StandardMaterial3D { AlbedoColor = new Color(0.85f, 0.3f, 0.25f) };
        AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new Vector3(0.5f, 1.7f, 0.12f) }, Position = Vector3.Up * 0.85f });
        AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new Vector3(0.5f, 1.35f, 0.12f), Material = _paint }, Position = Vector3.Up * 0.675f });
        AddChild(new MeshInstance3D { Mesh = new SphereMesh { Radius = 0.16f, Height = 0.32f, Material = _paint }, Position = Vector3.Up * 1.54f });
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Travel <= 0f || IsDown) return;
        _time += (float)delta;
        Position = _middle + _side * Travel * Mathf.Sin(_time * Mathf.Tau / Period);
    }

    private Vector3 _middle, _side;
    private float _time;

    public float TakeHit(float damage, Vector3 point, Vector3 direction)
    {
        if (IsDown) return 0f;
        Hits++;
        _left -= damage;
        _paint.AlbedoColor = Colors.White;
        var tween = CreateTween();
        tween.TweenProperty(_paint, "albedo_color", new Color(0.85f, 0.3f, 0.25f), 0.25);
        if (_left > 0f) return damage;
        IsDown = true;
        float back = GlobalBasis.Z.Dot(direction) > 0f ? 1f : -1f;
        tween.TweenProperty(this, "rotation:x", back * 1.5f, 0.3).SetTrans(Tween.TransitionType.Quad).SetEase(Tween.EaseType.In);
        tween.TweenInterval(2.0);
        tween.TweenProperty(this, "rotation:x", 0f, 0.6);
        tween.TweenCallback(Callable.From(() => { IsDown = false; _left = Health; }));
        return damage;
    }
}
