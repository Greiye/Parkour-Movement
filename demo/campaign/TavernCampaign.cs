using System;
using System.Collections.Generic;
using System.Linq;
using BuildingModule;
using Godot;
using ParkourClasses;

// The first campaign: through the tavern, waves of enemies in the back room, then the landlord in his hall. Beat him to win.
// The rooms and every place in them come from tools/tavern.mjs. It is built when someone goes there and taken down when they leave.
public partial class TavernCampaign : Node3D
{
    public enum Part { Tavern, Waves, WavesWon, Boss, Won }

    public const string File = "res://demo/buildings/tavern.building.json", Title = "Tavern campaign", TavernName = "The Broken Stool", BossName = "Big Bram";
    public static readonly Vector3 Site = new(170f, 0f, 0f);        // the middle of it, east of the test hall
    public static readonly Vector3 Start = Site + new Vector3(0f, 0.1f, -31f);      // the start marker, facing +Z
    public static CampaignRules Rules { get; } = new();

    public DemoPlayer Player { get; init; }
    public Part Now { get; private set; }
    public int Wave { get; private set; }                           // from 1
    public IReadOnlyList<ClassEnemy> Foes => _foes;
    public int Left => _foes.Count(Fights);
    private const float ForGood = 1000f;                            // seconds: whoever is spared stays out of it
    private static bool Fights(ClassEnemy foe) => foe.Combatant.IsAlive && foe.Combatant.Yielded < ForGood * 0.5f;
    public ClassEnemy Boss { get; private set; }
    public int Falls { get; private set; }
    public int Beaten { get; private set; }
    public float Time { get; private set; }
    public PropSpots Things { get; private set; }                   // the furniture and bottles to fight with

    private const float Floor = 0.5f, Away = 90f, Rest = 3f, BossSize = 1.3f;
    private static readonly Color Lamplight = new(1f, 0.72f, 0.42f), Brown = new(0.2f, 0.13f, 0.08f);

    private readonly EnemyTuning _guests = new() { GetUp = false, Sight = 40f }, _landlord = new() { GetUp = false, Sight = 40f, Aggression = 0.6f, BlockChance = 0.3f };
    private readonly List<ClassEnemy> _foes = new();
    private readonly Dictionary<string, CampaignDoor> _doors = new();
    private readonly RandomNumberGenerator _random = new();
    private CampaignScreen _screen;
    private Building _house;
    private float _next = -1f, _heed;
    private bool _out, _called;
    private Godot.Environment _day;
    private float _sun;

    // There may be one from the last time
    public static TavernCampaign Open(DemoPlayer player)
    {
        var map = player.GetParent();
        if (map.GetNodeOrNull<TavernCampaign>("TavernCampaign") is { } old) { old.Restart(); return old; }
        var campaign = new TavernCampaign { Name = "TavernCampaign", Player = player, Position = Site };
        map.AddChild(campaign);
        return campaign;
    }

    private IEnumerable<BuildingMarker> Marks(string kind) => _house.Data.Markers.Where(m => m.Kind == kind);
    private BuildingMarker Mark(string kind, string id) => Marks(kind).First(m => m.Text("id") == id);
    private static Vector3 At(BuildingMarker mark) => mark.Position + Vector3.Down * Floor;       // from the middle of the house

