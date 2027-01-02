using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// What each view costs to draw. Needs a window (or xvfb-run and Vulkan):
//   godot --path . res://tests/render_bench.tscn -- [only=street] [frames=60] [out=/tmp/shots] [off=effects,fog,ssao,ssr,glow] [scale=0.75] [tuned=0]
// Draw calls, objects and triangles are the same on every machine. The milliseconds are for this one: compare runs on it only.
public partial class RenderBench : Node
{
    // Part: -1 the training hall, 0 the old tavern, 2 to 4 the cave floors, 5 the Delve intro
    // (the chapter opens those as parts 2, straight to Floor 1, 3, 4 and 1)
    private static readonly (string Name, int Part, Vector3 Site, Vector3 From, Vector3 To)[] Views =
    [
        ("hall_long", -1, Vector3.Zero, new(-34f, 2f, -34f), new(30f, 2f, 30f)),
        ("hall_corner", -1, Vector3.Zero, new(20f, 2f, 20f), new(39f, 2f, 39f)),
        ("street", 5, DelveIntro.Site, new(0f, 1.8f, 2f), new(0f, 1.6f, 60f)),
        ("street_wall", 5, DelveIntro.Site, new(0f, 1.8f, 30f), new(-10f, 1.6f, 31f)),
        ("tavern", 5, DelveIntro.Site, new(0f, 1.8f, 64f), new(0f, 1.4f, 86f)),
        ("tavern_to_street", 5, DelveIntro.Site, new(-7f, 1.8f, 84f), new(-7f, 1.4f, 62f)),
        ("yard", 5, DelveIntro.Site, new(0f, 1.8f, 112f), new(0f, 1.4f, 86f)),
        ("temple", 5, DelveIntro.Site, new(0f, 1.8f, 200f), new(0f, 10f, 250f)),
        ("cave_entry", 2, Chapter1.Site, new(-3.6f, 3.4f, -32f), new(1.2f, 5.2f, 4f)),
        ("cave_hall", 3, Chapter1.Site, new(1.5f, -9.8f, 6f), new(-0.5f, -10.4f, 26f)),
        ("cave_climb", 4, Chapter1.Site, new(2f, -8.5f, 78f), new(0f, -1f, 104f)),
        ("old_tavern", 0, TavernCampaign.Site, new(0f, 1.8f, -31f), new(0f, 1.6f, 0f)),
        ("old_tavern_in", 0, TavernCampaign.Site, new(0f, 1.8f, -14f), new(0f, 1.6f, 10f)),
        ("market", World, OpenWorld.Site, new(97f, 3f, 99f), new(75f, 4f, 87f)),
        ("windows", World, OpenWorld.Site, new(79.2f, 1.8f, 85.6f), new(75f, 2.1f, 82.6f)),
        ("market_far", World, OpenWorld.Site, new(96f, 1.8f, 122f), new(96f, 1.8f, 60f)),
        ("sunken", Sunken, SunkenTemple.Site, new(-12f, -3.5f, 39f), new(6f, -8f, 62f)),
        ("climb", Climb, ClimbLevel.Site, new(12f, 9f, 24f), new(0f, 9f, 0f)),
        ("course", Course, new(-60f, 0f, 90f), new(-4f, 2.2f, 2f), new(20f, 2.5f, -1f)),
    ];
    private const int World = 9;        // the open-world town
    private const int Sunken = 6, Climb = 7, Course = 8;

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        string Arg(string key) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..];
        string only = Arg("only"), dir = Arg("out");
        string[] off = (Arg("off") ?? "").Split(',');        // which of the caves' effects costs what
        if (Arg("scale") is { } scale) GetViewport().Scaling3DScale = float.Parse(scale, System.Globalization.CultureInfo.InvariantCulture);
        if (Arg("tuned") == "0") SceneTuning.SceneTuner.Enabled = false;       // as it was before
        if (off.Contains("effects")) Chapter1.LightEffects = false;
        string[] without = (Arg("sun") ?? "").Split(',');       // sun=none: no shadow. sun=one: one split
        int frames = int.Parse(Arg("frames") ?? "30");
        if (dir != null) DirAccess.MakeDirRecursiveAbsolute(dir);
        DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
        var view = GetViewport().GetViewportRid();
        RenderingServer.ViewportSetMeasureRenderTime(view, true);
        GD.Print("BENCH view | draw calls | shadow draw calls | objects | triangles | shadow triangles | frame ms | render cpu ms | render gpu ms");
        int part = -2;
        Node3D map = null;
        Camera3D camera = null;
        foreach (var v in Views.Where(v => only == null || only.Split(',').Contains(v.Name) || only.Split(',').Contains("part" + v.Part)))
        {
            if (v.Part != part)
            {
                map?.Free();
                AddChild(map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>());
                map.ProcessMode = ProcessModeEnum.Pausable;
                var player = map.GetNode<DemoPlayer>("Player");
                player.Enemies = false;
                await Frames(3);
                if ((part = v.Part) is > 0 and < 5) player.UseClass("Fighter");
                if (part == World) { var world = OpenWorld.Open(player); player.GoTo(world.At(96f, 0.1f, 101f), 0.9f, 8); world.Cells.Settle(player.GlobalPosition); if (Arg("segment") is { } time) world.WakeTo(System.Enum.Parse<Segment>(time, true)); await Frames(60); }
                else if (part == Sunken) { SunkenTemple.Open(player); await Frames(20); }
                else if (part == Climb) ClimbLevel.Open(player, 0);
                else if (part == Course) map.GetNode<RandomCourse>("RandomCourse").Build(1);
                else if (part >= 0 && Chapter1.Open(player, part % 5 == 0 ? 1 : part) is { } chapter && part == 2) { map.GetNode<DelveIntro>("DelveIntro").QueueFree(); chapter.StartDungeon(); }
                await Frames(20);
                foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) ((CanvasLayer)layer).Visible = false;
                if (without[0] != "" && map.GetNodeOrNull<DirectionalLight3D>("Sun") is { } sun) { if (without[0] == "none") sun.ShadowEnabled = false; else sun.DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal; }
                map.AddChild(camera = new Camera3D { Far = player.Camera.Camera.Far, Fov = 75f });
                camera.MakeCurrent();
            }
            camera.LookAtFromPosition(v.Site + v.From, v.Site + v.To);
            await Frames(2);
            if (camera.Environment is { } air)
            {
                if (off.Contains("fog")) air.VolumetricFogEnabled = false;
                if (off.Contains("ssao")) air.SsaoEnabled = false;
                if (off.Contains("ssr")) air.SsrEnabled = false;
                if (off.Contains("glow")) air.GlowEnabled = false;
            }
            await Frames(8);
            int Info(RenderingServer.ViewportRenderInfoType type, RenderingServer.ViewportRenderInfo info) => RenderingServer.ViewportGetRenderInfo(view, type, info);
            const RenderingServer.ViewportRenderInfoType Seen = RenderingServer.ViewportRenderInfoType.Visible, Shadow = RenderingServer.ViewportRenderInfoType.Shadow;
            var (total, cpu, gpu) = (new double[frames], new double[frames], new double[frames]);
            for (int i = 0; i < frames; i++)
            {
                ulong from = Time.GetTicksUsec();
                await Frames(1);
                (total[i], cpu[i], gpu[i]) = ((Time.GetTicksUsec() - from) / 1000.0, RenderingServer.ViewportGetMeasuredRenderTimeCpu(view) + RenderingServer.GetFrameSetupTimeCpu(), RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
            }
            double Middle(double[] all) { Array.Sort(all); return all[all.Length / 2]; }
            GD.Print($"BENCH {v.Name} | {Info(Seen, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} | {Info(Shadow, RenderingServer.ViewportRenderInfo.DrawCallsInFrame)} | {Info(Seen, RenderingServer.ViewportRenderInfo.ObjectsInFrame)} | {Info(Seen, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} | {Info(Shadow, RenderingServer.ViewportRenderInfo.PrimitivesInFrame)} | {Middle(total):0.0} | {Middle(cpu):0.00} | {Middle(gpu):0.0}");
            if (dir != null) GetViewport().GetTexture().GetImage().SavePng($"{dir}/{v.Name}.png");
        }
        GetTree().Quit();
    }

    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
}
