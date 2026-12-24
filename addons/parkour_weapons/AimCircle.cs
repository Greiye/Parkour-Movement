using Godot;

namespace ParkourWeapons;

// Where a shot may land, drawn at its true size: a circle, or a dot when it can only land on the point aimed at.
public partial class AimCircle : Control
{
    public float Radius { get; private set; }       // pixels. 0 is the dot
    public Vector2 At { get; private set; }

    private static readonly Color Line = new(1f, 1f, 1f, 0.8f), Edge = new(0f, 0f, 0f, 0.35f);

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    // Redrawn only when it has changed by enough to see
    public void Set(Vector2 at, float radius)
    {
        if (At.DistanceSquaredTo(at) < 0.06f && Mathf.Abs(Radius - radius) < 0.25f && (radius > 0f) == (Radius > 0f)) return;
        (At, Radius) = (at, radius);
        QueueRedraw();
    }

    public override void _Draw()
    {
        if (Radius <= 0f) { DrawRect(new Rect2(At - Vector2.One * 2f, Vector2.One * 4f), Line); return; }
        int points = Mathf.Clamp((int)(Radius * 0.8f), 16, 64);
        DrawArc(At, Radius, 0f, Mathf.Tau, points, Edge, 3.5f, true);
        DrawArc(At, Radius, 0f, Mathf.Tau, points, Line, 1.5f, true);
    }
}
