using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace ParkourClasses;

// Gives a Mixamo-style humanoid's skinned meshes two more sets of coordinates. The first lays the whole body out on one small map, so
// that marks can be painted on it whatever its texture is like: each part is unrolled around its bone. The second says which fold of
// body_marks.png lies there and which joint brings it out. All of it is reckoned on the body at rest. The shader reads them as CUSTOM0 and CUSTOM1.
public static class BodyChart
{
    public const int Size = 256;
    public enum Bone { Hips, Chest, Head, LeftArm, LeftForeArm, LeftHand, RightArm, RightForeArm, RightHand, LeftUpLeg, LeftLeg, LeftFoot, RightUpLeg, RightLeg, RightFoot }
    public static readonly string[] Names = ["Hips", "Spine2", "Head", "LeftArm", "LeftForeArm", "LeftHand", "RightArm", "RightForeArm", "RightHand", "LeftUpLeg", "LeftLeg", "LeftFoot", "RightUpLeg", "RightLeg", "RightFoot"];
    public const int Places = 18;               // joints that fold the cloth, front and back of each: elbows, knees, hips, shoulders, waist

    // What is where on a texture, by its file's name: skin to bruise, hair, which takes no wounds, and eyes, which squint.
    // What isn't named is clothes or boots
    public sealed record Face(Rect2[] Skin, Rect2[] Hair, Rect2[] Eyes, Color? Under = null);      // Under: the skin where the clothes are torn
    public static Dictionary<string, Face> Faces { get; } = new();
    public static Face FaceOf(Material worn) => Faces.GetValueOrDefault((worn as BaseMaterial3D)?.AlbedoTexture?.ResourcePath.GetFile().GetBaseName() ?? "", None);
    private static readonly Face None = new([], [], []);

    // Where each BodyZone is on the map. The face has finer pixels than the rest, 0.5 cm against 0.8
    private static readonly Rect2I[] Cells = [new(84, 128, 130, 88), new(0, 0, 122, 128), new(0, 128, 42, 100), new(42, 128, 42, 100), new(122, 0, 64, 128), new(186, 0, 64, 128)];
    private const float Margin = 0.1f;          // of a cell's width on either side, for triangles that cross the seam
    private const string Done = "body_chart";

    // The body at rest, one entry for each pixel of the map
    public sealed class Map
    {
        public readonly Vector3[] At = new Vector3[Size * Size], Normal = new Vector3[Size * Size];
        public readonly byte[] Zone = new byte[Size * Size], Near = new byte[Size * Size];      // the Bone that moves it
        public readonly bool[] Bare = new bool[Size * Size], Hair = new bool[Size * Size];
        public readonly byte[] Eye = new byte[Size * Size];     // 1 left, 2 right
        public int[] Used = [];
        public float Metre = 1f;                // in the mesh's own units
    }

    private sealed class Body
    {
        public Vector3[] Joint;
        public Vector3 Neck, Crown, Spine;
        public float Metre;
        public Bone[] Of;                       // by bind
        public bool[] Loose;                    // a coat's tail or hair: no folds there
        public readonly (Vector3 Top, Vector3 Down, Vector3 Out, float Long)[] Parts = new (Vector3, Vector3, Vector3, float)[6];
        public readonly List<(Vector3 Mid, Vector3 Down, Vector3 Out, float Round, int Cell, int Place)> Folds = new();
    }

    private static string BindName(Skin skin, Skeleton3D skeleton, int i) => skin.GetBindName(i).ToString() is { Length: > 0 } name ? name : skeleton.GetBoneName(skin.GetBindBone(i));
    private static string Plain(string bone) => bone[(Math.Max(bone.LastIndexOf(':'), bone.StartsWith("mixamorig_") ? 9 : -1) + 1)..];

    // Body space at rest to the bone, for each of Bone. Null when it isn't that kind of body
    public static Transform3D[] Binds(Skin skin, Skeleton3D skeleton)
    {
        var binds = new Transform3D[Names.Length];
        int found = 0;
        for (int i = 0; i < skin.GetBindCount(); i++)
            if (Array.IndexOf(Names, Plain(BindName(skin, skeleton, i))) is >= 0 and var n) { binds[n] = skin.GetBindPose(i); found++; }
        return found == Names.Length ? binds : null;
    }

