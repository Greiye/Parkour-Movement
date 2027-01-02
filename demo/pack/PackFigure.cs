using System.Linq;
using Godot;
using ParkourClasses;

// The character in the pack's screen. Armor held over them, or pointed at, is on them as a ghost. When some is put on or taken off the camera
// goes in on it and they stand with their arms out for a moment.
public partial class PackFigure : SubViewportContainer
{
    private const float ShowFor = 1.8f, Ease = 7f;

    public DemoPlayer Player { get; init; }
    public Armor Ghost { get; private set; }
    public float Shown { get; private set; }        // seconds left of showing it off

    private static readonly StandardMaterial3D Glass = new()
    {
        AlbedoColor = new(0.35f, 0.75f, 1f, 0.38f), Transparency = BaseMaterial3D.TransparencyEnum.Alpha, EmissionEnabled = true, Emission = new(0.15f, 0.4f, 0.6f), DepthDrawMode = BaseMaterial3D.DepthDrawModeEnum.Always,
    };

    private Node3D _body;
    private Skeleton3D _skeleton;
    private Camera3D _camera;
    private ArmsOut _arms;
    private Armor[] _on = [];
    private bool _head;
    private PackGear _gear;
    private Vector3 _eye = Whole;
    private static readonly Vector3 Whole = new(0f, 0.95f, 4.1f), OnBody = new(0f, 1.08f, 3.1f), OnHead = new(0f, 1.58f, 1.5f);

    public override void _Ready()
    {
        (Stretch, MouseFilter) = (true, MouseFilterEnum.Ignore);
        var room = new SubViewport { OwnWorld3D = true, Msaa3D = Viewport.Msaa.Msaa4X };
        AddChild(room);
        room.AddChild(new WorldEnvironment { Environment = new() { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new(0.11f, 0.13f, 0.17f), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = new(0.8f, 0.85f, 1f), AmbientLightEnergy = 0.6f } });
        room.AddChild(new DirectionalLight3D { RotationDegrees = new(-35f, 30f, 0f), LightEnergy = 1.2f });
        room.AddChild(_camera = new Camera3D { Position = Whole, Fov = 28f });
        room.AddChild(_body = GD.Load<PackedScene>(Outfits.Rig).Instantiate<Node3D>());
        _body.Scale = Vector3.One * (Player.VisualHeight / Player.ModelHeight);
        Outfits.Wear(_body, Player.Worn, Player.Top, Player.Leggings, Player.Classes.Kit?.Definition.Shirt);
        var clips = (AnimationPlayer)_body.FindChildren("*", "AnimationPlayer", true, false)[0];
        clips.GetAnimation("idle").LoopMode = Animation.LoopModeEnum.Linear;
        clips.Play("idle");
        _skeleton = (Skeleton3D)_body.FindChildren("*", "Skeleton3D", true, false)[0];
        _skeleton.AddChild(_arms = new ArmsOut { Name = "ArmsOut" });
        Wear(Worn(null));
        AddChild(_gear = new PackGear());
        Gear();
        Player.PackChanged += Gear;
        TreeExiting += () => Player.PackChanged -= Gear;
    }

    private void Gear() => _gear.Wear(_skeleton, Player.Bags, Player.Outside);

    public void Present(bool head) => (Shown, _head, _body.Rotation) = (ShowFor, head, Vector3.Zero);

    // Which ghost to show, what is hidden to make room for it, and what is in the hand and so not worn for now
    public void Show(Armor ghost, Armor instead, PackKind held)
    {
        var on = Worn(held?.Armor).Where(a => a.OnHead != instead?.OnHead).ToArray();
        if (!on.SequenceEqual(_on)) Wear(on);
        if (on.Contains(ghost)) ghost = null;
        if (ghost == Ghost) return;
        PlateArmor.Preview(_skeleton, Ghost = ghost, Glass);
    }

    private Armor[] Worn(Armor but) => [.. new[] { Player.Suit?.Armor, Player.Helmet?.Armor }.Where(a => a != null && a != but)];
    private void Wear(Armor[] armor) => PlateArmor.Wear(_skeleton, _on = armor);

    public override void _Process(double delta)
    {
        float dt = (float)delta, near = 1f - Mathf.Exp(-Ease * dt), turn = Input.GetAxis("look_left", "look_right");
        Shown = Mathf.Max(0f, Shown - dt);
        if (Mathf.Abs(turn) > 0.2f) _body.RotateY(turn * 3f * dt);
        _arms.Out = Mathf.Lerp(_arms.Out, Shown > 0f ? 1f : 0f, near);
        _eye = _eye.Lerp(Shown <= 0f ? Whole : _head ? OnHead : OnBody, near);
        _camera.Position = _eye;
    }
}

// An A pose over whatever the animation does: standing as it was modelled, with the arms out and halfway down
public partial class ArmsOut : SkeletonModifier3D
{
    public float Out { get; set; }
    private Quaternion[] _pose;

    public override void _ProcessModificationWithDelta(double delta)
    {
        var skeleton = GetSkeleton();
        if (skeleton == null || Out < 0.001f) return;
        if (_pose == null)
        {
            _pose = new Quaternion[skeleton.GetBoneCount()];
            for (int i = 0; i < _pose.Length; i++)
            {
                _pose[i] = skeleton.GetBoneRest(i).Basis.GetRotationQuaternion();
                string name = skeleton.GetBoneName(i);
                if (!name.EndsWith("LeftArm") && !name.EndsWith("RightArm")) continue;
                int elbow = Enumerable.Range(0, _pose.Length).First(b => skeleton.GetBoneParent(b) == i && skeleton.GetBoneName(b).EndsWith("ForeArm"));
                var rest = skeleton.GetBoneGlobalRest(i);
                Vector3 along = (skeleton.GetBoneGlobalRest(elbow).Origin - rest.Origin).Normalized();
                var swing = new Quaternion(along, new Vector3(Mathf.Sign(along.X), -1f, 0f).Normalized());
                _pose[i] = skeleton.GetBoneGlobalRest(skeleton.GetBoneParent(i)).Basis.GetRotationQuaternion().Inverse() * swing * rest.Basis.GetRotationQuaternion();
            }
        }
        for (int i = 0; i < _pose.Length; i++) skeleton.SetBonePoseRotation(i, skeleton.GetBonePoseRotation(i).Slerp(_pose[i], Out));
    }
}
