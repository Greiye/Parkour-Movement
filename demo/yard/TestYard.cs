using Godot;

// The stat test yard: a training row south of the hall where the seven stats stop being numbers
// in a menu and become things you lift, read, and hang from. Four stations in a row — stat dial,
// Boulder Row, Library, Long Hold — built procedurally on their own slab.
//
// Interact scheme (proximity, nearest station wins):
//   attack           primary: dial +1 / lift, then throw / read / hang or turn the depth dial
//   aim + attack     secondary: dial -1 / put down or push / close the page / reset depth
//
// Sandbox rule (locked decision 4): entering snapshots the real stats; leaving restores them and
// lifts the stamina cap. Idle cost is one bounds check per frame; stations only tick while the
// player is inside the yard.
public partial class TestYard : Node3D
{
    [Export] public DemoPlayer Player { get; set; }

    // South of the hall, clear of the existing course (which ends around z = 36).
    public static readonly Vector3 Origin = new(-24f, 0f, 54f);

    // The yard slab (local): x -30..30, z -6..16. Entry is by slab, not by distance from the
    // origin: a 35 m circle reached into the course (z = 25), snapshotting stats there and
    // restoring them over whatever the player had since become on the way out.
    private const float SlabHalfWidth = 30f;
    private const float SlabNear = -6f, SlabFar = 16f;
    private const float LeaveMargin = 3f;
    private const float Reach = 2.6f;

    private StatDial _dial;
    private BoulderRow _boulders;
    private Library _library;
    private LongHold _hold;
    private bool _active;

    // The four stations, for tests and any future wiring that wants to re-grade or reset them.
    public StatDial Dial => _dial;
    public BoulderRow Boulders => _boulders;
    public Library Library => _library;
    public LongHold Hold => _hold;
    public bool Active => _active;

    // Station centers along the row, local to the yard.
    private static readonly Vector3 DialAt = new(-22f, 0f, 0f);
    private static readonly Vector3 BouldersAt = new(-8f, 0f, 0f);
    private static readonly Vector3 LibraryAt = new(8f, 0f, 0f);
    private static readonly Vector3 HoldAt = new(22f, 0f, 0f);

    // Registered in TestStations.All the same way BuildingYard registers its markers. The player
    // stands north of each station, facing +Z into the yard.
    public static TestStations.Station[] Stations() =>
    [
        new("Stat dial",
            "Seven dials, one per stat. {attack} steps the nearest up, {aim}+{attack} steps it down. " +
            "Yard only: your real stats return when you leave", 8, StandAt(DialAt), Mathf.Pi),
        new("Boulder Row",
            "Strength, as stones. {attack} lifts (or strains and drops), {attack} again throws down the " +
            "marked lane, {aim}+{attack} puts down or pushes", 8, StandAt(BouldersAt), Mathf.Pi),
        new("The Library",
            "Intellect reads the page, Wisdom reads what it means. {attack} reads the nearest book, " +
            "{aim}+{attack} closes it. One of these books is lying", 8, StandAt(LibraryAt), Mathf.Pi),
        new("The Long Hold",
            "Endurance, timed. {attack} at the bar hangs; {attack} at the dial turns the depth and caps " +
            "your stamina like the dungeon will; {aim}+{attack} resets depth", 8, StandAt(HoldAt), Mathf.Pi),
    ];

    private static Vector3 StandAt(Vector3 center) => Origin + center + new Vector3(0f, 0.1f, -3.2f);

    public override void _Ready()
    {
        Position = Origin;

        // The yard's own slab: the row, the throw lane to the south, room to approach from the hall.
        YardSign.Box(this, new Vector3(0f, -0.25f, 5f), new Vector3(60f, 0.5f, 22f), YardSign.Ground, collide: true);
        YardSign.Box(this, new Vector3(0f, 0.01f, -3.2f), new Vector3(56f, 0.04f, 0.25f), YardSign.Paint);

        YardSign.Post(this, new Vector3(-3.4f, 0f, -5f), 2.6f);
        YardSign.Post(this, new Vector3(3.4f, 0f, -5f), 2.6f);
        YardSign.Sign(this, new Vector3(0f, 2.7f, -5f),
            "Stat Yard\nMeters off? Your breathing tells you.\nOptions: \"Meters on screen\"", 44, YardSign.Paint);

        _dial = new StatDial { Name = "StatDial", Position = DialAt };
        _boulders = new BoulderRow { Name = "BoulderRow", Position = BouldersAt };
        _library = new Library { Name = "Library", Position = LibraryAt };
        _hold = new LongHold { Name = "LongHold", Position = HoldAt };
        AddChild(_dial);
        AddChild(_boulders);
        AddChild(_library);
        AddChild(_hold);
        _dial.Build(Player);
        _boulders.Build(Player);
        _library.Build(Player);
        _hold.Build(Player);

        // Any dial step re-grades every sign in the yard, live.
        _dial.Changed += RefreshAll;
    }

