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

namespace UKS.Agents;

/// <summary>
/// Agents that find what sequences have in common: a change many pairs of sequences show (dog, dogs) bubbles
/// up to their class as a template, and a population of sequences yields templates (fixed elements and class
/// wildcards). An agent uses only
/// the public UKS API.
/// </summary>
public static class SequenceAgents
{
    /// <summary>
    /// Discovers templates directly from an unclassified population of sequence
    /// owners. Wildcard fillers become ordinary classes, while complete sequence
    /// owners are retained as evidence links on the learned templates.
    /// </summary>
    public static IReadOnlyList<Thought> DiscoverSequenceTemplates(this UKS store,
        IEnumerable<Link> observations,
        Thought templateRoot,
        Thought fillerClassRoot,
        int minMembers = 4,
        int minFixedElements = 2,
        string templateLabel = "template*",
        string classLabel = "class*")
    {
        ArgumentNullException.ThrowIfNull(observations);
        ArgumentNullException.ThrowIfNull(templateRoot);
        ArgumentNullException.ThrowIfNull(fillerClassRoot);
        if (minMembers < 2) throw new ArgumentOutOfRangeException(nameof(minMembers));
        if (minFixedElements < 1) throw new ArgumentOutOfRangeException(nameof(minFixedElements));

        // Do not mix observations which describe different kinds of sequences,
        // such as Phrase hasWords and Word spelled sequences.
        List<(Thought linkType, List<Link> observations, List<Link> allObservations)> relationshipGroups = observations
            .Where(observation => observation is not null && observation.LinkType is not null)
            .GroupBy(observation => observation.LinkType!)
            .Select(group =>
            {
                List<Link> all = group
                    .GroupBy(observation => observation.From!)
                    .Select(ownerGroup => ownerGroup.First())
                    .ToList();
                List<Link> distinct = all
                    .GroupBy(observation => SequenceObservationSignature(store, observation), SameElements.Instance)
                    .Select(contentGroup => contentGroup.First())
                    .ToList();
                return (group.Key, distinct, all);
            })
            .Where(group => group.Item2.Count >= minMembers)
            .ToList();

        List<Thought> results = new();
        foreach (var relationshipGroup in relationshipGroups)
        {
            // Pairs propose structures without changing the UKS. Only separated
            // singleton gaps are currently allowed into learned templates.
            Dictionary<IReadOnlyList<object?>, CommonSequencePattern> proposals = new(SameElements.Instance);
            List<Link> groupObservations = relationshipGroup.observations;
            for (int first = 0; first < groupObservations.Count - 1; first++)
            {
                for (int second = first + 1; second < groupObservations.Count; second++)
                {
                    CommonSequencePattern? proposal = store.FindCommonSequence(
                        new[] { groupObservations[first], groupObservations[second] },
                        minFixedElements);
                    if (proposal is null || proposal.Elements.Count < 2 ||
                        !IsLearnableTemplatePattern(proposal)) continue;
                    proposals.TryAdd(CommonSequenceSignature(proposal), proposal);
                }
            }

            List<(HashSet<Thought> owners, CommonSequencePattern pattern)> consolidated = new();
            foreach (CommonSequencePattern proposal in proposals.Values)
            {
                // Expand each proposal to every matching observation, then
                // generalize again until the evidence population stops growing.
                List<Link> matches = groupObservations
                    .Where(observation => store.SequenceMatchesPattern(proposal, observation))
                    .ToList();
                CommonSequencePattern generalized;
                while (true)
                {
                    generalized = store.FindCommonSequence(matches, minFixedElements)!;
                    if (!IsLearnableTemplatePattern(generalized)) break;
                    List<Link> expanded = groupObservations
                        .Where(observation => store.SequenceMatchesPattern(generalized, observation))
                        .ToList();
                    HashSet<Thought> currentOwners = matches.Select(match => match.From!).ToHashSet();
                    HashSet<Thought> expandedOwners = expanded.Select(match => match.From!).ToHashSet();
                    if (expandedOwners.SetEquals(currentOwners)) break;
                    matches = expanded;
                }

                if (!IsLearnableTemplatePattern(generalized)) continue;

                HashSet<Thought> owners = matches.Select(match => match.From!).ToHashSet();
                if (owners.Count < minMembers) continue;
                if (consolidated.Any(candidate => candidate.owners.SetEquals(owners))) continue;
                consolidated.Add((owners, generalized));
            }

            Thought evidenceType = store.GetOrAddThought("evidence", "LinkType")
                ?? throw new InvalidOperationException("The evidence link type could not be created.");
            foreach (var candidate in consolidated.OrderByDescending(candidate => candidate.owners.Count))
            {
                // Distinct phrase contents determine whether a pattern is
                // significant. Every occurrence is retained as evidence.
                List<Link> members = relationshipGroup.allObservations
                    .Where(observation => store.SequenceMatchesPattern(candidate.pattern, observation))
                    .ToList();

                // Each wildcard position gets a class containing the individual
                // Thoughts observed in that position.
                List<Thought> description = MaterializeClassSequence(store,
                    candidate.pattern, members, fillerClassRoot, classLabel);
                if (description.Count < 2) continue;

                // The wildcard sequence belongs to a template. The complete
                // Phrase/Word owners are evidence, never children of it.
                Thought? existingTemplate = templateRoot.Children.FirstOrDefault(existing =>
                    store.GetSequenceLinks(existing).Any(link =>
                        link.LinkType == relationshipGroup.linkType &&
                        store.FlattenSequence(link.To).SequenceEqual(description)));
                Thought learnedTemplate = existingTemplate ?? store.GetOrAddThought(templateLabel, templateRoot)
                    ?? throw new InvalidOperationException("The learned template could not be created.");
                if (!store.GetSequenceLinks(learnedTemplate).Any(link =>
                    link.LinkType == relationshipGroup.linkType &&
                    store.FlattenSequence(link.To).SequenceEqual(description)))
                    store.AddSequenceAndLink(learnedTemplate, relationshipGroup.linkType, description);

                foreach (Link member in members)
                    store.AddStatement(learnedTemplate, evidenceType, member.From!);
                learnedTemplate.Weight = Math.Max(learnedTemplate.Weight, members.Count);
                if (!results.Contains(learnedTemplate)) results.Add(learnedTemplate);
            }
        }

        return results;
    }

