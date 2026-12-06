/*
 * Brain Simulator Thought
 *
 * Copyright (c) 2026 Charles Simon
 *
 * This file is part of Brain Simulator Thought and is licensed under
 * the MIT License. You may use, copy, modify, merge, publish, distribute,
 * sublicense, and/or sell copies of this software under the terms of
 * the MIT License.
 *
 * See the LICENSE file in the project root for full license information.
 */

// Algorithms made of Thoughts. There is no program counter: an instruction that fires executes
// itself, and what it fires executes next. AlgorithmAgents defines the Thoughts algorithms are built
// from and chooses among a context block's cases; AlgorithmRunner executes (UKS/ALGORITHMS.md).

using UKS.Helpers;

namespace UKS.Agents;

/// <summary>
/// Agents that execute algorithms stored as Thoughts.
/// </summary>
/// <remarks>
/// An algorithm is a <c>Task</c> whose <c>steps</c> link leads to a sequence of instructions. An
/// instruction is an assignment (a link whose type is TYPE.!, such as <c>[p1→REF.!→TRUE]</c>), a
/// call (another Task), or a context block: a Thought whose children are cases, each with
/// <c>has</c> links to tests (TYPE.? links) and a <c>response</c> to run when it is the best match.
/// A <c>variable</c> holds its value through an exclusive <c>REF</c> link; a path such as
/// <c>^a1 REF NXT</c> (a sequence marked <c>followPath</c>) starts at its first value and follows
/// a link of each next value's type. A finished block returns to the Thought its <c>retVal</c>
/// link names. <see cref="AlgorithmRunner"/> executes them.
/// </remarks>
public static class AlgorithmAgents
{
    /// <summary>
    /// Defines the Thoughts algorithms are built from, if they are missing. Safe to call more than once.
    /// </summary>
    public static void EnsureAlgorithmStructure(this UKS store)
    {
        // Kinds of Thought.
        store.GetOrAddThought("Task", "Thought");
        store.GetOrAddThought("variable", "Thought");

        // Link types.
        store.GetOrAddThought("steps", "LinkType");                      // a Task's first instruction
        store.GetOrAddThought("response", "LinkType");                   // a case's block to run
        store.GetOrAddThought("retVal", "LinkType");                     // where a finished block returns
        store.GetOrAddThought("REF", "LinkType")!.AddProperty("isExclusive"); // a variable's value

        // Paths and comparisons.
        store.GetOrAddThought("followPath", "Property");
        store.GetOrAddThought("@", "Property")!.AddProperty("followPath");
        store.GetOrAddThought("isEqual", "Property");
        store.GetOrAddThought("Comparison", "LinkType");
        store.GetOrAddThought("same", "Comparison")!.AddProperty("isEqual");
        store.GetOrAddThought("EQ", "Comparison");
        store.GetOrAddThought("GT", "Comparison");
    }

    /// <summary>
    /// What an operand of an instruction stands for. A path (a sequence with the <c>followPath</c>
    /// property, such as <c>^a1 REF NXT</c>) starts at its first value and follows a link of each next
    /// value's type; null if a link is missing. Anything else stands for itself.
    /// </summary>
    public static Thought? ResolvePath(this UKS store, Thought? operand)
    {
        if (operand is null) return null;
        if (!operand.HasProperty("followPath")) return operand;
        // Do not flatten: a sequence used as an element is itself an ordinary Thought.
        if (operand is not SeqElement path || path.VLU is null) return null;
        Thought current = path.VLU;
        HashSet<Thought> visited = new(ReferenceEqualityComparer.Instance) { path };
        for (SeqElement? element = path.NXT; element is not null; element = element.NXT)
        {
            if (!visited.Add(element) || element.VLU is null) return null;
            Thought? next = current.LinksTo.FirstOrDefault(link => ReferenceEquals(link.LinkType, element.VLU))?.To;
            if (next is null) return null;
            current = next;
        }
        return current;
    }

