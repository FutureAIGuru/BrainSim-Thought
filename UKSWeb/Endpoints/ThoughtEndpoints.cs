// Adding statements, reading Thoughts (children, links, history, graph), and deleting.
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;

namespace UKSWeb;

/// <summary>A statement from the three-field form; <see cref="StatementInputParser"/> reads each field.</summary>
public record StatementInput(string? Source, string? RelationshipType, string? Target);

/// <summary>The link a statement stored.</summary>
/// <param name="Id">The link's ID (its label).</param>
/// <param name="TargetId">The target's ID.</param>
/// <param name="Source">The source in readable form (bracket notation if it is a link).</param>
/// <param name="SourceLabel">The source's label.</param>
/// <param name="SourceId">The source's ID.</param>
/// <param name="RelationshipType">The link type in readable form.</param>
/// <param name="Target">The target in readable form.</param>
public record StatementAdded(string Id, string TargetId, string Source, string? SourceLabel, string SourceId,
    string RelationshipType, string Target);

/// <summary>The Thoughts asked for, and the labels not found.</summary>
/// <param name="Thoughts">One entry per Thought found, in the order asked.</param>
/// <param name="Missing">The labels not found.</param>
/// <param name="Graph">With <c>include=graph</c> (not <c>separate</c>): one packet for all of them.</param>
public record ThoughtsResponse(ThoughtEntry[] Thoughts, List<string> Missing,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GraphPacket? Graph = null);

/// <summary>One Thought, carrying what <c>include</c> asked for (the rest is absent).</summary>
public record ThoughtEntry(
    string Label,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ChildEntry[]? Children = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] LinkRow[]? LinksTo = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HistoryEntry[]? History = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GraphPacket? Graph = null);

/// <summary>A child, by label.</summary>
public record ChildEntry(string Label);

/// <summary>A stored link, in readable form.</summary>
/// <param name="Id">The link's ID (its label); pass it to <c>DELETE /api/thoughts</c> to delete the link.</param>
public record LinkRow(string Id, string Source, string? RelationshipType, string? Target);

/// <summary>A value displaced from a Thought.</summary>
/// <param name="Relationship">The displaced link in readable form.</param>
/// <param name="ValidUntil">When it stopped being true.</param>
/// <param name="SecondsAgo">How long ago that was.</param>
public record HistoryEntry(string Relationship, DateTimeOffset ValidUntil, long SecondsAgo);

/// <summary>What was deleted.</summary>
public record DeletedThought(string Label);