    public override void _ExitTree()
    {
        if (_active) Leave();
    }

    private void RefreshAll()
    {
        var stats = Player?.Classes?.Self?.Stats;
        _dial.Refresh();
        _boulders.Refresh(stats);
        _library.Refresh(stats);
        _hold.Refresh();
    }

    public override void _Process(double delta)
    {
        if (Player == null) return;
        Vector3 at = ToLocal(Player.GlobalPosition);
        float margin = _active ? LeaveMargin : 0f;
        bool inside = Mathf.Abs(at.X) <= SlabHalfWidth + margin && at.Z >= SlabNear - margin && at.Z <= SlabFar + margin;
        if (!_active)
        {
            if (!inside) return;   // idle: this bounds check is the whole cost
            Enter();
        }
        else if (!inside)
        {
            Leave();
            return;
        }

        float dt = (float)delta;
        _boulders.Tick(dt);
        _hold.Tick(dt);
        if (Input.IsActionJustPressed("attack")) Interact(secondary: Input.IsActionPressed("aim"));
    }

    private void Enter()
    {
        _active = true;
        _dial.Snapshot();
        RefreshAll();
        Player.Flash("Stat Yard: sandbox stats reset when you leave");
    }

    private void Leave()
    {
        _active = false;
        _library.Close();
        _boulders.Reset();
        _hold.Reset();          // surface depth, stamina ceiling back to 1
        _dial.Restore();        // real stats back; fires Changed, repainting the signs
        if (Player?.Motor != null) Player.Motor.StaminaCeiling = 1f;
    }

    // One press, nearest station. Carrying and an open page outrank distance: they are the thing
    // in your hands.
    private void Interact(bool secondary)
    {
        var stats = Player?.Classes?.Self?.Stats;
        Vector3 at = Player.GlobalPosition;

        if (_boulders.Carrying)
        {
            if (secondary) _boulders.PutDown(); else _boulders.Throw();
            return;
        }
        if (_library.IsOpen && secondary)
        {
            _library.Close();
            return;
        }

        // Candidates: (distance, action). The nearest within reach wins.
        float best = Reach;
        System.Action act = null;

        for (int i = 0; i < StatDial.Names.Length; i++)
        {
            float d = at.DistanceTo(_dial.PedestalGlobal(i));
            if (d >= best) continue;
            int index = i;
            best = d;
            act = () =>
            {
                int value = _dial.Step(index, secondary ? -1 : 1);
                Player.Flash($"{StatDial.Names[index]} {value}");
            };
        }

        int boulder = _boulders.Nearest(at, best);
        if (boulder >= 0)
        {
            best = at.DistanceTo(_boulders.BoulderGlobal(boulder));
            act = () => { if (secondary) _boulders.Push(boulder); else _boulders.TryLift(boulder); };
        }

        int book = _library.Nearest(at, best);
        if (book >= 0)
        {
            best = at.DistanceTo(_library.BookGlobal(book));
            act = () => { if (secondary) _library.Close(); else _library.Read(book, stats); };
        }

        float barDist = at.DistanceTo(_hold.BarGlobal);
        if (barDist < best)
        {
            best = barDist;
            act = () => { if (!secondary) _hold.ToggleHang(); };
        }

        float dialDist = at.DistanceTo(_hold.DialGlobal);
        if (dialDist < best)
        {
            act = () => { if (secondary) _hold.ResetDepth(); else _hold.CycleDepth(); };
        }

        act?.Invoke();
    }
}
