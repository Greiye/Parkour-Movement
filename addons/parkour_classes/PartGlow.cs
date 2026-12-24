using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// Lights up the part of the body the next attack goes for. The parts are told by the names of the opponent's meshes, one or more to
// each part, as on the demo's soldier; whoever has none of those names isn't lit. Add it anywhere.
public partial class PartGlow : Node
{
    public ClassController Classes { get; set; }
    [Export] public Color Color { get; set; } = new(1f, 0.62f, 0.12f);
    [Export] public float Steady { get; set; } = 0.4f;          // how bright, 0..1. Brighter for a moment when it moves

    private StandardMaterial3D _light;
    private readonly List<GeometryInstance3D> _lit = [];
    private Combatant _on;
    private BodyZone _zone;
    private float _new;

    public override void _Ready() => _light = new StandardMaterial3D
    {
        ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, BlendMode = BaseMaterial3D.BlendModeEnum.Add,
    };

    public (Combatant Foe, BodyZone Zone)? Lit => IsInstanceValid(_on) && _lit.Count > 0 ? (_on, _zone) : null;

    public override void _Process(double delta)
    {
        var aimed = Classes?.AimedAt;
        if (aimed is not { } at) { Clear(); return; }
        if (at.Foe != _on || at.Zone != _zone || !IsInstanceValid(_on))
        {
            Clear();
            (_on, _zone, _new) = (at.Foe, at.Zone, 1f);
            foreach (var node in _on.Body.FindChildren("*", "MeshInstance3D", true, false))
                if (node is MeshInstance3D mesh && ZoneOf(mesh.Name) == _zone) { mesh.MaterialOverlay = _light; _lit.Add(mesh); }
        }
        _new = Mathf.MoveToward(_new, 0f, (float)delta * 3f);
        _light.AlbedoColor = Color with { A = Mathf.Lerp(Steady, 1f, _new * _new) };
    }

    public override void _ExitTree() => Clear();

    private void Clear()
    {
        foreach (var mesh in _lit) if (IsInstanceValid(mesh) && mesh.MaterialOverlay == _light) mesh.MaterialOverlay = null;
        _lit.Clear();
        _on = null;
    }

    private static BodyZone? ZoneOf(string mesh)
    {
        if (mesh.StartsWith("head")) return BodyZone.Head;
        if (mesh.StartsWith("body") || mesh.StartsWith("hips")) return BodyZone.Torso;
        bool left = mesh.Contains(".l_") || mesh.Contains("_l_");       // the importer swaps the dots
        if (mesh.StartsWith("arm") || mesh.StartsWith("hand")) return left ? BodyZone.LeftArm : BodyZone.RightArm;
        if (mesh.StartsWith("leg") || mesh.StartsWith("foot")) return left ? BodyZone.LeftLeg : BodyZone.RightLeg;
        return null;
    }
}
