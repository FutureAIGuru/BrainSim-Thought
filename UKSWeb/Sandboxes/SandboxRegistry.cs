// All live sandboxes, keyed by session ID: creating them, starting and ending requests on them,
// and discarding idle ones.
using System.Collections.Concurrent;

namespace UKSWeb;

public sealed class SandboxRegistry(SandboxSettings settings, ILogger<SandboxRegistry> logger)
{
    private const int IdBytes = 16;

    /// <summary>Length of a session ID: <see cref="IdBytes"/> random bytes in unpadded base64url.</summary>
    public const int IdLength = (IdBytes * 4 + 2) / 3;

    private readonly ConcurrentDictionary<string, Sandbox> sandboxes = new(StringComparer.Ordinal);
    private readonly object persistentInitLock = new();
    private Sandbox? persistentSandbox;

    /// <summary>Returns the single shared sandbox in SingleInstance mode, loading from disk if configured.</summary>
    public Sandbox GetOrCreatePersistent()
    {
        if (persistentSandbox is not null) return persistentSandbox;
        lock (persistentInitLock)
        {
            if (persistentSandbox is not null) return persistentSandbox;
            var store = new UKS.UKS();
            var path = settings.PersistenceFile;
            if (path is not null && File.Exists(path))
            {
                if (!store.LoadXml(path))
                {
                    logger.LogError("Failed to load persistent UKS from {Path}; refusing to overwrite", path);
                    throw new InvalidOperationException($"Failed to load persistent UKS from '{path}'.");
                }
                logger.LogInformation("Loaded persistent UKS from {Path}", path);
            }
            else
            {
                store.CreateInitialStructure();
                if (path is not null) logger.LogInformation("Initialized fresh UKS; will persist to {Path}", path);
            }
            var id = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(IdBytes))
                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
            persistentSandbox = new Sandbox(id, store, demo: null);
            sandboxes[id] = persistentSandbox;
            return persistentSandbox;
        }
    }

    /// <summary>Atomically saves the persistent sandbox to disk if dirty (or when forced).</summary>
    public bool TrySavePersistent(bool force, out string? errorMessage)
    {
        errorMessage = null;
        if (!settings.SingleInstance || settings.PersistenceFile is null || persistentSandbox is null)
        {
            errorMessage = "Persistence is not configured.";
            return false;
        }
        var sandbox = persistentSandbox;
        lock (sandbox.Sync)
        {
            if (!force && !sandbox.NeedsSave) return true;
            var path = settings.PersistenceFile;
            var tempPath = path + ".tmp";
            try
            {
                var dir = Path.GetDirectoryName(Path.GetFullPath(path));
                if (!string.IsNullOrEmpty(dir)) Directory.CreateDirectory(dir);
                if (File.Exists(tempPath)) File.Delete(tempPath);
                sandbox.Store.SaveXml(tempPath);
                if (!File.Exists(tempPath) || new FileInfo(tempPath).Length == 0)
                {
                    if (File.Exists(tempPath)) File.Delete(tempPath);
                    logger.LogError("Failed to save persistent UKS to {Path}: temp file missing or empty", path);
                    errorMessage = "Failed to save UKS to disk.";
                    return false;
                }
                File.Move(tempPath, path, overwrite: true);
                sandbox.ClearUnsavedChanges();
                logger.LogInformation("Saved persistent UKS to {Path}", path);
                return true;
            }
            catch (Exception error)
            {
                try { if (File.Exists(tempPath)) File.Delete(tempPath); } catch { }
                logger.LogError(error, "Failed to save persistent UKS to {Path}", path);
                errorMessage = "Failed to save UKS to disk.";
                return false;
            }
        }
    }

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
        if (settings.SingleInstance)
        {
            sandbox = GetOrCreatePersistent();
            return true;
        }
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
            if (settings.HasIdleTimeout && (!sandboxes.ContainsKey(sandbox.Id) || sandbox.IsIdle(settings.IdleTimeout)))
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
            if (isActivity) sandbox.LastActivity = Environment.TickCount64;
        }
    }

    /// <summary>Removes idle sandboxes, skipping any that is busy right now rather than waiting for it.</summary>
    /// <returns>How many were removed.</returns>
    public int RemoveIdle()
    {
        if (!settings.HasIdleTimeout) return 0;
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