    /// <summary>
    /// Bubbles a change between sequences up to a class. The examples are relationships between the class's
    /// members and other Thoughts, both described by a sequence of the same type: [w:dog→hasPlural→w:dogs], with
    /// [w:dog→spelled→^d o g] and [w:dogs→spelled→^d o g s]. Within an example, what the two sequences share
    /// becomes a wildcard and what they don't share stays ("d o g" is ??stem, "s" is left). Examples with the same
    /// remainder describe the same change; if enough of them do, it is written as a template, the examples'
    /// relationships with wildcards in place of what varies, and the class takes the relationship too:
    /// <code>
    /// [noun_hasPlural_from→spelled→^??stem]
    /// [noun_hasPlural_from→hasPlural→noun_hasPlural_to]
    /// [noun_hasPlural_to→spelled→^??stem s]
    /// [noun→hasPlural→noun_hasPlural_to]
    /// </code>
    /// The wildcard is one Thought in both sequences, so it stands for the same values in both. The examples are
    /// kept, and are the template's evidence.
    /// </summary>
    /// <param name="store">The UKS.</param>
    /// <param name="parent">The class whose members the examples are about.</param>
    /// <param name="examples">The relationships to compare; null for every one the class's descendants have.</param>
    /// <param name="minFraction">The share of a relationship's examples (two at least) that must show the same change.</param>
    /// <returns>The class's link for each template written or confirmed, weighted by the share of the examples showing it.</returns>
    public static IReadOnlyList<Link> BubbleSharedSequences(this UKS store,
        Thought parent,
        IEnumerable<Link>? examples = null,
        float minFraction = 0.6f)
    {
        ArgumentNullException.ThrowIfNull(parent);
        if (minFraction <= 0 || minFraction > 1) throw new ArgumentOutOfRangeException(nameof(minFraction));

        // The examples of each relationship, by the type of sequence that describes both ends. An example whose
        // ends share nothing (go, went) shows no change, but still counts against one.
        var groups = new Dictionary<(Thought linkType, Thought sequenceType), List<(Link example, SequenceChange? change)>>();
        foreach (Link example in (examples ?? parent.Descendants.SelectMany(member => member.LinksTo)).Distinct().ToList())
        {
            if (example.LinkType is null || example.From is null || example.To is null or SeqElement) continue;
            foreach (Link from in store.GetSequenceLinks(example.From))
                foreach (Link to in store.GetSequenceLinks(example.To))
                {
                    if (from.LinkType != to.LinkType) continue;
                    var key = (example.LinkType, from.LinkType!);
                    if (!groups.TryGetValue(key, out var group)) groups[key] = group = new();
                    group.Add((example, FindChange(store.FlattenSequence(from.To), store.FlattenSequence(to.To))));
                }
        }

        List<Link> written = new();
        foreach (var ((linkType, sequenceType), group) in groups)
        {
            // The examples showing each change; the one most of them show is the candidate.
            var alike = new Dictionary<IReadOnlyList<object?>, List<(Link example, SequenceChange change)>>(SameElements.Instance);
            foreach (var (example, change) in group)
            {
                if (change is null) continue;
                IReadOnlyList<object?> signature = change.Signature;
                if (!alike.TryGetValue(signature, out var same)) alike[signature] = same = new();
                same.Add((example, change));
            }
            List<(Link example, SequenceChange change)>? best = alike.Values.MaxBy(same => same.Count);
            if (best is null || best.Count < 2 || best.Count < group.Count * minFraction) continue;

            written.Add(WriteChange(store, parent, linkType, sequenceType, best[0].change,
                best.Select(entry => entry.example.From!), best.Count / (float)group.Count));
        }
        return written;
    }

