using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Lights up the part of the body the next attack goes for: a copy of that part of the opponent's model: skinned meshes are cut by the
// bones that move them, and a piece fixed to one bone is lit whole. Whoever has no Mixamo-style skeleton isn't lit. Add it anywhere.
public partial class PartGlow : Node
{
    public ClassController Classes { get; set; }
    [Export] public Color Color { get; set; } = new(1f, 0.62f, 0.12f);
    [Export] public float Steady { get; set; } = 0.55f;         // how bright, 0..1. Brighter for a moment when it moves

    private readonly ShaderMaterial _light = new() { Shader = new Shader { Code = """
        shader_type spatial;
        render_mode unshaded, shadows_disabled, depth_test_disabled;     // seen past the player, who stands in front of them
        uniform vec3 color : source_color;
        uniform float strength;
        // Along the edges, so what is under it can still be seen
        void fragment() { ALBEDO = color; ALPHA = strength * mix(0.22, 1.0, pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 1.6)); }
        """ } };
    private static readonly Dictionary<(Mesh, BodyZone), ArrayMesh> Parts = [];      // each is cut once
    private readonly List<MeshInstance3D> _lit = [];
    private Combatant _on;
    private BodyZone _zone;
    private float _new;

    public override void _Ready() => _light.SetShaderParameter("color", Color);

    public (Combatant Foe, BodyZone Zone)? Lit => IsInstanceValid(_on) && _lit.Count > 0 ? (_on, _zone) : null;

    public override void _Process(double delta)
    {
        var aimed = Classes?.Kit is IHolds { Grabbable: not null } ? null : Classes?.AimedAt;      // the part a grab would close on has its own light
        // The middle of someone, with nothing picked, goes without saying
        if (aimed is not { } at || (at.Zone == BodyZone.Torso && Classes.Called == null && (IsInstanceValid(Classes.Target) || !Classes.Kit.Aims))) { Clear(); return; }
        if (at.Foe != _on || at.Zone != _zone || !IsInstanceValid(_on))
        {
            Clear();
            (_on, _zone, _new) = (at.Foe, at.Zone, 1f);
            foreach (var node in _on.Body.FindChildren("*", "MeshInstance3D", true, false)) Light((MeshInstance3D)node);
        }
        _new = Mathf.MoveToward(_new, 0f, (float)delta * 3f);
        _light.SetShaderParameter("strength", Mathf.Lerp(Steady, 1f, _new * _new));
    }

    public override void _ExitTree() => Clear();

    private void Clear()
    {
        foreach (var mesh in _lit) if (IsInstanceValid(mesh)) mesh.QueueFree();
        _lit.Clear();
        _on = null;
    }

    private void Light(MeshInstance3D mesh)
    {
        if (mesh.GetParent() is BoneAttachment3D fixedTo)
        {
            // The model's own pieces, and not what it holds
            if (fixedTo.GetParent() is not Skeleton3D rig || mesh.Owner == null || mesh.Owner != rig.Owner || ZoneOf(rig, rig.FindBone(fixedTo.BoneName)) != _zone) return;
            var piece = new MeshInstance3D { Name = mesh.Name + "Called", Mesh = mesh.Mesh, Transform = mesh.Transform };
            fixedTo.AddChild(piece);
            Add(piece);
            return;
        }
        if (mesh.Skin == null || mesh.GetNodeOrNull(mesh.Skeleton) is not Skeleton3D skeleton) return;
        if (!Parts.TryGetValue((mesh.Mesh, _zone), out var part))
        {
            var bones = Enumerable.Range(0, skeleton.GetBoneCount()).Where(i => ZoneOf(skeleton, i) == _zone).ToHashSet();
            Parts[(mesh.Mesh, _zone)] = part = FirstPersonBody.Cut(mesh, skeleton, bones)?.Part;
        }
        if (part == null || part.GetSurfaceCount() == 0) return;
        Add(FirstPersonBody.Beside(mesh, skeleton, part, "Called"));
    }

    private void Add(MeshInstance3D lit)
    {
        (lit.MaterialOverride, lit.CastShadow) = (_light, GeometryInstance3D.ShadowCastingSetting.Off);
        _lit.Add(lit);
    }

    // An arm goes on to the fingers, a leg to the toes, and the head has the hair. What is left is the torso
    private static BodyZone ZoneOf(Skeleton3D skeleton, int bone)
    {
        for (; bone >= 0; bone = skeleton.GetBoneParent(bone))
            foreach (var (ending, zone) in Starts) if (skeleton.GetBoneName(bone).EndsWith(ending)) return zone;
        return BodyZone.Torso;
    }
    private static readonly (string, BodyZone)[] Starts = [("Head", BodyZone.Head), ("LeftArm", BodyZone.LeftArm), ("RightArm", BodyZone.RightArm), ("LeftUpLeg", BodyZone.LeftLeg), ("RightUpLeg", BodyZone.RightLeg)];
}
