using System.Linq;
using Godot;
using ParkourMovement;

// A timed run over the test course: go through every checkpoint in order, faster than the medal times.
// The clock starts with the first step and never stops for a fall. "Start over" goes back to the last checkpoint.
public partial class Trial : CanvasLayer
{
    // Min, Max: where the feet must be. Back, Yaw: where the player comes back to after a fall. Air: only counts off the ground. Wall: only counts while running along a wall
    public readonly record struct Gate(string Name, Vector3 Min, Vector3 Max, Vector3 Back, float Yaw, bool Air = false, bool Wall = false);

    // Times in seconds, whole run. First guesses: the test's bot runs these in 20.6, 15.0, 15.3 and 50.6 s; gold is about 1.1 times that, silver 1.4, bronze 2. NoFloor: touching the hall floor sends the player back to the last checkpoint
    public sealed record Course(string Title, string Hint, int Rating, bool NoFloor, float Gold, float Silver, float Bronze, Vector3 Start, float Yaw, Gate[] Gates)
    {
        public string Medal(float time) => time <= Gold ? "Gold" : time <= Silver ? "Silver" : time <= Bronze ? "Bronze" : "";
    }

    private const float North = 0f, East = -Mathf.Pi / 2f, West = Mathf.Pi / 2f, South = Mathf.Pi;

    private static readonly Gate
        Bars = new("Swinging bars", new(12.6f, 0.9f, -35.5f), new(16.6f, 2.5f, -32.5f), new(13.6f, 1.1f, -34f), East),
        Platform = new("Pole and platform", new(23f, 3.9f, -35.5f), new(26f, 5.5f, -32.5f), new(24.5f, 4.1f, -34f), East),
        Cat = new("Cat leap", new(58f, 3.1f, -35.5f), new(62f, 5f, -32.5f), new(60f, 3.3f, -34f), West),
        Tower = new("Zip tower", new(42f, 3.9f, -19.5f), new(46f, 5.5f, -16.5f), new(43f, 4.1f, -18f), East),
        Zip = new("Zip line", new(58f, 0f, -20f), new(66f, 3f, -16f), new(64f, 0.1f, -18f), West),
        Pipe = new("Pipe blocks", new(44f, 2.5f, -11f), new(46f, 4.5f, -9f), new(45f, 2.7f, -10f), East),
        Block = new("Corner block", new(48f, 3.9f, -2.5f), new(56f, 5.5f, 2.5f), new(52f, 4.1f, 0f), South);

    public static readonly Course[] All =
    [
        new("Rooftop line", "Over the roofs of the east side, down the zip line and up the corner block", 12, false, 23f, 30f, 42f, new(44f, 2.1f, -34f), East,
        [
            Cat,
            new("High ledge", new(50.7f, 3.3f, -31.3f), new(55.8f, 5f, -29.3f), new(53.2f, 3.5f, -30.3f), West),
            Tower, Zip, Pipe, Block,
        ]),
        new("No-floor climb", "Bars, pole, then down over the blocks to the round tower. The floor sends you back", 14, true, 17f, 22f, 32f, new(-1.5f, 1.1f, -34f), East,
        [
            Bars, Platform,
            new("Sloped block", new(22.3f, 0.5f, -29.6f), new(23.7f, 2.5f, -26.4f), new(23f, 1f, -28f), West),
            new("Step", new(13f, 0.65f, -29.5f), new(15f, 2.5f, -26.5f), new(14f, 0.8f, -28f), North + Mathf.Pi),
            new("Round tower", new(11f, 2.9f, -23.5f), new(15f, 5f, -19.5f), new(13f, 3.1f, -21.5f), South),
        ]),
        new("Wall-run chain", "Run along one long wall, leap to the other and run along that, then up between the kick walls and onto the tower", 16, false, 17f, 23f, 33f, new(31.2f, 0.1f, 23f), North,
        [
            new("First wall", new(30f, 0.5f, 0f), new(31.8f, 7f, 14f), new(31.2f, 0.1f, 23f), North, true, true),
            new("Leap across", new(28.2f, 0.4f, -18f), new(29.4f, 7f, -2f), new(31.2f, 0.1f, 23f), North, true),
            new("Second wall", new(28.2f, 0.4f, -22f), new(29.4f, 7f, -10f), new(28.9f, 0.1f, 1f), North, true, true),
            new("Kick walls", new(10.2f, 2.6f, -15f), new(13.3f, 10f, -5f), new(11.75f, 0.1f, -3f), North, true),
            new("Tower top", new(-18f, 3.9f, -16f), new(-14f, 5.5f, -12f), new(-16f, 4.1f, -14f), West),
        ]),
        new("Full gauntlet", "Everything: vaults, boxes, the big wall, bars, pole, roofs, zip line, pipe blocks and the window", 18, false, 56f, 72f, 105f, new(-31f, 0.1f, 26f), East,
        [
            new("Vaults", new(-6.4f, 0f, 24f), new(-1f, 3f, 28f), new(-4f, 0.1f, 26f), East),
            new("Gap", new(-2f, 1.9f, 8f), new(2f, 4f, 12f), new(0f, 2.1f, 10f), North),
            new("Boxes", new(6.7f, 2.9f, -9.3f), new(9.3f, 5f, -6.7f), new(8f, 3.1f, -8f), North),
            new("Big wall", new(-7f, 6.8f, -24.4f), new(7f, 9f, -23.4f), new(0f, 0.1f, -30f), North),
            Bars, Platform, Cat, Tower, Zip, Pipe, Block,
            new("Window", new(50.2f, 0f, 13.1f), new(53f, 3f, 14.9f), new(52f, 0.1f, 14f), East),
        ]),
    ];

