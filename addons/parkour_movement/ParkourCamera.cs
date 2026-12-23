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
    [Export] public CameraView View { get; set; } = CameraView.ThirdPerson;
    [Export] public float MomentumFov { get; set; } = 6f;       // degrees added at full momentum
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
        CameraView.OverShoulder => new Pose(1.6f, 0.5f, 1.6f, 65f, -1.2f, 0.9f),
        CameraView.FirstPerson => new Pose(0f, 0f, 1.65f, 85f, -1.45f, 1.45f),
        _ => new Pose(4f, 0.5f, 1.6f, 75f, -1.2f, 0.6f),
    };

    private Pose _from, _now;
    private CameraView _target;
    private float _t = 1f;
    private float _pitch;
    private float _drop;        // how far the eye is lowered by a slide or roll
    private float _side;
    private float _rush;
    private bool _bodyHidden;

    public override void _Ready()
    {
        _target = View;
        _now = _from = PoseFor(View);
        _side = _now.Side;
        Arm.AddExcludedObject(Body.GetRid());
        Arm.CollisionMask = WorldMask;
    }

    public void Cycle() => View = (CameraView)(((int)View + 1) % Enum.GetValues<CameraView>().Length);

    public void AddPitch(float radians) => _pitch += radians;

    public void ResetPitch() => _pitch = 0f;

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (View != _target) { _target = View; _from = _now; _t = 0f; }
        _t = Mathf.Min(1f, _t + dt / Mathf.Max(MorphTime, 0.001f));
        _now = Pose.Lerp(_from, PoseFor(_target), _t * _t * (3f - 2f * _t));

        _pitch = Mathf.Clamp(_pitch, _now.MinPitch, _now.MaxPitch);
        Rotation = new Vector3(_pitch, 0f, 0f);

        // Only a close camera follows the body down, so it doesn't end up in the ceiling of a low gap
        float low = Motor is { IsSliding: true } or { IsRolling: true } or { IsFallen: true } or { IsRagdolling: true } ? 0.9f
            : Motor is { IsCrawling: true } ? 1.1f : Motor is { IsCrouching: true } ? 0.7f : 0f;
        _drop = Mathf.Lerp(_drop, low, 1f - Mathf.Exp(-12f * dt));
        Position = Vector3.Up * (_now.Height - _drop);

        // Pull the shoulder offset in when a wall is beside the body
        float side = ClearSide(_now.Side);
        _side = side < _side ? side : Mathf.Lerp(_side, side, 1f - Mathf.Exp(-8f * dt));
        Arm.Position = Vector3.Right * _side;
        Arm.SpringLength = _now.Distance;
        // Momentum widens the view a little
        _rush = Mathf.Lerp(_rush, Motor?.Momentum ?? 0f, 1f - Mathf.Exp(-3f * dt));
        Camera.Fov = _now.Fov + MomentumFov * _rush;

        HideBody(Arm.GetHitLength() < 0.7f);
    }

    private float ClearSide(float wanted)
    {
        if (wanted <= 0.01f) return wanted;
        Vector3 from = GlobalPosition;
        var hit = GetWorld3D().DirectSpaceState.IntersectRay(PhysicsRayQueryParameters3D.Create(
            from, from + GlobalBasis.X.Normalized() * (wanted + 0.25f), WorldMask, new Godot.Collections.Array<Rid> { Body.GetRid() }));
        return hit.Count == 0 ? wanted : Mathf.Clamp(from.DistanceTo(hit["position"].AsVector3()) - 0.25f, 0f, wanted);
    }

    private void HideBody(bool hide)
    {
        if (hide == _bodyHidden || Visual == null) return;
        _bodyHidden = hide;
        foreach (var node in Visual.FindChildren("*", "GeometryInstance3D", true, false))
            ((GeometryInstance3D)node).CastShadow = hide
                ? GeometryInstance3D.ShadowCastingSetting.ShadowsOnly
                : GeometryInstance3D.ShadowCastingSetting.On;
    }
}
