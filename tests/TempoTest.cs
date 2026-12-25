using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;
using ParkourMovement;

// How long blows take, how far dodges go, and getting out of the way on the spot.
// Run: godot --headless --fixed-fps 60 --path . res://tests/tempo_test.tscn
public partial class TempoTest : Node
{
    private static readonly Vector3 Open = new(20f, 0.05f, 28f);
    private DemoPlayer _player;
    private int _failures;

    private ClassController Classes => _player.Classes;
    private Combatant Self => Classes.Self;
    private ParkourMotor Motor => _player.Motor;

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        _player.Enemies = false;
        Motor.ClumsyMovement = false;
        Classes.Striker.Familiarity = null;       // as practised as can be
        foreach (var dummy in Combatant.All.Where(c => c != Self).ToList()) dummy.Body.QueueFree();
        try
        {
            await Blows();
            await Written();
            await Missed();
            await StepsIn();
            await Combo();
            await Dodges();
            await WornOut();
            await Grows();
            await Avoids();
            await Counter();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        CombatTempo.Weight = 1.5f;
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    // Seconds until it lands, and until the next one can begin
    private async Task<(float Lands, float Whole)> Time(string button, int agility)
    {
        await Stand("Fighter");
        Motor.Agility.Rating = agility;
        await Frames(2);
        float lands = 0f, all = 0f;
        await Tap(button);
        for (; !Classes.Striker.IsBusy && all < 0.2f; all += 1f / 60f) await Frames(1);
        for (all = 0f; Classes.Striker.IsBusy && all < 3f; all += 1f / 60f) { if (!Classes.Striker.HasLanded) lands = all + 1f / 60f; await Frames(1); }
        return (lands, all);
    }

    private async Task Blows()
    {
        var foe = Dummy(1.2f);
        var light = await Time("fighter_light", 8);
        Check("A light blow lands in 0.25 s and is over in 0.65", Near(light.Lands, 0.25f, 0.035f) && Near(light.Whole, 0.65f, 0.05f), $"{light.Lands:0.00}, {light.Whole:0.00} s");
        var heavy = await Time("fighter_heavy", 8);
        Check("A heavy one in 0.44, over in 1.09", Near(heavy.Lands, 0.44f, 0.035f) && Near(heavy.Whole, 1.09f, 0.05f), $"{heavy.Lands:0.00}, {heavy.Whole:0.00} s");
        foe.QueueFree();
        foe = Dummy(1.2f);
        var quick = await Time("fighter_heavy", 20);
        Check("Agility 20 saves a fifth and no more", Near(quick.Whole / heavy.Whole, 0.8f, 0.04f), $"{quick.Whole:0.00} s");
        CombatTempo.Weight = 0f;
        var old = await Time("fighter_heavy", 8);
        CombatTempo.Weight = 1.5f;
        Check("Without weight it is as written", Near(old.Lands, 0.26f, 0.035f) && Near(old.Whole, 0.6f, 0.05f), $"{old.Lands:0.00}, {old.Whole:0.00} s");
        foe.QueueFree();
        await Frames(2);
    }

    private Task Written()
    {
        var jab = CombatTempo.Apply(new Strike(1f, 1f, 5f, 0.07f, 0.16f), Self);
        var flight = new Strike(1f, 1f, 5f, 0.4f, 0.2f) { Moving = true };
        var timed = CombatTempo.Apply(flight, Self);
        Check("A quick blow still counts as one, for the arms", jab.Written == 0.07f && jab.WindUp > 0.19f, $"{jab.WindUp:0.00} s");
        Check("What a flight times stays as it is", timed.WindUp == flight.WindUp && timed.Recover == flight.Recover, "");
        return Task.CompletedTask;
    }

    private async Task Missed()
    {
        var foe = Dummy(1.2f);
        var hit = await Time("fighter_heavy", 8);
        foe.QueueFree();
        await Frames(2);
        var miss = await Time("fighter_heavy", 8);
        float open = miss.Whole - miss.Lands;
        Check("Missing takes 30% longer to get over", open > 0.6f && Near(open / (hit.Whole - hit.Lands), 1.3f, 0.08f), $"{open:0.00} s, not {hit.Whole - hit.Lands:0.00}");
    }

    private async Task StepsIn()
    {
        async Task<float> Step(string button)
        {
            await Stand("Fighter");
            Vector3 from = _player.GlobalPosition;
            await Tap(button);
            await Until(() => Classes.Striker.IsBusy, 20);
            await Until(() => Classes.Striker.HasLanded, 60);
            return (from - _player.GlobalPosition).Z;
        }
        float light = await Step("fighter_light"), heavy = await Step("fighter_heavy");
        Check("The body goes into it", Near(light, 0.25f, 0.08f) && Near(heavy, 0.5f, 0.1f), $"{light:0.00}, {heavy:0.00} m");
        var foe = Dummy(0.8f);
        float close = await Step("fighter_heavy");
        Check("But not into someone right there", close < 0.35f, $"{close:0.00} m");
        foe.QueueFree();
        await Frames(2);
    }

    private async Task Combo()
    {
        await Stand("Monk");
        var foe = Dummy(1.1f);
        foe.Combatant.MaxHealth = foe.Combatant.Health = 500f;
        List<float> dealt = [];
        Action<Strike, Combatant, HitResult> landed = (strike, _, _) => dealt.Add(strike.Damage);
        Classes.Striker.Landed += landed;
        foreach (string button in new[] { "monk_left", "monk_left", "monk_right" })
        {
            foe.GlobalPosition = _player.GlobalPosition + Vector3.Forward * 1.1f;
            foe.Combatant.Restore();
            await Until(() => !Classes.Striker.IsBusy, 90);
            await Tap(button, 3);
        }
        await Until(() => dealt.Count == 3, 60);
        Classes.Striker.Landed -= landed;
        Check("A string of three still ends in its big one", dealt.Count == 3 && Near(dealt[2], 9f * 0.85f * 1.4f, 0.1f), string.Join(", ", dealt.Select(d => $"{d:0.0}")));
        foe.QueueFree();
        await Frames(2);
    }

    private async Task Dodges()
    {
        foreach (var (kind, button, move) in new[] { ("Fighter", "fighter_dodge", DodgeRules.Roll), ("Monk", "monk_slip", DodgeRules.Slip), ("Rogue", "rogue_dash", DodgeRules.Dash), ("Wizard", "wizard_step", DodgeRules.Robes), ("Karate", "monk_slip", DodgeRules.Step) })
        {
            string all = "";
            bool good = true;
            foreach (int agility in new[] { 1, 8, 20 })
            {
                await Stand(kind);
                Motor.Agility.Rating = agility;
                await Frames(2);
                var (far, time) = await Dodge(button, "left");
                good &= Near(far, move.Distance, 0.13f) && Near(time, move.Time, 0.04f);
                all += $"{far:0.00} m in {time:0.00} s, ";
            }
            Check($"{kind}: {move.Distance} m whatever the agility", good, all[..^2]);
        }
    }

    // How far it carries, and for how long
    private async Task<(float Far, float Time)> Dodge(string button, string way)
    {
        Vector3 from = _player.GlobalPosition;
        Input.ActionPress(way);
        Input.ActionPress(button);
        await Until(() => !Motor.FreeToAct, 10);
        Input.ActionRelease(way);
        Input.ActionRelease(button);
        float time = 0f;
        for (; !Motor.FreeToAct && time < 2f; time += 1f / 60f) await Frames(1);
        return ((_player.GlobalPosition - from).Length(), time);
    }

    private async Task WornOut()
    {
        await Stand("Fighter");
        Self.Stamina = 0f;
        Self.Resting = false;
        var (far, _) = await Dodge("fighter_dodge", "left");
        Check("With no stamina it still dodges, half as far", Near(far, DodgeRules.Roll.Distance * 0.5f, 0.13f), $"{far:0.00} m");
        await Frames(40);
        (far, _) = await Dodge("fighter_dodge", "left");
        Check("And every time after", Near(far, DodgeRules.Roll.Distance * 0.5f, 0.13f) && Self.Tired, $"{far:0.00} m");
        float slow = CombatTempo.Apply(new Strike(1f, 1f, 5f, 0.1f, 0.2f), Self).WindUp;
        Self.Resting = true;
        await Until(() => !Self.Tired, 200);
        float fresh = CombatTempo.Apply(new Strike(1f, 1f, 5f, 0.1f, 0.2f), Self).WindUp;
        Check("Blows are slower until there is breath again", Near(slow / fresh, 1.3f, 0.01f) && Self.Stamina >= 30f, $"{slow:0.00}, {fresh:0.00} s, {Self.Stamina:0} stamina");
    }

    private async Task Grows()
    {
        var foe = Dummy(1.5f);
        await Stand("Fighter");
        Self.Resting = false;
        async Task Force(int times)
        {
            for (int i = 0; i < times; i++)
            {
                await Until(() => Classes.CanDodge, 90);
                await Frames(32);
                Self.Stamina = 10f;
                foe.Combatant.BlowIn = 0.3f;
                Input.ActionPress(i % 2 == 0 ? "left" : "right");
                await Tap("fighter_dodge", 2);
                Input.ActionRelease(i % 2 == 0 ? "left" : "right");
                _player.GlobalPosition = Open;
                foe.Combatant.BlowIn = 0f;
            }
        }
        await Force(10);
        float ten = Self.MostStamina;
        await Force(1);
        Check("Ten forced dodges make it 5 longer, the eleventh nothing", ten == 105f && Self.MostStamina == 105f, $"{ten}, {Self.MostStamina}");
        Self.MostStamina = 149.8f;
        await Stand("Rogue");
        Self.Resting = false;
        Self.Stamina = 10f;
        foe.GlobalPosition = _player.GlobalPosition + Vector3.Forward * 1.5f;
        foe.Combatant.BlowIn = 0.3f;
        Input.ActionPress("left");
        await Tap("rogue_dash", 2);
        Input.ActionRelease("left");
        Check("Never past 150, and it is there for the next class", Self.MostStamina == 150f, $"{Self.MostStamina}");
        foe.QueueFree();
        Self.Resting = true;
        Self.StaminaCap = 0.6f;
        Self.Stamina = 0f;
        await Frames(600);
        Check("A cap of 60% of 150 fills to 90", Near(Self.Stamina, 90f, 0.01f), $"{Self.Stamina}");
        (Self.StaminaCap, Self.MostStamina) = (1f, 100f);
        Self.Restore();
    }

    private static HitInfo Blow(StrikeHeight height, bool round) => new() { Direction = Vector3.Back, Damage = 5f, Height = height, Round = round };

    private async Task Avoids()
    {
        var blows = new (string Name, HitInfo Hit)[] { ("hook", Blow(StrikeHeight.High, true)), ("straight", Blow(StrikeHeight.Middle, false)), ("sweep", Blow(StrikeHeight.Low, true)), ("jab at the head", Blow(StrikeHeight.High, false)) };
        foreach (var (name, way, beats) in new[] { ("Ducking", "", "hook, jab at the head"), ("Leaning", "left", "straight, jab at the head"), ("Lifting a leg", "forward", "sweep") })
        {
            string beaten = "";
            float slid = 0f;
            foreach (var (what, hit) in blows)
            {
                await Stand("Fighter");
                Vector3 from = _player.GlobalPosition;
                if (way != "") Input.ActionPress(way, 0.4f);
                await Tap("fighter_dodge", 10);
                if (Self.Take(hit) == HitResult.Evaded) beaten += (beaten == "" ? "" : ", ") + what;
                if (way != "") Input.ActionRelease(way);
                slid = Mathf.Max(slid, Self.Health < Self.MaxHealth ? 0f : _player.GlobalPosition.DistanceTo(from));
            }
            Check($"{name} beats {beats}", beaten == beats, beaten);
            Check("With the feet where they were", slid < 0.05f, $"{slid * 100f:0.0} cm");
        }
        await Stand("Fighter");
        await Tap("fighter_dodge", 1);
        bool early = Self.Take(Blow(StrikeHeight.High, true)) != HitResult.Evaded;
        await Stand("Fighter");
        await Tap("fighter_dodge", 23);
        Check("Only for a quarter of a second", early && Self.Take(Blow(StrikeHeight.High, true)) != HitResult.Evaded, "");
        await Stand("Fighter");
        Vector3 at = _player.GlobalPosition;
        Input.ActionPress("left", 0.8f);
        await Tap("fighter_dodge", 60);
        Input.ActionRelease("left");
        Check("The stick at 80% rolls", _player.GlobalPosition.DistanceTo(at) > 1.5f, $"{_player.GlobalPosition.DistanceTo(at):0.0} m");
    }

    private async Task Counter()
    {
        await Stand("Fighter");
        var foe = Dummy(1.2f);
        await Tap("fighter_dodge", 10);
        Self.Take(Blow(StrikeHeight.High, true));
        await Tap("fighter_light", 1);
        await Until(() => foe.Combatant.Health < foe.Combatant.MaxHealth, 40);
        Check("Out of a duck and straight into a blow", foe.Combatant.Health < foe.Combatant.MaxHealth && Self.Health == Self.MaxHealth, $"{foe.Combatant.Health}");
        foe.QueueFree();
        await Frames(2);
    }

    private CombatDummy Dummy(float ahead)
    {
        var dummy = new CombatDummy { Position = Open + Vector3.Forward * ahead, Rotation = new Vector3(0f, Mathf.Pi, 0f) };
        _player.GetParent().AddChild(dummy);
        return dummy;
    }

    private async Task Stand(string kind)
    {
        Motor.CancelAll();
        _player.UseClass(kind);
        _player.Velocity = Vector3.Zero;
        _player.GlobalPosition = Open;
        _player.Rotation = Vector3.Zero;
        Self.Restore();
        Classes.Kit.ForgetPresses();
        await Frames(35);
        if (!Classes.InCombat) await Tap("shared_lock", 4);
        await Frames(5);
        _player.Rotation = Vector3.Zero;
        (_player.GlobalPosition, _player.Velocity) = (Open, Vector3.Zero);
        await Frames(2);
        Self.Stamina = Self.FullStamina;
    }

    private static bool Near(float a, float b, float within) => Mathf.Abs(a - b) <= within;

    private async Task Tap(string action, int after = 0)
    {
        Input.ActionPress(action);
        await Frames(1);
        Input.ActionRelease(action);
        await Frames(after);
    }

    private async Task Until(Func<bool> done, int most) { for (int i = 0; i < most && !done(); i++) await Frames(1); }
    private async Task Frames(int count) { for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private void Check(string name, bool ok, string detail)
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")}  {name} ({detail})");
        if (!ok) _failures++;
    }
}
