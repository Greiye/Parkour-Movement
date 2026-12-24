using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Headless test of the Grappler's holds: which part is grabbed, what each one leads to, the fight on the floor, and moves at a run.
// Run: godot --headless --fixed-fps 60 --path . res://tests/grappling_test.tscn -- --part=1   (1 to 6, or none for all)
public partial class GrapplingTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f), Near = Vector3.Forward * 1.1f;
    private const float Level = 0f, Head = 15f, Wrists = -20f, Ankles = -36f;

    private DemoPlayer _player;
    private Node3D _scene;
    private CombatDummy _foe;
    private GrapplerKit _kit;
    private Landing? _landing;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private Combatant Self => _player.Classes.Self;
    private Hold Hold => _kit.Hold;
    private float Dealt => _foe.Combatant.MaxHealth - _foe.Combatant.Health;

    public override async void _Ready()
    {
        _scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_scene);
        _player = _scene.GetNode<DemoPlayer>("Player");
        await Frames(2);
        _player.UseFamiliarity = false;
        _player.Motor.ClumsyMovement = false;
        _player.Enemies = false;
        Wounds.Roll = () => 0.95f; // nothing bleeds, so damage is to the point
        _player.UseClass("Grappler");
        _kit = (GrapplerKit)Classes.Kit;
        Hold.Landed += how => _landing = how;
        int part = 0;
        foreach (var arg in OS.GetCmdlineUserArgs()) if (arg.StartsWith("--part=")) part = arg[7..].ToInt();
        try
        {
            if (part is 0 or 1) { await Parts(); await Torso(); await HeadMoves(); }
            if (part is 0 or 2) { await WristMoves(); await AnkleMoves(); }
            if (part is 0 or 3) { await OnTheGround(); await Escapes(); }
            if (part is 0 or 4) { await OnTheMove(); await Minds(); }
            if (part is 0 or 5) { await Lights(); await Jerks(); await Bumps(); }
            if (part is 0 or 6) { await Walls(); await Edges(); await Faces(); await Shields(); await Bombs(); }
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Parts()
    {
        Check("Aim picks the part", GrapplerKit.PartAt(Mathf.DegToRad(Head)) == BodyPart.Head && GrapplerKit.PartAt(0f) == BodyPart.Torso && GrapplerKit.PartAt(Mathf.DegToRad(Wrists)) == BodyPart.Wrists
            && GrapplerKit.PartAt(Mathf.DegToRad(Ankles)) == BodyPart.Ankles, "head, torso, wrists, ankles from the top down");
        foreach (var (pitch, part) in new[] { (Head, BodyPart.Head), (Level, BodyPart.Torso), (Wrists, BodyPart.Wrists), (Ankles, BodyPart.Ankles) })
        {
            await Face(Near);
            Look(pitch);
            await Frames(2);
            string label = _kit.Label(PadSlot.B);
            await Press("grap_grab", 45);
            Check($"Grabs the {part.ToString().ToLower()}", Hold.Victim == _foe.Combatant && Hold.Part == part && label == $"Grab: {part.ToString().ToLower()}", $"{label}, holds the {(Hold.Victim == null ? "air" : Hold.Part)}");
        }
    }

    private async Task Torso()
    {
        await Grab(Level);
        await Press("grap_shoulder", 60);
        Check("Spinebuster", Dealt == 20f && _landing == Landing.Slam && _foe.Combatant.Floored > 0f && Hold.Victim == null, $"{Dealt:0} damage, {_landing}");

        await Grab(Level, 0f);
        string label = _kit.Label(PadSlot.RB);
        bool behind = Hold.Behind;
        await Press("grap_suplex", 60);
        Check("Belly-to-back throw from behind", behind && label == "Belly-to-back throw" && Dealt == 28f && _landing == Landing.Suplex, $"{label}, {Dealt:0} damage");

        await Grab(Level);
        _foe.Combatant.Weight = 2.4f;
        string heavy = _kit.Label(PadSlot.RT);
        await Press("grap_lift", 10);
        bool stuck = Hold.Move == HoldMove.Front;
        Self.Stats.Strength = 12;
        await Press("grap_lift", 45);
        Check("Strength decides who can be lifted", heavy == "Too heavy to lift" && stuck && Hold.IsLifted, "2.4 weight needs more than 8 strength");
        Self.Stats.Strength = 8;
    }

    private async Task HeadMoves()
    {
        await Grab(Head);
        await Press("grap_throw", 20);
        Check("Headbutt keeps the hold", Dealt == 9f && Hold.Part == BodyPart.Head && Hold.Victim != null, $"{Dealt:0} damage");

        await Grab(Head);
        (Self.Stamina, _foe.Combatant.Stamina) = (10f, 100f);
        Input.ActionPress("grap_guard_pin");
        await Frames(60);
        Check("Clinch out of a headlock", Hold.Clinching && Self.Stamina > 45f && _foe.Combatant.Stamina < 90f, $"own {Self.Stamina:0}, theirs {_foe.Combatant.Stamina:0}");
        Input.ActionRelease("grap_guard_pin");
        await Frames(3);
        Check("Back to the headlock", !Hold.Clinching && Hold.Victim != null, _foe.Combatant.HeldClip);

        await Grab(Head);
        await Press("grap_slam", 40);
        Check("Snapdown puts them on their face", Dealt == 18f && _foe.Combatant.FaceDown && _foe.Combatant.Floored > 0f, $"{Dealt:0} damage");
        await Frames(130);
        Check("Gets up off the front", _foe.Current is "fall_front" or "idle" && _foe.Combatant.Floored <= 0f, _foe.Current);

        await Grab(Head);
        await Press("grap_suplex", 55);
        Check("Headlock takeover", Dealt == 20f && _landing == Landing.Slam, $"{Dealt:0} damage");

        var wall = await Wall(2.4f);
        await Grab(Head);
        await Press("grap_lift", 45);
        Check("Rams them into a wall", Dealt == 20f && _landing == Landing.Splat, $"{Dealt:0} damage, {_landing}");
        wall.QueueFree();

        await Grab(Head);
        Vector3 from = _player.GlobalPosition;
        await Press("grap_lift", 45);
        Check("Ramming nothing keeps the hold", Dealt == 0f && Hold.Victim != null && from.DistanceTo(_player.GlobalPosition) > 1.5f, $"ran {from.DistanceTo(_player.GlobalPosition):0.0} m");
    }

    private async Task WristMoves()
    {
        await Grab(Wrists, mode: DummyMode.Knife);
        bool armed = _foe.Combatant.Armed;
        string label = _kit.Label(PadSlot.LB);
        await Press("grap_shoulder", 5);
        Check("Takes the weapon and holds on", armed && label == "Take the weapon" && !_foe.Combatant.Armed && Hold.Victim != null, label);
        Check("And it is the player's now", _player.Weapons.Items.Exists(w => w.Taken) && _foe.Combatant.Holding == null, $"{_player.Weapons.Items.Count} carried");
        _player.Weapons.DropTaken();

        await Grab(Wrists);
        await Press("grap_slam", 25);
        Check("Arm drag ends at their back", Hold is { Behind: true, Part: BodyPart.Torso, Victim: not null } && _kit.Label(PadSlot.RB) == "Belly-to-back throw", _kit.Label(PadSlot.RB));

        await Grab(Wrists);
        var other = Fighter(Open + Vector3.Forward * 4f, Mathf.Pi);
        await Frames(3);
        await Press("grap_throw", 50);
        Check("Whips them into someone else", _landing == Landing.Crash && Dealt >= 9f && other.Combatant.Health < 100f, $"{Dealt:0} and {100f - other.Combatant.Health:0} damage");
        other.QueueFree();

        var wall = await Wall(5f);
        await Grab(Wrists);
        await Press("grap_throw", 50);
        Check("Whips them into a wall", _landing == Landing.Splat && Dealt >= 16f, $"{Dealt:0} damage");
        wall.QueueFree();
    }

    private async Task AnkleMoves()
    {
        await Grab(Ankles, settle: 50);
        Check("Ankle pick puts them down", Hold.Part == BodyPart.Ankles && !Hold.IsBusy && Hold.Victim != null && _foe.Combatant.HeldPoseWeight > 0.9f, $"held {Hold.HeldFor:0.0} s");
        Vector3 from = _foe.GlobalPosition;
        Input.ActionPress("backward");
        await Frames(50);
        Input.ActionRelease("backward");
        Check("Drags them along the floor", _foe.GlobalPosition.DistanceTo(from) > 0.7f && Hold.Victim != null, $"{_foe.GlobalPosition.DistanceTo(from):0.0} m");

        await Grab(Ankles, settle: 50);
        var near = Fighter(Open + Vector3.Right * 1.9f, Mathf.Pi);
        await Frames(3);
        await Press("grap_throw", 75);
        bool swinging = Hold.Move == HoldMove.Swing;
        float hurt = 100f - near.Combatant.Health;
        Check("Giant swing hits whoever stands near", swinging && hurt >= 8f && Dealt > 0f, $"{hurt:0} damage to them, {Dealt:0} to the one swung");
        near.QueueFree();
        await Frames(2);
        await Press("grap_throw", 80);
        float flew = _foe.GlobalPosition.DistanceTo(_player.GlobalPosition);
        Check("Lets go and they fly", Hold.Victim == null && flew > 6f, $"{flew:0.0} m");

        var wall = await Wall(1.6f);
        await Grab(Ankles, settle: 50);
        if (Hold.Victim != null) await Press("grap_throw", 90);
        Check("A wall in the way ends the swing", _landing == Landing.Splat && Hold.Victim == null, $"{Dealt:0} damage");
        wall.QueueFree();
    }

    private async Task OnTheGround()
    {
        Classes.EscapeTime = EscapeTime.Never;
        await Grab(Level);
        Input.ActionPress("grap_shoulder");
        await Frames(75);
        Input.ActionRelease("grap_shoulder");
        Check("Holding the button follows them down", Hold.Ground == GroundPosition.HalfGuard && Hold.Victim != null && Dealt == 20f, $"{Hold.Ground}");
        await Press("grap_throw", 25);
        float half = Dealt - 20f;
        await Press("grap_suplex", 35);
        var side = Hold.Ground;
        await Press("grap_suplex", 35);
        var full = Hold.Ground;
        float before = Dealt;
        await Press("grap_throw", 25);
        float mounted = Dealt - before;
        Check("Passes to side control and full mount", side == GroundPosition.SideControl && full == GroundPosition.FullMount, $"{side}, {full}");
        Check("Punches hurt more from full mount", half == 5f && mounted == 10f, $"{half:0} and {mounted:0}");
        await Press("grap_slam", 55);
        Check("Elbow hurts most", Dealt - before - mounted == 22f, $"{Dealt - before - mounted:0}");
        await Press("grap_lift", 40);
        Check("Takes the back", Hold.Ground == GroundPosition.BackControl, $"{Hold.Ground}");
        float gap = ((_foe.GlobalPosition - _player.GlobalPosition) with { Y = 0f }).Length();
        await Press("grap_shoulder", 10);
        Check("Pulls them up from behind", Hold is { Ground: GroundPosition.None, Behind: true, Victim: not null } && gap < 1.2f, $"{gap:0.0} m from their feet");

        await Face(Near);
        (_foe.Combatant.Floored, _foe.Combatant.Stunned) = (3f, 3f);
        await Frames(3);
        string label = _kit.Label(PadSlot.B);
        await Press("grap_grab", 40);
        Check("Mounts someone who is down", label == "Mount" && Hold.Ground != GroundPosition.None, $"{label}, {Hold.Ground}");
        await Press("grap_drop", 5);
        Check("Stands up off them", Hold.Victim == null && _foe.Combatant.Floored > 0f && _player.IsOnFloor(), "let go");
        await Frames(60);
        Check("Free to go afterwards", Classes.CanAct && !Classes.BlocksJump, "can act");
        Classes.EscapeTime = EscapeTime.Normal;
    }

    private async Task Escapes()
    {
        async Task<float> Lasts(EscapeTime time, int strength = 8)
        {
            Classes.EscapeTime = time;
            Self.Stats.Strength = strength;
            await Grab(Level);
            int frames = 0;
            while (Hold.Victim != null && frames < 720) { await Frames(1); frames++; }
            Self.Stats.Strength = 8;
            Classes.EscapeTime = EscapeTime.Normal;
            return frames / 60f;
        }
        float never = await Lasts(EscapeTime.Never), slow = await Lasts(EscapeTime.Slow), normal = await Lasts(EscapeTime.Normal), fast = await Lasts(EscapeTime.Fast), strong = await Lasts(EscapeTime.Normal, 14);
        Check("Escape time setting", never >= 12f && slow > normal + 1f && normal > fast + 1f, $"never {never:0.0}+, slow {slow:0.0}, normal {normal:0.0}, fast {fast:0.0} s");
        Check("Strength holds on for longer", strong > normal + 0.8f, $"{strong:0.0} s against {normal:0.0}");

        await Mounted(GroundPosition.FullMount);
        var seen = Hold.Ground;
        bool bucked = await Until(() => Hold.Ground == GroundPosition.HalfGuard, 600);
        bool lost = await Until(() => Hold.Victim == null, 600);
        Check("They buck to half guard, then get out", seen == GroundPosition.FullMount && bucked && lost, "in that order");

        Classes.EscapeTime = EscapeTime.Never;
        await Mounted(GroundPosition.FullMount);
        Input.ActionPress("grap_guard_pin");
        await Frames(720);
        Input.ActionRelease("grap_guard_pin");
        Check("Never means never on the floor too", Hold.Ground == GroundPosition.FullMount && Self.Stamina > 50f, $"{Hold.Ground} after 12 s, stamina {Self.Stamina:0}");
        Classes.EscapeTime = EscapeTime.Normal;
    }

    private async Task OnTheMove()
    {
        async Task Run(string action, int then)
        {
            await Face(Vector3.Forward * 6.5f);
            _landing = null;
            Input.ActionPress("forward");
            Input.ActionPress("sprint");
            await Until(() => _player.GlobalPosition.DistanceTo(_foe.GlobalPosition) < 2.3f, 120);
            Label = _kit.Label(action == "grap_palm" ? PadSlot.X : action == "grap_grab" ? PadSlot.B : PadSlot.Y);
            await Press(action, 8);
            Input.ActionRelease("forward");
            Input.ActionRelease("sprint");
            await Frames(then);
        }
        await Run("grap_palm", 20);
        Check("Clothesline at a run", Label == "Clothesline" && Dealt == 14f && _foe.Combatant.Floored > 0f, $"{Label}, {Dealt:0} damage");
        await Run("grap_charge", 30);
        Check("Dropkick at a run", Label == "Dropkick" && Dealt == 18f && _foe.Combatant.Floored > 0f, $"{Label}, {Dealt:0} damage");
        await Run("grap_grab", 45);
        Check("Running tackle ends in full mount", Label == "Running tackle" && Hold.Ground == GroundPosition.FullMount && Dealt == 18f, $"{Label}, {Hold.Ground}, {Dealt:0} damage");

        await Face(Vector3.Forward * 1.3f);
        Input.ActionPress("right");
        await Press("grap_dodge", 5);
        Input.ActionRelease("right");
        await Until(() => Classes.CanAct, 90);
        string label = _kit.Label(PadSlot.B);
        Vector3 to = _foe.GlobalPosition - _player.GlobalPosition;
        _foe.GlobalPosition = _player.GlobalPosition + to.Normalized() * 1.1f;
        await Press("grap_grab", 60);
        Check("Rock Bottom off a dodge", label == "Rock Bottom" && Dealt == 26f && _foe.Combatant.Floored > 0f, $"{label}, {Dealt:0} damage");

        await Face(Vector3.Forward * 2f);
        _foe.Combatant.Floored = 5f;
        _player.GlobalPosition = Open + Vector3.Up * 4f;
        await Frames(4);
        label = _kit.Label(PadSlot.Y);
        await Press("grap_charge", 90);
        Check("Flying elbow from a height", label == "Flying elbow" && Dealt >= 30f, $"{label}, {Dealt:0} damage");
    }

    private string Label;

    private async Task Minds()
    {
        await Face(Vector3.Forward * 3f);
        await Press("grap_taunt", 5);
        Check("Taunt throws them off balance", _foe.Combatant.Exposed > 0f && _foe.Combatant.Yielded <= 0f, $"{_foe.Combatant.Exposed:0.0} s");
        await Face(Vector3.Forward * 3f);
        _foe.Combatant.Health = 12f;
        await Frames(400);
        await Press("grap_taunt", 10);
        Check("The beaten give up", _foe.Combatant.Yielded > 0f && _foe.Current == "yield", _foe.Current);
        Self.Stats.Charisma = 1;
        _foe.Combatant.Yielded = 0f;
        await Frames(400);
        await Press("grap_taunt", 10);
        Check("Not to someone without charisma", _foe.Combatant.Yielded <= 0f, "keeps fighting");
        Self.Stats.Charisma = 8;

        async Task<bool> Warned(int wisdom, string word)
        {
            Self.Stats.Wisdom = wisdom;
            await Grab(Level);
            bool said = false;
            while (Hold.Victim != null) { said |= _kit.Status.Contains(word); await Frames(1); }
            Self.Stats.Wisdom = 8;
            return said;
        }
        Check("Wisdom feels an escape coming", await Warned(15, "GETTING LOOSE") && !await Warned(1, "GETTING LOOSE"), "at 15, not at 1");
        await Face(Near, mode: DummyMode.Attack);
        bool blow = await Until(() => _kit.Status.Contains("BLOW COMING"), 200);
        Check("Wisdom feels a blow coming", blow, "before it lands");
    }

    // --- helpers

    private async Task Lights()
    {
        var glow = _player.FindChildren("*", "Node", true, false).OfType<GrabGlow>().First();
        // The middle of what is lit, against the bone that part hangs from
        string Lit()
        {
            var heights = new List<float>();
            foreach (var lit in _foe.FindChildren("*Lit", "MeshInstance3D", true, false).OfType<MeshInstance3D>().Where(m => !m.IsQueuedForDeletion()))
            {
                var at = lit.Mesh.SurfaceGetArrays(0);
                var points = at[(int)Mesh.ArrayType.Vertex].AsVector3Array();
                // The skinned piece as it was modelled, in centimetres of a 2.79 m figure; the rigid ones where they are
                heights.AddRange(at[(int)Mesh.ArrayType.Index].AsInt32Array().Select(i => lit.Skin != null ? points[i].Y * 100f / 2.79f : ((lit.GlobalTransform * points[i]).Y - _foe.GlobalPosition.Y) / 1.8f));
            }
            if (heights.Count == 0) return "";
            float middle = heights.Average();
            return $"{middle:0.00}";
        }
        foreach (var (pitch, part, low, high) in new[] { (Level, BodyPart.Torso, 0.5f, 0.75f), (Head, BodyPart.Head, 0.87f, 1f), (Wrists, BodyPart.Wrists, 0.5f, 0.7f), (Ankles, BodyPart.Ankles, 0f, 0.25f) })
        {
            await Face(Near);
            Look(pitch);
            await Frames(3);
            string lit = Lit();
            var aimed = glow.Lit?.Part;
            await Press("grap_grab", 40);
            Check($"Lights up the {part.ToString().ToLower()}, and that is what is grabbed", aimed == part && float.TryParse(lit, out float middle) && middle > low && middle < high && Hold.Victim == _foe.Combatant && Hold.Part == part, $"{aimed} lit, {lit} of the way up");
            Check("Dark once they are held", Lit() == "", $"{Hold.Part}");
        }
        // Lit exactly where a grab closes on someone, out to beyond arm's reach
        int wrong = 0;
        string edge = "";
        for (float far = 1.2f; far < 2.2f; far += 0.1f)
        {
            await Face(Vector3.Forward * far);
            bool lit = glow.Lit != null;
            await Press("grap_grab", 15);
            if (lit != (Hold.Victim != null)) wrong++;
            edge += lit ? "+" : "-";
        }
        Check("Lit only while a grab would connect", wrong == 0 && edge.Contains('+') && edge.Contains('-'), $"{edge} from 1.2 to 2.1 m, {wrong} wrong");
        await Face(Vector3.Forward * 1.3f);
        bool near = glow.Lit != null;
        _foe.Combatant.Invulnerable = 1f;
        await Frames(3);
        Check("Dark for someone who can't be touched", near && glow.Lit == null, near ? "was lit" : "out of reach");
    }

    private async Task Flick(string way, int over = 2, int held = 6)
    {
        for (int i = 1; i <= over; i++) { Input.ActionPress(way, (float)i / over); await Frames(1); }
        await Frames(held);
        Input.ActionRelease(way);
    }

    // How far to the right of where they started they get, at most
    private async Task<float> Swung(Func<Task> how, int frames = 40)
    {
        float from = _foe.GlobalPosition.X, most = 0f;
        _ = how();
        for (int i = 0; i < frames; i++) { await Frames(1); if (Mathf.Abs(_foe.GlobalPosition.X - from) > Mathf.Abs(most)) most = _foe.GlobalPosition.X - from; }
        return most;
    }

    private async Task Jerks()
    {
        await Grab(Level);
        float yaw = _player.Rotation.Y;
        float right = await Swung(() => Flick("look_right"));
        float turned = Mathf.Abs(Mathf.AngleDifference(yaw, _player.Rotation.Y));
        Check("A flick yanks them that way", right > 1f && Hold.Victim != null && turned < 0.1f, $"{right:0.00} m right, camera turned {Mathf.RadToDeg(turned):0} deg");
        await Frames(30);
        Vector3 off = _foe.GlobalPosition - _player.GlobalPosition;
        Check("And back in front of the holder after", off.Normalized().Dot(Self.Facing) > 0.97f, $"{off.Length():0.00} m away");
        float left = await Swung(() => Flick("look_left"));
        Check("The other way too", left < -1f, $"{left:0.00} m");

        await Grab(Level);
        yaw = _player.Rotation.Y;
        float slow = await Swung(() => Flick("look_right", 25, 20), 50);
        Check("Pushed slowly it turns the camera", Mathf.Abs(Mathf.AngleDifference(yaw, _player.Rotation.Y)) > 0.5f && Self.Stamina > 99f, $"turned {Mathf.RadToDeg(Mathf.Abs(Mathf.AngleDifference(yaw, _player.Rotation.Y))):0} deg, stamina {Self.Stamina:0}");

        await Grab(Level);
        _foe.Combatant.Weight = 2f;
        float heavy = await Swung(() => Flick("look_right"));
        await Grab(Level);
        Self.Stats.Strength = 16;
        float strong = await Swung(() => Flick("look_right"));
        Self.Stats.Strength = 8;
        Check("Weight and strength decide how far", heavy < right * 0.75f && strong > right * 1.1f, $"heavy {heavy:0.00}, normal {right:0.00}, strong {strong:0.00} m");

        await Grab(Level);
        Input.MouseMode = Input.MouseModeEnum.Captured;
        yaw = _player.Rotation.Y;
        Input.ActionPress("grap_jerk");
        bool heard = _player.Classes.TakesLook;
        float mouse = await Swung(async () => { for (int i = 0; i < 4; i++) { _player.Classes.Kit.Swept(new Vector2(20f, 0f)); await Frames(1); } });
        Input.ActionRelease("grap_jerk");
        Check("The mouse does it with its middle button held", heard && mouse > 1f, $"{mouse:0.00} m");

        foreach (var (pitch, part) in new[] { (Head, "head"), (Wrists, "wrists"), (Ankles, "ankles") })
        {
            await Grab(pitch, settle: pitch == Ankles ? 45 : 25);
            float by = await Swung(() => Flick("look_right"));
            Check($"Yanked by the {part}", by > 0.8f && Hold.Victim != null, $"{by:0.00} m");
        }

        // Dragged along they trail, and come to rest again
        await Grab(Level);
        Vector3 start = _foe.GlobalPosition;
        Input.ActionPress("right");
        await Frames(45);
        float trail = (_foe.GlobalPosition - _player.GlobalPosition).X, lean = _foe.Combatant.Lean.X;
        Input.ActionRelease("right");
        await Frames(45);
        Check("Dragged with the left stick, trailing behind", trail < -0.1f && lean > 0.03f && _foe.GlobalPosition.X - start.X > 0.8f, $"{_foe.GlobalPosition.X - start.X:0.00} m, {-trail:0.00} m behind, tipped {Mathf.RadToDeg(lean):0} deg");
        Check("Upright again once still", _foe.Combatant.Lean.Length() < 0.03f, $"{Mathf.RadToDeg(_foe.Combatant.Lean.Length()):0.0} deg");
        await Press("grap_drop", 20);
        Check("Let go of, they stand straight", Hold.Victim == null && _foe.Combatant.Lean.Length() < 0.02f, "");
    }

    private async Task Bumps()
    {
        var wall = new CsgBox3D { Size = new Vector3(0.4f, 3f, 6f), UseCollision = true };
        _scene.AddChild(wall);
        wall.GlobalPosition = Open + new Vector3(1.6f, 1.5f, -1f);
        await Grab(Level);
        float poise = _foe.Combatant.Poise;
        await Swung(() => Flick("look_right"));
        Check("Yanked into a wall it hurts and unbalances them, and the hold stays", Dealt is > 5f and < 25f && _landing == Landing.Splat && _foe.Combatant.Poise < poise - 15f && Hold.Victim != null, $"{Dealt:0} damage, poise {poise:0} to {_foe.Combatant.Poise:0}, {_landing}");
        float once = Dealt;
        await Frames(60);
        Check("Once for each yank", Dealt == once, $"{Dealt:0}");
        _foe.Combatant.Health = 3f;
        await Flick("look_right");
        await Frames(40);
        Check("It can finish them", !_foe.Combatant.IsAlive && Hold.Victim == null, $"{_foe.Combatant.Health:0} health");
        wall.QueueFree();

        await Grab(Level);
        var other = Fighter(_player.GlobalPosition + new Vector3(1.7f, 0f, -0.2f), 0f);
        await Frames(5);
        await Swung(() => Flick("look_right"));
        Check("Yanked into someone, both are hurt", Dealt > 3f && other.Combatant.Health < 100f && _landing == Landing.Crash, $"{Dealt:0} and {100f - other.Combatant.Health:0} damage");
        other.QueueFree();

        await Grab(Level);
        var crate = new RigidBody3D { Mass = 20f };
        crate.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = Vector3.One * 1.2f } });
        _scene.AddChild(crate);
        crate.GlobalPosition = _player.GlobalPosition + new Vector3(1.9f, 0.62f, -0.2f);
        await Frames(10);
        float at = crate.GlobalPosition.X;
        await Swung(() => Flick("look_right"));
        Check("Yanked into a crate, it moves", crate.GlobalPosition.X - at > 0.1f && Dealt > 3f, $"{crate.GlobalPosition.X - at:0.00} m, {Dealt:0} damage");
        crate.QueueFree();
    }

    // Pinned against a wall, punched there, and shaken until they give in
    private async Task Walls()
    {
        var wall = await Wall(1.6f);
        await Grab(Level);
        string label = _kit.Label(PadSlot.LT);
        Input.ActionPress("grap_guard_pin");
        await Frames(35);
        float gap = _foe.GlobalPosition.Z - wall.GlobalPosition.Z - 0.2f;
        Check("Pin presses them to the wall", Hold.Pressed == Against.Wall && gap is > 0.2f and < 0.5f && label.StartsWith("Pin to the wall"), $"{label}, {gap:0.00} m from it");
        Check("The holder stays clear of them", _player.GlobalPosition.DistanceTo(_foe.GlobalPosition) > 0.45f, $"{_player.GlobalPosition.DistanceTo(_foe.GlobalPosition):0.00} m");
        await Press("grap_throw", 30);
        Check("A punch to the body, and still pinned", Dealt is > 4f and < 20f && Hold.Pressed == Against.Wall, $"{Dealt:0} damage");
        Input.ActionPress("grap_lift");
        bool gaveUp = await Until(() => _foe.Combatant.Yielded > 0f, 240);
        Check("Shaken, they give up", gaveUp && Hold.Victim == null, $"yielded for {_foe.Combatant.Yielded:0.0} s");
        Input.ActionRelease("grap_lift"); Input.ActionRelease("grap_guard_pin");

        await Grab(Level);
        Input.ActionPress("grap_guard_pin");
        await Frames(30);
        Input.ActionRelease("grap_guard_pin");
        await Frames(25);
        Check("Let up, they come off the wall", Hold.Pressed == Against.None && Hold.Victim != null, $"{Hold.Pressed}");
        wall.QueueFree();

        await Grab(Level, mode: DummyMode.Knife);
        bool armed = _foe.Combatant.Armed;
        Input.ActionPress("grap_guard_pin"); Input.ActionPress("grap_lift");
        await Until(() => !_foe.Combatant.Armed, 300);
        Check("Shaken in the open, first the weapon goes", armed && !_foe.Combatant.Armed && Hold.Victim != null && Hold.Move == HoldMove.Front, $"{Hold.HeldFor:0.0} s");
        await Until(() => _foe.Combatant.Yielded > 0f, 300);
        Check("Then the fight", _foe.Combatant.Yielded > 0f && Hold.Victim == null, $"{Self.Stamina:0} stamina left");
    }

    private async Task Edges()
    {
        var roof = new CsgBox3D { Size = new Vector3(6f, 5f, 6f), UseCollision = true };
        _scene.AddChild(roof);
        roof.GlobalPosition = Open + new Vector3(0f, 2.45f, 1.2f);      // the edge is 1.8 m ahead
        async Task Up()
        {
            await Face(Near);
            _player.GlobalPosition = Open + Vector3.Up * 5f;
            _foe.GlobalPosition = Open + Vector3.Up * 5f + Near;
            await Frames(15);
            await Press("grap_grab", 25);
            _landing = null;
        }
        await Up();
        Check("On the roof with someone in hand", Hold.Victim != null && _player.GlobalPosition.Y > 4.5f, $"{_player.GlobalPosition.Y:0.0} m up");
        string label = _kit.Label(PadSlot.LT);
        float hurt = Dealt;
        Input.ActionPress("grap_guard_pin");
        await Frames(60);
        float over = Open.Z - 1.8f - _foe.GlobalPosition.Z, back = _player.GlobalPosition.Z - (Open.Z - 1.8f);
        Check("Hung over the edge", Hold.Pressed == Against.Edge && over > 0.2f && back > 0.2f && _player.IsOnFloor(), $"{label}: they are {over:0.00} m out, the holder {back:0.00} m in");
        Input.ActionRelease("grap_guard_pin");
        await Frames(50);
        Check("Pulled back in", Hold.Victim != null && Hold.Pressed == Against.None && Open.Z - 1.8f - _foe.GlobalPosition.Z < -0.1f && Dealt == hurt, $"{_foe.GlobalPosition.Z - Open.Z + 1.8f:0.00} m in");
        Input.ActionPress("grap_guard_pin");
        await Frames(50);
        await Press("grap_throw", 5);
        Input.ActionRelease("grap_guard_pin");
        await Until(() => _landing != null, 200);
        Check("Let go, they fall", _foe.GlobalPosition.Y < 0.5f && Dealt > 20f && _player.GlobalPosition.Y > 4.5f, $"{Dealt:0} damage from 5 m");

        await Up();
        Input.ActionPress("grap_guard_pin"); Input.ActionPress("grap_lift");
        await Until(() => _foe.Combatant.Yielded > 0f, 300);
        Check("Shaken over the edge they give up, back on the roof", _foe.Combatant.Yielded > 0f && _foe.GlobalPosition.Y > 4.5f && _foe.GlobalPosition.Z > Open.Z - 1.8f, $"{Self.Stamina:0} stamina left");
        roof.QueueFree();
    }

    private async Task Faces()
    {
        foreach (var (name, high) in new[] { ("a rail", 1f), ("a table", 0.8f), ("a low wall", 0.55f), ("a wall", 3f) })
        {
            var box = new CsgBox3D { Size = new Vector3(2f, high, name == "a rail" ? 0.08f : 0.8f), UseCollision = true };
            _scene.AddChild(box);
            box.GlobalPosition = Open + new Vector3(0f, high * 0.5f, name == "a rail" ? -1.5f : -1.9f);
            await Grab(Head);
            string label = _kit.Label(PadSlot.LB);
            await Press("grap_shoulder", 60);
            Check($"Face into {name}", label == "Face smash" && Dealt is > 15f and < 35f && Hold.Victim == null && _foe.Combatant.LastHit == BodyZone.Head && _foe.Combatant.Floored > 0f, $"{Dealt:0} damage, {(_foe.GlobalPosition - Open).Length():0.0} m away");
            box.QueueFree();
        }
        await Grab(Head);
        Check("Nothing near to smash it into", _kit.Label(PadSlot.LB) == "", "no label");
    }

    private async Task Shields()
    {
        await Grab(Level, 0f);
        Input.ActionPress("grap_guard_pin");
        await Frames(5);
        var other = Fighter(_player.GlobalPosition + Vector3.Forward * 2.4f, Mathf.Pi);
        await Frames(3);
        float mine = Self.Health;
        HitInfo blow = new() { Source = other.Combatant, Direction = Vector3.Back, Damage = 10f, Stun = 0.5f };
        Self.Take(blow);
        Check("From ahead the shield takes it", Self.Health == mine && Dealt > 5f && Hold.Victim != null, $"{Dealt:0} to them, {mine - Self.Health:0} to the holder");
        other.GlobalPosition = _player.GlobalPosition + Vector3.Back * 2f;
        Self.Take(blow with { Damage = 4f, Stun = 0f, Direction = Vector3.Forward });
        Check("From behind it is no help", Self.Health < mine, $"{mine - Self.Health:0} to the holder");
        Input.ActionPress("forward"); await Frames(40); Input.ActionRelease("forward");
        Check("It walks", (Open - _player.GlobalPosition).Length() > 0.5f && Hold.Shielding, $"{(Open - _player.GlobalPosition).Length():0.0} m");
        Input.ActionRelease("grap_guard_pin");
        await Frames(3);
        Check("Only while the button is down", Self.Cover == null, "no cover");
        other.QueueFree();

        await Grab(Wrists);
        Input.ActionPress("grap_guard_pin");
        await Frames(40);
        Check("By the wrists, turned into one", Hold.Behind && Hold.Shielding && Self.Cover == _foe.Combatant, "from the front");
        Input.ActionRelease("grap_guard_pin");
    }

    private async Task Bombs()
    {
        await Grab(Level);
        await Press("grap_lift", 45);
        Check("Powerbomb from overhead", _kit.Label(PadSlot.RB) == "Powerbomb", _kit.Label(PadSlot.RB));
        await Press("grap_suplex", 75);
        Check("Down flat", Dealt > 25f && Hold.Victim == null && _foe.Combatant.Floored > 0f, $"{Dealt:0} damage");
        await Grab(Level);
        await Press("grap_lift", 45);
        Input.ActionPress("grap_suplex");
        await Frames(75);
        Input.ActionRelease("grap_suplex");
        Check("Held on to, it ends in full mount", Hold.Ground == GroundPosition.FullMount, $"{Hold.Ground}");
    }

    private void Look(float degrees) { _player.Camera.ResetPitch(); _player.Camera.AddPitch(Mathf.DegToRad(degrees)); }

    private async Task Mounted(GroundPosition place)
    {
        await Grab(Level);
        Input.ActionPress("grap_shoulder");
        await Frames(75);
        Input.ActionRelease("grap_shoulder");
        while (Hold.Victim != null && Hold.Ground != place) await Press("grap_suplex", 32);
        _foe.Combatant.Health = 100f;
    }

    private async Task Grab(float pitch, float yaw = Mathf.Pi, DummyMode mode = DummyMode.Idle, int settle = 25)
    {
        await Face(Near, yaw, mode);
        Look(pitch);
        await Press("grap_grab", settle);
        Look(Level);
        _foe.Combatant.Health = 100f;
        _landing = null;
    }

    private async Task Press(string action, int then) { Input.ActionPress(action); await Frames(1); Input.ActionRelease(action); await Frames(then); }

    private async Task Face(Vector3 offset, float yaw = Mathf.Pi, DummyMode mode = DummyMode.Idle)
    {
        if (IsInstanceValid(_foe)) { _foe.QueueFree(); await Frames(2); }
        Classes.StandDown();
        foreach (var a in InputMap.GetActions()) if (!a.ToString().StartsWith("ui_")) Input.ActionRelease(a);
        _player.Rotation = Vector3.Zero;
        _player.GlobalPosition = Open;
        _player.Velocity = Vector3.Zero;
        _player.Motor.CancelAll();
        Look(Level);
        await Frames(1);
        Self.Restore();
        _foe = Fighter(Open + offset, yaw, mode);
        await Frames(10);
        await Press("shared_lock", 25);
    }

    private CombatDummy Fighter(Vector3 at, float yaw, DummyMode mode = DummyMode.Idle)
    {
        var dummy = new CombatDummy { Mode = mode, Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        _scene.AddChild(dummy);
        return dummy;
    }

    private async Task<CsgBox3D> Wall(float ahead)
    {
        var wall = new CsgBox3D { Size = new Vector3(6f, 3f, 0.4f), UseCollision = true };
        _scene.AddChild(wall);
        wall.GlobalPosition = Open + new Vector3(0f, 1.5f, -ahead - 0.2f);
        await Frames(3);
        return wall;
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
