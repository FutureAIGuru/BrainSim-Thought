// Querying the UKS: a Thought's effective attributes (with inheritance, exceptions and rules) and
// the evidence for each, and searching for Thoughts by attributes.
using Microsoft.AspNetCore.Mvc;

namespace UKSWeb;

/// <summary>A Thought's effective attributes and the evidence for them.</summary>
/// <param name="Explanation">With <c>explainType</c> + <c>explainTarget</c>: whether that attribute holds and why; otherwise null.</param>
/// <param name="Suppressed">With <c>compareGroup</c>: stored values of the group that a winning value overrides.</param>
/// <param name="Attributes">The effective attributes (inherited ones, exceptions and rules applied).</param>
/// <param name="Rules">Rules on the Thought that yield no current attribute.</param>
public record AttributesResponse(string Label, string Id, AttributeExplanation? Explanation,
    AttributeRow[] Suppressed, AttributeRow[] Attributes, AttributeRow[] Rules);

/// <summary>Whether one attribute holds, and the conditions of the rules that conclude it.</summary>
/// <param name="Holds">It is among the effective attributes.</param>
/// <param name="Asserted">It is stored on the Thought as a plain fact, not concluded by a rule.</param>
/// <param name="HasRule">A rule on the Thought concludes it.</param>
/// <param name="Conditions">The rules' conditions, split at each AND.</param>
public record AttributeExplanation(bool Holds, bool Asserted, bool HasRule, RuleCondition[] Conditions);

/// <summary>One condition of a rule.</summary>
/// <param name="Relationship">The condition in readable form.</param>
/// <param name="Status">True, False, or Not evaluated.</param>
public record RuleCondition(string Relationship, string Status);

/// <summary>An attribute and the UKS's evidence for it.</summary>
/// <param name="Source">The Thought it is an attribute of.</param>
/// <param name="InheritedFrom">The ancestor that stores it, if inherited.</param>
/// <param name="Depth">How many is-a steps up it was found (0 if stored on the Thought).</param>
/// <param name="ConditionalRule">It is a rule whose conditions aren't known to hold.</param>
/// <param name="ConditionalStatus">For a rule: True if its conditions hold, Indeterminate if not known; otherwise null.</param>
/// <param name="Details">Links on the stored link (a link can have links), recursively.</param>
/// <param name="EvidenceLinkIds">The links of the evidence: the is-a chain up to the stored link.</param>
/// <param name="EvidenceThoughtIds">The Thoughts those links connect.</param>
public record AttributeRow(string Source, string? RelationshipType, string? Target, string? InheritedFrom, int Depth, float Weight,
    bool ConditionalRule, string? ConditionalStatus, AttributeDetail[] Details, string[] EvidenceLinkIds, string[] EvidenceThoughtIds);

/// <summary>A link on a link, in readable form, with its own links.</summary>
public record AttributeDetail(string RelationshipType, string Target, AttributeDetail[] Details);

/// <summary>Thoughts matching the attributes searched for, best first.</summary>
/// <param name="Root">The Thought searched under.</param>
public record CandidatesResponse(string Root, Candidate[] Candidates);

/// <summary>A Thought that matches some of the attributes searched for.</summary>
/// <param name="Weight">The UKS's match confidence.</param>
/// <param name="Matched">How many of the attributes it has.</param>
/// <param name="Total">How many attributes were searched for (including ones not yet in the store).</param>
/// <param name="Attributes">Its effective attributes among those searched for.</param>
public record Candidate(string Id, string Label, float Weight, int Matched, int Total, AttributeRow[] Attributes);

