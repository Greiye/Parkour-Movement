using System.Linq;
using Godot;

// The training grounds from above: every obstacle, every station and the player. Pick a station with the stick, the arrows or the mouse.
public partial class GroundsMap : Control
{
    public DemoPlayer Player { get; init; }
    public Node Course { get; init; }
    public System.Action<int> Chosen { get; init; }
    public int Picked { get; private set; }

    private Rect2 _ground;
    private Rect2[] _blocks = [];

    public override void _Ready()
    {
        CustomMinimumSize = new Vector2(520f, 500f);
        FocusMode = FocusModeEnum.All;
        foreach (var s in TestStations.All) _ground = _ground.Size == Vector2.Zero ? new Rect2(Flat(s.Position), Vector2.One) : _ground.Expand(Flat(s.Position));
        _ground = _ground.Grow(6f);
        _blocks = [.. Course.GetChildren().OfType<Node3D>().Select(n => { var box = n.Transform * RandomCourse.Bounds(n); return new Rect2(box.Position.X, box.Position.Z, box.Size.X, box.Size.Z); }).Where(r => r.Size.X < 60f && r.Size.Y < 60f && _ground.Intersects(r))];
        FocusEntered += QueueRedraw;
        FocusExited += QueueRedraw;
        VisibilityChanged += QueueRedraw;
    }

    private static Vector2 Flat(Vector3 v) => new(v.X, v.Z);
    private float Zoom => Mathf.Min(Size.X / _ground.Size.X, (Size.Y - 44f) / _ground.Size.Y);
    private Vector2 At(Vector2 world) => (world - _ground.Position) * Zoom;
    private static Vector2 Spot(int i) => Flat(TestStations.All[i].Position);

    public void Pick(int index) { Picked = index; QueueRedraw(); }

    // The nearest one that way; several share a spot, and those come one after another
    public bool Step(Vector2 way)
    {
        Vector2 from = Spot(Picked);
        int best = -1;
        float least = float.MaxValue;
        for (int i = 0; i < TestStations.All.Length; i++)
        {
            Vector2 to = Spot(i) - from;
            float along = to.Dot(way), aside = Mathf.Abs(to.Cross(way));
            if (along < 0.5f || aside > along * 1.5f) continue;
            if (along + aside * 2f < least) (best, least) = (i, along + aside * 2f);
        }
        if (best < 0) return false;
        Pick(best);
        return true;
    }

    // The next of those standing on the same spot
    public void Next()
    {
        for (int k = 1; k <= TestStations.All.Length; k++)
        {
            int i = (Picked + k) % TestStations.All.Length;
            if (Spot(i).DistanceTo(Spot(Picked)) < 0.5f) { Pick(i); return; }
        }
    }

    public override void _GuiInput(InputEvent e)
    {
        foreach (var (action, way) in new[] { ("ui_left", Vector2.Left), ("ui_right", Vector2.Right), ("ui_up", Vector2.Up), ("ui_down", Vector2.Down) })
            if (e.IsActionPressed(action, true)) { if (Step(way)) AcceptEvent(); return; }     // at the edge the menu goes on
        if (e.IsActionReleased("ui_accept")) { AcceptEvent(); Chosen(Picked); }
        else if (e.IsActionPressed("ui_select")) { AcceptEvent(); Next(); }
        else if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } click)
        {
            GrabFocus();
            int near = Enumerable.Range(0, TestStations.All.Length).MinBy(i => At(Spot(i)).DistanceSquaredTo(click.Position));
            if (Spot(near) == Spot(Picked) && !click.DoubleClick) Next(); else if (click.DoubleClick) Chosen(Picked); else Pick(near);
        }
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, _ground.Size * Zoom), new Color(0.12f, 0.15f, 0.19f));
        foreach (var r in _blocks) DrawRect(new Rect2(At(r.Position), (r.Size * Zoom).Max(new Vector2(2f, 2f))), new Color(0.45f, 0.5f, 0.58f));
        for (int i = 0; i < TestStations.All.Length; i++) DrawCircle(At(Spot(i)), 4f, new Color(0.25f, 0.75f, 0.8f));
        DrawArc(At(Spot(Picked)), 8f, 0f, Mathf.Tau, 24, new Color(1f, 0.75f, 0.2f), 3f, true);
        if (Player.IsInsideTree())
        {
            Vector2 me = At(Flat(Player.GlobalPosition)), ahead = Flat(-Player.GlobalBasis.Z).Normalized(), side = ahead.Orthogonal();
            DrawColoredPolygon([me + ahead * 10f, me - ahead * 6f + side * 6f, me - ahead * 6f - side * 6f], new Color(1f, 0.4f, 0.3f));
        }
        var station = TestStations.All[Picked];
        DrawString(ThemeDB.FallbackFont, new Vector2(4f, Size.Y - 14f), $"{station.Title}, agility {station.Rating}", HorizontalAlignment.Left, Size.X, 18, HasFocus() ? Colors.White : new Color(1f, 1f, 1f, 0.6f));
    }
}
