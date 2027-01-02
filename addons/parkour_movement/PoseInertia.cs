using System.Collections.Generic;
using Godot;

namespace ParkourMovement;

// Joins one animation to the next without a jolt. A cross-fade forgets how fast each limb was going; here every joint keeps
// its speed into the new clip, and what is left between the two poses dies away.
// Add it to the Skeleton3D first, ahead of every other modifier. Play clips with no blend of their own, apply their
// first pose at once (Advance(0) or Seek), and call Begin.
public partial class PoseInertia : SkeletonModifier3D
{
    private struct Joint
    {
        public Quaternion Shown, Target;    // last frame: as drawn, and as the clip had it
        public Vector3 Speed, Off, OffSpeed;    // turning, as axis times angle
    }

    [Export] public float MaxTurn { get; set; } = 14f;      // the most speed carried over, radians a second: any more swings past the new pose

    private Joint[] _joints;
    private Vector3 _hips, _hipsTarget, _hipsSpeed, _hipsOff, _hipsOffSpeed;
    private float _rate = 1f, _quiet;
    private int _begun, _hip;      // 2 on the frame a clip starts, 1 on the next, when the clip's own speed is known
    private bool _known;

    public bool IsBlending => _begun > 0 || _quiet > 0f;
    public bool IsSettled => _begun == 0 && _quiet < 4.7f / _rate * 0.9f;   // the pose is near enough the clip's

    // seconds: until next to nothing is left of the old pose. 0 cuts straight to the new one.
    public void Begin(float seconds)
    {
        if (seconds <= 0f) { _known = false; _begun = 0; _quiet = 0f; return; }
        (_begun, _rate, _quiet) = (2, 4.7f / seconds, seconds * 1.6f);
    }

    public override void _Ready()
    {
        var sk = GetSkeleton();
        _joints = new Joint[sk.GetBoneCount()];
        for (int i = 0; i < _joints.Length; i++) if (sk.GetBoneName(i).EndsWith("Hips")) { _hip = i; break; }
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        float dt = Mathf.Min((float)delta, 0.05f);
        var sk = GetSkeleton();
        if (_joints == null) return;
        if (_joints.Length != sk.GetBoneCount()) { System.Array.Resize(ref _joints, sk.GetBoneCount()); Begin(0f); }      // another body brought its own hair and cloth
        if (dt <= 0f) { Again(sk); return; }
        _quiet = Mathf.Max(0f, _quiet - dt);
        bool blending = _known && (_begun > 0 || _quiet > 0f);
        float fade = Mathf.Exp(-_rate * dt);

        for (int i = 0; i < _joints.Length; i++)
        {
            ref Joint j = ref _joints[i];
            Quaternion clip = sk.GetBonePoseRotation(i).Normalized(), shown = clip;
            if (blending)
            {
                if (_begun == 2) (j.Off, j.OffSpeed) = (Between(clip, j.Shown), j.Speed.LimitLength(MaxTurn));
                else if (_begun == 1) j.OffSpeed -= (Between(j.Target, clip) / dt).LimitLength(MaxTurn);
                Settle(ref j.Off, ref j.OffSpeed, dt, fade);
                if (j.Off.LengthSquared() > 1e-8f)
                {
                    shown = (new Quaternion(j.Off.Normalized(), j.Off.Length()) * clip).Normalized();
                    sk.SetBonePoseRotation(i, shown);
                }
            }
            j.Speed = _known ? Between(j.Shown, shown) / dt : Vector3.Zero;
            (j.Shown, j.Target) = (shown, clip);
        }

        Vector3 at = sk.GetBonePosePosition(_hip), drawn = at;
        if (blending)
        {
            if (_begun == 2) (_hipsOff, _hipsOffSpeed) = (_hips - at, _hipsSpeed.LimitLength(MaxTurn));
            else if (_begun == 1) _hipsOffSpeed -= ((at - _hipsTarget) / dt).LimitLength(MaxTurn);
            Settle(ref _hipsOff, ref _hipsOffSpeed, dt, fade);
            drawn = at + _hipsOff;
            sk.SetBonePosePosition(_hip, drawn);
        }
        _hipsSpeed = _known ? (drawn - _hips) / dt : Vector3.Zero;
        (_hips, _hipsTarget) = (drawn, at);
        _begun = _known ? Mathf.Max(0, _begun - 1) : 0;
        _known = true;
    }

    // The skeleton can be worked out more than once in a frame, as when a clip is sought: no time has passed, so nothing moves on
    private void Again(Skeleton3D sk)
    {
        if (!_known || !IsBlending) return;
        for (int i = 0; i < _joints.Length; i++)
        {
            Joint j = _joints[i];
            if (_begun == 2) sk.SetBonePoseRotation(i, j.Shown);
            else if (j.Off.LengthSquared() > 1e-8f) sk.SetBonePoseRotation(i, (new Quaternion(j.Off.Normalized(), j.Off.Length()) * sk.GetBonePoseRotation(i)).Normalized());
        }
        sk.SetBonePosePosition(_hip, _begun == 2 ? _hips : sk.GetBonePosePosition(_hip) + _hipsOff);
    }

    // A spring to nothing, as stiff as it can be without swinging past
    private void Settle(ref Vector3 off, ref Vector3 speed, float dt, float fade)
    {
        Vector3 pull = speed + off * _rate;
        off = (off + pull * dt) * fade;
        speed = (speed - pull * _rate * dt) * fade;
    }

    // The shortest turn that takes one rotation to another
    private static Vector3 Between(Quaternion from, Quaternion to)
    {
        Quaternion turn = (to * from.Inverse()).Normalized();
        if (turn.W < 0f) turn = -turn;
        Vector3 axis = new(turn.X, turn.Y, turn.Z);
        float sine = axis.Length();
        return sine < 1e-6f ? Vector3.Zero : axis / sine * 2f * Mathf.Atan2(sine, turn.W);
    }
}