    /// <summary>
    /// Applies a bubbled template (<see cref="BubbleSharedSequences"/>) to a sequence: a noun's hasPlural makes
    /// w u g into w u g s; backward, w u g s into w u g. The class's own template is used, else the one its nearest
    /// ancestor has. A Thought's own relationship (mouse, mice) is an exception the caller looks for first.
    /// </summary>
    /// <param name="store">The UKS.</param>
    /// <param name="linkType">The relationship (hasPlural).</param>
    /// <param name="kind">The class, or a member of it (noun, w:dog).</param>
    /// <param name="values">The sequence.</param>
    /// <param name="backward">True to go from the relationship's target to its source.</param>
    /// <returns>The other sequence, or null if there is no template or the sequence doesn't fit it.</returns>
    public static IReadOnlyList<Thought>? ApplyBubbledSequence(this UKS store, Thought linkType, Thought kind,
        IReadOnlyList<Thought> values, bool backward = false)
    {
        if (store.GetBubbledSequence(linkType, kind) is not Link template) return null;
        foreach (Link from in store.GetSequenceLinks(template.From!))
            foreach (Link to in store.GetSequenceLinks(template.To!))
            {
                if (from.LinkType != to.LinkType) continue;
                IReadOnlyList<Thought> given = store.FlattenSequence(backward ? to.To : from.To);
                IReadOnlyList<Thought> wanted = store.FlattenSequence(backward ? from.To : to.To);
                var bindings = new Dictionary<Thought, IReadOnlyList<Thought>>();
                if (!BindSequence(given, values, bindings)) continue;
                List<Thought> result = new();
                foreach (Thought element in wanted)
                    if (bindings.TryGetValue(element, out IReadOnlyList<Thought>? bound)) result.AddRange(bound);
                    else result.Add(element);
                return result;
            }
        return null;
    }