    public static string File = "user://trials.cfg";

    public DemoPlayer Player { get; init; }
    public Course Run { get; init; }

    public int Step { get; private set; }
    public float Time { get; private set; }
    public bool Finished => Step >= Run.Gates.Length;
    public bool Counts { get; private set; } = true;    // not after a change of agility or class, or with magic
    public string Text => _text.Text;

    private Label _text;
    private Label3D _marker;
    private string _task;
    private int _hadRating;
    private LocomotionMode _hadMode;

    public static Trial Begin(DemoPlayer player, int index)
    {
        var map = player.GetParent();
        foreach (var old in map.GetChildren().OfType<Trial>()) old.Free();
        var trial = new Trial { Player = player, Run = All[index] };
        map.AddChild(trial);
        return trial;
    }

    // Best time in seconds, 0 when there is none
    public static float Best(Course run)
    {
        var file = new ConfigFile();
        return file.Load(File) == Error.Ok ? (float)file.GetValue("best", run.Title, 0f) : 0f;
    }

    public static string Label(Course run)
    {
        float best = Best(run);
        return $"{run.Title}, agility {run.Rating}: " + (best > 0f ? $"best {best:0.00} s {run.Medal(best).ToLower()}".TrimEnd() : $"gold {run.Gold:0} s");
    }

    public override void _Ready()
    {
        Layer = 40;
        AddChild(_text = new Label { HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart });
        _text.AnchorLeft = 0.2f; _text.AnchorRight = 0.8f; _text.OffsetTop = 70f;
        _text.AddThemeFontSizeOverride("font_size", 24);
        _text.AddThemeConstantOverride("outline_size", 8);
        _text.AddThemeColorOverride("font_outline_color", Colors.Black);
        AddChild(_marker = new Label3D
        {
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled, NoDepthTest = true, FixedSize = true,
            PixelSize = 0.0008f, FontSize = 40, OutlineSize = 12, Modulate = new Color(1f, 0.85f, 0.3f),
        });

        Player.UseClass("None");
        (_hadRating, _hadMode) = (Player.Motor.Agility.Rating, Player.Motor.Mode);
        Player.Motor.Agility.Rating = Run.Rating;
        Player.Motor.Mode = LocomotionMode.Parkour;
        Player.Task = _task = $"{Run.Title}: {Run.Hint}. Gold {Run.Gold:0} s, silver {Run.Silver:0} s, bronze {Run.Bronze:0} s. Starting over goes back to the last checkpoint";
        Player.GoTo(Run.Start, Run.Yaw, Run.Rating);
        Show();
    }

    public override void _ExitTree()
    {
        if (!IsInstanceValid(Player)) return;
        Player.Motor.Agility.Rating = _hadRating;
        Player.Motor.Mode = _hadMode;
        if (Player.Task == _task) Player.Task = "";
    }

    public override void _PhysicsProcess(double delta)
    {
        if (Player.Task != _task) { QueueFree(); return; }      // gone to a station or another course
        if (Finished) return;
        Counts &= Player.Motor.Agility.Rating == Run.Rating && Player.Classes.Kit == null && !Player.Motor.AllowMagic;

        Vector3 at = Player.GlobalPosition;
        // Real seconds, so slow motion is no help
        if (Step == 0 && at.DistanceTo(Run.Start) < 0.4f) Time = 0f;
        else Time += (float)(delta / Engine.TimeScale);

        var gate = Run.Gates[Step];
        if (new Aabb(gate.Min, gate.Max - gate.Min).HasPoint(at) && Player.IsOnFloor() != gate.Air && (!gate.Wall || Player.Motor.IsWallRunning))
        {
            Player.Checkpoint(gate.Back, gate.Yaw);
            Step++;
            if (Finished) Finish();
        }
        else if (Run.NoFloor && Player.IsOnFloor() && at.Y < 0.25f) Player.Respawn();
        Show();
    }

    private void Finish()
    {
        float best = Best(Run);
        if (!Counts || best > 0f && best <= Time) return;
        var file = new ConfigFile();
        file.Load(File);
        file.SetValue("best", Run.Title, Time);
        file.Save(File);
    }

    private new void Show()
    {
        _marker.Visible = !Finished;
        if (Finished)
        {
            string medal = Run.Medal(Time);
            _text.Text = $"{Run.Title}: {Time:0.00} s. " + (!Counts ? "Agility, class or magic was changed, so it does not count" : $"{(medal == "" ? "No medal" : medal)}. Best {Best(Run):0.00} s");
            return;
        }
        var gate = Run.Gates[Step];
        _text.Text = $"{Run.Title}   {Time:0.00} s\n{Step + 1} of {Run.Gates.Length}: {gate.Name}";
        _marker.Text = gate.Name;
        _marker.Position = (gate.Min + gate.Max) * 0.5f;
    }
}
