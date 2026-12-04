// All live sandboxes, keyed by session ID: creating them, starting and ending requests on them,
// and discarding idle ones.
using System.Collections.Concurrent;

namespace UKSWeb;

public sealed class SandboxRegistry(SandboxSettings settings)
{
    private const int IdBytes = 16;

    /// <summary>Length of a session ID: <see cref="IdBytes"/> random bytes in unpadded base64url.</summary>
    public const int IdLength = (IdBytes * 4 + 2) / 3;

    private readonly ConcurrentDictionary<string, Sandbox> sandboxes = new(StringComparer.Ordinal);

    /// <summary>Registers a new sandbox for the store under a fresh random ID.</summary>
    /// <returns>The sandbox, or null in the unlikely case that the ID was already taken.</returns>
    public Sandbox? Add(UKS.UKS store, string? demo)
    {
        var id = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(IdBytes))
            .TrimEnd('=').Replace('+', '-').Replace('/', '_');
        var sandbox = new Sandbox(id, store, demo);
        return sandboxes.TryAdd(id, sandbox) ? sandbox : null;
    }

    public bool TryGet(string id, out Sandbox sandbox)
    {
        sandbox = null!;
        return id.Length == IdLength && sandboxes.TryGetValue(id, out sandbox!);
    }

    /// <summary>
    /// Starts a request: the sandbox can't expire until <see cref="EndRequest"/>. An expired sandbox is
    /// removed instead.
    /// </summary>
    /// <param name="isActivity">The user did something (not a background poll), so the idle clock restarts.</param>
    /// <returns>False if the sandbox had expired.</returns>
    public bool TryBeginRequest(Sandbox sandbox, bool isActivity)
    {
        lock (sandbox.Sync)
        {
            if (!sandboxes.ContainsKey(sandbox.Id) || sandbox.IsIdle(settings.IdleTimeout))
            {
                if (sandboxes.TryRemove(sandbox.Id, out _)) sandbox.Discard();
                return false;
            }
            sandbox.ActiveRequests++;
            if (isActivity) sandbox.LastActivity = Environment.TickCount64;
            return true;
        }
    }

    public void EndRequest(Sandbox sandbox, bool isActivity)
    {
        lock (sandbox.Sync)
        {
            sandbox.ActiveRequests--;
            // A long user operation gets the full idle allowance after finishing.
            if (isActivity) sandbox.LastActivity = Environment.TickCount64;
        }
    }

    /// <summary>Removes idle sandboxes, skipping any that is busy right now rather than waiting for it.</summary>
    /// <returns>How many were removed.</returns>
    public int RemoveIdle()
    {
        int removed = 0;
        foreach (var (id, sandbox) in sandboxes)
        {
            if (!Monitor.TryEnter(sandbox.Sync)) continue;
            try
            {
                if (sandbox.IsIdle(settings.IdleTimeout) && sandboxes.TryRemove(id, out _))
                {
                    sandbox.Discard();
                    removed++;
                }
            }
            finally { Monitor.Exit(sandbox.Sync); }
        }
        return removed;
    }
}