    /// <summary>
    /// The template a class has for a relationship, its own or its nearest ancestor's: the link between the
    /// template's two ends ([noun_hasPlural_from→hasPlural→noun_hasPlural_to]). Null if there is none.
    /// </summary>
    public static Link? GetBubbledSequence(this UKS store, Thought linkType, Thought kind)
    {
        if (store.Labeled(TemplateRootLabel) is not Thought root) return null;
        // Nearest first.
        var reached = new List<Thought> { kind };
        for (int next = 0; next < reached.Count; next++)
        {
            foreach (Link link in reached[next].LinksTo)
            {
                if (link.LinkType != linkType || link.To is null || !link.To.HasAncestor(root)) continue;
                foreach (Link template in link.To.LinksFrom)
                    if (template.LinkType == linkType && template.From?.HasAncestor(root) == true) return template;
            }
            foreach (Thought parent in reached[next].Parents)
                if (!reached.Contains(parent)) reached.Add(parent);
        }
        return null;
    }

    // The class of the Thoughts at the ends of bubbled templates. They stand for words but aren't words: kept
    // apart from the vocabulary, nothing that looks a word up finds them.
    private const string TemplateRootLabel = "sequenceTemplate";

    // What changes from one sequence to another: both, with null for each run of values they share.
    private sealed record SequenceChange(IReadOnlyList<Thought?> From, IReadOnlyList<Thought?> To)
    {
        // A Thought no sequence can hold keeps the two sides apart ("a|b" is not "|a b").
        private static readonly object Boundary = new();
        public IReadOnlyList<object?> Signature
        {
            get
            {
                var signature = new List<object?>(From);
                signature.Add(Boundary);
                signature.AddRange(To);
                return signature;
            }
        }
    }

    // Compares two sequences: d o g and d o g s share one run, and s is left. Null if they share nothing.
    private static SequenceChange? FindChange(IReadOnlyList<Thought> from, IReadOnlyList<Thought> to)
    {
        List<Thought> shared = LongestCommonSubsequence(from, to);
        if (shared.Count == 0) return null;
        List<Thought?> fromPattern = new(), toPattern = new();
        var fromRest = new Queue<Thought>(from);
        var toRest = new Queue<Thought>(to);
        bool inRun = false;
        foreach (Thought value in shared)
        {
            // What comes before the next shared value on either side ends the run.
            while (!ReferenceEquals(fromRest.Peek(), value)) { fromPattern.Add(fromRest.Dequeue()); inRun = false; }
            while (!ReferenceEquals(toRest.Peek(), value)) { toPattern.Add(toRest.Dequeue()); inRun = false; }
            fromRest.Dequeue();
            toRest.Dequeue();
            if (inRun) continue;
            fromPattern.Add(null);
            toPattern.Add(null);
            inRun = true;
        }
        fromPattern.AddRange(fromRest);
        toPattern.AddRange(toRest);
        return new SequenceChange(fromPattern, toPattern);
    }

    // Writes a change as a template of a class, or replaces or confirms the one it has.
    private static Link WriteChange(UKS store, Thought parent, Thought linkType, Thought sequenceType, SequenceChange change,
        IEnumerable<Thought> evidence, float weight)
    {
        Thought root = store.GetOrAddThought(TemplateRootLabel, "Abstract")!;
        Thought from = store.GetOrAddThought($"{parent.Label}_{linkType.Label}_from", root)!;
        Thought to = store.GetOrAddThought($"{parent.Label}_{linkType.Label}_to", root)!;
        SetSequence(from, change.From);
        SetSequence(to, change.To);
        from.AddLink(linkType, to);

        Thought evidenceType = store.GetOrAddThought("evidence", "LinkType")!;
        foreach (Link old in from.LinksTo.Where(link => link.LinkType == evidenceType).ToList()) from.RemoveLink(old);
        foreach (Thought member in evidence) from.AddLink(evidenceType, member);

        Link bubbled = parent.AddLink(linkType, to)!;
        bubbled.Weight = weight;
        return bubbled;

        // The runs shared are the same on both sides, in the same order, so each gets the same wildcard.
        void SetSequence(Thought owner, IReadOnlyList<Thought?> pattern)
        {
            List<Thought> values = new();
            string label = "??stem";
            foreach (Thought? value in pattern)
            {
                values.Add(value ?? store.CreateWildcard(label, [], "is+Wildcard"));
                if (value is null) label += "'"; // ??stem, then ??stem' (foot: f, t)
            }
            Link? existing = owner.LinksTo.FirstOrDefault(link => link.LinkType == sequenceType);
            if (existing is not null && store.FlattenSequence(existing.To).SequenceEqual(values)) return;
            store.AddSequenceAndLink(owner, sequenceType, values, allowCompression: false);
        }
    }

