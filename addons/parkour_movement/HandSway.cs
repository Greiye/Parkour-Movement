using System;
using Godot;

namespace ParkourMovement;

// A weapon is never held quite still: the hand drifts a centimetre or so with the breath, more when tired or when the weapon is heavy.
// It moves the model only, never where a shot goes. Add it to the Skeleton3D after the last HandIK that moves the arms.
public partial class HandSway : SkeletonModifier3D
{
    public Func<float> Amount { get; set; } = () => 0f;     // 0 with empty hands or in the middle of a blow, 1 for something as heavy as a sword
    public Func<float> Tired { get; set; } = () => 0f;      // 0..1
    public Func<float> Grip { get; set; } = () => 1f;       // 1 = fresh grip, 0 = slipping off; drives the shake and re-grip below

    // Tremble amplitude in metres as the grip fails: still at grip >= 0.6, ~4 mm at 0.3, ~12 mm at 0.1, 16 mm at 0.
    // Smoothstepped between those points so it eases in rather than switching on.
    public static float ShakeAmplitude(float grip)
    {
        float Segment(float high, float low, float from, float to)
        {
            float t = Mathf.Clamp((high - grip) / (high - low), 0f, 1f);
            return Mathf.Lerp(from, to, t * t * (3f - 2f * t));
        }
        return grip >= 0.6f ? 0f
            : grip >= 0.3f ? Segment(0.6f, 0.3f, 0f, 0.004f)
            : grip >= 0.1f ? Segment(0.3f, 0.1f, 0.004f, 0.012f)
            : Segment(0.1f, 0f, 0.012f, 0.016f);
    }

    // How far a hand has slipped and must re-grip: 0 at grip >= 0.25, 1 at 0
    public static float SlipAmount(float grip) => Mathf.Clamp((0.25f - grip) / 0.25f, 0f, 1f);
    [Export] public float Metres { get; set; } = 0.012f;
    [Export] public float Degrees { get; set; } = 1.5f;

    public float Now { get; private set; }                  // how much of it there is just now

    private readonly int[] _arms = new int[2], _hands = new int[2];
    private float _time = GD.Randf() * 20f;                 // so that no two of them breathe together
    private float _shakeTime;                               // real time, for the grip tremble and the alternating re-grip

    public override void _Ready()
    {
        var sk = GetSkeleton();
        int Bone(string ending) { for (int i = 0; i < sk.GetBoneCount(); i++) if (sk.GetBoneName(i).EndsWith(ending)) return i; return -1; }
        (_arms[0], _arms[1], _hands[0], _hands[1]) = (Bone("LeftArm"), Bone("RightArm"), Bone("LeftHand"), Bone("RightHand"));
    }

    public override void _ProcessModificationWithDelta(double delta)
    {
        float dt = (float)delta, tired = Mathf.Clamp(Tired(), 0f, 1f);
        Now = Mathf.Lerp(Now, Amount() * (1f + tired), 1f - Mathf.Exp(-8f * dt));
        _time += dt * (1f + tired);
        _shakeTime += dt;
        // A failing grip trembles and slips even with empty hands, so it is not gated on the weapon sway
        float grip = Grip?.Invoke() ?? 1f, shake = ShakeAmplitude(grip), slip = SlipAmount(grip);
        if ((Now < 0.01f && shake <= 0f) || Array.IndexOf(_arms, -1) >= 0 || Array.IndexOf(_hands, -1) >= 0) return;
        var sk = GetSkeleton();
        // Slow waves that never line up, the breath the largest of them
        float aside = 0.6f * Mathf.Sin(_time * 0.9f) + 0.4f * Mathf.Sin(_time * 2.1f + 1f), up = 0.75f * Mathf.Sin(_time * 1.5f + 2f) + 0.25f * Mathf.Sin(_time * 2.7f);
        // One hand at a time slips down and re-grips, alternating every ~1.2 s: down fast, hold, climb back, rest
        int slipping = (int)(_shakeTime / 1.2f) % 2;
        float phase = _shakeTime % 1.2f / 1.2f;
        float regrip = slip <= 0f ? 0f
            : phase < 0.25f ? Smooth(phase / 0.25f)
            : phase < 0.55f ? 1f
            : phase < 0.85f ? 1f - Smooth((phase - 0.55f) / 0.3f)
            : 0f;
        // Both arms by as much, so a hand on the same grip stays there
        for (int i = 0; i < 2; i++)
        {
            Transform3D arm = sk.GetBoneGlobalPose(_arms[i]);
            Vector3 reach = sk.GetBoneGlobalPose(_hands[i]).Origin - arm.Origin, along = reach.Normalized();
            float lever = Mathf.Max(reach.Length() * sk.GlobalBasis.Scale.X, 0.2f);
            // Turn the arm so the hand moves `metres` toward `way`, without detaching the shoulder
            void MoveHand(Vector3 way, float metres)
            {
                Vector3 axis = along.Cross(way);
                if (axis.LengthSquared() < 1e-6f || metres <= 0f) return;
                arm.Basis = new Basis(axis.Normalized(), metres * axis.Length() / lever) * arm.Basis;
                sk.SetBoneGlobalPose(_arms[i], arm);
            }
            if (Now >= 0.01f) MoveHand(Vector3.Right * aside + Vector3.Up * up, Metres * Now);
            if (shake > 0f)
            {
                // High-frequency tremble, each hand on its own phase so they don't shake in lockstep
                float p = i * 2.4f;
                Vector3 jitter = (Vector3.Right * Mathf.Sin(_shakeTime * 43f + p)
                    + Vector3.Up * Mathf.Sin(_shakeTime * 37f + p * 1.7f)
                    + Vector3.Forward * 0.6f * Mathf.Sin(_shakeTime * 51f + p * 0.6f)) * 0.75f;
                MoveHand(jitter, shake);
                if (i == slipping && regrip > 0f)
                    MoveHand((Vector3.Down * 0.8f + Vector3.Forward * 0.6f).Normalized(), 0.045f * slip * regrip);
            }
            Transform3D hand = sk.GetBoneGlobalPose(_hands[i]);
            float twist = Now >= 0.01f ? Mathf.DegToRad(Degrees) * Now * Mathf.Sin(_time * 1.1f + 0.5f) : 0f;
            if (shake > 0f) twist += shake / 0.016f * 0.03f * Mathf.Sin(_shakeTime * 47f + i * 3.1f);
            if (twist != 0f)
            {
                hand.Basis = new Basis(along, twist) * hand.Basis;
                sk.SetBoneGlobalPose(_hands[i], hand);
            }
        }

        static float Smooth(float t) { t = Mathf.Clamp(t, 0f, 1f); return t * t * (3f - 2f * t); }
    }
}
