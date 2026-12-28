// One visitor's private UKS and the bookkeeping the host keeps about it.
namespace UKSWeb;

/// <summary>
/// A private in-memory UKS reached through a session ID in the URL. Anyone with the URL has full
/// access. Lock <see cref="Sync"/> while using <see cref="Store"/> or changing the request counters.
/// </summary>
public sealed class Sandbox(string id, UKS.UKS store, string? demo)
{
    private volatile bool hasChanges;

    public string Id { get; } = id;
    public UKS.UKS Store { get; } = store;

    /// <summary>The demo the store was loaded from, or null for standard initialization.</summary>
    public string? Demo { get; } = demo;

    /// <summary>Serializes all work on this sandbox.</summary>
    public object Sync { get; } = new();

    /// <summary>The store's size when created; the Thought limit counts what was added since.</summary>
    public int InitialSize { get; } = Quota.Size(store);

    /// <summary>
    /// The live color input of the sequence lab: unlabeled cells linked by VLU/NXT, kept apart from
    /// remembered sequences so the input can't match itself.
    /// </summary>
    public List<Thought> SequenceInput { get; } = new();

    /// <summary>
    /// The sandbox's algorithm runner (Lab 5), made on first use by <see cref="RunnerEndpoints"/>.
    /// Guarded by <see cref="Sync"/>; its timer locks <see cref="Sync"/> too.
    /// </summary>
    public UKS.Agents.AlgorithmRunner? Runner { get; set; }

    /// <summary>The last run was stopped because the sandbox reached its Thought limit. Guarded by <see cref="Sync"/>.</summary>
    public bool RunnerStoppedAtLimit { get; set; }

    /// <summary>What the runner's last wave executed, in readable form.</summary>
    public string[] RunnerLastWave { get; set; } = [];
    /// <summary>The IDs of what the runner's last wave executed (steps, instructions, context blocks).</summary>
    public string[] RunnerLastWaveIds { get; set; } = [];

    /// <summary>
    /// The sandbox's language agent (Lab 6), made on first use by <see cref="LanguageEndpoints"/>. Guarded by <see cref="Sync"/>.
    /// </summary>
    public UKS.Agents.LanguageAgent? Language { get; set; }

    /// <summary>The agent for a word's inflections (Lab 6, Experiment 3), made on first use. Guarded by <see cref="Sync"/>.</summary>
    public UKS.Agents.InflectionAgent? Inflection { get; set; }

    /// <summary>What the host itself added (the languages, sentence records), which the Thought limit doesn't count.</summary>
    public int Allowance { get; set; }

    /// <summary>Stops what runs in the background (the runner's timer) when the sandbox is discarded.</summary>
    public void Discard()
    {
        lock (Sync) Runner?.Dispose();
    }

    /// <summary>When the user last did something (<see cref="Environment.TickCount64"/>). Guarded by <see cref="Sync"/>.</summary>
    public long LastActivity { get; set; } = Environment.TickCount64;

    /// <summary>Requests in progress. A sandbox never expires during one. Guarded by <see cref="Sync"/>.</summary>
    public int ActiveRequests { get; set; }

    /// <summary>Whether the user has added or deleted anything (reported in the X-Demo-Changed header).</summary>
    public bool HasChanges => hasChanges;

    public void MarkChanged() => hasChanges = true;

    /// <summary>No request is running and the user has been inactive for the timeout. Call under <see cref="Sync"/>.</summary>
    public bool IsIdle(TimeSpan idleTimeout) =>
        ActiveRequests == 0 && Environment.TickCount64 - LastActivity >= idleTimeout.TotalMilliseconds;

    /// <summary>
    /// Lets a handler take a <c>Sandbox</c> parameter: the request's sandbox, which
    /// <see cref="SandboxSessionMiddleware"/> has already found and checked.
    /// </summary>
    public static ValueTask<Sandbox?> BindAsync(HttpContext context) =>
        ValueTask.FromResult(context.Items[typeof(Sandbox)] as Sandbox);
}