    private static Body Measure(Skin skin, Skeleton3D skeleton)
    {
        if (Binds(skin, skeleton) is not { } binds) return null;
        var body = new Body { Joint = binds.Select(b => b.AffineInverse().Origin).ToArray(), Of = new Bone[skin.GetBindCount()], Loose = new bool[skin.GetBindCount()] };
        for (int i = 0; i < body.Of.Length; i++)
        {
            string name = Plain(BindName(skin, skeleton, i));
            // Loose cloth goes with the limb it hangs on
            for (int bone = skeleton.FindBone(BindName(skin, skeleton, i)); name.StartsWith("Cloth_") && (bone = skeleton.GetBoneParent(bone)) >= 0;) name = Plain(skeleton.GetBoneName(bone));
            Vector3 at = skin.GetBindPose(i).AffineInverse().Origin;
            if (name == "Neck") body.Neck = at; else if (name == "HeadTop_End") body.Crown = at; else if (name == "Spine") body.Spine = at;
            body.Loose[i] = name.StartsWith("Coat_") || name.StartsWith("Hair_");
            string side = name.StartsWith("Left") ? "Left" : name.StartsWith("Right") ? "Right" : "";
            string rest = name[side.Length..];
            body.Of[i] = name.StartsWith("Head") || name.StartsWith("Hair") || name == "Neck" ? Bone.Head
                : side != "" && Array.IndexOf(Names, side + (rest.StartsWith("Hand") ? "Hand" : rest.StartsWith("Toe") ? "Foot" : rest)) is >= 0 and var n ? (Bone)n
                : name is "Hips" or "Spine" or "LeftGlute" or "RightGlute" || name.StartsWith("Coat_") ? Bone.Hips : Bone.Chest;
        }
        Vector3 J(Bone b) => body.Joint[(int)b];
        if (body.Crown == default) body.Crown = J(Bone.Head) + Vector3.Up * (J(Bone.Head).Y - J(Bone.Chest).Y);
        if (body.Neck == default) body.Neck = J(Bone.Head);
        if (body.Spine == default) body.Spine = J(Bone.Hips);
        float m = body.Metre = body.Crown.Y / 1.75f;
        var low = J(Bone.Hips) + Vector3.Down * 0.62f * m;
        body.Parts[0] = (body.Crown + Vector3.Up * 0.1f * m, Vector3.Down, Vector3.Right, body.Crown.Y - body.Neck.Y + 0.15f * m);
        body.Parts[1] = (body.Neck + Vector3.Up * 0.05f * m, Vector3.Down, Vector3.Right, body.Neck.Y + 0.05f * m - low.Y);
        for (int i = 0; i < 2; i++)
        {
            int arm = (int)(i == 0 ? Bone.LeftArm : Bone.RightArm), leg = (int)(i == 0 ? Bone.LeftUpLeg : Bone.RightUpLeg);
            Vector3 out_ = Vector3.Right * (i == 0 ? 1f : -1f), down = (body.Joint[arm + 2] - body.Joint[arm]).Normalized();
            body.Parts[2 + i] = (body.Joint[arm] - down * 0.1f * m, down, out_, body.Joint[arm].DistanceTo(body.Joint[arm + 2]) + 0.3f * m);
            body.Parts[4 + i] = (body.Joint[leg] + Vector3.Up * 0.12f * m, Vector3.Down, out_, body.Joint[leg].Y + 0.12f * m);
            body.Folds.Add((body.Joint[arm + 1], down, out_, 0.047f * m, 0, i * 2));
            body.Folds.Add((body.Joint[leg + 1], Vector3.Down, out_, 0.069f * m, 2, 4 + i * 2));
            body.Folds.Add((new Vector3(body.Joint[leg].X, body.Joint[leg].Y - 0.045f * m, 0f), Vector3.Down, out_, 0f, 4, 8 + i * 2));
            body.Folds.Add((new Vector3(body.Joint[arm].X * 0.88f, body.Joint[arm].Y - 0.08f * m, 0f), Vector3.Down, out_, 0f, 8, 12 + i * 2));
        }
        body.Folds.Add((new Vector3(0f, body.Spine.Y + 0.03f * m, 0f), Vector3.Down, Vector3.Right, 0f, 6, 16));
        return body;
    }

    private static int ZoneOf(Bone bone) => bone switch { Bone.Head => 0, Bone.Hips or Bone.Chest => 1, <= Bone.LeftHand => 2, <= Bone.RightHand => 3, <= Bone.LeftFoot => 4, _ => 5 };

