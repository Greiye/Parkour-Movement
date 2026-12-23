using System;
using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// A ragdoll the player still has some say over. Physics bodies are held in a pose by muscles that only push the
// limbs against each other, so spin is conserved: pulling in tight spins faster, reaching out slows it down.
//   Slide held: tuck.  Jump held: spread out.  Left/right: reach out with that arm and leg.
//   Forward: legs out in front.  Back: arms overhead.  Tuck with a direction: only that limb comes out.
// Add it under the Skeleton3D of a Mixamo-style humanoid facing +Z and set Motor.
public partial class ParkourRagdoll : SkeletonModifier3D
{
    public ParkourMotor Motor { get; set; }
    public float Strength { get; set; } = 13f;          // how briskly the muscles reach a pose, radians per second
    public float RestTime { get; set; } = 0.5f;         // seconds lying still before getting up
    public float MaxTime { get; set; } = 12f;

    public Vector3? AimAt { get; set; }                 // reach the right arm toward this point

    public event Action<string, float> Impact;          // body part and speed lost, m/s

    public bool IsActive { get; private set; }
    public float Tuck { get; private set; }             // 0..1
    public float SpinSpeed => IsActive ? _parts[0].Body.AngularVelocity.Length() : 0f;
    public Vector3 Center => IsActive ? _parts[0].Body.GlobalPosition : Vector3.Zero;
    public float WorstImpact { get; private set; }

    private sealed class Part
    {
        public string Name;
        public int Bone;
        public Part Parent;
        public RigidBody3D Body;
        public float Inertia, Grip;
        public Vector3 Wanted, Spin;
        public Vector3 RestDirection;   // along the part, in the model's rest pose
        public Quaternion Offset;       // from the body's rotation to the bone's
        public Vector3 BoneOrigin;      // bone origin in the body's space
        public Vector3 LastVelocity;
    }

    private readonly List<Part> _parts = new();
    private Node3D _root;
    private PhysicsRayQueryParameters3D _down;
    private float _time, _still, _limp, _fade;
    private readonly Dictionary<int, Transform3D> _last = new();    // world bone poses, for blending into the get-up

    // name, bone it starts at, bone it ends at, parent, mass, radius
    private static readonly (string name, string from, string to, string parent, float mass, float radius)[] Layout =
    {
        ("Hips", "Hips", "Spine1", null, 14f, 0.12f),
        ("Chest", "Spine1", "Neck", "Hips", 22f, 0.13f),
        ("Head", "Head", "HeadTop_End", "Chest", 5f, 0.09f),
        ("LeftArm", "LeftArm", "LeftForeArm", "Chest", 2.5f, 0.05f),
        ("LeftHand", "LeftForeArm", "LeftHand_end", "LeftArm", 2f, 0.045f),
        ("RightArm", "RightArm", "RightForeArm", "Chest", 2.5f, 0.05f),
        ("RightHand", "RightForeArm", "RightHand_end", "RightArm", 2f, 0.045f),
        ("LeftThigh", "LeftUpLeg", "LeftLeg", "Hips", 8f, 0.075f),
        ("LeftShin", "LeftLeg", "LeftFoot", "LeftThigh", 5f, 0.055f),
        ("RightThigh", "RightUpLeg", "RightLeg", "Hips", 8f, 0.075f),
        ("RightShin", "RightLeg", "RightFoot", "RightThigh", 5f, 0.055f),
    };

    public override void _Ready() => Motor.Ragdoll = this;

    private int Bone(string ending)
    {
        var skeleton = GetSkeleton();
        for (int i = 0; i < skeleton.GetBoneCount(); i++)
            if (skeleton.GetBoneName(i).EndsWith(ending)) return i;
        throw new InvalidOperationException($"ParkourRagdoll: no bone ending in {ending}");
    }

