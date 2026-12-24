using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// The wounds as they look: a gash where a blade went, a hole where a point or a bullet did, a bruise from a blow, a larger one over a
// broken limb. A bleeding one runs down the body. They follow the bones, and fade as the part heals. For Mixamo-style humanoids.
[GlobalClass]
public partial class WoundMarks : Node
{
    public static bool Enabled { get; set; } = true;            // for everyone

    [Export] public int MostOnOnePart { get; set; } = 4;        // then the oldest goes
    public Combatant Fighter { get; init; }
    public Skeleton3D Skeleton { get; init; }
    public int Count => _marks.Count;

    private const uint Skin = 1u << 14;                         // a visual layer, so the floor and the walls stay clean
    private const float Deep = 0.3f;
    private static Texture2D _gash, _hole, _bruise, _run;

    private sealed class Mark
    {
        public BodyZone Zone;
        public Decal Wound, Run;
        public float Lost, Ran;         // what the part had lost by then, and how far the blood has run in metres
        public Transform3D Top;         // where it runs from, in the bone's space, Z down
    }

    private readonly List<Mark> _marks = new();
    private readonly Dictionary<string, BoneAttachment3D> _bones = new();

    // Call it before anything is put in their hands
    public static WoundMarks On(Combatant fighter, Skeleton3D skeleton)
    {
        foreach (var mesh in skeleton.FindChildren("*", "MeshInstance3D", true, false)) ((MeshInstance3D)mesh).Layers |= Skin;
        var marks = new WoundMarks { Fighter = fighter, Skeleton = skeleton };
        fighter.AddChild(marks);
        return marks;
    }

    public override void _Ready()
    {
        Fighter.Wounds.Hurt += Add;
        _gash ??= Paint(96, 32, (x, y, n) =>
        {
            float edge = Mathf.Abs(y) - 0.42f * (1f - x * x) * (0.8f + 0.4f * n);
            return edge < 0f ? new Color(0.16f, 0f, 0.005f).Lerp(new Color(0.45f, 0.01f, 0.01f), Mathf.Clamp(1f + edge * 4f, 0f, 1f)) : new Color(0.42f, 0.02f, 0.02f, Mathf.Clamp(0.75f - edge * 2.6f, 0f, 1f) * (1f - x * x));
        });
        _hole ??= Paint(64, 64, (x, y, n) =>
        {
            float r = Mathf.Sqrt(x * x + y * y) * (0.85f + 0.4f * n);
            return r < 0.3f ? new Color(0.05f, 0f, 0f) : new Color(0.42f, 0.01f, 0.01f, Mathf.Clamp((0.95f - r) * 2.4f, 0f, 1f));
        });
        _bruise ??= Paint(64, 64, (x, y, n) =>
        {
            float r = Mathf.Sqrt(x * x + y * y) * (0.8f + 0.5f * n);
            return new Color(0.16f, 0.04f, 0.2f).Lerp(new Color(0.34f, 0.26f, 0.1f), Mathf.Clamp(r * 1.6f - 0.6f, 0f, 1f)) with { A = Mathf.Clamp((1f - r) * 1.7f, 0f, 0.85f) };
        });
        // Three trickles, the middle one the longest
        _run ??= Paint(64, 128, (x, y, n) =>
        {
            float along = y * 0.5f + 0.5f, a = 0f;
            foreach (var (at, length, wide) in new[] { (-0.5f, 0.55f, 0.13f), (0.02f, 0.97f, 0.19f), (0.45f, 0.75f, 0.12f) })
                if (along < length) a = Mathf.Max(a, Mathf.Clamp((wide * (0.6f + 0.6f * n) * (along > length - 0.08f ? (length - along) / 0.08f : 1f) - Mathf.Abs(x - at + 0.12f * (n - 0.5f))) * 14f, 0f, 1f));
            return new Color(0.36f, 0.005f, 0.01f, a * 0.95f);
        });
    }

    public override void _ExitTree() => Fighter.Wounds.Hurt -= Add;

