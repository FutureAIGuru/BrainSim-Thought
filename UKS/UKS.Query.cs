/*
 * Brain Simulator Thought
 *
 * Copyright (c) 2026 Charles Simon
 *
 * This file is part of Brain Simulator Thought and is licensed under
 * the MIT License. You may use, copy, modify, merge, publish, distribute,
 * sublicense, and/or sell copies of this software under the terms of
 * the MIT License.
 *
 * See the LICENSE file in the project root for full license information.
 */

namespace UKS;

// THE PREVIOUS QUERY, kept for comparison with the crawl (UKS.Query.Crawl.cs), which replaces it; every member
// is named ...Old and internal. To be deleted once the crawl is settled.
// Queries: everything known about a Thought. GetAttributesOld gathers a Thought's own links and those it
// inherits through is-a, lets a more specific link override a conflicting inherited one, and counts a
// rule (a link with IF conditions) only while its conditions hold. WhyOld/WhyNotOld and GetEvidenceOld explain
// a result; FindLinksOld matches a pattern.
public partial class UKS
{
    /// <summary>
    /// Everything known about a Thought: its own links, those it inherits through is-a, and those a
    /// transitive relationship carries along a chain (Spot is bigger than Rover and Rover than Fido, so Spot
    /// is bigger than Fido; Mary has 2 hands and a hand has 5 fingers, so Mary has 10 fingers), strongest first.
    /// A more specific link overrides an inherited one it conflicts with (<see cref="LinksAreExclusive"/>),
    /// and a rule (a link with IF conditions) counts only while its conditions hold; <see cref="Why"/> and
    /// <see cref="WhyNot"/> then tell which conditions held and failed.
    /// </summary>
    /// <param name="source">The Thought, or its label; an unknown label gives an empty list.</param>
    /// <param name="filter">
    /// Optional: keep only results whose type and target descend from (or are) the filter's
    /// <see cref="Link.LinkType"/> and <see cref="Link.To"/>, where those are set.
    /// </param>
    /// <param name="maxResults">The most results to return; 0 for all.</param>
    /// <returns>
    /// The links, each with the Thought as its source. An inherited result is a new, unstored link;
    /// <see cref="GetEvidence"/> gives the stored links behind it.
    /// </returns>
    internal IReadOnlyList<Link> GetAttributesOld(ThoughtRef source, Link? filter = null, int maxResults = 0)
    {
        Thought? thought = source.Find(this);
        if (conditionalQueryDepth == 0)
        {
            failedConditions.Clear();
            succeededConditions.Clear();
        }
        conditionalQueryDepth++;
        try
        {
            List<Link> result2 = new();
            if (thought is null) return result2;

            List<Thought> sources = new() { thought };
            var querySources = sources.ToList();
            var result1 = BuildSearchListOld(sources);
            result2 = GetAllLinksInternalOld(result1, out var foundIn);

            // An unsupported local rule must not suppress an otherwise valid fact/default.
            RemoveFalseConditionalsOld(result2);
            if (result2.Count < 200)  //the conflict-remover is really slow on large numbers
                RemoveConflictingResultsOld(result2, querySources, foundIn);
            // Filter after resolving conditions and conflicts; excluded exceptions must
            // still be able to suppress inherited defaults, and proven types are ordinary.
            if (filter is not null)
            {
                result2 = result2.Where(link =>
                    (filter.LinkType is null || link.LinkType?.HasAncestor(filter.LinkType) == true) &&
                    (filter.To is null || link.To?.HasAncestor(filter.To) == true)).ToList();
            }
            SortLinksOld(ref result2);
            // Apply max results limit if specified
            if (maxResults > 0 && result2.Count > maxResults)
                result2 = result2.Take(maxResults).ToList();
            return result2;
        }
        finally
        {
            conditionalQueryDepth--;
        }
    }

    /// <summary>The rule conditions that held in the most recent <see cref="GetAttributes"/>.</summary>
    internal IReadOnlyList<Link> WhyOld()
    {
        return succeededConditions;
    }

