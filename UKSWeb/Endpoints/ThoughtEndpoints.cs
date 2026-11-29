// Adding statements, reading Thoughts (children, links, history, graph), and deleting.
namespace UKSWeb;

/// <summary>A statement from the three-field form; <see cref="StatementInputParser"/> reads each field.</summary>
public record StatementInput(string? Source, string? RelationshipType, string? Target);

public static class ThoughtEndpoints
{
    /// <summary>
    /// Adds a statement. A statement that can't be parsed leaves nothing behind: the parser creates
    /// Thoughts as it reads, so the change is undone (<see cref="UKS.UKS.TryChange"/>).
    /// </summary>
    /// <returns>The stored link: its ID, readable parts, and the IDs of its source and target.</returns>
    internal static IResult AddStatement(StatementInput input, Sandbox sandbox, SandboxSettings settings)
    {
        if (string.IsNullOrWhiteSpace(input.Source) ||
            string.IsNullOrWhiteSpace(input.RelationshipType) ||
            string.IsNullOrWhiteSpace(input.Target))
            return Results.BadRequest(new { error = "Enter a source, relationship type, and target." });

        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            if (Quota.Reached(sandbox, settings) is IResult full) return full;
            Link relationship = null!;
            try
            {
                uks.TryChange("add statement", () =>
                {
                    relationship = StatementInputParser.Add(uks, input.Source, input.RelationshipType, input.Target);
                    return true;
                });
            }
            catch (Exception error) when (error is FormatException or ArgumentException or JsonException)
            {
                return Results.BadRequest(new { error = error.Message });
            }
            sandbox.MarkChanged();

            return Results.Ok(new
            {
                id = GraphSnapshot.Id(relationship),
                targetId = GraphSnapshot.Id(relationship.To!),
                source = StatementInputParser.Format(relationship.From),
                sourceLabel = relationship.From?.Label,
                sourceId = GraphSnapshot.Id(relationship.From!),
                relationshipType = StatementInputParser.Format(relationship.LinkType),
                target = StatementInputParser.Format(relationship.To)
            });
        }
    }

    /// <summary>
    /// Reads Thoughts by label (repeated <paramref name="labels"/>, 1 to 256). <paramref name="include"/>
    /// (repeated or comma-separated) chooses what each Thought carries:
    /// <list type="bullet">
    /// <item><c>children</c>: its direct children, by label.</item>
    /// <item><c>linksTo</c>: its stored outgoing links, by type, then target. No inherited attributes
    /// and no rules: for those, see <see cref="AttributeEndpoints.GetAttributes"/>.</item>
    /// <item><c>history</c>: the values displaced from it (<see cref="UKS.UKS.AddStatementRecordingHistory"/>), newest first.</item>
    /// <item><c>graph</c>: the packet the 3D graph draws (<see cref="GraphSnapshot"/>): one combined
    /// <c>graph</c> for all of them, or with <paramref name="separate"/> one per Thought.</item>
    /// </list>
    /// Labels not found are listed in <c>missing</c>.
    /// </summary>
    internal static IResult GetThoughts(string[] labels, string[] include, bool? expand, bool? separate, bool? sequenceValues, Sandbox sandbox)
    {
        if (labels.Length is < 1 or > 256) return Results.BadRequest(new { error = "Supply between one and 256 Thought labels." });
        var parts = include.SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (parts.FirstOrDefault(part => !Includes.Contains(part)) is string unknown)
            return Results.BadRequest(new { error = $"Unknown include '{unknown}'. Use {string.Join(", ", Includes)}." });
        lock (sandbox.Sync)
        {
            var found = new List<Thought>();
            var missing = new List<string>();
            foreach (var label in labels.Distinct(StringComparer.OrdinalIgnoreCase))
                if (sandbox.Store.Labeled(label.Trim()) is Thought thought) found.Add(thought);
                else missing.Add(label);

            var thoughts = found.Select(thought =>
            {
                var entry = new Dictionary<string, object?> { ["label"] = thought.Label };
                if (parts.Contains("children")) entry["children"] = Children(thought);
                if (parts.Contains("linksTo")) entry["linksTo"] = LinksTo(thought);
                if (parts.Contains("history")) entry["history"] = History(thought);
                if (parts.Contains("graph") && separate == true)
                    entry["graph"] = GraphSnapshot.Build(new[] { thought }, expand == true, sequenceValues == true);
                return entry;
            }).ToArray();
            var response = new Dictionary<string, object?> { ["thoughts"] = thoughts, ["missing"] = missing };
            if (parts.Contains("graph") && separate != true)
                response["graph"] = GraphSnapshot.Build(found, expand == true, sequenceValues == true);
            return Results.Ok(response);
        }
    }

    private static readonly string[] Includes = { "children", "linksTo", "history", "graph" };

    private static object[] Children(Thought thought) => thought.Children.Distinct()
        .OrderBy(child => child.Label, StringComparer.OrdinalIgnoreCase)
        .Select(child => new { label = child.Label }).ToArray();

    private static object[] LinksTo(Thought thought) => thought.LinksTo.Where(link => link.From == thought)
        .OrderBy(link => link.LinkType?.Label, StringComparer.OrdinalIgnoreCase)
        .ThenBy(link => link.To?.Label, StringComparer.OrdinalIgnoreCase)
        .Select(link => new
        {
            id = GraphSnapshot.Id(link),
            source = StatementInputParser.Format(thought),
            relationshipType = link.LinkType is null ? null : StatementInputParser.Format(link.LinkType),
            target = link.To is null ? null : StatementInputParser.Format(link.To)
        }).ToArray();

    /// <summary>
    /// The displaced values in the Thought's <c>events</c> sequence, newest first, each with the time it
    /// stopped being true. (The UKS records history but has no call to read it back; a candidate for its API.)
    /// </summary>
    private static List<object> History(Thought thought)
    {
        var visited = new HashSet<SeqElement>(ReferenceEqualityComparer.Instance);
        var history = new List<object>();
        var now = DateTimeOffset.UtcNow;
        for (var cell = thought.GetTargetOfFirstLinkOfType("events") as SeqElement; cell is not null && visited.Add(cell); cell = cell.NXT)
        {
            if (cell.VLU is not Link archived) continue;
            var timestamp = cell.GetTargetOfFirstLinkOfType("validUntil") ?? archived.GetTargetOfFirstLinkOfType("validUntil");
            if (!DateTimeOffset.TryParseExact(timestamp?.Label,
                    "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var ended)) continue;
            history.Add(new
            {
                relationship = StatementInputParser.Format(archived),
                validUntil = ended,
                secondsAgo = Math.Max(0, (long)(now - ended).TotalSeconds)
            });
        }
        return history;
    }

    /// <summary>Deletes a Thought, or a link given its ID (its label).</summary>
    internal static IResult DeleteThought(string? label, Sandbox sandbox)
    {
        if (string.IsNullOrWhiteSpace(label))
            return Results.BadRequest(new { error = "Enter a Thought label." });

        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            var thought = uks.Labeled(label);
            if (thought is null)
                return Results.NotFound(new { error = $"No Thought named '{label.Trim()}' was found." });

            var deletedLabel = thought.Label;
            thought.Delete();
            sandbox.MarkChanged();
            return Results.Ok(new { label = deletedLabel });
        }
    }
}
