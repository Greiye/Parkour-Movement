using System;
using Godot;

namespace ParkourMovement;

// Moves no human could do are magic. The motor reports them; MagicVfx (or your own effect) shows them.
public partial class ParkourMotor
{
    [ExportGroup("Magic")]
    // Off: one air dash, and wall kicks, wall-runs and ledge jumps stop at what a person could do
    [Export]
    public bool AllowMagic
    {
        get => _allowMagic;
        set { _allowMagic = value; if (!value && _magicDash) _dashTimer = 0f; }
    }
    [Export] public float RealWallRunTime { get; set; } = 0.7f;       // a wall-run is magic past this many seconds
    [Export] public int RealAirDashes { get; set; } = 1;           // further dashes in one airtime are magic
    [Export] public int RealWallKicks { get; set; } = 2;            // further kicks in one airtime are magic
    [Export] public float RealLedgeJump { get; set; } = 1.9f;       // longer ledge jumps are magic, metres

    public event Action<Vector3> MagicBurst;                        // direction of travel

    // True for as long as magic is carrying the character
    public bool IsMagicActive => (IsDashing && _magicDash) || (IsWallRunning && (_wallRunsUsed > 1 || _wallRunTimer > RealWallRunTime))
        || (IsLedgeJumping && _magicLeap);

    private bool _allowMagic;                                        // off unless the game asks for it
    private AgilityRow _realRow, _realRowOf;
    private (float, int, float, int) _realRowLimits;

    private AgilityRow RealRow()
    {
        var limits = (RealWallRunTime, RealWallKicks, RealLedgeJump, RealAirDashes);
        if (_realRowOf == FullRow && _realRowLimits == limits) return _realRow;
        (_realRowOf, _realRowLimits) = (FullRow, limits);
        return _realRow = FullRow with
        {
            AirDashes = Math.Min(FullRow.AirDashes, RealAirDashes),
            WallKicks = Math.Min(FullRow.WallKicks, RealWallKicks),
            WallRuns = Math.Min(FullRow.WallRuns, 1),
            WallRunTime = Math.Min(FullRow.WallRunTime, RealWallRunTime),
            LedgeJumpReach = Math.Min(FullRow.LedgeJumpReach, RealLedgeJump),
        };
    }

    private bool _magicLeap;
    private bool _magicDash;
    private bool _magicRun;

    private void Burst(Vector3 dir) => MagicBurst?.Invoke(dir.Normalized());

    private void CheckWallRunMagic(Vector3 along)
    {
        bool magic = IsWallRunning && IsMagicActive;
        if (magic && !_magicRun) Burst(along);
        _magicRun = magic;
    }
}