    /// <summary>
    /// The case of a context block that best matches what the UKS holds now: the child whose
    /// <c>has</c> tests score highest (null if none scores above 0).
    /// </summary>
    /// <param name="store">The UKS holding the context block.</param>
    /// <param name="contextRoot">The context block; its children are the cases.</param>
    /// <param name="resolveOperand">What a test's operand stands for; by default <see cref="ResolvePath"/>.</param>
    public static ContextCaseResult? SelectBestContextCase(this UKS store, Thought contextRoot,
        Func<Thought, Thought?>? resolveOperand = null)
    {
        if (contextRoot is null) return null;
        resolveOperand ??= t => store.ResolvePath(t);

        Thought? bestCase = null;
        Thought? bestResponse = null;
        float bestWeight = 0;
        foreach (Thought caseThought in contextRoot.Children)
        {
            float weight = store.ScoreContextCase(caseThought, resolveOperand);
            if (weight <= bestWeight) continue;
            bestCase = caseThought;
            bestResponse = caseThought.GetTargetOfFirstLinkOfType("response");
            bestWeight = weight;
        }
        if (bestCase is null) return null;
        return new ContextCaseResult { Case = bestCase, Response = bestResponse, Weight = bestWeight };
    }

    /// <summary>
    /// How well a case matches: for each of its tests that holds, the weight of its <c>has</c> link
    /// (times the test's own weight, for a query test).
    /// </summary>
    public static float ScoreContextCase(this UKS store, Thought caseThought,
        Func<Thought, Thought?>? resolveOperand = null)
    {
        if (caseThought is null) return 0;
        resolveOperand ??= t => store.ResolvePath(t);
        float weight = 0;

        // Each test is a has link to a query pattern: [case->has->[p1->REF.?->TRUE]].
        foreach (Link l in CaseTests(store, caseThought))
        {
            Link test = (Link)l.To!;
            // REF.? tests REF.
            Thought? testType = store.GetPlainLinkType(test.LinkType);
            Thought? src = resolveOperand(test.From!);
            Thought? target = resolveOperand(test.To!);
            // Unresolved operands contribute no score.
            if (src is null || target is null) continue;

            bool equality = test.LinkType!.HasProperty("isEqual") || testType?.HasProperty("isEqual") == true;
            if (equality)
            {
                bool equal = ReferenceEquals(src, target);
                if (test.LinkType.HasProperty("isNegative")) equal = !equal;
                if (equal) weight += l.Weight;
                continue;
            }
            if (testType is null) continue;

            // is.not.? tests for a stored is.not link; it does not mean the absence of is.
            if (TestHolds(store, src, testType, target)) weight += l.Weight * test.Weight;
        }
        return weight;
    }

    /// <summary>
    /// Keeps the inherited links that come from the preferred is-a category of the context block's
    /// best case (the target of its is-a test about <paramref name="subject"/>); local links are always kept.
    /// </summary>
    public static IReadOnlyList<Link> FilterLinksByContext(this UKS store, IReadOnlyList<Link> links,
        Thought subject, Thought contextRoot, Func<Thought, Thought?>? resolveOperand = null)
    {
        resolveOperand ??= t => store.ResolvePath(t);
        ContextCaseResult? best = store.SelectBestContextCase(contextRoot, resolveOperand);
        if (best?.Case is null) return links;

        Thought? preferredCategory = store.InferCategoryFromCase(best.Case, subject, resolveOperand);
        if (preferredCategory is null) return links;

        // Where each link was found: the source of its stored link (evidence ends with it).
        return links.Where(l =>
        {
            IReadOnlyList<Link> evidence = store.GetEvidence(l);
            return evidence.Count <= 1 || ReferenceEquals(evidence[^1].From, preferredCategory);
        }).ToList();
    }

    /// <summary>
    /// The category a case's is-a test names for <paramref name="subject"/>, or null.
    /// </summary>
    public static Thought? InferCategoryFromCase(this UKS store, Thought caseThought, Thought subject,
        Func<Thought, Thought?>? resolveOperand = null)
    {
        if (caseThought is null) return null;
        resolveOperand ??= t => store.ResolvePath(t);

        Thought? isA = store.Labeled("is-a");
        foreach (Link l in CaseTests(store, caseThought))
        {
            Link test = (Link)l.To!;
            if (!test.LinkType!.HasAncestor(isA) || test.LinkType.HasProperty("isEqual")) continue;
            if (!ReferenceEquals(resolveOperand(test.From!), subject)) continue;
            Thought? target = resolveOperand(test.To!);
            if (target is not null) return target;
        }
        return null;
    }

