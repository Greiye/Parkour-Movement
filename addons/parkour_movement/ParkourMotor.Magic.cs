using System;
using Godot;

namespace ParkourMovement;

// Moves no human could do are magic. The motor reports them; MagicVfx (or your own effect) shows them.
public partial class ParkourMotor
{
    [ExportGroup("Magic")]
    [Export] public float RealWallRunTime { get; set; } = 1f;       // a wall-run is magic past this many seconds
    [Export] public int RealWallKicks { get; set; } = 2;            // further kicks in one airtime are magic
    [Export] public float RealLedgeJump { get; set; } = 1.9f;       // longer ledge jumps are magic, metres

    public event Action<Vector3> MagicBurst;                        // direction of travel

    // True for as long as magic is carrying the character
    public bool IsMagicActive => IsDashing || (IsWallRunning && (_wallRunsUsed > 1 || _wallRunTimer > RealWallRunTime))
        || (IsLedgeJumping && _magicLeap);

    private bool _magicLeap;
    private bool _magicRun;

    private void Burst(Vector3 dir) => MagicBurst?.Invoke(dir.Normalized());

    private void CheckWallRunMagic(Vector3 along)
    {
        bool magic = IsWallRunning && IsMagicActive;
        if (magic && !_magicRun) Burst(along);
        _magicRun = magic;
    }
}
