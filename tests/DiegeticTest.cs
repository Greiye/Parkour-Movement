using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourMovement;

// Headless test: meters off by default, breathing/grip channels readable, flash gated.
// Run: godot --headless --fixed-fps 60 --path . res://tests/diegetic_test.tscn
public partial class DiegeticTest : Node
{
    private DemoPlayer _player;
    private int _failures;

    private void Check(string what, bool ok, string detail)
    {
        if (!ok) _failures++;
        GD.Print((ok ? "ok    " : "FAIL  ") + what + (detail == "" ? "" : ": " + detail));
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        try
        {
            Defaults();
            Channels();
            await Toggle();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : _failures + " FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Defaults()
    {
        Check("Meters off by default", !_player.MetersOnScreen, "");
        Check("Stamina bar disabled by default", !_player.Animator.Meter.Enabled && !_player.Animator.Meter.IsShown, "");
        var grip = _player.GetNode<GripMeter>("GripMeter");
        Check("Grip ring disabled by default", !grip.Enabled && !grip.IsShown, "");
        _player.Flash("Dash");
        Check("Flash gated off with meters", !_player.Hud.Text.Contains("Last: Dash"), "flash does not show");
    }

    private void Channels()
    {
        // Breathing readable earlier: silent at 0.29, audible at 0.30, monotonic after
        Check("Breathing threshold 0.30", MoveSounds.BreathTired(0.29f) == 0f && MoveSounds.BreathTired(0.31f) > 0f,
            $"0.29->{MoveSounds.BreathTired(0.29f):0.00}, 0.31->{MoveSounds.BreathTired(0.31f):0.00}");
        float t3 = MoveSounds.BreathTired(0.3f), t6 = MoveSounds.BreathTired(0.6f), t10 = MoveSounds.BreathTired(1f);
        Check("Breathing monotonic", t3 < t6 && t6 < t10 && t10 == 1f, $"{t3:0.00} < {t6:0.00} < {t10:0.00}");
        Check("Breath louder and quicker tired",
            MoveSounds.BreathVolumeDb(t10) > MoveSounds.BreathVolumeDb(t6) &&
            MoveSounds.BreathInterval(t10, false) < MoveSounds.BreathInterval(t6, false),
            $"{MoveSounds.BreathVolumeDb(t6):0.0}->{MoveSounds.BreathVolumeDb(t10):0.0} dB, {MoveSounds.BreathInterval(t6, false):0.00}->{MoveSounds.BreathInterval(t10, false):0.00} s");

        // Grip shake: none fresh, subtle at 0.6, obvious at 0.3, largest near 0
        float s10 = HandSway.ShakeAmplitude(1f), s06 = HandSway.ShakeAmplitude(0.6f),
              s03 = HandSway.ShakeAmplitude(0.3f), s01 = HandSway.ShakeAmplitude(0.1f);
        Check("Grip shake grows as grip fails", s10 == 0f && s06 <= s03 && s03 < s01 && s01 > 0.008f,
            $"1:{s10:0.000} 0.6:{s06:0.000} 0.3:{s03:0.000} 0.1:{s01:0.000} m");
        Check("Slip only below 0.25", HandSway.SlipAmount(0.3f) == 0f && HandSway.SlipAmount(0.1f) > 0f && HandSway.SlipAmount(0f) == 1f,
            $"0.3:{HandSway.SlipAmount(0.3f):0.00} 0.1:{HandSway.SlipAmount(0.1f):0.00}");
        Check("Grip creak below 0.4", MoveSounds.GripCreakLevel(0.5f) == 0f && MoveSounds.GripCreakLevel(0.2f) > 0f &&
            MoveSounds.GripCreakLevel(0f) > MoveSounds.GripCreakLevel(0.2f), "");

        // Moving slump only worn out and moving; still stoop is the old channel
        Check("Moving slump", UpperBody.MovingSlump(0.5f, 5f) == 0f && UpperBody.MovingSlump(1f, 5f) > 0.05f &&
            UpperBody.MovingSlump(1f, 0f) == 0f,
            $"exertion 1 moving: {UpperBody.MovingSlump(1f, 5f):0.000} rad");

        // Depth ceiling defaults to old behavior
        Check("Stamina ceiling default 1", _player.Motor.StaminaCeiling == 1f, "");
    }

    private async Task Toggle()
    {
        _player.Motor.UseStamina = true;
        _player.Motor.Tire(0.5f);
        _player.MetersOnScreen = true;
        await Frames(30);
        Check("Toggle on shows stamina bar", _player.Animator.Meter.Enabled && _player.Animator.Meter.IsShown, "");
        _player.Flash("Dash");
        await Frames(2);
        Check("Flash shows with meters on", _player.Hud.Text.Contains("Last: Dash"), "");
        _player.MetersOnScreen = false;
        await Frames(90);
        Check("Toggle off hides bar again", !_player.Animator.Meter.IsShown, "");
        _player.Motor.RestoreStamina();

        // The options row exists, found by label (survives menu restructuring)
        var menu = GetTree().Root.FindChildren("*", "CheckButton", true, false)
            .OfType<CheckButton>().FirstOrDefault(b => b.Text == "Meters on screen");
        Check("Meters on screen row in options", menu != null, menu == null ? "not found" : "found by label");
    }
}
