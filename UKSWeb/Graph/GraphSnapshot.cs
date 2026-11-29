// The graph packet the 3D graph pages draw: Thoughts, links, the parts of links shown as nodes,
// and sequences laid out as rows.
namespace UKSWeb;

/// <summary>What the 3D graph draws for some starting Thoughts.</summary>
/// <param name="Root">The first starting Thought, or null if there are none.</param>
/// <param name="Roots">The starting Thoughts.</param>
/// <param name="Nodes">Every Thought shown.</param>
/// <param name="Links">Every edge: stored links, and the structural edges from a link shown as a node to its parts.</param>
/// <param name="Sequences">Sequences found among the nodes, drawn as rows.</param>
public record GraphPacket(string? Root, string[] Roots, GraphNode[] Nodes, GraphLink[] Links, GraphSequence[] Sequences);

/// <summary>A Thought in the graph.</summary>
/// <param name="Id">Its label (<see cref="GraphSnapshot.Id"/>).</param>
/// <param name="Label">Its caption: the label, or for a link what it says in bracket notation.</param>
/// <param name="IsRelationship">It is a link.</param>
/// <param name="IsEvent">It is a value displaced into a history.</param>
/// <param name="IsEventCell">It is a cell of a history sequence.</param>
/// <param name="Weight">A link's weight, if finite.</param>
/// <param name="ShowSequenceCellLabel">Sequence values were requested and it is a sequence cell.</param>
/// <param name="SequenceValues">All its VLU values, metadata (such as a delay) marked.</param>
/// <param name="SequenceValue">Its value as a sequence cell (not metadata), or null.</param>
public record GraphNode(string Id, string Label, bool IsRelationship, bool IsEvent, bool IsEventCell, float? Weight,
    bool ShowSequenceCellLabel, GraphCellValue[] SequenceValues, GraphCellValueRef? SequenceValue);

/// <summary>One VLU value of a sequence cell.</summary>
public record GraphCellValue(string Id, string Label, bool Metadata);

/// <summary>A sequence cell's value.</summary>
public record GraphCellValueRef(string Id, string Label, bool IsRelationship);

/// <summary>An edge in the graph. <c>source</c>/<c>target</c> are the names the 3D graph library expects.</summary>
/// <param name="Id">The link's label, or for a structural edge a generated ID.</param>
/// <param name="Type">The link type's label, or for a structural edge the part: source, relationship type, target.</param>
/// <param name="Structural">An edge from a link shown as a node to one of its parts.</param>
/// <param name="Sequence">An NXT link between cells of a sequence row.</param>
public record GraphLink(string Id, string Source, string Target, string Type, bool Structural, bool Sequence, float? Weight);

/// <summary>A sequence drawn as a row.</summary>
/// <param name="Elements">The cells in order.</param>
/// <param name="CycleTo">The cell the last one returns to, if the sequence is a cycle.</param>
public record GraphSequence(string Id, string[] Elements, string? CycleTo);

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
    public static GraphPacket Build(IReadOnlyList<Thought> starts, bool expand, bool sequenceValues)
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
            if (SequenceCell.ValueLink(start) is null) continue;
            var chain = new List<Thought>();
            var visited = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
            Thought? current = start;
            while (current is not null && visited.Add(current))
            {
                chain.Add(current); nodes.Add(current);
                var next = SequenceCell.NextLink(current);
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
                foreach (var value in SequenceCell.ValueLinks(cell))
                { links.Add(value); nodes.Add(value.To!); }

        // Links, then the structural edges from each link node to its source, type and target.
        var displayedLinks = links.Select(link => new GraphLink(Id(link), Id(link.From!), Id(link.To!),
            link.LinkType!.Label, Structural: false, Sequence: sequenceLinks.Contains(link),
            float.IsFinite(link.Weight) ? link.Weight : null)).ToList();
        foreach (var relationship in relationshipParts)
        {
            var relationshipId = Id(relationship);
            foreach (var part in new[] { (Thought: relationship.From, Role: "source"),
                (Thought: relationship.LinkType, Role: "relationship type"), (Thought: relationship.To, Role: "target") })
            {
                if (part.Thought is null) continue;
                nodes.Add(part.Thought);
                displayedLinks.Add(new GraphLink($"\0part:{relationshipId}:{part.Role}",
                    part.Role == "target" ? relationshipId : Id(part.Thought),
                    part.Role == "target" ? Id(part.Thought) : relationshipId,
                    part.Role, Structural: true, Sequence: false, Weight: null));
            }
        }
        return new GraphPacket(
            roots.Length == 0 ? null : Id(roots[0]),
            roots.Select(Id).ToArray(),
            nodes.Select(thought =>
            {
                var value = SequenceCell.Value(thought);
                return new GraphNode(Id(thought), LabelOf(thought), thought is Link,
                    IsArchivedEvent(thought), IsArchivedEvent(value),
                    thought is Link relationship && float.IsFinite(relationship.Weight) ? relationship.Weight : null,
                    sequenceValues && value is not null,
                    SequenceCell.ValueLinks(thought)
                        .Select(link => new GraphCellValue(Id(link.To!), LabelOf(link.To!), link.To!.HasProperty("isSequenceMetadata"))).ToArray(),
                    value is not null ? new GraphCellValueRef(Id(value), LabelOf(value), value is Link) : null);
            }).ToArray(),
            displayedLinks.ToArray(),
            chains.Select(chain => new GraphSequence(Id(chain.Elements[0]), chain.Elements.Select(Id).ToArray(),
                chain.CycleTo is null ? null : Id(chain.CycleTo))).ToArray());
    }

    /// <summary>A displaced value from a history: a link whose type is historical or that has an end time.</summary>
    private static bool IsArchivedEvent(Thought? value) =>
        value is Link archived && (archived.LinkType?.HasProperty("isHistorical") == true ||
            archived.GetTargetOfFirstLinkOfType("validUntil") is not null);

    /// <summary>A link is shown by what it says; its label is the store's bookkeeping.</summary>
    private static string LabelOf(Thought thought) => thought is Link
        ? StatementInputParser.Format(thought)
        : !string.IsNullOrEmpty(thought.Label) ? thought.Label : "(unnamed Thought)";
}
