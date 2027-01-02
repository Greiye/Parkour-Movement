using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using BuildingModule;
using Godot;
using ParkourMovement;

// Headless test of BuildingModule files: reads them, then drives the demo player through every lane of the yard.
// Run: godot --headless --fixed-fps 60 --path . res://tests/building_test.tscn
public partial class BuildingTest : Node
{
    private DemoPlayer _player;
    private BuildingYard _yard;
    private int _failures;

    private ParkourMotor Motor => _player.Motor;
    private Vector3 At => _player.GlobalPosition;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        _yard = scene.GetNode<BuildingYard>("BuildingYard");
        await Frames(2);
        _player.UseFamiliarity = false; // tested on its own
        Motor.ClumsyMovement = Motor.AttemptBeyondSkill = Motor.LimitedGrip = Motor.UseStamina = false;
        try
        {
            Reading();
            await Props();
            await LowWalls();
            await HighWalls();
            await UnderAndThrough();
            await RunWall();
            await PostsAndBars();
            await Pole();
            await House();
            await PlainHouses();
            await RoundThings();
            await Indoors();
            await Visiting();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private const string Head = "{\"format\":\"build-world\",\"version\":3,\"cell\":0.5,\"thin\":0.15,\"mats\":[\"wood\",\"stone\"],";

    private static string Wrap(string front, string world) => $"{{\"format\":\"iron-sparrow-building\",\"version\":1,\"name\":\"T\",\"front\":\"{front}\",\"world\":{world}}}";

    private void Reading()
    {
        // A 3 x 1 x 1 row of blocks, one of them painted, with a marker at its +x end
        string row = Head + "\"cells\":[[4,2,0,1],[5,2,0,1,\"#ff0000\"],[6,2,0,1]],\"markers\":[{\"kind\":\"loot\",\"x\":3.5,\"y\":1,\"z\":0.25}]}";
        var bare = BuildingFile.Parse(row);
        Check("Blocks join into one solid whatever their paint", bare.Solids.Count == 1 && bare.Visuals.Count == 3 && bare.Solids[0].Size.IsEqualApprox(new(1.5f, 0.5f, 0.5f)), $"{bare.Solids.Count} solid, {bare.Visuals.Count} drawn");
        Check("Centred and on the ground", bare.Solids[0].At.Origin.IsEqualApprox(new(0f, 0.25f, 0f)) && bare.Markers[0].Position.IsEqualApprox(new(0.75f, 0f, 0f)), $"{bare.Markers[0].Position}");
        bool turned = true;
        foreach (var (front, end) in new[] { ("-z", new Vector3(0.75f, 0f, 0f)), ("+x", new(0f, 0f, -0.75f)), ("+z", new(-0.75f, 0f, 0f)), ("-x", new(0f, 0f, 0.75f)) })
            turned &= BuildingFile.Parse(Wrap(front, row)).Markers[0].Position.DistanceTo(end) < 0.001f;
        Check("The door side turns to -Z", turned, "all four sides");

        var walls = BuildingFile.Parse(Head + "\"walls\":[[0,0,0,0,0],[1,0,0,0,0],[0,1,0,0,0],[1,1,0,0,0],[0,0,1,0,0],[0,0,0,1,1]]}");
        Check("Edge walls stay thin and parallel ones apart", walls.Solids.Count == 3 && walls.Solids.All(w => Mathf.IsEqualApprox(Mathf.Min(w.Size.X, w.Size.Z), 0.15f)), string.Join(", ", walls.Solids.Select(w => w.Size)));

        var pieces = BuildingFile.Parse(Head + "\"pieces\":[[1,\"stairs\",0,0,1,0,0],[2,\"pole\",0,0,3,0,0],[3,\"later\",0,0,9,0,0]]}");
        Vector3 top = pieces.Solids[0].At.Basis.Z;
        Check("Stairs rise toward +Z, unknown pieces are named", top.Y > 0.7f && top.Z > 0.7f && pieces.Skipped.SequenceEqual(new[] { "later" }), $"{top}");

        var joined = BuildingFile.Parse(Head + "\"pieces\":[[1,\"pole\",0,0,1,0,0],[2,\"poleS\",0,0,2.5,0,0],[3,\"pole\",0,1,1,0,0],[4,\"beam\",0,0,5,0,1.5708],[5,\"beam\",0,0,5,2,-1.5708]]}");
        Check("Poles and beams end to end become one", joined.Solids.Count == 3 && joined.Solids.Count(s => Mathf.IsEqualApprox(s.Size.Y, 3f)) == 1 && joined.Solids.Count(s => Mathf.IsEqualApprox(s.Size.X, 4f)) == 1, string.Join(", ", joined.Solids.Select(s => s.Size)));

        // Architect saves: yaw, then pitch and roll in 15 degree steps, then extras
        var made = BuildingFile.Parse(Head + "\"pieces\":[[1,\"beam\",0,0,5,0,0,0,0,{\"tags\":[\"beam\"],\"size\":[5.5,0.2,0.2]}],[2,\"beam\",0,0,5,9,0,0,3,{\"size\":[4,0.2,0.2]}],[3,\"beam\",0,0,5,18,0,0,0,{\"size\":[-1,\"x\"]}],[4,\"stairs\",0,0,5,27,0,0,0,{\"size\":[3.5,0.2,2.8284]}]]}");
        Vector3 brace = made.Solids[1].At.Basis.X;
        Check("Stretched pieces keep their length, a bad one is the usual size", Mathf.IsEqualApprox(made.Solids[0].Size.X, 5.5f) && Mathf.IsEqualApprox(made.Solids[2].Size.X, 2f) && Mathf.IsEqualApprox(made.Solids[3].Size.X, 3.5f), string.Join(", ", made.Solids.Select(s => s.Size)));
        Check("Rolled pieces slant", Mathf.IsEqualApprox(brace.X, brace.Y, 0.001f) && Mathf.IsEqualApprox(made.Solids[1].Size.X, 4f), $"{brace}");

        // Two cables end to end, coming down toward +Z
        var ride = BuildingFile.Parse(Head + "\"cells\":[[0,0,0,0]],\"pieces\":[[1,\"zipLine\",0,0.25,3.25,4.25,3.1416],[2,\"zipLine\",0,0.25,1.25,12.25,3.1416]]}");
        Check("Zip lines end to end become one, and stay out of the solids", ride.Cables.Count == 1 && Mathf.Abs(ride.Cables[0].Size.Z - 2f * new Vector2(8f, 2f).Length()) < 0.01f && ride.Solids.Count == 1 && ride.Size.IsEqualApprox(Vector3.One * 0.5f), $"{ride.Cables.Count} of {ride.Cables[0].Size.Z:0.0} m");

        int refused = 0;
        foreach (var bad in new[] { "{}", Head + "\"cells\":[]}", row.Replace("\"version\":3", "\"version\":4"), "nonsense" })
            try { BuildingFile.Parse(bad); } catch (Exception) { refused++; }
        Check("Refuses what it can't read", refused == 4, $"{refused} of 4");

        var yard = _yard.GetNode<Building>("Yard");
        int bodies = yard.GetChildren().OfType<StaticBody3D>().Count();
        var temple = BuildingFile.Parse(FileAccess.GetFileAsString("res://demo/chapter1/drowned-temple.building.json"));
        Check("Ruin pieces are drawn and solid as their file says", temple.Skipped.Count == 0 && temple.Visuals.Count(b => b.Part == "ruinDoor") == 10 && temple.Solids.Count(b => b.Part == "ruinDoor") == 3
            && temple.Solids.Count(b => b.Part == "ruinSteps" && Mathf.Abs(b.At.Basis.Y.Z) > 0.3f) == 2, $"{temple.Visuals.Count} drawn, {temple.Solids.Count} solid");
        Check("The yard is whole", yard.Data.Skipped.Count == 0 && yard.Data.Markers.Count(m => m.Kind == "station") == 17 && bodies == 20, $"{yard.Data.Solids.Count} solids in {bodies} bodies");
        Check("The training yard's own floors get its ground", new[] { "../Course/Floor", "../Course/FloorEast" }.All(f => _yard.GetNode<CsgBox3D>(f).Material == YardModel.Ground), "both");
        var big = Pictures(_yard.GetTree().Root).Where(t => Mathf.Max(t.GetWidth(), t.GetHeight()) > 64).Select(t => t.ResourcePath).Where(path => path != "" && !NotYetPixels.Any(path.Contains)).Distinct().ToArray();
        Check("No picture on the yard's things is larger than a pixel tile", big.Length == 0, string.Join(", ", big));

        // What tools/nine_slice.mjs measured comes through the import and a sword made into one mesh, and nothing is off the sheet
        var jeep = GD.Load<PackedScene>(SteamJeep.JeepModel.Source).Instantiate();
        var rimmed = jeep.FindChildren("*", "MeshInstance3D", true, false).Select(n => ((MeshInstance3D)n).Mesh).Append(YardModel.Make("barrel").Mesh).Append(YardModel.Make("timber-tower").Mesh).Append(ParkourClasses.LooseWeapon.OneMesh(ParkourWeapons.WeaponModels.Sword())).ToArray();
        bool Measured(Mesh mesh, int i) => mesh.SurfaceGetArrays(i) is var a && a[(int)Mesh.ArrayType.Custom0].AsFloat32Array().Length == 4 * a[(int)Mesh.ArrayType.Vertex].AsVector3Array().Length
            && a[(int)Mesh.ArrayType.TexUV2].AsVector2Array().All(t => t.X > -0.01f && t.X < 15.01f && Mathf.Abs(t.X - Mathf.Round(t.X)) < 0.01f && Mathf.Abs(t.Y) < 8.01f);
        var lost = rimmed.Where(m => !Enumerable.Range(0, m.GetSurfaceCount()).Any(i => Measured(m, i))).ToArray();
        Check("Every rimmed model has its faces measured", rimmed.Length == 39 && lost.Length == 0, $"{rimmed.Length} meshes, without: {lost.Length}");
        jeep.Free();
    }

    // What still has larger pictures than the pixel style's 64. Only ever take lines out
    private static readonly string[] NotYetPixels = 
    {
        "pixel_style/sheet",                                    // stays: sixteen such tiles in one
        "ground_noise",                                         // stays: it has no pixels to see
        "marks/body_marks",                                     // stays: a mask of 32 pixel cells for the marks on bodies, not a picture
        "delta_atlas",                                          // stays: sixty-four such tiles in one
        "models/kori", "models/soldier",                        // people
    };

    private static IEnumerable<Texture2D> Pictures(Node root)
    {
        foreach (var thing in root.FindChildren("*", "GeometryInstance3D", true, false).Cast<GeometryInstance3D>())
        {
            var mesh = (thing as MeshInstance3D)?.Mesh ?? (thing as MultiMeshInstance3D)?.Multimesh?.Mesh;
            var paints = new List<Material> { thing.MaterialOverride, thing is CsgShape3D ? thing.Get("material").AsGodotObject() as Material : null };
            for (int i = 0; i < (mesh?.GetSurfaceCount() ?? 0); i++) paints.Add((thing as MeshInstance3D)?.GetSurfaceOverrideMaterial(i) ?? mesh.SurfaceGetMaterial(i));
            foreach (var paint in paints)
                if (paint is BaseMaterial3D plain) foreach (var picture in new[] { plain.AlbedoTexture, plain.NormalTexture }) { if (picture != null) yield return picture; }
                else if (paint is ShaderMaterial own && own.Shader != null)
                    foreach (var uniform in own.Shader.GetShaderUniformList()) if (own.GetShaderParameter(uniform.AsGodotDictionary()["name"].AsString()).AsGodotObject() is Texture2D picture && picture.ResourcePath != "") yield return picture;
        }
    }

    private async Task Props()
    {
        string room = Head + "\"cells\":[[0,0,0,0],[1,0,0,0],[0,0,1,0],[1,0,1,0]],\"decor\":[" +
            "{\"type\":\"propChest\",\"pos\":{\"x\":0.5,\"y\":0.5,\"z\":0.5},\"yaw\":0}," +
            "{\"type\":\"propBarrel\",\"pos\":{\"x\":0.25,\"y\":0.5,\"z\":0.75},\"yaw\":1.5708}," +
            "{\"type\":\"propLater\",\"pos\":{\"x\":0,\"y\":0,\"z\":0},\"yaw\":0}," +
            "{\"type\":\"barrel\",\"pos\":{\"x\":0,\"y\":0,\"z\":0},\"yaw\":0}]}";
        var file = BuildingFile.Parse(room);
        Check("Props and furniture are read, unknown ones named",
            file.Props.Count == 3 && file.Props[0].Type == "propChest" && file.Props[2].Type == "barrel" && file.Skipped.SequenceEqual(new[] { "propLater" }),
            $"{file.Props.Count} props, skipped {string.Join(",", file.Skipped)}");
        var web = BuildingFile.Parse(Wrap("-z", room)[..^1] + ",\"fittings\":{}}");
        Check("Furniture that a file has baked isn't drawn twice", web.Props.Count == 2, $"{web.Props.Count} props");
        Check("Props settle with the building", file.Props[0].At.Origin.IsEqualApprox(new(0f, 0.5f, 0f)), $"{file.Props[0].At.Origin}");

        // Placeholder mode and a missing model both draw a box and keep collision, never crash
        foreach (bool models in new[] { false, true })
        {
            var data = BuildingFile.Parse(room);
            if (models) data.Props.Add(new("propChest", Transform3D.Identity, new("kaykit-missing.glb", 2, 2, 0.65f, 0.5f)));
            var building = new Building { PropModels = models };
            AddChild(building);
            building.Show(data);
            int shapes = building.GetChildren().OfType<StaticBody3D>().Sum(b => b.GetChildCount());
            int boxes = building.GetChildren().OfType<MeshInstance3D>().Count(m => m.Mesh is BoxMesh);
            Check(models ? "A missing prop model falls back to a box" : "PropModels off draws placeholder boxes",
                shapes >= data.Props.Count && boxes >= (models ? 1 : data.Props.Count), $"{shapes} shapes, {boxes} boxes for {data.Props.Count} props");
            RemoveChild(building);
            building.QueueFree();
        }

        var bare = BuildingProps.Defs.Where(def => BuildingProps.Parts(def.Value, "", "").Count == 0).Select(def => def.Key).ToArray();
        Check("Every furnishing of Architect has its model", BuildingProps.Defs.Count >= 220 && bare.Length == 0, $"{BuildingProps.Defs.Count}, without one: {string.Join(", ", bare)}");
        var off = BuildingProps.Defs.Where(def => !Fits(def.Value)).Select(def => def.Key).ToArray();
        Check("And it is as large as in Architect, in the same place", off.Length == 0, string.Join(", ", off));
        var red = BuildingProps.Parts(BuildingProps.Defs["barrel"], "", "#ff0000");
        Check("Paint makes a mesh of its own", red.Count > 0 && red[0].Mesh != BuildingProps.Parts(BuildingProps.Defs["barrel"], "", "")[0].Mesh, $"{red.Count} parts");

        // Twelve barrels here and one arch, twelve more out of the same square
        string many = string.Join(",", Enumerable.Range(0, 24).Select(i => $"{{\"type\":\"barrel\",\"pos\":{{\"x\":{i % 12 * 0.6f + (i < 12 ? 1 : 17)},\"y\":0,\"z\":1}},\"yaw\":0}}"));
        var yard = BuildingFile.Parse(Head + "\"cells\":[[0,0,0,0]],\"decor\":[" + many + ",{\"type\":\"stoneArch\",\"pos\":{\"x\":8,\"y\":0,\"z\":6},\"yaw\":0},{\"type\":\"rug\",\"pos\":{\"x\":8,\"y\":0,\"z\":9},\"yaw\":0}]}");
        var stand = new Building();
        AddChild(stand);
        stand.Show(yard);
        var copies = stand.GetChildren().OfType<MultiMeshInstance3D>().Select(m => m.Multimesh).ToArray();
        int solids = stand.GetChildren().OfType<StaticBody3D>().Sum(b => b.GetChildren().OfType<CollisionShape3D>().Count(c => c.Shape is BoxShape3D));
        Check("Equal props are drawn together, by area", copies.Length == 2 && copies.Sum(c => c.InstanceCount) == 24, $"{copies.Length} draws for {copies.Sum(c => c.InstanceCount)}");
        Check("An arch can be walked through and a rug walked on", solids == 1 + 24 + 3, $"{solids} boxes");
        var rules = Building.Rules;
        Building.Rules = new() { Breakable = true };
        stand.Damage(stand.ToGlobal(yard.Props[0].At.Origin + Vector3.Up * 0.4f), 1e6f, 0.3f);
        stand.FinishNow();
        Building.Rules = rules;
        await Frames(2);
        int left = stand.GetChildren().OfType<StaticBody3D>().Sum(b => b.GetChildren().OfType<CollisionShape3D>().Count(c => c.Shape is BoxShape3D));
        Check("A broken one leaves the others", left == solids - 1, $"{solids} boxes, then {left}");      // headless has no MultiMesh to read back
        RemoveChild(stand);
        stand.QueueFree();
    }

    private static bool Fits(BuildingPropDef def)
    {
        var real = BuildingProps.Parts(def, "", "").Select(part => part.At * part.Mesh.GetAabb()).Aggregate((a, b) => a.Merge(b));
        return (real.Position - def.Box.Position).Length() < 0.06f && (real.End - def.Box.End).Length() < 0.06f;
    }

    private async Task LowWalls()
    {
        async Task<(int vaults, float z)> Run(int rating)
        {
            Vector3 from = await Go("Low walls", rating);
            int vaults = 0;
            Action onVault = () => vaults++;
            Motor.VaultStarted += onVault;
            Input.ActionPress("forward");
            foreach (float wall in new[] { 6f, 12f, 18f })
            {
                await Until(() => At.Z > from.Z + wall - 1.3f, 200);
                await Tap("jump");
                await Until(() => At.Z > from.Z + wall + 1.5f, 90);
            }
            Input.ActionRelease("forward");
            Motor.VaultStarted -= onVault;
            return (vaults, At.Z - from.Z);
        }
        var able = await Run(8);
        Check("Vaults the low walls and the box at agility 8", able.vaults == 3 && able.z > 19f, $"{able.vaults} vaults, {able.z:0.0} m");
        Check("Not at agility 6", (await Run(6)).vaults == 0, "too high");
    }

    private async Task HighWalls()
    {
        Vector3 from = await Go("2 m wall", 8);
        Input.ActionPress("forward");
        await Until(() => At.Z > from.Z + 3.2f, 120);
        await Tap("jump");
        bool up = await Until(() => At.Y > 1.95f && _player.IsOnFloor(), 120);
        Input.ActionRelease("forward");
        Check("Pulls up onto the 2 m wall at agility 8", up, $"at {At.Y:0.0} m");

        from = await Go("High wall", 10);
        Input.ActionPress("forward");
        await Until(() => At.Z > from.Z + 4.9f, 120);
        await Tap("jump");
        bool caught = await Until(() => Motor.IsHanging, 120);
        float edge = Motor.LedgePoint.Y;
        await Frames(15);
        await Tap("jump");
        up = await Until(() => At.Y > 3.95f && _player.IsOnFloor(), 120);
        Input.ActionRelease("forward");
        Check("Runs up the high wall and climbs over at agility 10", caught && Mathf.Abs(edge - 4f) < 0.05f && up, $"edge {edge:0.0} m, at {At.Y:0.0} m");

        from = await Go("Ledge wall", 10);
        Input.ActionPress("forward");
        await Until(() => At.Z > from.Z + 3f, 120);
        await Tap("jump");
        await Until(() => Motor.IsHanging, 60);
        string edges = "";
        for (int i = 0; i < 3 && Motor.IsOnLedge; i++)
        {
            await Until(() => Motor.IsHanging && Motor.LedgeProgress >= 1f, 60);
            await Frames(5);
            edges += $"{Motor.LedgePoint.Y:0.0} ";
            await Tap("jump");
            await Frames(20);
        }
        up = await Until(() => At.Y > 5.95f && _player.IsOnFloor(), 120);
        Input.ActionRelease("forward");
        Check("Goes up the ledge wall", edges == "3.0 4.5 6.0 " && up, $"edges {edges}, at {At.Y:0.0} m");
    }

    private async Task UnderAndThrough()
    {
        Vector3 from = await Go("Slide gate and window", 8);
        bool slid = false;
        VaultKind? vault = null;
        Action onSlide = () => slid = true, onVault = () => vault = Motor.Vault;
        Motor.SlideStarted += onSlide;
        Motor.VaultStarted += onVault;
        Input.ActionPress("forward");
        await Until(() => At.Z > from.Z + 5.8f, 150);
        await Tap("slide");
        await Until(() => At.Z > from.Z + 9.8f, 200);
        bool under = At.Z > from.Z + 9.7f;
        await Until(() => !Motor.IsSliding, 60);
        Input.ActionRelease("forward");
        if (Motor.IsCrouching) await Tap("jump"); // a slide ends lying down
        await Until(() => !Motor.IsCrouching && !Motor.IsRising, 90);
        Input.ActionPress("forward");
        await Until(() => At.Z > from.Z + 14.7f, 200);
        await Tap("jump");
        await Until(() => At.Z > from.Z + 17.5f, 90);
        Input.ActionRelease("forward");
        Motor.SlideStarted -= onSlide;
        Motor.VaultStarted -= onVault;
        Check("Slides under both gates", slid && under, $"slid {slid}, under {under}");
        Check("Dives through the window", vault == VaultKind.Kong && At.Z > from.Z + 17f, $"{vault}, {At.Z - from.Z:0.0} m");
    }

    private async Task RunWall()
    {
        async Task<float> Run(int rating)
        {
            Vector3 from = await Go("Run wall", rating);
            Input.ActionPress("forward");
            await Until(() => At.Z > from.Z + 5.3f, 150);
            await Tap("jump");
            bool on = await Until(() => Motor.IsWallRunning, 40);
            float start = At.Z;
            await Until(() => !Motor.IsWallRunning, 120);
            Input.ActionRelease("forward");
            return on ? At.Z - start : 0f;
        }
        float ran = await Run(12);
        Check("Wall-runs along the run wall at agility 12", ran > 3f, $"{ran:0.0} m");
        Check("Not at agility 10", await Run(10) == 0f, "falls past");
    }

    private async Task PostsAndBars()
    {
        int landed = 0;
        Action onLand = () => landed++;
        Motor.PrecisionLanded += onLand;
        Vector3 from = await Go("Posts and beam", 10);
        for (int i = 0; i < 3; i++)
        {
            await Tap("jump");
            await Until(() => landed > i, 90);
            await Frames(25);
        }
        Motor.PrecisionLanded -= onLand;
        bool posts = landed == 3 && At.Y > 0.95f;
        Input.ActionPress("forward");
        bool balanced = await Until(() => Motor.IsBalancing && At.Z > from.Z + 10.5f, 400);
        Input.ActionRelease("forward");
        Check("Jumps from post to post", posts, $"{landed} landings");
        Check("Balances along the beam", balanced && At.Y > 1.1f, $"{At.Z - from.Z:0.0} m along, at {At.Y:0.0} m");

        await Go("Bars", 12);
        Input.ActionPress("forward");
        await Frames(6);
        await Tap("jump");
        bool swung = await Until(() => Motor.IsOnBar, 60);
        Input.ActionRelease("forward");
        await Tap("slide");
        await Frames(60);
        Check("Swings on a bar and drops off it", swung && !Motor.IsOnBar && _player.IsOnFloor() && At.Y > -0.1f, $"swung {swung}, at {At.Y:0.0} m");
    }

    private async Task Pole()
    {
        await Go("Climbing pole", 10);
        Input.ActionPress("forward");
        await Frames(4);
        await Tap("jump");
        bool on = await Until(() => Motor.IsOnPole, 60);
        await Until(() => At.Y > 3f, 400);
        float high = At.Y;
        await Tap("slide");
        Input.ActionRelease("forward");
        Check("Climbs the pole, past the joint", on && high > 3f, $"on {on}, up to {high:0.0} m");
    }

    // In at the door over its 0.5 m sill, and up the block stairs outside, walking only
    private async Task House()
    {
        Vector3 from = await Go("A generated building", 8);
        Input.ActionPress("forward");
        await Until(() => At.Z > from.Z + 4f, 150);      // a bench stands behind that
        Input.ActionRelease("forward");
        Check("Walks in at the door without a jump at agility 8", At.Z > from.Z + 3.9f && Mathf.Abs(At.Y - 0.5f) < 0.1f, $"{At.Z - from.Z:0.0} m in, floor at {At.Y:0.0} m");

        // The stairs run along the back wall toward +X
        Vector3 foot = from + new Vector3(-7f, 0f, 9.5f);
        await Place(foot, 8, -Mathf.Pi / 2f);
        Input.ActionPress("forward");
        await Until(() => At.Y > 3.4f, 300);
        Input.ActionRelease("forward");
        await Frames(10);
        Check("Runs up its stairs at agility 8", At.Y > 3.4f, $"at {At.Y:0.0} m, {At - from}");
    }

    private async Task PlainHouses()
    {
        Vector3 from = await Go("House: drainpipe", 10);
        Input.ActionPress("forward");
        await Frames(6);
        await Tap("jump");
        bool on = await Until(() => Motor.IsOnPole, 60);
        await Until(() => At.Y > 3.9f, 400);
        float high = At.Y;
        Input.ActionRelease("forward");
        await Frames(3);
        // Round to the roof side, then off it
        Input.ActionPress("right");
        await Until(() => At.Z > from.Z + 2.1f + 0.25f, 200);
        Input.ActionRelease("right");
        Input.ActionPress("forward");
        await Tap("jump");
        await Frames(50);
        Input.ActionRelease("forward");
        await Frames(20);
        Check("Climbs the drainpipe and leaps onto the roof", on && _player.IsOnFloor() && Mathf.Abs(At.Y - 3.5f) < 0.1f, $"on {on}, up to {high:0.0} m, now {At - from}");

        from = await Go("House: handholds", 10);
        Input.ActionPress("forward");
        await Frames(4);
        await Tap("jump");
        bool held = await Until(() => Motor.IsHanging, 60);
        float edge = Motor.LedgePoint.Y;
        for (int i = 0; i < 2; i++)
        {
            await Until(() => Motor.IsHanging && Motor.LedgeProgress >= 1f, 60);
            await Frames(5);
            await Tap("jump");
            await Frames(20);
        }
        bool up = await Until(() => At.Y > 3.45f && _player.IsOnFloor(), 120);
        Input.ActionRelease("forward");
        Check("Up the handholds and over the roof edge", held && Mathf.Abs(edge - 2.9f) < 0.05f && up, $"held {held} at {edge:0.0} m, now {At.Y:0.0} m");

        from = await Go("House: beam between the roofs", 10);
        Input.ActionPress("forward");
        bool balanced = await Until(() => Motor.IsBalancing, 300);
        await Until(() => At.Z > from.Z + 7.5f, 400);
        Input.ActionRelease("forward");
        Check("Crosses the beam from roof to roof", balanced && At.Z > from.Z + 7.4f && At.Y > 3.4f, $"{At - from}");

        from = await Go("House: pipe across the alley", 10);
        Input.ActionPress("forward");
        await Tap("jump");
        bool hung = await Until(() => Motor.IsOnPipe, 60);
        float start = At.Z;
        await Frames(60);
        Input.ActionRelease("forward");
        Check("Hangs along the pipe in the alley", hung && Motor.IsOnPipe && At.Z - start > 0.5f, $"hung {hung}, {At.Z - start:0.0} m");

        from = await Go("House: zip line", 8);
        Input.ActionPress("forward");
        await Until(() => At.Z > from.Z + 1.5f, 60);
        await Tap("jump");
        bool riding = await Until(() => Motor.IsOnZip, 60);
        Input.ActionRelease("forward");
        await Frames(10);
        await Tap("slide");
        await Until(() => !Motor.IsOnZip, 400);
        await Frames(60);
        Check("Rides both lengths of the zip line to the ground", riding && At.Z > from.Z + 12f && _player.IsOnFloor() && At.Y < 0.1f && !Motor.IsFallen, $"riding {riding}, {At - from}");
    }

    private async Task RoundThings()
    {
        Vector3 from = await Go("Log", 8);
        int vaults = 0;
        Action onVault = () => vaults++;
        Motor.VaultStarted += onVault;
        Input.ActionPress("forward");
        await Until(() => At.Z > from.Z + 2.6f, 150);
        await Tap("jump");
        await Until(() => At.Z > from.Z + 5.2f, 90);
        Input.ActionRelease("forward");
        Motor.VaultStarted -= onVault;
        Check("Vaults the log", vaults == 1 && At.Z > from.Z + 5.1f, $"{vaults} vaults, {At.Z - from.Z:0.0} m");

        await Go("Round tower", 12);
        Input.ActionPress("forward");
        await Tap("jump");
        bool hung = await Until(() => Motor.IsHanging, 70);
        Input.ActionRelease("forward");
        await Frames(15);
        Vector3 facing = Motor.LedgeNormal;
        Input.ActionPress("right");
        for (int i = 0; i < 200; i++) { _player.Rotation = new Vector3(0f, Mathf.Atan2(Motor.LedgeNormal.X, Motor.LedgeNormal.Z), 0f); await Frames(1); }
        Input.ActionRelease("right");
        float turned = Mathf.RadToDeg(facing.AngleTo(Motor.LedgeNormal));
        Check("Shimmies round the tower's rim", hung && Motor.IsHanging && turned > 30f, $"{turned:0} degrees round");
    }

    // Walls all round every station of the training yard, which is open to the sky (the campaign has a site of its own and starts in the street;
    // the stat yard's four stations stand outdoors on their own slab south of the hall, by design, and so do the status yard and the basketball court), and the way from hall to hall is open
    private async Task Indoors()
    {
        await Frames(1);
        var space = _player.GetWorld3D().DirectSpaceState;
        bool Hits(Vector3 from, Vector3 to) => space.IntersectRay(PhysicsRayQueryParameters3D.Create(from, to)).Count > 0;
        var yard = TestYard.Stations();
        var hall = TestStations.All.Where(s => s.Position != TavernCampaign.Start && s.Title != TestStations.RingTitle && !yard.Concat(WipBay.Stations()).Concat(BasketballCourt.Stations()).Concat(RopeCourse.Stations()).Append(StatusYard.Station).Any(y => y.Title == s.Title)).ToArray();
        var outside = hall.Where(s => new[] { Vector3.Left, Vector3.Right, Vector3.Forward, Vector3.Back }.Any(d => !Hits(s.Position + Vector3.Up, s.Position + Vector3.Up + d * 200f))).Select(s => s.Title).ToArray();
        Check("Every yard station is within the walls", outside.Length == 0, outside.Length == 0 ? $"{hall.Length} stations" : string.Join(", ", outside));
        var roofed = yard.Where(s => Hits(s.Position + Vector3.Up * 2f, s.Position + Vector3.Up * 30f)).Select(s => s.Title).ToArray();
        Check("The stat yard stations are outdoors", roofed.Length == 0, roofed.Length == 0 ? $"{yard.Length} stations" : string.Join(", ", roofed));
        await Place(new Vector3(-30f, 0.05f, -41f), 8, 0f);
        Input.ActionPress("forward");
        await Until(() => At.Z < -46f, 200);
        Input.ActionRelease("forward");
        Check("Walks from the main hall into the yard's", At.Z < -45.9f && At.Y > -0.1f, $"at {At}");
    }

    private async Task Visiting()
    {
        bool bad = _yard.Visit("res://project.godot");
        Check("A file that isn't a building changes nothing", !bad && _yard.Visitor == null, "refused");
        bool good = _yard.Visit(BuildingYard.YardFile) && _yard.Visit(BuildingYard.YardFile);
        await Frames(20);
        Check("A dropped building gets its own hall", good && _player.IsOnFloor() && At.Z < -120f && _yard.GetChildren().OfType<Building>().Count() == 2, $"at {At}");
    }

    private async Task<Vector3> Go(string station, int rating)
    {
        var s = TestStations.All.First(x => x.Title == "Building yard: " + station);
        await Place(s.Position, rating, s.Yaw);
        await Frames(10);
        return s.Position;
    }

    private async Task Place(Vector3 pos, int rating, float yaw)
    {
        foreach (var a in new[] { "forward", "backward", "left", "right", "jump", "dash", "slide", "sprint" }) Input.ActionRelease(a);
        Motor.Agility.Rating = rating;
        _player.Rotation = new Vector3(0f, yaw, 0f);
        _player.GlobalPosition = pos;
        _player.Velocity = Vector3.Zero;
        Motor.CancelAll();
        await Frames(1);
    }

    private async Task Tap(string action) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); }

    private async Task<bool> Until(Func<bool> done, int frames)
    {
        for (int i = 0; i < frames && !done(); i++) await Frames(1);
        return done();
    }

    private async Task Frames(int n)
    {
        for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}
