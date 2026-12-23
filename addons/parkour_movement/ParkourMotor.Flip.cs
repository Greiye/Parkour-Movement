using System;
using Godot;

namespace ParkourMovement;

public enum FlipKind { Back, SideLeft, SideRight }

// Backflips and side aerials: a committed hop whose direction can't be changed in the air.
public partial class ParkourMotor
{
    [ExportGroup("Flip")]
    [Export] public StringName FlipAction { get; set; } = "flip";
    [Export] public float FlipUp { get; set; } = 5.4f;
    [Export] public float BackflipSpeed { get; set; } = 2f;
    [Export] public float SideAerialSpeed { get; set; } = 3.5f;

    public event Action<FlipKind> FlipStarted;
    public event Action FlipEnded;

    public bool IsFlipping { get; private set; }
    public FlipKind Flip { get; private set; }
    public float FlipProgress => Mathf.Clamp(_flipTime / _flipAirTime, 0f, 1f); // reaches 1 on landing level with the takeoff

    private static readonly float Gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private float _flipTime;
    private float _flipAirTime = 1f;
    private Vector3 _flipVelocity;

    // Sideways input gives a side aerial, anything else a backflip.
    private bool TryStartFlip(AgilityRow row, Vector3 wishDir, ref StepResult result)
    {
        if (!Input.IsActionJustPressed(FlipAction)) return false;
        Vector3 right = Flat(Body.GlobalBasis.X).Normalized();
        float side = wishDir.Dot(right);
        bool aerial = Mathf.Abs(side) > 0.6f;
        if (!row.Has(aerial ? Maneuver.SideAerial : Maneuver.Backflip)) return false;
        if (Hit(Body.GlobalPosition + Vector3.Up * 1.7f, Vector3.Up, 1.6f, out _)) return false; // needs headroom

        Flip = !aerial ? FlipKind.Back : side > 0f ? FlipKind.SideRight : FlipKind.SideLeft;
        _flipVelocity = aerial ? right * Mathf.Sign(side) * SideAerialSpeed * row.MoveSpeed
            : Flat(Body.GlobalBasis.Z).Normalized() * BackflipSpeed * row.MoveSpeed;
        _flipTime = 0f;
        _flipAirTime = Mathf.Max(2f * FlipUp / Gravity, 0.1f);
        _dashTimer = 0f;
        IsFlipping = true;
        result.Velocity = _flipVelocity + Vector3.Up * FlipUp;
        result.JumpConsumed = true;
        FlipStarted?.Invoke(Flip);
        return true;
    }

    private bool StepFlip(float dt, bool onFloor, ref StepResult result)
    {
        _flipTime += dt;
        if (onFloor && _flipTime > 0.1f) { EndFlip(); return false; }
        if (_flipTime > _flipAirTime + 0.15f) { EndFlip(); return false; } // dropping off an edge: hand control back
        result.Velocity = new Vector3(_flipVelocity.X, result.Velocity.Y, _flipVelocity.Z);
        result.JumpConsumed = true;
        _lastFallSpeed = Mathf.Max(_lastFallSpeed, -result.Velocity.Y);
        return true;
    }

    private void EndFlip()
    {
        if (!IsFlipping) return;
        IsFlipping = false;
        FlipEnded?.Invoke();
    }
}