    internal void Launch(Vector3 velocity, Vector3 spin)
    {
        Clear();
        var skeleton = GetSkeleton();
        Transform3D world = skeleton.GlobalTransform;
        Quaternion turn = world.Basis.GetRotationQuaternion();
        _root = new Node3D { TopLevel = true, Name = "Ragdoll" };
        Motor.Body.GetParent().AddChild(_root);
        _root.GlobalTransform = Transform3D.Identity;
        Vector3 pivot = world * skeleton.GetBoneGlobalPose(Bone("Hips")).Origin;
        var grip = new PhysicsMaterial { Friction = 0.7f, Bounce = 0.05f };

        foreach (var (name, from, to, parent, mass, radius) in Layout)
        {
            int bone = Bone(from), end = Bone(to);
            Transform3D rest = skeleton.GetBoneGlobalRest(bone), pose = skeleton.GetBoneGlobalPose(bone);
            Vector3 along = skeleton.GetBoneGlobalRest(end).Origin - rest.Origin;
            Quaternion restTurn = rest.Basis.GetRotationQuaternion(), now = turn * pose.Basis.GetRotationQuaternion() * restTurn.Inverse();
            float length = along.Length() * world.Basis.Scale.Y;
            Vector3 dir = along.Normalized(), start = world * pose.Origin;

            // The same about every axis: thin limbs would otherwise twist about their length far too easily
            float inertia = mass * (length * length / 12f + 0.008f);
            var body = new RigidBody3D
            {
                Name = name, Mass = mass, Inertia = Vector3.One * inertia, CollisionLayer = 0, CollisionMask = Motor.WorldMask, ContinuousCd = true, CanSleep = false,
                PhysicsMaterialOverride = grip, LinearDampMode = RigidBody3D.DampMode.Replace, AngularDampMode = RigidBody3D.DampMode.Replace,
                LinearDamp = 0f, AngularDamp = 0.05f,
            };
            body.AddChild(new CollisionShape3D
            {
                Shape = new CapsuleShape3D { Radius = radius, Height = Mathf.Max(length + radius, radius * 2f) },
                Quaternion = new Quaternion(Vector3.Up, dir.IsEqualApprox(Vector3.Down) ? new Vector3(0f, -1f, 0.001f).Normalized() : dir),
            });
            _root.AddChild(body);
            body.GlobalTransform = new Transform3D(new Basis(now), start + now * dir * length * 0.5f);
            body.AddCollisionExceptionWith(Motor.Body);
            body.LinearVelocity = velocity + spin.Cross(body.GlobalPosition - pivot);
            body.AngularVelocity = spin;

            var part = new Part
            {
                Name = name, Bone = bone, Body = body, RestDirection = dir, Offset = restTurn, BoneOrigin = -dir * length * 0.5f,
                Parent = parent == null ? null : _parts.Find(p => p.Name == parent), LastVelocity = body.LinearVelocity,
                Inertia = inertia,
            };
            _parts.Add(part);
            if (part.Parent == null) continue;
            var joint = new PinJoint3D { Position = start };
            _root.AddChild(joint);
            joint.NodeA = joint.GetPathTo(part.Parent.Body);
            joint.NodeB = joint.GetPathTo(body);
        }
        IsActive = true;
        _time = _still = _limp = _fade = WorstImpact = Tuck = 0f;
    }

    private void Clear()
    {
        _root?.QueueFree();
        _root = null;
        _parts.Clear();
        IsActive = false;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsActive) return;
        if (!Motor.IsRagdolling) { Clear(); return; } // cancelled, e.g. by a respawn
        float dt = (float)delta;
        _time += dt;
        FeelImpacts(dt);
        Flex(dt);

        // The character body goes along so the camera and everything else follow
        Vector3 hips = Center;
        bool ground = FindGround(hips, out Vector3 floor);
        Motor.Body.GlobalPosition = new Vector3(hips.X, ground ? Mathf.Max(hips.Y - 0.9f, floor.Y) : hips.Y - 0.9f, hips.Z);

