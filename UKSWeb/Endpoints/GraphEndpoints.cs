// The graph packets the 3D graph pages draw (see GraphSnapshot).
namespace UKSWeb;

public static class GraphEndpoints
{
    /// <summary>
    /// One of three requests:
    /// <list type="bullet">
    /// <item><paramref name="labels"/> (repeated, up to 256): one combined packet, plus <c>missingLabels</c>.</item>
    /// <item><paramref name="ids"/> (repeated, up to 256): a separate expanded packet per Thought, plus
    /// <c>missingIds</c>. Used to refresh nodes the browser has already expanded.</item>
    /// <item><paramref name="label"/>: one packet for that Thought.</item>
    /// </list>
    /// </summary>
    internal static IResult GetGraph(string? label, string[] labels, string[] ids, bool? expand, bool? sequenceValues,
        HttpContext context, SandboxRegistry sandboxes)
    {
        var sandbox = sandboxes[(string)context.Items["session"]!];
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            if (labels.Length > 0)
            {
                if (labels.Length > 256) return Results.BadRequest(new { error = "Supply at most 256 Thought labels." });
                var selected = new List<Thought>();
                var missingLabels = new List<string>();
                foreach (var name in labels)
                    if (uks.Labeled(name) is Thought namedThought) selected.Add(namedThought);
                    else missingLabels.Add(name);
                var packet = GraphSnapshot.Build(selected, expand == true, sequenceValues == true);
                packet["missingLabels"] = missingLabels;
                return Results.Ok(packet);
            }
            if (ids.Length > 0)
            {
                if (ids.Length > 256) return Results.BadRequest(new { error = "Supply at most 256 Thought IDs." });
                var snapshots = new List<object>();
                var missingIds = new List<string>();
                foreach (var name in ids.Distinct(StringComparer.OrdinalIgnoreCase))
                {
                    if (uks.Labeled(name) is Thought node)
                        snapshots.Add(GraphSnapshot.Build(new[] { node }, true, sequenceValues == true));
                    else missingIds.Add(name);
                }
                return Results.Ok(new { snapshots, missingIds });
            }

            if (string.IsNullOrWhiteSpace(label))
                return Results.BadRequest(new { error = "Enter a root Thought label." });
            if (uks.Labeled(label) is not Thought thought)
                return Results.NotFound(new { error = "That Thought is not available in this demo." });

            return Results.Ok(GraphSnapshot.Build(new[] { thought }, expand == true, sequenceValues == true));
        }
    }
}
