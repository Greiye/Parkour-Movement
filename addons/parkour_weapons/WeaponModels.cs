using System;
using Godot;

namespace ParkourWeapons;

// Simple built-in models and sounds, so nothing needs importing. -Z is forward, +Y is up.
public static class WeaponModels
{
    private static StandardMaterial3D Paint(float grey, float metal) => new() { AlbedoColor = new Color(grey, grey, grey * 1.05f), Metallic = metal, Roughness = 0.45f };

    private static void Box(Node3D parent, Vector3 size, Vector3 at, Material paint, float pitch = 0f) =>
        parent.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size, Material = paint }, Position = at, Rotation = new Vector3(pitch, 0f, 0f) });

    public static Node3D Pistol()
    {
        var gun = new Node3D { Name = "Pistol" };
        var dark = Paint(0.1f, 0.6f);
        Box(gun, new(0.028f, 0.034f, 0.19f), new(0f, 0.05f, -0.055f), dark);
        Box(gun, new(0.024f, 0.022f, 0.15f), new(0f, 0.024f, -0.045f), Paint(0.16f, 0.2f));
        Box(gun, new(0.026f, 0.11f, 0.045f), new(0f, -0.03f, 0.02f), Paint(0.07f, 0f), 0.25f);
        Box(gun, new(0.008f, 0.006f, 0.05f), new(0f, -0.012f, -0.035f), dark);
        Box(gun, new(0.004f, 0.01f, 0.006f), new(0f, 0.071f, -0.14f), dark);
        return gun;
    }

    public static readonly Vector3 Muzzle = new(0f, 0.05f, -0.16f);

    public static Node3D Knife()
    {
        var knife = new Node3D { Name = "Knife" };
        var steel = Paint(0.75f, 0.9f);
        Box(knife, new(0.022f, 0.03f, 0.115f), Vector3.Zero, Paint(0.08f, 0f));
        Box(knife, new(0.03f, 0.05f, 0.01f), new(0f, 0f, -0.06f), Paint(0.2f, 0.7f));
        Box(knife, new(0.005f, 0.03f, 0.13f), new(0f, 0f, -0.13f), steel);
        knife.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.03f, 0.05f, 0.005f), Material = steel },
            Transform = new Transform3D(new Basis(Vector3.Up, Vector3.Forward, Vector3.Left), new Vector3(0f, 0f, -0.22f)),
        });
        return knife;
    }

    // A short sledgehammer, held near the end
    public static Node3D Hammer()
    {
        var hammer = new Node3D { Name = "Hammer" };
        var iron = Paint(0.3f, 0.8f);
        Box(hammer, new(0.03f, 0.036f, 0.62f), new(0f, 0f, -0.22f), new StandardMaterial3D { AlbedoColor = new Color(0.4f, 0.26f, 0.14f), Roughness = 0.8f });
        Box(hammer, new(0.09f, 0.21f, 0.09f), new(0f, 0f, -0.52f), iron);
        Box(hammer, new(0.1f, 0.03f, 0.1f), new(0f, 0.1f, -0.52f), iron);
        Box(hammer, new(0.1f, 0.03f, 0.1f), new(0f, -0.1f, -0.52f), iron);
        return hammer;
    }

    // Long enough in the grip for a second hand
    public static Node3D Sword()
    {
        var sword = new Node3D { Name = "Sword" };
        var steel = Paint(0.78f, 0.9f);
        var brass = new StandardMaterial3D { AlbedoColor = new Color(0.62f, 0.48f, 0.2f), Metallic = 0.7f, Roughness = 0.4f };
        Box(sword, new(0.026f, 0.034f, 0.25f), new(0f, 0f, 0.035f), new StandardMaterial3D { AlbedoColor = new Color(0.22f, 0.12f, 0.07f), Roughness = 0.9f });
        Box(sword, new(0.045f, 0.045f, 0.045f), new(0f, 0f, 0.18f), brass);
        Box(sword, new(0.03f, 0.22f, 0.025f), new(0f, 0f, -0.1f), brass);
        Box(sword, new(0.01f, 0.05f, 0.76f), new(0f, 0f, -0.49f), steel);
        Box(sword, new(0.014f, 0.012f, 0.6f), new(0f, 0f, -0.41f), Paint(0.55f, 0.9f));
        sword.AddChild(new MeshInstance3D
        {
            Mesh = new PrismMesh { Size = new Vector3(0.05f, 0.08f, 0.01f), Material = steel },
            Transform = new Transform3D(new Basis(Vector3.Up, Vector3.Forward, Vector3.Left), new Vector3(0f, 0f, -0.91f)),
        });
        return sword;
    }

    // Puts a weapon in the right hand of a Mixamo-style skeleton, in metres whatever the skeleton's scale
    public static Node3D InHand(Skeleton3D skeleton, Node3D weapon, bool left = false)
    {
        int Bone(string ending) { for (int i = 0; i < skeleton.GetBoneCount(); i++) if (skeleton.GetBoneName(i).EndsWith(ending)) return i; return 0; }
        int hand = Bone(left ? "LeftHand" : "RightHand");
        float scale = skeleton.GlobalBasis.Scale.X;
        Transform3D wrist = skeleton.GetBoneGlobalRest(hand);
        Vector3 along = (wrist.Origin - skeleton.GetBoneGlobalRest(Bone(left ? "LeftForeArm" : "RightForeArm")).Origin).Normalized(), thumb = ParkourMovement.HandIK.Thumb(along);
        var grip = new Transform3D(new Basis(along.Cross(thumb), thumb, -along) * Basis.FromScale(Vector3.One / scale), wrist.Origin + along * (0.09f / scale));
        var holder = new BoneAttachment3D { BoneName = skeleton.GetBoneName(hand) };
        skeleton.AddChild(holder);
        holder.AddChild(weapon);
        weapon.Transform = wrist.AffineInverse() * grip;
        return weapon;
    }

    public static AudioStreamWav Shot() => Noise(0.35f, 16f, 0.9f, 90f);
    public static AudioStreamWav Thunk() => Noise(0.12f, 45f, 0.5f, 160f);

    private static AudioStreamWav Noise(float seconds, float decay, float volume, float hum)
    {
        const int rate = 22050;
        var random = new Random(1);
        var data = new byte[(int)(seconds * rate) * 2];
        float smooth = 0f;
        for (int i = 0; i < data.Length / 2; i++)
        {
            float t = i / (float)rate;
            smooth = Mathf.Lerp(smooth, (float)random.NextDouble() * 2f - 1f, 0.5f);
            float v = Mathf.Clamp((smooth * 1.4f + 0.5f * Mathf.Sin(Mathf.Tau * hum * t)) * Mathf.Exp(-decay * t) * volume, -1f, 1f);
            BitConverter.TryWriteBytes(data.AsSpan(i * 2), (short)(v * 32000f));
        }
        return new AudioStreamWav { Format = AudioStreamWav.FormatEnum.Format16Bits, MixRate = rate, Data = data };
    }
}
