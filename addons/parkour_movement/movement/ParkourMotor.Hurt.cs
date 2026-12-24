using System;
using Godot;

namespace ParkourMovement;

// What mistakes cost. The motor has no health of its own: it says how much something hurt, and the host takes it off.
// A landing hurts by how fast it is and how far the drop was; a roll takes most of it away.
public partial class ParkourMotor
{
    [ExportGroup("Getting hurt")]
    [Export] public bool FallDamage { get; set; } = true;
    [Export] public float SafeFallSpeed { get; set; } = 7.6f;       // m/s at rating 8: about a 3 m drop
    [Export] public float HurtPerSpeed { get; set; } = 4.5f;        // for each m/s above that
    [Export] public float HurtPerMetre { get; set; } = 0.06f;       // and this much more of it for every metre dropped
    [Export] public float RollSaves { get; set; } = 0.7f;           // the share a landing roll takes away
    [Export] public float StumbleHurts { get; set; } = 2f;
    [Export] public float FallHurts { get; set; } = 4f;             // going down on level ground
    [Export] public float CrashHurts { get; set; } = 6f;            // sprinting into a wall, besides the ragdoll's knocks

    public event Action<float, string> Hurt;                        // out of 100, and what did it

    private void Pain(float amount, string cause)
    {
        if (FallDamage && amount >= 0.5f) Hurt?.Invoke(Mathf.Round(amount), cause);
    }

    private void HurtByLanding(float speed)
    {
        Pain(LandingHurt(speed, Mathf.Max(0f, _takeoffY - Body.GlobalPosition.Y)) * (IsRolling ? 1f - RollSaves : 1f), "landing");
    }

    private float LandingHurt(float speed, float drop) => Mathf.Max(0f, speed - SafeFallSpeed - 0.08f * (Row.Rating - AgilityTable.Normal)) * HurtPerSpeed * (1f + HurtPerMetre * drop);

    // The same for a body that comes down limp, less whatever its knocks have already cost
    internal void HurtByFall(float speed)
    {
        float hurt = LandingHurt(speed, speed * speed / 19.6f);
        if (hurt <= _knockHurt) return;
        Pain(hurt - _knockHurt, "landing");
        _knockHurt = hurt;
    }

    // One ragdoll hurts as much as its worst knock, however often it bounces. The head counts for more.
    internal void HurtByKnock(string part, float speed)
    {
        if (part is not ("Hips" or "Chest" or "Head")) return;
        float hurt = Mathf.Max(0f, speed - 4.5f) * (part == "Head" ? 5f : 4f);
        if (hurt <= _knockHurt) return;
        Pain(hurt - _knockHurt, part == "Head" ? "knock on the head" : "impact");
        _knockHurt = hurt;
    }

    private float _knockHurt;
}
