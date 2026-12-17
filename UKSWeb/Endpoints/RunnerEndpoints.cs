// Algorithms (Lab 5): starting a task in the sandbox's AlgorithmRunner, running it one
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
/// <param name="LastWave">What the last wave executed, in readable form (a step as "step: " and its instruction).</param>
/// <param name="LastWaveIds">The IDs of what the last wave executed: steps, instructions and context blocks.</param>
public record RunnerState(bool IsRunning, bool IsOnTimer, int ExecutedCount, string? LastExecutedStep,
    string? LastExecutedInstruction, string? LastLinkWritten, bool StoppedAtLimit, string[] LastWave, string[] LastWaveIds);

/// <summary>A context block's cases and the one that would run.</summary>
/// <param name="Block">The context block's label.</param>
/// <param name="Chosen">The label of the best case (highest score above 0), or null if none scores above 0.</param>
/// <param name="Cases">Its cases, in order (the first wins a tie).</param>
public record ContextCases(string Block, string? Chosen, ContextCase[] Cases);

/// <summary>One case of a context block.</summary>
/// <param name="Label">The case's label.</param>
/// <param name="Response">The label of what runs when it is chosen.</param>
/// <param name="Score">The weights of its tests that hold, added up.</param>
/// <param name="Tests">Its tests (TYPE.? links), each with the weight of its <c>has</c> link.</param>
public record ContextCase(string Label, string Response, float Score, ContextTest[] Tests);

/// <summary>A test of a context case.</summary>
/// <param name="Test">The test in bracket notation; a path is shown by its label, e.g. <c>@.^a1 REF</c>.</param>
/// <param name="Weight">The weight of the case's <c>has</c> link to it.</param>
public record ContextTest(string Test, float Weight);

/// <summary>A program as its blocks, in the order the program reaches them.</summary>
/// <param name="Task">The task's label.</param>
/// <param name="Blocks">The task's own block first, then each block its steps or cases lead to.</param>
public record ProgramView(string Task, ProgramBlock[] Blocks);

/// <summary>A block of a program: a code block (steps) or a context block (cases).</summary>
/// <param name="Label">The block's label.</param>
/// <param name="Kind"><c>code</c> or <c>context</c>.</param>
/// <param name="Steps">A code block's steps in order (none: the program ends there).</param>
/// <param name="Chosen">A context block's best case now, or null.</param>
/// <param name="Cases">A context block's cases, as <c>GET /api/runner/context</c> gives them.</param>
/// <param name="Id">The block's ID, as <see cref="RunnerState.LastWaveIds"/> gives it.</param>
public record ProgramBlock(string Label, string Kind, ProgramStep[] Steps, string? Chosen, ContextCase[] Cases, string Id);

