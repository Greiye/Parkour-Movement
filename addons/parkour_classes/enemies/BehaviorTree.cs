using System;

namespace ParkourClasses;

public enum Status { Success, Failure, Running }

// A small behaviour tree. Every node is asked again each time, from the top, so whatever matters more always interrupts.
public abstract class Behavior
{
    public abstract Status Tick(float dt);

    // The first that doesn't fail
    public static Behavior Select(params Behavior[] children) => new Branch(children, Status.Failure);
    // Each in turn, until one doesn't succeed
    public static Behavior Sequence(params Behavior[] children) => new Branch(children, Status.Success);
    public static Behavior When(Func<bool> test, params Behavior[] then) => Sequence([new Leaf(_ => test() ? Status.Success : Status.Failure), .. then]);
    public static Behavior Do(Func<float, Status> act) => new Leaf(act);
    public static Behavior Do(Action<float> act) => new Leaf(dt => { act(dt); return Status.Running; });

    private sealed class Leaf(Func<float, Status> act) : Behavior
    {
        public override Status Tick(float dt) => act(dt);
    }

    private sealed class Branch(Behavior[] children, Status goesOn) : Behavior
    {
        public override Status Tick(float dt)
        {
            foreach (var child in children) if (child.Tick(dt) is var now && now != goesOn) return now;
            return goesOn;
        }
    }
}
