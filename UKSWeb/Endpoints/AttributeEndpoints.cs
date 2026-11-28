// Querying the UKS: a Thought's effective attributes (with inheritance, exceptions and rules) and
// the evidence for each, and searching for Thoughts by attributes.
namespace UKSWeb;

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
    internal static IResult GetAttributes(string? label, string? explainTarget, string? explainType, string? compareGroup,
        HttpContext context, SandboxRegistry sandboxes)
    {
        var sandbox = sandboxes[(string)context.Items["session"]!];
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            if (string.IsNullOrWhiteSpace(label)) return Results.BadRequest(new { error = "Choose a Thought." });
            var thought = uks.Labeled(label.Trim());
            if (thought is null) return Results.NotFound(new { error = "That Thought was not found." });
            var evaluated = uks.GetAttributes(thought);
            object? explanation = null;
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
                explanation = new
                {
                    holds = target is not null && type is not null && evaluated.Any(link => link.To == target && link.LinkType == type),
                    asserted = target is not null && type is not null && thought.LinksTo.Any(link =>
                        link.To == target && link.LinkType == type && !link.LinksTo.Any(clause => IsConditionalType(clause.LinkType))),
                    hasRule = clauses.Length > 0,
                    conditions = leaves.Select(premise => new
                    {
                        relationship = StatementInputParser.Format(premise),
                        status = passed.Contains(premise) ? "True" : failed.Contains(premise) ? "False" : "Not evaluated"
                    }).ToArray()
                };
            }
            // The optional comparison is for display. Only evaluated attributes
            // establish facts and satisfy conditions.
            var group = compareGroup is null ? null : uks.Labeled(compareGroup);
            var displayed = new HashSet<Link>(ReferenceEqualityComparer.Instance);
            var attributes = evaluated.Where(link => link.LinkType is not null && link.To is not null)
                .Select(link => AttributeSnapshot(thought, link, displayed)).ToArray();
            var suppressed = Array.Empty<object>();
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
            return Results.Ok(new { label = thought.Label, id = GraphSnapshot.Id(thought), explanation, suppressed, attributes, rules });
        }
    }

    /// <summary>
    /// Thoughts under <paramref name="root"/> ranked by how well they match the attributes given as
    /// repeated <c>types</c>/<c>targets</c> pairs (1 to 16), at most 100.
    /// </summary>
    internal static IResult FindCandidates(string? root, HttpContext context, SandboxRegistry sandboxes)
    {
        var sandbox = sandboxes[(string)context.Items["session"]!];
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            var types = context.Request.Query["types"];
            var targets = context.Request.Query["targets"];
            if (types.Count == 0 || types.Count > 16 || types.Count != targets.Count)
                return Results.BadRequest(new { error = "Choose between one and sixteen attributes." });
            var scope = string.IsNullOrWhiteSpace(root) ? null : uks.Labeled(root.Trim());
            if (scope is null) return Results.NotFound(new { error = "Choose an existing search root." });
            var pairs = new List<(Thought Type, Thought Target)>();
            for (int index = 0; index < types.Count; index++)
            {
                var type = uks.Labeled(types[index] ?? "");
                var target = uks.Labeled(targets[index] ?? "");
                // An offered attribute may not have been asserted yet (e.g. three legs
                // before adding Tripper's exception). It contributes no matches or weight.
                if (type is null || target is null) continue;
                pairs.Add((type, target));
            }
            // An unlabeled temporary Thought supplies the existing desktop search
            // API's pattern. Always detach it, including on query failure.
            var pattern = new Thought(uks);
            try
            {
                // Match ModuleUKSQueryDlg.CreateTheQueryThought's default query-link weight.
                foreach (var pair in pairs.Distinct()) pattern.AddLink(pair.Type, pair.Target)!.Weight = .9f;
                var candidates = uks.SearchByAttributes(pattern, scope).Where(item => item.conf > 0).Take(100).ToArray();
                return Results.Ok(new { root = scope.Label, candidates = candidates.Select(item =>
                {
                    var effective = uks.GetAttributes(item.t);
                    // total counts every attribute the user chose, including ones not asserted yet,
                    // so the page shows "1/2 match" rather than hiding the unknown one.
                    return new { id = GraphSnapshot.Id(item.t), label = item.t.Label, weight = item.conf,
                        matched = pairs.Count(pair => effective.Any(link => link.LinkType?.HasAncestor(pair.Type) == true && link.To == pair.Target)),
                        total = types.Count, attributes = effective.Where(link => pairs.Any(pair =>
                            link.LinkType?.HasAncestor(pair.Type) == true && link.To == pair.Target))
                            .Select(link => AttributeSnapshot(item.t, link)).ToArray() };
                }).ToArray() });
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
    private static object AttributeSnapshot(Thought source, Link result,
        HashSet<Link>? displayed = null, bool conditionalRule = false)
    {
        var evidence = conditionalRule ? new List<Link> { result } : source.Store.GetEvidence(result);
        var stored = evidence.LastOrDefault();
        var inheritedFrom = evidence.Count > 1 ? stored!.From : null;
        string? conditionalStatus = conditionalRule ? "Indeterminate"
            : displayed is not null && result.LinksTo.Any(clause => IsConditionalType(clause.LinkType)) ? "True" : null;
        if (displayed is not null && stored is not null) displayed.Add(stored);
        return new
        {
            source = source.Label, relationshipType = result.LinkType?.Label, target = result.To?.Label,
            inheritedFrom = inheritedFrom?.Label, depth = evidence.Count > 0 ? evidence.Count - 1 : 0, weight = result.Weight,
            conditionalRule, conditionalStatus,
            details = displayed is not null && stored is not null
                ? AttributeDetails(stored, new HashSet<Link>(ReferenceEqualityComparer.Instance))
                : Array.Empty<object>(),
            evidenceLinkIds = evidence.Select(GraphSnapshot.Id).ToArray(),
            evidenceThoughtIds = evidence.SelectMany(edge => new[] { edge.From!, edge.To! }).Distinct().Select(GraphSnapshot.Id).ToArray()
        };
    }

    /// <summary>The links whose source is <paramref name="parent"/>, recursively (a link can itself have links), at most 16 deep.</summary>
    private static object[] AttributeDetails(Link parent, HashSet<Link> path)
    {
        if (path.Count >= 16 || !path.Add(parent)) return Array.Empty<object>();
        var details = parent.LinksTo
            .Where(child => child.LinkType is not null && child.To is not null && !path.Contains(child))
            .Select(child => new
            {
                relationshipType = StatementInputParser.Format(child.LinkType),
                target = StatementInputParser.Format(child.To),
                details = AttributeDetails(child, path)
            }).ToArray();
        path.Remove(parent);
        return details;
    }
}
