using System;
using System.Linq;
using BuildingModule;
using Godot;

// Parkour through buildings made in the BuildingModule sandbox: a yard of its obstacles north of the test course, and a
// place beyond it for any building of your own. Drop a .building.json on the window, or start with "-- --building=<path>".
public partial class BuildingYard : Node3D
{
    public const string YardFile = "res://demo/buildings/parkour-yard.building.json";
    private static readonly Vector3 Yard = new(0f, 0f, -62f);

    [Export] public DemoPlayer Player { get; set; }

    public Building Visitor { get; private set; }

    private CsgBox3D _pad;

    // The yard's own markers say where to stand and what to try, always facing +Z
    public static TestStations.Station[] Stations()
    {
        try
        {
            return BuildingFile.Parse(FileAccess.GetFileAsString(YardFile)).Markers.Where(m => m.Kind == "station")
                .Select(m => new TestStations.Station("Building yard: " + m.Text("title"), m.Text("hint"), (int)m.Number("rating", 8f), Yard + m.Position + Vector3.Up * 0.1f, Mathf.Pi)).ToArray();
        }
        catch (Exception e)
        {
            GD.PushError($"{YardFile}: {e.Message}");
            return Array.Empty<TestStations.Station>();
        }
    }

    public override void _Ready()
    {
        AddChild(Ground(new(52f, 1f, 44f), new(0f, -0.5f, -62f)));
        AddChild(new Building { Name = "Yard", File = YardFile, Position = Yard });
        GetWindow().FilesDropped += OnDropped;
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--building=")) { string path = arg["--building=".Length..]; Callable.From(() => Visit(path)).CallDeferred(); }
    }

    public override void _ExitTree() => GetWindow().FilesDropped -= OnDropped;

    private void OnDropped(string[] files)
    {
        if (files.FirstOrDefault(f => f.EndsWith(".json")) is { } path) Visit(path);
    }

    // Puts a building on its own ground and the player in front of its door
    public bool Visit(string path)
    {
        var next = new Building { Name = "Visitor" };
        AddChild(next);
        if (!next.Load(path))
        {
            RemoveChild(next);
            next.QueueFree();
            Player.Task = $"{path.GetFile()} is not a building file";
            return false;
        }
        foreach (Node old in new Node[] { Visitor, _pad }) if (old != null) { RemoveChild(old); old.QueueFree(); }
        Visitor = next;
        Vector3 size = next.Data.Size, middle = new(0f, 0f, -100f - size.Z * 0.5f);
        next.Position = middle;
        AddChild(_pad = Ground(new(size.X + 24f, 1f, size.Z + 24f), middle + Vector3.Down * 0.5f));
        Player.Task = $"{next.Data.Name}, from the BuildingModule";
        Player.GoTo(middle + new Vector3(0f, 0.1f, -size.Z * 0.5f - 4f), Mathf.Pi, Player.Motor.Row.Rating);
        return true;
    }

    private static CsgBox3D Ground(Vector3 size, Vector3 at) => new()
    {
        Size = size, Position = at, UseCollision = true, Material = new StandardMaterial3D { AlbedoColor = new Color(0.35f, 0.38f, 0.4f) },
    };
}
