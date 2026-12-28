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

using System.Runtime.CompilerServices;

namespace UKS;

// Queries (2026-12-22): everything known about a Thought, found by crawling the UKS outward from it. An
// activation queue takes the Thoughts reached nearest first (then strongest); each link of each is decided
// when it is met: whether it leads on (an inheritable link, or a transitive one in its chain), whether its
// rule's conditions hold, whether a nearer result already overrides it (a duplicate, or exclusive with it),
// and whether the filter keeps it. Rules shaped as chains ([x R y][y S z] ⇒ [x S z]) are the crawl's paths:
// inheritance (is-a passes on everything) and transitivity (isTransitive passes on only its own relationship).
// Rules shaped [x R y] ⇒ [x S y] (entailment, UKS.Entailment.cs) act on a link where it is met, on demand: only
// when the query asks for a type (its filter) that the link's type doesn't answer but entails.
// A link may have no target ([fido→reads.can]: Fido can read); it is a result like any other, and a question
// with no target is answered by it or by a link of the type with any target (reading a book is reading).
// Why/WhyNot and GetEvidence explain a result; FindLinks matches a pattern.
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
    public IReadOnlyList<Link> GetAttributes(ThoughtRef source, Link? filter = null, int maxResults = 0) =>
        Query(source.Find(this), filter, maxResults, exactly: false);

    /// <summary>
    /// The query behind <see cref="GetAttributes"/>. With <paramref name="exactly"/> (a yes/no question), the
    /// filter's type and target must be the result's own, not ancestors of them, and an entailed result counts
    /// only if no result has the type itself.
    /// </summary>
    internal List<Link> Query(Thought? thought, Link? filter, int maxResults, bool exactly)
    {
        if (conditionalQueryDepth == 0)
        {
            failedConditions.Clear();
            succeededConditions.Clear();
        }
        conditionalQueryDepth++;
        try
        {
            if (thought is null) return new List<Link>();
            List<Link> results = Crawl(thought, filter, exactly).OrderByDescending(link => link.Weight).ToList();
            if (maxResults > 0 && results.Count > maxResults) results = results.Take(maxResults).ToList();
            return results;
        }
        finally
        {
            conditionalQueryDepth--;
        }
    }

    /// <summary>The rule conditions that held in the most recent <see cref="GetAttributes"/>.</summary>
    public IReadOnlyList<Link> Why() => succeededConditions;

    /// <summary>The rule conditions that failed in the most recent <see cref="GetAttributes"/>.</summary>
    public IReadOnlyList<Link> WhyNot() => failedConditions;

    // The conditions of the most recent query, to answer "Why?" or "Why not?".
    private readonly List<Link> failedConditions = new();
    private readonly List<Link> succeededConditions = new();
    private int conditionalQueryDepth = 0;
    private readonly HashSet<Link> evaluatingConditions = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// The stored links that produce an attribute returned by <see cref="GetAttributes"/>: the
    /// links the query followed (is-a, or a transitive relationship's chain) from the attribute's source
    /// to the Thought that stores it, nearest first, then the stored link itself. For Fido's inherited fur:
    /// [Fido→is-a→dog], [dog→is-a→animal], [animal→has→fur]. A stored link alone means the attribute
    /// is stated on the source itself. A rule's conditions are the IF links on the stored link.
    /// </summary>
    /// <returns>The evidence, or an empty list if no stored link produces the attribute (a count the
    /// query computed, for example).</returns>
    public IReadOnlyList<Link> GetEvidence(Link attribute)
    {
        ArgumentNullException.ThrowIfNull(attribute);
        // A result of a query: the path the crawl recorded for it (an entailed one: then the rules used).
        if (recordedEvidence.TryGetValue(attribute, out List<Link>? recorded)) return recorded.ToList();
        if (attribute.From is not Thought source) return new List<Link>();
        // Any other link: crawled for the way a query would come to it, nearest first, without evaluating
        // rules or deciding conflicts (and without touching what Why and WhyNot report).
        List<Link> evidence = new();
        Crawl(source, null, false, (stored, reached) =>
        {
            if (!Produces(stored, attribute)) return false;
            evidence = PathTo(reached, stored);
            return true;
        });
        return evidence;
    }

    /// <summary>
    /// Finds the links matching a pattern link, where a null or wildcard part matches anything. With a
    /// source, inherited links are included (<see cref="GetAttributes"/>) and the type matches its
    /// descendants; otherwise the stored links to the target, or of the type, are searched.
    /// </summary>
    /// <param name="l">The pattern. A filterBy link on it keeps only targets that descend from its target. With a
    /// source and a type, a link whose type entails the type (UKS.Entailment.cs) matches as the entailed link.</param>
    /// <returns>New, unstored links describing the matches; empty if all three parts are open.</returns>
    public IReadOnlyList<Link> FindLinks(Link l)
    {
        List<Link> results = new List<Link>();
        Thought? from = l.From?.HasProperty("isWildcard") is true ? null : l.From;
        Thought? linkType = l.LinkType?.HasProperty("isWildcard") is true ? null : l.LinkType;
        Thought? to = l.To?.HasProperty("isWildcard") is true ? null : l.To;
        Thought? filterTarget = l.HasLink("filterBy")?.To;
        Link? filter = filterTarget is null && linkType is null ? null : new Link(this) { LinkType = linkType, To = filterTarget };
        if (from is null && to is null && linkType is null) return results;
        // A compound source or target is matched part by part (UKS.Compound.cs).
        if (linkType is not null && (from is Link || to is Link)) return FindCompound(from, linkType, to, filterTarget, exactly: false);

        // An is-a search lists the source's parents (is-a links are paths, not query results).
        if (linkType is not null && linkType == IsAType && from is not null)
        {
            foreach (Thought parent in from.Parents)
            {
                if (filterTarget is not null && !parent.HasAncestor(filterTarget)) continue;
                results.Add(new Link(this) { From = from, LinkType = linkType, To = parent });
            }
            return results;
        }
        // If from is specified, start there for efficiency (most constrained search)
        if (from is not null)
        {
            // The type is the query's filter: the crawl keeps a type under it, or entails it.
            foreach (Link link in GetAttributes(from, filter))
            {
                if (to is null || link.To == to)
                {
                    Link match = new Link(this) { From = from, LinkType = link.LinkType, To = link.To, Weight = link.Weight };
                    // The copy has the same evidence as the result it copies.
                    if (recordedEvidence.TryGetValue(link, out List<Link>? path)) recordedEvidence.AddOrUpdate(match, path);
                    results.Add(match);
                }
            }
        }
        // If from is null but to is specified, search backwards from to
        else if (to is not null)
        {
            EntailmentContext? entailment = linkType is null ? null : new(EntailmentRules());
            foreach (Link link in to.LinksFrom)
            {
                if (linkType is null || link.LinkType == linkType)
                    results.Add(link);
                // A link whose type entails the one asked, as the entailed link ("Who can eat dogfood?").
                else if (entailment is not null && link.LinkType is Thought type && link.From is Thought source &&
                    EntailedType(type, linkType, entailment) is var (entailedType, rules) &&
                    !results.Any(found => found.From == source && found.LinkType == entailedType))
                {
                    Link entailed = new(source, entailedType, to) { Weight = link.Weight };
                    recordedEvidence.AddOrUpdate(entailed, GetEvidence(link).DefaultIfEmpty(link).Concat(rules).ToList());
                    results.Add(entailed);
                }
            }
        }
        // Only the type is known ("Who barks?"): search from the type. An is-a search with both ends open would
        // list every class membership there is.
        else if (linkType is not null && linkType != IsAType)
            results.AddRange(FindLinksOfType(linkType, filterTarget));
        return results;
    }

    // The stored links of a type, whatever their source and target, then those whose type entails it, as the
    // entailed link ("Who can bark?" from barks). Patterns (a wildcard source) are not facts.
    private List<Link> FindLinksOfType(Thought linkType, Thought? filterTarget)
    {
        List<Link> results = new();
        bool Matches(Link link) => link.From is Thought source && !source.HasProperty("isWildcard") &&
            (filterTarget is null || link.To?.HasAncestor(filterTarget) == true);

        foreach (Link link in linkType.LinksAsType)
            if (Matches(link)) results.Add(link);

        // A type that entails this one shares a part with it or with a descendant of one (chases for Action.can).
        HashSet<Thought> candidates = new(ReferenceEqualityComparer.Instance);
        foreach (Thought part in PartsOf(linkType) ?? [linkType])
        {
            candidates.Add(part);
            candidates.UnionWith(part.Descendants);
        }
        candidates.Remove(linkType);

        EntailmentContext entailment = new(EntailmentRules());
        foreach (Thought type in candidates)
        {
            IReadOnlyList<Link> links = type.LinksAsType;
            if (links.Count == 0 || EntailedType(type, linkType, entailment) is not var (entailedType, rules)) continue;
            foreach (Link link in links)
            {
                if (!Matches(link) || results.Any(found => found.From == link.From && found.LinkType == entailedType && found.To == link.To)) continue;
                Link entailed = new(link.From, entailedType, link.To) { Weight = link.Weight };
                recordedEvidence.AddOrUpdate(entailed, GetEvidence(link).DefaultIfEmpty(link).Concat(rules).ToList());
                results.Add(entailed);
            }
        }
        return results;
    }

    // How far a query looks: steps along inheritable links and transitive chains.
    private const int MaxInheritanceHops = 8;

    // A Thought the crawl reached: in how many steps, how strongly (the weights along the way multiplied),
    // with what count (multiplied along a counted chain: has.2 hand, has.5 finger), carrying which relationship
    // (Via: the relationship of the transitive chain that reached it; null if it was reached only through
    // inheritable links, so everything about it counts), by which link, from which Thought (null at the source).
    private sealed record Reached(Thought Thought, int Hops, float Weight, int Count, Thought? Via, Link? By, Reached? From);

    // A result the crawl accepted: the link returned, where it was found, the stored link it came from,
    // whether the filter keeps it (one it doesn't still overrides what it conflicts with), and, if it doesn't
    // but the type asked follows from its own, the entailed link returned instead.
    private sealed record Accepted(Link Result, Reached Where, Link Stored, bool Kept, Link? Entailed = null);

    // What one crawl knows of entailment: the rules, and each type's entailed type answering the one asked
    // (with the rules used), worked out once per type.
    private sealed class EntailmentContext(List<EntailmentRule> rules)
    {
        public List<EntailmentRule> Rules { get; } = rules;
        public Dictionary<Thought, (Thought Type, List<Link> Rules)?> Answering { get; } = new(ReferenceEqualityComparer.Instance);
    }

    // The path behind each result a query returned (GetEvidence), kept only as long as the result is.
    private readonly ConditionalWeakTable<Link, List<Link>> recordedEvidence = new();

    /// <summary>
    /// The crawl. Thoughts are taken from the activation queue a distance at a time, nearest first, and at
    /// one distance strongest first; each link of each is decided when it is met (DecideLink). With
    /// <paramref name="lookingFor"/>, the crawl only walks: each stored link it could take a result from is
    /// offered, before rules or conflicts, until one is accepted (GetEvidence).
    /// </summary>
    private List<Link> Crawl(Thought source, Link? filter, bool exactly, Func<Link, Reached, bool>? lookingFor = null)
    {
        EntailmentContext? entailment = filter?.LinkType is null || lookingFor is not null ? null : new(EntailmentRules());
        Thought? inheritable = Labeled("inheritable");
        Thought? isTransitive = Labeled("isTransitive");
        var accepted = new List<Accepted>();
        var seen = new HashSet<(Thought, Thought?)> { (source, null) };
        List<Reached> distance = new() { new Reached(source, 0, 1, 1, null, null, null) };
        while (distance.Count > 0)
        {
            var next = new List<Reached>();
            foreach (Reached reached in distance.OrderByDescending(entry => entry.Weight))
            {
                foreach (Link link in reached.Thought.LinksTo)
                {
                    if (link.LinkType is not Thought linkType) continue;
                    Thought? target = link.To;
                    // A link that leads on puts its target in the queue for the next distance.
                    if (target is not null && reached.Hops < MaxInheritanceHops &&
                        FollowsInQuery(linkType, reached.Via, inheritable, isTransitive, out Thought? via) &&
                        seen.Add((target, via)))
                        next.Add(new Reached(target, reached.Hops + 1, reached.Weight * link.Weight,
                            reached.Count * GetCount(linkType), via, link, reached));
                    if (!MayGiveResult(link, linkType, reached)) continue;
                    if (lookingFor is not null)
                    {
                        if (lookingFor(link, reached)) return new List<Link>();
                        continue;
                    }
                    DecideLink(link, linkType, target, reached, source, filter, exactly, entailment, accepted);
                }
            }
            distance = next;
        }
        foreach (Accepted result in accepted.Where(result => result.Kept && result.Where.Count <= 1))
            recordedEvidence.AddOrUpdate(result.Result, PathTo(result.Where, result.Stored));
        List<Link> results = accepted.Where(result => result.Kept).Select(result => result.Result).ToList();
        // Entailed results: one per type and target, none that a result already says, and, for a yes/no
        // question, only if no result has the type asked.
        if (exactly && results.Count > 0) return results;
        foreach (Link entailed in accepted.Select(result => result.Entailed).OfType<Link>())
            if (!results.Any(result => ReferenceEquals(result.LinkType, entailed.LinkType) && ReferenceEquals(result.To, entailed.To)))
                results.Add(entailed);
        return results;
    }

    // Whether a link of a Thought the crawl reached can be a result at all: is-a links are paths, not
    // results; a Thought a transitive chain reached gives only the chain's relationship; properties are
    // internal; a possibility (TYPE.?) gives nothing unless a rule concludes it.
    private bool MayGiveResult(Link link, Thought linkType, Reached reached) =>
        linkType != IsAType && linkType != HasPropertyType &&
        (reached.Via is null || linkType.HasAncestor(reached.Via)) &&
        (!linkType.HasProperty("isPossible") || HasConditions(link));

    /// <summary>
    /// Decides one link where the crawl meets it: the result it gives (the source's, counted along a counted
    /// chain); a rule's conditions, now (a rule that fails gives nothing, a possibility that holds becomes its
    /// ordinary type); then the results already accepted, all nearer or as near: a duplicate or a link
    /// exclusive with one of them is dropped, unless at the same distance it is the stronger, which then
    /// replaces it; finally the filter, which only decides whether it is returned.
    /// </summary>
    private void DecideLink(Link stored, Thought linkType, Thought? target, Reached reached, Thought source,
        Link? filter, bool exactly, EntailmentContext? entailment, List<Accepted> accepted)
    {
        Link? result;
        if (reached.Count > 1) result = CountedLink(stored, source, reached.Count, reached.Weight);
        else
        {
            result = new Link(source, linkType, target) { Weight = stored.Weight * reached.Weight };
            // A rule found on a class ([[dog→is.?→green]→IF→[dog→located.?→outside]]) holds of a member with the member
            // in the class's place in its conditions: asked of fido, [fido→located→outside].
            bool inherited = stored.From is Thought ruleSource && !ReferenceEquals(ruleSource, source) && stored.From is not Link;
            foreach (Link condition in stored.LinksTo.Where(condition => condition.LinkType != IsAType))
                if (condition.LinkType is not null)
                    result.LinksToWriteable.Add(new Link(this) { From = result, LinkType = condition.LinkType,
                        To = inherited && IsConditionalLinkType(condition.LinkType) && condition.To is Link clause
                            ? MemberCondition(clause, stored.From!, source) : condition.To });
        }
        if (result?.LinkType is null) return;

        if (HasConditions(result))
        {
            if (!ConditionsAreMet(result))
            {
                failedConditions.Add(result);
                return;
            }
            // A satisfied possibility is returned as an ordinary link; the stored rule is unchanged.
            result.LinkType = GetAssertionLinkType(result.LinkType);
            succeededConditions.Add(result);
        }

        // A result is not overridden by one it follows from: Fido in the doghouse and the doghouse in the yard
        // put Fido in the yard too, though a location is exclusive. A transitive chain reached it through
        // that link, so the two don't compete.
        List<Accepted> conflicts = accepted.Where(earlier =>
            ReferenceEquals(earlier.Result.LinkType, result.LinkType) && ReferenceEquals(earlier.Result.To, result.To) ||
            LinksAreExclusive(earlier.Result, result) && !IsOnPath(earlier.Stored, reached)).ToList();
        if (conflicts.Any(earlier => earlier.Where.Hops < reached.Hops || earlier.Result.Weight >= result.Weight)) return;
        foreach (Accepted beaten in conflicts) accepted.Remove(beaten);

        bool targetFits = filter?.To is null ||
            (exactly ? ReferenceEquals(result.To, filter.To) : result.To?.HasAncestor(filter.To) == true);
        bool typeFits = filter?.LinkType is null ||
            (exactly ? ReferenceEquals(result.LinkType, filter.LinkType) : result.LinkType.HasAncestor(filter.LinkType));
        Link? entailed = null;
        if (targetFits && !typeFits && entailment is not null && EntailedType(result.LinkType, filter!.LinkType!, entailment) is var (type, rules))
        {
            entailed = new Link(source, type, result.To) { Weight = result.Weight };
            recordedEvidence.AddOrUpdate(entailed, PathTo(reached, stored).Concat(rules).ToList());
        }
        accepted.Add(new Accepted(result, reached, stored, targetFits && typeFits, entailed));
    }

    // The first type a type entails that answers the type asked (chases answers Action.can as chases.can),
    // found or made, with the rules used; null if none.
    private (Thought Type, List<Link> Rules)? EntailedType(Thought type, Thought asked, EntailmentContext entailment)
    {
        if (entailment.Answering.TryGetValue(type, out var known)) return known;
        (Thought, List<Link>)? found = null;
        if (entailment.Rules.Count > 0 && PartsOf(asked) is List<Thought> askedParts)
        {
            // The type itself, part by part: was.chases is a kind of was.Action ("What did Fido do?").
            if (PartsOf(type) is { Count: > 1 } own && Answers(own, askedParts)) found = (type, []);
            else foreach (var (parts, used) in Entailments(type, entailment.Rules))
            {
                if (!Answers(parts, askedParts)) continue;
                string label = TypeLabel(parts);
                if ((Labeled(label) ?? GetOrAddThought(label)) is Thought entailedType) found = (entailedType, used);
                break;
            }
        }
        entailment.Answering[type] = found;
        return found;
    }

    // Whether a stored link is one the query followed to reach a Thought.
    private static bool IsOnPath(Link stored, Reached reached)
    {
        for (Reached? step = reached; step?.By is Link by; step = step.From)
            if (ReferenceEquals(by, stored)) return true;
        return false;
    }

    // The links a query followed to a Thought it reached, from the source outward, then the stored link.
    private static List<Link> PathTo(Reached reached, Link stored)
    {
        var path = new List<Link> { stored };
        for (Reached? step = reached; step?.By is Link by; step = step.From)
            path.Insert(0, by);
        return path;
    }

    // Whether a query goes on along a link of this type from a Thought its chain reached carrying via
    // (null: reached only through inheritable links), and what the next Thought's chain carries. An
    // inheritable type (is-a) keeps via; a transitive one starts a chain of its own relationship
    // (CarriedRelationship), or continues the chain it is part of; any other type is not followed.
    private bool FollowsInQuery(Thought linkType, Thought? via, Thought? inheritable, Thought? isTransitive, out Thought? nextVia)
    {
        nextVia = via;
        if (inheritable is not null && linkType.HasProperty(inheritable)) return true;
        if (isTransitive is null || !linkType.HasProperty(isTransitive)) return false;
        nextVia = via ?? CarriedRelationship(linkType);
        return linkType.HasAncestor(nextVia);
    }

    // The relationship a transitive chain carries: the link's type without its count (has.2 is has), so a
    // chain goes on through any count of it, or a more specific type of it.
    private static Thought CarriedRelationship(Thought linkType) =>
        linkType.Parents.Any(parent => parent.HasAncestor("number"))
            ? linkType.Parents.FirstOrDefault(parent => !parent.HasAncestor("number")) ?? linkType
            : linkType;

    // A link found along a counted transitive chain, as the query source's with the counts multiplied: Mary
    // has.2 hand and a hand has.5 finger, so Mary has.10 finger. The type is the link's relationship without
    // its count (CarriedRelationship) specialized by the product (has.10), found or made. Null if it can't be made.
    private Link? CountedLink(Link r, Thought querySource, int haveCount, float weight)
    {
        if (r.LinkType is not Thought linkType || r.To is null) return null;
        Thought? newCountType = GetOrAddThought((GetCount(linkType) * haveCount).ToString(), "number");
        if (newCountType is null) return null;
        Thought rootThought = CarriedRelationship(linkType);
        Thought? bestMatch = linkType;
        List<Thought> missingAttributes = new();
        Thought? newLinkType = SubclassExists(rootThought, new List<Thought> { newCountType }, ref bestMatch, ref missingAttributes)
            ?? CreateSubclass(rootThought, new List<Thought> { newCountType });
        if (newLinkType is null) return null;
        return new Link(querySource, newLinkType, r.To) { Weight = r.Weight * weight };
    }

    // The count a type carries (has.4: 4), or 1.
    private int GetCount(Thought t)
    {
        foreach (Thought parent in t.Ancestors.Prepend(t))
            if (parent.HasAncestor("number") && int.TryParse(parent.Label, out int val))
                return val;
        return 1;
    }

    // True if a stored link produces the query result: the same type and target, or a rule's
    // possibility (is.?) that the query returned with the ordinary type; a rule's conditions must match.
    private bool Produces(Link stored, Link result)
    {
        if (ReferenceEquals(stored, result)) return true;
        if (!ReferenceEquals(stored.To, result.To) || stored.LinkType is not Thought storedType) return false;
        if (!ReferenceEquals(storedType, result.LinkType) &&
            !ReferenceEquals(GetAssertionLinkType(storedType), result.LinkType)) return false;
        List<Link> conditions = stored.LinksTo.Where(link => IsConditionalLinkType(link.LinkType)).ToList();
        List<Link> copied = result.LinksTo.Where(link => IsConditionalLinkType(link.LinkType)).ToList();
        return conditions.Count == copied.Count && copied.All(copy => conditions.Any(condition =>
            ReferenceEquals(condition.LinkType, copy.LinkType) && ReferenceEquals(condition.To, copy.To)));
    }

    // A class rule's condition with a member in the class's place, made once per condition and member (so the guard against
    // re-entering a condition, which compares by identity, still holds).
    private readonly ConditionalWeakTable<Link, Dictionary<Thought, Link>> memberConditions = new();

    private Link MemberCondition(Link condition, Thought ruleSource, Thought member)
    {
        Dictionary<Thought, Link> byMember = memberConditions.GetOrCreateValue(condition);
        if (byMember.TryGetValue(member, out Link? made)) return made;
        Thought? Placed(Thought? part) => ReferenceEquals(part, ruleSource) ? member : part is Link nested ? MemberCondition(nested, ruleSource, member) : part;
        made = new Link(this) { From = Placed(condition.From), LinkType = condition.LinkType, To = Placed(condition.To) };
        byMember[member] = made;
        return made;
    }

    // True if every IF condition of a rule holds (and it has one).
    private bool ConditionsAreMet(Link rule)
    {
        bool foundCondition = false;
        foreach (Link link in rule.LinksTo)
        {
            if (!IsConditionalLinkType(link.LinkType)) continue;
            foundCondition = true;
            if (link.To is not Link condition || ConditionHolds(condition) is null)
                return false;
        }
        return foundCondition;
    }

    // The evidence that a condition holds (a conjunction: both of its parts), recorded for Why and WhyNot;
    // null if it doesn't. A condition is asked as a query of its own, so a specific link overrides an
    // inherited one there too.
    private Link? ConditionHolds(Link? condition)
    {
        if (condition?.From is null || condition.LinkType is null) return null;
        // Re-entering the same premise cannot supply independent support for a rule.
        if (!evaluatingConditions.Add(condition)) return null;
        try
        {
            if (condition.LinkType.HasProperty("isConjunction"))
            {
                // Both branches are evaluated so explanations include every failed leaf.
                bool left = condition.From is Link leftCondition && ConditionHolds(leftCondition) is not null;
                bool right = condition.To is Link rightCondition && ConditionHolds(rightCondition) is not null;
                return left && right ? condition : null;
            }
            Thought relationshipType = GetAssertionLinkType(condition.LinkType);
            // is.not is matched as an ordinary type identity. A condition with no target holds with any.
            Link? evidence = GetAttributes(condition.From).FirstOrDefault(candidate =>
                ReferenceEquals(candidate.LinkType, relationshipType) &&
                (condition.To is null || ReferenceEquals(candidate.To, condition.To)));
            if (evidence is null)
            {
                if (!failedConditions.Contains(condition)) failedConditions.Add(condition);
            }
            else if (!succeededConditions.Contains(condition)) succeededConditions.Add(condition);
            return evidence;
        }
        finally
        {
            evaluatingConditions.Remove(condition);
        }
    }

    // A possibility's (TYPE.?) ordinary type; any other type is itself.
    private Thought GetAssertionLinkType(Thought linkType) =>
        linkType.HasProperty("isPossible") ? GetPlainLinkType(linkType) ?? linkType : linkType;

    /// <summary>
    /// Determines whether a link type represents a conditional clause.
    /// </summary>
    /// <param name="linkType">Link type to inspect.</param>
    /// <returns>True when the link type inherits the isConditional property.</returns>
    internal static bool IsConditionalLinkType(Thought? linkType)
    {
        return linkType?.HasProperty("isConditional") == true;
    }

    // A link type joining statements, not Thoughts: a condition (IF) or a conjunction (AND).
    internal static bool IsClauseLinkType(Thought? linkType) =>
        IsConditionalLinkType(linkType) || linkType?.HasProperty("isConjunction") == true;

    // A rule: the link has conditions (IF links) attached.
    internal static bool HasConditions(Link link) => link.LinksTo.Any(condition => IsConditionalLinkType(condition.LinkType));
}
