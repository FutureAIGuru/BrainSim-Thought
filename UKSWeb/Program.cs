// UKSWeb: the Universal Knowledge Store in a browser. Each visitor works in a sandbox, a private
// in-memory UKS reached through a session ID in the URL (anyone with the URL has full access).
// A sandbox starts from an XML demo or the standard initial structure, may add at most
// about ThoughtLimitPerUser Thoughts and links (checked before each change), and is discarded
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
app.UseRouting();
app.UseSandboxSessions();

// ---- The web API

// Sandboxes (no session needed)
var open = app.MapGroup("/api");
open.MapGet   ("/demos",            SandboxEndpoints.ListDemos);       // the XML demos to start from
open.MapPost  ("/sandboxes",        SandboxEndpoints.CreateSandbox);   // new sandbox (?demo=, else standard content)

// Everything else works in the caller's sandbox, named by ?session=ID (see SandboxSessionMiddleware).
var api = app.MapGroup("/api").RequireSandbox();
api.MapGet    ("/sandbox",          SandboxEndpoints.GetSandbox);      // status; also the keepalive poll

// Knowledge
api.MapPost   ("/statements",       ThoughtEndpoints.AddStatement);    // add [source->type->target]
api.MapGet    ("/children",         ThoughtEndpoints.GetChildren);     // children and stored outgoing links
api.MapGet    ("/events",           ThoughtEndpoints.GetEvents);       // history of displaced values
api.MapDelete ("/thoughts",         ThoughtEndpoints.DeleteThought);   // delete a Thought or link
api.MapGet    ("/attributes",       AttributeEndpoints.GetAttributes); // effective attributes, evidence, rule conditions
api.MapGet    ("/candidates",       AttributeEndpoints.FindCandidates); // search by attributes
api.MapGet    ("/graph",            GraphEndpoints.GetGraph);          // graph packets for the 3D pages

// Text files
api.MapGet    ("/text-export",      TextFileEndpoints.Export);         // save a root and below as text
api.MapPost   ("/text-import",      TextFileEndpoints.Import);         // merge a text file

// Sequence lab
api.MapGet    ("/sequences",        SequenceEndpoints.ListSequences);  // remembered sequences of a kind
api.MapPost   ("/sequences",        SequenceEndpoints.Remember);       // remember a sequence
api.MapPost   ("/sequence-input",   SequenceEndpoints.ReplaceInput);   // replace the live color input
api.MapGet    ("/sequence-matches", SequenceEndpoints.FindMatches);    // match values against remembered sequences

await app.RunAsync();