    /// <summary>The rule conditions that failed in the most recent <see cref="GetAttributes"/>.</summary>
    internal IReadOnlyList<Link> WhyNotOld()
    {
        return failedConditions;
    }

    /// <summary>
    /// The stored links that produce an attribute returned by <see cref="GetAttributes"/>: the
    /// links the query followed (is-a, or a transitive relationship's chain) from the attribute's source
    /// to the Thought that stores it, nearest first, then the stored link itself. For Fido's inherited fur:
    /// [Fido→is-a→dog], [dog→is-a→animal], [animal→has→fur]. A stored link alone means the attribute
    /// is stated on the source itself. A rule's conditions are the IF links on the stored link.
    /// </summary>
    /// <returns>The evidence, or an empty list if no stored link produces the attribute (a count the
    /// query computed, for example).</returns>
    internal IReadOnlyList<Link> GetEvidenceOld(Link attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        // An entailed result: the known link's evidence, then the rules (UKS.Entailment.cs).
        List<Link> evidence = new();
        if (attribute.From is not Thought source) return evidence;
        Thought? inheritable = Labeled("inheritable");
        Thought? isTransitive = Labeled("isTransitive");
        // Nearest first, as the query looks: the first Thought storing the attribute is where it came from.
        // A Thought a transitive chain reached produces only the chain's relationship (Via), as in the query.
        var reachedBy = new Dictionary<Thought, Link?>(ReferenceEqualityComparer.Instance) { [source] = null };
        var pending = new Queue<(Thought Thought, int Hops, Thought? Via)>();
        pending.Enqueue((source, 0, null));
        while (pending.TryDequeue(out var entry))
        {
            if (entry.Thought.LinksTo.FirstOrDefault(link =>
                (entry.Via is null || link.LinkType?.HasAncestor(entry.Via) == true) && ProducesOld(link, attribute)) is Link stored)
            {
                for (Thought t = entry.Thought; reachedBy[t] is Link step; t = step.From!)
                    evidence.Insert(0, step);
                evidence.Add(stored);
                return evidence;
            }
            if (entry.Hops >= MaxInheritanceHopsOld) continue;
            foreach (Link link in entry.Thought.LinksTo)
            {
                if (link.LinkType is not Thought linkType || link.To is not Thought next || reachedBy.ContainsKey(next) ||
                    !FollowsInQueryOld(linkType, entry.Via, inheritable, isTransitive, out Thought? via)) continue;
                reachedBy[next] = link;
                pending.Enqueue((next, entry.Hops + 1, via));
            }
        }
        return evidence;
    }

    // True if a stored link produces the query result: the same type and target, or a rule's
    // possibility (is.?) that the query returned with the ordinary type; a rule's conditions must match.
    private bool ProducesOld(Link stored, Link result)
    {
        if (ReferenceEquals(stored, result)) return true;
        if (!ReferenceEquals(stored.To, result.To) || stored.LinkType is not Thought storedType) return false;
        if (!ReferenceEquals(storedType, result.LinkType) &&
            !ReferenceEquals(GetAssertionLinkTypeOld(storedType), result.LinkType)) return false;
        List<Link> conditions = stored.LinksTo.Where(link => IsConditionalLinkType(link.LinkType)).ToList();
        List<Link> copied = result.LinksTo.Where(link => IsConditionalLinkType(link.LinkType)).ToList();
        return conditions.Count == copied.Count && copied.All(copy => conditions.Any(condition =>
            ReferenceEquals(condition.LinkType, copy.LinkType) && ReferenceEquals(condition.To, copy.To)));
    }