        bool resting = ground && hips.Y - floor.Y < 0.6f && _parts[0].Body.LinearVelocity.Length() < 0.5f && _parts[1].Body.LinearVelocity.Length() < 0.6f;
        _still = resting ? _still + dt : 0f;
        float wait = RestTime + Mathf.Clamp((WorstImpact - 6f) * 0.1f, 0f, 1.2f); // a worse hit takes longer to get over
        if (Motor.RagdollHeld) return;
        if (Motor.RagdollReleased && _time > 0.25f) Recover(hips, ground, floor);
        else if (_still > wait || (_time > MaxTime && ground)) GetUp(hips, floor);
    }

    private bool FindGround(Vector3 from, out Vector3 floor)
    {
        _down ??= new PhysicsRayQueryParameters3D { Exclude = new Godot.Collections.Array<Rid> { Motor.Body.GetRid() } };
        (_down.From, _down.To, _down.CollisionMask) = (from + Vector3.Up * 0.1f, from + Vector3.Down * 3f, Motor.WorldMask);
        using var hit = Motor.Body.GetWorld3D().DirectSpaceState.IntersectRay(_down);
        floor = hit.Count > 0 ? hit["position"].AsVector3() : from;
        return hit.Count > 0;
    }

    // The player let go of the button: take back control as soon as a person could.
    private void Recover(Vector3 hips, bool ground, Vector3 floor)
    {
        Vector3 velocity = Vector3.Zero;
        float mass = 0f;
        foreach (var part in _parts) { velocity += part.Body.LinearVelocity * part.Body.Mass; mass += part.Body.Mass; }
        velocity /= mass;
        Quaternion chest = _parts[1].Body.Quaternion;
        Vector3 facing = chest * Vector3.Back;
        facing = new Vector3(facing.X, 0f, facing.Z);
        facing = facing.LengthSquared() > 0.01f ? facing.Normalized() : -Motor.Body.GlobalBasis.Z;

        float height = hips.Y - floor.Y;
        bool down = ground && height < 0.75f && !(height > 0.6f && (chest * Vector3.Up).Y > 0.6f);
        if (!down)
        {
            if (Motor.FallsTooFast(velocity)) return; // too late to save
            float feet = ground ? Mathf.Max(hips.Y - 0.9f, floor.Y + 0.02f) : hips.Y - 0.9f;
            if (Motor.RecoverRagdoll(new Vector3(hips.X, feet, hips.Z), velocity, facing, false)) Fade();
            return;
        }
        bool tumbling = new Vector2(velocity.X, velocity.Z).Length() > 2.5f && Mathf.Abs(velocity.Y) < 3f;
        if (tumbling && Motor.Row.Has(Maneuver.Roll))
        {
            if (Motor.RecoverRagdoll(floor + Vector3.Up * 0.02f, velocity, facing, true)) Fade();
        }
        else if (velocity.Length() < 2.5f) GetUp(hips, floor);
    }

    private void Fade()
    {
        _fade = 1f;
        Clear();
    }

    private void GetUp(Vector3 hips, Vector3 floor)
    {
        Quaternion chest = _parts[1].Body.Quaternion;
        bool onFront = (chest * Vector3.Back).Y < 0f;
        Vector3 up = chest * Vector3.Up; // toward the head
        Vector3 facing = new Vector3(up.X, 0f, up.Z) * (onFront ? 1f : -1f);
        facing = facing.LengthSquared() > 0.01f ? facing.Normalized() : -Motor.Body.GlobalBasis.Z;
        foreach (Vector3 aside in new[] { Vector3.Zero, Vector3.Right, Vector3.Left, Vector3.Forward, Vector3.Back })
        {
            if (!FindGround(hips + aside * 0.4f + Vector3.Up * 0.2f, out Vector3 spot)) continue;
            if (!Motor.EndRagdoll(spot + Vector3.Up * 0.02f, facing, onFront)) continue;
            Fade();
            return;
        }
    }

    // A sudden change of speed is a knock: the muscles give way for a moment, less so when braced in a tuck.
    private void FeelImpacts(float dt)
    {
        _limp = Mathf.MoveToward(_limp, 0f, dt * 1.2f);
        Vector3 fall = Vector3.Down * ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle() * dt;
        foreach (var part in _parts)
        {
            Vector3 v = part.Body.LinearVelocity;
            float knock = (v - part.LastVelocity - fall).Length();
            part.LastVelocity = v;
            if (_time < 0.1f || knock < 3f || part.Name is not ("Hips" or "Chest" or "Head" or "LeftShin" or "RightShin" or "LeftHand" or "RightHand")) continue;
            if (part.Name is "Hips" or "Chest" or "Head")
            {
                WorstImpact = Mathf.Max(WorstImpact, knock);
                _limp = Mathf.Max(_limp, Mathf.Clamp(knock * 0.1f, 0f, 1f) * (1f - 0.5f * Tuck));
            }
            Impact?.Invoke(part.Name, knock);
        }
    }

    private void Flex(float dt)
    {
        bool tuck = Input.IsActionPressed(Motor.SlideAction), spread = Input.IsActionPressed(Motor.JumpAction) && !tuck;
        Tuck = Mathf.MoveToward(Tuck, tuck ? 1f : 0f, dt * 6f);
        Vector3 wish = Motor.RagdollWish;
        bool left = wish.X < -0.5f, right = wish.X > 0.5f, forward = wish.Z < -0.5f, back = wish.Z > 0.5f;

        // Each joint is nudged toward the wanted turning speed by equal and opposite impulses, so the muscles
        // can't add spin and, unlike springs, can't overshoot however light the limb is.
        foreach (var part in _parts)
        {
            if (part.Parent == null) continue;
            Quaternion target = Target(part, tuck, spread, left, right, forward, back);
            if (AimAt.HasValue && part.Name is ("RightArm" or "RightHand"))
            {
                Vector3 way = part.Parent.Body.Quaternion.Inverse() * (AimAt.Value - part.Body.GlobalPosition).Normalized();
                way.Z = Mathf.Max(way.Z, -0.3f); // as far back as a shoulder goes
                target = part.Name == "RightArm" ? new Quaternion(part.RestDirection, way.Normalized()) : Quaternion.Identity;
            }
            Quaternion error = (part.Parent.Body.Quaternion * target * part.Body.Quaternion.Inverse()).Normalized();
            if (error.W < 0f) error = -error;
            float angle = error.GetAngle();
            // Joints stiffen as they near their limits, even when limp
            part.Grip = Mathf.Max(1f - 0.85f * _limp, Mathf.Clamp(angle - 1f, 0f, 1f));
            part.Wanted = angle > 0.001f ? error.GetAxis() * Mathf.Min(angle, 1.2f) * Strength : Vector3.Zero;
            part.Spin = part.Body.AngularVelocity;
        }
        _parts[0].Spin = _parts[0].Body.AngularVelocity;
        for (int pass = 0; pass < 6; pass++)
            foreach (var part in _parts)
            {
                if (part.Parent == null) continue;
                float shared = 1f / (1f / part.Inertia + 1f / part.Parent.Inertia);
                Vector3 impulse = (part.Wanted - (part.Spin - part.Parent.Spin)) * shared * part.Grip * 0.5f;
                part.Spin += impulse / part.Inertia;
                part.Parent.Spin -= impulse / part.Parent.Inertia;
            }
        foreach (var part in _parts) part.Body.AngularVelocity = part.Spin;
    }

    // Wanted rotation of a part relative to its parent, both measured from the rest pose (facing +Z, left is +X).
    private static Quaternion Target(Part part, bool tuck, bool spread, bool left, bool right, bool forward, bool back)
    {
        static Quaternion Bend(float degrees) => new(Vector3.Right, Mathf.DegToRad(degrees));      // positive tips the top forward, or a leg back
        static Quaternion Out(float degrees) => new(Vector3.Back, Mathf.DegToRad(degrees));
        Quaternion Aim(Vector3 dir) => new(part.RestDirection, dir.Normalized());

        bool isLeft = part.Name.StartsWith("Left");
        float side = isLeft ? 1f : -1f;
        bool reach = isLeft ? left : right;
        switch (part.Name)
        {
            case "Chest": return Bend(tuck ? 35f : back ? -20f : spread ? -5f : 20f);
            case "Head": return Bend(tuck ? 35f : back ? -15f : 10f);
            case "LeftThigh" or "RightThigh":
                if (reach) return Out(side * 40f) * Bend(-10f);
                if (tuck) return Bend(-120f);
                if (spread) return Out(side * 32f);
                return Bend(forward ? -75f : back ? 15f : -50f) * Out(side * 6f);
            case "LeftShin" or "RightShin":
                if (reach || spread || (forward && !tuck)) return Bend(4f);
                return Bend(tuck ? 130f : back ? 15f : 65f);
            case "LeftArm" or "RightArm":
                if (tuck && (forward || back)) return Aim(new Vector3(side * 0.3f, forward ? 0.1f : 1f, forward ? 1f : 0.1f));
                if (reach || spread) return Aim(new Vector3(side, 0.15f, 0f));
                if (tuck) return Aim(new Vector3(side * 0.3f, -0.75f, 0.6f));
                return Aim(back ? new Vector3(side * 0.35f, 1f, 0f) : forward ? new Vector3(side * 0.5f, -0.3f, 0.8f) : new Vector3(side * 0.8f, -0.4f, 0.4f));
            default: // forearms: bend across the front from straight
                if (reach || spread || back || (tuck && forward)) return Quaternion.Identity;
                return new Quaternion(new Vector3(-0.8f, -side * 0.6f, 0f).Normalized(), Mathf.DegToRad(tuck ? 85f : 35f));
        }
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        if (!IsActive && _fade <= 0f) return;
        var skeleton = GetSkeleton();
        Transform3D world = skeleton.GlobalTransform, local = world.AffineInverse();
        if (!IsActive) _fade = Mathf.MoveToward(_fade, 0f, (float)delta / 0.4f);
        Quaternion turn = world.Basis.GetRotationQuaternion();

        foreach (var (name, from, _, _, _, _) in Layout)
        {
            int bone = Bone(from);
            Transform3D pose = skeleton.GetBoneGlobalPose(bone);
            if (IsActive)
            {
                var part = _parts.Find(p => p.Name == name);
                Transform3D body = part.Body.GlobalTransform;
                _last[bone] = new Transform3D(new Basis(body.Basis.GetRotationQuaternion() * part.Offset), body * part.BoneOrigin);
            }
            float weight = IsActive ? 1f : _fade * _fade * (3f - 2f * _fade);
            Quaternion wanted = turn.Inverse() * _last[bone].Basis.GetRotationQuaternion();
            Vector3 scale = pose.Basis.Scale;
            pose.Basis = new Basis(pose.Basis.GetRotationQuaternion().Slerp(wanted.Normalized(), weight)).ScaledLocal(scale);
            if (name == "Hips") pose.Origin = pose.Origin.Lerp(local * _last[bone].Origin, weight); // the rest hang from it, so nothing stretches
            skeleton.SetBoneGlobalPose(bone, pose);
        }
    }

    public override void _ExitTree() => _root?.QueueFree();
}
