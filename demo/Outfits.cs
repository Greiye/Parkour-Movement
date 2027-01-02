using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

public enum Person { Kori, SoldierWoman }
public enum Outfit { Fitted, LabCoat, TankAndCargo }

// What the player's people wear. Every outfit is a mesh called KORI for the one skeleton in kori.glb, so changing clothes swaps the mesh and
// leaves the clips, the weapons and the springs as they are. Another person is the same skeleton again with its joints moved to where hers are. The fitted one shows the body's own shape: nothing pokes through unseen.
public static class Outfits
{
    public static readonly string[] Names = ["Fitted top and leggings", "Lab coat", "Tank top and cargo pants"];
    private static readonly string[] Files = ["res://demo/models/kori_fitted.glb", "res://demo/models/kori.glb", "res://demo/models/soldier_woman.glb"];
    public const string Rig = "res://demo/models/kori.glb";
    private static readonly string[] Rigs = [Rig, "res://demo/models/soldier_woman.glb"];        // whose joints, by Person
    public static Outfit[] Of(Person person) => person == Person.Kori ? [Outfit.Fitted, Outfit.LabCoat] : [Outfit.TankAndCargo];

    // The first of each is no pick: the class's color, or the outfit's own without a class
    public static readonly (string Name, Color Color)[] Tops =
    [
        ("Class color", new(0.45f, 0.55f, 0.72f)), ("Slate", new(0.45f, 0.55f, 0.72f)), ("White", new(0.95f, 0.95f, 0.95f)), ("Black", new(0.13f, 0.13f, 0.15f)),
        ("Crimson", new(0.72f, 0.14f, 0.18f)), ("Teal", new(0.12f, 0.58f, 0.56f)), ("Violet", new(0.5f, 0.34f, 0.72f)), ("Gold", new(0.9f, 0.68f, 0.2f)),
    ];
    public static readonly (string Name, Color Color)[] Leggings =
    [
        ("Charcoal", new(0.24f, 0.25f, 0.3f)), ("Grey", new(0.55f, 0.56f, 0.6f)), ("Navy", new(0.14f, 0.2f, 0.4f)), ("Plum", new(0.36f, 0.16f, 0.34f)), ("Moss", new(0.3f, 0.38f, 0.22f)), ("Sand", new(0.75f, 0.66f, 0.5f)),
    ];

    // Where the suit is on the fitted texture, front and back, and where its leggings are (tools/kori/low.py prints them)
    private static readonly Rect2I[] Suit = [new(648, 0, 318, 465), new(0, 465, 318, 465)], Legs = [new(712, 165, 190, 300), new(64, 630, 190, 300)];
    private const int Texture = 1024, Small = 512;

    // Where the models have skin, hair and eyes on their textures, for the marks on them. Taken from the pictures themselves, in pixels
    public static void Chart()
    {
        static Rect2[] On(float size, params Rect2[] all) => all.Select(r => new Rect2(r.Position / size, r.Size / size)).ToArray();
        Rect2[] eyes = On(Texture, new(48, 172, 86, 48), new(190, 172, 86, 48));
        var kori = new Color(0.93f, 0.83f, 0.77f);
        BodyChart.Faces["kori_fitted_0"] = new(On(Texture, new(0, 0, 648, 353), new(734, 465, 276, 92)), On(Texture, new Rect2(318, 465, 416, 208)), eyes, kori);
        BodyChart.Faces["kori_0"] = new(On(Texture, new(0, 0, 648, 353), new(170, 724, 300, 100)), On(Texture, new Rect2(528, 362, 416, 208)), eyes, kori);
        Rect2[] all = [new(0f, 0f, 1f, 1f)];
        var woman = new Color(0.93f, 0.72f, 0.63f);
        foreach (string bare in new[] { "body", "head" }) BodyChart.Faces["soldier_woman_" + bare] = new(all, [], [], woman);
        BodyChart.Faces["soldier_woman_face"] = new(all, [], On(Texture, new(33, 19, 190, 101), new(33, 338, 190, 102)), woman);
        BodyChart.Faces["soldier_woman_hair"] = new([], all, [], woman);
        foreach (string cloth in new[] { "top_tank", "bottom_cargo", "shoes_boots" }) BodyChart.Faces["soldier_woman_" + cloth] = new([], [], [], woman);
        BodyChart.Faces["soldier_HeadTexture"] = new([], [], On(256, new Rect2(6, 72, 60, 36)));
        BodyChart.Faces["soldier_BootsAndSkinTexture"] = new(On(256, new Rect2(116, 156, 140, 100)), [], []);
    }
    private static Rect2I Shrunk(Rect2I at) => new(at.Position * Small / Texture, at.Size * Small / Texture);

