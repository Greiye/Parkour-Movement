using System;
using System.Linq;
using System.Threading.Tasks;
using CaptureTool;
using Godot;
using ParkourClasses;
using ParkourWeapons;

// Films a move from eight sides at once (AngleRig). Run it with tools/film.sh:
//   tools/film.sh angle_film sword /tmp/out            clip, one clip per view, stills
// To film something new, add a case here, or call AngleRig.On(node) in a scene of your own and print the same FILM line.
// KORI wears the fitted outfit, which hides nothing. coat = the lab coat. dog = the dog body. woman = Soldier Woman. turn = the views turn with the body. world = the level stays in view.
public partial class AngleFilm : Node
{
    private static readonly Vector3 Open = new(20f, 60.05f, 20f);
    private DemoPlayer _p;
    private AngleRig _rig;
    private string _film, _out;
    private int _from, _still;

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    // The player's own view with all that is on the screen, on a pad's own buttons: LT held, RT from the middle, both sides, above and below, tapped
    // and then kept down, and RB with the left stick and without
    private async Task Steer(Node map, string who)
    {
        typeof(ClassController).GetProperty("SharedControls")?.SetValue(null, true);      // as the game has it, not the suites
        GetViewport().Disable3D = false;
        DemoPlayer.FightingFirst = true;
        _p.BodyParts = false;
        _p.UseClass(who switch { "boxer" or "buttons" or "quick" => "Boxer", "taekwondo" => "Taekwondo", "karate" => "Karate", _ => "Fighter" });
        if (who == "sword") _p.CarrySteered(ParkourWeapons.WeaponFamiliarity.Sword);
        // The newer weapons by name: a version without them shows its sword
        string[] kinds = who == "weapons" ? [.. new[] { "whip", "nunchaku", "tonfa", "kusarigama", "ring_blade" }.Select(id => SteeredWeapon.Named(id) != null ? id : "sword").Distinct()] : null;
        if (kinds != null) _p.CarrySteered(kinds);
        CombatDummy dummy = new() { Mode = DummyMode.Idle, Position = Open + Vector3.Forward * (who == "items" ? 5f : 1.2f), Rotation = new(0f, Mathf.Pi, 0f) };
        map.AddChild(dummy);
        void Axis(JoyAxis axis, float value) => Input.ParseInputEvent(new InputEventJoypadMotion { Axis = axis, AxisValue = value });
        void Button(JoyButton button, bool down) => Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = button, Pressed = down });
        async Task Aim(float x, float up) { Axis(JoyAxis.RightX, x); Axis(JoyAxis.RightY, -up); await Frames(28); }
        async Task Strike(int held) { Axis(JoyAxis.TriggerRight, 1f); await Frames(Mathf.Min(held, 14)); await Shot(); await Frames(Mathf.Max(held - 14, 1)); Axis(JoyAxis.TriggerRight, 0f); await Frames(36); }
        async Task Shot() { _still++; if (!OS.GetCmdlineUserArgs().Contains("shots")) return; await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw); GetViewport().GetTexture().GetImage().SavePng($"{_out}/{_film}-{_still}.png"); }
        async Task Feet(float left, int held) { Axis(JoyAxis.LeftX, left); await Frames(2); Button(JoyButton.RightShoulder, true); await Frames(held); Button(JoyButton.RightShoulder, false); await Frames(8); Axis(JoyAxis.LeftX, 0f); await Frames(50); }
        await At(Open);
        if (!_p.Classes.InCombat) { Button(JoyButton.RightStick, true); await Frames(3); Button(JoyButton.RightStick, false); }
        await Frames(50);
        _from = Engine.GetFramesDrawn();
        await Shot(); await Frames(30);
        Axis(JoyAxis.TriggerLeft, 1f); await Frames(30);
        await Shot();
        switch (who)
        {
            case "buttons":     // LT let go, and each of the four buttons in turn, with what the screen calls them. Then a steered punch
                Axis(JoyAxis.TriggerLeft, 0f); await Frames(40); await Shot();
                foreach (var button in new[] { JoyButton.X, JoyButton.Y, JoyButton.B, JoyButton.LeftShoulder }) { Button(button, true); await Frames(8); Button(button, false); await Frames(45); }
                Axis(JoyAxis.TriggerLeft, 1f); await Frames(25); await Aim(1f, 0f); await Strike(5);
                return;
            case "quick":       // LT let go: the right stick and RT alone. Then RB: tapped with the left stick at rest, held, and pressed a little long with a sidestep
                Axis(JoyAxis.TriggerLeft, 0f); await Frames(30);
                foreach (var (x, up) in new[] { (1f, 0f), (-1f, 0f), (0f, 0f), (1f, 0f) }) { await Aim(x, up); await Strike(5); }
                await Aim(0f, 0f); await Feet(0f, 5); await Feet(0f, 50); await Feet(1f, 12); await Feet(-1f, 12);
                return;
            case "karate":      // the lower half of the stick, then the upper
                foreach (var (x, up) in new[] { (0.7f, -0.7f), (-0.7f, -0.7f), (0f, -1f), (1f, 0f), (0f, 1f) }) { await Aim(x, up); await Strike(5); await Aim(0f, 0f); }
                return;
            case "lock":        // somebody walks all the way round whoever steers, is struck from behind them, and the blade goes round slowly
                for (int i = 0; i < 150; i++) { float a = i / 150f * Mathf.Pi * 1.5f; dummy.GlobalPosition = Open + new Vector3(Mathf.Sin(a), 0f, -Mathf.Cos(a)) * 1.3f; await Frames(1); }
                await Shot(); await Aim(1f, 0f); await Strike(5); await Aim(-1f, 0f); await Strike(5);
                for (int i = 0; i < 300; i++) { float a = i / 150f * Mathf.Tau; Axis(JoyAxis.RightX, Mathf.Cos(a)); Axis(JoyAxis.RightY, -Mathf.Sin(a)); await Frames(1); }
                return;
            case "armor":       // a sword thrust and cut into plate, the same into cloth, then a mace to the body of each. Armor is put on here, so older versions can film it
                foreach (string id in new[] { ParkourWeapons.WeaponFamiliarity.Sword, "mace" })
                {
                    _p.CarrySteered(id); _p.Classes.Hold(_p.Classes.Carried.Find(i => i.Id == id)); await Frames(30);
                    foreach (bool plate in new[] { true, false })
                    {
                        dummy.QueueFree();
                        map.AddChild(dummy = new CombatDummy { Mode = DummyMode.Idle, Position = Open + Vector3.Forward * 1.2f, Rotation = new(0f, Mathf.Pi, 0f) });
                        if (plate) PlateArmor.Wear((Skeleton3D)dummy.FindChildren("*", "Skeleton3D", true, false)[0], dummy.Combatant.Worn = Armor.All.Where(a => a.Id is "plate_suit" or "plate_helmet").ToArray());
                        await Aim(0f, 0f); await Strike(5); await Shot();
                        await Aim(1f, 0f); await Strike(5); await Shot(); await Aim(0f, 0f); await Frames(20);
                        GD.Print($"{id} {(plate ? "plate" : "cloth")}: health {dummy.Combatant.Health:0}, stamina {dummy.Combatant.Stamina:0}, {dummy.Combatant.Summary()}");
                    }
                }
                return;
            case "weapons":
                foreach (var item in _p.Classes.Carried.ToArray())
                {
                    _p.Classes.Hold(item); dummy.Combatant.Restore(); dummy.GlobalPosition = Open + Vector3.Forward * (item.Id is "whip" or "kusarigama" ? 1.9f : 1.2f);
                    await Aim(1f, 0f); await Strike(5);
                    await Aim(-1f, 0f); await Strike(45); await Frames(15);
                    await Aim(0f, 0f); await Strike(5);
                }
                return;
            case "items":       // LT stays down: the net, the next one, the smoke. Then the camera's menu
                async Task Throw(float x, float up) { Button(JoyButton.LeftShoulder, true); await Frames(12); Axis(JoyAxis.RightX, x); Axis(JoyAxis.RightY, -up); await Frames(35); await Shot(); Button(JoyButton.LeftShoulder, false); await Frames(10); await Aim(0f, 0f); await Frames(35); await Shot(); }
                await Throw(0f, 0f); await Frames(50);
                Axis(JoyAxis.TriggerLeft, 0f); await Frames(15);
                Button(JoyButton.DpadLeft, true); await Frames(30); Axis(JoyAxis.RightY, 1f); await Frames(20); await Shot(); Axis(JoyAxis.RightY, 0f); Button(JoyButton.DpadLeft, false); await Frames(15);
                Axis(JoyAxis.TriggerLeft, 1f); await Frames(20);
                await Throw(0f, -0.3f); await Frames(50); await Shot();
                Axis(JoyAxis.TriggerLeft, 0f); await Frames(15);
                Button(JoyButton.DpadDown, true); await Frames(30); Axis(JoyAxis.RightX, 0.7f); Axis(JoyAxis.RightY, -0.7f); await Frames(30); await Shot(); Axis(JoyAxis.RightX, 0f); Axis(JoyAxis.RightY, 1f); await Frames(15); Axis(JoyAxis.RightY, -1f); await Frames(10); Axis(JoyAxis.RightY, 0f); Button(JoyButton.DpadDown, false); await Frames(20);
                return;
        }
        await Strike(5); await Strike(5);
        await Aim(1f, 0f); await Strike(5);
        await Aim(-1f, 0f); await Strike(45);
        await Aim(0f, 1f); await Strike(5);
        await Aim(0f, -1f); await Strike(45);
        await Aim(0f, 0f);
        await Feet(1f, 4); await Feet(-1f, 30); await Feet(0f, 4); await Feet(0f, 45);
        Axis(JoyAxis.TriggerLeft, 0f); await Frames(30);
    }

    private async Task Tap(string a, int n = 3) { Input.ActionPress(a); await Frames(n); Input.ActionRelease(a); }
    private async Task At(Vector3 at, float yaw = 0f)
    {
        _p.Motor.CancelAll();
        (_p.GlobalPosition, _p.Rotation, _p.Velocity) = (at, new(0f, yaw, 0f), Vector3.Zero);
        await Frames(25);
    }
    private void Start(float size = 2.5f)
    {
        string[] args = OS.GetCmdlineUserArgs();
        _rig = AngleRig.On(_p, r =>
        {
            (r.Size, r.Turn) = (size, args.Contains("turn"));
            if (args.Contains("world")) (r.Backdrop, r.Depth) = (null, 0f);
        });
        _from = Engine.GetFramesDrawn();
    }
    private Task Still() => _rig.Still(_out, $"{_film}-{++_still}");

    public override async void _Ready()
    {
        string Arg(string key, string or) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(key + "="))?[(key.Length + 1)..] ?? or;
        (_film, _out) = (Arg("film", "stand"), Arg("out", "/tmp/film"));
        GD.Seed(7);
        GetViewport().Disable3D = true;
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _p = map.GetNode<DemoPlayer>("Player");
        await Frames(5);
        _p.Enemies = false;
        // The fitted outfit hides nothing the body does
        (_p.PlayAsDog, _p.Outfit) = (OS.GetCmdlineUserArgs().Contains("dog"), OS.GetCmdlineUserArgs().Contains("coat") ? Outfit.LabCoat : Outfit.Fitted);
        if (OS.GetCmdlineUserArgs().Contains("woman")) _p.Person = Person.SoldierWoman;
        _p.Dress();
        var m = _p.Motor;
        m.ClumsyMovement = m.FallDamage = m.UseStamina = m.LimitedGrip = false;
        m.Agility.Rating = 8;
        var floor = new StaticBody3D { Position = Open + Vector3.Down * 0.55f };
        floor.AddChild(new CollisionShape3D { Shape = new BoxShape3D { Size = new(60f, 1f, 60f) } });
        floor.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = new(60f, 1f, 60f) }, MaterialOverride = new StandardMaterial3D { AlbedoColor = new("454a52") } });
        AddChild(floor);
        if (!_film.StartsWith("steer_")) foreach (CanvasLayer l in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) l.Visible = false;

        if (_film.StartsWith("steer_")) { await Steer(map, _film[6..]); GD.Print($"FILM {_from} {Engine.GetFramesDrawn()}"); GetTree().Quit(); return; }
        switch (_film)
        {
            case "stand": await At(Open); Start(2.1f); await Frames(30); await Still(); await Frames(60); break;
            case "beaten":      // one of the enemies takes the blow that ends it: what he does then, and a while after
                await At(Open); _p.UseClass("Boxer");
                var thug = _p.MakeFoe("Brawler", Open + Vector3.Forward * 1.4f, new EnemySquad(new EnemyTuning { Attack = false, Chase = false, GetUp = false }), Mathf.Pi);
                await Frames(40);
                Start(3.2f); _rig.Focus = () => Open + new Vector3(0f, 0.9f, -1.6f);
                await Frames(30);
                thug.Combatant.Take(new HitInfo { Source = _p.Classes.Self, Damage = 9999f, Unblockable = true, Direction = Vector3.Forward, Knockback = 3f });
                await Frames(40); await Still(); await Frames(140); await Still(); break;
            case "run":
                await At(Open + Vector3.Back * 14f); Start();
                Input.ActionPress("forward"); await Frames(80); await Still(); Input.ActionPress("sprint"); await Frames(80); await Still(); break;
            case "creep":       // the left stick barely pushed: to the right, back and to the left, then to the side with a sword out, slowly and faster
                void Push(float x, float y) { Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.LeftX, AxisValue = x }); Input.ParseInputEvent(new InputEventJoypadMotion { Axis = JoyAxis.LeftY, AxisValue = y }); }
                _p.UseClass("Fighter"); _p.CarrySteered(ParkourWeapons.WeaponFamiliarity.Sword);
                await At(Open); Start(1.9f);
                foreach (var (x, y) in new[] { (0.25f, 0f), (0f, 0.25f), (-0.25f, 0f) }) { Push(x, y); await Frames(75); await Still(); Push(0f, 0f); await Frames(25); }
                _p.Classes.Engage(null); await Frames(30);
                foreach (float x in new[] { 0.35f, -0.6f }) { Push(x, 0f); await Frames(75); await Still(); Push(0f, 0f); await Frames(25); }
                break;
            case "jump":
                await At(Open + Vector3.Back * 14f); Start(3f);
                Input.ActionPress("forward"); await Frames(50); await Tap("jump"); await Frames(14); await Still(); await Frames(60); break;
            case "backflip":
                _p.UseClass("Parkour"); await At(Open); Start(3.4f);
                await Frames(15); await Tap("flip"); await Frames(22); await Still(); await Frames(80); break;
            case "sword":
                _p.UseClass("Fighter"); await At(Open); await Tap(ClassController.SwordAction); await Frames(70); Start(3f);
                await Frames(30); await Still();
                for (int k = 0; k < 3; k++) { await Tap("attack", 5); await Frames(12); await Still(); await Frames(30); }
                break;
            case "sway":        // a weapon steered to one side and the other, held there, and let go of
                _p.UseClass("Fighter"); _p.CarrySteered(WeaponFamiliarity.Sword, WeaponFamiliarity.Halberd); await At(Open); await Tap(ClassController.SwordAction); await Frames(30); Start(3.4f);
                foreach (var kind in new[] { WeaponFamiliarity.Sword, WeaponFamiliarity.Halberd })
                {
                    _p.Classes.Hold(_p.Classes.Carried.Find(i => i.Id == kind)); await Frames(20);
                    Input.ActionPress(ClassController.SteerAction);
                    Input.ActionPress("look_right", 0.8f); Input.ActionPress("look_up", 0.4f); await Frames(75); await Still();
                    Input.ActionRelease("look_right"); Input.ActionPress("look_left", 0.8f); await Frames(75);
                    Input.ActionRelease("look_left"); Input.ActionPress("look_right", 0.8f); await Frames(30);
                    Input.ActionRelease("look_right"); Input.ActionRelease("look_up"); Input.ActionRelease(ClassController.SteerAction); await Frames(60); await Still(); await Frames(150);
                }
                break;
            case "ledge":
                m.Agility.Rating = 12; await At(new(13f, 0.05f, -18.6f)); Start(3f);
                Input.ActionPress("forward"); await Tap("jump");
                for (int i = 0; i < 90 && !m.IsHanging; i++) await Frames(1);
                Input.ActionRelease("forward"); await Frames(40); await Still();
                await Tap("jump"); for (int i = 0; i < 4; i++) { await Frames(9); await Still(); }
                await Frames(25); break;
            case "climbdown":
                m.Agility.Rating = 10; await At(new(-15.4f, 4.05f, -14f), -Mathf.Pi / 2f); Start(3.2f);
                Input.ActionPress("forward"); await Frames(12); await Tap("slide"); Input.ActionRelease("forward");
                for (int i = 0; i < 6; i++) { await Frames(9); await Still(); }
                await Frames(20); break;
            case "vault":
                await At(new(-29.5f, 0.05f, 26f), -Mathf.Pi / 2f); Start(2.6f);
                Input.ActionPress("forward"); for (int i = 0; i < 90 && _p.GlobalPosition.X < -26.3f; i++) await Frames(1);
                await Tap("jump"); for (int i = 0; i < 3; i++) { await Frames(8); await Still(); }
                await Frames(20); break;
            case "twoheads":    // down from a platform between two enemies, a hand on each head, a few steps with them, and let go
                await At(Open); _p.UseClass("Grappler");
                foreach (float x in new[] { -0.85f, 0.85f })
                    map.AddChild(new CombatDummy { Position = Open + new Vector3(x, 0f, -1.3f), Rotation = new(0f, Mathf.Pi - x * 0.5f, 0f) });
                await Frames(10); await Tap("shared_lock", 2); await Frames(20);
                await At(Open + Vector3.Up * 3.2f); (_p.GlobalPosition, _p.Velocity) = (Open + Vector3.Up * 3.2f, Vector3.Zero);
                Start(4.4f); _rig.Focus = () => Open + new Vector3(0f, 2f, -0.7f);
                await Tap("grap_grab", 2); for (int i = 0; i < 4; i++) { await Frames(12); await Still(); }
                await Frames(70); await Still(); await Tap("grap_drop", 2); await Frames(15); await Still(); await Frames(60); break;
            case "dodges_boxer" or "dodges_taekwondo":      // RB with the stick let go, just after a sword begins a thrust, a cut from above, a flat one and a rising one
                _p.UseClass(_film == "dodges_boxer" ? "Boxer" : "Taekwondo"); _p.Classes.UseFighting(true); _p.BodyParts = false;
                CombatDummy foe = null;
                foreach (var from in new[] { Vector2.Zero, Vector2.Down, Vector2.Right, new Vector2(-0.7f, -0.7f) })
                {
                    if (foe != null) { _p.Classes.StandDown(); foe.QueueFree(); await Frames(2); }
                    map.AddChild(foe = new CombatDummy { Mode = DummyMode.Sword, Position = Open + Vector3.Forward * 1.25f, Rotation = new(0f, Mathf.Pi, 0f) });
                    foe.Drill.On = false; _p.Classes.Self.Restore();
                    await At(Open); await Tap("shared_lock", 2); await Frames(20);
                    if (_rig == null) { Start(3f); _rig.Focus = () => Open + new Vector3(0.2f, 1f, -0.4f); }
                    (foe.Sword.Steering, foe.Sword.Steer) = (true, from); await Frames(35);
                    foe.Sword.Swing(); await Frames(4); await Tap(PadLayout.ActionOf(PadSlot.RB), 2);
                    for (int i = 0; i < 60 && foe.Sword.State != SwordState.Swing; i++) await Frames(1);
                    await Frames(7); await Still(); await Frames(50);
                }
                break;
            case "taekwondo_stance":    // standing ready in front of someone, a kick, and ready again
                _p.UseClass("Taekwondo"); _p.Classes.UseFighting(true);
                map.AddChild(new CombatDummy { Position = Open + Vector3.Forward * 1.7f, Rotation = new(0f, Mathf.Pi, 0f) });
                await At(Open); await Tap("shared_lock", 2); await Frames(40); Start(2.4f);
                for (int i = 0; i < 3; i++) { await Frames(9); await Still(); }
                await Frames(110); await Tap(PadLayout.ActionOf(PadSlot.Y), 2); await Frames(130); break;
            case "stance_grappler" or "stance_jiujitsu" or "stance_luchador" or "stance_brawler" or "stance_duelist":     // standing ready in front of someone, a step to the side, and ready again
                _p.UseClass(_film switch { "stance_grappler" => "Grappler", "stance_jiujitsu" => "Jiu-Jitsu Fighter", "stance_luchador" => "Luchador", "stance_brawler" => "Brawler", _ => "Duelist" });
                _p.Classes.UseFighting(true);
                map.AddChild(new CombatDummy { Position = Open + Vector3.Forward * 2.2f, Rotation = new(0f, Mathf.Pi, 0f) });
                await At(Open); await Tap("shared_lock", 2);
                if (_film == "stance_duelist" && !_p.Classes.Sword.Drawn) await Tap(ClassController.SwordAction);
                await Frames(60); Start(2.4f);
                for (int i = 0; i < 3; i++) { await Frames(20); await Still(); }
                await Frames(60); Input.ActionPress("right", 0.6f); await Frames(40); Input.ActionRelease("right"); await Frames(60);
                if (_film == "stance_duelist") { _p.Classes.UseFighting(false); await Frames(3); await Tap("duel_lunge", 2); await Frames(24); await Still(); await Frames(50); await Tap("duel_riposte", 2); await Frames(22); await Still(); await Frames(60); }
                break;
            default: GD.PrintErr($"No film called {_film}"); GetTree().Quit(1); return;
        }
        GD.Print($"FILM {_from} {Engine.GetFramesDrawn()}");
        GetTree().Quit();
    }
}
