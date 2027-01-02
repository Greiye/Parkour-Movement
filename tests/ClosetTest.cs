using System;
using System.Linq;
using Godot;
using ParkourClasses;

// KORI's two outfits, their colors, the dog, and the closet that changes them
public partial class ClosetTest : Node
{
    private int _failures;
    private DemoPlayer _player;

    private void Check(string what, bool ok, string saw = "")
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")} {what}   {saw}");
        if (!ok) _failures++;
    }

    private MeshInstance3D Kori => (MeshInstance3D)_player.Visual.FindChild("KORI", true, false);
    private bool CoatSwings => ((SpringBoneSimulator3D)_player.Visual.FindChild("CoatSprings", true, false)).Active;
    // The player's camera keeps the head as a mesh of its own, to leave it out in first person
    private MeshInstance3D[] Heads => Kori.GetParent().GetChildren().OfType<MeshInstance3D>().Where(m => m.Name.ToString().StartsWith("KORIHead")).ToArray();
    private int Worn => Triangles(Kori.Mesh) + Heads.Sum(h => Triangles(h.Mesh));
    private static int Triangles(Mesh mesh) => mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Index].AsInt32Array().Length / 3;
    private Color Dye(int x, int y) => BodyLook.Under(Kori).DetailAlbedo.GetImage().GetPixel(x / 2, y / 2);
    private static bool Same(Color a, Color b) => Mathf.Abs(a.R - b.R) + Mathf.Abs(a.G - b.G) + Mathf.Abs(a.B - b.B) < 0.03f;
    private static readonly Vector2I Chest = new(806, 90), Thigh = new(780, 260), Wrist = new(660, 168);

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async System.Threading.Tasks.Task Run()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _player = map.GetNode<DemoPlayer>("Player");
        await Frames(10);

        Check("Starts as KORI in the fitted outfit", _player.Visual.Visible && _player.Outfit == Outfit.Fitted && !CoatSwings);
        int fitted = Worn;
        Check("Under 1,000 triangles", fitted is > 500 and <= 1000, $"{fitted}");
        Check("Slate top, charcoal leggings", Same(Dye(Chest.X, Chest.Y), Outfits.Tops[0].Color) && Same(Dye(Wrist.X, Wrist.Y), Outfits.Tops[0].Color) && Same(Dye(Thigh.X, Thigh.Y), Outfits.Leggings[0].Color));
        _player.UseClass("Fighter");
        Check("A class colors the top", Same(Dye(Chest.X, Chest.Y), _player.Classes.Kit.Definition.Shirt) && Same(Dye(Thigh.X, Thigh.Y), Outfits.Leggings[0].Color));

        // The same skeleton under both: every bind on a bone of its own name, at the same rest
        var bones = Kori.GetNode<Skeleton3D>(Kori.Skeleton);
        var skin = Kori.Skin;
        _player.Outfit = Outfit.LabCoat;
        _player.Dress();
        var old = Kori.Skin;
        int Bone(Skin of, int i) => of.GetBindName(i) != "" ? bones.FindBone(of.GetBindName(i)) : of.GetBindBone(i);
        Check("Both outfits hang on the same bones", skin.GetBindCount() == old.GetBindCount() && Enumerable.Range(0, skin.GetBindCount()).All(i =>
            Bone(skin, i) >= 0 && Bone(skin, i) == Bone(old, i) && skin.GetBindPose(i).Origin.DistanceTo(old.GetBindPose(i).Origin) < 0.001f), $"{skin.GetBindCount()} binds");
        Check("The lab coat is the old model, and swings", Worn == 977 && Heads.Length == 1 && CoatSwings, $"{Worn}, {Heads.Length} heads");
        _player.UseClass("None");
        Check("Undyed without a class", BodyLook.Under(Kori) == null);

        // At the wardrobe, with the button
        _player.GlobalPosition = Closet.Spot + new Vector3(1.15f, 0.1f, 0.95f);
        _player.Velocity = Vector3.Zero;
        await Frames(20);
        var use = Interactable.All.Single(i => i.Called == "The closet");
        Check("The wardrobe is in reach and opens it", use.Live && _player.GlobalPosition.DistanceTo(use.GlobalPosition) < use.Range);
        use.Act();
        await Frames(3);
        var closet = GetTree().Root.GetNode<Closet>("Closet");
        Check("The world waits", GetTree().Paused);
        void Pick(OptionButton row, int i) { row.Select(i); row.EmitSignal(OptionButton.SignalName.ItemSelected, i); }
        Pick(closet.Clothes, 0);
        Pick(closet.Tops, 4);
        Pick(closet.Leggings, 2);
        Check("What is picked is put on", Worn == fitted && Heads.Length == 1 && Same(Dye(Chest.X, Chest.Y), Outfits.Tops[4].Color) && Same(Dye(Thigh.X, Thigh.Y), Outfits.Leggings[2].Color));
        _player.Classes.Self.Take(new HitInfo { Damage = 5f, Direction = Vector3.Back, NeverKills = true });      // before the marks have seen the new clothes
        Check("A hit right then marks them", _player.FindChildren("*", "", true, false).OfType<WoundMarks>().First().On(BodyZone.Torso).Blows > 0f);
        _player.UseClass("Fighter");
        Check("A picked color stays over the class's", Same(Dye(Chest.X, Chest.Y), Outfits.Tops[4].Color));
        Pick(closet.Body, 1);
        Check("The dog", _player.Dog is { Visible: true } && !_player.Visual.Visible && closet.Clothes.Disabled);

        // As on the next start
        (_player.PlayAsDog, _player.Top, _player.Leggings) = (false, 0, 0);
        _player.Dress();
        OptionsStore.Apply();
        Check("Kept for the next run", _player.PlayAsDog && _player.Top == 4 && _player.Leggings == 2 && _player.Dog.Visible, $"{_player.PlayAsDog} {_player.Top} {_player.Leggings}");
        _player.HumanOnly = true;
        _player.Dress();
        Check("Only the human body where the dog can't be", _player.Visual.Visible && !_player.Dog.Visible);
        _player.HumanOnly = false;
        Pick(closet.Body, 0);
        Check("And KORI again", _player.Visual.Visible && !_player.Dog.Visible && _player.Dog.ProcessMode == ProcessModeEnum.Disabled);
        await Woman(closet, Pick, fitted);
        closet.FindChild("Done", true, false).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(4);
        Check("Done goes back to the game", GetTree().Root.GetNodeOrNull("Closet") == null && !GetTree().Paused);
    }

    // Soldier Woman: the same skeleton with her own proportions, and everything that hangs on it
    private async System.Threading.Tasks.Task Woman(Closet closet, Action<OptionButton, int> pick, int fitted)
    {
        var bones = _player.Weapons.Skeleton;
        float Arm() => bones.GetBoneGlobalRest(bones.FindBone("mixamorig_RightForeArm")).Origin.DistanceTo(bones.GetBoneGlobalRest(bones.FindBone("mixamorig_RightHand")).Origin);
        bool Swings(string bone) => bones.GetChildren().OfType<SpringBoneSimulator3D>().Any(s => s.Active && Enumerable.Range(0, s.SettingCount).Any(i => bones.GetBoneName(s.GetRootBone(i)) == bone));
        int All(Mesh mesh) => Enumerable.Range(0, mesh.GetSurfaceCount()).Sum(s => mesh.SurfaceGetArrays(s)[(int)Mesh.ArrayType.Index].AsInt32Array().Length / 3);
        Material On(string name)
        {
            for (int s = 0; s < Kori.Mesh.GetSurfaceCount(); s++) if (Kori.Mesh.SurfaceGetMaterial(s).ResourceName == name) return BodyLook.Under(Kori, s) ?? Kori.Mesh.SurfaceGetMaterial(s);
            return null;
        }
        float arm = Arm();
        pick(closet.Tops, 0);
        pick(closet.Leggings, 0);
        pick(closet.Body, 2);
        await Frames(5);
        Check("Soldier Woman", _player.Visual.Visible && _player.Worn == Outfit.TankAndCargo && closet.Clothes.Selected == (int)Outfit.TankAndCargo && closet.Clothes.IsItemDisabled(0) && !closet.Clothes.IsItemDisabled(2));
        int all = All(Kori.Mesh) + Heads.Sum(h => All(h.Mesh));
        Check("All of her, with the head by itself", all is > 7000 and < 8000 && Heads.Length == 1 && All(Heads[0].Mesh) > 1500, $"{all}, head {Heads.Sum(h => All(h.Mesh))}");
        int off = Enumerable.Range(0, Kori.Skin.GetBindCount()).Count(i => bones.FindBone(Kori.Skin.GetBindName(i)) is var b && (b < 0 || (bones.GetBoneGlobalRest(b) * Kori.Skin.GetBindPose(i)).Origin.Length() > 0.002f));
        Check("Every joint where her mesh has it", off == 0 && Mathf.Abs(Arm() - arm) > 0.003f, $"{off} off, forearm {arm:0.000} to {Arm():0.000}");
        Check("Her own hair, cloth and soft parts swing and Kori's don't", Swings("Hair_bun_0") && Swings("Cloth_thigh_L_0") && Swings("LeftGlute") && Swings("LeftChest") && !Swings("Hair_0_0") && !CoatSwings);
        Check("The class colors her top, and her pants stay", On("top_tank") is StandardMaterial3D top && Same(top.AlbedoColor, _player.Classes.Kit.Definition.Shirt) && On("bottom_cargo") == Kori.Mesh.SurfaceGetMaterial(Enumerable.Range(0, Kori.Mesh.GetSurfaceCount()).First(s => Kori.Mesh.SurfaceGetMaterial(s).ResourceName == "bottom_cargo")));
        pick(closet.Leggings, 2);
        Check("Picked pants", On("bottom_cargo") is StandardMaterial3D pants && Same(pants.AlbedoColor, Outfits.Leggings[2].Color));
        var marks = _player.FindChildren("*", "", true, false).OfType<WoundMarks>().First();
        marks.Clean();
        foreach (var way in new[] { Vector3.Back, Vector3.Forward, Vector3.Left }) _player.Classes.Self.Take(new HitInfo { Damage = 5f, Direction = way, NeverKills = true });
        Check("Hits mark her", Enum.GetValues<BodyZone>().Any(z => marks.On(z).Blows > 0f));
        GetTree().Paused = false;
        await Frames(40);
        // Where a blow to the eye is aimed, in her head at rest, against where her eyes are painted
        int head = bones.FindBone("mixamorig_Head");
        Vector3 aim = bones.GetBoneGlobalRest(head) * (bones.GlobalTransform * bones.GetBoneGlobalPose(head)).AffineInverse() * _player.Classes.Self.PointOn(Small.LeftEye), eye = default;
        int seen = 0;
        for (int n = 0; n < marks.Map.Eye.Length; n++) if (marks.Map.Eye[n] == 1) { eye += marks.Map.At[n]; seen++; }
        Check("A blow to the eye is aimed at hers", seen > 0 && (aim - eye / seen).Length() * bones.GlobalBasis.Scale.X < 0.035f, $"{aim:0.000} {eye / Mathf.Max(seen, 1):0.000}");
        GetTree().Paused = true;
        Check("And she is in her clothes' marks shader", Enumerable.Range(0, Kori.Mesh.GetSurfaceCount()).Count(s => Kori.GetSurfaceOverrideMaterial(s) is ShaderMaterial) >= 3);
        var face = closet.FindChildren("Expressions", "", true, false).OfType<Expressions>().Single();
        foreach (string mood in Expressions.Moods.ToArray())
        {
            face.Feels = () => (mood, false);
            await Frames(2);
            if (face.Mood != mood || face.Shows("Mouth") == "") Check("Shows " + mood, false, face.Shows("Mouth"));
        }
        for (int i = 0; i < 900 && face.Shows("Eye_L") != "closed"; i++) await Frames(1);
        Check("Blinks", face.Shows("Eye_L") == "closed" && face.Shows("Eye_R") == "closed");
        _player.Person = Person.Kori;
        _player.Dress();
        OptionsStore.Apply();
        Check("Kept for the next run too", _player.Person == Person.SoldierWoman);
        pick(closet.Body, 0);
        Check("And all Kori again", Worn == fitted && Heads.Length == 1 && Mathf.Abs(Arm() - arm) < 0.0001f && bones.MotionScale == 1f && Swings("Hair_0_0") && !Swings("Hair_bun_0"), $"{Worn}");
    }

    private async System.Threading.Tasks.Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
