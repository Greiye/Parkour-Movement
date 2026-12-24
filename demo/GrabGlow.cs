using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

namespace ParkourMovement;

// Lights up the part of whoever the Grappler's grab button would close on, and only while it would.
public partial class GrabGlow : Node
{
    public ClassController Classes { get; set; }
    public (Combatant Foe, BodyPart Part)? Lit { get; private set; }

    private static readonly Dictionary<(Mesh, BodyPart), ArrayMesh> Parts = new();      // skinned meshes have their parts cut out once
    private readonly List<MeshInstance3D> _lit = new();
    private ShaderMaterial _glow;
    private ShaderMaterial Glow => _glow ??= Shine();
    public static ShaderMaterial Shine() => new() { Shader = new Shader { Code = """
        shader_type spatial;
        render_mode unshaded, cull_disabled, depth_draw_never, shadows_disabled;
        void fragment() {
            float rim = pow(1.0 - abs(dot(NORMAL, VIEW)), 1.6), pulse = 0.85 + 0.15 * sin(TIME * 7.0);
            ALBEDO = vec3(0.1, 0.85, 1.0);
            ALPHA = clamp((0.4 + 0.6 * rim) * pulse, 0.0, 1.0);
        }
        """ } };

    public override void _PhysicsProcess(double delta)
    {
        var now = (Classes.Kit as GrapplerKit)?.Grabbable;
        if (now == Lit) return;
        foreach (var old in _lit) if (IsInstanceValid(old)) old.Free();
        _lit.Clear();
        Lit = now;
        if (now is not { } grab) return;
        if (grab.Foe.Body.FindChildren("*", "Skeleton3D", true, false).FirstOrDefault() is not Skeleton3D skeleton) return;
        var bones = new HashSet<int>();
        for (int i = 0; i < skeleton.GetBoneCount(); i++) if (Belongs(skeleton, i, grab.Part)) bones.Add(i);
        foreach (var node in skeleton.FindChildren("*_Cube*", "MeshInstance3D", true, false))      // the soldier's own pieces, not what it holds
        {
            var model = (MeshInstance3D)node;
            MeshInstance3D lit;
            if (model.GetParent() is BoneAttachment3D held)     // a rigid piece, all of it or nothing
            {
                if (!bones.Contains(skeleton.FindBone(held.BoneName))) continue;
                held.AddChild(lit = new MeshInstance3D { Name = model.Name + "Lit", Mesh = model.Mesh, Transform = model.Transform });
            }
            else
            {
                if (!Parts.TryGetValue((model.Mesh, grab.Part), out var part)) Parts[(model.Mesh, grab.Part)] = part = FirstPersonBody.Cut(model, skeleton, bones)?.Part;
                if (part == null || part.GetSurfaceCount() == 0) continue;
                lit = FirstPersonBody.Beside(model, skeleton, part, "Lit");
            }
            (lit.MaterialOverride, lit.CastShadow) = (Glow, GeometryInstance3D.ShadowCastingSetting.Off);
            _lit.Add(lit);
        }
    }

    // The torso is the trunk alone, to the shoulders. The others go on to the fingers, the toes and the hair
    private static bool Belongs(Skeleton3D skeleton, int bone, BodyPart part)
    {
        if (part == BodyPart.Torso) return Torso.Any(skeleton.GetBoneName(bone).EndsWith);
        string[] from = part switch { BodyPart.Head => ["Head"], BodyPart.Wrists => ["LeftForeArm", "RightForeArm"], _ => ["LeftLeg", "RightLeg"] };
        for (; bone >= 0; bone = skeleton.GetBoneParent(bone)) if (from.Any(skeleton.GetBoneName(bone).EndsWith)) return true;
        return false;
    }
    private static readonly string[] Torso = ["Hips", "Spine", "Spine1", "Spine2", "LeftShoulder", "RightShoulder"];
}
