using System;
using Godot;

namespace ParkourMovement;

public enum CameraView { ThirdPerson, OverShoulder, FirstPerson }

// Camera rig that morphs between third person, over the shoulder and first person.
// Put it on the pivot node under the body, with a SpringArm3D child holding the Camera3D.
// The host yaws the body; this node owns pitch, distance, height and shoulder offset.
[GlobalClass]
public partial class ParkourCamera : Node3D
{
    [Export] public CharacterBody3D Body { get; set; }
    [Export] public ParkourMotor Motor { get; set; }
    [Export] public Node3D Visual { get; set; }                 // hidden (shadow kept) when the camera is inside it
    [Export] public SpringArm3D Arm { get; set; }
    [Export] public Camera3D Camera { get; set; }
    [Export] public MotionSmoother Smoother { get; set; }       // optional
    [Export] public CameraView View { get; set; } = CameraView.ThirdPerson;
    [Export] public float MomentumFov { get; set; } = 6f;       // degrees added at full momentum
    [Export] public float SprintFov { get; set; } = 10f;        // degrees added while sprinting
    [Export] public float SprintLens { get; set; } = 0.14f;     // fisheye while sprinting
    [Export] public float AimZoom { get; set; } = 14f;          // degrees taken off while aiming
    [Export] public bool SpeedEffects { get; set; } = true;     // off: the view keeps its width and shape, for anyone it makes sick
    [Export] public bool ShowBodyInFirstPerson { get; set; } = true;    // hides only the head, and carries the camera on the upper body
    [Export] public bool FirstPersonTilt { get; set; } = true;          // turn the view with the body in flips, rolls and ragdolls
    [Export] public bool AimSway { get; set; } = true;          // the aim wanders a little, more for the unfit, the tired and the moving
    [Export] public float SwayDegrees { get; set; } = 0.6f;     // standing still at rating 8
    [Export] public float HeadBob { get; set; } = 0.25f;        // first person: how much of the body's bobbing reaches the eyes, 0..1
    [Export] public float MorphTime { get; set; } = 0.35f;
    [Export(PropertyHint.Layers3DPhysics)] public uint WorldMask { get; set; } = 1;

    private readonly record struct Pose(float Distance, float Side, float Height, float Fov, float MinPitch, float MaxPitch)
    {
        public static Pose Lerp(Pose a, Pose b, float t) => new(
            Mathf.Lerp(a.Distance, b.Distance, t), Mathf.Lerp(a.Side, b.Side, t), Mathf.Lerp(a.Height, b.Height, t),
            Mathf.Lerp(a.Fov, b.Fov, t), Mathf.Lerp(a.MinPitch, b.MinPitch, t), Mathf.Lerp(a.MaxPitch, b.MaxPitch, t));
    }

    private static Pose PoseFor(CameraView view) => view switch
    {
        CameraView.OverShoulder => new Pose(1.6f, 0.5f, 1.6f, 65f, -Steepest, Steepest),
        CameraView.FirstPerson => new Pose(0f, 0f, 1.65f, 85f, -Steepest, Steepest),
        _ => new Pose(4f, 0.5f, 1.6f, 75f, -Steepest, Steepest),
    };

    private const float Steepest = 1.55f;       // all but straight up or down, so that the view always has a right way up

    private Pose _from, _now;
    private CameraView _target;
    private float _t = 1f;
    private float _pitch;
    private float _drop;        // how far the eye is lowered by a slide or roll
    private float _side;
    private float _rush;
    private enum Hidden { Nothing, Head, Everything }
    private Hidden _hidden;
    private FirstPersonBody _inside;
    [Export] public float BodySteady { get; set; } = 0.8f;      // first person: how much of the bobbing is taken out of the body in view, 0..1
    public Vector3 Settle { get; private set; }     // for whatever places the model to add, in the body's space
    private Vector3 _eye, _calm;
    private float _bob = 1f, _still;
    private float _tilt, _tiltYaw;
    private Quaternion _lastTilt = Quaternion.Identity;
    private float _sprint, _aim;
    private SpeedLens _lens;

    public Vector3 Leaned { get; set; }     // how far the host has moved the head from where it stands
    public bool Aiming { get; set; }        // likewise
    public bool Steady { get; set; }        // likewise: no bobbing at all, e.g. while a weapon is up
    public float Inside { get; private set; }   // 1 = fully in first person
    public bool Sprinting { get; set; }     // set by the host every frame
    public float Lens => _lens.Amount;

