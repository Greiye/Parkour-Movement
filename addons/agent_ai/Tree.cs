using System;

namespace AgentAi;

public enum Status { Success, Failure, Running }

// Minimal behavior tree. A tree is a function and keeps no state, so one tree serves every agent of a type and there is nothing to save.
public static class Tree
{
    // Runs children in order until one doesn't fail
    public static Func<T, Status> Select<T>(params Func<T, Status>[] children) => agent =>
    {
        foreach (var child in children) if (child(agent) is var status && status != Status.Failure) return status;
        return Status.Failure;
    };

    // Runs children in order until one doesn't succeed
    public static Func<T, Status> Sequence<T>(params Func<T, Status>[] children) => agent =>
    {
        foreach (var child in children) if (child(agent) is var status && status != Status.Success) return status;
        return Status.Success;
    };

    public static Func<T, Status> Cond<T>(Func<T, bool> test) => agent => test(agent) ? Status.Success : Status.Failure;
}