    // Matches values to a pattern whose wildcards each take one value or more, and says what each took. A
    // wildcard takes as much as the rest of the pattern leaves it.
    private static bool BindSequence(IReadOnlyList<Thought> pattern, IReadOnlyList<Thought> values,
        Dictionary<Thought, IReadOnlyList<Thought>> bindings)
    {
        if (pattern.Count == 0) return values.Count == 0;
        IReadOnlyList<Thought> restOfPattern = pattern.Skip(1).ToList();
        if (!UKS.IsWildcard(pattern[0]))
            return values.Count > 0 && ReferenceEquals(values[0], pattern[0]) &&
                BindSequence(restOfPattern, values.Skip(1).ToList(), bindings);
        for (int taken = values.Count; taken > 0; taken--)
        {
            if (!BindSequence(restOfPattern, values.Skip(taken).ToList(), bindings)) continue;
            bindings[pattern[0]] = values.Take(taken).ToList();
            return true;
        }
        return false;
    }

    /// <summary>
    /// Compares two equal-length sequences and writes their positional commonality as a learned template.
    /// Equal values remain fixed; each pair of unequal values becomes a learned class and a singleton wildcard.
    /// </summary>
    /// <returns>The existing or newly created template, or null when the sequences cannot form a useful template.</returns>
    public static Thought? CreateNewTemplate(this UKS store, SeqElement firstSequence, SeqElement secondSequence)
    {
        Thought? retVal = null;
        if (firstSequence is null || secondSequence is null) return retVal;

        SeqElement firstRoot = firstSequence.FRST ?? firstSequence;
        SeqElement secondRoot = secondSequence.FRST ?? secondSequence;
        SeqElement? firstElement = firstRoot;
        SeqElement? secondElement = secondRoot;
        int fixedCount = 0;
        int differenceCount = 0;
        //scan throught the two sequences and count the differences and similarities.
        //If there are no differences or no similarities, then we cannot create a useful template.
        while (firstElement is not null && secondElement is not null)
        {
            Thought? firstValue = store.GetElementValue(firstElement);
            Thought? secondValue = store.GetElementValue(secondElement);
            if (firstValue is null || secondValue is null) return retVal;

            if (firstValue == secondValue) fixedCount++;
            else differenceCount++;

            firstElement = firstElement.NXT;
            secondElement = secondElement.NXT;
        }

        // Unequal lengths need cardinality wildcards and alignment, which are deliberately outside this first comparator.
        if (firstElement is not null || secondElement is not null || fixedCount == 0 || differenceCount == 0)
            return retVal;

        //possible matching template, so create a new template and class root if they don't already exist.
        Thought? templateRoot = store.Labeled("LearnedTemplate");
        Thought? classRoot = store.Labeled("LearnedClass");
        if (templateRoot is null || classRoot is null) return retVal;

        List<Thought> templateValues = new();
        firstElement = firstRoot;
        secondElement = secondRoot;
        bool lastWasWildcard = false;
        while (firstElement is not null && secondElement is not null)
        {
            Thought firstValue = store.GetElementValue(firstElement)!; // checked non-null in the first pass
            Thought secondValue = store.GetElementValue(secondElement)!;
            if (firstValue == secondValue)
            {
                templateValues.Add(firstValue);
                lastWasWildcard = false;
            }
            else
            {
                if (lastWasWildcard) return null;
                List<Thought> members = new() { firstValue, secondValue };
                Thought fillerClass = store.GetOrCreateThoughtClass(classRoot, members, "class*");
                string wildcardLabel = "??" + fillerClass.Label;
                Thought? wildcard = store.Labeled(wildcardLabel);
                if (wildcard is null)
                    wildcard = store.CreateWildcard(wildcardLabel, new List<Thought> { fillerClass });
                templateValues.Add(wildcard);
                lastWasWildcard = true;
            }

            firstElement = firstElement.NXT;
            secondElement = secondElement.NXT;
        }
        retVal = store.GetOrAddThought("template*", templateRoot)!;
        store.AddSequenceAndLink(retVal, "hasWords", templateValues);
        return retVal;
    }