    private void Add(Injury hurt)
    {
        if (!Enabled || !IsInsideTree() || hurt.Damage < 2f) return;
        if (!hurt.Cut || hurt.Broke) Put(hurt, _bruise, new Vector2(1f, 0.85f) * (hurt.Broke ? 0.3f : Mathf.Clamp(0.12f + hurt.Damage * 0.004f, 0.12f, 0.24f)));
        if (!hurt.Cut) return;
        bool slash = Fighter.Blow?.Along != null;
        Put(hurt, slash ? _gash : _hole, slash ? new Vector2(Mathf.Clamp(0.17f + hurt.Damage * 0.005f, 0.17f, 0.34f), 0.075f) : Vector2.One * 0.1f);
    }

    private void Put(Injury hurt, Texture2D look, Vector2 size)
    {
        var (bone, from, to) = Nearest(hurt.Zone, Fighter.Blow?.At);
        if (bone == null) return;
        Vector3 aim = Fighter.Blow?.At is { } point && point.DistanceTo(Geometry3D.GetClosestPointToSegment(point, from, to)) < 0.6f ? point : from.Lerp(to, (float)GD.RandRange(0.25, 0.75));
        Vector3 on = Geometry3D.GetClosestPointToSegment(aim, from, to), axis = (to - from).Normalized(), out_ = aim - on - (Fighter.Blow?.Direction ?? -Fighter.Facing) * 0.4f;     // more to the side the blow came from
        out_ = (out_ - axis * out_.Dot(axis)).Normalized();
        if (out_ == Vector3.Zero) out_ = axis.Cross(Vector3.Up).IsZeroApprox() ? Vector3.Forward : axis.Cross(Vector3.Up).Normalized();
        Vector3 way = Fighter.Blow?.Along ?? axis.Rotated(out_, GD.Randf() * Mathf.Tau);

        var old = _marks.FindAll(m => m.Zone == hurt.Zone);
        if (old.Count >= MostOnOnePart) Drop(old[0]);
        var holder = Holder(bone);
        var mark = new Mark { Zone = hurt.Zone, Lost = 1f - Fighter.Wounds.Health(hurt.Zone), Wound = Stick(holder, look, on, out_, way, new Vector3(size.X, Deep, size.Y)) };
        mark.Top = holder.GlobalTransform.AffineInverse() * Facing(on, out_, Vector3.Down, false);
        if (hurt.Bled > 0 && look != _bruise) mark.Run = Stick(holder, _run, on, out_, Vector3.Down, new Vector3(0.1f, Deep, 0.02f), false);
        _marks.Add(mark);
    }

    // Y out of the skin, X (or else Z) along the way
    private static Transform3D Facing(Vector3 on, Vector3 out_, Vector3 way, bool wide)
    {
        way -= out_ * way.Dot(out_);
        way = way.LengthSquared() < 0.001f ? out_.Cross(Mathf.Abs(out_.X) < 0.9f ? Vector3.Right : Vector3.Forward).Normalized() : way.Normalized();
        return new Transform3D(wide ? new Basis(way, out_, way.Cross(out_)) : new Basis(out_.Cross(way), out_, way), on + out_ * Deep * 0.5f);
    }

    private static Decal Stick(Node3D holder, Texture2D look, Vector3 on, Vector3 out_, Vector3 way, Vector3 size, bool wide = true)
    {
        var decal = new Decal { TextureAlbedo = look, Size = size, CullMask = Skin, UpperFade = 0.01f, LowerFade = 0.01f, NormalFade = 0.2f };
        holder.AddChild(decal);
        decal.GlobalTransform = Facing(on, out_, way, wide);
        return decal;
    }

