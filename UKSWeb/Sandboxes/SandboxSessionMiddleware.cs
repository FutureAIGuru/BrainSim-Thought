// Resolves the session of each API request and keeps the sandbox alive while the request runs.
namespace UKSWeb;

public static class SandboxSessionMiddleware
{
    private sealed class RequiresSandbox;

    /// <summary>Marks the endpoints of <paramref name="group"/> as needing a session.</summary>
    public static RouteGroupBuilder RequireSandbox(this RouteGroupBuilder group) =>
        group.WithMetadata(new RequiresSandbox(), new ProducesResponseTypeMetadata(StatusCodes.Status404NotFound, typeof(ApiError), ["application/json"]));

    /// <summary>Documents the <c>?session=</c> parameter on every endpoint that needs a session.</summary>
    public static Microsoft.AspNetCore.OpenApi.OpenApiOptions DocumentSandboxSessions(this Microsoft.AspNetCore.OpenApi.OpenApiOptions options) =>
        options.AddOperationTransformer((operation, context, _) =>
        {
            if (context.Description.ActionDescriptor.EndpointMetadata.OfType<RequiresSandbox>().Any())
            {
                operation.Parameters ??= new List<Microsoft.OpenApi.IOpenApiParameter>();
                operation.Parameters.Insert(0, new Microsoft.OpenApi.OpenApiParameter
                {
                    Name = "session", In = Microsoft.OpenApi.ParameterLocation.Query, Required = true,
                    Description = "The sandbox's session ID (the id from POST /api/sandboxes). Unknown or expired: 404 with code sandbox_unavailable.",
                    Schema = new Microsoft.OpenApi.OpenApiSchema { Type = Microsoft.OpenApi.JsonSchemaType.String }
                });
            }
            return Task.CompletedTask;
        });

    /// <summary>
    /// A request to an endpoint marked with <see cref="RequireSandbox"/> must carry <c>?session=ID</c> of
    /// a live sandbox; otherwise it gets 404 with <c>code: "sandbox_unavailable"</c>. The handler then
    /// receives the sandbox as a <see cref="Sandbox"/> parameter. Requests count as user activity unless
    /// they are GET/HEAD polls marked <c>X-Sandbox-Poll: 1</c>. Every response reports
    /// <c>X-Demo-Changed: 0|1</c>. Must follow <c>UseRouting</c>, which finds the endpoint.
    /// </summary>
    public static IApplicationBuilder UseSandboxSessions(this IApplicationBuilder app) => app.Use(async (context, next) =>
    {
        if (context.GetEndpoint()?.Metadata.GetMetadata<RequiresSandbox>() is null)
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
            await context.Response.WriteAsJsonAsync(new ApiError("This demo has expired or is unavailable after a server restart. Choose an XML file to start again.", Code: "sandbox_unavailable"));
            return;
        }
        var isActivity = (!HttpMethods.IsGet(context.Request.Method) && !HttpMethods.IsHead(context.Request.Method)) ||
            context.Request.Headers["X-Sandbox-Poll"] != "1";
        if (!sandboxes.TryBeginRequest(sandbox, isActivity))
        {
            context.Response.StatusCode = StatusCodes.Status404NotFound;
            await context.Response.WriteAsJsonAsync(new ApiError("This demo has expired. Choose an XML file to start again.", Code: "sandbox_unavailable"));
            return;
        }
        context.Items[typeof(Sandbox)] = sandbox;
        context.Response.OnStarting(() =>
        {
            context.Response.Headers["X-Demo-Changed"] = sandbox.HasChanges ? "1" : "0";
            return Task.CompletedTask;
        });
        try { await next(context); }
        finally { sandboxes.EndRequest(sandbox, isActivity); }
    });
}