    /// <summary>
    /// Binds each wildcard of a template sequence to the value at the same place in an equal-length
    /// concrete sequence; a wildcard used twice must bind to the same value.
    /// </summary>
    /// <returns>The bindings, or null if the lengths differ or a repeated wildcard binds inconsistently.</returns>
    public static Dictionary<Thought, Thought>? GetSequenceBindings(this UKS store, SeqElement templateSequence, SeqElement concreteSequence)
    {
        Dictionary<Thought, Thought> bindings = new();

        IReadOnlyList<Thought> template = store.FlattenSequence(templateSequence);
        IReadOnlyList<Thought> concrete = store.FlattenSequence(concreteSequence);

        if (template.Count != concrete.Count)
            return null;

        for (int i = 0; i < template.Count; i++)
        {
            Thought t = template[i];
            Thought c = concrete[i];

            if (!t.HasProperty("isWildcard"))
                continue;

            // Repeated use of the same wildcard must bind consistently.
            if (bindings.TryGetValue(t, out Thought? previous))
            {
                if (previous != c)
                    return null;
            }
            else
            {
                bindings[t] = c;
            }
        }

        return bindings;
    }

    /// <summary>
    /// Gets the links by which an owner describes its sequences (phrase hasWords, word spelled, ...).
    /// A link's From is the owner, its LinkType the kind of sequence and its To the first element.
    /// </summary>
    public static IReadOnlyList<Link> GetSequenceLinks(this UKS store, Thought owner) => owner.LinksTo.Where(link => link.To is SeqElement).ToList();

    /// <summary>Gets the sequence links of each owner.</summary>
    public static IReadOnlyList<Link> GetSequenceLinks(this UKS store, IEnumerable<Thought> owners) => owners.SelectMany(owner => store.GetSequenceLinks(owner)).ToList();

    /// <summary>
    /// Finds an ordered description common to all supplied sequences.
    /// Exact shared Thoughts become fixed elements. Regions between them become
    /// wildcard gaps whose cardinality is inferred from the observed lengths.
    /// The method does not change the UKS.
    /// </summary>
    internal static CommonSequencePattern? FindCommonSequence(this UKS store,
        IEnumerable<Link> observations,
        int minFixedElements = 1)
    {
        ArgumentNullException.ThrowIfNull(observations);
        if (minFixedElements < 0) throw new ArgumentOutOfRangeException(nameof(minFixedElements));

        List<List<Thought>> sequences = observations
            .Where(observation => observation is not null)
            .Select(observation => store.FlattenSequence(observation.To).ToList())
            .Where(sequence => sequence.Count > 0)
            .ToList();
        if (sequences.Count == 0) return null;

        List<Thought> common = sequences[0];
        for (int i = 1; i < sequences.Count && common.Count > 0; i++)
            common = LongestCommonSubsequence(common, sequences[i]);

        if (common.Count < minFixedElements) return null;

        List<int[]> gapsByObservation = sequences
            .Select(sequence => GetGapLengths(sequence, common))
            .ToList();
        List<CommonSequenceElement> pattern = new();

        for (int gapIndex = 0; gapIndex <= common.Count; gapIndex++)
        {
            AppendInferredGap(pattern, gapsByObservation.Select(gaps => gaps[gapIndex]));
            if (gapIndex < common.Count)
                pattern.Add(CommonSequenceElement.Fixed(common[gapIndex]));
        }

        return new CommonSequencePattern(pattern, common.Count);
    }