    /// <summary>
    /// Finds the links matching a pattern link, where a null or wildcard part matches anything. With a
    /// source, inherited links are included (<see cref="GetAttributes"/>) and the type matches its
    /// descendants; otherwise the stored links to the target, or of the type, are searched.
    /// </summary>
    /// <param name="l">The pattern. A filterBy link on it keeps only targets that descend from its target.</param>
    /// <returns>New, unstored links describing the matches; empty if all three parts are open.</returns>
    internal IReadOnlyList<Link> FindLinksOld(Link l)
    {
        List<Link> results = new List<Link>();
        Thought? from = l.From?.HasProperty("isWildcard") is true ? null : l.From;
        Thought? linkType = l.LinkType?.HasProperty("isWildcard") is true ? null : l.LinkType;
        Thought? to = l.To?.HasProperty("isWildcard") is true ? null : l.To;
        Thought? filterTarget = l.HasLink("filterBy")?.To;
        Link? filter = filterTarget is null ? null : new Link(this) { To = filterTarget };
        if (from is null && to is null && linkType is null) return results;

        // hack to handle is-a searches
        if (linkType is not null && linkType == IsAType && from is not null)
        {
            foreach (Thought child in from.Parents)
            {
                if (filterTarget is not null && !child.HasAncestor(filterTarget)) continue;
                results.Add(new Link(this) { From = from, LinkType = linkType, To = child });
            }
            return results;
        }
        // If from is specified, start there for efficiency (most constrained search)
        if (from is not null)
        {
            var attribs = GetAttributesOld(from, filter);
            foreach (Link link in attribs)
            {
                if ((linkType is null || link.LinkType?.HasAncestor(linkType) == true) &&
                    (to is null || link.To == to))
                {
                    results.Add(new Link(this)
                    {
                        From = from,
                        LinkType = link.LinkType,
                        To = link.To,
                        Weight = link.Weight,
                    });
                }
            }
        }
        // If from is null but to is specified, search backwards from to
        else if (to is not null)
        {
            foreach (Link link in to.LinksFrom)
            {
                if (linkType is null || link.LinkType == linkType)
                {
                    results.Add(link);
                }
            }
        }
        return results;
    }

    private void SortLinksOld(ref List<Link> result2)
    {
        result2 = result2.OrderByDescending(x => x.Weight).ToList();
    }

    // Temporary activation of one Thought reached during a query.
    private class ThoughtWithQueryParamsOld
    {
        public Thought thought = null!;
        public int hopCount;
        public int haveCount = 1;
        public float weight;
        public Thought? querySource;
        // The relationship the chain that reached this Thought carries (has, greaterThan), or null if it
        // was reached only through inheritable links (is-a): then everything about it counts.
        public Thought? via;
        public override string ToString() =>
            thought.Label + "  : " + hopCount + " : " + weight + "  Count: " + haveCount + (via is null ? "" : "  via " + via.Label);
    }

    // How far up inheritable links (is-a chains, etc.) a query and its evidence look.
    private const int MaxInheritanceHopsOld = 8;

    // BFS from the query sources, up to MaxInheritanceHopsOld. An inheritable link (is-a) passes on everything
    // known about its target; a transitive one (has, greaterThan) passes on only its own relationship: Mary has
    // a hand and a hand has fingers, so Mary has fingers, but the hand's color is not Mary's. Each entry keeps
    // the relationship its chain carries (via) and the counts multiplied along it (haveCount: has.2 hand,
    // has.5 finger gives 10 fingers, CountedLinkOld).
    private List<ThoughtWithQueryParamsOld> BuildSearchListOld(List<Thought> q)
    {
        List<ThoughtWithQueryParamsOld> thoughtsToExamine = new();
        Thought? inheritable = Labeled("inheritable");
        Thought? isTransitive = Labeled("isTransitive");

        foreach (Thought t in q)
        {
            if (t is null || thoughtsToExamine.Any(x => x.thought == t)) continue;
            thoughtsToExamine.Add(new ThoughtWithQueryParamsOld
            {
                thought = t,
                hopCount = 0,
                weight = 1,
                querySource = t
            });
        }

        for (int i = 0; i < thoughtsToExamine.Count; i++)
        {
            ThoughtWithQueryParamsOld entry = thoughtsToExamine[i];
            int nextHop = entry.hopCount + 1;
            if (nextHop > MaxInheritanceHopsOld) continue;

            foreach (Link r in entry.thought.LinksTo)
            {
                if (r.LinkType is not Thought linkType || r.To is null ||
                    !FollowsInQueryOld(linkType, entry.via, inheritable, isTransitive, out Thought? via)) continue;
                // The same Thought reached carrying the same relationship is one entry (the nearest).
                if (thoughtsToExamine.FirstOrDefault(x => x.thought == r.To && x.via == via) is ThoughtWithQueryParamsOld known)
                {
                    if (nextHop < known.hopCount)
                        known.hopCount = nextHop;
                    continue;
                }
                thoughtsToExamine.Add(new ThoughtWithQueryParamsOld
                {
                    thought = r.To,
                    hopCount = nextHop,
                    weight = entry.weight * r.Weight,
                    querySource = entry.querySource ?? entry.thought,
                    haveCount = entry.haveCount * GetCountOld(linkType),
                    via = via,
                });
            }
        }
        return thoughtsToExamine;
    }