    // A case's tests: its has links whose target is a complete query pattern (a TYPE.? link).
    private static IEnumerable<Link> CaseTests(UKS store, Thought caseThought)
    {
        Thought? has = store.Labeled("has");
        if (has is null) return [];
        return caseThought.LinksTo.Where(l => ReferenceEquals(l.LinkType, has) &&
            l.To is Link test && test.LinkType?.HasProperty("isPossible") == true &&
            test.From is not null && test.To is not null);
    }

    // Whether a stored ordinary link matches the pattern [src->type->target]; wildcard operands match
    // any Thought of their classes.
    private static bool TestHolds(UKS store, Thought src, Thought testType, Thought target)
    {
        // Start from a fixed part of the pattern; only an all-wildcard pattern walks the whole hierarchy.
        IEnumerable<Link> candidates =
            !src.HasProperty("isWildcard") ? src.LinksTo
            : !testType.HasProperty("isWildcard") ? testType.LinksAsType
            : !target.HasProperty("isWildcard") ? target.LinksFrom
            : store.Roots().SelectMany(root => root.Descendants.Prepend(root)).SelectMany(thought => thought.LinksTo);
        foreach (Link candidate in candidates)
        {
            if (candidate.From is null || candidate.LinkType is null || candidate.To is null ||
                candidate.LinkType.HasProperty("isPossible") || candidate.LinkType.HasProperty("setRelationship"))
                continue;
            if (Matches(store, src, candidate.From) && Matches(store, testType, candidate.LinkType) &&
                Matches(store, target, candidate.To))
                return true;
        }
        return false;
    }

    private static bool Matches(UKS store, Thought pattern, Thought actual)
    {
        if (!pattern.HasProperty("isWildcard")) return ReferenceEquals(pattern, actual);
        // Capability-bearing parents supply matching behavior; their ordinary class parents supply
        // constraints, including inherited constraints.
        Thought? property = store.Labeled("Property"), thought = store.Labeled("Thought"), unknown = store.Labeled("Unknown");
        List<Thought> constraints = pattern.AncestorsWithSelf()
            .Where(ancestor => ancestor.HasProperty("isWildcard"))
            .SelectMany(ancestor => ancestor.Parents)
            .Where(parent => !parent.HasProperty("isWildcard") && !ReferenceEquals(parent, property) &&
                !ReferenceEquals(parent, thought) && !ReferenceEquals(parent, unknown))
            .ToList();
        // Several class constraints are OR'ed.
        return constraints.Count == 0 || constraints.Any(constraint =>
            actual.AncestorsWithSelf().Any(ancestor => ReferenceEquals(ancestor, constraint)));
    }
}

/// <summary>
/// The case a context block selected, its response, and its score.
/// </summary>
public sealed class ContextCaseResult
{
    /// <summary>The selected case (a child of the context block).</summary>
    public Thought? Case { get; init; }
    /// <summary>The block the case's <c>response</c> link names.</summary>
    public Thought? Response { get; init; }
    /// <summary>The case's score.</summary>
    public float Weight { get; init; }
}