    public override void _Ready()
    {
        _target = View;
        _now = _from = PoseFor(View);
        _side = _now.Side;
        Arm.AddExcludedObject(Body.GetRid());
        Arm.CollisionMask = WorldMask;
        AddChild(_lens = new SpeedLens());
        if (ShowBodyInFirstPerson) _inside = FirstPersonBody.Find(Visual);
    }

    public void Cycle() => View = (CameraView)(((int)View + 1) % Enum.GetValues<CameraView>().Length);

    // A short jolt, 0..1, that dies away. None while a weapon is held steady.
    public void Knock(float strength) { if (SpeedEffects && !Steady && !Aiming) _knock = Mathf.Max(_knock, strength); }

    private float _knock, _knockTime;

    // How far the aim is off just now, radians right and up. It turns the view too, so what is under the dot is what gets hit.
    public Vector2 Sway { get; private set; }
    public float SwayScale { get; set; } = 1f;      // set by the host, for a hand that is new to its weapon or used to it
    private float _swayTime, _swaySize;

    private void UpdateSway(float dt)
    {
        float size = 0f;
        if (AimSway && Motor != null && (Aiming || Steady))
        {
            int rating = Motor.Row.Rating;
            size = rating <= 8 ? Mathf.Lerp(2.6f, 1f, (rating - 1) / 7f) : Mathf.Lerp(1f, 0.2f, (rating - 8) / 12f);
            size *= 1f + 1.6f * Motor.Exertion;
            size *= 1f + 0.8f * Mathf.Clamp((Body.Velocity with { Y = 0f }).Length() / 5f, 0f, 1f);
            if (Motor.IsProne) size *= 0.35f; else if (Motor.IsCrouching) size *= 0.6f;
            if (Motor.OneHanded) size *= 1.5f;
            if (Aiming) size *= 0.85f;
            size *= SwayScale;
        }
        _swaySize = Mathf.Lerp(_swaySize, size, 1f - Mathf.Exp(-4f * dt));
        _swayTime += dt * (1f + (Motor?.Exertion ?? 0f));
        float t = _swayTime;
        Sway = new Vector2(Mathf.Sin(t * 0.9f) + 0.55f * Mathf.Sin(t * 2.3f + 1f) + 0.18f * Mathf.Sin(t * 6.1f), 0.8f * Mathf.Sin(t * 1.3f + 2f) + 0.5f * Mathf.Sin(t * 2.9f) + 0.18f * Mathf.Sin(t * 5.3f + 1f))
            * Mathf.DegToRad(SwayDegrees * _swaySize) * 0.6f;
    }

    public float Pitch => _pitch;
    // Looking down against a recoil counts toward its return, so the view never ends up below where the shot was aimed
    public void AddPitch(float radians)
    {
        _pitch += radians;
        if (radians < 0f) _recoil = Mathf.Max(0f, _recoil + radians);
    }

    [Export] public float RecoilReturns { get; set; } = 0.8f;       // share of a shot's kick that settles back
    [Export] public float RecoilTime { get; set; } = 0.25f;         // seconds until nearly all of that has
    private float _recoil;

    // The kick of a shot, radians up
    public void Kick(float radians)
    {
        _pitch += radians;
        _recoil += radians * RecoilReturns;
    }

    private void Settling(float dt)
    {
        float back = _recoil * (1f - Mathf.Exp(-3f / Mathf.Max(RecoilTime, 0.01f) * dt));
        _recoil -= back;
        _pitch -= back;
    }

    public void ResetPitch() => _pitch = _recoil = 0f;

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (View != _target) { _target = View; _from = _now; _t = 0f; }
        _t = Mathf.Min(1f, _t + dt / Mathf.Max(MorphTime, 0.001f));
        _now = Pose.Lerp(_from, PoseFor(_target), _t * _t * (3f - 2f * _t));

        _pitch = Mathf.Clamp(_pitch, _now.MinPitch, _now.MaxPitch);
        Settling(dt);
        UpdateSway(dt);
        Rotation = new Vector3(Mathf.Clamp(_pitch + Sway.Y, -Steepest, Steepest), -Sway.X + (Smoother?.YawOffset ?? 0f), 0f);

        // Only a close camera follows the body down, so it doesn't end up in the ceiling of a low gap
        float low = Motor is { IsSliding: true } or { IsRolling: true } or { IsFallen: true } or { IsRagdolling: true } ? 0.9f
            : Motor is { IsCrawling: true } ? 1.1f : Motor is { IsCrouching: true } ? 0.7f : 0f;
        _drop = Mathf.Lerp(_drop, low, 1f - Mathf.Exp(-12f * dt));
        Position = Vector3.Up * (_now.Height - _drop) + Body.GlobalBasis.Inverse() * ((Smoother?.Offset ?? Vector3.Zero) + Leaned);