    /// <summary>
    /// Determines whether an observation fits a transient common-sequence
    /// pattern without materializing wildcard Thoughts.
    /// </summary>
    internal static bool SequenceMatchesPattern(this UKS store, CommonSequencePattern pattern, Link observation)
    {
        ArgumentNullException.ThrowIfNull(pattern);
        ArgumentNullException.ThrowIfNull(observation);
        List<Thought> elements = store.FlattenSequence(observation.To).ToList();

        HashSet<int> activePositions = new() { 0 };
        foreach (CommonSequenceElement patternElement in pattern.Elements)
        {
            HashSet<int> nextPositions = new();
            foreach (int position in activePositions)
            {
                if (!patternElement.IsGap)
                {
                    if (position < elements.Count &&
                        ReferenceEquals(patternElement.Value, elements[position]))
                        nextPositions.Add(position + 1);
                    continue;
                }

                switch (patternElement.GapCardinality!.Value)
                {
                    case SequenceGapCardinality.ExactlyOne:
                        if (position < elements.Count) nextPositions.Add(position + 1);
                        break;
                    case SequenceGapCardinality.ZeroOrOne:
                        nextPositions.Add(position);
                        if (position < elements.Count) nextPositions.Add(position + 1);
                        break;
                    case SequenceGapCardinality.ZeroOrMore:
                        for (int end = position; end <= elements.Count; end++)
                            nextPositions.Add(end);
                        break;
                    case SequenceGapCardinality.OneOrMore:
                        for (int end = position + 1; end <= elements.Count; end++)
                            nextPositions.Add(end);
                        break;
                }
            }

            activePositions = nextPositions;
            if (activePositions.Count == 0) return false;
        }
        return activePositions.Contains(elements.Count);
    }

    // What an observed sequence holds: its values in order.
    private static IReadOnlyList<object?> SequenceObservationSignature(UKS store, Link observation) =>
        store.FlattenSequence(observation.To).Cast<object?>().ToList();

    // Lists with the same elements in the same order (Thoughts compared by identity).
    private sealed class SameElements : IEqualityComparer<IReadOnlyList<object?>>
    {
        public static readonly SameElements Instance = new();
        public bool Equals(IReadOnlyList<object?>? a, IReadOnlyList<object?>? b) =>
            a is not null && b is not null && a.SequenceEqual(b);
        public int GetHashCode(IReadOnlyList<object?> list)
        {
            HashCode hash = new();
            foreach (object? element in list) hash.Add(element);
            return hash.ToHashCode();
        }
    }

    private static List<Thought> LongestCommonSubsequence(
        IReadOnlyList<Thought> first,
        IReadOnlyList<Thought> second)
    {
        int[,] lengths = new int[first.Count + 1, second.Count + 1];
        for (int i = first.Count - 1; i >= 0; i--)
        {
            for (int j = second.Count - 1; j >= 0; j--)
            {
                lengths[i, j] = ReferenceEquals(first[i], second[j])
                    ? lengths[i + 1, j + 1] + 1
                    : Math.Max(lengths[i + 1, j], lengths[i, j + 1]);
            }
        }

        List<Thought> result = new();
        int firstIndex = 0;
        int secondIndex = 0;
        while (firstIndex < first.Count && secondIndex < second.Count)
        {
            if (ReferenceEquals(first[firstIndex], second[secondIndex]))
            {
                result.Add(first[firstIndex]);
                firstIndex++;
                secondIndex++;
            }
            else if (lengths[firstIndex + 1, secondIndex] >= lengths[firstIndex, secondIndex + 1])
            {
                firstIndex++;
            }
            else
            {
                secondIndex++;
            }
        }
        return result;
    }

    private static int[] GetGapLengths(IReadOnlyList<Thought> sequence, IReadOnlyList<Thought> anchors)
    {
        int[] gaps = new int[anchors.Count + 1];
        int cursor = 0;
        for (int anchorIndex = 0; anchorIndex < anchors.Count; anchorIndex++)
        {
            int position = cursor;
            while (position < sequence.Count && !ReferenceEquals(sequence[position], anchors[anchorIndex]))
                position++;
            if (position == sequence.Count)
                throw new InvalidOperationException("The common sequence is not a subsequence of an observation.");

            gaps[anchorIndex] = position - cursor;
            cursor = position + 1;
        }
        gaps[anchors.Count] = sequence.Count - cursor;
        return gaps;
    }

