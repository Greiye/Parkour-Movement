using Godot;

namespace ParkourMovement;

// A small marker on the ledge, wall or rail that pressing jump would use: white when the character can do it, amber when
// it is beyond them and may fail.
[GlobalClass]
public partial class MoveHint : CanvasLayer
{
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public bool Enabled { get; set; } = true;
    [Export] public float Size { get; set; } = 7f;

    public ParkourMotor.NextMove? Next { get; private set; }

    private Control _mark;
    private Vector3 _at;
    private float _fade, _time;
    private bool _sure;
    private int _wait;

    // Peek() runs the moves' start checks, which is hundreds of raycasts (each
    // IntersectRay allocates a Dictionary): ~27 KB/frame at 15 Hz standing still.
    // The answer cannot change while the body, facing, velocity and wish stand
    // still, so skip the peek then; force one a second anyway in case the world moved.
    private Vector3 _peekPos, _peekVel, _peekWish;
    private float _peekYaw;
    private int _peekRating, _sincePeek;
    private bool _peekedOnce;

    public override void _Ready()
    {
        AddChild(_mark = new Control { MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false });
        _mark.Draw += Paint;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!Enabled) { Next = null; return; }
        if (--_wait > 0) return;
        _wait = 4;
        var body = Motor.Body;
        if (_peekedOnce && ++_sincePeek < 15
            && body.GlobalPosition.DistanceSquaredTo(_peekPos) < 0.0001f
            && Mathf.Abs(Mathf.AngleDifference(body.GlobalRotation.Y, _peekYaw)) < 0.01f
            && body.Velocity.DistanceSquaredTo(_peekVel) < 0.0025f
            && Motor.WishDirection.DistanceSquaredTo(_peekWish) < 0.0025f
            && Motor.Row.Rating == _peekRating) return;
        _sincePeek = 0;
        _peekedOnce = true;
        _peekPos = body.GlobalPosition;
        _peekYaw = body.GlobalRotation.Y;
        _peekVel = body.Velocity;
        _peekWish = Motor.WishDirection;
        _peekRating = Motor.Row.Rating;
        Next = Motor.Peek();
        if (Next is not { } next) return;
        if (_fade <= 0f || _at.DistanceTo(next.Point) > 1.5f) _at = next.Point;
        _sure = next.Sure;
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _time += dt;
        _fade = Mathf.MoveToward(_fade, Next != null ? 1f : 0f, dt * (Next != null ? 8f : 5f));
        var camera = GetViewport().GetCamera3D();
        _mark.Visible = _fade > 0f && camera != null && !camera.IsPositionBehind(_at);
        if (!_mark.Visible) return;
        if (Next is { } next) _at = _at.Lerp(next.Point, 1f - Mathf.Exp(-18f * dt));
        _mark.Position = camera.UnprojectPosition(_at);
        _mark.QueueRedraw();
    }

    private void Paint()
    {
        float s = Size * (1f + 0.08f * Mathf.Sin(_time * 5f)) * (1.4f - 0.4f * _fade);
        Vector2[] ring = { new(0f, -s), new(s, 0f), new(0f, s), new(-s, 0f), new(0f, -s) };
        _mark.DrawPolyline(ring, new Color(0f, 0f, 0f, 0.5f * _fade), 5f, true);
        _mark.DrawPolyline(ring, new Color(_sure ? Colors.White : new Color(1f, 0.72f, 0.25f), 0.95f * _fade), 2f, true);
        _mark.DrawCircle(Vector2.Zero, 1.6f, new Color(_sure ? Colors.White : new Color(1f, 0.72f, 0.25f), _fade));
    }
}