    private static readonly Dictionary<Outfit, (Mesh Mesh, Skin Skin)> Sewn = new();
    private static readonly Dictionary<(Color, Color), StandardMaterial3D> Dyed = new();
    private static ImageTexture _mask;

    private static readonly Dictionary<Person, (Dictionary<string, (string Parent, Transform3D At)> Bones, float Hips)> Built = new();
    private static readonly Dictionary<(Mesh, int, Color), StandardMaterial3D> Tinted = new();
    private const string Who = "person";

    // Her joints or Kori's. What bones the skeleton lacks, for her own hair and cloth, it gets and keeps
    private static bool Become(Skeleton3D skeleton, Person person)
    {
        if ((Person)skeleton.GetMeta(Who, 0).AsInt32() == person) return false;
        skeleton.SetMeta(Who, (int)person);
        int had = skeleton.GetBoneCount();
        var (bones, hips) = Measure(person);
        foreach (var (name, (parent, rest)) in bones)
        {
            int bone = skeleton.FindBone(name);
            if (bone < 0) skeleton.SetBoneParent(bone = skeleton.AddBone(name), skeleton.FindBone(parent));
            skeleton.SetBoneRest(bone, rest);
            skeleton.SetBonePosePosition(bone, rest.Origin);
            if (bone >= had) skeleton.SetBonePoseRotation(bone, rest.Basis.GetRotationQuaternion());
        }
        skeleton.MotionScale = hips / Measure(Person.Kori).Hips;       // the clips move Kori's hips
        if (skeleton.GetBoneCount() > had) SoftParts.Also(skeleton, had);
        return true;
    }

    private static (Dictionary<string, (string, Transform3D)> Bones, float Hips) Measure(Person person)
    {
        if (Built.TryGetValue(person, out var built)) return built;
        var model = GD.Load<PackedScene>(Rigs[(int)person]).Instantiate();
        var from = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        var bones = new Dictionary<string, (string, Transform3D)>();
        for (int i = 0; i < from.GetBoneCount(); i++) bones[from.GetBoneName(i)] = (from.GetBoneParent(i) is >= 0 and var p ? from.GetBoneName(p) : "", from.GetBoneRest(i));
        built = Built[person] = (bones, from.GetBoneGlobalRest(from.FindBone("mixamorig_Hips")).Origin.Y);
        model.Free();
        return built;
    }