public static class AttributeEndpoints
{
    /// <summary>
    /// A Thought's effective attributes (<c>GetAttributes</c>), each with its evidence. Also:
    /// <list type="bullet">
    /// <item><paramref name="explainType"/> + <paramref name="explainTarget"/>: whether that attribute
    /// holds, and the status of each condition of the rules that conclude it.</item>
    /// <item><paramref name="compareGroup"/> (an exclusive class): stored values of the group that a
    /// winning value overrides.</item>
    /// <item>Rules on the Thought, even when they yield no current attribute.</item>
    /// </list>
    /// Query results are values, not stored link identities: the temporary links GetAttributes makes are
    /// never used as graph IDs. The graph shows stored facts.
    /// </summary>
    /// <param name="label">The Thought.</param>
    /// <param name="explainType">With <paramref name="explainTarget"/>: the link type of an attribute to explain.</param>
    /// <param name="explainTarget">With <paramref name="explainType"/>: the target of an attribute to explain.</param>
    /// <param name="compareGroup">An exclusive class (such as a location): also list the stored values of it that a winning value overrides.</param>
    [ProducesResponseType<AttributesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    internal static IResult GetAttributes(string? label, string? explainTarget, string? explainType, string? compareGroup,
        Sandbox sandbox)
    {
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            if (string.IsNullOrWhiteSpace(label)) return Results.BadRequest(new ApiError("Choose a Thought."));
            var thought = uks.Labeled(label.Trim());
            if (thought is null) return Results.NotFound(new ApiError("That Thought was not found."));
            var evaluated = uks.GetAttributes(thought);
            AttributeExplanation? explanation = null;
            if (explainTarget is not null && explainType is not null)
            {
                var target = uks.Labeled(explainTarget);
                var type = uks.Labeled(explainType);
                var passed = uks.Why().ToHashSet(ReferenceEqualityComparer.Instance);
                var failed = uks.WhyNot().ToHashSet(ReferenceEqualityComparer.Instance);
                // A rule is stored with a possibility subtype of the type (is.? under is), hence
                // HasAncestor here; what it concludes, and a plain assertion, have the type itself
                // (holds and asserted below).
                var clauses = thought.LinksTo.Where(link => target is not null && type is not null &&
                        link.To == target && link.LinkType?.HasAncestor(type) == true)
                    .SelectMany(link => link.LinksTo)
                    .Where(link => IsConditionalType(link.LinkType)).ToArray();
                // The conditions: the premises of the rules, split at each AND.
                var leaves = new HashSet<Link>(ReferenceEqualityComparer.Instance);
                var visited = new HashSet<Link>(ReferenceEqualityComparer.Instance);
                var pending = new Queue<Link>(clauses.Select(link => link.To).OfType<Link>());
                while (pending.TryDequeue(out var premise))
                {
                    if (!visited.Add(premise)) continue;
                    if (premise.LinkType?.HasProperty("isConjunction") == true)
                    {
                        if (premise.From is Link left) pending.Enqueue(left);
                        if (premise.To is Link right) pending.Enqueue(right);
                    }
                    else leaves.Add(premise);
                }
                explanation = new AttributeExplanation(
                    Holds: target is not null && type is not null && evaluated.Any(link => link.To == target && link.LinkType == type),
                    Asserted: target is not null && type is not null && thought.LinksTo.Any(link =>
                        link.To == target && link.LinkType == type && !link.LinksTo.Any(clause => IsConditionalType(clause.LinkType))),
                    HasRule: clauses.Length > 0,
                    Conditions: leaves.Select(premise => new RuleCondition(StatementInputParser.Format(premise),
                        passed.Contains(premise) ? "True" : failed.Contains(premise) ? "False" : "Not evaluated")).ToArray());
            }
            // The optional comparison is for display. Only evaluated attributes
            // establish facts and satisfy conditions.
            var group = compareGroup is null ? null : uks.Labeled(compareGroup);
            var displayed = new HashSet<Link>(ReferenceEqualityComparer.Instance);
            var attributes = evaluated.Where(link => link.LinkType is not null && link.To is not null)
                .Select(link => AttributeSnapshot(thought, link, displayed)).ToArray();
            var suppressed = Array.Empty<AttributeRow>();
            if (group?.HasProperty("isExclusive") == true)
            {
                var winners = evaluated.Where(link => link.To?.HasAncestor(group) == true).ToArray();
                suppressed = thought.LinksTo.Where(link =>
                        link.To?.HasAncestor(group) == true && link.LinkType is not null &&
                        !link.LinksTo.Any(clause => IsConditionalType(clause.LinkType)) &&
                        winners.Any(winner => winner.LinkType == link.LinkType) &&
                        !winners.Any(winner => winner.LinkType == link.LinkType && winner.To == link.To))
                    .Select(link => AttributeSnapshot(thought, link, displayed)).ToArray();
            }
            // Keep the rule and its premises visible even when it yields no current attribute.
            var rules = thought.LinksTo.Where(link => !displayed.Contains(link) && link.LinkType is not null &&
                    link.To is not null && link.LinksTo.Any(clause => IsConditionalType(clause.LinkType)))
                .Select(link => AttributeSnapshot(thought, link, displayed, conditionalRule: true)).ToArray();
            return Results.Ok(new AttributesResponse(thought.Label, GraphSnapshot.Id(thought), explanation, suppressed, attributes, rules));
        }
    }