        float inside = _inside == null || !ShowBodyInFirstPerson ? 0f : 1f - Mathf.Clamp(_now.Distance / 1.6f, 0f, 1f);
        Inside = 1f - Mathf.Clamp(_now.Distance / 1.6f, 0f, 1f);
        RideBody(dt, inside);

        // Pull the shoulder offset in when a wall is beside the body
        Shut(dt);
        float side = ClearSide(Mathf.Lerp(_now.Side, Mathf.Min(_now.Side, IndoorSide), Enclosed));
        _side = side < _side ? side : Mathf.Lerp(_side, side, 1f - Mathf.Exp(-8f * dt));
        Arm.Position = Vector3.Right * _side;
        Arm.SpringLength = Mathf.Lerp(_now.Distance, Mathf.Min(_now.Distance, IndoorDistance), Enclosed);
        // Momentum widens the view a little
        _rush = Mathf.Lerp(_rush, SpeedEffects ? Motor?.Momentum ?? 0f : 0f, 1f - Mathf.Exp(-3f * dt));
        _sprint = Mathf.Lerp(_sprint, Sprinting && SpeedEffects ? 1f - Enclosed : 0f, 1f - Mathf.Exp(-5f * dt));
        _aim = Mathf.Lerp(_aim, Aiming ? 1f : 0f, 1f - Mathf.Exp(-9f * dt));
        Camera.Fov = _now.Fov + MomentumFov * _rush + SprintFov * _sprint - AimZoom * _aim;
        _lens.Set(SprintLens * _sprint);
        _knock = Mathf.MoveToward(_knock, 0f, dt * 3.5f);
        _knockTime += dt;
        Camera.VOffset = _knock * _knock * 0.07f * Mathf.Sin(_knockTime * 61f);
        Camera.HOffset = _knock * _knock * 0.045f * Mathf.Sin(_knockTime * 47f);

