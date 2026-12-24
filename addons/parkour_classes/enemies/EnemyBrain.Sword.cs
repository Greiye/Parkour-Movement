using Godot;

namespace ParkourClasses;

// The right stick of an enemy with a sword out, and its hands when the blades are bound.
public sealed partial class EnemyBrain
{
    private Vector2 _spot, _from;
    private float _mash;
    private bool _wasPlaying;

    private void Fence(float dt)
    {
        var mine = _host.Sword;
        // On guard, where a cut from their blade would come, a little late. Attacking, any side
        if (_hands.Playing && !_wasPlaying) _from = SwordDrill.AllSides[GD.RandRange(0, SwordDrill.AllSides.Length - 1)];
        _wasPlaying = _hands.Playing;
        Vector2 goal = _guard <= 0f ? _from : Foe?.Sword is { Drawn: true } theirs ? new(-theirs.Spot.X, theirs.Spot.Y) : Vector2.Zero;
        _spot = _spot.Lerp(goal, 1f - Mathf.Exp(-dt / Mathf.Max(Tuning.Reaction * 0.5f, 0.05f)));
        _host.Pad.Look = _spot;

        if (mine.Other == null) { _mash = 0f; return; }
        // Bound. Out of the script's hands until it is over
        _hands.Stop();
        Doing = "blades bound";
        if ((_mash += dt) < 0.22f) return;
        _mash = 0f;
        var slot = mine.HasCaught ? PadSlot.B : PadSlot.X;
        _host.Pad.Down(slot);
        _host.Pad.Up(slot);
    }
}