    // Whether a query goes on along a link of this type from a Thought its chain reached carrying via
    // (null: reached only through inheritable links), and what the next Thought's chain carries. An
    // inheritable type (is-a) keeps via; a transitive one starts a chain of its own relationship
    // (CarriedRelationshipOld), or continues the chain it is part of; any other type is not followed.
    private bool FollowsInQueryOld(Thought linkType, Thought? via, Thought? inheritable, Thought? isTransitive, out Thought? nextVia)
    {
        nextVia = via;
        if (inheritable is not null && linkType.HasProperty(inheritable)) return true;
        if (isTransitive is null || !linkType.HasProperty(isTransitive)) return false;
        nextVia = via ?? CarriedRelationshipOld(linkType);
        return linkType.HasAncestor(nextVia);
    }

    // The relationship a transitive chain carries: the link's type without its count (has.2 is has), so a
    // chain goes on through any count of it, or a more specific type of it.
    private static Thought CarriedRelationshipOld(Thought linkType) =>
        linkType.Parents.Any(parent => parent.HasAncestor("number"))
            ? linkType.Parents.FirstOrDefault(parent => !parent.HasAncestor("number")) ?? linkType
            : linkType;

    // Every link reachable from the query sources, as new result Links. foundIn records where
    // each result was found, which decides conflicts (the nearer wins).
    private List<Link> GetAllLinksInternalOld(List<ThoughtWithQueryParamsOld> thoughtsToExamine,
        out Dictionary<Link, ThoughtWithQueryParamsOld> foundIn)
    {
        List<Link> result = new();
        foundIn = new(ReferenceEqualityComparer.Instance);
        for (int i = 0; i < thoughtsToExamine.Count; i++)
        {
            ThoughtWithQueryParamsOld entry = thoughtsToExamine[i];
            Thought t = entry.thought;
            if (t is null) continue; //safety
            int haveCount = entry.haveCount;
            Thought querySource = entry.querySource ?? t;
            foreach (Link r in t.LinksTo)
            {
                if (r.LinkType == IsAType) continue;
                // A Thought a transitive chain reached gives only the chain's relationship.
                if (entry.via is not null && r.LinkType?.HasAncestor(entry.via) != true) continue;
                bool conditional = HasConditions(r);
                // A possible link supplies no evidence unless a conditional
                // supports it as a conclusion. Premises cannot assert their own truth.
                if (r.LinkType?.HasProperty("isPossible") == true && !conditional) continue;
                //only add the new link to the list if it is not already in the list
                bool ignoreSource = thoughtsToExamine[i].hopCount > 1;
                Link? existing = result.FirstOrDefault(x => LinksAreEqual(x, r, ignoreSource));
                bool existingConditional = existing is not null && HasConditions(existing);
                if (existing is not null && !conditional && !existingConditional) continue;

                if (r.From is null || r.LinkType is null || r.To is null) continue;
                // Counted along a chain (Mary has.2 hand, a hand has.5 finger): the count multiplied.
                if (haveCount > 1)
                {
                    if (CountedLinkOld(r, querySource, haveCount, entry.weight) is not Link counted) continue;
                    result.Add(counted);
                    foundIn[counted] = entry;
                    continue;
                }
                Link r1 = new Link(querySource, r.LinkType, r.To)
                {
                    Weight = r.Weight * entry.weight,
                };
                foreach (Link r3 in r.LinksTo.Where(x => x.LinkType != IsAType))
                {
                    if (r3.LinkType is not null)
                        r1.LinksToWriteable.Add(new Link(this) { From = r1, LinkType = r3.LinkType, To = r3.To });
                }
                result.Add(r1);
                foundIn[r1] = entry;
            }
        }
        return result;
    }

