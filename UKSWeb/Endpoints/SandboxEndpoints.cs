// Demo catalog, sandbox creation, and sandbox status. The first two need no session.
namespace UKSWeb;

public static class SandboxEndpoints
{
    /// <summary>The XML demos a sandbox can start from.</summary>
    internal static IResult ListDemos(DemoCatalog demos) => Results.Ok(demos.Entries);

    /// <summary>
    /// Creates a sandbox loaded from the named XML demo, or with the standard initial structure if
    /// <paramref name="demo"/> is omitted.
    /// </summary>
    internal static IResult CreateSandbox(string? demo, HttpContext context, SandboxRegistry sandboxes,
        DemoCatalog demos, SandboxSettings settings, ILoggerFactory loggers)
    {
        context.Response.Headers.CacheControl = "no-store";
        (string Path, string Id) selectedDemo = default;
        if (!string.IsNullOrWhiteSpace(demo) && !demos.TryFind(demo, out selectedDemo))
            return Results.NotFound(new { error = "That XML demo is not available. Choose a demo from the list." });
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
            return Results.Ok(new { id = sandbox.Id, demo = selectedDemo.Id, thoughtLimit = settings.ThoughtLimit,
                idleTimeoutMinutes = settings.IdleMinutes, hasChanges = false });
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or InvalidOperationException or System.Xml.XmlException)
        {
            loggers.CreateLogger("UKSWeb").LogError(error, "Could not initialize XML demo {Demo}", demo);
            return Results.Problem("The XML demo could not be loaded.");
        }
    }

    /// <summary>The session's sandbox: its demo, limits, and whether it has been changed. Also the keepalive poll.</summary>
    internal static IResult GetSandbox(HttpContext context, SandboxRegistry sandboxes, SandboxSettings settings)
    {
        var id = (string)context.Items["session"]!;
        var sandbox = sandboxes[id];
        return Results.Ok(new { id, demo = sandbox.Demo, thoughtLimit = settings.ThoughtLimit,
            idleTimeoutMinutes = settings.IdleMinutes, hasChanges = sandbox.HasChanges });
    }
}
