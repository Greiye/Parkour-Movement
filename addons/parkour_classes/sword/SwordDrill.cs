using System;
using Godot;

namespace ParkourClasses;

// What an enemy does with a sword: shows which side it will cut from, cuts, then puts its blade where the other one's is, a little late.
public sealed class SwordDrill
{
    // Right, left, overhead, the four corners, and a thrust. From the holder's side
    public static readonly Vector2[] AllSides = [new(1f, 0f), new(-1f, 0f), new(0f, 1f), new(0.7f, 0.7f), new(-0.7f, 0.7f), new(0.7f, -0.7f), new(-0.7f, -0.7f), new(0f, -1f), Vector2.Zero];

    public Sword Sword { get; init; }
    public bool On { get; set; } = true;
    public Vector2[] Sides { get; set; } = AllSides;
    public bool InTurn { get; set; }                // one after the other, rather than any
    public bool Guards { get; set; } = true;
    public bool Attacks { get; set; } = true;
    public float Every { get; set; } = 1.8f;        // seconds between cuts
    public float Shown { get; set; } = 0.55f;       // seconds a side is held before the cut
    public float Reach { get; set; } = 2.3f;
    public float Slowness { get; set; } = 0.22f;    // seconds behind the other's blade
    public float Reads { get; set; } = 0.6f;        // the chance that it sees in time where a cut comes from, 0..1
    public float Fooled { get; set; } = 0.15f;       // of that, what is left just after a feint
    public Vector2? Coming { get; private set; }    // the side of the cut on its way

    private float _wait = 1f, _show, _pull;
    private int _next;
    private Vector2 _guard;
    private SwordState _theirs;
    private float _wary;                            // seconds the last feint still tells
    private Vector2? _wrong;                        // where it takes this one to be coming from, when it is mistaken

    public void Tick(float dt, Combatant foe)
    {
        if (!On) return;
        if (!Sword.Drawn || Sword.Fighter.Stunned > 0f || Sword.Fighter.HeldBy != null) { Coming = null; Sword.Steering = false; _wait = Mathf.Max(_wait, 0.5f); return; }
        if (Sword.IsCaught && (_pull += dt) > 0.2f) { _pull = 0f; Sword.Swing(); }
        if (Sword.IsBusy) { Coming = Sword.State is SwordState.WindUp or SwordState.Swing ? Coming : null; _wait = Every; return; }
        bool near = foe != null && foe.IsAlive && foe.Body.GlobalPosition.DistanceTo(Sword.Fighter.Body.GlobalPosition) < Reach;
        if (Coming is { } side)
        {
            (Sword.Steering, Sword.Steer) = (true, side);
            if ((_show -= dt) > 0f) return;
            if (near) Sword.Swing(); else Coming = null;
            _wait = Every;
            return;
        }
        if (foe?.Sword is { Drawn: true } blade) Look(blade, dt);
        Vector2 goal = near && Guards && _wrong is { } guess ? guess : near && Guards && foe.Sword is { Drawn: true } other && (other.Steering || other.IsBusy) ? new(-other.Spot.X, other.Spot.Y) : Vector2.Zero;
        _guard = _guard.Lerp(goal, 1f - Mathf.Exp(-dt / Slowness));
        (Sword.Steering, Sword.Steer) = (near && Guards, _guard);
        if (!near || !Attacks || (_wait -= dt) > 0f) return;
        Coming = Sides[InTurn ? _next++ % Sides.Length : GD.RandRange(0, Sides.Length - 1)];
        _show = Shown;
    }

    // Any side well away from the right one
    private static Vector2 Mistaken(Vector2 right)
    {
        Vector2 guess;
        do guess = AllSides[GD.RandRange(0, AllSides.Length - 2)]; while (guess.Dot(right) > 0.3f);
        return guess;
    }

    // Once for each cut it makes up its mind, and a cut that never came leaves it guessing for a moment
    private void Look(Sword blade, float dt)
    {
        var now = blade.State;
        if (_theirs == SwordState.WindUp && now is SwordState.Ready or SwordState.Recover) _wary = 0.8f;
        else _wary -= dt;
        if (now == SwordState.WindUp && _theirs != SwordState.WindUp) _wrong = GD.Randf() > Reads * (_wary > 0f ? Fooled : 1f) ? Mistaken(new(-blade.Side.X, blade.Side.Y)) : null;
        else if (!blade.IsBusy) _wrong = null;
        _theirs = now;
    }
}
