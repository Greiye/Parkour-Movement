using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Plays every class through its own buttons, one kit at a time.
// Run: godot --headless --fixed-fps 60 --path . res://tests/all_classes_test.tscn -- --class=Ranger   (none for all)
public partial class AllClassesTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);    // empty floor, facing -Z
    private Node3D _scene;
    private DemoPlayer _player;
    private CombatDummy _foe;
    private int _failures;

    private ParkourMotor Motor => _player.Motor;
    private ClassController Classes => _player.Classes;
    private Combatant Self => _player.Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private float Dealt => Foe.MaxHealth - Foe.Health;
    private T Kit<T>() where T : ClassKit => Classes.Kit.As<T>();

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        Motor.ClumsyMovement = false;
        _player.Enemies = false;
        Wounds.Roll = () => 0.95f; // nothing bleeds, so damage is to the point
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--class="))?[8..] ?? "";
        (string Name, Func<Task> Test)[] all = [("Ranger", Ranger), ("Monk", Monk), ("Boxer", Boxer), ("Karate", Karate), ("Taekwondo", Taekwondo), ("Capoeirista", Capoeirista), ("Brawler", Brawler), ("Gymnast", Gymnast),
            ("Sorcerer", Sorcerer), ("Trapper", Trapper), ("Tinkerer", Tinkerer), ("Bard", Bard), ("Wizard", Wizard), ("Cartomancer", Cartomancer), ("Generalist", Generalist), ("Gunslinger", Gunslinger), ("Shieldbearer", Shieldbearer), ("Staff Fighter", StaffFighter), ("Luchador", Luchador)];
        try
        {
            foreach (var (name, test) in all)
            {
                if (only != "" && only != name) continue;
                Mixed.Use(_player, name);
                Check($"{name} equips", Classes.Kit?.Definition.Name == name, Classes.Kit?.Definition.Name ?? "none");
                await test();
            }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Ranger()
    {
        var kit = Kit<RangerKit>();
        await Face(Vector3.Forward * 9f);
        Hold("ranger_draw");
        await Frames(60);
        await Press("ranger_loose", 30);
        Check("Full draw hits hard", Dealt is >= 24f and <= 28f, $"{Dealt}");
        Free();
        await Face(Vector3.Forward * 9f);
        await Press("ranger_loose", 30);
        Check("Snap shot", Dealt is >= 6f and <= 10f, $"{Dealt}");
        Check("Twelve arrows, less two", kit.Left(RangerKit.Arrow.Broadhead) is 10 or 11, $"{kit.Left(RangerKit.Arrow.Broadhead)}");

        // A piton in the big wall, and then hanging from it
        await Press("ranger_arrow", 5);
        Check("LB is the next arrow", kit.Nocked == RangerKit.Arrow.Piton, $"{kit.Nocked}");
        await Away();
        await Place(new Vector3(29f, 0.05f, 8f), -Mathf.Pi / 2f);
        await Look(0.35f);
        await Press("shared_lock", 5);
        await Press("ranger_loose", 30);
        int holds = ParkourMotor.SharedHandholds.Count;
        Vector3 at = holds > 0 ? ParkourMotor.SharedHandholds[0].Point : Vector3.Zero;
        Check("Piton arrow leaves a hold", holds == 1 && at.Y > 1.5f, $"{holds} at {at}");
        Classes.StandDown();
        await Place(new Vector3(31.2f, Mathf.Max(0.05f, at.Y - 2.4f), at.Z), -Mathf.Pi / 2f);
        Hold("forward");
        await Tap("jump");
        bool hung = await Until(() => Motor.IsOnLedge, 60);
        Check("Hangs from it", hung, $"{_player.GlobalPosition}");
        Free();
        await Frames(20);

        // A line up to the wall
        await Away();
        await Place(new Vector3(20f, 0.05f, 8f), -Mathf.Pi / 2f);
        await Look(0.42f);
        await Press("shared_lock", 5);
        await Press("ranger_arrow", 5);
        await Press("ranger_loose", 45);
        await Look(-0.95f);
        await Press("ranger_loose", 5);
        var line = _player.GetParent().GetChildren().OfType<ZipLine>().LastOrDefault();
        Check("Line arrow, tied at the feet, strings a line", kit.Nocked == RangerKit.Arrow.Line && line != null && line.High.Y - line.Low.Y > 1.5f, line == null ? "none" : $"{line.High} to {line.Low}");
        if (line != null)
        {
            Classes.StandDown();
            Vector3 along = line.High.Lerp(line.Low, 0.25f);
            await Place(along + Vector3.Down * 2.1f, Mathf.Pi / 2f);
            Hold("forward");
            bool rode = await Until(() => Motor.IsOnZip, 40);
            Check("Which can be ridden", rode, $"{_player.GlobalPosition}");
        }

        // From a wall run
        Free();
        await Face(Vector3.Forward * 9f);
        for (int i = 0; i < 2; i++) await Press("ranger_arrow", 5);
        await WallRunAt("ranger_loose", 9f);
        Check("Shoots out of a wall run", Dealt > 5f && _wasRunning, $"{Dealt}, running {_wasRunning}");

        await Face(Vector3.Forward * 1.3f);
        Vector3 from = _player.GlobalPosition;
        await Press("ranger_kickoff", 60);
        Check("Kick-off springs back", Dealt > 5f && _player.GlobalPosition.DistanceTo(from) > 2f, $"{Dealt}, {_player.GlobalPosition.DistanceTo(from):0.0} m");
    }

    private async Task Monk()
    {
        var kit = Kit<MonkKit>();
        await Face(Vector3.Forward * 1.1f);
        await Press("monk_left", 14); await Press("monk_left", 14);
        float two = Dealt;
        await Press("monk_right", 24);
        Check("X X Y string", two > 8f && Dealt - two > 9f, $"{two} then {Dealt - two}");
        await Press("monk_kick", 40);
        Check("Front kick", Foe.Health < Foe.MaxHealth - 28f, $"{Dealt}");
        await Face(Vector3.Forward * 1.4f);
        Hold("right");
        await Frames(4);
        await Tap("monk_kick");
        bool over = await Until(() => Motor.IsCartwheelKick, 10);
        Free();
        await Frames(60);
        Check("Sideways, a cartwheel kick", over && Dealt > 8f && Motor.FreeToAct, $"{over}, {Dealt}");

        await Face(Vector3.Forward * 1.1f, DummyMode.Attack);
        await Until(() => _foe.Striker.IsBusy, 200);
        await Until(() => Foe.BlowIn < 0.12f, 60);
        await Tap("monk_parry");
        await Until(() => kit.Opening, 20);
        Check("Parry opens them up", kit.Opening && Self.Health == Self.MaxHealth, $"{kit.Label(PadSlot.X)}, health {Self.Health}");
        float before = Dealt;
        await Press("monk_left", 20);
        Check("Elbow out of a parry", Dealt > before + 7f, $"{Dealt - before}");

        await Face(Vector3.Forward * 1.1f, DummyMode.Attack);
        await Until(() => Foe.BlowIn > 0f, 200);
        await Until(() => Foe.BlowIn < 0.12f, 60);
        Hold("left");
        await Tap("monk_slip");
        await Frames(3);
        Free();
        await Until(() => kit.Opening, 20);
        Check("Slip opens them up", kit.Opening && Self.Health == Self.MaxHealth, $"health {Self.Health}");

        await Face(Vector3.Forward * 1.1f);
        Foe.Unbalance(200f, 0f);
        await Frames(2);
        Hold("monk_power");
        await Press("monk_right", 30);
        Free();
        Check("Finisher floors", Dealt is > 30f and < 40f && Foe.Floored > 0f, $"{Dealt}, floored {Foe.Floored:0.0}");

        await WallRunAt("monk_power", 3.5f);
        Check("Flying kick out of a wall run", Dealt > 12f && _wasRunning, $"{Dealt}, running {_wasRunning}");

        await SlideAt("monk_power", 4.5f);
        Check("Slide sweep floors", Dealt > 4f && Foe.Floored > 0f && _wasRunning, $"{Dealt}, floored {Foe.Floored:0.0}, sliding {_wasRunning}");
    }

    private async Task Boxer()
    {
        var kit = Kit<BoxerKit>();
        await Face(Vector3.Forward * 1.1f);
        await Frames(20);
        Check("Stands like a boxer", Clip == "box_stance", Clip);
        await Press("monk_left", 18);
        float jab = Dealt;
        Hold("monk_power");
        await Press("monk_right", 40);
        Free();
        Check("Loaded cross", Dealt - jab > 18f, $"jab {jab}, loaded {Dealt - jab}");
        await Press("monk_stance", 5);
        await Face(Vector3.Forward * 1.1f, DummyMode.Attack);
        Hold("monk_parry");
        await Until(() => Self.Health < Self.MaxHealth, 200);
        Check("Peek-a-boo guards", Self.Guarding && Self.Health > Self.MaxHealth - 5f, $"{Self.Health}");
        Free();
        await Press("monk_stance", 5);
        Check("Tapping LB still changes stance", !kit.PeekABoo, kit.Status);

        // Down to the body
        await Face(Vector3.Forward * 1.05f);
        Hold("backward");
        await Press("monk_kick", 25);
        Free();
        Check("Body hook takes their breath", Foe.Stamina is > 60f and < 75f && Dealt > 0f, $"{Foe.Stamina:0} left");
        Foe.Stamina = 15f;
        await Place(Open);
        Hold("backward");
        await Press("monk_right", 14);
        Free();
        Check("Out of breath, they fold", Foe.Stamina <= 0f && Foe.Stunned > 0.3f, $"{Foe.Stunned:0.0} s");

        // Feints
        await Face(Vector3.Forward * 1.1f);
        Hold("monk_parry");
        await Press("monk_left", 6);
        Free();
        Check("A feint draws the guard", Dealt == 0f && Foe.Guarding && Foe.Fooled > 0f, $"{Foe.Fooled:0.0} s");
        await Frames(10);
        await Tap("monk_right");
        await Frames(15);
        float high = Dealt;
        await Place(Open);
        await Face(Vector3.Forward * 1.05f);
        Hold("monk_power");
        await Press("monk_right", 8);
        Free();
        await Frames(4);
        Check("Letting go of a loaded punch is one too", Dealt == 0f && Foe.Fooled > 0f, $"{Dealt} dealt");
        Hold("backward");
        await Frames(8);
        await Press("monk_right", 14);
        Free();
        Check("Body shots go under that guard", Dealt > high, $"{Dealt} low, {high} high");
        await Until(() => Foe.Fooled <= 0f, 60);
        Hold("monk_parry");
        await Press("monk_left", 6);
        Free();
        Check("Not fooled twice running", !Foe.Guarding, $"{Foe.Fooled}");

        // Under all sorts
        foreach (var (what, hit) in new (string, HitInfo)[]
        {
            ("a hook", new() { Damage = 12f, Poise = 14f }), ("a kick", new() { Damage = 18f, Poise = 18f, Knockback = 7f }),
            ("a sword", new() { Damage = 14f, Swept = true }), ("an unblockable swing", new() { Damage = 20f, Unblockable = true }),
        })
        {
            await Face(Vector3.Forward * 1.1f);
            Hold("monk_slip");
            await Until(() => kit.Rolling, 30);
            await Frames(6);
            var result = Self.Take(hit with { Source = Foe, Direction = Vector3.Back });
            Check($"Rolls under {what}", kit.Rolling && result == HitResult.Evaded && Self.Health == Self.MaxHealth, $"{result}");
        }
        await Press("monk_right", 45);
        Free();
        Check("And comes up punching", Dealt > 20f, $"{Dealt}");
        await Face(Vector3.Forward * 1.1f);
        await Press("monk_slip", 20);
        Check("A tap only slips", !kit.Rolling, kit.Status);

        // Tied up
        await Face(Vector3.Forward * 1.1f);
        (Self.Stamina, Foe.Stamina) = (10f, 100f);
        Hold("monk_stance");
        await Until(() => Foe.HeldBy != null, 60);
        await Frames(60);
        Check("Clinch", kit.Hold.Clinching && Foe.HeldClip == "tie_up" && !kit.PeekABoo, $"{Foe.HeldClip}");
        Check("Gets breath back out of theirs", Self.Stamina > 45f && Foe.Stamina < 90f, $"own {Self.Stamina:0}, theirs {Foe.Stamina:0}");
        Free();
        await Frames(10);
        Check("Letting go of LB breaks it", Foe.HeldBy == null && Motor.Allows(MoveSet.Parkour), $"{Motor.Moves}");
        await Away();
        await Place(Open);
        await Press("shared_lock", 10);
        Hold("monk_stance");
        await Until(() => Classes.Striker.Current != null, 30);
        Check("Reaches with nobody there", Classes.Striker.Current?.Clip == "reach_in", Classes.Striker.Current?.Clip ?? "nothing");
        Free();
        await Frames(40);
    }

    private async Task Karate()
    {
        var kit = Kit<KarateKit>();
        await Face(Vector3.Forward * 1.1f);
        await Frames(20);
        Check("Stands in a front stance", Clip == "karate_front_stance", Clip);
        await Press("monk_right", 6);
        Check("The punch is the captured one", Clip == "karate_reverse_punch" && Dealt == 0f, Clip);
        await Frames(30);
        float punch = Dealt;
        Check("Reverse punch", punch > 10f, $"{punch}");

        await Face(Vector3.Forward * 2.2f);
        Vector3 from = _player.GlobalPosition;
        await Press("monk_left", 40);
        float step = _player.GlobalPosition.DistanceTo(from);
        Check("Lunge punch closes the distance", Dealt > 7f && step is > 0.6f and < 1.5f, $"{Dealt}, stepped {step:0.0} m");

        await Face(Vector3.Forward * 1.1f);
        Hold("monk_power");
        await Until(() => kit.Focused, 60);
        await Press("monk_right", 40);
        Free();
        Check("Focused punch", Dealt > punch * 1.7f, $"{Dealt}");

        await Face(Vector3.Forward * 1.1f, DummyMode.Attack);
        await Until(() => _foe.Striker.IsBusy, 200);
        await Until(() => Foe.BlowIn < 0.12f, 60);
        await Tap("monk_parry");
        await Until(() => kit.Countering, 20);
        Check("Block opens the counter", kit.Countering && Self.Health == Self.MaxHealth, $"{kit.Label(PadSlot.Y)}, health {Self.Health}");
        float before = Dealt;
        await Press("monk_right", 24);
        Check("Counter punch", Dealt - before > punch * 2f, $"{Dealt - before}");

        await Press("monk_stance", 30);
        Check("Back stance", kit.BackStance && kit.StandsIn?.Clip == "karate_back_stance", kit.Status);
    }

    private string Clip => _player.Animator.Current;

    private async Task Taekwondo()
    {
        var kit = Kit<TaekwondoKit>();
        await Face(Vector3.Forward * 1.9f);
        await Press("monk_right", 40);
        float tip = Dealt;
        await Face(Vector3.Forward * 0.85f);
        await Press("monk_right", 40);
        Check("Best at the end of its reach", tip > Dealt * 1.8f, $"{tip} against {Dealt}");
        await Press("monk_stance", 5);
        await Face(Vector3.Forward * 1.7f);
        await Press("monk_right", 25);
        Check("Low kicks slow", Foe.Slowed > 0f, $"{Foe.Slowed:0.0} s");
        await Press("monk_stance", 5);
        await Press("monk_stance", 5);      // round to the middle again

        async Task Kick(string clip, string name, string button, string way, float away, float least)
        {
            await Face(Vector3.Forward * away);
            if (way != null) Hold(way);
            await Press(button, 2);
            string began = Classes.Striker.Current?.Clip ?? "nothing";
            if (way != null) Input.ActionRelease(way);
            await Frames(55);
            Check(name, began == clip && Dealt >= least, $"{began}, {Dealt} dealt");
        }
        await Kick("spin_back_kick", "Spinning back kick", "monk_kick", null, 1.9f, 20f);
        await Kick("spin_hook_kick", "Spinning hook kick", "monk_right", "backward", 1.6f, 18f);
        await Kick("tornado_kick", "Tornado kick closes the distance", "monk_right", "forward", 3.6f, 15f);
        await Kick("round_kick", "Not with someone right there", "monk_right", "forward", 1.1f, 5f);
        await NewFoe(Open + Vector3.Forward * 7f);
        await Place(Open);
        await Frames(10);
        await Press("shared_lock", 5);
        Hold("forward");
        Hold("sprint");
        await Until(() => Classes.Running && _foe.GlobalPosition.DistanceTo(_player.GlobalPosition) < 4.2f, 120);
        await Press("monk_kick", 2);
        string spun = Classes.Striker.Current?.Clip ?? "nothing";
        Free();
        await Frames(60);
        Check("540 out of a run", spun == "kick_540" && Dealt >= 20f, $"{spun}, {Dealt} dealt");
        await WallRunAt("monk_power", 3f);
        Check("540 off a wall run", _wasRunning && Dealt >= 20f, $"{Dealt} dealt");

        await Away();
        await Place(Open);
        await Press("shared_lock", 10);
        foreach (string way in new[] { "forward", "backward" })
        {
            Hold(way);
            await Press("monk_right", 2);
            Check($"Kicks at nobody, {way}", Classes.Striker.Current?.Clip == (way == "forward" ? "tornado_kick" : "spin_hook_kick"), Classes.Striker.Current?.Clip ?? "nothing");
            Free();
            await Frames(60);
        }
    }

    private async Task Capoeirista()
    {
        var kit = Kit<CapoeiristaKit>();
        var ginga = kit.Ginga;
        Task<bool> Beat(bool on) => Until(() => ginga.OnBeat == on && ginga.Phase % 0.5f is > 0.2f and < 0.3f == on, 120);
        async Task<float> Thrown(string action, bool on, float away = 1.6f) { await Face(Vector3.Forward * away); await Beat(on); await Press(action, 45); return Dealt; }

        await Face(Vector3.Forward * 1.6f);
        bool right = await Until(() => ginga.RightBack, 90), left = await Until(() => !ginga.RightBack, 90);
        Check("Sways from foot to foot", right && left && kit.StandsIn?.Clip == "ginga", $"{kit.StandsIn}");
        float off = await Thrown("monk_left", false), on = await Thrown("monk_left", true);
        Check("Harder on the beat", off > 5f && on > off * 1.25f, $"{on} against {off}");
        Check("Compass kick", await Thrown("monk_right", false) > 14f, $"{Dealt}");
        await Thrown("monk_low", false);
        float stood = Foe.Floored;
        await Thrown("monk_low", true);
        Check("A sweep trips on the beat, and only then", stood <= 0f && Foe.Floored > 0f, $"{stood:0.0} and {Foe.Floored:0.0} s down");
        await Face(Vector3.Forward * 3.2f);
        await Press("monk_power", 60);
        Check("Scissor takedown from 3 m", Foe.Floored > 0f && Dealt > 8f, $"{Dealt}, down {Foe.Floored:0.0} s");

        await Face(Vector3.Forward * 1.6f);
        await Press("monk_left", 16);
        await Press("monk_low", 5);
        bool flowed = Classes.Striker.Current?.Clip?.StartsWith("low_sweep") == true;
        await Frames(60);
        await Press("monk_left", 8);
        var same = Classes.Striker.Current;
        await Press("monk_left", 2);
        Check("Runs into another kick, not into the same", flowed && Classes.Striker.Current == same, $"{flowed}, {same?.Clip}");

        await Face(Vector3.Forward * 1.5f, DummyMode.Attack);
        Hold("monk_parry");
        bool under = await Until(() => Classes.Notice == "Under it", 300);
        Free();
        Check("Blows pass over a duck", under && Self.Health == Self.MaxHealth, $"{under}, {Self.Health}");
        await Press("monk_low", 40);
        Check("And a sweep out of it trips", Foe.Floored > 0f, $"{Foe.Floored:0.0} s");

        await Face(Vector3.Forward * 2.4f);
        Hold("forward");
        await Press("monk_stance", 6);
        bool wheel = Motor.IsCartwheel;
        await Press("monk_left", 60);
        Free();
        Check("Kick out of a cartwheel", wheel && Dealt > 8f, $"{wheel}, {Dealt}");
        await Face(Vector3.Forward * 2.8f);
        Hold("forward");
        await Press("monk_stance", 6);
        await Until(() => Motor.FlipProgress > 0.75f, 60);
        Free();
        await Tap("monk_low");
        await Until(() => Classes.Striker.Current?.Clip?.StartsWith("low_sweep") == true, 40);
        bool swept = Classes.Striker.IsBusy;
        await Frames(45);
        Check("A sweep out of the end of one trips", swept && Foe.Floored > 0f, $"{swept}, {Foe.Floored:0.0} s");

        async Task Up(float away) { await Face(Vector3.Forward * away); await Press("monk_stance", 50); }
        await Up(1.5f);
        bool up = Motor.IsHandstanding;
        await Press("monk_left", 45);
        Check("Heel drop from a handstand, and still up", up && Motor.IsHandstanding && Dealt > 10f, $"{up}, {Motor.IsHandstanding}, {Dealt}");
        await Up(-1.5f);
        await Press("monk_right", 50);
        Check("The leg spin gets whoever is behind too", Motor.IsHandstanding && Dealt > 8f, $"{Dealt}");
        await Press("monk_power", 16);
        Check("Says what the hands cannot do", Classes.Notice == "Not on your hands", Classes.Notice);
        await Press("monk_stance", 60);
        Check("Comes down again", !Motor.IsHandstanding && Classes.CanAct, "");
        await Up(1.6f);
        await Press("monk_low", 90);
        Check("Down out of it into a sweep", !Motor.IsHandstanding && Dealt > 4f, $"{Dealt}");

        Ginga.Rules.Sways = false;
        Ginga.Rules.Ducks = false;
        await Face(Vector3.Forward * 1.5f, DummyMode.Attack);
        bool still = kit.StandsIn == null && ginga.OnBeat;
        Hold("monk_parry");
        bool hurt = await Until(() => Self.Health < Self.MaxHealth, 300);
        Free();
        (Ginga.Rules.Sways, Ginga.Rules.Ducks) = (true, true);
        Check("The menu's toggles", still && hurt, $"no sway {still}, hit while ducking {hurt}");
    }

    private async Task Gymnast()
    {
        var kit = Kit<GymnastKit>();
        await Face(Vector3.Forward * 2.4f);
        await Press("gym_cartwheel", 60);
        Check("Cartwheel kick", Dealt > 8f && kit.Routine.Contains("Cartwheel kick"), $"{Dealt}");
        await Face(Vector3.Forward * 2.6f);
        await Press("gym_handspring", 60);
        Check("Handspring kick floors", Dealt > 10f && Foe.Floored > 0f, $"{Dealt}, down {Foe.Floored:0.0} s");
        await Face(Vector3.Forward * 1.3f);
        Hold("gym_circles");
        await Frames(75);
        Free();
        float swept = Dealt;
        await Frames(40);
        Check("Leg circles go on while held", swept > 10f, $"{swept}");

        await Face(Vector3.Forward * 2.4f);
        await Press("gym_over", 95);
        Check("Springs over them", _player.GlobalPosition.Z < _foe.GlobalPosition.Z - 0.5f && Dealt > 0f && Motor.FreeToAct, $"{_foe.GlobalPosition.Z - _player.GlobalPosition.Z:0.0} m past, {Dealt}");
        await Face(Vector3.Forward * 1.2f);
        await Press("gym_stand", 45);
        bool up = Motor.IsHandstanding;
        await Press("gym_cartwheel", 45);
        Check("Handstand, then the heels come down", up && !Motor.IsHandstanding && Dealt > 10f, $"{up}, {Dealt}");

        await Face(Vector3.Forward * 1.6f);
        Vector3 from = _player.GlobalPosition;
        Hold("backward");
        await Press("gym_flip", 50);
        Free();
        Check("Flip dodge goes back", _player.GlobalPosition.Z > from.Z + 1.2f, $"{_player.GlobalPosition.Z - from.Z:0.0} m");

        // Different moves add up, the same one again costs
        async Task<float> Routine(params string[] moves)
        {
            await Face(Vector3.Forward * 1.8f);
            await Until(() => kit.Score == 0f, 600);
            foreach (var move in moves) { await Press(move, 5); await Until(() => Classes.CanAct && Motor.FreeToAct, 90); }
            return kit.Score;
        }
        float mixed = await Routine("gym_flip", "gym_cartwheel", "gym_circles", "gym_handspring"), same = await Routine("gym_cartwheel", "gym_cartwheel", "gym_cartwheel", "gym_cartwheel");
        Check("Variety scores", mixed > 3f && same < mixed * 0.6f, $"{mixed:0.0} against {same:0.0}");

        (float Score, bool Timed) stuck = (-1f, false);
        void Note(float score, bool timed) => stuck = (score, timed);
        kit.Stuck += Note;
        await Routine("gym_flip", "gym_cartwheel", "gym_circles", "gym_over");
        float before = Dealt;
        await Press("gym_stick", 90);
        Check("A stuck landing spends it", stuck.Score > 3f && kit.Score == 0f && Dealt > before + 8f, $"{stuck.Score:0.0}, {Dealt - before} damage");
        await Away();
        await Place(Open);
        await Press("shared_lock", 20);
        await Press("gym_over", 5);
        await Until(() => Motor.FlipProgress > 0.8f, 90);
        stuck = (-1f, false);
        await Press("gym_stick", 40);
        Check("Pressed just before the ground, it counts for more", stuck.Timed, $"{stuck.Score:0.0}");
        kit.Stuck -= Note;

        await Face(Vector3.Forward * 3f);
        Motor.FallOver(false);
        await Frames(45);
        await Press("gym_stand", 55);
        Check("Kip-up when down", kit.Routine.Contains("Kip-up") && Motor.FreeToAct, string.Join(", ", kit.Routine));
        await Away();
        await Place(Open);
        await Press("shared_lock", 20);
        foreach (var action in new[] { "gym_cartwheel", "gym_handspring", "gym_circles", "gym_over", "gym_flip" })
        {
            await Until(() => Classes.CanAct && Motor.FreeToAct, 120);
            int had = kit.Routine.Count;
            if (action == "gym_flip") Hold("backward");
            await Press(action, 4);
            Free();
            Check($"{action} with no one near", kit.Routine.Count != had, string.Join(", ", kit.Routine));
        }
    }

    private async Task Brawler()
    {
        await Face(Vector3.Forward * 1.2f);
        for (int i = 0; i < 2; i++) await Press("brawl_swing", 22);
        float two = Dealt;
        await Press("brawl_haymaker", 20);
        Check("X X Y string", two > 12f && Dealt - two > 18f, $"{two} then {Dealt - two}");

        async Task<float> Kicked(StaticBody3D wall) { await Face(Vector3.Forward * 1.4f); await Press("brawl_boot", 60); wall?.QueueFree(); await Frames(2); return Dealt; }
        float open = await Kicked(null), wall = await Kicked(Block(new(0f, 1.5f, -3f), new(4f, 3f, 0.4f)));
        Check("Booted into a wall", wall > open + 10f && open > 5f, $"{open} in the open, {wall} into a wall");
        await Face(Vector3.Forward * 1.4f);
        var other = new CombatDummy { Position = Open + Vector3.Forward * 2.9f, Mode = DummyMode.Idle };
        _scene.AddChild(other);
        await Frames(10);
        await Press("brawl_boot", 60);
        Check("Booted into somebody else", other.Combatant.Health < other.Combatant.MaxHealth && Dealt > open + 4f, $"{Dealt}, the other {other.Combatant.MaxHealth - other.Combatant.Health}");
        other.QueueFree();

        await Face(Vector3.Forward * 3f);
        var far = Block(new(0f, 1.5f, -5f), new(4f, 3f, 0.4f));
        await Press("brawl_rush", 60);
        Check("Rushed into the wall", Dealt > 17f && Foe.Floored > 0f, $"{Dealt}, floored {Foe.Floored:0.0}, {_player.GlobalPosition.DistanceTo(Open):0.0} m on");
        far.QueueFree();
        await Place(Open);
        await Frames(60);

        var behind = Block(new(0f, 1.5f, 0.9f), new(4f, 3f, 0.4f));
        await Face(Vector3.Forward * 3.5f);
        string said = Kit<BrawlerKit>().Label(PadSlot.Y);
        await Press("brawl_haymaker", 60);
        Check("Off the wall", said == "Off the wall" && Dealt > 18f, $"{said}, {Dealt}");
        behind.QueueFree();

        async Task Grab() { await Press("brawl_grab", 30); }
        await Face(Vector3.Forward * 1.1f);
        await Grab();
        Check("By the scruff", Kit<BrawlerKit>().Hold.Victim == Foe && Kit<BrawlerKit>().Hold.Part == BodyPart.Head, $"{Kit<BrawlerKit>().Hold.Part}");
        float before = Dealt;
        await Press("brawl_swing", 30);
        Check("Headbutt", Dealt > before + 8f && Foe.HeldBy == Self, $"{Dealt - before}");
        before = Dealt;
        await Press("brawl_dodge", 60);
        Check("Throw", Foe.HeldBy == null && Foe.Body.GlobalPosition.DistanceTo(_player.GlobalPosition) > 3f, $"{Foe.Body.GlobalPosition.DistanceTo(_player.GlobalPosition):0.0} m");

        await Face(Vector3.Forward * 1.1f);
        var table = Block(new(0f, 0.45f, -2.1f), new(2f, 0.9f, 0.9f));
        await Frames(2);
        Foe.Body.GlobalPosition = Open + Vector3.Forward * 1.1f;
        await Grab();
        said = Kit<BrawlerKit>().Label(PadSlot.Y);
        before = Dealt;
        await Press("brawl_haymaker", 60);
        Check("Face into the table", said == "Face smash" && Dealt > before + 18f, $"{said}, {Dealt - before}");
        table.QueueFree();

        await SlideAt("brawl_rush", 4.5f);
        Check("Diving tackle out of a slide", Dealt > 8f && Foe.Floored > 0f && _wasRunning, $"{Dealt}, floored {Foe.Floored:0.0}");
        await WallRunAt("brawl_guard", 3.5f);
        Check("Flying boot out of a wall run", Dealt > 8f && _wasRunning, $"{Dealt}, running {_wasRunning}");

        await Face(Vector3.Forward * 1.7f);
        Classes.StandDown();
        var ledge = Block(new(0f, 1.3f, -2.8f), new(4f, 2.6f, 4f));
        Foe.Body.GlobalPosition = Open + new Vector3(0f, 2.65f, -1.5f);
        Hold("forward");
        await Tap("jump");
        bool hung = await Until(() => Motor.IsOnLedge, 90);
        Free();
        await Frames(20);
        said = Kit<BrawlerKit>().Label(PadSlot.RT);
        await Press("brawl_rush", 60);
        Check("Hanging, pulls them off the edge", hung && said == "Pull them off" && Foe.Body.GlobalPosition.Y < 1f, $"{said}, foe at {Foe.Body.GlobalPosition - Open}");
        ledge.QueueFree();

        await Face(Vector3.Forward * 1.4f);
        var oak = Prop.Spawn(_scene, PropKind.Table, Open + Vector3.Forward * 3.4f);
        oak.Wear(oak.Health - 60f);        // has been through a few already
        await Frames(12);
        await Press("brawl_boot", 60);
        Check("Booted through a table", (!IsInstanceValid(oak) || oak.IsBroken) && Dealt > open + 10f, $"{Dealt}, {(IsInstanceValid(oak) ? oak.Health : 0f)} left of it");

        // With props
        var kit = Kit<BrawlerKit>();
        var hands = _player.PropHands;
        async Task<Prop> With(PropKind kind, float foe)
        {
            hands.PutDown();
            foreach (var old in GetTree().GetNodesInGroup(Prop.Group)) if (old is Prop p && p.GlobalPosition.DistanceTo(Open) < 6f) p.QueueFree();
            await Face(Vector3.Forward * 6f);
            var prop = Prop.Spawn(_scene, kind, Open + Vector3.Forward * 0.9f);
            await Frames(12);
            said = kit.Label(PadSlot.LB);
            await Press("brawl_grab", 25);
            Foe.Body.GlobalPosition = Open + Vector3.Forward * foe;
            await Frames(3);
            return prop;
        }
        bool Whole(Prop p) => IsInstanceValid(p) && !p.IsBroken;
        var chair = await With(PropKind.Chair, 1.6f);
        Check("Picks up a chair in the stance", said == "Pick up chair" && hands.Held == chair && Classes.InCombat, said);
        await Press("brawl_swing", 45);
        Check("Swings it", Dealt > 14f && Whole(chair) && chair.Health < chair.Kind.Health, $"{Dealt}, {(Whole(chair) ? chair.Health : 0f)} of {PropKind.Chair.Health} left");
        await Press("brawl_boot", 45);
        Check("Boots with it in hand", hands.Held == chair && Dealt > 22f, $"{Dealt}");
        await Press("brawl_grab", 20);
        Check("Puts it down", hands.Held == null && Whole(chair), $"{chair.GlobalPosition - Open}");

        chair = await With(PropKind.Chair, 1.6f);
        await Press("brawl_haymaker", 28);
        Check("Smashes it over them", Dealt > 28f && !Whole(chair) && Foe.Floored > 0f, $"{Dealt}, floored {Foe.Floored:0.0}");

        foreach (var kind in new[] { PropKind.Bottle, PropKind.Stool, PropKind.Barrel })
        {
            var prop = await With(kind, 4.5f);
            said = kit.Label(PadSlot.RT);
            await Press("brawl_rush", 60);
            Check($"Throws a {kind.Name}", said == $"Throw {kind.Name}" && hands.Held == null && Dealt > kind.Blow * 0.5f, $"{Dealt}");
        }
        var crate = await With(PropKind.Crate, 1.7f);
        await Press("brawl_swing", 20);
        bool still = hands.Held == crate;
        await Press("brawl_haymaker", 60);
        Check("A crate is slammed down, never swung", still && hands.Held == null && Dealt > 10f, $"{Dealt}");

        crate = await With(PropKind.Crate, 3f);
        Hold("brawl_guard");
        await Frames(15);
        float own = Self.Health, was = crate.Health;
        var blow = new HitInfo { Source = Foe, Direction = Vector3.Back, Damage = 20f };
        var stopped = Self.Take(blow);
        bool kept = Self.Health == own && Whole(crate) && crate.Health < was;
        for (int i = 0; i < 12 && Whole(crate); i++) Self.Take(blow);
        await Frames(2);
        Check("Hides behind a crate until it breaks", stopped == HitResult.Blocked && kept && !Whole(crate) && hands.Held == null, $"{stopped}, health {own} to {Self.Health}");
        Free();

        // Nobody about, and out of a parkour move
        chair = await With(PropKind.Chair, 30f);
        await Press("brawl_swing", 45);
        await Press("brawl_haymaker", 60);
        bool lasts = Whole(chair) && hands.Held == chair;
        await Press("brawl_rush", 40);
        Check("Swings, smashes and throws at nobody", lasts && hands.Held == null, $"kept until thrown {lasts}");
        if (IsInstanceValid(chair)) chair.QueueFree();      // still in the air, and would knock the next one back
        var bottle = Prop.Spawn(_scene, PropKind.Bottle, Open + new Vector3(0.5f, 0f, -9.3f));      // in reach where SlideAt presses
        await SlideAt("brawl_rush", 5f);
        Check("Snatches a bottle in a slide", hands.Held?.Kind == PropKind.Bottle && _wasRunning, $"{hands.Held?.Kind.Name}, bottle at {(IsInstanceValid(bottle) ? bottle.GlobalPosition - Open : default)}, player {_player.GlobalPosition - Open}");
        hands.PutDown();
    }

    // Something solid to send people into, placed from Open
    private StaticBody3D Block(Vector3 at, Vector3 size)
    {
        var body = new StaticBody3D { Position = Open + at };
        body.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = size } });
        _scene.AddChild(body);
        return body;
    }

    private async Task Sorcerer()
    {
        var kit = Kit<SorcererKit>();
        await Face(Vector3.Forward * 8f);
        await Press("sorcerer_bolt", 30);
        Check("Quick bolt", Dealt is >= 3f and <= 5f, $"{Dealt}");
        async Task<float> Gather(Func<bool> until, float at, int form = 0)
        {
            await Face(Vector3.Forward * at);
            while ((int)kit.Now != form) await Press("sorcerer_shape", 4);
            Hold("sorcerer_gather");
            await Until(until, 300);
            Free();
            await Frames(45);
            return Dealt;
        }
        float half = await Gather(() => kit.Ring > 0.4f, 8f), sweet = await Gather(() => kit.Sweet, 8f);
        Check("Let go on the gold", sweet > 28f && half < sweet * 0.7f, $"{half} half way, {sweet} on the gold");
        float over = await Gather(() => kit.Overcharged, 3f, 1);
        Check("Overcharged nova floors", over > 15f && Foe.Floored > 0f && Self.Health < Self.MaxHealth, $"{over}, own health {Self.Health}");
        float cone = await Gather(() => kit.Sweet, 3f, 2);
        Check("Cone", cone > 20f, $"{cone}");
        await Gather(() => kit.Ring == 0f && Self.Stunned > 0f, 8f);
        Check("Held too long, it bursts", Self.Health < Self.MaxHealth - 5f, $"own health {Self.Health}");

        await Face(Vector3.Forward * 9f);
        Vector3 from = _player.GlobalPosition;
        await Press("sorcerer_blink", 3);
        Check("Blink", _player.GlobalPosition.DistanceTo(from) is > 2.8f and < 3.7f, $"{_player.GlobalPosition.DistanceTo(from):0.0} m");
        while (kit.Now != 0) await Press("sorcerer_shape", 4);
        float full = 0f;
        await WallRunAt("sorcerer_gather", 9f, async () => { Hold("sorcerer_gather"); await Until(() => kit.Ring > 0.5f || !Motor.IsWallRunning, 60); full = kit.Ring; Mixed.Release("sorcerer_gather"); });
        Check("Gathers and casts in a wall run", Dealt > 10f && full > 0.5f, $"{Dealt}, ring {full:0.0}");
    }

    private async Task Trapper()
    {
        var kit = Kit<TrapperKit>();
        async Task Pick(TrapperKit.Trap trap) { while (kit.Next != trap) await Press("trapper_next", 4); }
        await Face(Vector3.Forward * 1.6f);
        await Press("trapper_set", 60);
        Check("Bear trap roots", Dealt >= 14f && Foe.Rooted > 0f && kit.Out == 0, $"{Dealt}, rooted {Foe.Rooted:0.0}");
        await Pick(TrapperKit.Trap.Launcher);
        await Press("trapper_set", 5);
        Vector3 stood = _foe.GlobalPosition;
        await Until(() => Foe.Floored > 0f, 90);
        await Frames(40);
        Check("Launcher throws, linked hits more", _foe.GlobalPosition.DistanceTo(stood) > 1.5f && Dealt > 20f, $"{_foe.GlobalPosition.DistanceTo(stood):0.0} m, {Dealt}");

        await Face(Vector3.Forward * 12f);
        await Press("trapper_set", 40);
        await Press("trapper_spring", 25);
        Check("Launches the Trapper", _player.GlobalPosition.Y > 2f, $"{_player.GlobalPosition.Y:0.0} m up");
        await Until(() => _player.IsOnFloor() && !Motor.IsRolling && !Motor.IsFallen, 240);

        await Face(Vector3.Forward * 6f);
        await Pick(TrapperKit.Trap.Bear);
        await Press("trapper_throw", 90);
        Check("Thrown trap catches", Foe.Rooted > 0f, $"rooted {Foe.Rooted:0.0}");
        await Press("trapper_lure", 60);
        await Face(Vector3.Forward * 7f);
        await Frames(490);
        await Press("trapper_lure", 40);
        Check("Lure draws them", Foe.Lured > 0f, $"{Foe.Lured:0.0} s");
        await Pick(TrapperKit.Trap.Tripwire);
        await Face(new Vector3(0f, 0f, -8f), DummyMode.Idle);
        await Press("trapper_set", 30);
        await Frames(490);
        await Press("trapper_lure", 5);
        await Until(() => Foe.Floored > 0f, 400);
        Check("The lure walks them over the tripwire", Foe.Floored > 0f, $"floored {Foe.Floored:0.0}, out {kit.Out}");

        int before = kit.Out;
        await Pick(TrapperKit.Trap.Bear);
        await WallRunAt("trapper_throw", 30f);
        var stuck = Placed.Of(Self).LastOrDefault(p => p.Kind == "Bear trap");
        Check("Sticks one to the wall mid-run", stuck != null && Mathf.Abs(stuck.GlobalBasis.Y.Y) < 0.5f, stuck == null ? "none" : $"at {stuck.GlobalPosition}, faces {stuck.GlobalBasis.Y}");
    }

    private async Task Tinkerer()
    {
        var kit = Kit<TinkererKit>();
        await Face(Vector3.Forward * 7f);
        await Press("trapper_set", 200);
        Check("Scout shoots", kit.Scout != null && Dealt >= 5f, $"{Dealt}");
        await Face(Vector3.Forward * 6f);
        await Press("trapper_throw", 30);
        await Until(() => kit.Squire != null, 60);
        float before = Dealt;
        await Frames(200);
        Check("Squire holds and hits", kit.Squire != null && Dealt > before + 10f, $"{Dealt - before}");
        await Frames(300);
        if (kit.Squire != null) { while (!kit.Label(PadSlot.B).Contains("shield")) await Press("trapper_next", 4); await Press("trapper_spring", 5); }
        Check("Shield part", Self.Shield > 0f, $"{Self.Shield}");
    }

    private async Task Bard()
    {
        var kit = Kit<BardKit>();
        async Task Note(string action) { await Until(() => !kit.OnBeat, 60); await Until(() => kit.OnBeat, 60); await Press(action, 12); }
        await Face(Vector3.Forward * 2.4f);
        await Note("bard_middle");
        float on = Dealt;
        await Face(Vector3.Forward * 2.4f);
        await Until(() => kit.OnBeat, 60);
        await Until(() => kit.ToBeat > 0.28f, 60);
        await Press("bard_middle", 12);
        Check("On the beat hits three times as hard", on >= Dealt * 2.5f && Dealt > 0f, $"{on} against {Dealt}");
        foreach (var note in new[] { "bard_high", "bard_high", "bard_middle" }) await Note(note);
        Check("X X Y is the March", kit.Knows(BardKit.Song.March) && Self.Hasted > 0f, $"hasted {Self.Hasted:0.0}, crescendo {kit.Crescendo:0}");
        for (int i = 0; i < 4; i++) await Note("bard_low");
        Self.Hasted = 0f;
        float had = kit.Crescendo;
        await Press("bard_replay", 10);
        Check("Plays it again for 20", Self.Hasted > 0f && kit.Crescendo < had - 15f, $"{had:0} to {kit.Crescendo:0}");
        for (int i = 0; i < 6; i++) await Note("bard_low");
        Self.Health = 50f;
        float before = Dealt;
        await Press("bard_finale", 10);
        Check("Finale heals and hits", Self.Health > 55f && Dealt > before + 8f && kit.Crescendo < 1f, $"health {Self.Health:0}, {Dealt - before:0}");
    }

    private async Task Wizard()
    {
        var kit = Kit<WizardKit>();
        async Task Write(params string[] glyphs) { foreach (var g in glyphs) await Press($"wizard_{g}", 14); }
        await Face(Vector3.Forward * 9f);
        await Write("fire", "air");
        await Press("wizard_cast", 30);
        Check("Fire, swift bolt burns", Dealt >= 12f && Foe.Burning > 0f, $"{Dealt}, burning {Foe.Burning:0.0}");
        float first = Dealt;
        Foe.Burning = 0f;
        await Press("wizard_cast", 30);
        Check("Again at half", Dealt - first is > 4f and < 10f, $"{Dealt - first}");
        await Face(Vector3.Forward * 3f);
        await Write("water", "water", "water");
        Hold("wizard_store"); await Frames(2); await Press("wizard_fire", 4); Free();
        Check("Prepared for later", kit.Prepared == 1 && kit.Written.Count == 0, $"{kit.Prepared}");
        await Frames(200);
        await Press("wizard_cast", 30);
        Check("Water ring slows", Dealt > 12f && Foe.Slowed > 0f && kit.Prepared == 0, $"{Dealt}, slowed {Foe.Slowed:0.0}");
        await Face(Vector3.Forward * 1.2f);
        await Write("earth", "earth");
        await Press("wizard_cast", 60);
        Check("Earth ward stuns", Dealt > 12f && Self.Shield > 0f, $"{Dealt}, shield {Self.Shield:0}");
        await Face(Vector3.Forward * 9f);
        await Write("air", "water", "fire", "air", "air");
        Hold("wizard_store"); await Frames(2); await Press("wizard_air", 4); Free();
        await Frames(180);
        await WallRunAt("wizard_cast", 8f);
        Check("Casts a prepared one in a wall run", Dealt > 20f && kit.Prepared == 0, $"{Dealt}, prepared {kit.Prepared}, running {_wasRunning}");
    }

    private async Task Cartomancer()
    {
        var kit = Kit<CartomancerKit>();
        Check("Five cards of fifty-two", kit.Hand.Count == 5 && kit.DeckLeft == 47, $"{kit.Hand.Count}, {kit.DeckLeft}");
        await Face(Vector3.Forward * 5f);
        kit.Stack(new Card(14, Suit.Spades));
        await Press("cards_play", 40);
        Check("Ace of spades", Dealt >= 12f, $"{Dealt}");
        await Face(Vector3.Forward * 5f);
        kit.Stack(new Card(9, Suit.Diamonds));
        await Press("cards_play", 60);
        Check("Wave of spikes", Dealt >= 10f, $"{Dealt}");
        Self.Health = 40f;
        kit.Stack(new Card(8, Suit.Hearts));
        await Press("cards_play", 30);
        Check("Hearts heal", Self.Health >= 60f, $"{Self.Health}");
        await Face(Vector3.Forward * 2f);
        kit.Stack(new Card(10, Suit.Clubs));
        await Press("cards_play", 20);
        Check("Clubs floor", Dealt > 15f && Foe.Floored > 0f, $"{Dealt}");
        await Face(Vector3.Forward * 5f);
        kit.Stack(new Card(12, Suit.Clubs));
        await Press("cards_play", 240);
        Check("Queen of clubs fights", Dealt >= 10f && _scene.FindChildren("*", "", true, false).OfType<Ally>().Any(), $"{Dealt}");
        await Face(Vector3.Forward * 6f);
        kit.Stack(new Card(4, Suit.Spades), new Card(5, Suit.Hearts), new Card(6, Suit.Clubs));
        Check("Sees a run", kit.Label(PadSlot.B).EndsWith("run"), kit.Label(PadSlot.B));
        await Press("cards_hand", 20);
        Check("Run strikes everyone near", Dealt >= 12f && Foe.Slowed > 0f, $"{Dealt}");
        kit.Stack(new Card(3, Suit.Clubs), new Card(7, Suit.Hearts));
        await Frames(30);
        await Press("cards_hold", 10);
        Check("Holds one aside", kit.Aside == new Card(3, Suit.Clubs) && kit.Hand[0] == new Card(7, Suit.Hearts), $"{kit.Aside}");
        int hand = kit.Hand.Count;
        await Press("cards_trick", 20);
        Check("Trick draws", kit.Hand.Count == hand + 1, $"{hand} to {kit.Hand.Count}");
    }

    private async Task Generalist()
    {
        var kit = Kit<GeneralistKit>();
        async Task Tool(GeneralistKit.Tool tool) { while (kit.Now != tool) await Press("general_tool", 4); await Frames(25); }
        await Face(Vector3.Forward * 1.4f);
        await Tool(GeneralistKit.Tool.Bolt);
        await Press("general_light", 20);
        float bolt = Dealt;
        Mixed.Press("general_tool"); await Frames(16); await Press("general_heavy", 2); Free();
        await Frames(26);
        await Look(0f);
        float before = Dealt;
        await Press("general_light", 25);
        Check("Follow up with the blade hits 30% harder", kit.Now == GeneralistKit.Tool.Blade && Dealt - before is > 12f and < 20f, $"bolt {bolt}, blade {Dealt - before}");
        await Face(Vector3.Forward * 9f);
        await Tool(GeneralistKit.Tool.Bow);
        await Frames(90);
        await Press("general_heavy", 40);
        Check("Power shot", Dealt is >= 16f and <= 18f, $"{Dealt}");
        await Face(Vector3.Forward * 1.5f);
        await Tool(GeneralistKit.Tool.Snare);
        await Press("general_light", 60);
        Check("Snare roots", Foe.Rooted > 0f, $"{Foe.Rooted:0.0}");
        await Tool(GeneralistKit.Tool.Bolt);
        await WallRunAt("general_use", 8f);
        Check("Any tool in a wall run", Dealt > 4f && _wasRunning, $"{Dealt}, running {_wasRunning}");
    }

    private async Task StaffFighter()
    {
        await Face(Vector3.Forward * 2.2f);
        await Press("staff_sweep", 30); await Press("staff_sweep", 30);
        float two = Dealt;
        await Press("staff_sweep", 40);
        Check("Sweeps reach, the third hits harder", two is > 17f and < 23f && Dealt - two > 12f && _foe.GlobalPosition.Z < Open.Z - 2.7f, $"{two} then {Dealt - two}, now {Open.Z - _foe.GlobalPosition.Z:0.0} m off");
        await Face(Vector3.Forward * 2.1f);
        await Press("staff_smash", 45);
        Check("Overhead smash", Dealt > 18f, $"{Dealt}");
        await Face(Vector3.Forward * 2.1f);
        await Press("staff_low", 25);
        Check("Low sweep floors", Dealt > 4f && Foe.Floored > 0f, $"{Dealt}, floored {Foe.Floored:0.0}");
        await Face(Vector3.Back * 1.8f);
        await Press("staff_whirl", 30);
        Check("Whirl catches who is behind", Dealt > 9f, $"{Dealt}");

        await Face(Vector3.Forward * 1.1f, DummyMode.Attack);
        Hold("staff_block");
        await Until(() => Self.Health < Self.MaxHealth, 200);
        Check("Blocks", Self.Guarding && Self.Health > Self.MaxHealth - 5f, $"{Self.Health}");
        Free();

        // From a stand, a run, and again before landing
        async Task<(float Up, float Along)> Vault(string held, Func<Task> then = null)
        {
            await Face(Vector3.Forward * 25f, DummyMode.Idle);
            if (held != null) { Hold(held); await Frames(40); }
            Vector3 from = _player.GlobalPosition;
            float top = 0f;
            await Tap("staff_vault");
            for (int i = 0; i < 12; i++) { await Frames(1); top = Mathf.Max(top, _player.GlobalPosition.Y); }
            if (then != null) await then();
            for (int i = 0; i < 200 && !(_player.IsOnFloor() && _player.Velocity.Y <= 0f); i++) { await Frames(1); top = Mathf.Max(top, _player.GlobalPosition.Y); }
            float along = (_player.GlobalPosition - from).Length();
            Free();
            await Frames(50);
            return (top, along);
        }
        var still = await Vault(null);
        var run = await Vault("forward");
        Check("Vaults from a stand", still.Up is > 2.5f and < 3.5f && still.Along > 1f, $"{still}");
        Check("Further from a run", run.Up is > 2.5f and < 3.5f && run.Along > still.Along + 2f, $"{run}");
        Check("Lands on its feet", !Motor.IsFallen && Self.Health == Self.MaxHealth, $"health {Self.Health}");
        var twice = await Vault("forward", async () => { await Until(() => _player.Velocity.Y < -3f && _player.GlobalPosition.Y < 1.3f, 120); await Tap("staff_vault"); await Frames(12); });
        Check("Chains before it lands", twice.Along > run.Along * 1.7f && twice.Up is > 2.5f and < 5f, $"{twice} against {run}");
        await Face(Vector3.Forward * 3.2f);
        await Press("staff_vault", 40);
        float high = _player.GlobalPosition.Y;
        await Press("staff_smash", 60);
        Check("Drop smash out of a vault", high > 2f && Dealt > 18f && Foe.Floored > 0f, $"from {high:0.0} m, {Dealt}, floored {Foe.Floored:0.0}");
        await Face(Vector3.Forward * 5f);
        await Press("staff_vault", 25);
        await Press("staff_kick", 50);
        Check("Vault kick flies at them", Dealt > 10f, $"{Dealt}");

        // Out of parkour moves and into them
        async Task<string> From(string name, Func<bool> doing, float faster)
        {
            bool was = doing();
            await Tap("staff_vault");
            bool rose = await Until(() => _player.Velocity.Y > faster && !doing(), 30);
            return was && rose ? "" : $"{name}: doing it {was}, up at {_player.Velocity.Y:0.0}";
        }
        string wall = "";
        Vector3 off = Vector3.Zero;
        await WallRunAt("staff_vault", 30f, async () => { wall = await From("wall run", () => Motor.IsWallRunning, 5f); off = _player.Velocity; });
        Check("Vaults off a wall run", wall == "" && off.X < -3f && off.Z < -4f, $"{wall} {off}");

        await Away();
        await Place(Open);
        _player.Velocity = Vector3.Forward * 8f;
        Hold("forward"); Hold("sprint"); await Frames(20);
        await Tap("slide"); await Frames(12);
        string slide = await From("slide", () => Motor.IsSliding, 5f);
        Free();
        Check("Vaults out of a slide", slide == "", slide);
        await Frames(120);

        // The hands catch the top of a wall no jump reaches, and the staff goes on from there
        var tall = new CsgBox3D { Size = new(6f, 4.4f, 6f), Position = Open + new Vector3(0f, 2.2f, -6.5f), UseCollision = true };
        _scene.AddChild(tall);
        await Place(Open + Vector3.Forward * 0.5f);
        await Press("shared_lock", 5);
        Hold("forward"); await Frames(8);
        await Tap("staff_vault");
        bool caught = await Until(() => Motor.IsOnLedge || Motor.IsMantling || Motor.IsWallClimbing, 90);
        Check("A vault ends on the ledge", caught, $"{_player.GlobalPosition}");
        await Until(() => Motor.IsHanging, 60);
        Free(); await Frames(20);
        string ledge = await From("ledge", () => Motor.IsHanging, 4f);
        Hold("forward");
        bool top = await Until(() => _player.IsOnFloor() && _player.GlobalPosition.Y > 4.2f, 150);
        Free();
        Check("And over the top from it", ledge == "" && top, $"{ledge} at {_player.GlobalPosition}");
        tall.QueueFree();
    }

    private async Task Luchador()
    {
        await Face(Vector3.Forward * 1.2f);
        for (int i = 0; i < 3; i++) await Press("lucha_chop", 16);
        Check("Chop, chop, big chop", Dealt is >= 24f and <= 32f, $"{Dealt}");

        await Face(Vector3.Forward * 2.8f);
        await Press("lucha_rana", 100);
        Vector3 after = _foe.GlobalPosition - _player.GlobalPosition;
        Check("Hurricanrana throws them behind", Dealt > 15f && Foe.Floored > 0f && after.Z > 0.8f && Self.HeldBy == null && !Foe.Carried, $"{Dealt}, floored {Foe.Floored:0.0}, {after}");

        await Face(Vector3.Forward * 2.2f);
        Vector3 stood = _foe.GlobalPosition;
        await Press("lucha_dropkick", 60);
        Check("Dropkick sends them back", Dealt > 12f && _foe.GlobalPosition.DistanceTo(stood) > 1.5f, $"{Dealt}, {_foe.GlobalPosition.DistanceTo(stood):0.0} m");

        await Face(Vector3.Forward * 4f);
        await Press("lucha_dive", 60);
        Check("Plancha", Dealt > 12f && Foe.Floored > 0f, $"{Dealt}");
        await Face(Vector3.Forward * 3.5f);
        await Press("lucha_moonsault", 75);
        Check("Shooting star", Dealt > 18f && Foe.Floored > 0f, $"{Dealt}");

        // Back off the big wall, over whoever is behind
        await NewFoe(new Vector3(27f, 0.05f, 8f));
        await Place(new Vector3(30.8f, 0.05f, 8f), -Mathf.Pi / 2f);
        await Frames(10);
        await Press("shared_lock", 10);
        Check("Moonsault by a wall", Kit<LuchadorKit>().Label(PadSlot.LT) == "Moonsault", Kit<LuchadorKit>().Label(PadSlot.LT));
        await Press("lucha_moonsault", 80);
        Check("Moonsault off the wall", Dealt > 18f, $"{Dealt}, at {_player.GlobalPosition}");

        // Up off the wall, and down on them from there
        await NewFoe(new Vector3(27.5f, 0.05f, 8f));
        await Place(new Vector3(30.8f, 0.05f, 8f), -Mathf.Pi / 2f);
        await Frames(10);
        await Press("shared_lock", 10);
        await Tap("lucha_spring");
        await Until(() => _player.Velocity.Y > 1f, 10);
        await Until(() => _player.Velocity.Y < 1f, 60);
        float height = _player.GlobalPosition.Y;
        Check("Springs off the wall", height > 1.6f, $"{height:0.0} m up");
        Check("High up, the dive is a frog splash", Kit<LuchadorKit>().Label(PadSlot.RT) == "Frog splash", Kit<LuchadorKit>().Label(PadSlot.RT));
        await Press("lucha_dive", 70);
        Check("Frog splash from the spring", Dealt > 24f && Foe.Floored > 0f, $"{Dealt}");

        // Off a table, over to them
        var table = new CsgBox3D { Size = new Vector3(1.8f, 0.85f, 0.8f), UseCollision = true };
        AddChild(table);
        await Face(Vector3.Forward * 5.5f);
        table.GlobalPosition = Open + new Vector3(0f, 0.4f, -1f);
        await Frames(3);
        string board = Kit<LuchadorKit>().Label(PadSlot.LB);
        await Tap("lucha_spring");
        await Until(() => _player.Velocity.Y > 1f, 10);
        await Until(() => _player.Velocity.Y < 1f, 60);
        await Press("lucha_dive", 70);
        Check("Springs off a table and comes down on them", board == "Springboard" && Dealt > 15f, $"{board}, {Dealt}");
        await Face(Vector3.Forward * 4f);
        await Place(Open + new Vector3(0f, 0.85f, -1f));
        await Frames(5);
        await Press("lucha_moonsault", 90);
        Check("Shooting star off a table", Dealt > 18f, $"{Dealt}");
        table.QueueFree();

        // Down on them through a real one
        foreach (var (action, name) in new[] { ("lucha_dive", "Plancha"), ("lucha_moonsault", "Shooting star") })
        {
            await Face(Vector3.Forward * 3.5f, DummyMode.Idle);
            var oak = Prop.Spawn(_scene, PropKind.Table, Open + Vector3.Forward * 3.5f);
            await Frames(12);
            await Place(Open);
            _foe.GlobalPosition = Open + new Vector3(0f, 0.95f, -3.5f);
            await Frames(5);
            await Press(action, 90);
            Check($"{name} through a table", (!IsInstanceValid(oak) || oak.IsBroken) && Dealt > 15f, $"{Dealt}, {(IsInstanceValid(oak) ? oak.Health : 0f)} left of it");
            if (IsInstanceValid(oak)) oak.QueueFree();   // or the next dive and the slide run into it
            await Frames(2);
        }

        // The further down, the harder
        float low = Dealt;
        await NewFoe(new Vector3(-13f, 0.05f, -14f));
        await Place(new Vector3(-15.6f, 4.1f, -14f), -Mathf.Pi / 2f);
        await Frames(10);
        await Press("shared_lock", 5);
        await Tap("lucha_dive");
        await Until(() => Dealt > 0f, 120);
        await Frames(20);
        Check("Harder off a platform, and it doesn't hurt the diver", Dealt > 20f && Self.Health >= Self.MaxHealth, $"{Dealt} after {low}, own health {Self.Health}/{Self.MaxHealth}");

        await WallRunAt("lucha_dive", 4f);
        Check("Plancha out of a wall run", Dealt > 12f && _wasRunning, $"{Dealt}, running {_wasRunning}");
        await SlideAt("lucha_dive", 3f);
        await Frames(30);
        Check("Plancha out of a slide", Dealt > 12f && _wasRunning, $"{Dealt}, sliding {_wasRunning}");

        // Off a ledge, onto whoever waits below
        foreach (var (action, name) in new[] { ("lucha_dive", "Plancha off a ledge"), ("lucha_moonsault", "Moonsault off a ledge") })
        {
            await NewFoe(new Vector3(-2f, 0.05f, -17f));
            await Place(new Vector3(-2f, 0.1f, -20f));
            await Frames(10);
            Hold("forward");
            await Frames(2);
            await Tap("jump");
            bool hung = await Until(() => Motor.IsHanging, 90);
            Free();
            await Frames(10);
            await Press(action, 90);
            Check(name, hung && Dealt > 12f, $"{Dealt}, hung {hung}, at {_player.GlobalPosition}");
        }

        // Nobody there: down on the front, no hurt, and longer about it
        await Away();
        await Place(Open);
        Self.Restore();
        await Tap("lucha_dive");
        bool landed = await Until(() => Classes.Striker.Current?.Clip == "body_land", 90);
        await Frames(5);
        Check("A dive at nobody lands on the floor", landed && !Motor.IsRolling && Self.Health >= Self.MaxHealth && Classes.Striker.IsBusy, $"landed {landed}, health {Self.Health}");

        LuchaRules.Now.Damage = 2f;
        await Face(Vector3.Forward * 4f);
        await Press("lucha_dive", 60);
        float twice = Dealt;
        LuchaRules.Now = new() { FindTarget = false };
        await Face(new Vector3(2.5f, 0f, -3f));
        Classes.StandDown();
        await Place(Open);
        await Press("lucha_dive", 60);
        Check("The damage slider, and dives that don't look for anyone", twice > 28f && Dealt == 0f, $"{twice}, {Dealt}");
        LuchaRules.Now = new();
    }

    // --- helpers

    private bool _wasRunning;

    // Runs along the long wall and presses the button with a foe that far ahead
    private async Task Gunslinger()
    {
        var kit = Kit<GunslingerKit>();
        var guns = _player.Weapons;
        var slow = _player.SlowMotion;
        int Left() => guns.Ammo;

        await Face(Vector3.Forward * 6f);
        Check("The pistol comes out with the stance", guns.Current == ParkourWeapons.Weapon.Pistol, $"{guns.Current}");
        await Frames(20);
        await Press("gunslinger_shoot", 40);
        Check("Shoots", Dealt >= 30f && Left() == guns.MagazineSize - 1, $"{Dealt}, {Left()} left");

        await Face(Vector3.Forward * 6f);
        guns.Restock();
        await Press("gunslinger_fan", 60);
        Check("Fans six rounds", Left() == guns.MagazineSize - 6 && !kit.IsFanning, $"{Left()} left");
        await Press("gunslinger_reload", 10);
        Check("Reloads, magazine in hand", guns.IsReloading && Clip == "reload_mag", Clip);
        await Until(() => !guns.IsReloading, 200);
        Check("To the full", Left() == guns.MagazineSize, $"{Left()}");

        await Face(Vector3.Forward * 1.1f);
        await Press("gunslinger_whip", 30);
        Check("Pistol-whips", Dealt is >= 10f and <= 14f, $"{Dealt}");

        // Out of a slide
        await SlideAt("gunslinger_shoot", 3f);
        Check("Shoots from a slide", _wasRunning && Dealt >= 30f, $"{_wasRunning} {Dealt}");
        foreach (var (name, stick, back) in new[] { ("ahead", "forward", false), ("aside", "right", false), ("back", "backward", true) })
        {
            await Face(Vector3.Forward * 8f);
            guns.Restock();
            await Until(() => kit.Focus >= 1f, 700);
            Vector3 was = _player.GlobalPosition;
            Hold(stick);
            Hold("gunslinger_aim");
            await Frames(20);
            Check($"Aiming on foot leaves time alone ({name})", !slow.IsSlow, "");
            was = _player.GlobalPosition;
            await Tap("gunslinger_dive");
            bool off = await Until(() => Motor.IsDiving, 20);
            await Frames(8);
            Check($"Dives {name}, and time slows", off && slow.IsSlow && kit.IsSlowing && Motor.IsSupine == back, $"{off} {slow.IsSlow} on the back {Motor.IsSupine}");
            await Tap("gunslinger_shoot");
            await Frames(15);
            await Tap("gunslinger_shoot");
            bool stillUp = Motor.IsDiving;
            float high = _player.GlobalPosition.Y;
            await Until(() => !Motor.IsDiving, 300);
            await Frames(20);
            float far = (_player.GlobalPosition - was).Length();
            Check($"Hits from the dive ({name})", stillUp && Dealt >= 60f, $"{stillUp} {Dealt}, {high:0.00} up");
            Check($"Comes down lying, {far:0.0} m on ({name})", Motor.IsProne && !Motor.IsRagdolling && far is > 3f and < 8f, $"{far}");
            Check($"Time is back ({name})", !slow.IsSlow && kit.Focus < 1f, $"{kit.Focus:0.00}");
            Free();
            await Until(() => Engine.TimeScale > 0.99, 100);
        }

        // It runs out, and gives way to the player's own button
        await Face(Vector3.Forward * 8f);
        (GunslingerKit.FocusSeconds, float usual) = (0.4f, GunslingerKit.FocusSeconds);
        Hold("gunslinger_aim");
        await Tap("gunslinger_dive");
        await Until(() => slow.IsSlow, 20);
        await Until(() => !slow.IsSlow, 60);
        Check("Focus runs out in the air", Motor.IsDiving && !slow.IsSlow && kit.Focus < 0.05f, $"{Motor.IsDiving} {kit.Focus:0.00}");
        GunslingerKit.FocusSeconds = usual;
        Free();
        await Face(Vector3.Forward * 8f);
        slow.IsSlow = true;
        await Tap("gunslinger_dive");
        Hold("gunslinger_aim");
        await Until(() => Motor.IsDiving, 20);
        await Until(() => !Motor.IsDiving, 300);
        Check("Slow motion that was already on stays on", slow.IsSlow, "");
        slow.IsSlow = false;
        Free();
        await Frames(60);
        GunslingerKit.SlowsTime = false;
        await Face(Vector3.Forward * 8f);
        Hold("gunslinger_aim");
        await Tap("gunslinger_dive");
        await Until(() => Motor.IsDiving, 20);
        await Frames(5);
        Check("Switched off, a dive is at full speed", Motor.IsDiving && !slow.IsSlow, "");
        GunslingerKit.SlowsTime = true;
        Free();

        // Standing down puts everything back
        await Face(Vector3.Forward * 8f);
        Hold("gunslinger_aim");
        await Tap("gunslinger_dive");
        await Until(() => slow.IsSlow, 20);
        Classes.StandDown();
        await Frames(3);
        Check("Standing down lets go of time and the pistol", !slow.IsSlow && guns.Current == ParkourWeapons.Weapon.None, $"{slow.IsSlow} {guns.Current}");
        await Face(Vector3.Forward * 6f);
        Classes.StandDown();
        await Frames(3);
        Check("The pistol is holstered, not sheathed", Clip == "pistol_away", Clip);

        // Without a class: holding reload checks the magazine, in hand; the knife goes to the left hip
        _player.UseClass("");
        await Frames(5);
        guns.Draw(ParkourWeapons.Weapon.Pistol);
        Hold("reload");
        await Frames(40);
        Check("Holding reload checks the magazine", Clip == "mag_check", Clip);
        Free();
        guns.Draw(ParkourWeapons.Weapon.Knife);
        await Frames(3);
        guns.Draw(ParkourWeapons.Weapon.None);
        await Frames(3);
        Check("The knife is sheathed at the hip", Clip == "knife_away", Clip);

        Free();
    }

    private async Task WallRunAt(string action, float ahead, Func<Task> act = null)
    {
        await NewFoe(new Vector3(30.9f, 0.05f, 10f - ahead));
        Motor.Agility.Rating = Mathf.Max(Motor.Agility.Rating, 11);
        await Place(new Vector3(31.3f, 0.05f, 17f));
        await Frames(10);
        await Press("shared_lock", 5);
        await Place(new Vector3(31.3f, 1.5f, 14.5f));
        _player.Velocity = new Vector3(0f, 2f, -7f);
        Hold("forward");
        await Until(() => Motor.IsWallRunning, 40);
        await Until(() => _player.GlobalPosition.Z < 11.5f || !Motor.IsWallRunning, 60);
        _wasRunning = Motor.IsWallRunning;
        if (act != null) await act(); else await Tap(action);
        await Frames(60);
        Free();
    }

    private async Task SlideAt(string action, float ahead)
    {
        await NewFoe(Open + Vector3.Forward * (6f + ahead));
        await Place(Open);
        await Frames(10);
        await Press("shared_lock", 5);
        _player.Velocity = Vector3.Forward * 8f;
        Hold("forward");
        Hold("sprint");
        await Frames(20);
        await Tap(Classes.Kit.Actions.First(a => a.Slot == PadSlot.RB).Name);
        await Until(() => Motor.IsSliding, 10);
        await Until(() => _foe.GlobalPosition.DistanceTo(_player.GlobalPosition) < 2.6f || !Motor.IsSliding, 60);
        _wasRunning = Motor.IsSliding;
        await Press(action, 25);
        Free();
    }

    private async Task<CombatDummy> NewFoe(Vector3 at, DummyMode mode = DummyMode.Idle, float health = 100f)
    {
        await Away();
        _foe = new CombatDummy { Mode = mode, Position = at, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _scene.AddChild(_foe);
        Self.Restore();
        await Frames(3);
        return _foe;
    }

    private async Task Away()
    {
        Free();
        Classes.StandDown();
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
    }

    // A fresh foe ahead of a fresh player, locked on
    private async Task Face(Vector3 offset, DummyMode mode = DummyMode.Idle)
    {
        _player.Camera.AddPitch(-_player.Camera.Pitch);   // a fresh foe, looked at level: Ranger aims down, and a leg takes less
        await NewFoe(Open + offset, mode);
        await Place(Open);
        await Frames(10);
        await Press("shared_lock", 25);
    }

    private async Task Look(float pitch) { _player.Camera.AddPitch(pitch - _player.Camera.Pitch); await Frames(20); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private static void Hold(string action) => Mixed.Press(action);
    private static void Free() { foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Mixed.Release(a); }
    private async Task Press(string action, int then) { await Tap(action); await Beats(then); }
    // As many written frames as that: while a blow is under way they go by as slowly as it does
    private async Task Beats(int n) { for (float gone = 0f; gone < n; gone += Classes.Striker.InTempo(1f)) await Frames(1); }
    private async Task Tap(string action) { Mixed.Press(action); await Frames(1); Mixed.Release(action); }
    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }

    private async Task Place(Vector3 at, float yaw = 0f)
    {
        Free();
        _player.Rotation = new Vector3(0f, yaw, 0f);
        _player.GlobalPosition = at;
        _player.Velocity = Vector3.Zero;
        Motor.CancelAll();
        await Frames(1);
    }
}