/// <summary>
/// Executes algorithms stored as Thoughts. There is no program counter: the runner listens to the
/// store's firing, and an instruction of a program it listens to that fires executes itself in the
/// runner's next wave; what it fires executes in the wave after.
/// </summary>
/// <remarks>
/// <para>A wave is one call of <see cref="RunOnce"/>: it gathers everything that fired since the
/// last wave (most recent first, each Thought once) and executes it. Whatever fires while the wave
/// executes, such as a step's next step, waits for the next wave. A run ends at an empty wave.</para>
/// <para>What executes, by kind: an entry point (a Thought with a <c>steps</c> link) fires its first
/// step; a step (an element of a <c>steps</c> sequence) fires its value if that is an instruction,
/// and its next step, or at the end of its sequence the Thought the sequence's <c>retVal</c> names;
/// a call (a step whose value has <c>steps</c>) sets the callee's <c>retVal</c> to its next step and
/// fires the callee instead; an assignment (a link whose type has <c>setRelationship</c>) writes its
/// plain link between its resolved operands, replacing an exclusive one; a context block (a Thought
/// whose children have <c>response</c> links) fires the response of its best case.</para>
/// <para>The runner only listens to the program it was given (<see cref="Start"/>, or
/// <see cref="Listen"/>): everything it reaches through steps, values, calls and responses. Firing
/// anything else, such as data a program writes, executes nothing. When the run ends, the runner
/// stops listening and stops its timer.</para>
/// <para>Links a run writes are kept alive (<see cref="Thought.Forever"/>) until the run ends, then
/// get <see cref="WorkingLinkLifetime"/>. The runner is not thread-safe: call it while holding the
/// store, as hosts do (<see cref="RunOnTimer"/> locks the store itself).</para>
/// </remarks>
public sealed class AlgorithmRunner : IDisposable
{
    // A safeguard: the most firings kept between waves.
    private const int maxPendingFirings = 100;

    private readonly Queue<Thought> pending = new();
    private readonly HashSet<Thought> listenedTo = new(ReferenceEqualityComparer.Instance);
    // Links this run wrote, with the lifetime each gets when the run ends.
    private readonly Dictionary<Link, long> workingLinks = new(ReferenceEqualityComparer.Instance);
    private Timer? timer;
    private object? timerSync;
    private int ticking;
    private bool disposed;

    /// <summary>
    /// Creates a runner listening to <paramref name="store"/>; it defines the algorithm Thoughts if
    /// they are missing (<see cref="AlgorithmAgents.EnsureAlgorithmStructure"/>).
    /// </summary>
    public AlgorithmRunner(UKS store)
    {
        Store = store ?? throw new ArgumentNullException(nameof(store));
        store.EnsureAlgorithmStructure();
        store.ThoughtFired += OnThoughtFired;
    }

    /// <summary>The store whose programs this runner executes.</summary>
    public UKS Store { get; }

    /// <summary>True from the start of a run (or the first wave that executes something) to its empty wave.</summary>
    public bool IsRunning { get; private set; }

    /// <summary>How many Thoughts this run has executed.</summary>
    public int ExecutedCount { get; private set; }

    /// <summary>The step executed most recently (for highlighting); null after <see cref="RunToEnd"/>.</summary>
    public SeqElement? LastExecutedStep { get; private set; }

    /// <summary>The link this run wrote (or confirmed) most recently: a program's result.</summary>
    public Link? LastLinkWritten { get; private set; }

    /// <summary>A one-line description of what the runner did last, for display.</summary>
    public string LastAction { get; private set; } = "";

    /// <summary>The lifetime, in cycles, of the links a run wrote, once the run ends. Default 5 seconds.</summary>
    public long WorkingLinkLifetime { get; set; } = 5 * UKS.CyclesPerSecond;

    /// <summary>The Thoughts this runner executes when they fire.</summary>
    public IReadOnlyCollection<Thought> ListenedTo
    {
        get { lock (listenedTo) return listenedTo.ToList(); }
    }

    /// <summary>Raised before each wave executes, with the Thoughts it executes, in order.</summary>
    public event Action<IReadOnlyList<Thought>>? WaveExecuting;

    /// <summary>Whether the runner is running on a timer (<see cref="RunOnTimer"/>).</summary>
    public bool IsOnTimer => timer is not null;

    /// <summary>Raised when a run ends at an empty wave.</summary>
    public event Action? Finished;

