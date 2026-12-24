using System;
using Godot;
using ParkourWeapons;

// Headless test of weapon familiarity's rules.
// Run: godot --headless --path . res://tests/familiarity_test.tscn
public partial class FamiliarityTest : Node
{
    private const string Pistol = WeaponFamiliarity.Pistol, Knife = WeaponFamiliarity.Knife, Daggers = WeaponFamiliarity.Daggers, Hammer = WeaponFamiliarity.Hammer;
    private int _failures;

    public override void _Ready()
    {
        try
        {
            Learning();
            Practice();
            Rates();
            Family();
            Weight();
            Parts();
            Exact();
            Skills();
            Circle();
            Effects();
        }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private static WeaponFamiliarity After(int attacks, bool hit = true, GainRate rate = GainRate.Normal, float speed = 1f)
    {
        var known = new WeaponFamiliarity { Rate = rate };
        if (speed != 1f) known.LearnSpeed[WeaponFamily.Blades] = speed;
        for (int i = 0; i < attacks; i++) known.Earn(Knife, 10f, hit);
        return known;
    }

    private void Learning()
    {
        Check("300 light hits master a weapon, 299 don't", After(300).Level(Knife) == 1f && After(299).Level(Knife) < 1f, $"{After(299).Level(Knife):0.000}");
        Check("A quarter takes 30 hits, half takes 95", Near(After(30).Level(Knife), 0.25f, 0.005f) && Near(After(95).Level(Knife), 0.5f, 0.005f), $"{After(30).Level(Knife):0.000}, {After(95).Level(Knife):0.000}");
        Check("A class learns its own weapons faster", After(200, speed: 1.5f).Level(Knife) == 1f && After(199, speed: 1.5f).Level(Knife) < 1f, "200 hits at 1.5x");
        Check("Each weapon is learned on its own", After(300).Level(Pistol) == 0f, "pistol untouched");
        Check("Mastery is the end", After(400).Xp[Knife] == WeaponFamiliarity.MaxXp, "no XP past it");
        Check("Levels have names", After(0).LevelName(Knife) == "Unfamiliar" && After(31).LevelName(Knife) == "Learning" && After(95).LevelName(Knife) == "Comfortable" && After(300).LevelName(Knife) == "Mastered", "four checked");
    }

    private void Practice()
    {
        Check("Misses alone reach 25% in 60 attacks and stop", After(59, false).Level(Knife) < 0.25f && Near(After(60, false).Level(Knife), 0.25f) && Near(After(500, false).Level(Knife), 0.25f), $"{After(500, false).Level(Knife):0.000}");
        var known = After(500, false);
        known.Earn(Knife, 10f, true);
        Check("After that a hit still teaches", known.Level(Knife) > 0.253f, $"{known.Level(Knife):0.000}");
        known = After(100);
        float before = known.Level(Knife);
        known.Earn(Knife, 10f, false);
        Check("A miss never costs anything", known.Level(Knife) == before, $"{before:0.000}");
    }

    private void Rates()
    {
        Check("x10 takes 30 hits, x100 takes 3", After(30, rate: GainRate.X10).Level(Knife) == 1f && After(29, rate: GainRate.X10).Level(Knife) < 1f && After(3, rate: GainRate.X100).Level(Knife) == 1f && After(2, rate: GainRate.X100).Level(Knife) < 1f, "exactly");
        Check("A miss at x100 stops at 25% too", Near(After(5, false, GainRate.X100).Level(Knife), 0.25f), "0.25");
        var known = After(95);
        float half = known.Level(Knife);
        known.Rate = GainRate.Off;
        known.Earn(Knife, 10f, true);
        Check("Off freezes it", known.Level(Knife) == half, $"{half:0.000}");
        known.Rate = GainRate.Max;
        known.Earn(Knife, 10f, true);
        bool max = known.Level(Knife) == 1f && known.Level(Pistol) == 1f;
        known.Rate = GainRate.Normal;
        Check("Max masters everything, and gives back what was earned", max && known.Level(Knife) == half && known.Level(Pistol) == 0f, $"{known.Level(Knife):0.000}");
    }

    private void Family()
    {
        var known = After(300);
        known.Drawn(Daggers);
        known.Drawn(Pistol);
        Check("Half carries over within a family only", Near(known.Level(Daggers), 0.5f) && known.Level(Pistol) == 0f, $"daggers {known.Level(Daggers):0.000}");
        known.Drawn(Daggers);
        known.Drawn(Knife);
        Check("Drawing again adds nothing", Near(known.Level(Daggers), 0.5f) && known.Level(Knife) == 1f, "same");
        known.Earn(Daggers, 10f, true);
        Check("The next hit counts", known.Level(Daggers) > 0.502f, $"{known.Level(Daggers):0.000}");
    }

    private void Weight()
    {
        WeaponFamiliarity Modded(float kg) { var k = new WeaponFamiliarity(); k.SetWeight(Pistol, 1f); k.SetLevel(Pistol, 0.6f); k.SetWeight(Pistol, kg); return k; }
        Check("10% weight costs 5 points, 20% costs 10, never more than 15", Near(Modded(1.1f).Level(Pistol), 0.55f) && Near(Modded(1.2f).Level(Pistol), 0.5f) && Near(Modded(2f).Level(Pistol), 0.45f), "0.55, 0.50, 0.45");
        Check("Lighter costs the same", Near(Modded(0.8f).Level(Pistol), 0.5f), "0.50");
        var known = Modded(1.2f);
        known.SetWeight(Pistol, 1f);
        Check("Taking the mod off gives it straight back", Near(known.Level(Pistol), 0.6f), $"{known.Level(Pistol):0.000}");
        known.SetWeight(Pistol, 1.2f);
        for (int i = 0; i < 30; i++) known.Earn(Pistol, 10f, false);
        Check("30 attacks, even misses, adjust to the weight", known.LostToWeight(Pistol) < 0.01f && Near(known.Learned(Pistol), 0.6f), $"{known.LostToWeight(Pistol):0.000} left");
        known = Modded(1.2f);
        known.Rate = GainRate.Off;
        known.Earn(Pistol, 10f, true);
        Check("Off doesn't adjust to weight", Near(known.LostToWeight(Pistol), 0.1f), $"{known.LostToWeight(Pistol):0.000}");
        known = new WeaponFamiliarity();
        known.SetWeight(Pistol, 1f);
        known.SetWeight(Pistol, 1.2f);
        Check("Never below nothing", known.Level(Pistol) == 0f, "0");
        known.Reset();
        Check("Reset forgets the old weight", known.LostToWeight(Pistol) == 0f, "0");
        var saved = new WeaponFamiliarity();
        saved.UsedToWeight[Pistol] = 1f;
        saved.SetWeight(Pistol, 1.1f);
        Check("A loaded save keeps the weight it was used to", Near(saved.LostToWeight(Pistol), 0.05f), $"{saved.LostToWeight(Pistol):0.000}");
    }

    private void Parts()
    {
        WeaponFamiliarity Fitted(float level, params string[] changed)
        {
            var k = new WeaponFamiliarity();
            foreach (var slot in new[] { "sight", "grip", "barrel" }) k.SetPart(Pistol, slot, "stock");
            k.SetLevel(Pistol, level);
            foreach (var slot in changed) k.SetPart(Pistol, slot, "new");
            return k;
        }
        Check("Each changed part costs 5 points", Near(Fitted(0.6f).Level(Pistol), 0.6f) && Near(Fitted(0.6f, "sight").Level(Pistol), 0.55f) && Near(Fitted(0.6f, "sight", "grip", "barrel").Level(Pistol), 0.45f), "0.60, 0.55, 0.45");
        var known = Fitted(0.6f, "sight");
        known.SetPart(Pistol, "sight", "stock");
        Check("The old part back gives it back", Near(known.Level(Pistol), 0.6f), $"{known.Level(Pistol):0.000}");
        known.SetPart(Pistol, "sight", "new");
        for (int i = 0; i < 40; i++) known.Earn(Pistol, 10f, false);
        Check("Use adjusts the hands to the new part", known.LostToParts(Pistol) == 0f && known.UsedToParts[(Pistol, "sight")] == "new", $"{known.LostToParts(Pistol):0.000} left");
        known.SetPart(Pistol, "sight", "stock");
        Check("And then the old one is the strange one", Near(known.LostToParts(Pistol), 0.05f), $"{known.LostToParts(Pistol):0.000}");
        known = Fitted(0.6f, "sight");
        known.SetWeight(Pistol, 1f);
        known.SetWeight(Pistol, 1.1f);
        Check("On top of its weight, and never below nothing", Near(known.Level(Pistol), 0.5f) && Fitted(0.02f, "sight").Level(Pistol) == 0f, $"{known.Level(Pistol):0.000}");
    }

    private void Exact()
    {
        string other = WeaponItem.New(Weapon.Knife).Id, taken = WeaponItem.New(Weapon.Knife).Id;
        Check("Every weapon has its own name and its kind's family", other != taken && WeaponFamiliarity.KindOf(other) == Knife && WeaponFamiliarity.FamilyOf(other) == WeaponFamily.Blades && WeaponItem.Own(Weapon.Knife).Id == Knife, other);
        var known = After(300);
        known.Earn(other, 10f, true);
        Check("Another knife is learned on its own", known.Level(other) < 0.2f && known.Level(Knife) == 1f, $"{known.Level(other):0.000}");
        known.Drawn(other);
        Check("With half carried over from the first", Near(known.Level(other), 0.5f), $"{known.Level(other):0.000}");
        known.TakenFromEnemy(taken);
        known.Drawn(taken);
        Check("One taken from an enemy starts at nothing", known.Level(taken) == 0f, $"{known.Level(taken):0.000}");
        known.Earn(taken, 10f, true);
        Check("And is learned with use", known.Level(taken) > 0f, $"{known.Level(taken):0.000}");
        known.TakenFromEnemy(Knife);
        known.Drawn(Knife);
        Check("Even one that was mastered before", known.Level(Knife) == 0f, "0");
    }

    private void Skills()
    {
        var known = new WeaponFamiliarity { SkillSpeed = weapon => WeaponFamiliarity.IsHeavy(weapon) ? 1.5f : 0.5f };
        known.Earn(Hammer, 10f, true);
        known.Earn(Knife, 10f, true);
        Check("Skills set the speed, heavy and light apart", Near(known.Xp[Hammer], 15f) && Near(known.Xp[Knife], 5f), $"{known.Xp[Hammer]}, {known.Xp[Knife]}");
    }

    private void Circle()
    {
        var known = new WeaponFamiliarity();
        float fresh = known.Spread(Pistol);
        known.SetLevel(Pistol, 0.5f);
        float half = known.Spread(Pistol);
        known.SetLevel(Pistol, 1f);
        Check("The shot circle shrinks from 3 degrees to 0.4", Near(fresh, 3f) && Near(half, 1.095f, 0.002f) && Near(known.Spread(Pistol), 0.4f), $"{fresh:0.00}, {half:0.00}, {known.Spread(Pistol):0.00}");
    }

    private void Effects()
    {
        var known = new WeaponFamiliarity();
        Check("New: twice the kick, a quarter slower, weaker", Near(known.Kick(Knife), 2f) && Near(known.Time(Knife), 1.25f) && Near(known.Damage(Knife), 0.87f, 0.001f), $"{known.Damage(Knife):0.000}");
        known.SetLevel(Knife, 0.5f);
        known.SetLevel(Pistol, 0.5f);
        Check("Half: exactly as without it", Near(known.Kick(Knife), 1f) && Near(known.Time(Knife), 1f) && Near(known.Damage(Knife), 1f) && Near(known.Arc(Knife), 1f), "all 1");
        known.Rate = GainRate.Max;
        Check("Mastered: half the kick, a fifth faster, stronger", Near(known.Kick(Knife), 0.5f) && Near(known.Time(Knife), 0.8f) && Near(known.Damage(Knife), 1.15f), "0.5, 0.8, 1.15");
        Check("A gun never hits harder", known.Damage(Pistol) == 1f, "1");
    }

    private static bool Near(float a, float b, float within = 0.0005f) => Mathf.Abs(a - b) <= within;

    private void Check(string name, bool passed, string detail)
    {
        if (!passed) _failures++;
        GD.Print($"{(passed ? "PASS" : "FAIL")}  {name}: {detail}");
    }
}