    // A link found along a counted transitive chain, as the query source's with the counts multiplied: Mary
    // has.2 hand and a hand has.5 finger, so Mary has.10 finger. The type is the link's relationship without
    // its count (CarriedRelationshipOld) specialized by the product (has.10), found or made. Null if it can't be made.
    private Link? CountedLinkOld(Link r, Thought querySource, int haveCount, float weight)
    {
        if (r.LinkType is not Thought linkType || r.To is null) return null;
        Thought? newCountType = GetOrAddThought((GetCountOld(linkType) * haveCount).ToString(), "number");
        if (newCountType is null) return null;
        Thought rootThought = CarriedRelationshipOld(linkType);
        Thought? bestMatch = linkType;
        List<Thought> missingAttributes = new();
        Thought? newLinkType = SubclassExists(rootThought, new List<Thought> { newCountType }, ref bestMatch, ref missingAttributes)
            ?? CreateSubclass(rootThought, new List<Thought> { newCountType });
        if (newLinkType is null) return null;
        return new Link(querySource, newLinkType, r.To) { Weight = r.Weight * weight };
    }

    // Exception rule: the more specific (lower inheritance depth) wins over inherited defaults.
    // Tie-break: link From on a query source, then higher Weight.
    private void RemoveConflictingResultsOld(List<Link> result, List<Thought> querySources,
        Dictionary<Link, ThoughtWithQueryParamsOld> foundIn)
    {
        for (int i = 0; i < result.Count; i++)
        {
            Link r1 = result[i];

            //remove properties from the results list (they are internal)
            if (r1.LinkType == HasPropertyType && r1.LinkType is not null)
            {
                result.RemoveAt(i);
                i--;
                continue;
            }
            for (int j = i + 1; j < result.Count; j++)
            {
                Link r2 = result[j];
                bool duplicate = r1.LinkType == r2.LinkType && r1.To == r2.To;
                bool exclusive = LinksAreExclusive(r1, r2);
                if (!duplicate && !exclusive) continue;

                Link keep = PreferMoreSpecificLinkOld(r1, r2, querySources, foundIn);
                Link drop = keep == r1 ? r2 : r1;
                int dropIndex = drop == r1 ? i : j;
                result.RemoveAt(dropIndex);
                if (dropIndex == i)
                {
                    i--;
                    break;
                }
                j--;
            }
        }
    }

    private static Link PreferMoreSpecificLinkOld(Link r1, Link r2, List<Thought> querySources,
        Dictionary<Link, ThoughtWithQueryParamsOld> foundIn)
    {
        int depth1 = foundIn.TryGetValue(r1, out var entry1) ? entry1.hopCount : 0;
        int depth2 = foundIn.TryGetValue(r2, out var entry2) ? entry2.hopCount : 0;
        if (depth1 != depth2)
            return depth1 < depth2 ? r1 : r2;

        bool r1OnSource = r1.From is Thought from1 && querySources.Contains(from1);
        bool r2OnSource = r2.From is Thought from2 && querySources.Contains(from2);
        if (r1OnSource != r2OnSource)
            return r1OnSource ? r1 : r2;

        return r1.Weight >= r2.Weight ? r1 : r2;
    }

