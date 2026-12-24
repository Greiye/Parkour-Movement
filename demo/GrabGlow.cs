using System.Collections.Generic;
using Godot;
using ParkourClasses;

namespace ParkourMovement;

// Lights up the part of whoever the Grappler's grab button would close on, and only while it would.
public partial class GrabGlow : Node
{
    public ClassController Classes { get; set; }
    public (Combatant Foe, BodyPart Part)? Lit { get; private set; }

    private readonly List<MeshInstance3D> _lit = new();
    private ShaderMaterial _glow;
    private ShaderMaterial Glow => _glow ??= Shine();
    public static ShaderMaterial Shine() => new() { Shader = new Shader { Code = """
        shader_type spatial;
        render_mode unshaded, depth_draw_never, shadows_disabled;
        void fragment() {
            float rim = pow(1.0 - clamp(dot(NORMAL, VIEW), 0.0, 1.0), 1.6), pulse = 0.85 + 0.15 * sin(TIME * 7.0);
            ALBEDO = vec3(0.1, 0.85, 1.0);
            ALPHA = clamp((0.4 + 0.6 * rim) * pulse, 0.0, 1.0);
        }
        """ } };

    public override void _PhysicsProcess(double delta)
    {
        var now = (Classes.Kit as GrapplerKit)?.Grabbable;
        if (now == Lit) return;
        foreach (var mesh in _lit) if (IsInstanceValid(mesh)) mesh.MaterialOverlay = null;
        _lit.Clear();
        Lit = now;
        if (now is not { } grab) return;
        foreach (var node in grab.Foe.Body.FindChildren("*", "MeshInstance3D", true, false))
            if (node is MeshInstance3D mesh && Belongs(mesh.Name.ToString(), grab.Part)) { mesh.MaterialOverlay = Glow; _lit.Add(mesh); }
    }

    // By the names of the soldier's meshes
    private static bool Belongs(string mesh, BodyPart part) => part switch
    {
        BodyPart.Head => mesh.StartsWith("head"),
        BodyPart.Torso => mesh.StartsWith("body") || mesh.StartsWith("hips"),
        BodyPart.Wrists => mesh.StartsWith("hand") || (mesh.StartsWith("arm") && mesh.Contains("lo")),
        _ => mesh.StartsWith("foot") || (mesh.StartsWith("leg") && mesh.Contains("lo")),
    };
}
