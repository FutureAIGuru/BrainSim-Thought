// UKSWeb: the Universal Knowledge Store in a browser. Each visitor works in a sandbox, a private
// in-memory UKS reached through a session ID in the URL (anyone with the URL has full access).
// A sandbox starts from an XML demo or the standard initial structure, may add at most
// ThoughtLimitPerUser Thoughts and links (each change is tried on a copy first), and is discarded
// after SandboxIdleMinutes without activity. The pages are static files in wwwroot; every /api
// endpoint is listed below, and its handler is in Endpoints/.
using UKSWeb;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(SandboxSettings.From(builder.Configuration));
builder.Services.AddSingleton(DemoCatalog.Load(builder.Configuration, builder.Environment.ContentRootPath));
builder.Services.AddSingleton<SandboxRegistry>();
builder.Services.AddHostedService<SandboxCleanupService>();
var app = builder.Build();

// Pages and scripts are revalidated on every load, so a deployment takes effect at once.
app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = context =>
    {
        if (context.File.Name.EndsWith(".html", StringComparison.OrdinalIgnoreCase) ||
            context.File.Name.EndsWith(".js", StringComparison.OrdinalIgnoreCase))
            context.Context.Response.Headers.CacheControl = "no-cache";
    }
});
app.UseSandboxSessions();

// ---- The web API. Every call except the first two needs ?session=ID (see SandboxSessionMiddleware).

// Sandboxes
app.MapGet   ("/api/demos",            SandboxEndpoints.ListDemos);       // the XML demos to start from
app.MapPost  ("/api/sandboxes",        SandboxEndpoints.CreateSandbox);   // new sandbox (?demo=, else standard content)
app.MapGet   ("/api/sandbox",          SandboxEndpoints.GetSandbox);      // status; also the keepalive poll

// Knowledge
app.MapPost  ("/api/statements",       ThoughtEndpoints.AddStatement);    // add [source->type->target]
app.MapGet   ("/api/children",         ThoughtEndpoints.GetChildren);     // children and stored outgoing links
app.MapGet   ("/api/events",           ThoughtEndpoints.GetEvents);       // history of displaced values
app.MapDelete("/api/thoughts",         ThoughtEndpoints.DeleteThought);   // delete a Thought or link
app.MapGet   ("/api/attributes",       AttributeEndpoints.GetAttributes); // effective attributes, evidence, rule conditions
app.MapGet   ("/api/candidates",       AttributeEndpoints.FindCandidates); // search by attributes
app.MapGet   ("/api/graph",            GraphEndpoints.GetGraph);          // graph packets for the 3D pages

// Text files
app.MapGet   ("/api/text-export",      TextFileEndpoints.Export);         // save a root and below as text
app.MapPost  ("/api/text-import",      TextFileEndpoints.Import);         // merge a text file

// Sequence lab
app.MapGet   ("/api/sequences",        SequenceEndpoints.ListSequences);  // remembered sequences of a kind
app.MapPost  ("/api/sequences",        SequenceEndpoints.Remember);       // remember a sequence
app.MapPost  ("/api/sequence-input",   SequenceEndpoints.ReplaceInput);   // replace the live color input
app.MapGet   ("/api/sequence-matches", SequenceEndpoints.FindMatches);    // match values against remembered sequences

await app.RunAsync();
