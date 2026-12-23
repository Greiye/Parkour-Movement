using System;
using Godot;

namespace ParkourClasses;

public enum Landing { Splat, Crash, Thud }

// Keeps a grabbed body in its owner's arms, and flies it when thrown. Put it below the owner's body in the tree, so it runs
// after the owner has moved.
public partial class Hold : Node
{
    [Export] public float EscapeAt { get; set; } = 6f;
    [Export] public float EscapeRate { get; set; } = 1.5f;          // per second at full stamina, halved while pinned
    [Export] public float LongestHold { get; set; } = 6f;           // seconds without pinning
    [Export] public float PinCost { get; set; } = 22f;              // stamina per second
    [Export] public float GripBreakDamage { get; set; } = 12f;
    [Export] public float ThrowSpeed { get; set; } = 14.4f;
    [Export] public float ThrowTime { get; set; } = 0.4f;

    public Combatant Fighter { get; set; }
    public Combatant Victim { get; private set; }
    public bool Pinning { get; set; }
    public float Escape { get; private set; }
    public float HeldFor { get; private set; }

    public event Action Released;               // for any reason, throws included
    public event Action Broke;                  // the victim escaped
    public event Action<Landing> Landed;

    private readonly float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private Combatant _thrown;
    private Vector3 _flight;
    private float _flown;

    public override void _Ready() => Fighter.Struck += OnStruck;
    public override void _ExitTree() { Fighter.Struck -= OnStruck; Release(); EndFlight(); }

    private void OnStruck(HitInfo hit, HitResult result, float damage) { if (Victim != null && damage >= GripBreakDamage) Release(); }

    public bool Take(Combatant victim)
    {
        if (Victim != null || !victim.IsAlive || victim.HeldBy != null || victim.Carried || Fighter.Stunned > 0f) return false;
        Victim = victim;
        victim.HeldBy = Fighter;
        victim.Carried = true;
        victim.Guarding = false;
        Pinning = false;
        Escape = HeldFor = 0f;
        Ignore(victim, true);
        return true;
    }

    public void Release() => LetGo(false);

    public void Throw(Vector3 dir)
    {
        var body = Victim;
        if (body == null) return;
        LetGo(true);
        EndFlight();
        _thrown = body;
        _flight = new Vector3(dir.X, 0f, dir.Z).Normalized() * ThrowSpeed;
        _flown = 0f;
        body.Stunned = Mathf.Max(body.Stunned, ThrowTime + 0.1f);
    }

    private void LetGo(bool flying)
    {
        if (Victim is not { } victim) return;
        Victim = null;
        Pinning = false;
        Fighter.Resting = true;
        if (IsInstanceValid(victim))
        {
            victim.HeldBy = null;
            victim.Carried = flying;
            if (!flying) Ignore(victim, false);
        }
        Released?.Invoke();
    }

    private void Ignore(Combatant other, bool ignore)
    {
        if (!IsInstanceValid(other.Body) || !IsInstanceValid(Fighter.Body)) return;
        if (ignore) { other.Body.AddCollisionExceptionWith(Fighter.Body); Fighter.Body.AddCollisionExceptionWith(other.Body); }
        else { other.Body.RemoveCollisionExceptionWith(Fighter.Body); Fighter.Body.RemoveCollisionExceptionWith(other.Body); }
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (Victim != null) Carry(dt);
        if (_thrown != null) Fly(dt);
    }

    private void Carry(float dt)
    {
        if (!IsInstanceValid(Victim) || Victim.IsQueuedForDeletion() || !Victim.IsAlive || !Fighter.IsAlive || Fighter.Stunned > 0f) { Release(); return; }
        HeldFor += dt;
        Fighter.Resting = !Pinning;
        if (Pinning)
        {
            Fighter.Stamina = Mathf.Max(0f, Fighter.Stamina - PinCost * dt);
            Victim.Marked = Mathf.Max(Victim.Marked, 0.2f);
            if (Fighter.Stamina <= 0f) { Release(); return; }
        }
        else if (HeldFor > LongestHold) { Release(); return; }

        Escape += dt * EscapeRate * (Pinning ? 0.5f : 1f) * (0.6f + 0.4f * Victim.Stamina / 100f);
        if (Escape >= EscapeAt)
        {
            Victim.Invulnerable = Mathf.Max(Victim.Invulnerable, 0.4f);
            Fighter.Stunned = Mathf.Max(Fighter.Stunned, 0.35f);
            Release();
            Broke?.Invoke();
            return;
        }

        // Moved out from where the owner stands, which is always clear, so they never end up inside a wall
        Vector3 ahead = Fighter.Facing;
        Victim.Body.GlobalPosition = Fighter.Body.GlobalPosition + Vector3.Up * 0.02f;
        Victim.Body.Rotation = new Vector3(0f, Mathf.Atan2(ahead.X, ahead.Z), 0f);
        Victim.Body.MoveAndCollide(ahead * (Fighter.Radius + Victim.Radius - 0.15f));
    }

    private void Fly(float dt)
    {
        if (!IsInstanceValid(_thrown) || _thrown.IsQueuedForDeletion() || !_thrown.IsAlive || (_flown += dt) > 6f) { EndFlight(); return; }
        var body = _thrown.Body;
        if (_flown > ThrowTime) _flight = new Vector3(_flight.X * Mathf.Exp(-2f * dt), _flight.Y, _flight.Z * Mathf.Exp(-2f * dt));
        _flight.Y -= _gravity * dt;

        Vector3 along = new Vector3(_flight.X, 0f, _flight.Z) * dt;
        if (body.MoveAndCollide(along) is { } hit)
        {
            if (FighterOf(hit.GetCollider()) is { } other) { Crash(other); return; }
            if (hit.GetNormal().Y < 0.5f) { Land(Landing.Splat, 14f, 0.8f); return; }
            body.MoveAndCollide(hit.GetRemainder().Slide(hit.GetNormal())); // up a slope
        }
        if (body.MoveAndCollide(Vector3.Up * _flight.Y * dt) is not { } ground) return;
        if (FighterOf(ground.GetCollider()) is { } under) { Crash(under); return; }
        _flight.Y = 0f;
        if (_flown >= ThrowTime) Land(Landing.Thud, 10f, 0.4f);
    }

    private void Crash(Combatant other)
    {
        Vector3 way = (other.Body.GlobalPosition - _thrown.Body.GlobalPosition) with { Y = 0f };
        Land(Landing.Crash, 8f, 0.5f);
        other.Take(new HitInfo { Source = Fighter, Direction = way.Normalized(), Damage = 8f, Stun = 0.5f, Knockback = 6f, Unblockable = true });
    }

    private void Land(Landing how, float damage, float stun)
    {
        var body = _thrown;
        EndFlight();
        body.Take(new HitInfo { Source = Fighter, Damage = damage, Stun = stun, Knockback = 0f, Unblockable = true });
        Landed?.Invoke(how);
    }

    private void EndFlight()
    {
        if (_thrown == null) return;
        if (IsInstanceValid(_thrown)) { _thrown.Carried = false; Ignore(_thrown, false); }
        _thrown = null;
    }

    private Combatant FighterOf(GodotObject body)
    {
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
            if (node is Combatant c && c.Body == body) return c;
        return null;
    }
}