        // With the view kept level, a body turning over around it is only in the way
        bool inverted = inside > 0.5f && _tilt < 0.5f && (_inside.Turn * Vector3.Up).Y < 0.5f && Motor is { IsCrouching: false };  // bent over in a crouch, it stays
        Hide(inside > 0.5f && !inverted ? Hidden.Head : inverted || Arm.GetHitLength() < 0.7f ? Hidden.Everything : Hidden.Nothing);
    }

    [Export] public float IndoorDistance { get; set; } = 2.2f;      // how far back the camera stays in a small room
    [Export] public float IndoorSide { get; set; } = 0.3f;
    [Export] public float IndoorEase { get; set; } = 0.4f;          // seconds, so that a doorway doesn't make it jump
    public float Enclosed { get; private set; }                     // 0 in the open, 1 in a small room

    private float _shut;
    private int _nextRay;
    private readonly bool[] _near = new bool[5];

    // A low ceiling overhead and walls round about. One ray a frame is enough for something that changes this slowly
    private void Shut(float dt)
    {
        Vector3 from = Body.GlobalPosition + Vector3.Up * 1.5f, way = _nextRay == 4 ? Vector3.Up : Vector3.Forward.Rotated(Vector3.Up, _nextRay * Mathf.Pi * 0.5f);
        using var query = PhysicsRayQueryParameters3D.Create(from, from + way * (_nextRay == 4 ? 2.5f : 4.5f), WorldMask, new Godot.Collections.Array<Rid> { Body.GetRid() });
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        _near[_nextRay] = hit.Count > 0;
        _nextRay = (_nextRay + 1) % 5;
        int walls = 0;
        for (int i = 0; i < 4; i++) if (_near[i]) walls++;
        _shut = _near[4] ? Mathf.Clamp((walls - 1) / 2f, 0f, 1f) : 0f;
        Enclosed = Mathf.MoveToward(Enclosed, _shut, dt / Mathf.Max(IndoorEase, 0.01f));
    }

    private float ClearSide(float wanted)
    {
        if (wanted <= 0.01f) return wanted;
        Vector3 from = GlobalPosition;
        using var query = PhysicsRayQueryParameters3D.Create(
            from, from + GlobalBasis.X.Normalized() * (wanted + 0.25f), WorldMask, new Godot.Collections.Array<Rid> { Body.GetRid() });
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0 ? wanted : Mathf.Clamp(from.DistanceTo(hit["position"].AsVector3()) - 0.25f, 0f, wanted);
    }

    // In first person the eyes go where the upper body carries them.
    private void RideBody(float dt, float inside)
    {
        if (inside <= 0f) { _eye = _calm = Settle = Vector3.Zero; _bob = 1f; _tilt = 0f; return; }
        // The model already carries the smoother's offset. It is left out here and put back whole at the end: smoothed along
        // with the rest it would lag, and the body would shake in the view on any screen that isn't in step with the physics.
        Vector3 offset = Body.GlobalBasis.Inverse() * ((Smoother?.Offset ?? Vector3.Zero) + Leaned);
        Vector3 local = Body.GlobalTransform.AffineInverse() * KeepOutOfWalls(_inside.Eye) - offset - Settle;
        _eye = _eye == Vector3.Zero ? local : _eye.Lerp(local, 1f - Mathf.Exp(-25f * dt)); // takes the jolts out of each step
        // On foot the eyes follow where the head is on average, as people's do; in a move they go with the body
        bool afoot = Motor is not ({ IsFlipping: true } or { IsHandstanding: true } or { IsRolling: true } or { IsRagdolling: true } or { IsFallen: true } or { IsVaulting: true } or { IsMantling: true }
            or { IsOnLedge: true } or { IsHolding: true } or { IsLimbClimbing: true } or { IsSliding: true } or { IsWallRunning: true } or { IsWallClimbing: true });
        _calm = _calm == Vector3.Zero ? _eye : _calm.Lerp(_eye, 1f - Mathf.Exp(-(afoot ? 2.5f : 25f) * dt));
        _bob = Mathf.MoveToward(_bob, !afoot ? 1f : Steady || Aiming ? 0f : HeadBob, dt * 5f);
        // With a weapon up they stay level and dead centre
        _still = Mathf.MoveToward(_still, afoot && (Steady || Aiming) ? 1f : 0f, dt * 5f);
        Position = Position.Lerp(_calm.Lerp(_eye, _bob).Lerp(new Vector3(0f, Position.Y - offset.Y, -0.22f), _still * _still * (3f - 2f * _still)) + offset, inside);

        // The steps would still shake the body under steady eyes, so most of that is taken out of it
        Vector3 drawn = Body.GlobalTransform.AffineInverse() * _inside.DrawnEye - offset - Settle;
        Settle = (_calm.Lerp(_eye, _bob) - drawn) * (afoot ? BodySteady * inside : 0f);

        bool turning = Motor is { IsFlipping: true } or { IsHandstanding: true } or { IsRolling: true } or { IsRagdolling: true } or { IsVaultFlip: true, IsVaulting: true };
        Quaternion turn = _inside.Turn;
        if (turning && _tilt <= 0f)
        {
            Vector3 ahead = turn * Vector3.Back;
            _tiltYaw = Mathf.Atan2(ahead.X, ahead.Z);
        }
        if (turning) _lastTilt = (turn * new Quaternion(Vector3.Up, _tiltYaw).Inverse()).Normalized();
        _tilt = Mathf.MoveToward(_tilt, turning && FirstPersonTilt ? 1f : 0f, dt / (turning ? 0.1f : 0.3f));
        if (_tilt <= 0f) return;
        Quaternion level = GlobalBasis.GetRotationQuaternion();
        GlobalBasis = new Basis(Quaternion.Identity.Slerp(_lastTilt, _tilt * _tilt * (3f - 2f * _tilt) * inside) * level);
    }

    private Vector3 KeepOutOfWalls(Vector3 eye)
    {
        Vector3 from = Body.GlobalPosition with { Y = eye.Y }, way = eye - from;
        if (way.Length() < 0.01f) return eye;
        const float margin = 0.12f;
        using var query = PhysicsRayQueryParameters3D.Create(from, eye + way.Normalized() * margin, WorldMask, new Godot.Collections.Array<Rid> { Body.GetRid() });
        using var hit = GetWorld3D().DirectSpaceState.IntersectRay(query);
        return hit.Count == 0 ? eye : from + way.Normalized() * Mathf.Max(from.DistanceTo(hit["position"].AsVector3()) - margin, 0f);
    }

    private void Hide(Hidden what)
    {
        if (what == _hidden || Visual == null) return;
        _hidden = what;
        foreach (var node in Visual.FindChildren("*", "GeometryInstance3D", true, false))
            ((GeometryInstance3D)node).CastShadow = what == Hidden.Everything
                ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
                : GeometryInstance3D.ShadowCastingSetting.On;
        if (what == Hidden.Head) _inside.HideHead(true);
    }
}
