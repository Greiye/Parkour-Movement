using Godot;

// Two leaves in a doorway 2 m wide and 2.5 m high. Shut, nobody gets through.
public partial class CampaignDoor : StaticBody3D
{
    private const float Width = 2f, Height = 2.5f, Thick = 0.12f;
    private readonly CollisionShape3D _shut = new() { Shape = new BoxShape3D { Size = new(Width, Height, 0.3f) }, Position = Vector3.Up * Height * 0.5f };
    private readonly Node3D[] _leaves = new Node3D[2];
    private Tween _swing;
    private bool _open;

    public bool Open
    {
        get => _open;
        set
        {
            _shut.Disabled = value;
            if (_open == value) return;
            _open = value;
            _swing?.Kill();
            _swing = CreateTween().SetParallel().SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
            for (int i = 0; i < 2; i++) _swing.TweenProperty(_leaves[i], "rotation:y", value ? (i == 0 ? -1f : 1f) * 1.75f : 0f, 0.45f);
        }
    }

    public override void _Ready()
    {
        SetMeta("surface", "wood");
        AddChild(_shut);
        var wood = TavernCampaign.Paint(new(0.36f, 0.21f, 0.11f));
        var band = TavernCampaign.Paint(new(0.12f, 0.12f, 0.13f));
        for (int i = 0; i < 2; i++)
        {
            float way = i == 0 ? 1f : -1f, half = Width * 0.5f;
            AddChild(_leaves[i] = new Node3D { Position = Vector3.Left * way * half });
            void Board(Material paint, Vector3 at, Vector3 size) => _leaves[i].AddChild(new MeshInstance3D { Position = at with { X = at.X * way }, Mesh = new BoxMesh { Size = size, Material = paint } });
            Board(wood, new(half * 0.5f, Height * 0.5f, 0f), new(half - 0.02f, Height - 0.02f, Thick));
            foreach (float y in new[] { 0.4f, 2.05f }) Board(band, new(half * 0.45f, y, 0f), new(half * 0.88f, 0.1f, Thick + 0.03f));
            Board(band, new(half - 0.14f, 1.1f, 0f), new(0.05f, 0.26f, Thick + 0.1f));
        }
    }
}
