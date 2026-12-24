using System;
using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// A ragdoll the player still has some say over. Physics bodies are held in a pose by muscles that only push the
// limbs against each other, so spin is conserved: pulling in tight spins faster, reaching out slows it down.
//   Slide held: tuck.  Jump held: spread out.  Left/right: reach out with that arm and leg.
//   Forward: legs out in front.  Back: arms overhead.  Tuck with a direction: only that limb comes out.
// Add it under the Skeleton3D of a Mixamo-style humanoid facing +Z and set Motor.
//
// Joints only bend the way a person's do. Limb control (optional) reaches out with one limb at a time: hold its button and
// steer with the stick and the camera. A hand closes on whatever it touches and holds on until let go or the grip runs out.
//
// The joint ranges, the fall-over-onto-the-front and the idea of muscles as velocity motors that conserve momentum come from
// Godot Active Ragdoll by Danil Khmyrov (MIT, see THIRD_PARTY.md), rewritten for these bodies.
public partial class ParkourRagdoll : SkeletonModifier3D
{
    public ParkourMotor Motor { get; set; }
    public float Strength { get; set; } = 13f;          // how briskly the muscles reach a pose, radians per second
    public float RestTime { get; set; } = 0.5f;         // seconds lying still before getting up
    public float MaxTime { get; set; } = 12f;

    public Vector3? AimAt { get; set; }                 // reach the right arm toward this point

    public bool LimbControl { get; set; } = true;
    public bool CanGrab { get; set; } = true;
    public bool RightHandBusy { get; set; }             // holding a weapon, so it can't reach or grab
    public Basis? View { get; set; }                    // the camera's, set by the host; limbs reach where it looks
    [Export(PropertyHint.Layers3DPhysics)] public uint GrabMask { get; set; } = 7;  // what hands close on: the world, targets, fighters

    // Left hand, right hand, left leg, right leg
    public static readonly StringName[] LimbActions = { "limb_left_hand", "limb_right_hand", "limb_left_leg", "limb_right_leg" };

    public event Action<GodotObject, int> Grabbed;      // what, and with which hand: 0 left, 1 right
    public event Action<int> LetGo;
    public bool IsHolding(int hand) => _grips[hand] != null;
    public bool IsRollingOver { get; private set; }     // from the back onto the front, before getting up

    public event Action<string, float> Impact;          // body part and speed lost, m/s

