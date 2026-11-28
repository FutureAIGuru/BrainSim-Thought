// Adding statements, looking at one Thought's children, links and history, and deleting.
namespace UKSWeb;

/// <summary>A statement from the three-field form; <see cref="StatementInputParser"/> reads each field.</summary>
public record StatementInput(string? Source, string? RelationshipType, string? Target);

public static class ThoughtEndpoints
{
    /// <summary>
    /// Adds a statement. It is first added to a copy of the store, so a statement that would pass the
    /// Thought limit leaves nothing behind (not even a weakened conflicting link).
    /// </summary>
    /// <returns>The stored link: its ID, readable parts, and the IDs of its source and target.</returns>
    internal static IResult AddStatement(StatementInput input, HttpContext context, SandboxRegistry sandboxes, SandboxSettings settings)
    {
        if (string.IsNullOrWhiteSpace(input.Source) ||
            string.IsNullOrWhiteSpace(input.RelationshipType) ||
            string.IsNullOrWhiteSpace(input.Target))
            return Results.BadRequest(new { error = "Enter a source, relationship type, and target." });

        var sandbox = sandboxes[(string)context.Items["session"]!];
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            var preview = uks.Copy(); int previewBefore = Quota.Size(preview);
            try
            {
                StatementInputParser.Add(preview, input.Source, input.RelationshipType, input.Target);
                if (Quota.AddedSoFar(sandbox) + Quota.Size(preview) - previewBefore > settings.ThoughtLimit)
                    return Results.Json(new { error = $"This demo is limited to {settings.ThoughtLimit} added Thoughts, including relationships. Delete some content before adding more.", limit = settings.ThoughtLimit }, statusCode: 409);
            }
            catch (Exception error) when (error is FormatException or ArgumentException or JsonException)
            {
                return Results.BadRequest(new { error = error.Message });
            }

            var relationship = StatementInputParser.Add(uks, input.Source, input.RelationshipType, input.Target);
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
    /// A Thought's direct children (by label) and its stored outgoing links (by type, then target).
    /// No inherited attributes and no query evaluation.
    /// </summary>
    internal static IResult GetChildren(string? label, HttpContext context, SandboxRegistry sandboxes)
    {
        if (string.IsNullOrWhiteSpace(label))
            return Results.BadRequest(new { error = "Enter a Thought label." });

        var sandbox = sandboxes[(string)context.Items["session"]!];
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            var thought = uks.Labeled(label.Trim());
            if (thought is null)
                return Results.NotFound(new { error = $"No Thought named '{label.Trim()}' was found." });

            var children = thought.Children.Distinct().OrderBy(child => child.Label, StringComparer.OrdinalIgnoreCase)
                .Select(child => new { label = child.Label }).ToArray();
            var relationships = thought.LinksTo.Where(r => r.From == thought)
                .OrderBy(r => r.LinkType?.Label, StringComparer.OrdinalIgnoreCase)
                .ThenBy(r => r.To?.Label, StringComparer.OrdinalIgnoreCase)
                .Select(r => new
                {
                    id = GraphSnapshot.Id(r),
                    source = StatementInputParser.Format(thought),
                    relationshipType = r.LinkType is null ? null : StatementInputParser.Format(r.LinkType),
                    target = r.To is null ? null : StatementInputParser.Format(r.To)
                }).ToArray();
            return Results.Ok(new { label = thought.Label, children, relationships });
        }
    }

    /// <summary>
    /// A Thought's history: the displaced values in its <c>events</c> sequence, newest first, each with
    /// the time it stopped being true.
    /// </summary>
    internal static IResult GetEvents(string? label, HttpContext context, SandboxRegistry sandboxes)
    {
        if (string.IsNullOrWhiteSpace(label)) return Results.BadRequest(new { error = "Choose a Thought." });
        var sandbox = sandboxes[(string)context.Items["session"]!];
        lock (sandbox.Sync)
        {
            var subject = sandbox.Store.Labeled(label.Trim());
            if (subject is null) return Results.NotFound(new { error = "That Thought was not found." });
            var head = subject.GetTargetOfFirstLinkOfType("events") as SeqElement;
            var visited = new HashSet<SeqElement>(ReferenceEqualityComparer.Instance);
            var history = new List<object>();
            var now = DateTimeOffset.UtcNow;
            for (var cell = head; cell is not null && visited.Add(cell); cell = cell.NXT)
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
            return Results.Ok(new { events = history });
        }
    }

    /// <summary>Deletes a Thought, or a link given its ID (its label).</summary>
    internal static IResult DeleteThought(string? label, HttpContext context, SandboxRegistry sandboxes)
    {
        if (string.IsNullOrWhiteSpace(label))
            return Results.BadRequest(new { error = "Enter a Thought label." });

        var sandbox = sandboxes[(string)context.Items["session"]!];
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
