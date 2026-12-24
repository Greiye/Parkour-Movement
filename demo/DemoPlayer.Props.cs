using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Things to pick up, throw and break: the hands for it, the sounds, and where they stand in the demo.
public partial class DemoPlayer
{
    public PropHands PropHands { get; private set; }
    public PropSpots PropSpots { get; private set; }
    public static readonly Vector3 PropYard = new(-16f, 0f, 19f);        // middle of the test station's floor

    private void SetUpProps()
    {
        AddChild(PropHands = new PropHands { Classes = Classes, Ik = Weapons.Ik, Skeleton = Weapons.Skeleton, Glow = GrabGlow.Shine() });
        PropHands.Taken += prop => { Flash($"Picked up a {prop.Kind.Name}"); HitSounds.Play("seize", prop.GlobalPosition, -4f, prop.Kind.Heavy ? 0.8f : 1.1f); };
        PropHands.Thrown += prop => { Flash("Throw"); HitSounds.Play(prop.Kind.Heavy ? "hammer_swing" : "swing", prop.GlobalPosition); Animator.Sounds.Say("effort"); };
        PropHands.Dropped += _ => Flash("Put down");
        Prop.AnyBroke += HearBreak;
        Prop.Knocked += HearKnock;
        TreeExiting += () => { Prop.AnyBroke -= HearBreak; Prop.Knocked -= HearKnock; PropKind.Forget(); };
        CallDeferred(nameof(PutOutProps));
    }

    private void HearBreak(Prop prop, Vector3 at)
    {
        HitSounds.Play(prop.Kind.Breaks, at, 3f, prop.Kind.Solid ? 0.8f : 1f);
        if (prop.Kind.Surface == "wood") HitSounds.Play("slam", at, prop.Kind.Solid ? 0f : -6f, prop.Kind.Solid ? 0.9f : 1.3f);
        ParkourClasses.CombatFx.Burst(prop.GetParent<Node3D>(), at, prop.Kind.Inside with { A = 1f }, 18, 3f, 0.05f);
    }

    private void HearKnock(Prop prop, Vector3 at, float hard)
        => HitSounds.Play(prop.Kind.Surface == "wood" ? "bullet_wood" : "stick_stone", at, Mathf.Clamp(hard - 9f, -8f, 2f), prop.Kind.Heavy ? 0.7f : 0.95f);

    private void PutOutProps()
    {
        GetParent().AddChild(PropSpots = new PropSpots { Name = "Props" });
        void Put(PropKind kind, Vector3 middle, float x, float z, float yaw = 0f, float up = 0f) => PropSpots.Add(kind, middle + new Vector3(x, up, z), yaw);
        // The station: a table laid for a brawl, things to throw, and a stack to bring down
        var yard = PropYard;
        float top = PropKind.Table.Mesh.GetAabb().Size.Y + 0.02f, high = PropKind.Crate.Mesh.GetAabb().Size.Y + 0.02f;
        Put(PropKind.Table, yard, 0f, -2.5f);
        for (int i = 0; i < 3; i++) Put(PropKind.Bottle, yard, -0.5f + i * 0.5f, -2.4f, up: top);
        Put(PropKind.Chair, yard, -1.6f, -2.5f, Mathf.Pi * 0.5f);
        Put(PropKind.Chair, yard, 1.6f, -2.5f, -Mathf.Pi * 0.5f);
        Put(PropKind.Stool, yard, -3f, -1f);
        Put(PropKind.Stool, yard, -3f, -2.2f);
        Put(PropKind.Box, yard, 3f, -0.8f, 0.3f);
        Put(PropKind.Box, yard, 3.1f, -1.8f);
        Put(PropKind.Barrel, yard, 4.2f, -3f);
        Put(PropKind.Barrel, yard, -4.2f, -3f);
        Put(PropKind.Cabinet, yard, 0f, -5f);
        for (int i = 0; i < 3; i++) Put(PropKind.Crate, yard, -1f + i, -7f);
        for (int i = 0; i < 2; i++) Put(PropKind.Crate, yard, -0.5f + i, -7f, up: high);
        // And round the edge of the class arena
        Put(PropKind.Chair, Arena, -8.5f, -3f, 0.6f, -0.1f);
        Put(PropKind.Stool, Arena, -8.5f, -1.5f, 0f, -0.1f);
        Put(PropKind.Bottle, Arena, -8.3f, 0f, 0f, -0.1f);
        Put(PropKind.Crate, Arena, 9f, -3f, 0.2f, -0.1f);
        Put(PropKind.Box, Arena, 9f, -1.4f, 0f, -0.1f);
        Put(PropKind.Barrel, Arena, 9f, 0.4f, 0f, -0.1f);
    }
}
