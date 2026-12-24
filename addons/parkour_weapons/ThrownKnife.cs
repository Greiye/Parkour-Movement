using Godot;
using ParkourMovement;

namespace ParkourWeapons;

// A knife in flight. It sticks into what it hits squarely; one stuck in a wall can be held like a ledge.
public partial class ThrownKnife : Node3D
{
    public ParkourWeapons Owner_ { get; set; }
    public WeaponItem Item { get; init; }               // which knife it is, for whoever learns from it
    public Vector3 Velocity { get; set; }
    public float Damage { get; init; }

    public bool IsStuck { get; private set; }
    public bool IsLying { get; private set; }
    public Handhold Hold { get; private set; }          // null unless stuck in a wall

    private float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private float _age;

    public override void _Ready()
    {
        AddChild(Item?.Made is { } made ? new MeshInstance3D { Mesh = made.Mesh } : WeaponModels.Knife());
        Face(Velocity);
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        if (_loosens > 0f && (_loosens -= dt) <= 0f) DropOut();
        if (IsStuck || IsLying) return;
        if ((_age += dt) > 8f) { Owner_.Lost(this); return; }
        Velocity += Vector3.Down * _gravity * dt;
        Vector3 from = GlobalPosition, step = Velocity * dt;
        if (Owner_.Cast(from, from + step + step.Normalized() * 0.1f, out Vector3 point, out Vector3 normal, out GodotObject what))
        {
            Meet(point, normal, what);
            return;
        }
        GlobalPosition = from + step;
        RotateObjectLocal(Vector3.Right, -Mathf.Tau * 3f * dt);
    }

    private void Meet(Vector3 point, Vector3 normal, GodotObject what)
    {
        Vector3 way = Velocity.Normalized();
        float speed = Velocity.Length(), dealt = 0f;
        if (speed > 6f && way.Dot(normal) < -0.45f)
        {
            IsStuck = true;
            Face(way - normal);
            GlobalPosition = point - (way - normal).Normalized() * 0.13f; // blade buried, handle out
            if (what is IDamageable target)
            {
                dealt = target.TakeHit(Damage, point, way);
                Owner_.KnifeHit(what, point, Damage);
                if (what is Node n && n.IsQueuedForDeletion())      // it broke
                {
                    (IsStuck, Velocity) = (false, Velocity * 0.3f);
                    Teach(false);
                    return;
                }
                if (what is Node3D body) Reparent(body);
                _loosens = 3f; // targets move and fall over, so it doesn't stay out of reach
                _out = normal;
            }
            else if (what is not PhysicsBody3D or StaticBody3D or AnimatableBody3D && Mathf.Abs(normal.Y) < 0.3f)
                Hold = Owner_.Motor.AddHandhold(point + Vector3.Up * 0.02f, normal);
            Teach(dealt > 0f);
            Owner_.KnifeLanded(this, what);
            return;
        }
        Teach(false);
        // Glanced off: tumble to the ground and lie there
        GlobalPosition = point + normal * 0.03f;
        Velocity = Velocity.Bounce(normal) * 0.3f;
        if (normal.Y < 0.7f || Velocity.Length() > 1.5f) return;
        IsLying = true;
        Face(new Vector3(way.X, 0f, way.Z));
        GlobalPosition = point + Vector3.Up * 0.015f;
        Owner_.KnifeLanded(this, what);
    }

    // Whoever threw it learns from where it first lands
    private void Teach(bool hurt)
    {
        if (_taught) return;
        _taught = true;
        Owner_.Familiarity?.Earn(Item.Id, ParkourWeapons.ThrowXp, hurt);
    }

    private bool _taught;

    // What it was in has gone
    public void ShakeLoose() { if (IsStuck) { _out = Vector3.Up; DropOut(); } }

    private void DropOut()
    {
        IsStuck = false;
        Reparent(Owner_.Motor.Body.GetParent());
        Velocity = _out;
        _age = 0f;
    }

    private float _loosens;
    private Vector3 _out;

    private void Face(Vector3 way)
    {
        way = way.LengthSquared() > 0.001f ? way.Normalized() : Vector3.Forward;
        LookAtFromPosition(GlobalPosition, GlobalPosition + way, Mathf.Abs(way.Y) > 0.95f ? Vector3.Right : Vector3.Up);
    }

    public void Take()
    {
        if (Hold != null) Owner_.Motor.RemoveHandhold(Hold);
        QueueFree();
    }
}