    // The same mesh with the two sets, made once for each. Null when it can't have them
    public static ArrayMesh Sew(Mesh worn, Skin skin, Skeleton3D skeleton)
    {
        if (worn is not ArrayMesh mesh || skin == null || mesh.GetBlendShapeCount() > 0) return null;
        if (mesh.HasMeta(Done)) return mesh.GetMeta(Done).AsGodotObject() as ArrayMesh ?? mesh;
        if (Measure(skin, skeleton) is not { } body) return null;
        var sewn = new ArrayMesh { ResourceName = mesh.ResourceName, CustomAabb = mesh.CustomAabb };
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var format = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift | (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift);
            var (arrays, eight) = Cut(mesh.SurfaceGetArrays(s), body, FaceOf(mesh.SurfaceGetMaterial(s)));
            sewn.AddSurfaceFromArrays(mesh.SurfaceGetPrimitiveType(s), arrays, flags: format | (eight ? Mesh.ArrayFormat.FlagUse8BoneWeights : 0));
            sewn.SurfaceSetMaterial(s, mesh.SurfaceGetMaterial(s));
            sewn.SurfaceSetName(s, mesh.SurfaceGetName(s));
        }
        sewn.SetMeta(Done, true);
        mesh.SetMeta(Done, sewn);
        return sewn;
    }

    // A stiff piece that rides on one bone, such as a plate of armor: it shows what is painted on the body right under it. Made once for each bone
    public static ArrayMesh SewPlate(ArrayMesh mesh, Transform3D onBone, string bone, Skin skin, Skeleton3D skeleton)
    {
        string done = $"{Done}_{Plain(bone)}";
        if (mesh.HasMeta(Done)) return mesh;
        if (mesh.HasMeta(done)) return mesh.GetMeta(done).As<ArrayMesh>();
        int bind = Enumerable.Range(0, skin.GetBindCount()).FirstOrDefault(i => Plain(BindName(skin, skeleton, i)) == Plain(bone), -1);
        if (bind < 0 || Measure(skin, skeleton) is not { } body) return null;
        var sewn = new ArrayMesh { ResourceName = mesh.ResourceName };
        for (int s = 0; s < mesh.GetSurfaceCount(); s++)
        {
            var format = (Mesh.ArrayFormat)((long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom0Shift | (long)Mesh.ArrayCustomFormat.RgbaFloat << (int)Mesh.ArrayFormat.FormatCustom1Shift);
            sewn.AddSurfaceFromArrays(mesh.SurfaceGetPrimitiveType(s), Cut(mesh.SurfaceGetArrays(s), body, new([], [], []), bind, skin.GetBindPose(bind).AffineInverse() * onBone).Item1, flags: format);
            sewn.SurfaceSetMaterial(s, mesh.SurfaceGetMaterial(s));
        }
        sewn.SetMeta(Done, true);
        mesh.SetMeta(done, sewn);
        return sewn;
    }

    private static (Godot.Collections.Array, bool) Cut(Godot.Collections.Array from, Body body, Face looks, int plate = -1, Transform3D rest = default)
    {
        T Of<[MustBeVariant] T>(Mesh.ArrayType type) => from[(int)type].As<T>();
        var at = Of<Vector3[]>(Mesh.ArrayType.Vertex);
        var uv = Of<Vector2[]>(Mesh.ArrayType.TexUV);
        int[] bones = Of<int[]>(Mesh.ArrayType.Bones), index = Of<int[]>(Mesh.ArrayType.Index);
        float[] weights = Of<float[]>(Mesh.ArrayType.Weights);
        var local = at;
        if (plate >= 0) (at, bones, weights) = (Array.ConvertAll(at, v => rest * v), Enumerable.Repeat(plate, at.Length).ToArray(), Enumerable.Repeat(1f, at.Length).ToArray());
        if (index.Length == 0) index = Enumerable.Range(0, at.Length).ToArray();
        int per = bones.Length / at.Length;

        var made = new Dictionary<(int, int, int, int, bool, int), int>();
        List<int> order = new(), triangles = new();
        List<float> map = new(), folds = new();
        var sum = new Dictionary<int, float>();
        for (int t = 0; t + 2 < index.Length; t += 3)
        {
            Vector3 mid = (at[index[t]] + at[index[t + 1]] + at[index[t + 2]]) / 3f;
            bool skin = false, hair = false;
            if (uv.Length > 0)
            {
                Vector2 middle = (uv[index[t]] + uv[index[t + 1]] + uv[index[t + 2]]) / 3f;
                foreach (var cell in looks.Skin) skin |= cell.HasPoint(middle);
                foreach (var cell in looks.Hair) hair |= cell.HasPoint(middle);
            }
            sum.Clear();
            for (int k = 0; k < 3; k++)
                for (int b = index[t + k] * per; b < (index[t + k] + 1) * per; b++) if (weights[b] > 0f) sum[bones[b]] = sum.GetValueOrDefault(bones[b]) + weights[b];
            int bind = sum.MaxBy(p => p.Value).Key;
            Bone bone = body.Of[bind];
            int zone = ZoneOf(bone);
            var part = body.Parts[zone];
            float Turn(Vector3 v) { Vector3 d = v - part.Top; d -= part.Down * d.Dot(part.Down); return Mathf.Atan2(d.Dot(part.Out), d.Z) / Mathf.Tau + 0.5f; }
            float turn = Turn(mid);

            // The nearest joint, if it is one that folds this
            int fold = -1;
            bool back = false;
            if (plate < 0 && !skin && !hair && !body.Loose[bind] && bone is not (Bone.Head or Bone.LeftHand or Bone.RightHand or Bone.LeftFoot or Bone.RightFoot))
            {
                float near = 2f;
                for (int f = 0; f < body.Folds.Count; f++)
                {
                    Vector3 d = mid - body.Folds[f].Mid;
                    d.Z = 0f;
                    float along = d.Dot(body.Folds[f].Down), far = Mathf.Max(Mathf.Abs(along), (d - body.Folds[f].Down * along).Length() * 0.85f) / (0.1f * body.Metre);
                    if (far < near) (near, fold) = (far, f);
                }
                Vector3 face = (at[index[t + 1]] - at[index[t]]).Cross(at[index[t + 2]] - at[index[t]]);
                back = fold >= 0 && (body.Folds[fold].Round > 0f ? mid.Z < body.Folds[fold].Mid.Z : face.Z > 0f);      // Godot winds its triangles clockwise
            }

            for (int k = 0; k < 3; k++)
            {
                int v = index[t + k];
                float own = Turn(at[v]);
                int shift = Mathf.RoundToInt(turn - own);
                var key = (v, zone, shift, fold, back, hair ? 2 : skin ? 1 : 0);
                if (!made.TryGetValue(key, out int n))
                {
                    made[key] = n = order.Count;
                    order.Add(v);
                    var cell = Cells[zone];
                    float x = cell.Position.X + cell.Size.X * (Margin + (own + shift) * (1f - 2f * Margin)), y = cell.Position.Y + cell.Size.Y * (at[v] - part.Top).Dot(part.Down) / part.Long;
                    // A plate's triangles are large and may go past the seam at the back, so the shader wraps them round
                    map.AddRange([plate >= 0 ? x / Size : Mathf.Clamp(x, cell.Position.X + 0.5f, cell.End.X - 0.5f) / Size, Mathf.Clamp(y, cell.Position.Y + 0.5f, cell.End.Y - 0.5f) / Size, zone + (hair ? 16 : skin ? 8 : 0), at[v].Y / body.Metre]);
                    if (plate >= 0) folds.AddRange([(cell.Position.X + cell.Size.X * Margin) / Size, cell.Size.X * (1f - 2f * Margin) / Size, 15f, Places + 1]);
                    else if (fold < 0) folds.AddRange([0f, 0f, 15f, Places + 1]);
                    else
                    {
                        var (joint, down, out_, round, first, place) = body.Folds[fold];
                        Vector3 d = at[v] - joint;
                        float along = d.Dot(down), wide = 0.2f * body.Metre;
                        Vector3 flat = d - down * along;
                        float across = round > 0f ? Mathf.Atan2(flat.Dot(out_) / Mathf.Max(0.3f, (out_ - down * out_.Dot(down)).Length()), back ? -flat.Z : flat.Z) * round : flat.Dot(out_);
                        folds.AddRange([across / wide + 0.5f, along / wide + 0.5f, first + (back ? 1 : 0), place + (back ? 1 : 0)]);
                    }
                }
                triangles.Add(n);
            }
        }

        var to = new Godot.Collections.Array();
        to.Resize((int)Mesh.ArrayType.Max);
        T[] Again<T>(T[] old, int each) { var new_ = new T[order.Count * each]; for (int i = 0; i < order.Count; i++) Array.Copy(old, order[i] * each, new_, i * each, each); return new_; }
        to[(int)Mesh.ArrayType.Vertex] = Again(local, 1);
        if (plate < 0) (to[(int)Mesh.ArrayType.Bones], to[(int)Mesh.ArrayType.Weights]) = (Again(bones, per), Again(weights, per));
        if (Of<Vector3[]>(Mesh.ArrayType.Normal) is { Length: > 0 } normals) to[(int)Mesh.ArrayType.Normal] = Again(normals, 1);
        if (Of<float[]>(Mesh.ArrayType.Tangent) is { Length: > 0 } tangents) to[(int)Mesh.ArrayType.Tangent] = Again(tangents, 4);
        if (Of<Color[]>(Mesh.ArrayType.Color) is { Length: > 0 } colors) to[(int)Mesh.ArrayType.Color] = Again(colors, 1);
        if (uv.Length > 0) to[(int)Mesh.ArrayType.TexUV] = Again(uv, 1);
        to[(int)Mesh.ArrayType.Index] = triangles.ToArray();
        to[(int)Mesh.ArrayType.Custom0] = map.ToArray();
        to[(int)Mesh.ArrayType.Custom1] = folds.ToArray();
        return (to, per == 8);
    }

    // --- the map

    private static readonly Dictionary<string, Map> Drawn = new();

    // Of everything one body wears. Bodies in the same meshes share it
    public static Map Draw(IReadOnlyList<(ArrayMesh Mesh, Skin Skin)> worn, Skeleton3D skeleton)
    {
        string key = string.Join(",", worn.Select(w => w.Mesh.GetInstanceId()));
        if (Drawn.TryGetValue(key, out var map)) return map;
        if (Drawn.Count >= 8) Drawn.Clear();
        map = Drawn[key] = new Map();
        var used = new bool[Size * Size];
        foreach (var (mesh, skin) in worn)
        {
            if (Measure(skin, skeleton) is not { } body) continue;
            map.Metre = body.Metre;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var arrays = mesh.SurfaceGetArrays(s);
                var at = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                var normal = arrays[(int)Mesh.ArrayType.Normal].AsVector3Array();
                var uv = arrays[(int)Mesh.ArrayType.TexUV].AsVector2Array();
                var face = FaceOf(mesh.SurfaceGetMaterial(s));
                float[] custom = arrays[(int)Mesh.ArrayType.Custom0].AsFloat32Array(), weights = arrays[(int)Mesh.ArrayType.Weights].AsFloat32Array();
                int[] index = arrays[(int)Mesh.ArrayType.Index].AsInt32Array(), bones = arrays[(int)Mesh.ArrayType.Bones].AsInt32Array();
                int per = bones.Length / at.Length;
                for (int t = 0; t + 2 < index.Length; t += 3)
                {
                    int i = index[t], j = index[t + 1], k = index[t + 2], most = i * per;
                    for (int b = i * per; b < (i + 1) * per; b++) if (weights[b] > weights[most]) most = b;
                    Vector2 P(int v) => new(custom[v * 4] * Size, custom[v * 4 + 1] * Size);
                    Vector2 a = P(i), ab = P(j) - a, ac = P(k) - a;
                    float area = ab.Cross(ac);
                    if (Mathf.Abs(area) < 1e-5f) continue;
                    int zone = (int)(custom[i * 4 + 2] + 0.5f);
                    Vector2 lo = a.Min(a + ab).Min(a + ac), hi = a.Max(a + ab).Max(a + ac);
                    for (int y = Mathf.Max(0, (int)lo.Y); y <= Mathf.Min(Size - 1, (int)hi.Y); y++)
                        for (int x = Mathf.Max(0, (int)lo.X); x <= Mathf.Min(Size - 1, (int)hi.X); x++)
                        {
                            Vector2 p = new Vector2(x + 0.5f, y + 0.5f) - a;
                            float v = p.Cross(ac) / area, w = ab.Cross(p) / area;
                            int n = y * Size + x;
                            // A little over the edge too, so that no pixel is left out between two triangles
                            bool inside = v >= -0.001f && w >= -0.001f && v + w <= 1.001f;
                            if (!inside && (used[n] || v < -0.25f || w < -0.25f || v + w > 1.25f)) continue;
                            (v, w) = (Mathf.Clamp(v, 0f, 1f), Mathf.Clamp(w, 0f, 1f));
                            used[n] = true;
                            map.At[n] = at[i] * (1f - v - w) + at[j] * v + at[k] * w;
                            map.Normal[n] = (normal[i] * (1f - v - w) + normal[j] * v + normal[k] * w).Normalized();
                            if (uv.Length > 0)
                            {
                                Vector2 on = uv[i] * (1f - v - w) + uv[j] * v + uv[k] * w;
                                map.Hair[n] = Array.Exists(face.Hair, r => r.HasPoint(on));
                                map.Eye[n] = (byte)(!Array.Exists(face.Eyes, r => r.HasPoint(on)) ? 0 : map.At[n].X > 0f ? 1 : 2);
                            }
                            (map.Zone[n], map.Bare[n], map.Near[n]) = ((byte)(zone % 8), zone is >= 8 and < 16, (byte)body.Of[bones[most]]);
                        }
                }
            }
        }
        map.Used = Enumerable.Range(0, used.Length).Where(n => used[n]).ToArray();
        return map;
    }
}
