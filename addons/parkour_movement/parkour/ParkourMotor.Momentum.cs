using System;
using Godot;

namespace ParkourMovement;

// Momentum: clean moves and steady running build up speed, up to MomentumBonus; mistakes and stopping lose it.
// It feeds ScaleGroundSpeed, so the host needs no changes.
public partial class ParkourMotor
{
    [ExportGroup("Momentum")]
    [Export] public float MomentumBonus { get; set; } = 0.12f;          // extra speed at full momentum; 0 turns it off
    [Export] public float MomentumPerMove { get; set; } = 0.25f;        // the same move twice running counts for half
    [Export] public float MomentumPerSecond { get; set; } = 0.04f;      // from simply running
    [Export] public float MomentumDecay { get; set; } = 0.5f;           // per second, once slowed down

    public float Momentum { get; private set; }     // 0..1

    private string _lastMove = "";
    private float _slowTime;

    public override void _Ready()
    {
        VaultEnded += () => Gain("vault");
        MantleEnded += () => Gain("mantle");
        LedgeClimbEnded += () => Gain("ledge");
        Rolled += () => Gain("roll");
        SlideStarted += () => Gain("slide");
        WallKicked += () => Gain("kick");
        WallRunStarted += () => Gain("wallrun");
        FlipStarted += kind => Gain(kind.ToString());
        PrecisionLanded += () => Gain("precision");
        BarReleased += () => Gain("swing");
        ZipEnded += () => Gain("zip");
        CatLeaped += () => Gain("leap");
        TicTacked += () => Gain("tictac");
        CornerSwung += () => Gain("corner");
        Stumbled += () => LoseMomentum(1f);
        Fell += _ => LoseMomentum(1f);
    }

    private void Gain(string move)
    {
        if (!Allows(MoveSet.Parkour)) return;
        Momentum = Mathf.Min(1f, Momentum + MomentumPerMove * (move == _lastMove ? 0.5f : 1f) * (1f - Clumsiness));
        _lastMove = move;
        _slowTime = 0f;
    }

    // Also for your own setbacks, such as being hit: 1 loses all of it.
    public void LoseMomentum(float amount) => Momentum = Mathf.Max(0f, Momentum - amount);

    private void UpdateMomentum(float dt, bool onFloor)
    {
        bool busy = !onFloor || IsMantling || IsVaulting || IsOnLedge || IsHolding || IsLimbClimbing || IsPrecisionLanding || IsBalancing;
        if (busy) { _slowTime = 0f; return; }
        float speed = Flat(Body.Velocity).Length();
        if (speed > 4f) { _slowTime = 0f; Momentum = Mathf.Min(1f, Momentum + MomentumPerSecond * (1f - Clumsiness) * dt); return; }
        if ((_slowTime += dt) > 0.4f) LoseMomentum(MomentumDecay * dt);
    }
}
