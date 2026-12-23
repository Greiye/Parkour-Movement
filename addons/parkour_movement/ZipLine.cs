using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// A cable to slide down. Runs from this node to End; which end is lower decides the direction.
[GlobalClass]
public partial class ZipLine : Node3D
{
    [Export] public Vector3 End { get; set; } = new(0f, -3f, -15f);     // in this node's space
    [Export] public Color Paint { get; set; } = new(0.12f, 0.12f, 0.14f);

    internal static readonly List<ZipLine> All = new();

    public Vector3 High => GlobalPosition.Y >= ToGlobal(End).Y ? GlobalPosition : ToGlobal(End);
    public Vector3 Low => GlobalPosition.Y >= ToGlobal(End).Y ? ToGlobal(End) : GlobalPosition;

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    public override void _Ready() => AddChild(new MeshInstance3D
    {
        Mesh = new CylinderMesh { TopRadius = 0.02f, BottomRadius = 0.02f, Height = End.Length(), RadialSegments = 6, Rings = 1, Material = new StandardMaterial3D { AlbedoColor = Paint } },
        Position = End * 0.5f,
        Quaternion = new Quaternion(Vector3.Up, End.Normalized()),
    });
}
