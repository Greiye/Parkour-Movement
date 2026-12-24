using System;
using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// The layers a game can take. Ordinary movement (walk, run, sprint, jump, step up, crouch, prone, falling) is always there;
// the rest is switched on ParkourMotor.Moves, in the inspector or in code. A move whose layer is off can't happen at any
// agility, and its button does nothing.
[Flags]
public enum MoveSet
{
    Movement = 0,
    Climbing = 1,       // mantle, ledges, poles, bars, pipes, zip lines
    Parkour = 2,        // vaults, slides, rolls, dashes, wall moves, leaps, balance, squeezing
    Freerunning = 4,    // flips, cartwheels, handsprings, handstands and wallspins
    All = Climbing | Parkour | Freerunning,
}

public partial class ParkourMotor
{
    [ExportGroup("Move sets")]
    [Export(PropertyHint.Flags, "Climbing:1,Parkour:2,Freerunning:4")] public MoveSet Moves { get => _moves; set { _moves = value; _allowed = -1; } }
    // Exceptions, one move at a time: e.g. Climbing plus Vault, or everything but Dash
    [Export] public Godot.Collections.Array<Maneuver> AlsoAllow { get; set; } = new();
    [Export] public Godot.Collections.Array<Maneuver> NeverAllow { get; set; } = new();

    public static MoveSet SetOf(Maneuver m) => m switch
    {
        Maneuver.Mantle or Maneuver.LedgeGrab or Maneuver.LedgeJump or Maneuver.PoleClimb or Maneuver.BarSwing or Maneuver.ZipLine => MoveSet.Climbing,
        Maneuver.Backflip or Maneuver.SideAerial or Maneuver.RoundOff or Maneuver.FrontFlip or Maneuver.WallSpin
            or Maneuver.Cartwheel or Maneuver.OneHandCartwheel or Maneuver.Handstand or Maneuver.KipUp or Maneuver.Handspring or Maneuver.Webster
            or Maneuver.GiantSwing or Maneuver.Flyaway or Maneuver.Layout or Maneuver.KongSpring or Maneuver.ReleaseMove or Maneuver.Twist => MoveSet.Freerunning,
        _ => MoveSet.Parkour,
    };

    // Arms that can't carry the body: no climbing until they can
    public bool WeakArms { get => _weakArms; set { if (_weakArms != value) (_weakArms, _allowed) = (value, -1); } }
    private bool _weakArms;

    // Limbs that can't be used, 0 to 2 of each. One arm still does a cartwheel, one leg still flips but not off a run, and no legs still leave the hands to walk on.
    public int HurtArms { get => _hurtArms; set { if (_hurtArms != value) (_hurtArms, _allowed) = (value, -1); } }
    public int HurtLegs { get => _hurtLegs; set { if (_hurtLegs != value) (_hurtLegs, _allowed) = (value, -1); } }
    private int _hurtArms, _hurtLegs;

    private bool Fit(Maneuver m) => HurtArms == 0 && HurtLegs == 0 || SetOf(m) != MoveSet.Freerunning || m switch
    {
        Maneuver.Handstand => HurtArms == 0,
        Maneuver.GiantSwing or Maneuver.Flyaway or Maneuver.ReleaseMove => HurtArms == 0,
        Maneuver.Cartwheel or Maneuver.Handspring or Maneuver.KongSpring or Maneuver.KipUp => HurtArms == 0 && HurtLegs < 2,
        Maneuver.OneHandCartwheel => HurtArms < 2 && HurtLegs < 2,
        Maneuver.Webster => HurtLegs == 0,
        _ => HurtLegs < 2,
    };

    public bool Allows(MoveSet set) => (Moves & set) == set && !(WeakArms && (set & MoveSet.Climbing) != 0);
    public bool Allows(Maneuver m) => !NeverAllow.Contains(m) && Fit(m) && (Allows(SetOf(m)) || AlsoAllow.Contains(m));

    private MoveSet _moves = MoveSet.All;
    private AgilityRow _allowedRow, _allowedRowOf;
    private long _allowed = -1, _allowedKey;    // one bit per move

    private void RefreshAllowed()
    {
        _allowed = 0;
        foreach (var m in _maneuvers) if (Allows(m)) _allowed |= 1L << (int)m;
    }

    // The row without the moves this game leaves out
    private AgilityRow Allowed(AgilityRow row)
    {
        if (_allowed < 0) RefreshAllowed();
        if (_allowedRowOf == row && _allowedKey == _allowed) return _allowedRow;
        (_allowedRowOf, _allowedKey) = (row, _allowed);
        var kept = new HashSet<Maneuver>();
        foreach (var m in row.Unlocked) if ((_allowed & 1L << (int)m) != 0) kept.Add(m);
        return _allowedRow = kept.Count == row.Unlocked.Count ? row : row with { Unlocked = kept };
    }

    private static readonly Maneuver[] _maneuvers = Enum.GetValues<Maneuver>();
}