/// <summary>A step of a code block.</summary>
/// <param name="Id">The step's ID, as <see cref="RunnerState.LastExecutedStep"/> gives it.</param>
/// <param name="Kind"><c>instruction</c> (a link to write) or <c>block</c> (another block runs).</param>
/// <param name="Label">The instruction's or block's label.</param>
/// <param name="Text">An instruction in bracket notation; a block's label.</param>
/// <param name="ValueId">The ID of the instruction or block the step holds.</param>
public record ProgramStep(string Id, string Kind, string Label, string Text, string ValueId);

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
            sandbox.RunnerLastWave = [];
            sandbox.RunnerLastWaveIds = [];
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

    /// <summary>
    /// Executes one instruction by itself (<see cref="AlgorithmRunner.ExecuteInstruction"/>): an
    /// assignment writes its link, following its <c>@</c> paths. Any run in progress ends.
    /// </summary>
    /// <param name="instruction">The instruction's label.</param>
    [ProducesResponseType<RunnerState>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    [ProducesResponseType<ApiError>(404)]
    [ProducesResponseType<ApiError>(409)]
    internal static IResult ExecuteInstruction(string? instruction, Sandbox sandbox, SandboxSettings settings)
    {
        if (string.IsNullOrWhiteSpace(instruction)) return Results.BadRequest(new ApiError("Enter an instruction."));
        lock (sandbox.Sync)
        {
            if (Quota.Reached(sandbox, settings) is IResult full) return full;
            if (sandbox.Store.Labeled(instruction.Trim()) is not Thought thought)
                return Results.NotFound(new ApiError($"There is no instruction \"{instruction.Trim()}\"."));
            if (thought is Link link && (Unresolved(link.From) ?? Unresolved(link.To)) is string why)
                return Results.BadRequest(new ApiError($"Nothing changed: {why}"));
            sandbox.RunnerStoppedAtLimit = false;
            sandbox.RunnerLastWave = [];
            sandbox.RunnerLastWaveIds = [];
            if (!RunnerOf(sandbox, settings).ExecuteInstruction(thought))
                return Results.BadRequest(new ApiError($"\"{thought.Label}\" is not an instruction."));
            sandbox.MarkChanged();
            return Results.Ok(State(sandbox));
        }
    }

    /// <summary>
    /// The cases of a context block as they score now (<see cref="AlgorithmAgents.ScoreContextCase"/>),
    /// in order, and the one that would run (<see cref="AlgorithmAgents.SelectBestContextCase"/>).
    /// </summary>
    /// <param name="block">The context block's label.</param>
    [ProducesResponseType<ContextCases>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    [ProducesResponseType<ApiError>(404)]
    internal static IResult GetContextCases(string? block, Sandbox sandbox)
    {
        if (string.IsNullOrWhiteSpace(block)) return Results.BadRequest(new ApiError("Enter a context block."));
        lock (sandbox.Sync)
        {
            var uks = sandbox.Store;
            uks.EnsureAlgorithmStructure();  // followPath on @, so paths read as written
            if (uks.Labeled(block.Trim()) is not Thought root)
                return Results.NotFound(new ApiError($"There is no context block \"{block.Trim()}\"."));
            return Results.Ok(new ContextCases(root.Label, uks.SelectBestContextCase(root)?.Case?.Label, CasesOf(uks, root)));
        }
    }

    private static ContextCase[] CasesOf(global::UKS.UKS uks, Thought root)
    {
        var has = uks.Labeled("has");
        return root.Children
            .Where(c => c.GetTargetOfFirstLinkOfType("response") is not null)
            .Select(c => new ContextCase(c.Label, c.GetTargetOfFirstLinkOfType("response")!.Label,
                uks.ScoreContextCase(c),
                c.LinksTo.Where(l => ReferenceEquals(l.LinkType, has) && l.To is Link)
                    .Select(l => new ContextTest(ActionEndpoints.Readable(l.To!), l.Weight)).ToArray()))
            .ToArray();
    }

    /// <summary>
    /// A program's blocks, starting at the task: a code block's steps (an instruction, or another
    /// block that runs), a context block's cases as they score now, and every block those lead to.
    /// </summary>
    /// <param name="task">The task's label (a Task without steps of its own: its <c>_main</c>).</param>
    [ProducesResponseType<ProgramView>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    [ProducesResponseType<ApiError>(404)]
    internal static IResult GetProgram(string? task, Sandbox sandbox)
    {
        if (string.IsNullOrWhiteSpace(task)) return Results.BadRequest(new ApiError("Enter a task."));
        lock (sandbox.Sync)
        {
            var uks = sandbox.Store;
            uks.EnsureAlgorithmStructure();  // followPath on @, so paths read as written
            if (uks.Labeled(task.Trim()) is not Thought taskThought)
                return Results.NotFound(new ApiError($"There is no task \"{task.Trim()}\"."));
            var start = taskThought.GetTargetOfFirstLinkOfType("steps") is SeqElement
                ? taskThought : uks.Labeled(taskThought.Label + "_main") ?? taskThought;
            List<ProgramBlock> blocks = [];
            HashSet<Thought> seen = new(ReferenceEqualityComparer.Instance);
            Queue<Thought> toVisit = new([start]);
            while (toVisit.TryDequeue(out var block))
            {
                if (!seen.Add(block)) continue;
                if (block is not Link && block is not SeqElement &&
                    block.Children.Any(c => c.GetTargetOfFirstLinkOfType("response") is not null))
                {
                    var cases = CasesOf(uks, block);
                    foreach (var item in cases) if (uks.Labeled(item.Response) is Thought response) toVisit.Enqueue(response);
                    blocks.Add(new ProgramBlock(block.Label, "context", [], uks.SelectBestContextCase(block)?.Case?.Label, cases, GraphSnapshot.Id(block)));
                    continue;
                }
                List<ProgramStep> steps = [];
                foreach (var element in uks.EnumerateSequenceElements(block.GetTargetOfFirstLinkOfType("steps") as SeqElement))
                {
                    if (uks.GetElementValue(element) is not Thought value) continue;
                    if (value is Link) steps.Add(new ProgramStep(GraphSnapshot.Id(element), "instruction", value.Label, ActionEndpoints.Readable(value), GraphSnapshot.Id(value)));
                    else { steps.Add(new ProgramStep(GraphSnapshot.Id(element), "block", value.Label, value.Label, GraphSnapshot.Id(value))); toVisit.Enqueue(value); }
                }
                blocks.Add(new ProgramBlock(block.Label, "code", [.. steps], null, [], GraphSnapshot.Id(block)));
            }
            return Results.Ok(new ProgramView(taskThought.Label, [.. blocks]));
        }
    }

    // Why a path operand (@.^a1 REF NXT) leads nowhere now: where it stops. Null if it resolves.
    private static string? Unresolved(Thought? operand)
    {
        if (operand is null || !operand.HasProperty("followPath") || operand.Store.ResolvePath(operand) is not null) return null;
        if (operand is not SeqElement { VLU: Thought current } path) return $"{operand.Label} is not a path.";
        for (var element = path.NXT; element?.VLU is Thought type; element = element.NXT)
        {
            var next = current.LinksTo.FirstOrDefault(link => ReferenceEquals(link.LinkType, type))?.To;
            if (next is null) return $"{operand.Label} leads nowhere, because {Named(current)} has no {type.Label}.";
            current = next;
        }
        return $"{operand.Label} leads nowhere.";
    }

    // A sequence element by the value it holds (the element holding t), anything else by its label.
    private static string Named(Thought thought) =>
        thought is SeqElement { VLU: Thought value } ? $"the element holding {value.Label.Replace("c:", "")}" : thought.Label;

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
        // Links a program writes stay until changed, so readers can examine them (Lab 5).
        var runner = new AlgorithmRunner(sandbox.Store) { WorkingLinkLifetime = Thought.Forever };
        runner.WaveExecuting += wave =>
        {
            sandbox.RunnerLastWaveIds = wave.Select(GraphSnapshot.Id).ToArray();
            sandbox.RunnerLastWave = wave.Select(t => t is SeqElement { VLU: not null } step
                ? "step: " + ActionEndpoints.Readable(step.VLU) : ActionEndpoints.Readable(t)).ToArray();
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
            step?.VLU is null ? null : ActionEndpoints.Readable(step.VLU),
            runner?.LastLinkWritten?.ToString(),
            sandbox.RunnerStoppedAtLimit,
            sandbox.RunnerLastWave,
            sandbox.RunnerLastWaveIds);
    }
}