    /// <summary>
    /// Thoughts under <paramref name="root"/> ranked by how well they match the attributes given as
    /// repeated <c>types</c>/<c>targets</c> pairs (1 to 16), at most 100.
    /// </summary>
    /// <param name="root">Search among the Thoughts under this one.</param>
    /// <param name="types">The attributes' link types, paired in order with <paramref name="targets"/>; repeat for each attribute.</param>
    /// <param name="targets">The attributes' targets, paired in order with <paramref name="types"/>.</param>
    [ProducesResponseType<CandidatesResponse>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(400)]
    internal static IResult FindCandidates(string? root, string[] types, string[] targets, Sandbox sandbox)
    {
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            if (types.Length == 0 || types.Length > 16 || types.Length != targets.Length)
                return Results.BadRequest(new ApiError("Choose between one and sixteen attributes."));
            var scope = string.IsNullOrWhiteSpace(root) ? null : uks.Labeled(root.Trim());
            if (scope is null) return Results.NotFound(new ApiError("Choose an existing search root."));
            var pairs = new List<(Thought Type, Thought Target)>();
            for (int index = 0; index < types.Length; index++)
            {
                var type = uks.Labeled(types[index]);
                var target = uks.Labeled(targets[index]);
                // An offered attribute may not have been asserted yet (e.g. three legs
                // before adding Tripper's exception). It contributes no matches or weight.
                if (type is null || target is null) continue;
                pairs.Add((type, target));
            }
            // An unlabeled temporary Thought supplies the existing desktop search
            // API's pattern. Always detach it, including on query failure.
            var pattern = new Thought(uks);
            // A wildcard source stands for any Thought, so candidates' exceptions conflict with it.
            pattern.AddProperty("isWildcard");
            try
            {
                // Match ModuleUKSQueryDlg.CreateTheQueryThought's default query-link weight.
                foreach (var pair in pairs.Distinct()) pattern.AddLink(pair.Type, pair.Target)!.Weight = .9f;
                var candidates = uks.SearchByAttributes(pattern, scope).Where(item => item.conf > 0).Take(100).ToArray();
                return Results.Ok(new CandidatesResponse(scope.Label, candidates.Select(item =>
                {
                    var effective = uks.GetAttributes(item.t);
                    // total counts every attribute the user chose, including ones not asserted yet,
                    // so the page shows "1/2 match" rather than hiding the unknown one.
                    return new Candidate(GraphSnapshot.Id(item.t), item.t.Label, item.conf,
                        pairs.Count(pair => effective.Any(link => link.LinkType?.HasAncestor(pair.Type) == true && link.To == pair.Target)),
                        types.Length, effective.Where(link => pairs.Any(pair =>
                            link.LinkType?.HasAncestor(pair.Type) == true && link.To == pair.Target))
                            .Select(link => AttributeSnapshot(item.t, link)).ToArray());
                }).ToArray()));
            }
            finally { pattern.Delete(); }
        }
    }

    private static bool IsConditionalType(Thought? type) => type?.HasProperty("isConditional") == true;

    /// <summary>
    /// An attribute and the UKS's evidence for it: the inheritable links from the source up to the
    /// Thought that stores it, then the stored link (for a rule, the rule itself).
    /// </summary>
    /// <param name="displayed">Collects the stored links shown, so they aren't listed again; when given, details are included.</param>
    /// <param name="conditionalRule">The attribute is a rule whose conditions aren't known to hold.</param>
    private static AttributeRow AttributeSnapshot(Thought source, Link result,
        HashSet<Link>? displayed = null, bool conditionalRule = false)
    {
        var evidence = conditionalRule ? new List<Link> { result } : source.Store.GetEvidence(result);
        var stored = evidence.LastOrDefault();
        var inheritedFrom = evidence.Count > 1 ? stored!.From : null;
        string? conditionalStatus = conditionalRule ? "Indeterminate"
            : displayed is not null && result.LinksTo.Any(clause => IsConditionalType(clause.LinkType)) ? "True" : null;
        if (displayed is not null && stored is not null) displayed.Add(stored);
        return new AttributeRow(source.Label, result.LinkType?.Label, result.To?.Label,
            inheritedFrom?.Label, evidence.Count > 0 ? evidence.Count - 1 : 0, result.Weight,
            conditionalRule, conditionalStatus,
            displayed is not null && stored is not null
                ? AttributeDetails(stored, new HashSet<Link>(ReferenceEqualityComparer.Instance))
                : Array.Empty<AttributeDetail>(),
            evidence.Select(GraphSnapshot.Id).ToArray(),
            evidence.SelectMany(edge => new[] { edge.From!, edge.To! }).Distinct().Select(GraphSnapshot.Id).ToArray());
    }

    /// <summary>The links whose source is <paramref name="parent"/>, recursively (a link can itself have links), at most 16 deep.</summary>
    private static AttributeDetail[] AttributeDetails(Link parent, HashSet<Link> path)
    {
        if (path.Count >= 16 || !path.Add(parent)) return Array.Empty<AttributeDetail>();
        var details = parent.LinksTo
            .Where(child => child.LinkType is not null && child.To is not null && !path.Contains(child))
            .Select(child => new AttributeDetail(StatementInputParser.Format(child.LinkType),
                StatementInputParser.Format(child.To), AttributeDetails(child, path))).ToArray();
        path.Remove(parent);
        return details;
    }
}
