using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// How long after the hands first reach a top a jump takes hold of it, by height and agility rating. The table is printed too.
// Run: godot --headless --fixed-fps 60 --path . res://tests/wall_grab_test.tscn
public partial class WallGrabTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private const float Rise = 1.27f;                               // what a standing jump lifts the feet
    private Node3D _scene;
    private DemoPlayer _player;
    private Skeleton3D _skeleton;
    private int[] _hands;
    private readonly List<float> _arc = new();                      // the feet through a jump with nothing in the way
    private float _handsOff;
    private int _failures;
    private readonly List<Node> _built = new();

    private ParkourMotor Motor => _player.Motor;

    private readonly record struct Go(string How, int Reach, int Caught, int Closed, float Feet);

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = _player.Enemies = false;
        Motor.ClumsyMovement = Motor.AttemptBeyondSkill = Motor.LimitedGrip = Motor.UseStamina = false;
        _skeleton = (Skeleton3D)_player.Visual.FindChildren("*", "Skeleton3D", true, false)[0];
        _hands = Enumerable.Range(0, _skeleton.GetBoneCount()).Where(i => _skeleton.GetBoneName(i).EndsWith("LeftHand") || _skeleton.GetBoneName(i).EndsWith("RightHand")).ToArray();
        _skeleton.SkeletonUpdated += () => _handsOff = HandsOff(); // after the arms have been put in place
        try { await Table(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Table()
    {
        await FreeJump();
        int part = 0;
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--part=")) part = arg[7..].ToInt();
        foreach (bool shelf in new[] { true, false })
            foreach (int rating in new[] { 5, 8, 12, 16, 20 }.Where((_, i) => part == 0 || part == i % 3 + 1))
                foreach (float top in new[] { 1.6f, 1.8f, 2.0f, 2.2f, 2.4f, 2.6f, 2.8f, 3.0f, 3.1f })
                {
                    var go = await Jump(top, rating, shelf, 0.6f);
                    GD.Print($"{(shelf ? "shelf" : "open ")} {top:0.0} m agility {rating,2}: {go.How,-7} reach {Ms(go.Reach)} caught {Ms(go.Caught)} hands {Ms(go.Closed)} feet at {go.Feet:0.00}  late {(go.Caught < 0 || go.Reach < 0 ? "-" : $"{(go.Caught - go.Reach) / 60f:0.00} s")}");
                    if (top < 2.15f) continue; // hanging from it would leave the feet on the floor
                    string what = $"{(shelf ? "ledge" : "open top")} at {top:0.0} m, agility {rating}";
                    bool pullUp = !shelf && AgilityTable.Get(rating).Has(Maneuver.Mantle) && top - Rise <= AgilityTable.Get(rating).MantleMaxHeight;
                    if (pullUp) Check($"Still pulls straight up: {what}", go.How == "mantle", go.How);
                    else Check($"Hands take hold as they get there: {what}", go.How == "hang" && go.Caught - go.Reach <= 2 && go.Closed - go.Reach <= 7, $"{go.How}, caught {(go.Caught - go.Reach) / 60f:0.00} s and hands on {(go.Closed - go.Reach) / 60f:0.00} s after they could reach");
                }
    }

    private async Task FreeJump()
    {
        (_player.GlobalPosition, _player.Velocity) = (Open, Vector3.Zero);
        Motor.CancelAll();
        await Frames(20);
        Input.ActionPress("jump");
        for (int i = 0; i < 40; i++) { await Frames(1); if (i == 0) Input.ActionRelease("jump"); _arc.Add(_player.GlobalPosition.Y); }
        await Frames(40);
        Check("A standing jump lifts the feet as far as these heights suppose", Mathf.Abs(_arc.Max() - Rise) < 0.06f, $"{_arc.Max():0.00} m");
    }

    private static string Ms(int frames) => frames < 0 ? "  -  " : $"{frames / 60f:0.00}s";

    // A standing jump at a wall with forward held. shelf: the wall goes on up behind a narrow top, so it can only be hung from.
    private async Task<Go> Jump(float top, int rating, bool shelf, float away)
    {
        foreach (var node in _built) node.QueueFree();
        _built.Clear();
        float deep = shelf ? 0.15f : 3f;
        Box(new Vector3(4f, top, deep), Open with { Y = top * 0.5f, Z = Open.Z - away - deep * 0.5f });
        if (shelf) Box(new Vector3(4f, 6f, 2.7f), Open with { Y = 3f, Z = Open.Z - away - 1.65f });
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        Motor.CancelAll();
        Motor.Agility.Rating = rating;
        await Frames(20);
        int reach = _arc.FindIndex(feet => feet + Motor.HangReach >= top), caught = -1, closed = -1;
        string how = "nothing";
        float feet = 0f;
        Input.ActionPress("forward");
        Input.ActionPress("jump");
        for (int i = 0; i < 90 && closed < 0; i++)
        {
            await Frames(1);
            if (i == 0) Input.ActionRelease("jump");
            if (caught < 0 && (Motor.IsMantling || Motor.IsOnLedge)) (caught, how, feet) = (i, Motor.IsMantling ? "mantle" : "hang", _player.GlobalPosition.Y);
            if (caught >= 0 && i > caught && _handsOff < 0.08f) closed = i;
        }
        Input.ActionRelease("forward");
        return new Go(how, reach, caught, closed, feet);
    }

    private float HandsOff()
    {
        Vector3 edge = Motor.IsMantling ? Motor.MantleEdge : Motor.LedgePoint;
        return _hands.Max(i => { Vector3 p = (_skeleton.GlobalTransform * _skeleton.GetBoneGlobalPose(i)).Origin; return Mathf.Max(Mathf.Abs(p.Y - edge.Y), Mathf.Abs(p.Z - edge.Z)); });
    }

    private void Box(Vector3 size, Vector3 at)
    {
        var box = new CsgBox3D { Size = size, UseCollision = true };
        _scene.AddChild(box);
        box.GlobalPosition = at;
        _built.Add(box);
    }

    private void Check(string name, bool ok, string detail)
    {
        if (!ok) _failures++;
        GD.Print($"{(ok ? "PASS" : "FAIL")} {name}: {detail}");
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
}