    public override void _Ready()
    {
        Player.Classes.Spared += Spared;
        AddChild(new StaticBody3D { Name = "Ground", Position = Vector3.Down * 0.52f });
        var ground = GetNode<StaticBody3D>("Ground");
        ground.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(90f, 1f, 130f) } });
        ground.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(90f, 1f, 130f), Material = Paint(new(0.13f, 0.16f, 0.12f)) } });
        AddChild(_house = new Building { Name = "House", File = File, Position = Vector3.Down * Floor });

        foreach (var lamp in Marks("light"))
            AddChild(new OmniLight3D { Position = At(lamp) + Vector3.Up * 3.4f, OmniRange = lamp.Number("range", 9f), LightColor = Lamplight, LightEnergy = 2.2f });
        foreach (var door in Marks("door"))
        {
            AddChild(_doors[door.Text("id")] = new CampaignDoor { Name = "Door_" + door.Text("id"), Position = At(door) });
        }
        foreach (var sign in Marks("sign")) HangSign(At(sign) + Vector3.Up * 3.5f);
        Color[] shirts = [new(0.35f, 0.4f, 0.3f), new(0.55f, 0.5f, 0.42f), new(0.3f, 0.33f, 0.42f)];
        foreach (var (guest, i) in Marks("patron").Select((m, i) => (m, i)))
        {
            var patron = new CombatDummy { Shirt = shirts[i % shirts.Length], Pants = Brown, Position = At(guest), Rotation = new(0f, Mathf.DegToRad(guest.Number("yaw") + 180f), 0f) };
            patron.Combatant.Team = Player.Classes.Self.Team;       // no part of the fight
            AddChild(patron);
        }
        AddChild(_screen = new CampaignScreen());
        _screen.Again += () => { Restart(); Player.GoTo(Start, Mathf.Pi, Player.Motor.Row.Rating); };
        Night(true);
        Restart();
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(Player)) Player.Classes.Spared -= Spared;
        Night(false);
    }

    // From the front door, with everything as it was
    public void Restart()
    {
        Clear();
        (Now, Wave, Falls, Beaten, Time, _out, _next) = (Part.Tavern, 0, 0, 0, 0f, false, -1f);
        _doors["waves"].Open = true;
        _doors["boss"].Open = false;
        _screen.Reset();
        _screen.Say(TavernName, "Walk in and find the back room");
        Task("Go through the tavern to the back room");
        LayOut();
    }

    // Furniture and bottles in every room, other ones in other places each time. All of it can be picked up, thrown or broken.
    private void LayOut()
    {
        Player.PropHands.PutDown();
        if (Things != null) { RemoveChild(Things); Things.QueueFree(); }
        AddChild(Things = new PropSpots { Name = "Things" });
        _random.Seed = Rules.Layout == 0 ? GD.Randi() : (ulong)Rules.Layout;
        Vector3 top = PropKind.Table.Mesh.GetAabb().Size;
        foreach (var mark in Marks("table"))
        {
            if (Some(0.85f) == 0) continue;
            float turn = _random.RandiRange(0, 1) * Mathf.Pi * 0.5f + _random.RandfRange(-0.2f, 0.2f);
            var basis = new Basis(Vector3.Up, turn);
            Lay(PropKind.Table, At(mark), turn);
            foreach (var side in new Vector3[] { new(-0.45f, 0f, 1f), new(0.45f, 0f, 1f), new(-0.45f, 0f, -1f), new(0.45f, 0f, -1f) })
                if (Some(0.6f) > 0)
                    Lay(_random.Randf() < 0.5f ? PropKind.Chair : PropKind.Stool, At(mark) + basis * new Vector3(side.X, 0f, side.Z * (top.Z * 0.5f + 0.45f)), turn + (side.Z > 0f ? Mathf.Pi : 0f) + _random.RandfRange(-0.4f, 0.4f));
            for (int i = 0; i < 3; i++) if (Some(0.55f) > 0) Lay(PropKind.Bottle, At(mark) + basis * new Vector3((i - 1) * 0.5f, top.Y + 0.02f, _random.RandfRange(-0.2f, 0.2f)), 0f);
        }
        foreach (var mark in Marks("bar"))
            for (int i = 0; i < 3; i++) if (Some(0.6f) > 0) Lay(PropKind.Bottle, At(mark) + new Vector3(_random.RandfRange(-0.1f, 0.1f), 0.02f, i * 0.4f), 0f);
        PropKind[] loose = [PropKind.Chair, PropKind.Stool, PropKind.Bottle, PropKind.Bottle, PropKind.Box, PropKind.Crate, PropKind.Barrel];
        foreach (var mark in Marks("prop"))
            for (int i = Some(0.8f), k = 0; k < i; k++) Lay(loose[_random.RandiRange(0, loose.Length - 1)], At(mark) + new Vector3(k * 1f, 0f, 0f), _random.RandfRange(0f, Mathf.Tau));
    }

    // How many of something that is there this often: 0 or 1, and up to 2 with the most clutter
    private int Some(float often) => Mathf.FloorToInt(often * Rules.Clutter + _random.Randf());

    private void Lay(PropKind kind, Vector3 at, float yaw) => Things.Add(kind, GlobalPosition + at, yaw);

    private void Task(string text) => Player.Task = $"{Title}: {text}";

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Vector3 at = Player.GlobalPosition - GlobalPosition;
        if (at.Length() > Away) { Leave(); return; }
        if (Now != Part.Won) Time += dt;
        Tune();
        Things.On = Player.PropSpots?.On ?? true;       // the switch in the pause menu

        // Down and up again: the room starts over, not the whole tavern
        if (!Player.Classes.Self.IsAlive) { if (!_out) { _out = true; Falls++; _screen.Say("You are down", ""); } }
        else if (_out) { _out = false; Retry(); }

        if (_next >= 0f && (_next -= dt) < 0f) Next();
        switch (Now)
        {
            case Part.Tavern when Inside(at, "waves"):
                _doors["waves"].Open = false;
                Player.Checkpoint(GlobalPosition + At(Mark("checkpoint", "waves")) + Vector3.Up * 0.1f, Mathf.Pi);
                (Now, _next) = (Part.Waves, 1.2f);
                Task("The door shut behind you. Beat everyone who comes");
                break;
            case Part.Waves when _next < 0f:
                Task($"wave {Wave} of {Rules.Waves}, {Left} left");
                Hunt(dt);
                if (Left > 0) break;
                if (Wave < Rules.Waves) { _next = Rest; _screen.Say("Wave beaten", Wave + 1 == Rules.Waves ? "The last one is coming" : "More are coming"); break; }
                Now = Part.WavesWon;
                _doors["boss"].Open = true;
                _screen.Say("The room is yours", $"{BossName} is through the next door");
                Task("Go through the open door to the landlord's hall");
                break;
            case Part.WavesWon when Inside(at, "boss"):
                Clear();
                _doors["boss"].Open = false;
                Player.Checkpoint(GlobalPosition + At(Mark("checkpoint", "boss")) + Vector3.Up * 0.1f, Mathf.Pi);
                Now = Part.Boss;
                EnterBoss();
                break;
            case Part.Boss when Boss != null:
                Hunt(dt);
                _screen.Boss(BossName, Boss.Combatant.Health / Boss.Combatant.MaxHealth);
                if (!_called && Boss.Combatant.Health < Boss.Combatant.MaxHealth * 0.5f && Fights(Boss)) CallHelp();
                if (Fights(Boss)) break;
                Win();
                break;
        }
    }

    // Past the doorway, by enough for the door to shut behind
    private bool Inside(Vector3 at, string door)
    {
        Vector3 sill = At(Mark("door", door));
        return at.Z > sill.Z + 1.4f && at.Z < sill.Z + 17f && Mathf.Abs(at.X) < 10f && Player.Classes.Self.IsAlive;
    }

    private void Tune()
    {
        (_guests.Health, _guests.Damage) = (Rules.FoeHealth, Rules.FoeDamage);
        (_landlord.Health, _landlord.Damage) = (Rules.BossHealth, Rules.BossDamage);
    }

    private void Next()
    {
        if (Now != Part.Waves) return;
        Clear();        // those from the wave before
        Wave++;
        Fill(Rules.FirstWave + (Wave - 1) * Rules.MoreEachWave, Marks("foe").ToArray());
        _screen.Say($"Wave {Wave} of {Rules.Waves}", "");
    }

    private void Fill(int count, BuildingMarker[] places)
    {
        var squad = new EnemySquad(_guests) { Spares = Player.OffLimits };
        var kinds = DemoPlayer.Mix.OrderBy(_ => _random.Randi()).ToArray();
        for (int i = 0; i < count; i++)
        {
            // From both sides in turn. More than there are places stand behind one another
            var place = places[i % 2 * (places.Length / 2) + i / 2 % (places.Length / 2)];
            Add(kinds[i % kinds.Length], At(place) + Vector3.Back * (i / places.Length * 0.9f), squad);
        }
    }

    private void Spared(Combatant foe)
    {
        if (!_foes.Any(f => f.Combatant == foe)) return;
        foe.Yielded = ForGood;
        Beaten++;
    }

    private ClassEnemy Add(string kind, Vector3 at, EnemySquad squad, float size = 1f, bool leader = false)
    {
        Tune();
        var foe = Player.MakeFoe(kind, GlobalPosition + at + Vector3.Up * 0.05f, squad, at.X > 3f ? Mathf.Pi * 0.5f : at.X < -3f ? -Mathf.Pi * 0.5f : 0f, size, leader);
        foe.Combatant.Died += () => { if (_foes.Contains(foe)) Beaten++; };
        _foes.Add(foe);
        foe.Brain.Notice(Player.Classes.Self);
        return foe;
    }

    // They know who they are after, wherever they last saw them
    private void Hunt(float dt)
    {
        if ((_heed -= dt) > 0f || !Player.Classes.Self.IsAlive) return;
        _heed = 1f;
        foreach (var foe in _foes)
        {
            if (!foe.Combatant.IsAlive || foe.Brain.Fighting) continue;
            // They walk straight at someone, so a side room is by way of its opening
            var (den, his) = (Den(foe), Den(Player));
            if (den != his && (den ?? his) is { } mouth) (foe.Combatant.Lured, foe.Combatant.LuredTo) = (1.5f, GlobalPosition + mouth);
            else foe.Brain.Notice(Player.Classes.Self);
        }
    }

    // The opening of the side room someone is in, if any
    private Vector3? Den(Node3D who)
    {
        float x = who.GlobalPosition.X - GlobalPosition.X;
        foreach (var mark in Marks("mouth")) if (At(mark) is var mouth && x * mouth.X > 0f && Mathf.Abs(x) > Mathf.Abs(mouth.X) + 1f) return mouth;
        return null;
    }

    private void EnterBoss()
    {
        _called = false;
        Boss = Add("Fighter", At(Marks("boss").First()), new EnemySquad(_landlord) { Spares = Player.OffLimits }, BossSize, true);
        _screen.Say(BossName, "Landlord of " + TavernName);
        Task($"Beat {BossName}");
    }

    private void CallHelp()
    {
        _called = true;
        _landlord.Aggression = 0.85f;
        if (Rules.Helpers <= 0) return;
        Fill(Rules.Helpers, Marks("help").ToArray());
        _screen.Say("\"Throw them out!\"", $"{BossName} has called for help");
    }

    private void Retry()
    {
        Things.Mend();
        if (Now is Part.Waves) { Clear(); Wave = Math.Max(0, _next >= 0f ? Wave : Wave - 1); _next = 1.5f; }
        else if (Now is Part.Boss) { Clear(); EnterBoss(); }
    }

    private void Win()
    {
        Now = Part.Won;
        foreach (var foe in _foes) if (foe.Combatant.IsAlive) { foe.Combatant.Yielded = ForGood; }
        Task("won");
        _screen.Win($"{BossName} is down and {TavernName} is yours.", Time, Beaten, Falls);
    }

    private void Clear()
    {
        foreach (var foe in _foes) if (IsInstanceValid(foe)) foe.QueueFree();
        _foes.Clear();
        Boss = null;
        _landlord.Aggression = 0.6f;
        _screen?.Boss(null, 0f);
    }

    private void Leave()
    {
        Player.PropHands.PutDown();
        Clear();
        if (Player.Task.StartsWith(Title)) Player.Task = "";
        GetParent().RemoveChild(this);
        QueueFree();
    }

    private void Night(bool on)
    {
        if (GetParent().GetNodeOrNull<WorldEnvironment>("WorldEnvironment") is not { } world || GetParent().GetNodeOrNull<DirectionalLight3D>("Sun") is not { } sun) return;
        if (on)
        {
            (_day, _sun) = (world.Environment, sun.LightEnergy);
            var night = (Godot.Environment)_day.Duplicate();
            (night.BackgroundMode, night.BackgroundColor) = (Godot.Environment.BGMode.Color, new Color(0.035f, 0.045f, 0.09f));
            (world.Environment, sun.LightEnergy) = (night, 0.12f);
        }
        else (world.Environment, sun.LightEnergy) = (_day, _sun);
    }

    internal static StandardMaterial3D Paint(Color color) => new() { AlbedoColor = color, Roughness = 0.9f };

    private void HangSign(Vector3 at)
    {
        AddChild(new MeshInstance3D { Position = at, Mesh = new BoxMesh { Size = new(4.4f, 0.8f, 0.1f), Material = Paint(new(0.28f, 0.17f, 0.09f)) } });
        AddChild(new Label3D { Position = at + Vector3.Forward * 0.06f, Rotation = new(0f, Mathf.Pi, 0f), Text = TavernName, PixelSize = 0.006f, FontSize = 72, OutlineSize = 10, Modulate = new(1f, 0.85f, 0.5f) });
    }
}