    /// <summary>
    /// Listens to <paramref name="program"/> and everything it reaches: the steps of its sequences,
    /// their instructions, the Tasks they call and the responses of its context blocks. A run starts
    /// when one of them fires; <see cref="Start"/> does both.
    /// </summary>
    public void Listen(Thought program)
    {
        Stack<Thought> toVisit = new();
        HashSet<Thought> visited = new(ReferenceEqualityComparer.Instance);
        HashSet<Thought> sequences = new(ReferenceEqualityComparer.Instance);
        toVisit.Push(program);
        lock (listenedTo)
        {
            while (toVisit.Count > 0)
            {
                Thought t = toVisit.Pop();
                if (!visited.Add(t)) continue;
                if (IsEntryPoint(t))
                {
                    listenedTo.Add(t);
                    toVisit.Push(t.GetTargetOfFirstLinkOfType("steps")!);
                }
                if (t is SeqElement s && IsStep(s) && sequences.Add(s.FRST ?? s))
                {
                    HashSet<Thought> walked = new(ReferenceEqualityComparer.Instance);
                    for (SeqElement? step = s.FRST ?? s; step is not null && walked.Add(step); step = step.NXT)
                    {
                        listenedTo.Add(step);
                        if (step.VLU is not null) toVisit.Push(step.VLU);
                    }
                }
                if (IsAssignment(t)) listenedTo.Add(t);
                if (IsContext(t))
                {
                    listenedTo.Add(t);
                    foreach (Thought caseThought in t.Children)
                        if (caseThought.GetTargetOfFirstLinkOfType("response") is Thought response)
                            toVisit.Push(response);
                }
            }
        }
    }

    /// <summary>Stops listening; firings already gathered are dropped. A run's end does this.</summary>
    public void StopListening()
    {
        lock (listenedTo) listenedTo.Clear();
        ClearPending();
    }

    /// <summary>
    /// Starts a run of <paramref name="task"/>: ends any run in progress (and its timer), listens to
    /// the task and fires its first step (or the task itself if it has no steps). The run proceeds one
    /// wave per <see cref="RunOnce"/>, or on a timer started afterwards (<see cref="RunOnTimer"/>).
    /// </summary>
    public void Start(Thought task)
    {
        Stop();
        ExecutedCount = 0;
        LastExecutedStep = null;
        LastLinkWritten = null;
        LastAction = "";
        Listen(task);
        IsRunning = true;
        (task.GetTargetOfFirstLinkOfType("steps") as SeqElement ?? task).Fire();
    }

    /// <summary>
    /// Executes one instruction by itself, as a run of one wave: ends any run in progress, listens to
    /// <paramref name="instruction"/>, fires it and executes it; what it fires in turn is dropped (a
    /// context block chooses its case but the response does not run). Returns false if it was not
    /// executable. The links it writes get <see cref="WorkingLinkLifetime"/>.
    /// </summary>
    public bool ExecuteInstruction(Thought instruction)
    {
        ArgumentNullException.ThrowIfNull(instruction);
        Stop();
        Listen(instruction);
        instruction.Fire();
        bool executed = RunOnce();
        Stop();
        return executed;
    }

    /// <summary>
    /// Ends the run in progress without finishing it: drops what has fired, gives the links it wrote
    /// their working lifetime, stops listening and stops the timer.
    /// </summary>
    public void Stop()
    {
        ClearPending();
        EndRun();
    }

    /// <summary>
    /// Runs once: executes one wave, everything that fired since the last wave. Returns false if
    /// nothing had fired, which ends a run in progress (<see cref="Finished"/>).
    /// </summary>
    public bool RunOnce()
    {
        List<Thought> wave = TakePending();
        if (wave.Count == 0)
        {
            bool wasRunning = IsRunning;
            ReleaseWorkingLinks();
            if (!wasRunning) return false;
            EndRun();
            LastAction = CompletedText();
            Finished?.Invoke();
            return false;
        }
        IsRunning = true;
        WaveExecuting?.Invoke(wave);
        foreach (Thought t in wave)
        {
            // A Thought executes once per wave; its earlier firings this wave are part of it.
            Forget(t);
            if (t is SeqElement step) LastExecutedStep = step;
            ExecutedCount++;
            Execute(t);
        }
        return true;
    }

