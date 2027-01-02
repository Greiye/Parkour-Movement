using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourWeapons;

// Stills of one of the closet's people standing, moving and holding things: person_shots.tscn -- body=2 out=/tmp/shots
public partial class PersonShots : Node
{
    private DemoPlayer _p;
    private Camera3D _eye;
    private string _out;
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task Shot(string name, float turn, float far = 2.9f, float high = 0.95f)
    {
        Vector3 at = _p.GlobalPosition + Vector3.Up * high, from = Vector3.Forward.Rotated(Vector3.Up, _p.Visual.GlobalRotation.Y + Mathf.Pi + Mathf.DegToRad(turn));
        if (turn < 900f) { _eye.LookAtFromPosition(at + from * far + Vector3.Up * 0.15f, at); _eye.Current = true; }
        else _p.Camera.Camera.Current = true;
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        GetViewport().GetTexture().GetImage().SavePng($"{_out}/{name}.png");
    }

    public override async void _Ready()
    {
        string Arg(string key, string or) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? or;
        _out = Arg("out", "/tmp/shots");
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _p = map.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _p.Enemies = false;
        _p.Body = Arg("body", "0").ToInt();
        _p.Dress();
        foreach (int _ in Enumerable.Range(0, 3)) { var took = System.Diagnostics.Stopwatch.StartNew(); _p.Dress(); GD.Print($"Dressed in {took.Elapsed.TotalMilliseconds:0.0} ms"); }
        foreach (CanvasLayer l in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) l.Visible = false;
        AddChild(_eye = new Camera3D { Fov = 38f });
        await Frames(40);
        await Shot("front", 0f); await Shot("side", 90f); await Shot("back", 180f); await Shot("face", 15f, 0.9f, 1.6f);
        Input.ActionPress("forward"); await Frames(45); await Shot("run", 60f); await Shot("run-front", 20f); Input.ActionRelease("forward"); await Frames(40);
        _p.Weapons.Draw(Weapon.Pistol); Input.ActionPress("aim"); await Frames(40); await Shot("pistol", 40f); Input.ActionRelease("aim"); _p.Weapons.Draw(Weapon.None);
        _p.UseClass("Fighter"); await Frames(60); await Shot("fighter", 30f); await Shot("fists", 30f, 1.2f, 1.35f);
        _p.Camera.View = ParkourMovement.CameraView.FirstPerson; await Frames(30); await Shot("first-person", 999f); _p.Camera.View = ParkourMovement.CameraView.ThirdPerson;
        for (int i = 0; i < 14; i++) _p.Classes.Self.Take(new ParkourClasses.HitInfo { Damage = 6f, Direction = Vector3.Back.Rotated(Vector3.Up, i), NeverKills = true });
        await Frames(20); await Shot("hurt", 10f); await Shot("hurt-face", 10f, 0.9f, 1.55f);
        Closet.Open(_p); await Frames(1); for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await Shot("closet", 999f);
        GetTree().Quit();
    }
}