public static class ThoughtEndpoints
{
    /// <summary>
    /// Adds a statement. A statement that can't be parsed leaves nothing behind: the parser creates
    /// Thoughts as it reads, so the change is undone (<see cref="UKS.UKS.TryChange"/>).
    /// </summary>
    /// <returns>The stored link: its ID, readable parts, and the IDs of its source and target.</returns>
    [ProducesResponseType<StatementAdded>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    [ProducesResponseType<ApiError>(409)]
    internal static IResult AddStatement(StatementInput input, Sandbox sandbox, SandboxSettings settings)
    {
        if (string.IsNullOrWhiteSpace(input.Source) ||
            string.IsNullOrWhiteSpace(input.RelationshipType) ||
            string.IsNullOrWhiteSpace(input.Target))
            return Results.BadRequest(new ApiError("Enter a source, relationship type, and target."));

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
                return Results.BadRequest(new ApiError(error.Message));
            }
            sandbox.MarkChanged();

            return Results.Ok(new StatementAdded(
                GraphSnapshot.Id(relationship),
                GraphSnapshot.Id(relationship.To!),
                StatementInputParser.Format(relationship.From),
                relationship.From?.Label,
                GraphSnapshot.Id(relationship.From!),
                StatementInputParser.Format(relationship.LinkType),
                StatementInputParser.Format(relationship.To)));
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
    /// <param name="labels">The Thoughts to read, by label; repeat for several (1 to 256).</param>
    /// <param name="include">What each Thought carries: <c>children</c>, <c>linksTo</c>, <c>history</c>, <c>graph</c>; comma-separated or repeated. Omit for labels only.</param>
    /// <param name="expand">With <c>graph</c>: include each Thought's links in both directions.</param>
    /// <param name="separate">With <c>graph</c>: one packet per Thought (in <c>thoughts[i].graph</c>) instead of one combined packet.</param>
    /// <param name="sequenceValues">With <c>graph</c>: include the values of the sequence cells shown.</param>
    [ProducesResponseType<ThoughtsResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    internal static IResult GetThoughts(string[] labels, string[]? include, bool? expand, bool? separate, bool? sequenceValues, Sandbox sandbox)
    {
        if (labels.Length is < 1 or > 256) return Results.BadRequest(new ApiError("Supply between one and 256 Thought labels."));
        var parts = (include ?? []).SelectMany(value => value.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (parts.FirstOrDefault(part => !Includes.Contains(part)) is string unknown)
            return Results.BadRequest(new ApiError($"Unknown include '{unknown}'. Use {string.Join(", ", Includes)}."));
        lock (sandbox.Sync)
        {
            var found = new List<Thought>();
            var missing = new List<string>();
            foreach (var label in labels.Distinct(StringComparer.OrdinalIgnoreCase))
                if (sandbox.Store.Labeled(label.Trim()) is Thought thought) found.Add(thought);
                else missing.Add(label);

            bool graph = parts.Contains("graph");
            var thoughts = found.Select(thought => new ThoughtEntry(thought.Label,
                parts.Contains("children") ? Children(thought) : null,
                parts.Contains("linksTo") ? LinksTo(thought) : null,
                parts.Contains("history") ? History(thought) : null,
                graph && separate == true ? GraphSnapshot.Build(new[] { thought }, expand == true, sequenceValues == true) : null)).ToArray();
            return Results.Ok(new ThoughtsResponse(thoughts, missing,
                graph && separate != true ? GraphSnapshot.Build(found, expand == true, sequenceValues == true) : null));
        }
    }

    private static readonly string[] Includes = { "children", "linksTo", "history", "graph" };

    private static ChildEntry[] Children(Thought thought) => thought.Children.Distinct()
        .OrderBy(child => child.Label, StringComparer.OrdinalIgnoreCase)
        .Select(child => new ChildEntry(child.Label)).ToArray();

    private static LinkRow[] LinksTo(Thought thought) => thought.LinksTo.Where(link => link.From == thought)
        .OrderBy(link => link.LinkType?.Label, StringComparer.OrdinalIgnoreCase)
        .ThenBy(link => link.To?.Label, StringComparer.OrdinalIgnoreCase)
        .Select(link => new LinkRow(GraphSnapshot.Id(link), StatementInputParser.Format(thought),
            link.LinkType is null ? null : StatementInputParser.Format(link.LinkType),
            link.To is null ? null : StatementInputParser.Format(link.To))).ToArray();

    /// <summary>
    /// The displaced values in the Thought's <c>events</c> sequence, newest first, each with the time it
    /// stopped being true. (The UKS records history but has no call to read it back; a candidate for its API.)
    /// </summary>
    private static HistoryEntry[] History(Thought thought)
    {
        var visited = new HashSet<SeqElement>(ReferenceEqualityComparer.Instance);
        var history = new List<HistoryEntry>();
        var now = DateTimeOffset.UtcNow;
        for (var cell = thought.GetTargetOfFirstLinkOfType("events") as SeqElement; cell is not null && visited.Add(cell); cell = cell.NXT)
        {
            if (cell.VLU is not Link archived) continue;
            var timestamp = cell.GetTargetOfFirstLinkOfType("validUntil") ?? archived.GetTargetOfFirstLinkOfType("validUntil");
            if (!DateTimeOffset.TryParseExact(timestamp?.Label,
                    "O", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var ended)) continue;
            history.Add(new HistoryEntry(StatementInputParser.Format(archived), ended, Math.Max(0, (long)(now - ended).TotalSeconds)));
        }
        return history.ToArray();
    }

    /// <summary>Deletes a Thought, or a link given its ID (its label).</summary>
    /// <param name="label">The Thought's label, or a link's <c>id</c> (from <c>linksTo</c>).</param>
    [ProducesResponseType<DeletedThought>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    internal static IResult DeleteThought(string? label, Sandbox sandbox)
    {
        if (string.IsNullOrWhiteSpace(label))
            return Results.BadRequest(new ApiError("Enter a Thought label."));

        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            var thought = uks.Labeled(label);
            if (thought is null)
                return Results.NotFound(new ApiError($"No Thought named '{label.Trim()}' was found."));

            var deletedLabel = thought.Label;
            thought.Delete();
            sandbox.MarkChanged();
            return Results.Ok(new DeletedThought(deletedLabel));
        }
    }
}
