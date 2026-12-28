// UKSWeb: the Universal Knowledge Store in a browser. Each visitor works in a sandbox, a private
// in-memory UKS reached through a session ID in the URL (anyone with the URL has full access).
// A sandbox starts from an XML demo or the standard initial structure, may add at most
// about ThoughtLimitPerUser Thoughts and links (checked before each change), and is discarded
// after SandboxIdleMinutes without activity. The pages are static files in wwwroot; every /api
// endpoint is listed below, and its handler is in Endpoints/. The API's documentation, generated
// from the handlers' /// comments, is at /scalar (the OpenAPI description at /openapi/v1.json).
using Scalar.AspNetCore;
using UKSWeb;

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddSingleton(SandboxSettings.From(builder.Configuration));
builder.Services.AddSingleton(DemoCatalog.Load(builder.Configuration, builder.Environment.ContentRootPath));
builder.Services.AddSingleton<SandboxRegistry>();
builder.Services.AddHostedService<SandboxCleanupService>();
builder.Services.AddOpenApi(options => options.DocumentSandboxSessions());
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

// The API's documentation.
app.MapOpenApi();                 // /openapi/v1.json
app.MapScalarApiReference(options =>   // /scalar; its script is served from here, not a CDN
{
    options.Title = "UKSWeb API";
    options.Telemetry = false;        // no reports to Scalar
    options.ProxyUrl = "";            // "Try it" requests go straight to this server, never through Scalar's proxy
});

// ---- The web API

// Sandboxes (no session needed)
var open = app.MapGroup("/api");
open.MapGet   ("/demos",            SandboxEndpoints.ListDemos);       // the XML demos to start from
open.MapPost  ("/sandboxes",        SandboxEndpoints.CreateSandbox);   // new sandbox (?demo=, else standard content)

// Everything else works in the caller's sandbox, named by ?session=ID (see SandboxSessionMiddleware).
var api = app.MapGroup("/api").RequireSandbox();
api.MapGet    ("/sandbox",          SandboxEndpoints.GetSandbox);      // status; also the keepalive poll
api.MapGet    ("/size",             SandboxEndpoints.GetSize);         // how many Thoughts and links it holds

// Knowledge
api.MapGet    ("/thoughts",         ThoughtEndpoints.GetThoughts);     // read Thoughts: ?include=children,linksTo,history,graph
api.MapGet    ("/tree",             TreeEndpoints.GetLevel);           // one level of the UKS tree (?id=, details, reverse, linkTypes, depth)
api.MapPost   ("/statements",       ThoughtEndpoints.AddStatement);    // add [source->type->target]
api.MapDelete ("/thoughts",         ThoughtEndpoints.DeleteThought);   // delete a Thought or link
api.MapGet    ("/attributes",       AttributeEndpoints.GetAttributes); // effective attributes, evidence, rule conditions
api.MapGet    ("/candidates",       AttributeEndpoints.FindCandidates); // search by attributes

// Text files
api.MapGet    ("/text-export",      TextFileEndpoints.Export);         // save a root and below as text
api.MapPost   ("/text-import",      TextFileEndpoints.Import);         // merge a text file

// Sequence lab
api.MapGet    ("/sequences",        SequenceEndpoints.GetSequences);   // remembered sequences of a kind (?match= to search)
api.MapPost   ("/sequences",        SequenceEndpoints.Remember);       // remember a sequence
api.MapPost   ("/sequence-input",   SequenceEndpoints.ReplaceInput);   // replace the live color input

// Algorithms (Lab 5): actions, and the sandbox's AlgorithmRunner
api.MapPost   ("/actions",          ActionEndpoints.Apply);            // carry out [a->TYPE.?->b] (ask) or [a->TYPE.!->b] (write)
api.MapGet    ("/runner",           RunnerEndpoints.GetState);         // what the run is doing
api.MapPost   ("/runner/start",     RunnerEndpoints.Start);            // start a task (?task=)
api.MapPost   ("/runner/run-once",  RunnerEndpoints.RunOnce);          // one wave
api.MapPost   ("/runner/run-on-timer", RunnerEndpoints.RunOnTimer);    // one wave per ?intervalMs= until the end
api.MapPost   ("/runner/stop",      RunnerEndpoints.Stop);             // end the run
api.MapPost   ("/runner/execute",   RunnerEndpoints.ExecuteInstruction); // execute one instruction (?instruction=)
api.MapGet    ("/runner/context",   RunnerEndpoints.GetContextCases);  // how a context block's cases score now (?block=)
api.MapGet    ("/runner/program",   RunnerEndpoints.GetProgram);       // a program's code and context blocks (?task=)

// Learning (Lab 6, Experiment 1)
api.MapPost   ("/agents/create-classes",    LearningEndpoints.CreateClasses);    // group Thoughts sharing attributes into classes
api.MapPost   ("/agents/bubble-attributes", LearningEndpoints.BubbleAttributes); // move shared attributes up to the class
api.MapPost   ("/hear",             LearningEndpoints.Hear);           // hear a phrase while attending to something
api.MapGet    ("/meanings",         LearningEndpoints.GetMeanings);    // every word heard and what it may mean

// Language (Lab 6, Experiments 2-4)
api.MapPost   ("/language",         LanguageEndpoints.Read);           // read a sentence: words, templates, meaning, answer
api.MapGet    ("/language/words",   LanguageEndpoints.GetWords);       // the words known (?language=)
api.MapGet    ("/language/forms",   LanguageEndpoints.GetForms);       // how words are inflected, by rule or exception (?text=)

await app.RunAsync();
