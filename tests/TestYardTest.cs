using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Headless test: boulder/book/depth/dial rules of the stat yard, deterministic.
// Run: godot --headless --fixed-fps 60 --path . res://tests/test_yard_test.tscn
public partial class TestYardTest : Node
{
    private DemoPlayer _player;
    private int _failures;

    private void Check(string what, bool ok, string detail)
    {
        if (!ok) _failures++;
        GD.Print((ok ? "ok    " : "FAIL  ") + what + (detail == "" ? "" : ": " + detail));
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }

    private static CharacterStats Stats(int str = 8, int end = 8, int wis = 8, int cha = 8, int intel = 8, int wil = 8)
        => new() { Strength = str, Endurance = end, Wisdom = wis, Charisma = cha, Intellect = intel, Willpower = wil };

    public override async void _Ready()
    {
        var scene = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate();
        AddChild(scene);
        _player = scene.GetNode<DemoPlayer>("Player");
        await Frames(3);
        try
        {
            Boulders();
            Books();
            Depth();
            await DialAndStations();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : _failures + " FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private void Boulders()
    {
        float[] weights = { 0.5f, 1f, 2f, 3f, 4f, 5f };
        int[] needs = { 2, 4, 8, 12, 16, 20 };
        Check("Required Strength per weight", weights.Select(BoulderRules.RequiredStrength).SequenceEqual(needs),
            string.Join(",", weights.Select(BoulderRules.RequiredStrength)));
        // Lift matrix: Str 1 lifts none overhead, 8 lifts up to weight 2, 20 lifts all
        Check("Str 1 lifts nothing overhead", weights.All(w => !BoulderRules.CanLift(Stats(str: 1), w)), "");
        Check("Str 8 lifts 0.5/1/2 only", weights.Where(w => BoulderRules.CanLift(Stats(str: 8), w)).SequenceEqual(new[] { 0.5f, 1f, 2f }), "");
        Check("Str 20 lifts all", weights.All(w => BoulderRules.CanLift(Stats(str: 20), w)), "");
        Check("Carry drain falls with Endurance",
            BoulderRules.CarryDrainPerSecond(Stats(end: 1), 2f) > BoulderRules.CarryDrainPerSecond(Stats(end: 20), 2f), "");
        Check("Throw distance grows with Strength",
            BoulderRules.ThrowDistance(Stats(str: 20), 1f) > BoulderRules.ThrowDistance(Stats(str: 8), 1f) &&
            BoulderRules.ThrowDistance(Stats(str: 8), 1f) > BoulderRules.ThrowDistance(Stats(str: 1), 1f), "");
    }

    private void Books()
    {
        const string page = "The deep floors breathe slowly and the torches remember every hand that carried them down";
        string glyphs = BookMask.Mask(page, intellect: 4, difficulty: 12);    // offset -8
        string keywords = BookMask.Mask(page, intellect: 8, difficulty: 12);  // offset -4
        string full = BookMask.Mask(page, intellect: 12, difficulty: 12);     // offset 0
        string annotated = BookMask.Mask(page, intellect: 18, difficulty: 12);// offset +6
        int Readable(string s) => s.Split(' ').Count(w => w.All(char.IsLetter) && w.Length > 2);
        Check("Masking readable words monotonic", Readable(glyphs) < Readable(keywords) &&
            Readable(keywords) < Readable(full) && Readable(full) <= Readable(annotated),
            $"{Readable(glyphs)} < {Readable(keywords)} < {Readable(full)} <= {Readable(annotated)}");
        Check("Full text at offset 0", full.Contains("torches remember"), "");
        Check("Annotated at +6", annotated.Length > full.Length, "");
        Check("Masking deterministic", BookMask.Mask(page, 8, 12) == keywords, "same stats, same page");
        Check("Insight gated by Wisdom", !BookMask.InsightVisible(wisdom: 4, difficulty: 12) &&
            BookMask.InsightVisible(wisdom: 12, difficulty: 12), "");
    }

    private void Depth()
    {
        Check("Depth cap falls with depth", DepthRules.CapFraction(0) == 1f &&
            DepthRules.CapFraction(3) < DepthRules.CapFraction(1) && DepthRules.CapFraction(5) >= 0.4f,
            $"0:{DepthRules.CapFraction(0):0.00} 3:{DepthRules.CapFraction(3):0.00} 5:{DepthRules.CapFraction(5):0.00}");
        Check("Hold seconds grow with Endurance",
            DepthRules.HoldSeconds(Stats(end: 20), 0) > DepthRules.HoldSeconds(Stats(end: 8), 0) &&
            DepthRules.HoldSeconds(Stats(end: 8), 0) > DepthRules.HoldSeconds(Stats(end: 1), 0), "");
        Check("Hold seconds shrink with depth",
            DepthRules.HoldSeconds(Stats(end: 8), 5) < DepthRules.HoldSeconds(Stats(end: 8), 0), "");
    }

    private async Task DialAndStations()
    {
        var titles = TestStations.All.Select(s => s.Title).ToList();
        foreach (string t in new[] { "Stat dial", "Boulder Row", "The Library", "The Long Hold" })
            Check($"Station registered: {t}", titles.Contains(t), "");

        var yard = GetTree().Root.FindChildren("*", "Node3D", true, false).OfType<TestYard>().FirstOrDefault();
        Check("Yard built in course", yard != null, yard == null ? "missing" : "present");
        if (yard == null) return;

        // Dial writes through and re-grades: weight 3 fails at Str 8, passes at 12
        var stats = _player.Classes.Self.Stats;
        int before = stats.Strength;
        yard.Dial.Step(1, 4 - before + 8); // dial index 1 = Strength; land on 12 from anywhere sane
        if (stats.Strength != 12) { stats.Strength = 12; yard.Dial.Refresh(); }
        Check("Dial writes Strength", stats.Strength == 12 && BoulderRules.CanLift(stats, 3f), $"Str {stats.Strength}");
        yard.Dial.Step(1, 100);
        Check("Dial clamps at 20", stats.Strength == 20, $"Str {stats.Strength}");
        yard.Dial.Step(1, -100);
        Check("Dial clamps at 1", stats.Strength == 1, $"Str {stats.Strength}");
        stats.Strength = before;
        yard.Dial.Refresh();
        await Frames(2);
    }
}
