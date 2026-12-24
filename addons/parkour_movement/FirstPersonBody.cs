using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourMovement;

// Lets a first-person camera live inside a Mixamo-style humanoid: splits the head off the skinned meshes so it can be
// hidden on its own, and says where the eyes are as carried by the upper body.
public sealed class FirstPersonBody
{
    private readonly Skeleton3D _skeleton;
    private readonly int _chest;
    private readonly Vector3 _eyeInChest;
    private readonly Quaternion _chestRest;
    private readonly List<MeshInstance3D> _heads = new();

    public static FirstPersonBody Find(Node3D visual)
    {
        if (visual?.FindChildren("*", "Skeleton3D", true, false).FirstOrDefault() is not Skeleton3D skeleton) return null;
        int Bone(string ending) => Enumerable.Range(0, skeleton.GetBoneCount()).FirstOrDefault(i => skeleton.GetBoneName(i).EndsWith(ending), -1);
        int chest = Bone("Spine2"), head = Bone("Head"), top = Bone("HeadTop_End");
        return chest < 0 || head < 0 || top < 0 ? null : new FirstPersonBody(visual, skeleton, chest, head, top);
    }

    private FirstPersonBody(Node3D visual, Skeleton3D skeleton, int chest, int head, int top)
    {
        (_skeleton, _chest) = (skeleton, chest);
        Transform3D rest = skeleton.GetBoneGlobalRest(chest);
        Vector3 neck = skeleton.GetBoneGlobalRest(head).Origin;
        float size = skeleton.GetBoneGlobalRest(top).Origin.Y - neck.Y;
        _eyeInChest = rest.AffineInverse() * (neck + new Vector3(0f, size * 0.5f, size * 0.55f)); // the model faces +Z
        _chestRest = rest.Basis.GetRotationQuaternion();
        skeleton.SkeletonUpdated += () => _drawn = skeleton.GetBoneGlobalPose(chest) * _eyeInChest;

        var headBones = new HashSet<int>();
        for (int i = 0; i < skeleton.GetBoneCount(); i++)
            for (int b = i; b >= 0; b = skeleton.GetBoneParent(b)) if (b == head) headBones.Add(i);
        foreach (var node in visual.FindChildren("*", "MeshInstance3D", true, false)) Split((MeshInstance3D)node, headBones);
    }

    public Vector3 Eye => _skeleton.GlobalTransform * (_skeleton.GetBoneGlobalPose(_chest) * _eyeInChest);

    // The same as last drawn, with whatever leans and steadies the body on top of its clip
    public Vector3 DrawnEye => _drawn is { } at ? _skeleton.GlobalTransform * at : Eye;
    private Vector3? _drawn;

    // How the upper body is turned in the world, compared with standing straight and facing +Z
    public Quaternion Turn => (_skeleton.GlobalBasis.GetRotationQuaternion() * _skeleton.GetBoneGlobalPose(_chest).Basis.GetRotationQuaternion() * _chestRest.Inverse()).Normalized();

    // The shadow keeps its head
    public void HideHead(bool hide)
    {
        foreach (var head in _heads)
            head.CastShadow = hide ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly : GeometryInstance3D.ShadowCastingSetting.On;
    }

    private void Split(MeshInstance3D instance, HashSet<int> headBones)
    {
        // Rigid pieces hang from a bone of their own
        if (instance.GetParent() is BoneAttachment3D held)
        {
            if (headBones.Contains(_skeleton.FindBone(held.BoneName))) _heads.Add(instance);
            return;
        }
        if (Cut(instance, _skeleton, headBones) is not var (body, bodyMaterials, headMesh, headMaterials)) return;
        if (headMesh.GetSurfaceCount() == 0) return;
        if (body.GetSurfaceCount() == 0) { _heads.Add(instance); return; }

        var headInstance = Beside(instance, _skeleton, headMesh, "Head");
        for (int s = 0; s < headMaterials.Count; s++) headInstance.SetSurfaceOverrideMaterial(s, headMaterials[s]);
        for (int s = 0; s < instance.GetSurfaceOverrideMaterialCount(); s++) instance.SetSurfaceOverrideMaterial(s, null);
        instance.Mesh = body;
        for (int s = 0; s < bodyMaterials.Count; s++) instance.SetSurfaceOverrideMaterial(s, bodyMaterials[s]);
        _heads.Add(headInstance);
    }

    // Another mesh on the same bones
    public static MeshInstance3D Beside(MeshInstance3D instance, Skeleton3D skeleton, Mesh mesh, string name)
    {
        var other = new MeshInstance3D { Name = instance.Name + name, Mesh = mesh, Skin = instance.Skin, Transform = instance.Transform };
        instance.GetParent().AddChild(other);
        other.Skeleton = other.GetPathTo(skeleton);
        return other;
    }

    // Cuts a skinned mesh in two: what those bones move, and the rest. With what each surface wore over its own material
    public static (ArrayMesh Others, List<Material> OthersWore, ArrayMesh Part, List<Material> PartWore)? Cut(MeshInstance3D instance, Skeleton3D skeleton, HashSet<int> ofPart)
    {
        if (instance.Mesh is not ArrayMesh mesh || instance.Skin == null || mesh.GetBlendShapeCount() > 0) return null;
        var inPart = new bool[instance.Skin.GetBindCount()];
        for (int i = 0; i < inPart.Length; i++)
        {
            string name = instance.Skin.GetBindName(i);
            inPart[i] = ofPart.Contains(name != "" ? skeleton.FindBone(name) : instance.Skin.GetBindBone(i));
        }

        ArrayMesh rest = new(), cut = new();
        List<Material> restWore = new(), partWore = new();
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var arrays = mesh.SurfaceGetArrays(s);
            int[] bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
            float[] weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
            int count = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length, per = bones.Length / Mathf.Max(count, 1);
            int[] indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            if (indices.Length == 0) indices = Enumerable.Range(0, count).ToArray();
            bool Moved(int vertex)
            {
                float sum = 0f;
                for (int k = vertex * per; k < (vertex + 1) * per; k++) if (inPart[bones[k]]) sum += weights[k];
                return sum > 0.5f;
            }

            List<int> keep = new(), take = new();
            for (int t = 0; t + 2 < indices.Length; t += 3)
                (Moved(indices[t]) && Moved(indices[t + 1]) && Moved(indices[t + 2]) ? take : keep).AddRange(new[] { indices[t], indices[t + 1], indices[t + 2] });
            var flags = per == 8 ? Mesh.ArrayFormat.FlagUse8BoneWeights : 0;
            foreach (var (part, target, materials) in new[] { (keep, rest, restWore), (take, cut, partWore) })
            {
                if (part.Count == 0) continue;
                arrays[(int)Mesh.ArrayType.Index] = part.ToArray();
                target.AddSurfaceFromArrays(mesh.SurfaceGetPrimitiveType(s), arrays, flags: flags);
                target.SurfaceSetMaterial(target.GetSurfaceCount() - 1, mesh.SurfaceGetMaterial(s));
                materials.Add(instance.GetSurfaceOverrideMaterial(s));
            }
        }
        return (rest, restWore, cut, partWore);
    }
}
