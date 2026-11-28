// Resolves the session of each API request and keeps the sandbox alive while the request runs.
namespace UKSWeb;

public static class SandboxSessionMiddleware
{
    /// <summary>
    /// Every /api request except the demo catalog and sandbox creation must carry <c>?session=ID</c> of a
    /// live sandbox; otherwise it gets 404 with <c>code: "sandbox_unavailable"</c>. The ID is stored in
    /// <c>HttpContext.Items["session"]</c>. Requests count as user activity unless they are GET/HEAD
    /// polls marked <c>X-Sandbox-Poll: 1</c>. Every response reports <c>X-Demo-Changed: 0|1</c>.
    /// </summary>
    public static IApplicationBuilder UseSandboxSessions(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (!context.Request.Path.StartsWithSegments("/api") ||
            context.Request.Path == "/api/demos" || context.Request.Path == "/api/sandboxes")
        {
            await next(context);
            return;
        }
        var sandboxes = context.RequestServices.GetRequiredService<SandboxRegistry>();
        context.Response.Headers.CacheControl = "no-store";
        var id = context.Request.Query["session"].ToString();
        if (!sandboxes.TryGet(id, out var sandbox))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new { error = "This demo has expired or is unavailable after a server restart. Choose an XML file to start again.", code = "sandbox_unavailable" });
            return;
        }
        var isActivity = (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method)) ||
            context.Request.Headers["X-Sandbox-Poll"] != "1";
        if (!sandboxes.TryBeginRequest(sandbox, isActivity))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new { error = "This demo has expired. Choose an XML file to start again.", code = "sandbox_unavailable" });
            return;
        }
        context.Items["session"] = id;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-Demo-Changed"] = sandbox.HasChanges ? "1" : "0";
            return Task.CompletedTask;
        });
        try { await next(context); }
        finally { sandboxes.EndRequest(sandbox, isActivity); }
    });
}
