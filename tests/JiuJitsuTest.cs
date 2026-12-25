using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Headless test of the Jiu-Jitsu Fighter's locks and chokes, of limbs that hang limp once broken, and of crawling.
// Run: godot --headless --fixed-fps 60 --path . res://tests/jiu_jitsu_test.tscn -- --part=1   (1 to 4, or none for all)
public partial class JiuJitsuTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f), Near = Vector3.Forward * 1.1f;
    private const float Level = 0f, Head = 15f, Wrists = -20f, Ankles = -36f;

    private DemoPlayer _player;
    private Node3D _scene;
    private CombatDummy _foe;
    private JiuJitsuKit _kit;
    private int _failures;
    private (Submission What, BodyZone Limb)? _snapped;
    private Submission _finished;

    private ClassController Classes => _player.Classes;
    private Combatant Self => _player.Classes.Self;
    private Combatant Foe => _foe.Combatant;
    private Hold Hold => _kit.Hold;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        _player.Motor.ClumsyMovement = false;
        _player.Enemies = false;
        Wounds.Roll = () => 0.95f;      // nothing breaks or bleeds by chance
        Mixed.Use(_player, "Jiu-Jitsu Fighter");
        _kit = Classes.Kit.As<JiuJitsuKit>();
        Classes.EscapeTime = EscapeTime.Never;
        Hold.Snapped += (what, _, limb) => _snapped = (what, limb);
        Hold.Finished += (what, _) => _finished = what;
        int part = 0;
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--part=")) part = arg[7..].ToInt();
        try
        {
            if (part is 0 or 1) { await Standing(); await Letting(); }
            if (part is 0 or 2) { await Ground(); await Takedowns(); }
            if (part is 0 or 3) { await LimpArms(); await Crawls(); await Mends(); }
            if (part is 0 or 4) { await Switches(); await ThePlayer(); await Lifted(); }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // --- on the feet

    private async Task Standing()
    {
        await Grab(Wrists);
        string label = _kit.Label(PadSlot.RT);
        await Squeeze("bjj_submit", 130);
        Check("Arm twist breaks an arm", _snapped?.What == Submission.ArmTwist && Foe.Wounds.BrokenOf(Wounds.Arms) == 1 && Foe.LimpArms == 1, $"{label}, {_snapped}");
        Check("And they are on their feet, free and alive", Hold.Victim == null && Foe.IsAlive && Foe.Floored <= 0f && !Foe.Crawling, $"{Foe.Health:0} health");

        await Grab(Ankles, 50);
        await Squeeze("bjj_submit", 130);
        Check("Heel hook breaks a leg", _snapped?.What == Submission.HeelHook && Foe.Wounds.BrokenOf(Wounds.Legs) == 1, $"{_snapped}");
        Check("And ends on top, by their legs", Hold.Ground == GroundPosition.HalfGuard && Foe.IsAlive, $"{Hold.Ground}");

        await Grab(Head);
        await Squeeze("bjj_submit", 260);
        Check("Guillotine puts them out", _finished == Submission.Guillotine && !Foe.IsAlive && Hold.Victim == null, $"{_finished?.Name}");
        await Grab(Head);
        await Squeeze("bjj_neck", 120);
        Check("Neck twist ends it", _finished == Submission.StandingNeckTwist && !Foe.IsAlive, $"{_finished?.Name}");

        await Grab(Level);
        Check("No choke from the front", _kit.Label(PadSlot.RT) == "" && _kit.Why("bjj_submit") != "", _kit.Why("bjj_submit"));
        await Press("bjj_back", 40);
        await Squeeze("bjj_submit", 280);
        Check("Standing choke from behind", _finished == Submission.StandingChoke && !Foe.IsAlive, $"{_finished?.Name}");

        await Face(Vector3.Forward * 1.8f);
        await Squeeze("bjj_flying", 150);
        Check("Flying arm bar", _snapped?.What == Submission.ArmBar && Foe.Wounds.BrokenOf(Wounds.Arms) == 1 && Hold.Ground == GroundPosition.SideControl, $"{_snapped}, {Hold.Ground}");
    }

    private async Task Letting()
    {
        await Grab(Head);
        Mixed.Press("bjj_submit");
        await Frames(60);
        bool on = Hold.Locked == Submission.Guillotine && Hold.LockProgress > 0.1f;
        Mixed.Release("bjj_submit");
        await Frames(4);
        Check("Letting go of the button lets the choke off, and keeps the hold", on && Hold.Locked == null && Hold.Victim == Foe && Foe.IsAlive, $"on {on}, now {Hold.Locked?.Name ?? "nothing"}");

        Classes.EscapeTime = EscapeTime.Normal;
        await Grab(Head);
        float stamina = Self.Stamina;
        Mixed.Press("bjj_submit");
        await Frames(50);
        Check("It costs stamina", Self.Stamina < stamina - 3f, $"{stamina:0} to {Self.Stamina:0}");
        Self.Stamina = 0.5f;
        await Frames(10);
        Check("And comes off without any", Hold.Locked == null && Foe.IsAlive, $"{Self.Stamina:0}");
        Mixed.Release("bjj_submit");
        Classes.EscapeTime = EscapeTime.Never;
    }

    // --- on the floor

    private async Task Ground()
    {
        await Mounted(GroundPosition.FullMount);
        await Squeeze("bjj_submit", 130);
        var first = _snapped;
        Check("Arm bar from the mount", first?.What == Submission.ArmBar && Hold.Ground == GroundPosition.FullMount && Foe.IsAlive, $"{first}, {Hold.Ground}");
        await Squeeze("bjj_submit", 130);
        Check("Then the other arm", _snapped?.What == Submission.ArmBar && _snapped?.Limb != first?.Limb && Foe.LimpArms == 2, $"{_snapped}");
        await Press("bjj_submit", 4);
        Check("No third arm to break", Hold.Locked == null && _kit.Why("bjj_submit") != "", _kit.Why("bjj_submit"));
        await Press("bjj_down", 40);
        Check("Takes the back", Hold.Ground == GroundPosition.BackControl, $"{Hold.Ground}");
        await Squeeze("bjj_submit", 280);
        Check("Rear choke", _finished == Submission.RearChoke && !Foe.IsAlive, $"{_finished?.Name}");

        await Mounted(GroundPosition.FullMount);
        await Squeeze("bjj_neck", 130);
        Check("Neck twist from the mount", _finished == Submission.NeckTwist && !Foe.IsAlive, $"{_finished?.Name}");

        await Grab(Ankles, 50);
        await Press("bjj_throw", 40);
        Check("From the ankles into half guard", Hold.Ground == GroundPosition.HalfGuard, $"{Hold.Ground}");
        await Squeeze("bjj_submit", 140);
        await Squeeze("bjj_submit", 140);
        Check("Knee bars break both legs", Foe.Wounds.BrokenOf(Wounds.Legs) == 2 && _snapped?.What == Submission.KneeBar, $"{Foe.Wounds.Summary()}");
        await Press("bjj_back", 40);
        await Squeeze("bjj_submit", 130);
        Check("Shoulder lock from the side", _snapped?.What == Submission.ShoulderLock && Foe.LimpArms == 1, $"{Hold.Ground}, {_snapped}");
        Foe.Health = 100f;
        float before = Foe.Health;
        await Press("bjj_throw", 25);
        Check("Punches on the ground", Foe.Health < before, $"{before - Foe.Health:0} damage");
        await Press("bjj_drop", 20);
        Check("Stands up again", Hold.Victim == null && Hold.Ground == GroundPosition.None, "let go");
    }

    private async Task Takedowns()
    {
        await Grab(Level);
        await Press("bjj_throw", 90);
        Check("Hip throw into side control", Hold.Ground == GroundPosition.SideControl, $"{Hold.Ground}");
        await Grab(Head);
        await Press("bjj_down", 90);
        Check("Snapdown onto their back", Hold.Ground == GroundPosition.BackControl, $"{Hold.Ground}");
        await Face(Vector3.Forward * 1.8f);
        await Press("bjj_shoot", 110);
        Check("Double leg into full mount", Hold.Ground == GroundPosition.FullMount, $"{Hold.Ground}");
    }

    // --- what is broken hangs, and they come on all the same

    private async Task LimpArms()
    {
        await Face(Vector3.Forward * 1.4f, DummyMode.Attack);
        Foe.Wounds.Break(BodyZone.RightArm);
        await Frames(60);
        var limp = Limbs(_foe);
        var skeleton = limp.GetSkeleton();
        float shoulder = (skeleton.GlobalTransform * skeleton.GetBoneGlobalPose(Bone(skeleton, "RightArm")).Origin).Y;
        Check("A broken arm hangs down", Foe.Limp(BodyZone.RightArm) && limp.Tip(BodyZone.RightArm).Y < shoulder - 0.3f, $"hand {limp.Tip(BodyZone.RightArm).Y:0.00}, shoulder {shoulder:0.00}");
        float health = Self.Health;
        await Until(() => Self.Health < health, 400);
        Check("They still attack", Self.Health < health && Foe.IsAlive, $"{health - Self.Health:0} damage");
    }

    private async Task Crawls()
    {
        await Face(Vector3.Forward * 5f, DummyMode.Attack);
        float up = Foe.Height;
        Vector3 from = _foe.GlobalPosition;
        Foe.Wounds.Break(BodyZone.LeftLeg);
        await Frames(60);
        Check("On one broken leg they limp", !Foe.Crawling && Foe.Limping && !Foe.Limp(BodyZone.LeftLeg) && Foe.Height > up * 0.9f && Foe.Pace is > 0.6f and < 0.8f, $"pace {Foe.Pace:0.0}");
        Foe.Wounds.Break(BodyZone.RightLeg);
        await Frames(150);
        float health = Self.Health;
        Check("Two broken legs put them on the floor", Foe.Crawling && Foe.Height < up * 0.5f && Foe.IsAlive, $"height {up:0.0} to {Foe.Height:0.0}");
        await Until(() => Self.Health < health, 700);
        Check("They crawl to you", (_foe.GlobalPosition - from).Length() > 1.5f, $"{(_foe.GlobalPosition - from).Length():0.0} m");
        Check("And hurt you from down there", Self.Health < health, $"{health - Self.Health:0} damage");
        await Aim(_foe);
        await Press("bjj_grab", 40);
        Check("Someone crawling can be mounted", Hold.Victim == Foe && Hold.Ground == GroundPosition.BackControl, $"{Hold.Ground}");
        await Squeeze("bjj_submit", 280);
        Check("And choked", !Foe.IsAlive, $"{_finished?.Name}");
    }

    private async Task Mends()
    {
        await Face(Vector3.Forward * 6f);
        foreach (var leg in Wounds.Legs) Foe.Wounds.Break(leg);
        await Frames(150);
        bool crawled = Foe.Crawling;
        Foe.Restore();
        await Frames(120);
        Check("Mended, they stand", crawled && !Foe.Crawling && Foe.Height > 1.5f && !Foe.Limp(BodyZone.LeftLeg), $"height {Foe.Height:0.0}");
    }

    // --- the settings

    private async Task Switches()
    {
        await Face(Vector3.Forward * 6f);
        Foe.Wounds.Break(BodyZone.LeftLeg);
        await Frames(60);
        bool one = Foe.Crawling;
        Wounds.Rules.CrawlLegs = 1;
        one = !one && Foe.Crawling;
        Wounds.Rules.CrawlLegs = 2;
        Foe.Wounds.Break(BodyZone.RightLeg);
        await Frames(2);
        Check("One leg or both, as set", one && Foe.Crawling, $"one leg {one}, two {Foe.Crawling}");
        Wounds.Rules.Crawl = false;
        bool crawls = Foe.Crawling;
        Wounds.Rules.LimpLimbs = false;
        Check("Crawling and limp limbs turn off", !crawls && !Foe.Limp(BodyZone.LeftLeg), "both off");
        Wounds.Rules = new();

        Wounds.Enabled = false;
        await Grab(Wrists);
        await Squeeze("bjj_submit", 130);
        Check("Locks break limbs with body parts off too", _snapped != null && Foe.LimpArms == 1, $"{_snapped}");
        Wounds.Enabled = true;

        Wounds.Rules.LockTime = 0.25f;
        await Grab(Head);
        await Squeeze("bjj_submit", 55);
        Check("Chokes can be made quicker", !Foe.IsAlive, $"{_finished?.Name}");
        Wounds.Rules = new();
    }

    private async Task ThePlayer()
    {
        await Face(Vector3.Forward * 6f);
        foreach (var leg in Wounds.Legs) Self.Wounds.Break(leg);
        await Frames(30);
        Check("The player stays up, as it comes", !Self.Crawling && !Self.Limp(BodyZone.LeftLeg) && !_player.Motor.IsProne, "off for the player");
        Wounds.Rules.PlayerToo = true;
        await Frames(60);
        Check("Or crawls too, when that is on", Self.Crawling && Self.Limp(BodyZone.LeftLeg) && _player.Motor.IsProne, $"prone {_player.Motor.IsProne}");
        Self.Restore();
        await Frames(60);
        Classes.StandDown();
        await Press("jump", 60);      // mended, it still lies there until told to get up
        var bottle = Bottle();
        bool taken = _player.PropHands.Take(bottle);
        Self.Wounds.Break(BodyZone.LeftArm);
        await Frames(5);
        Check("A broken arm drops what it carried", taken && _player.PropHands.Held == null && _player.PropHands.Nearest(99f) == null, $"taken {taken}");
        Self.Restore();
        await Frames(60);
        Classes.ToggleSword();
        await Frames(20);
        bool drawn = Classes.Sword.Drawn;
        Self.Wounds.Break(BodyZone.RightArm);
        await Frames(5);
        Check("A broken sword arm puts the sword away", drawn && !Classes.Sword.Drawn, $"drawn {drawn}, then {Classes.Sword.Drawn}");
        Wounds.Rules = new();
        Self.Restore();
        await Frames(60);
    }

    private Prop Bottle() => GetTree().GetNodesInGroup(Prop.Group).OfType<Prop>().First(p => p.CanLift && !p.Kind.Heavy);

    // Each lock needs nothing of the class: only a hold of the right kind
    private async Task Lifted()
    {
        await Grab(Head);
        foreach (var one in Submission.All)
        {
            bool fits = one.Fits(Hold);
            Check($"{one.Name} {(fits ? "goes" : "doesn't go")} on by the head", fits == (Hold.WhyNoLock(one) == "") && fits == (one == Submission.Guillotine || one == Submission.StandingNeckTwist), fits ? "fits" : Hold.WhyNoLock(one));
        }
        bool on = Hold.Lock(Submission.Guillotine);
        Check("Put on without the class's say", on && Hold.Locked == Submission.Guillotine, $"{Hold.Locked?.Name}");
    }

    // --- helpers

    private static LimpLimbs Limbs(Node of) => of.FindChildren("*", "", true, false).OfType<LimpLimbs>().First();
    private static int Bone(Skeleton3D sk, string ending) { for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(ending)) return i; return 0; }

    private void Look(float degrees) { _player.Camera.ResetPitch(); _player.Camera.AddPitch(Mathf.DegToRad(degrees)); }

    private async Task Aim(Node3D at)
    {
        Vector3 to = (at.GlobalPosition - _player.GlobalPosition) with { Y = 0f };
        _player.GlobalPosition = at.GlobalPosition - to.Normalized() * 1.2f;
        _player.LookAt(at.GlobalPosition with { Y = _player.GlobalPosition.Y });
        Classes.Engage(null);
        await Frames(6);
    }

    private async Task Mounted(GroundPosition place)
    {
        await Face(Vector3.Forward * 1.8f);
        await Press("bjj_shoot", 110);
        if (Hold.Ground != place) Check("Mounted", false, $"{Hold.Ground}");
        Foe.Health = 100f;
    }

    private async Task Grab(float pitch, int settle = 25)
    {
        await Face(Near);
        Look(pitch);
        await Press("bjj_grab", settle);
        Look(Level);
        Foe.Health = 100f;
    }

    // Holds the button until something gives
    private async Task Squeeze(string action, int most)
    {
        (_snapped, _finished) = (null, null);
        Mixed.Press(action);
        await Until(() => _snapped != null || _finished != null, most);
        Mixed.Release(action);
        await Frames(20);
    }

    private async Task Press(string action, int then) { Mixed.Press(action); await Frames(1); Mixed.Release(action); await Frames(then); }

    private async Task Face(Vector3 offset, DummyMode mode = DummyMode.Idle)
    {
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        Classes.StandDown();
        foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a);
        (_player.Rotation, _player.GlobalPosition, _player.Velocity) = (Vector3.Zero, Open, Vector3.Zero);
        _player.Motor.CancelAll();
        Look(Level);
        await Frames(1);
        Self.Restore();
        _scene.AddChild(_foe = new CombatDummy { Mode = mode, Position = Open + offset, Rotation = new Vector3(0f, Mathf.Pi, 0f) });
        await Frames(10);
        await Press("shared_lock", 25);
    }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private async Task<bool> Until(Func<bool> done, int frames)
    {
        for (int i = 0; i < frames && !done(); i++) await Frames(1);
        return done();
    }
}