    public override void _Process(double delta)
    {
        for (int i = _marks.Count - 1; i >= 0; i--)
        {
            var mark = _marks[i];
            float lost = 1f - Fighter.Wounds.Health(mark.Zone);
            if (lost <= 0f || !Enabled || !Wounds.Enabled) { Drop(mark); continue; }
            var shade = Colors.White with { A = Mathf.Clamp(lost / Mathf.Max(mark.Lost, 0.01f), 0f, 1f) };
            mark.Wound.Modulate = shade;
            if (mark.Run == null) continue;
            int bleed = Fighter.Wounds.Bleed(mark.Zone);
            // Dry blood is darker
            mark.Run.Modulate = bleed > 0 ? shade : mark.Run.Modulate.Lerp(new Color(0.55f, 0.5f, 0.5f, shade.A), Mathf.Min(1f, (float)delta * 0.3f));
            if (bleed == 0 || mark.Ran >= 0.34f) continue;
            mark.Ran = Mathf.Min(0.34f, mark.Ran + (bleed == 2 ? 0.09f : 0.03f) * (float)delta);
            mark.Run.Size = mark.Run.Size with { Z = 0.03f + mark.Ran };
            var top = mark.Run.GetParent<Node3D>().GlobalTransform * mark.Top;
            top.Basis = top.Basis.Orthonormalized();
            mark.Run.GlobalTransform = top.TranslatedLocal(Vector3.Back * mark.Run.Size.Z * 0.5f);
        }
    }

    private void Drop(Mark mark)
    {
        mark.Wound.QueueFree();
        mark.Run?.QueueFree();
        _marks.Remove(mark);
    }

    // --- the bones

    private static (string From, string To)[] BonesOf(BodyZone zone) => zone switch
    {
        BodyZone.Head => [("Head", "HeadTop_End")],
        BodyZone.Torso => [("Spine", "Neck")],
        BodyZone.LeftArm => [("LeftArm", "LeftForeArm"), ("LeftForeArm", "LeftHand")],
        BodyZone.RightArm => [("RightArm", "RightForeArm"), ("RightForeArm", "RightHand")],
        BodyZone.LeftLeg => [("LeftUpLeg", "LeftLeg"), ("LeftLeg", "LeftFoot")],
        _ => [("RightUpLeg", "RightLeg"), ("RightLeg", "RightFoot")],
    };

    // The bone of that part closest to the point, or any of them
    private (string Bone, Vector3 From, Vector3 To) Nearest(BodyZone zone, Vector3? to)
    {
        (string, Vector3, Vector3) best = default;
        float least = float.MaxValue;
        foreach (var (a, b) in BonesOf(zone))
        {
            if (Find(a) is not (>= 0 and var one) || Find(b) is not (>= 0 and var two)) continue;
            Vector3 p = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(one).Origin, q = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(two).Origin;
            float far = to is { } point ? point.DistanceTo(Geometry3D.GetClosestPointToSegment(point, p, q)) : GD.Randf();
            if (far < least) (least, best) = (far, (Skeleton.GetBoneName(one), p, q));
        }
        return best;
    }

    private int Find(string name)
    {
        for (int i = 0; i < Skeleton.GetBoneCount(); i++)
            if (Skeleton.GetBoneName(i).ToString() is var full && full.EndsWith(name) && (full.Length == name.Length || !char.IsLetter(full[^(name.Length + 1)]))) return i;
        return -1;
    }

    private BoneAttachment3D Holder(string bone)
    {
        if (_bones.TryGetValue(bone, out var holder) && IsInstanceValid(holder)) return holder;
        Skeleton.AddChild(_bones[bone] = holder = new BoneAttachment3D { BoneName = bone });
        holder.GlobalTransform = Skeleton.GlobalTransform * Skeleton.GetBoneGlobalPose(Skeleton.FindBone(bone));     // it only follows from the next frame on
        return holder;
    }

    // --- the looks, painted here: no art fits this low-poly model, and it would need its own licence

    // From -1 to 1 both ways, and some noise
    private static ImageTexture Paint(int wide, int high, System.Func<float, float, float, Color> at)
    {
        var noise = new FastNoiseLite { Frequency = 0.09f, Seed = wide * 3 + high };
        using var image = Image.CreateEmpty(wide, high, true, Image.Format.Rgba8);
        for (int y = 0; y < high; y++)
            for (int x = 0; x < wide; x++)
                image.SetPixel(x, y, at((x + 0.5f) / wide * 2f - 1f, (y + 0.5f) / high * 2f - 1f, noise.GetNoise2D(x, y) * 0.5f + 0.5f));
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }
}
