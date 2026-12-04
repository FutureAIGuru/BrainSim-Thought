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

// Searching by attributes: which known Thought most resembles a given one, judged by the links they
// share (a recognizer's question: what is this thing I see?).
public partial class UKS
{
    /// <summary>
    /// Finds the Thoughts that most resemble <paramref name="target"/> by its links, e.g. an observed
    /// object compared with known ones.
    /// </summary>
    /// <remarks>
    /// A Thought holding a matching link scores its weight times the query link's; each is-a hop down
    /// multiplies that by the link's weight and <see cref="InheritanceDecay"/>, so a class ranks above
    /// what inherits from it. A candidate with a link exclusive with the query (has.NOT fur, has.3 leg
    /// for has.4 leg) loses <see cref="ConflictPenalty"/>; below 0 it and its descendants are dropped.
    /// </remarks>
    /// <param name="target">
    /// The links of this (often unstored) Thought are the attributes to match. Give a search pattern
    /// the property isWildcard: it then stands for any Thought, so <see cref="LinksAreExclusive"/>
    /// compares it with every candidate (otherwise unrelated sources never conflict on counts).
    /// Its hasProperty links are not attributes to match.
    /// </param>
    /// <param name="root">Only descendants of this Thought are candidates; an unknown label finds none.</param>
    /// <returns>The candidates with a confidence, best first (a conflicting one may be below 0).</returns>
    public IReadOnlyList<(Thought t, float conf)> SearchByAttributes(Thought target, ThoughtRef root)
    {
        List<(Thought t, float conf)> retVal = new();
        Thought? scope = root.Require(this);
        if (scope is null || target.LinksTo.Count == 0) return retVal;
        //initialize the search queues
        List<Thought> thoughtsToSearch = new();
        List<Thought> alreadySearched = new();
        Dictionary<Thought, float> searchCandidates = new();
        //Nothing changes the UKS during a search, so these answers are computed once per Thought.
        //(They are asked for every link visited, and each answer walks the ancestors.)
        Dictionary<Thought, bool> inheritableLinkTypes = new(ReferenceEqualityComparer.Instance);
        Dictionary<Thought, bool> underRoot = new(ReferenceEqualityComparer.Instance);
        bool IsInheritable(Thought? linkType)
        {
            if (linkType is null) return false;
            if (!inheritableLinkTypes.TryGetValue(linkType, out bool value))
                inheritableLinkTypes[linkType] = value = linkType.HasProperty("inheritable");
            return value;
        }
        bool IsUnderRoot(Thought t)
        {
            if (!underRoot.TryGetValue(t, out bool value))
                underRoot[t] = value = t.HasAncestor(scope);
            return value;
        }

        //seed the search queue with the given parameters.
        foreach (Link r in target.LinksTo)
        {
            if (r.LinkType == HasPropertyType) continue; // e.g. the pattern's own isWildcard
            if (r.To is SeqElement s)
            {
                var x = FlattenSequence(s);  //if this is a sequence fragment, try to get the whole sequence
                if (r.LinkType is null) continue;

                // Keep only stored sequences referred to through the same link type.
                var y = FindSequencesByActivation(x, Labeled("ExactSequenceSearch"))
                    .Where(result => result.seqNode.LinksFrom.Any(link => link.LinkType == r.LinkType))
                    .ToList();

                foreach (var z in y)
                {
                    foreach (var w in z.seqNode.LinksFrom.Where(x => x.From != target))
                    {
                        if (w.From is null) continue;
                        var existing = thoughtsToSearch.FirstOrDefault(x => x == w.From);
                        if (r.LinkType is not null &&
                            (w.LinkType == r.LinkType || w.LinkType?.HasAncestor(r.LinkType) == true) &&
                            existing is null)
                        {
                            thoughtsToSearch.Add(w.From);
                            if (!searchCandidates.ContainsKey(w.From))
                                searchCandidates[w.From] = 0; //initialize a new dictionary entry if needed
                            searchCandidates[w.From] += w.Weight * r.Weight * z.confidence;
                        }
                        else if (existing is not null)
                        {
                            searchCandidates[w.From] += w.Weight * r.Weight * z.confidence;
                        }
                    }
                }
            }
            if (r.To is null) continue;
            foreach (Link r1 in r.To.LinksFrom)
            {
                if (r1.From == target || r1.From is null || r.LinkType is null) continue;
                // A match has the query's type or a subtype of it, but not one that excludes it:
                // has.NOT is under has, yet [robot-dog->has.NOT->fur] is an exception, not a match.
                if (r1.LinkType != r.LinkType && r1.LinkType?.HasAncestor(r.LinkType) != true) continue;
                if (!IsUnderRoot(r1.From) || LinksAreExclusive(r1, r)) continue;
                if (!thoughtsToSearch.Contains(r1.From)) thoughtsToSearch.Add(r1.From);
                searchCandidates[r1.From] = searchCandidates.GetValueOrDefault(r1.From) + r1.Weight * r.Weight;
            }
        }

        int inheritedValueCount = 0;
        //fan out from these seeds following all "inheritable" reverse connections.
        while (thoughtsToSearch.Count > 0)
        {
            var t = thoughtsToSearch[0];
            thoughtsToSearch.RemoveAt(0);
            alreadySearched.Add(t);
            foreach (Link r in t.LinksFrom)
            {
                if (!IsInheritable(r.LinkType)) continue;
                if (r.From == target || r.From is null) continue;
                AddToQueues(t, r.From);
                inheritedValueCount++;
                // TODO: also follow isSimilarTo (and transitive) links.
            }
        }

        if (inheritedValueCount > 0)
        {
            foreach (var key in searchCandidates.ToList())
            {
                if (!ThoughtsHaveConflictingLink(key.Key, target)) continue;
                searchCandidates[key.Key] = searchCandidates[key.Key] - ConflictPenalty;
            }
            if (searchCandidates.Count == 0)
                return retVal;
            // An exception passes down: drop what descends from a candidate that conflicts (below 0).
            foreach (Thought t in searchCandidates.Keys.ToList())
                if (t.Ancestors.Any(ancestor => searchCandidates.TryGetValue(ancestor, out float score) && score < 0))
                    searchCandidates.Remove(t);

        }

        //create the output list
        var ordered = searchCandidates.OrderByDescending(kv => kv.Value);
        foreach (var kv in ordered)
            retVal.Add((kv.Key, kv.Value));

        return retVal;

        bool AddToQueues(Thought tPrev, Thought tNew)
        {
            if (!IsUnderRoot(tNew)) return false;
            if (!searchCandidates.ContainsKey(tNew))
                searchCandidates[tNew] = 0; //initialize a new dictionary entry if needed
            searchCandidates[tNew] += searchCandidates[tPrev] * GetLinkWeight(tNew, tPrev) * InheritanceDecay;
            if (alreadySearched.FirstOrDefault(x => x == tNew) is not null) return false;
            if (thoughtsToSearch.FirstOrDefault(x => x == tNew) is not null) return false;
            thoughtsToSearch.Add(tNew);
            return true;
        }
    }

    // Each is-a hop from the Thought holding a matching link multiplies its score by this, so a
    // class outranks what merely inherits from it (an inherited attribute can be overridden).
    private const float InheritanceDecay = 0.9f;

    // Subtracted from a candidate with a link exclusive with the query. Larger than one matched
    // attribute (query weight × link weight ≤ 1), so a candidate matching only through the
    // overridden attribute drops below 0, while one also matching other attributes stays.
    private const float ConflictPenalty = 1.0f;

    // The weight of the first link between two Thoughts, or 0 if there is none.
    private static float GetLinkWeight(Thought t1, Thought t2)
    {
        foreach (var r in t1.LinksTo)
            if (r.To == t2) return r.Weight;
        foreach (var r in t1.LinksFrom)
            if (r.To == t2) return r.Weight;
        return 0;
    }

    private bool ThoughtsHaveConflictingLink(Thought source, Thought target)
    {
        foreach (Link r1 in source.LinksTo)
            foreach (Link r2 in target.LinksTo)
                if (r2.LinkType != HasPropertyType && LinksAreExclusive(r1, r2))
                    return true;
        return false;
    }
}
