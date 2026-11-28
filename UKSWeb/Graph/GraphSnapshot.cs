// The graph packet the 3D graph pages draw: Thoughts, links, the parts of links shown as nodes,
// and sequences laid out as rows.
namespace UKSWeb;

public static class GraphSnapshot
{
    /// <summary>
    /// A Thought's ID in the browser: its stored label in the selected UKS (generated <c>unl_…</c>
    /// labels included). A node's caption can show a link's structure without changing that key.
    /// </summary>
    public static string Id(Thought thought) => thought.Label;

    /// <summary>
    /// One packet describing several starting Thoughts.
    /// </summary>
    /// <param name="starts">The roots. Duplicates are ignored.</param>
    /// <param name="expand">Include each root's links in both directions (and a link root's parts).</param>
    /// <param name="sequenceValues">Include the values (VLU targets) of the sequence cells shown.</param>
    /// <returns><c>root</c>, <c>roots</c>, <c>nodes</c>, <c>links</c>, <c>sequences</c>.</returns>
    public static Dictionary<string, object?> Build(IReadOnlyList<Thought> starts, bool expand, bool sequenceValues)
    {
        var roots = starts.Distinct(ReferenceEqualityComparer.Instance).Cast<Thought>().ToArray();
        var nodes = new HashSet<Thought>(roots, ReferenceEqualityComparer.Instance);
        var links = new HashSet<Link>(ReferenceEqualityComparer.Instance);
        foreach (var thought in roots)
            if (expand)
                foreach (var link in thought.LinksTo.Concat(thought.LinksFrom))
                    if (link.From is not null && link.To is not null && link.LinkType is not null &&
                        !(link.From is SeqElement && link.LinkType == thought.Store.Labeled("validUntil")))
                        links.Add(link);
        foreach (var link in links) { nodes.Add(link.From!); nodes.Add(link.To!); }

        // A link used as an endpoint is a visible Thought. Include its actual components even
        // when it was not manually expanded; otherwise an annotation of a collapsed edge appears
        // disconnected from that edge. History values appear as labeled link nodes with VLU connectors.
        var relationshipParts = new HashSet<Link>(ReferenceEqualityComparer.Instance);
        var pendingRelationships = new Queue<Link>(links.SelectMany(link => new[] { link.From, link.To })
            .OfType<Link>().Where(relationship => !IsArchivedEvent(relationship)));
        if (expand) foreach (var relationship in roots.OfType<Link>()) pendingRelationships.Enqueue(relationship);
        while (pendingRelationships.TryDequeue(out var relationship))
        {
            if (!relationshipParts.Add(relationship)) continue;
            nodes.Add(relationship);
            foreach (var part in new[] { relationship.From, relationship.LinkType, relationship.To })
            {
                if (part is null) continue;
                nodes.Add(part);
                if (part is Link nested && !IsArchivedEvent(nested)) pendingRelationships.Enqueue(nested);
            }
        }

        // Sequences: a VLU link, not a CLR subclass or label notation, marks a sequence cell.
        // Follow NXT from each to the end or to a repeated Thought, which closes a cycle.
        var sequenceLinks = new HashSet<Link>(ReferenceEqualityComparer.Instance);
        var chains = new List<(List<Thought> Elements, Thought? CycleTo)>();
        foreach (var start in nodes.ToArray())
        {
            if (ValueLink(start) is null) continue;
            var chain = new List<Thought>();
            var visited = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
            Thought? current = start;
            while (current is not null && visited.Add(current))
            {
                chain.Add(current); nodes.Add(current);
                var next = current.LinksTo.FirstOrDefault(link => link.LinkType is not null && link.To is not null &&
                    ReferenceEquals(link.LinkType, current.Store.Labeled("NXT")));
                if (next is null) { current = null; break; }
                links.Add(next); sequenceLinks.Add(next);
                current = next.To;
            }
            chains.Add((chain, current)); // A repeated Thought closes a cycle; never loop indefinitely.
        }
        // Several requested Thoughts may expose the same row or one of its suffixes: keep the longest.
        var occupied = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        chains = chains.OrderByDescending(chain => chain.Elements.Count).Where(chain =>
        {
            if (chain.Elements.Any(occupied.Contains)) return false;
            foreach (var cell in chain.Elements) occupied.Add(cell);
            return true;
        }).ToList();
        if (sequenceValues)
            foreach (var cell in chains.SelectMany(chain => chain.Elements))
                foreach (var value in cell.LinksTo.Where(link => link.LinkType == cell.Store.Labeled("VLU") && link.To is not null))
                { links.Add(value); nodes.Add(value.To!); }

        // Links, then the structural edges from each link node to its source, type and target.
        var displayedLinks = links.Select(link => new
        {
            id = Id(link), source = Id(link.From!), target = Id(link.To!),
            type = link.LinkType!.Label, structural = false, sequence = sequenceLinks.Contains(link),
            weight = float.IsFinite(link.Weight) ? (float?)link.Weight : null
        }).ToList();
        foreach (var relationship in relationshipParts)
        {
            var relationshipId = Id(relationship);
            foreach (var part in new[] { (Thought: relationship.From, Role: "source"),
                (Thought: relationship.LinkType, Role: "relationship type"), (Thought: relationship.To, Role: "target") })
            {
                if (part.Thought is null) continue;
                nodes.Add(part.Thought);
                displayedLinks.Add(new { id = $"\0part:{relationshipId}:{part.Role}",
                    source = part.Role == "target" ? relationshipId : Id(part.Thought),
                    target = part.Role == "target" ? Id(part.Thought) : relationshipId,
                    type = part.Role, structural = true, sequence = false, weight = (float?)null });
            }
        }
        return new Dictionary<string, object?>
        {
            ["root"] = roots.Length == 0 ? null : Id(roots[0]),
            ["roots"] = roots.Select(Id).ToArray(),
            ["nodes"] = nodes.Select(thought =>
            {
                var value = ValueLink(thought)?.To;
                return new
                {
                    id = Id(thought), label = LabelOf(thought), isRelationship = thought is Link,
                    isEvent = IsArchivedEvent(thought), isEventCell = IsArchivedEvent(value),
                    weight = thought is Link relationship && float.IsFinite(relationship.Weight) ? (float?)relationship.Weight : null,
                    showSequenceCellLabel = sequenceValues && value is not null,
                    sequenceValues = thought.LinksTo.Where(link => link.LinkType == thought.Store.Labeled("VLU") && link.To is not null)
                        .Select(link => new { id = Id(link.To!), label = LabelOf(link.To!), metadata = link.To!.HasProperty("isSequenceMetadata") }).ToArray(),
                    sequenceValue = value is not null
                        ? new { id = Id(value), label = LabelOf(value), isRelationship = value is Link } : null
                };
            }).ToArray(),
            ["links"] = displayedLinks.ToArray(),
            ["sequences"] = chains.Select(chain => new
            {
                id = Id(chain.Elements[0]), elements = chain.Elements.Select(Id).ToArray(),
                cycleTo = chain.CycleTo is null ? null : Id(chain.CycleTo)
            }).ToArray()
        };
    }

    /// <summary>A displaced value from a history: a link whose type is historical or that has an end time.</summary>
    private static bool IsArchivedEvent(Thought? value) =>
        value is Link archived && (archived.LinkType?.HasProperty("isHistorical") == true ||
            archived.GetTargetOfFirstLinkOfType("validUntil") is not null);

    /// <summary>A link is shown by what it says; its label is the store's bookkeeping.</summary>
    private static string LabelOf(Thought thought) => thought is Link
        ? StatementInputParser.Format(thought)
        : !string.IsNullOrEmpty(thought.Label) ? thought.Label : "(unnamed Thought)";

    /// <summary>A sequence cell's value link (VLU, excluding metadata such as a delay), or null if it isn't a cell.</summary>
    private static Link? ValueLink(Thought thought) => thought.LinksTo.FirstOrDefault(link =>
        link.LinkType is not null && link.To is not null && ReferenceEquals(link.LinkType, thought.Store.Labeled("VLU")) && !link.To.HasProperty("isSequenceMetadata"));
}