    // classColor is null without a class. True when it became somebody else's body
    public static bool Wear(Node3D model, Outfit outfit, int top, int legs, Color? classColor)
    {
        if (model.FindChild("KORI", true, false) is not MeshInstance3D body) return false;
        var person = outfit == Outfit.TankAndCargo ? Person.SoldierWoman : Person.Kori;
        var skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        bool other = Become(skeleton, person);
        var (mesh, skin) = Sew(outfit);
        if (body.Mesh != mesh)
        {
            for (int s = 0; s < body.GetSurfaceOverrideMaterialCount(); s++) body.SetSurfaceOverrideMaterial(s, null);
            (body.Mesh, body.Skin) = (mesh, skin);
        }
        // Only the springs of what is on swing
        var own = Measure(person).Bones;
        foreach (var springs in skeleton.GetChildren().OfType<SpringBoneSimulator3D>())
        {
            bool swings = own.ContainsKey(skeleton.GetBoneName(springs.GetRootBone(0))) && (springs.Name != "CoatSprings" || outfit == Outfit.LabCoat);
            if (springs.Active == swings) continue;
            springs.Active = swings;
            if (swings) springs.Reset();
        }
        if (person == Person.SoldierWoman)
        {
            var face = model.GetNodeOrNull<Expressions>("Expressions");
            if (face == null) model.AddChild(face = new Expressions { Name = "Expressions" });
            Color? shirt = top > 0 ? Tops[top].Color : classColor, pants = legs > 0 ? Leggings[legs].Color : null;
            for (int s = 0; s < mesh.GetSurfaceCount(); s++)
            {
                var plain = mesh.SurfaceGetMaterial(s);
                body.SetSurfaceOverrideMaterial(s, face.Own(plain) ?? (plain.ResourceName switch { "top_tank" => shirt, "bottom_cargo" => pants, _ => null } is { } color ? Tint(mesh, s, color) : null));
            }
            return other;
        }
        Color? picked = top > 0 ? Tops[top].Color : classColor;
        if (outfit == Outfit.LabCoat) CombatDummy.Dress(model, picked);
        else body.SetSurfaceOverrideMaterial(0, Dye(mesh, picked ?? Tops[0].Color, Leggings[legs].Color));
        return other;
    }

    // Her clothes are painted in their own colours, so another one goes over the same picture in grey
    private static StandardMaterial3D Tint(Mesh mesh, int surface, Color color)
    {
        if (Tinted.TryGetValue((mesh, surface, color), out var paint)) return paint;
        paint = (StandardMaterial3D)mesh.SurfaceGetMaterial(surface).Duplicate();
        var picture = paint.AlbedoTexture.GetImage();
        if (picture.IsCompressed()) picture.Decompress();
        picture.ClearMipmaps();
        picture.Convert(Image.Format.L8);
        byte[] grey = picture.GetData();
        float usual = Math.Max(1f, grey.Sum(static g => (long)g) / (float)grey.Length);
        for (int i = 0; i < grey.Length; i++) grey[i] = (byte)Mathf.Clamp((0.45f + 0.4f * grey[i] / usual) * 255f, 0f, 255f);
        picture = Image.CreateFromData(picture.GetWidth(), picture.GetHeight(), false, Image.Format.L8, grey);
        picture.GenerateMipmaps();
        (paint.AlbedoTexture, paint.AlbedoColor) = (ImageTexture.CreateFromImage(picture), color);
        return Tinted[(mesh, surface, color)] = paint;
    }

    private static (Mesh, Skin) Sew(Outfit outfit)
    {
        if (Sewn.TryGetValue(outfit, out var sewn)) return sewn;
        var model = GD.Load<PackedScene>(Files[(int)outfit]).Instantiate();
        var body = (MeshInstance3D)model.FindChild("KORI", true, false);
        sewn = Sewn[outfit] = (body.Mesh, body.Skin);
        model.Free();
        return sewn;
    }

    // The suit is painted white, so a dye goes on as it is and the shading stays
    private static StandardMaterial3D Dye(Mesh mesh, Color top, Color legs)
    {
        if (Dyed.TryGetValue((top, legs), out var paint)) return paint;
        if (_mask == null)
        {
            var mask = Image.CreateEmpty(Small, Small, false, Image.Format.L8);
            foreach (var cell in Suit) mask.FillRect(Shrunk(cell), Colors.White);
            _mask = ImageTexture.CreateFromImage(mask);
        }
        var dye = Image.CreateEmpty(Small, Small, false, Image.Format.Rgb8);
        dye.Fill(top);
        foreach (var cell in Legs) dye.FillRect(Shrunk(cell), legs);
        paint = (StandardMaterial3D)mesh.SurfaceGetMaterial(0).Duplicate();
        (paint.DetailEnabled, paint.DetailBlendMode, paint.DetailMask, paint.DetailAlbedo) = (true, BaseMaterial3D.BlendModeEnum.Mul, _mask, ImageTexture.CreateFromImage(dye));
        return Dyed[(top, legs)] = paint;
    }
}