    private void RemoveFalseConditionalsOld(List<Link> result)
    {
        for (int i = 0; i < result.Count; i++)
        {
            Link r1 = result[i];
            if (!HasConditions(r1)) continue;
            if (!ConditionsAreMetOld(r1))
            {
                failedConditions.Add(r1);
                result.RemoveAt(i);
                i--;
            }
            else
            {
                // A satisfied possibility is returned as an ordinary link;
                // this changes the query result, never the stored rule or its premise.
                if (r1.LinkType?.HasProperty("isPossible") == true)
                {
                    Thought? ordinaryType = GetAssertionLinkTypeOld(r1.LinkType);
                    if (ordinaryType is null)
                    {
                        failedConditions.Add(r1);
                        result.RemoveAt(i--);
                        continue;
                    }
                    r1.LinkType = ordinaryType;
                }
                succeededConditions.Add(r1);
                if (r1.LinkType is not null)
                    r1.LinkType = GetAssertionLinkTypeOld(r1.LinkType);
            }
        }
    }

    // A possibility's (TYPE.?) ordinary type; any other type is itself.
    private Thought GetAssertionLinkTypeOld(Thought linkType) =>
        linkType.HasProperty("isPossible") ? GetPlainLinkType(linkType) ?? linkType : linkType;

    private bool LinkHasAncestorOld(Link r, List<Thought> ancestors)
    {
        foreach (Thought ancestor in ancestors)
        {
            if (r.From?.HasAncestor(ancestor) == true) return true;
            if (r.LinkType?.HasAncestor(ancestor) == true) return true;
            if (r.To?.HasAncestor(ancestor) == true) return true;
        }
        return false;
    }

    int GetCountOld(Thought t)
    {
        int retVal = 1;
        foreach (Thought parent in t.Ancestors.Prepend(t))
            if (parent.HasAncestor("number") && int.TryParse(parent.Label, out int val))
                return val;
        return retVal;
    }

    bool ConditionsAreMetOld(Link r)
    {
        bool foundCondition = false;
        foreach (Link r1 in r.LinksTo)
        {
            if (!IsConditionalLinkType(r1.LinkType)) continue;
            foundCondition = true;
            if (r1.To is not Link condition || GetUnconditionalLinkOld(condition) is null)
                return false;
        }
        return foundCondition;
    }

    Link? GetUnconditionalLinkOld(Link? r)
    {
        if (r?.From is null || r.LinkType is null || r.To is null) return null;
        // Re-entering the same premise cannot supply independent support for a rule.
        if (!evaluatingConditions.Add(r)) return null;
        try
        {
            if (r.LinkType.HasProperty("isConjunction"))
            {
                // Evaluate both branches so explanations include every failed leaf.
                bool left = r.From is Link leftCondition && GetUnconditionalLinkOld(leftCondition) is not null;
                bool right = r.To is Link rightCondition && GetUnconditionalLinkOld(rightCondition) is not null;
                return left && right ? r : null;
            }
            Thought relationshipType = r.LinkType;
            if (relationshipType.HasProperty("isPossible"))
            {
                Thought? ordinaryType = GetAssertionLinkTypeOld(relationshipType);
                if (ordinaryType is null) return null;
                relationshipType = ordinaryType;
            }
            // Use the established inheritance/conflict pipeline, so local exceptions also
            // override inherited conditions. is.not is matched as an ordinary type identity.
            Link? evidence = GetAttributesOld(r.From).FirstOrDefault(candidate =>
                ReferenceEquals(candidate.LinkType, relationshipType) && ReferenceEquals(candidate.To, r.To));
            if (evidence is null)
            {
                if (!failedConditions.Contains(r)) failedConditions.Add(r);
            }
            else if (!succeededConditions.Contains(r)) succeededConditions.Add(r);
            return evidence;
        }
        finally
        {
            evaluatingConditions.Remove(r);
        }
    }
}
