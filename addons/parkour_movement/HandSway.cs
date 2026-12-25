using System;
using Godot;

namespace ParkourMovement;

// A weapon is never held quite still: the hand drifts a centimetre or so with the breath, more when tired or when the weapon is heavy.
// It moves the model only, never where a shot goes. Add it to the Skeleton3D after the last HandIK that moves the arms.
public partial class HandSway : SkeletonModifier3D
{
    public Func<float> Amount { get; set; } = () => 0f;     // 0 with empty hands or in the middle of a blow, 1 for something as heavy as a sword
    public Func<float> Tired { get; set; } = () => 0f;      // 0..1
    [Export] public float Metres { get; set; } = 0.012f;
    [Export] public float Degrees { get; set; } = 1.5f;

    public float Now { get; private set; }                  // how much of it there is just now

    private readonly int[] _arms = new int[2], _hands = new int[2];
    private float _time = GD.Randf() * 20f;                 // so that no two of them breathe together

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
        if (Now < 0.01f || Array.IndexOf(_arms, -1) >= 0 || Array.IndexOf(_hands, -1) >= 0) return;
        var sk = GetSkeleton();
        // Slow waves that never line up, the breath the largest of them
        float aside = 0.6f * Mathf.Sin(_time * 0.9f) + 0.4f * Mathf.Sin(_time * 2.1f + 1f), up = 0.75f * Mathf.Sin(_time * 1.5f + 2f) + 0.25f * Mathf.Sin(_time * 2.7f);
        // Both arms by as much, so a hand on the same grip stays there
        for (int i = 0; i < 2; i++)
        {
            Transform3D arm = sk.GetBoneGlobalPose(_arms[i]);
            Vector3 reach = sk.GetBoneGlobalPose(_hands[i]).Origin - arm.Origin, along = reach.Normalized();
            Vector3 way = Vector3.Right * aside + Vector3.Up * up, axis = along.Cross(way);
            if (axis.LengthSquared() < 1e-6f) continue;
            arm.Basis = new Basis(axis.Normalized(), Metres * Now * axis.Length() / Mathf.Max(reach.Length() * sk.GlobalBasis.Scale.X, 0.2f)) * arm.Basis;
            sk.SetBoneGlobalPose(_arms[i], arm);
            Transform3D hand = sk.GetBoneGlobalPose(_hands[i]);
            hand.Basis = new Basis(along, Mathf.DegToRad(Degrees) * Now * Mathf.Sin(_time * 1.1f + 0.5f)) * hand.Basis;
            sk.SetBoneGlobalPose(_hands[i], hand);
        }
    }
}
