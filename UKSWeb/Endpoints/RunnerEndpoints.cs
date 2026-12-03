// Programs in the graph (Lab 6): starting a task in the sandbox's AlgorithmRunner, running it one
// wave at a time or on a timer, and reading what it did.
using Microsoft.AspNetCore.Mvc;
using UKS.Agents;

namespace UKSWeb;

/// <summary>What the sandbox's runner is doing. Names follow <see cref="AlgorithmRunner"/>.</summary>
/// <param name="IsRunning">A run is in progress.</param>
/// <param name="IsOnTimer">The run proceeds on a timer.</param>
/// <param name="ExecutedCount">How many Thoughts the run has executed.</param>
/// <param name="LastExecutedStep">The ID of the step executed most recently (to highlight it), or null.</param>
/// <param name="LastExecutedInstruction">That step's value in readable form, or null.</param>
/// <param name="LastLinkWritten">The link the run wrote most recently, in readable form, or null.</param>
/// <param name="StoppedAtLimit">The run was stopped because the sandbox reached its Thought limit.</param>
public record RunnerState(bool IsRunning, bool IsOnTimer, int ExecutedCount, string? LastExecutedStep,
    string? LastExecutedInstruction, string? LastLinkWritten, bool StoppedAtLimit);

public static class RunnerEndpoints
{
    private const int MinIntervalMs = 50, MaxIntervalMs = 5000;

    /// <summary>What the sandbox's runner is doing.</summary>
    [ProducesResponseType<RunnerState>(StatusCodes.Status200OK)]
    internal static IResult GetState(Sandbox sandbox)
    {
        lock (sandbox.Sync) return Results.Ok(State(sandbox));
    }

    /// <summary>
    /// Starts a task: the runner listens to it and fires its first step. A Task without steps of its
    /// own runs the Thought labeled <c>TASK_main</c>, as in Algorithm.xml. Any run in progress ends.
    /// </summary>
    /// <param name="task">The task's label.</param>
    [ProducesResponseType<RunnerState>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    [ProducesResponseType<ApiError>(404)]
    [ProducesResponseType<ApiError>(409)]
    internal static IResult Start(string? task, Sandbox sandbox, SandboxSettings settings)
    {
        if (string.IsNullOrWhiteSpace(task)) return Results.BadRequest(new ApiError("Enter a task."));
        lock (sandbox.Sync)
        {
            if (Quota.Reached(sandbox, settings) is IResult full) return full;
            var uks = sandbox.Store;
            var taskThought = uks.Labeled(task.Trim());
            if (taskThought is null) return Results.NotFound(new ApiError($"There is no task \"{task.Trim()}\"."));
            var program = taskThought.GetTargetOfFirstLinkOfType("steps") is SeqElement
                ? taskThought : uks.Labeled(taskThought.Label + "_main");
            if (program?.GetTargetOfFirstLinkOfType("steps") is not SeqElement)
                return Results.BadRequest(new ApiError($"\"{taskThought.Label}\" has no steps to run."));
            sandbox.RunnerStoppedAtLimit = false;
            RunnerOf(sandbox, settings).Start(program);
            sandbox.MarkChanged();
            return Results.Ok(State(sandbox));
        }
    }

    /// <summary>Runs one wave: everything that fired since the last one.</summary>
    [ProducesResponseType<RunnerState>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(409)]
    internal static IResult RunOnce(Sandbox sandbox, SandboxSettings settings)
    {
        lock (sandbox.Sync)
        {
            if (Quota.Reached(sandbox, settings) is IResult full) return full;
            RunnerOf(sandbox, settings).RunOnce();
            return Results.Ok(State(sandbox));
        }
    }

    /// <summary>
    /// Runs one wave every <paramref name="intervalMs"/> milliseconds until the run ends (slow
    /// motion); poll <c>GET /api/runner</c> to follow it.
    /// </summary>
    /// <param name="intervalMs">50 to 5000; default 250.</param>
    [ProducesResponseType<RunnerState>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    internal static IResult RunOnTimer(int? intervalMs, Sandbox sandbox, SandboxSettings settings)
    {
        int interval = intervalMs ?? 250;
        if (interval is < MinIntervalMs or > MaxIntervalMs)
            return Results.BadRequest(new ApiError($"Choose an interval from {MinIntervalMs} to {MaxIntervalMs} ms."));
        lock (sandbox.Sync)
        {
            var runner = RunnerOf(sandbox, settings);
            if (!runner.IsRunning) return Results.BadRequest(new ApiError("Start a task first."));
            runner.RunOnTimer(TimeSpan.FromMilliseconds(interval), sandbox.Sync);
            return Results.Ok(State(sandbox));
        }
    }

    /// <summary>Ends the run in progress, and its timer.</summary>
    [ProducesResponseType<RunnerState>(StatusCodes.Status200OK)]
    internal static IResult Stop(Sandbox sandbox)
    {
        lock (sandbox.Sync)
        {
            sandbox.Runner?.Stop();
            return Results.Ok(State(sandbox));
        }
    }

    // The sandbox's runner. A run on a timer is stopped before a wave once the sandbox has reached
    // its Thought limit (approximate, like every limit check: that wave still runs).
    private static AlgorithmRunner RunnerOf(Sandbox sandbox, SandboxSettings settings)
    {
        if (sandbox.Runner is { } existing) return existing;
        var runner = new AlgorithmRunner(sandbox.Store);
        runner.WaveExecuting += _ =>
        {
            if (Quota.AddedSoFar(sandbox) < settings.ThoughtLimit) return;
            sandbox.RunnerStoppedAtLimit = true;
            runner.Stop();
        };
        sandbox.Runner = runner;
        return runner;
    }

    private static RunnerState State(Sandbox sandbox)
    {
        var runner = sandbox.Runner;
        var step = runner?.LastExecutedStep;
        return new RunnerState(
            runner?.IsRunning ?? false,
            runner?.IsOnTimer ?? false,
            runner?.ExecutedCount ?? 0,
            step is null ? null : GraphSnapshot.Id(step),
            step?.VLU is null ? null : step.VLU is Link link ? link.ToString() : step.VLU.Label,
            runner?.LastLinkWritten?.ToString(),
            sandbox.RunnerStoppedAtLimit);
    }
}
