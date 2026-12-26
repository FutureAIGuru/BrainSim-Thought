// Demo catalog, sandbox creation, sandbox status, and manual persistence save.
using Microsoft.AspNetCore.Mvc;

namespace UKSWeb;

/// <summary>A sandbox: its session ID, the demo it was loaded from, its limits, and whether it has been changed.</summary>
public record SandboxInfo(
    string Id,
    string? Demo,
    int ThoughtLimit,
    double IdleTimeoutMinutes,
    bool HasChanges,
    string? PersistenceFile = null);

public record SaveResult(bool Saved, string File);

public static class SandboxEndpoints
{
    /// <summary>The XML demos a sandbox can start from.</summary>
    [ProducesResponseType<IReadOnlyList<DemoEntry>>(StatusCodes.Status200OK)]
    internal static IResult ListDemos(DemoCatalog demos) => Results.Ok(demos.Entries);

    /// <summary>
    /// Creates a sandbox loaded from the named XML demo, or with the standard initial structure if
    /// <paramref name="demo"/> is omitted.
    /// </summary>
    [ProducesResponseType<SandboxInfo>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(404)]
    internal static IResult CreateSandbox(string? demo, HttpContext context, SandboxRegistry sandboxes,
        DemoCatalog demos, SandboxSettings settings, ILoggerFactory loggers)
    {
        context.Response.Headers.CacheControl = "no-store";
        if (settings.SingleInstance && string.IsNullOrWhiteSpace(demo))
        {
            var persistent = sandboxes.GetOrCreatePersistent();
            return Results.Ok(new SandboxInfo(
                persistent.Id, persistent.Demo, settings.ThoughtLimit,
                settings.EffectiveIdleMinutes, persistent.HasChanges, settings.PersistenceFileName));
        }
        (string Path, string Id) selectedDemo = default;
        if (!string.IsNullOrWhiteSpace(demo) && !demos.TryFind(demo, out selectedDemo))
            return Results.NotFound(new ApiError("That XML demo is not available. Choose a demo from the list."));
        try
        {
            var store = new UKS.UKS();
            if (selectedDemo.Path is not null)
            {
                if (!store.LoadXml(selectedDemo.Path))
                    return Results.Problem("The XML demo could not be loaded.");
            }
            else store.CreateInitialStructure();
            var sandbox = sandboxes.Add(store, selectedDemo.Id);
            if (sandbox is null)
                return Results.Problem("The demo could not be opened. Please try again.");
            return Results.Ok(new SandboxInfo(
                sandbox.Id, selectedDemo.Id, settings.ThoughtLimit,
                settings.EffectiveIdleMinutes, HasChanges: false,
                settings.SingleInstance ? settings.PersistenceFileName : null));
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Xml.XmlException)
        {
            loggers.CreateLogger("UKSWeb").LogError(error, "Could not initialize XML demo {Demo}", demo);
            return Results.Problem("The XML demo could not be loaded.");
        }
    }

    /// <summary>The session's sandbox: its demo, limits, and whether it has been changed. Also the keepalive poll.</summary>
    [ProducesResponseType<SandboxInfo>(StatusCodes.Status200OK)]
    internal static IResult GetSandbox(Sandbox sandbox, SandboxSettings settings)
    {
        return Results.Ok(new SandboxInfo(
            sandbox.Id, sandbox.Demo, settings.ThoughtLimit,
            settings.EffectiveIdleMinutes, sandbox.HasChanges,
            settings.SingleInstance ? settings.PersistenceFileName : null));
    }

    /// <summary>Saves the persistent sandbox to disk immediately (used by Ctrl+S).</summary>
    [ProducesResponseType<SaveResult>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    internal static IResult SaveSandbox(SandboxRegistry sandboxes, SandboxSettings settings)
    {
        if (!sandboxes.TrySavePersistent(force: true, out var error))
            return Results.BadRequest(new ApiError(error ?? "Could not save."));
        return Results.Ok(new SaveResult(true, settings.PersistenceFileName ?? ""));
    }
}