// Demo catalog, sandbox creation, and sandbox status. The first two need no session.
using Microsoft.AspNetCore.Mvc;

namespace UKSWeb;

/// <summary>A sandbox: its session ID, the demo it was loaded from, its limits, and whether it has been changed.</summary>
/// <param name="Id">The session ID to pass as <c>?session=</c>.</param>
/// <param name="Demo">The XML demo it was loaded from, or null for the standard initial structure.</param>
/// <param name="ThoughtLimit">About how many Thoughts and links it may add.</param>
/// <param name="IdleTimeoutMinutes">It is discarded after this long without activity.</param>
/// <param name="HasChanges">Whether anything has been added or deleted.</param>
public record SandboxInfo(string Id, string? Demo, int ThoughtLimit, double IdleTimeoutMinutes, bool HasChanges);

/// <summary>How big a sandbox's whole UKS is.</summary>
/// <param name="Nodes">Its Thoughts, those in sequences included.</param>
/// <param name="Relationships">Its links, those within sequences included.</param>
/// <param name="Megabytes">About how much memory it takes.</param>
public record SizeInfo(int Nodes, int Relationships, double Megabytes);

public static class SandboxEndpoints
{
    /// <summary>The XML demos a sandbox can start from.</summary>
    [ProducesResponseType<IReadOnlyList<DemoEntry>>(StatusCodes.Status200OK)]
    internal static IResult ListDemos(DemoCatalog demos) => Results.Ok(demos.Entries);

    /// <summary>
    /// Creates a sandbox loaded from the named XML demo, or with the standard initial structure if
    /// <paramref name="demo"/> is omitted.
    /// </summary>
    /// <param name="demo">The demo to load: an <c>id</c> from <c>GET /api/demos</c>. Omit for the standard initial structure.</param>
    [ProducesResponseType<SandboxInfo>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(404)]
    internal static IResult CreateSandbox(string? demo, HttpContext context, SandboxRegistry sandboxes,
        DemoCatalog demos, SandboxSettings settings, ILoggerFactory loggers)
    {
        context.Response.Headers.CacheControl = "no-store";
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
            return Results.Ok(new SandboxInfo(sandbox.Id, selectedDemo.Id, settings.ThoughtLimit, settings.IdleMinutes, HasChanges: false));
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
        return Results.Ok(new SandboxInfo(sandbox.Id, sandbox.Demo, settings.ThoughtLimit, settings.IdleMinutes, sandbox.HasChanges));
    }

    /// <summary>How many Thoughts and links the sandbox's UKS holds, everything it started with included.</summary>
    [ProducesResponseType<SizeInfo>(StatusCodes.Status200OK)]
    internal static IResult GetSize(Sandbox sandbox)
    {
        UKS.UKS store = sandbox.Store;
        return Results.Ok(new SizeInfo(store.ThoughtCount() + store.SequenceElementCount(), store.LinkCount(), Quota.Megabytes(store)));
    }
}