    public bool IsActive { get; private set; }
    public float Tuck { get; private set; }             // 0..1
    public float SpinSpeed => IsActive ? _parts[0].Body.AngularVelocity.Length() : 0f;
    public Vector3 Center => IsActive ? _parts[0].Body.GlobalPosition : Vector3.Zero;
    public float WorstImpact { get; private set; }
    private float _falling;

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
        public float Length;
        public Vector3 Tip => Body.GlobalTransform * (RestDirection * Length * 0.5f);
    }

    private sealed class HandGrip
    {
        public Joint3D Joint;
        public StaticBody3D Anchor;     // stands in for anything that isn't a rigid body
        public Node3D What;
        public Vector3 At;              // in What's space
    }

    private readonly HandGrip[] _grips = new HandGrip[2];
    private readonly bool[] _reach = new bool[4];
    private readonly float[] _closed = new float[2];    // seconds until a hand can close again
    private float _rollTime, _rollWay;
    private PhysicsMaterial _skin;
    private PhysicsShapeQueryParameters3D _touch;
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
        ("LeftHand", "LeftForeArm", "LeftHand", "LeftArm", 2f, 0.045f),
        ("RightArm", "RightArm", "RightForeArm", "Chest", 2.5f, 0.05f),
        ("RightHand", "RightForeArm", "RightHand", "RightArm", 2f, 0.045f),
        ("LeftThigh", "LeftUpLeg", "LeftLeg", "Hips", 8f, 0.075f),
        ("LeftShin", "LeftLeg", "LeftFoot", "LeftThigh", 5f, 0.055f),
        ("RightThigh", "RightUpLeg", "RightLeg", "Hips", 8f, 0.075f),
        ("RightShin", "RightLeg", "RightFoot", "RightThigh", 5f, 0.055f),
    };

    public override void _Ready()
    {
        Motor.Ragdoll = this;
        // A project with its own bindings for these keeps them
        void Bind(int limb, InputEvent pad, InputEvent other)
        {
            if (InputMap.HasAction(LimbActions[limb])) return;
            InputMap.AddAction(LimbActions[limb], 0.5f);
            ButtonMap.Use(LimbActions[limb], ButtonUse.Limbs);
            foreach (var e in new[] { pad, other }) { e.Device = -1; InputMap.ActionAddEvent(LimbActions[limb], e); }
        }
        Bind(0, new InputEventJoypadMotion { Axis = JoyAxis.TriggerLeft, AxisValue = 1f }, new InputEventMouseButton { ButtonIndex = MouseButton.Left });
        Bind(1, new InputEventJoypadMotion { Axis = JoyAxis.TriggerRight, AxisValue = 1f }, new InputEventMouseButton { ButtonIndex = MouseButton.Right });
        Bind(2, new InputEventJoypadButton { ButtonIndex = JoyButton.X }, new InputEventKey { PhysicalKeycode = Key.Q });
        Bind(3, new InputEventJoypadButton { ButtonIndex = JoyButton.Y }, new InputEventKey { PhysicalKeycode = Key.E });
    }

    private int Bone(string ending)
    {
        var skeleton = GetSkeleton();
        for (int i = 0; i < skeleton.GetBoneCount(); i++)
            if (skeleton.GetBoneName(i).EndsWith(ending)) return i;
        throw new InvalidOperationException($"ParkourRagdoll: no bone ending in {ending}");
    }

    // From the wrist to the end of the hand. Not every rig marks where the hand ends: without that, as long as the forearm
    private Vector3 HandLength(string hand, Vector3 forearm)
    {
        var skeleton = GetSkeleton();
        for (int i = 0; i < skeleton.GetBoneCount(); i++)
            if (skeleton.GetBoneName(i).EndsWith(hand + "_end")) return skeleton.GetBoneGlobalRest(i).Origin - skeleton.GetBoneGlobalRest(Bone(hand)).Origin;
        return forearm;
    }

    internal void Launch(Vector3 velocity, Vector3 spin)
    {
        Clear();
        _falling = 0f;
        var skeleton = GetSkeleton();
        Transform3D world = skeleton.GlobalTransform;
        Quaternion turn = world.Basis.GetRotationQuaternion();
        _root = new Node3D { TopLevel = true, Name = "Ragdoll" };
        Motor.Body.GetParent().AddChild(_root);
        _root.GlobalTransform = Transform3D.Identity;
        Vector3 pivot = world * skeleton.GetBoneGlobalPose(Bone("Hips")).Origin;
        _skin = new PhysicsMaterial { Friction = 0.7f, Bounce = 0.05f };

        foreach (var (name, from, to, parent, mass, radius) in Layout)
        {
            int bone = Bone(from);
            Transform3D rest = skeleton.GetBoneGlobalRest(bone), pose = skeleton.GetBoneGlobalPose(bone);
            Vector3 along = skeleton.GetBoneGlobalRest(Bone(to)).Origin - rest.Origin;
            if (to.EndsWith("Hand")) along += HandLength(to, along);
            Quaternion restTurn = rest.Basis.GetRotationQuaternion(), now = turn * pose.Basis.GetRotationQuaternion() * restTurn.Inverse();
            float length = along.Length() * world.Basis.Scale.Y;
            Vector3 dir = along.Normalized(), start = world * pose.Origin;

            // The same about every axis: thin limbs would otherwise twist about their length far too easily
            float inertia = mass * (length * length / 12f + 0.008f);
            var body = new RigidBody3D
            {
                Name = name, Mass = mass, Inertia = Vector3.One * inertia, CollisionLayer = 0, CollisionMask = Motor.WorldMask, ContinuousCd = true, CanSleep = false,
                PhysicsMaterialOverride = _skin, LinearDampMode = RigidBody3D.DampMode.Replace, AngularDampMode = RigidBody3D.DampMode.Replace,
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
                Inertia = inertia, Length = length,
            };
            _parts.Add(part);
            if (part.Parent == null) continue;
            var joint = new PinJoint3D { Position = start };
            _root.AddChild(joint);
            joint.NodeA = joint.GetPathTo(part.Parent.Body);
            joint.NodeB = joint.GetPathTo(body);
        }
        IsActive = true;
        _time = _still = _limp = _fade = WorstImpact = Tuck = _rollTime = 0f;
        IsRollingOver = false;
        _closed[0] = _closed[1] = 0.12f;
    }

    private void Clear()
    {
        _root?.QueueFree(); // the joints of any grip go with it
        _root = null;
        _parts.Clear();
        _grips[0] = _grips[1] = null;
        IsActive = IsRollingOver = false;
    }

    public override void _PhysicsProcess(double delta)
    {
        if (!IsActive) return;
        if (!Motor.IsRagdolling) { Clear(); return; } // cancelled, e.g. by a respawn
        float dt = (float)delta;
        _time += dt;
        FeelImpacts(dt);
        Hands(dt);
        Flex(dt);
        if (IsRollingOver) RollOver(dt);

        // The character body goes along so the camera and everything else follow
        Vector3 hips = Center;
        bool ground = FindGround(hips, out Vector3 floor);
        Motor.Body.GlobalPosition = new Vector3(hips.X, ground ? Mathf.Max(hips.Y - 0.9f, floor.Y) : hips.Y - 0.9f, hips.Z);

        bool resting = ground && hips.Y - floor.Y < 0.6f && _parts[0].Body.LinearVelocity.Length() < 0.5f && _parts[1].Body.LinearVelocity.Length() < 0.6f;
        bool busy = Array.IndexOf(_reach, true) >= 0;
        _still = resting && !busy ? _still + dt : 0f;
        float wait = RestTime + Mathf.Clamp((WorstImpact - 6f) * 0.1f, 0f, 1.2f); // a worse hit takes longer to get over
        if (IsRollingOver)
        {
            // Onto the front, or as far as there is room for
            if (Front.Y < -0.8f || (_rollTime > 0.6f && Front.Y < -0.45f && _parts[0].Body.AngularVelocity.Length() < 1f) || _rollTime > 2f) GetUp(hips, floor);
            return;
        }
        if (Motor.RagdollHeld || busy) return;
        if (Motor.RagdollReleased && _time > 0.25f) Recover(hips, ground, floor);
        else if (_still > wait || (_time > MaxTime && ground)) Settle(hips, floor);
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
        else if (velocity.Length() < 2.5f) Settle(hips, floor);
    }

    private void Fade()
    {
        _fade = 1f;
        Clear();
    }

    private Vector3 Front => _parts[1].Body.Quaternion * Vector3.Back; // which way the chest faces

    // People get up from their front: anyone on their back or side turns over first
    private void Settle(Vector3 hips, Vector3 floor)
    {
        if (Front.Y < -0.6f) { GetUp(hips, floor); return; }
        IsRollingOver = true;
        _rollTime = 0f;
        // The shorter way round, or over the left shoulder from flat on the back
        Vector3 axis = (_parts[1].Body.Quaternion * Vector3.Up).Normalized();
        float side = axis.Dot(Front.Cross(Vector3.Down));
        _rollWay = Mathf.Abs(side) > 0.15f ? Mathf.Sign(side) : 1f;
        _skin.Friction = 0.3f;
    }

    // Turns the whole body about its long axis, the legs straight so the shins don't swing up
    private void RollOver(float dt)
    {
        _rollTime += dt;
        if (_rollTime > 1f && _rollTime - dt <= 1f && Front.Y > -0.1f) _rollWay = -_rollWay; // something is in the way: try the other
        Vector3 axis = (_parts[1].Body.Quaternion * Vector3.Up).Normalized(), pivot = _parts[0].Body.GlobalPosition;
        float left = Front.AngleTo(Vector3.Down);
        Vector3 spin = axis * _rollWay * Mathf.Clamp(left * 5f, 0f, 5f) * Mathf.Clamp(_rollTime / 0.25f, 0f, 1f);
        foreach (var part in _parts)
        {
            Vector3 arm = part.Body.GlobalPosition - pivot, v = part.Body.LinearVelocity;
            Vector3 wanted = spin.Cross(arm - axis * arm.Dot(axis));
            part.Body.LinearVelocity = v.Lerp(new Vector3(wanted.X, v.Y + wanted.Y, wanted.Z), 0.4f);
            part.Body.AngularVelocity += (spin - axis * part.Body.AngularVelocity.Dot(axis)) * 0.4f;
        }
    }

    private void Hands(float dt)
    {
        for (int i = 0; i < 4; i++) _reach[i] = LimbControl && !IsRollingOver && !(i == 1 && RightHandBusy) && Input.IsActionPressed(LimbActions[i]);
        int holding = 0;
        for (int hand = 0; hand < 2; hand++)
        {
            _closed[hand] -= dt;
            if (_grips[hand] is { } grip)
            {
                bool gone = !IsInstanceValid(grip.What) || !grip.What.IsInsideTree();
                if (!_reach[hand] || gone) { Open(hand); continue; }
                if (grip.Anchor != null) grip.Anchor.GlobalPosition = grip.What.GlobalTransform * grip.At;
                holding++;
            }
            else if (_reach[hand] && CanGrab && _closed[hand] <= 0f) Close(hand);
        }
        // Weight on the hands tires them; lying on the floor holding something doesn't
        if (holding == 0 || (FindGround(Center, out Vector3 floor) && Center.Y - floor.Y < 0.5f)) return;
        if (!Motor.TireGrip(dt * (holding == 1 ? Motor.OneHandedDrain : 1f))) { Open(0, 1f); Open(1, 1f); }
    }

    private void Close(int hand)
    {
        var part = _parts.Find(p => p.Name == (hand == 0 ? "LeftHand" : "RightHand"));
        Vector3 at = part.Tip;
        _touch ??= new PhysicsShapeQueryParameters3D { Shape = new SphereShape3D { Radius = 0.13f }, Exclude = new Godot.Collections.Array<Rid> { Motor.Body.GetRid() } };
        (_touch.Transform, _touch.CollisionMask) = (new Transform3D(Basis.Identity, at), GrabMask);
        var hits = Motor.Body.GetWorld3D().DirectSpaceState.IntersectShape(_touch, 4);
        if (hits.Count == 0 || hits[0]["collider"].AsGodotObject() is not Node3D what) return;
        var grip = new HandGrip { What = what, Joint = new PinJoint3D { Position = at } };
        PhysicsBody3D to = what as RigidBody3D;
        if (to == null) { to = grip.Anchor = new StaticBody3D { Position = at, CollisionLayer = 0, CollisionMask = 0 }; _root.AddChild(grip.Anchor); }
        _root.AddChild(grip.Joint);
        grip.At = what.GlobalTransform.AffineInverse() * at;
        grip.Joint.NodeA = grip.Joint.GetPathTo(part.Body);
        grip.Joint.NodeB = grip.Joint.GetPathTo(to);
        _grips[hand] = grip;
        Grabbed?.Invoke(what, hand);
    }

    private void Open(int hand, float wait = 0.25f)
    {
        if (_grips[hand] is not { } grip) return;
        grip.Joint.QueueFree();
        grip.Anchor?.QueueFree();
        _grips[hand] = null;
        _closed[hand] = wait;
        LetGo?.Invoke(hand);
    }

    // Where a held limb goes: the way the camera looks, bent up, down and sideways by the stick
    private Vector3 ReachWay()
    {
        Basis view = View ?? Motor.Body.GlobalBasis;
        Vector3 wish = Motor.RagdollWish;
        return (-view.Z.Normalized() * 0.8f + view.X.Normalized() * wish.X * 1.3f - view.Y.Normalized() * wish.Z * 1.3f).Normalized();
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
            if (!IsRollingOver) Motor.HurtByKnock(part.Name, knock);
        }
        // Whatever meets the ground first, coming down that fast hurts
        float down = -_parts[0].Body.LinearVelocity.Y;
        if (_falling > 5f && down < _falling * 0.4f) { Motor.HurtByFall(_falling); _falling = 0f; }
        _falling = Mathf.Max(_falling, down);
    }

    private void Flex(float dt)
    {
        bool tuck = Input.IsActionPressed(Motor.SlideAction), spread = Input.IsActionPressed(Motor.JumpAction) && !tuck;
        Tuck = Mathf.MoveToward(Tuck, tuck ? 1f : 0f, dt * 6f);
        Vector3 wish = Motor.RagdollWish;
        bool steering = Array.IndexOf(_reach, true) >= 0; // the stick is the held limb's
        if (steering) wish = Vector3.Zero;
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
            if (_reach[0] || _reach[1] || _reach[2] || _reach[3]) Steer(part, tuck, ref target);
            if (IsRollingOver) target = AtEase(part);
            target = Legal(part, target);
            Quaternion error = (part.Parent.Body.Quaternion * target * part.Body.Quaternion.Inverse()).Normalized();
            if (error.W < 0f) error = -error;
            float angle = error.GetAngle();
            // Joints stiffen as they near their limits, even when limp
            part.Grip = Mathf.Max(1f - 0.85f * _limp, Mathf.Clamp(angle - 1f, 0f, 1f));
            part.Wanted = angle > 0.001f ? error.GetAxis() * Mathf.Min(angle, 1.2f) * Strength : Vector3.Zero;
            // Bent further than the joint goes: nothing is stronger than the bone
            Quaternion now = (part.Parent.Body.Quaternion.Inverse() * part.Body.Quaternion).Normalized();
            Quaternion over = (part.Parent.Body.Quaternion * Legal(part, now) * part.Body.Quaternion.Inverse()).Normalized();
            if (over.W < 0f) over = -over;
            if (over.GetAngle() is > 0.02f and var past)
            {
                part.Wanted = over.GetAxis() * Mathf.Min(past * 0.3f / dt, 16f);
                part.Grip = 1.6f;
            }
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

    // A held limb goes straight out. A hand that has hold of something pulls the body up while slide is held.
    private void Steer(Part part, bool pull, ref Quaternion target)
    {
        int limb = Array.IndexOf(LimbParts, part.Name);
        if (limb < 0) return;
        int side = limb % 4;
        if (!_reach[side]) return;
        bool hand = side < 2, holds = hand && _grips[side] != null;
        if (limb >= 4)
        {
            target = holds && pull ? new Quaternion(new Vector3(-0.8f, (side == 0 ? -1f : 1f) * 0.6f, 0f).Normalized(), Mathf.DegToRad(115f)) : Quaternion.Identity;
            return;
        }
        Vector3 way = holds ? (_grips[side].What.GlobalTransform * _grips[side].At - part.Body.GlobalPosition).Normalized() : ReachWay();
        if (holds && pull) way = (way + Vector3.Down * 1.6f).Normalized();
        target = new Quaternion(part.RestDirection, (part.Parent.Body.Quaternion.Inverse() * way).Normalized());
    }

    private static readonly string[] LimbParts = { "LeftArm", "RightArm", "LeftThigh", "RightThigh", "LeftHand", "RightHand", "LeftShin", "RightShin" };

    private static Quaternion AtEase(Part part) => part.Name switch
    {
        "LeftArm" => new Quaternion(part.RestDirection, new Vector3(0.2f, -1f, 0.1f).Normalized()),
        "RightArm" => new Quaternion(part.RestDirection, new Vector3(-0.2f, -1f, 0.1f).Normalized()),
        _ => Quaternion.Identity,
    };

    // The nearest rotation the joint allows, relative to the parent and measured from the rest pose
    private static Quaternion Legal(Part part, Quaternion now)
    {
        if (now.W < 0f) now = -now;
        float side = part.Name.StartsWith("Left") ? 1f : -1f;
        switch (part.Name)
        {
            case "LeftShin" or "RightShin": return Hinge(now, Vector3.Right, 135f, part.RestDirection, 8f);
            case "LeftHand" or "RightHand": return Hinge(now, new Vector3(-0.8f, -side * 0.6f, 0f).Normalized(), 145f, part.RestDirection, 70f);
            case "LeftThigh" or "RightThigh": return Cone(now, part.RestDirection, -125f, 20f, side > 0f ? -25f : -55f, side > 0f ? 55f : 25f, 30f);
            case "LeftArm" or "RightArm": return Cone(now, part.RestDirection, -178f, 50f, side > 0f ? -40f : -178f, side > 0f ? 178f : 40f, 80f);
            case "Head": return Cone(now, part.RestDirection, -45f, 50f, -35f, 35f, 60f);
            default: return Cone(now, part.RestDirection, -25f, 65f, -30f, 30f, 35f);
        }
    }

    private static float Clamped(float radians, float from, float to) => Mathf.Clamp(radians, Mathf.DegToRad(from), Mathf.DegToRad(to));

    private static float About(Quaternion q, Vector3 axis) => Mathf.Wrap(2f * Mathf.Atan2(new Vector3(q.X, q.Y, q.Z).Dot(axis), q.W), -Mathf.Pi, Mathf.Pi);

    // Bends one way only, from straight to this many degrees, with a little twist along the limb
    private static Quaternion Hinge(Quaternion now, Vector3 axis, float most, Vector3 along, float twist)
    {
        float bend = About(now, axis);
        if (bend < -2.4f) bend += Mathf.Tau;    // folded past the end, not backward
        var hinge = new Quaternion(axis, Clamped(bend, 0f, most));
        return (hinge * new Quaternion(along, Clamped(About((hinge.Inverse() * now).Normalized(), along), -twist, twist))).Normalized();
    }

    // Swings about X (positive is forward for the spine, back for a limb) and Z, and twists along the limb
    private static Quaternion Cone(Quaternion now, Vector3 along, float minX, float maxX, float minZ, float maxZ, float twist)
    {
        var turn = new Quaternion(along, About(now, along));
        Quaternion swing = (now * turn.Inverse()).Normalized();
        if (swing.W < 0f) swing = -swing;
        float angle = swing.GetAngle();
        Vector3 way = angle > 0.0001f ? swing.GetAxis() * angle : Vector3.Zero;
        way = new Vector3(Clamped(way.X, minX, maxX), way.Y, Clamped(way.Z, minZ, maxZ));
        angle = way.Length();
        swing = angle > 0.0001f ? new Quaternion(way / angle, angle) : Quaternion.Identity;
        return (swing * new Quaternion(along, Clamped(About(now, along), -twist, twist))).Normalized();
    }

    // How far a joint is bent past what a person's allows, degrees
    public float Overbent()
    {
        float worst = 0f;
        foreach (var part in _parts)
            if (part.Parent != null) { Quaternion now = (part.Parent.Body.Quaternion.Inverse() * part.Body.Quaternion).Normalized(); worst = Mathf.Max(worst, Mathf.RadToDeg(now.AngleTo(Legal(part, now)))); }
        return worst;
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
        _shown.Clear();

        foreach (var (name, from, _, _, _, _) in Layout)
        {
            int bone = Bone(from);
            Transform3D pose = skeleton.GetBoneGlobalPose(bone);
            if (IsActive)
            {
                var part = _parts.Find(p => p.Name == name);
                Transform3D body = part.Body.GlobalTransform;
                _last[bone] = new Transform3D(new Basis(Shown(part) * part.Offset), body * part.BoneOrigin);
            }
            float weight = IsActive ? 1f : _fade * _fade * (3f - 2f * _fade);
            Quaternion wanted = turn.Inverse() * _last[bone].Basis.GetRotationQuaternion();
            Vector3 scale = pose.Basis.Scale;
            pose.Basis = new Basis(pose.Basis.GetRotationQuaternion().Slerp(wanted.Normalized(), weight)).ScaledLocal(scale);
            if (name == "Hips") pose.Origin = pose.Origin.Lerp(local * _last[bone].Origin, weight); // the rest hang from it, so nothing stretches
            skeleton.SetBoneGlobalPose(bone, pose);
            if (!IsActive && name is "LeftShin" or "RightShin") Straighten(skeleton, bone);
        }
    }

    // Halfway between two good poses a knee can be bent forward. It stops at straight instead.
    private static void Straighten(Skeleton3D skeleton, int bone)
    {
        int above = skeleton.GetBoneParent(bone), below = -1;
        foreach (int child in skeleton.GetBoneChildren(bone)) if (skeleton.GetBoneName(child).EndsWith("Foot")) below = child;
        if (below < 0) return;
        Transform3D thigh = skeleton.GetBoneGlobalPose(above), shin = skeleton.GetBoneGlobalPose(bone);
        Vector3 along = (shin.Origin - thigh.Origin).Normalized(), lower = skeleton.GetBoneGlobalPose(below).Origin - shin.Origin;
        Vector3 front = thigh.Basis.Orthonormalized() * skeleton.GetBoneGlobalRest(above).Basis.Orthonormalized().Inverse() * Vector3.Back;
        front = (front - along * front.Dot(along)).Normalized();
        float over = lower.Dot(front);
        if (over <= 0f) return;
        shin.Basis = new Basis(new Quaternion(lower.Normalized(), (lower - front * over).Normalized())) * shin.Basis;
        skeleton.SetBoneGlobalPose(bone, shin);
    }

    // A hard knock can still push a joint past its limit for a tick or two. That is never shown.
    private readonly Dictionary<Part, Quaternion> _shown = new();

    private Quaternion Shown(Part part)
    {
        Quaternion now = part.Body.GlobalBasis.GetRotationQuaternion();
        if (part.Parent != null) now = (_shown[part.Parent] * Legal(part, (part.Parent.Body.GlobalBasis.GetRotationQuaternion().Inverse() * now).Normalized())).Normalized();
        return _shown[part] = now;
    }

    public override void _ExitTree() => _root?.QueueFree();
}
