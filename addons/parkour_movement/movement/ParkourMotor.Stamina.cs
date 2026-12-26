using System;
using Godot;

namespace ParkourMovement;

// Stamina. Forgiving: it never refuses or fails a move. Sprinting and hard moves use it up; out of breath, a sprint
// drops to a fast run until some has come back, which it does even while running.
public partial class ParkourMotor
{
    [ExportGroup("Stamina")]
    [Export] public bool UseStamina { get; set; } = true;
    [Export] public float StaminaUse { get; set; } = 1f;            // 2 tires twice as fast
    [Export] public float SprintSeconds { get; set; } = 20f;        // a fresh sprint at normal agility: about 9 s at 1, 60 s at 20
    [Export] public float StaminaRecovery { get; set; } = 5f;       // seconds to a full recovery standing still; running takes 3 times as long

    public event Action Winded;
    public event Action CaughtBreath;

    public float Stamina { get; private set; } = 1f;

    private float _staminaCeiling = 1f;
    // Cap on how far stamina can recover (e.g. lowered with dungeon depth). 1 = no cap, the old behaviour.
    // Lowering it below the current stamina brings stamina down to it at once.
    public float StaminaCeiling
    {
        get => _staminaCeiling;
        set { _staminaCeiling = Mathf.Clamp(value, 0.1f, 1f); Stamina = Mathf.Min(Stamina, _staminaCeiling); }
    }
    public bool IsWinded { get; private set; }
    public float Exertion => UseStamina ? 1f - Stamina : 0f;        // for breathing

    private float _sprintLeft = 1f, _rest;

    public ParkourMotor()
    {
        void Cost(float part) => Tire(part);
        WallKicked += () => Cost(0.05f);
        WallClimbStarted += () => Cost(0.08f);
        WallRunStarted += () => Cost(0.05f);
        MantleStarted += () => Cost(0.05f);
        LedgeClimbStarted += () => Cost(0.06f);
        LedgeJumped += () => Cost(0.06f);
        VaultStarted += () => Cost(0.02f);
        Dashed += () => Cost(0.04f);
        CatLeaped += () => Cost(0.05f);
        FlipStarted += _ => Cost(0.05f);
    }

    // How long this character lasts compared with a normal one: 0.45 at rating 1, 1 at 8, 3 at 20
    private float Fitness => Row.Rating <= 8 ? Mathf.Lerp(0.45f, 1f, (Row.Rating - 1) / 7f) : Mathf.Lerp(1f, 3f, (Row.Rating - 8) / 12f);

    public float SprintLasts => SprintSeconds * Fitness / StaminaUse;       // seconds of flat-out running in a full tank

    // Use up some stamina, as a share of a normal character's. Call it from your own code too, e.g. for a heavy swing.
    public void Tire(float part)
    {
        if (!UseStamina) return;
        Stamina = Mathf.Max(0f, Stamina - part * StaminaUse / Fitness);
        _rest = 0f;
        if (Stamina > 0f || IsWinded) return;
        IsWinded = true;
        Winded?.Invoke();
    }

    public void RestoreStamina() => (Stamina, IsWinded, _sprintLeft) = (StaminaCeiling, false, 1f);

    private void UpdateStamina(float dt)
    {
        if (!UseStamina) { RestoreStamina(); return; }
        float speed = Flat(Body.Velocity).Length();
        _rest += dt;
        if (Body.IsOnFloor() && !InMove && speed > ScaleGroundSpeed(CrashSpeed)) Tire(dt / SprintSeconds);
        else if (_rest > 0.4f && !IsGripping)
            Stamina = Mathf.Min(StaminaCeiling, Stamina + dt / StaminaRecovery / Mathf.Lerp(1f, 3f, Mathf.Clamp(speed / Mathf.Max(ScaleGroundSpeed(5f), 0.1f), 0f, 1f)));
        if (IsWinded && Stamina > 0.3f) { IsWinded = false; CaughtBreath?.Invoke(); }
        _sprintLeft = Mathf.MoveToward(_sprintLeft, IsWinded ? 0f : 1f, dt * 1.2f);
    }

    private float SprintBoost => Mathf.Lerp(Mathf.Min(1.08f, Row.SprintSpeed), Row.SprintSpeed, _sprintLeft);
}