    private static void AppendInferredGap(
        List<CommonSequenceElement> pattern,
        IEnumerable<int> observedLengths)
    {
        int[] lengths = observedLengths.ToArray();
        int minimum = lengths.Min();
        int maximum = lengths.Max();
        if (maximum == 0) return;

        if (minimum == maximum)
        {
            for (int i = 0; i < minimum; i++)
                pattern.Add(CommonSequenceElement.Gap(SequenceGapCardinality.ExactlyOne));
        }
        else if (minimum == 0 && maximum == 1)
        {
            pattern.Add(CommonSequenceElement.Gap(SequenceGapCardinality.ZeroOrOne));
        }
        else if (minimum == 0)
        {
            pattern.Add(CommonSequenceElement.Gap(SequenceGapCardinality.ZeroOrMore));
        }
        else
        {
            pattern.Add(CommonSequenceElement.Gap(SequenceGapCardinality.OneOrMore));
        }
    }

    private static List<Thought> MaterializeClassSequence(UKS store,
        CommonSequencePattern pattern,
        IReadOnlyList<Link> observations,
        Thought classRoot,
        string classLabel)
    {
        List<Thought> result = new();
        for (int position = 0; position < pattern.Elements.Count; position++)
        {
            CommonSequenceElement element = pattern.Elements[position];
            if (!element.IsGap)
            {
                result.Add(element.Value!);
                continue;
            }

            HashSet<Thought> fillers = observations
                .Select(observation => store.FlattenSequence(observation.To)[position])
                .ToHashSet();
            Thought fillerClass = store.GetOrCreateThoughtClass(classRoot, fillers, classLabel);
            Thought wildcard = store.Labeled("??" + fillerClass.Label) ??
                store.CreateWildcard("??" + fillerClass.Label, new List<Thought> { fillerClass });
            result.Add(wildcard);
        }
        return result;
    }

    private static bool HasOnlySingletonGaps(CommonSequencePattern pattern)
    {
        if (pattern is null) return false;
        return pattern.Elements.All(element => !element.IsGap ||
            element.GapCardinality == SequenceGapCardinality.ExactlyOne);
    }

    private static bool IsLearnableTemplatePattern(CommonSequencePattern pattern)
    {
        if (!HasOnlySingletonGaps(pattern)) return false;
        for (int position = 1; position < pattern.Elements.Count; position++)
            if (pattern.Elements[position - 1].IsGap && pattern.Elements[position].IsGap)
                return false;
        return true;
    }

    // A pattern's elements in order: each a fixed value or a gap's cardinality.
    private static IReadOnlyList<object?> CommonSequenceSignature(CommonSequencePattern pattern) =>
        pattern.Elements.Select(element => element.IsGap ? (object?)element.GapCardinality : element.Value).ToList();
}

/// <summary>
/// Cardinality inferred for a non-common region between fixed sequence values.
/// </summary>
internal enum SequenceGapCardinality
{
    ExactlyOne,
    ZeroOrOne,
    ZeroOrMore,
    OneOrMore,
}

/// <summary>
/// One transient element of a common-sequence description. It is either a
/// fixed Thought or a gap with an inferred cardinality.
/// </summary>
internal sealed class CommonSequenceElement
{
    private CommonSequenceElement(Thought? value, SequenceGapCardinality? gapCardinality)
    {
        Value = value;
        GapCardinality = gapCardinality;
    }

    public Thought? Value { get; }
    public SequenceGapCardinality? GapCardinality { get; }
    public bool IsGap => GapCardinality.HasValue;

    internal static CommonSequenceElement Fixed(Thought value) => new(value, null);
    internal static CommonSequenceElement Gap(SequenceGapCardinality cardinality) => new(null, cardinality);
}

/// <summary>
/// A side-effect-free alignment result. Knowledge is written only when a
/// template is made of it (DiscoverSequenceTemplates).
/// </summary>
internal sealed class CommonSequencePattern
{
    internal CommonSequencePattern(IReadOnlyList<CommonSequenceElement> elements, int fixedElementCount)
    {
        Elements = elements;
        FixedElementCount = fixedElementCount;
    }

    public IReadOnlyList<CommonSequenceElement> Elements { get; }
    public int FixedElementCount { get; }
}