    /// <summary>
    /// Runs waves until one is empty. Returns false, ending the run, if more than
    /// <paramref name="maxExecuted"/> Thoughts execute (a program that loops forever).
    /// </summary>
    public bool RunToEnd(int maxExecuted = 50_000)
    {
        while (RunOnce())
        {
            if (ExecutedCount <= maxExecuted) continue;
            Stop();
            LastAction = $"TASK ABORTED (>{maxExecuted} cycles): possible interpreter loop";
            return false;
        }
        LastAction = CompletedText();
        LastExecutedStep = null;
        return true;
    }

    /// <summary>
    /// Runs on a timer: one wave every <paramref name="interval"/> until the run ends or
    /// <see cref="StopTimer"/>. Each wave holds <paramref name="sync"/> (by default the store), as the
    /// host's other work on the store does, and is skipped while the store suppresses firing.
    /// </summary>
    public void RunOnTimer(TimeSpan interval, object? sync = null)
    {
        StopTimer();
        timerSync = sync ?? Store;
        timer = new Timer(_ => Tick(), null, interval, interval);
    }

    /// <summary>Stops running on a timer; the run stays where it is.</summary>
    public void StopTimer()
    {
        timer?.Dispose();
        timer = null;
    }

    /// <summary>Stops the timer and the run, and stops listening to the store.</summary>
    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        StopTimer();
        Stop();
        Store.ThoughtFired -= OnThoughtFired;
    }

    private void Tick()
    {
        if (Interlocked.Exchange(ref ticking, 1) == 1) return;
        try
        {
            lock (timerSync ?? Store)
            {
                if (!disposed && !Store.SuppressFiring) RunOnce();
            }
        }
        catch (Exception e)
        {
            // An exception on a timer thread would end the process.
            StopTimer();
            LastAction = $"TASK FAILED: {e.Message}";
        }
        finally
        {
            ticking = 0;
        }
    }

    private string CompletedText() => $"TASK COMPLETE ({ExecutedCount} cycles): {LastLinkWritten?.ToString()}";

    // Firing: only the programs listened to are gathered; the rest of the store fires constantly.
    private void OnThoughtFired(Thought thought)
    {
        lock (listenedTo)
            if (!listenedTo.Contains(thought)) return;
        lock (pending)
        {
            pending.Enqueue(thought);
            while (pending.Count > maxPendingFirings) pending.Dequeue();
        }
    }

    private void ClearPending()
    {
        lock (pending) pending.Clear();
    }

    private void Forget(Thought thought)
    {
        lock (pending)
        {
            List<Thought> remaining = pending.Where(t => !ReferenceEquals(t, thought)).ToList();
            pending.Clear();
            foreach (Thought t in remaining) pending.Enqueue(t);
        }
    }

    // Removes and returns what has fired, most recent first, each Thought once.
    private List<Thought> TakePending()
    {
        Thought[] fired;
        lock (pending)
        {
            fired = pending.ToArray();
            pending.Clear();
        }
        HashSet<Thought> seen = new(ReferenceEqualityComparer.Instance);
        return fired.Reverse().Where(seen.Add).ToList();
    }

    // However a run ends: its links get their lifetimes, and the runner stops listening and ticking.
    private void EndRun()
    {
        ReleaseWorkingLinks();
        IsRunning = false;
        StopListening();
        StopTimer();
    }

    private void ReleaseWorkingLinks()
    {
        foreach (var (link, lifetime) in workingLinks) link.TimeToLive = lifetime;
        workingLinks.Clear();
    }

    // Kinds of instruction, recognized by structure.
    private bool IsEntryPoint(Thought t) => t.GetTargetOfFirstLinkOfType("steps") is SeqElement;
    // An element of a sequence that is some Thought's steps (data sequences such as paths are not).
    private bool IsStep(Thought t)
    {
        if (t is not SeqElement step) return false;
        Thought? steps = Store.Labeled("steps");
        return (step.FRST ?? step).LinksFrom.Any(link => ReferenceEquals(link.LinkType, steps));
    }
    private static bool IsCall(Thought? t) => t is not null && t is not Link && t.GetTargetOfFirstLinkOfType("steps") is not null;
    private static bool IsContext(Thought? t) => t is not null && t is not Link && t is not SeqElement &&
        t.Children.Any(candidate => candidate.GetTargetOfFirstLinkOfType("response") is not null);
    // Assignment capability is inherited, independently of the action type's label.
    private static bool IsAssignment(Thought? t) => t is Link link && link.LinkType?.HasProperty("setRelationship") == true;

    private void Execute(Thought t)
    {
        FireNext(t);
        if (IsEntryPoint(t)) { LastAction = $"STEP {ExecutedCount} CALL: {t}"; return; }
        if (t is SeqElement call && IsCall(call.VLU)) { SetReturn(call.VLU!, call.NXT); return; }
        if (t is Link assignment && IsAssignment(assignment) && Assign(assignment)) return;
        if (IsContext(t)) EvaluateContext(t);
    }

    // What an instruction fires: an entry point its first step; a step its instruction and next step.
    private void FireNext(Thought t)
    {
        if (IsEntryPoint(t)) { t.GetTargetOfFirstLinkOfType("steps")!.Fire(); return; }
        if (t is not SeqElement s || !IsStep(s)) return;
        // A call or a context block decides what follows it.
        if (IsCall(s.VLU)) { SetReturn(s.VLU!.GetTargetOfFirstLinkOfType("steps")!, s.NXT); s.VLU.Fire(); return; }
        if (IsContext(s.VLU)) s.VLU!.Fire();
        if (IsAssignment(s.VLU)) s.VLU!.Fire();
        // At the end of a sequence, return to where the sequence was called from.
        Thought? next = s.NXT ?? TakeReturn(s.FRST ?? s);
        next?.Fire();
    }

    // retVal is the next instruction to take when the callee is done (one caller at a time).
    private static void SetReturn(Thought callee, Thought? returnTo)
    {
        callee.RemoveLinks("retVal");
        if (returnTo is not null) callee.AddLink("retVal", returnTo);
    }

    private static Thought? TakeReturn(Thought callee)
    {
        Thought? returnTo = callee.GetTargetOfFirstLinkOfType("retVal");
        callee.RemoveLinks("retVal");
        return returnTo;
    }

    private bool Assign(Link action)
    {
        Thought? newTarget = Store.ResolvePath(action.To);
        Thought? newFrom = Store.ResolvePath(action.From);
        if (newFrom is null || newTarget is null) return false;
        // REF.! writes REF.
        Thought? newLinkType = Store.GetPlainLinkType(action.LinkType);
        if (newLinkType is null) return false;
        Link? existingLink = Store.GetLink(newFrom, newLinkType, newTarget);
        // All operands have resolved before any existing link is removed.
        if (newLinkType.HasProperty("isExclusive"))
            foreach (Link oldLink in newFrom.LinksTo.Where(link =>
                ReferenceEquals(link.LinkType, newLinkType) && !ReferenceEquals(link, existingLink)).ToList())
            {
                newFrom.RemoveLink(oldLink);
                workingLinks.Remove(oldLink);
            }
        if (existingLink is null)
        {
            Link? newLink = Store.AddStatement(newFrom, newLinkType, newTarget);
            if (newLink is null) return false;
            workingLinks[newLink] = WorkingLinkLifetime;
            newLink.TimeToLive = Thought.Forever;
            LastLinkWritten = newLink;
        }
        else
        {
            // Confirming a link extends its life.
            if (workingLinks.TryGetValue(existingLink, out long savedLifetime))
                existingLink.TimeToLive = savedLifetime;
            existingLink.Fire();
            if (existingLink.TimeToLive != Thought.Forever)
            {
                workingLinks[existingLink] = existingLink.TimeToLive * 2;
                existingLink.TimeToLive = Thought.Forever;
            }
            LastLinkWritten = existingLink;
        }
        LastAction = $"STEP {ExecutedCount}: {LastLinkWritten}";
        return true;
    }

    private void EvaluateContext(Thought contextRoot)
    {
        Thought? response = Store.SelectBestContextCase(contextRoot)?.Response;
        response?.Fire();
        LastAction = $"CONTEXT: {contextRoot.Label} JMP: {response?.Label}";
    }
}
