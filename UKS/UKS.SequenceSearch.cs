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

// Finding sequences. A search spreads activation: each input value activates the stored elements
// that hold it, and activation passes along NXT links, so every stored sequence matching the input is
// found in one pass. Search options (properties of a SearchOption Thought) say how strict the match
// is; wildcards (??.noun) match any value of their class. The out-of-order search used for spelling
// correction is in UKS.SequenceApproximate.cs.
public partial class UKS
{
    /// <summary>
    /// Finds the stored sequences that match an input sequence, by activation: each input value activates
    /// the stored elements holding it, and activation passes along NXT links.
    /// </summary>
    /// <param name="sequence">The first input element.</param>
    /// <param name="searchOptions">
    /// A search options Thought (<see cref="CreateSearchOptions"/>, or one of those
    /// <see cref="CreateInitialStructure"/> makes: ExactSequenceSearch, the default, TemplateSequenceSearch,
    /// ApproximateSequenceSearch, ...).
    /// </param>
    /// <param name="getFirstElements">
    /// True for each matching sequence's first element; false for the element where each match starts,
    /// which finds occurrences inside longer sequences (flat, literal searches only).
    /// </param>
    /// <param name="last">The last input element to use; null for the whole input.</param>
    /// <param name="valueClass">Optional: compare the values of this class (<see cref="GetElementValue"/>) in input and stored sequences.</param>
    /// <param name="alternativeClass">
    /// Optional: where an input element has a value of this class, use it instead, as one value for the
    /// run of following elements that share it.
    /// </param>
    /// <param name="matchClass">Optional: keep only sequences owned by a Thought of this class.</param>
    /// <returns>The matches with a confidence (the share of the stored sequence matched), best first.</returns>
    public IReadOnlyList<(SeqElement seqNode, float confidence)> FindSequencesByActivation(
        SeqElement? sequence, ThoughtRef searchOptions = default, bool getFirstElements = true, SeqElement? last = null,
        ThoughtRef valueClass = default, ThoughtRef alternativeClass = default, ThoughtRef matchClass = default) =>
        TryResolveSearch(searchOptions, out Thought? options, valueClass, out Thought? values,
            matchClass, out Thought? matches, alternativeClass, out Thought? alternatives)
            ? SearchByActivation(sequence, options, getFirstElements, last, values, alternatives, matches) : new();

    /// <summary>
    /// Finds the stored sequences that match a pattern of values, by activation (see the overload taking
    /// an input sequence). With wildcards allowed, a wildcard in the pattern matches values of its class.
    /// </summary>
    /// <param name="pattern">The values to look for, in order.</param>
    /// <param name="searchOptions">A search options Thought; ExactSequenceSearch if empty.</param>
    /// <param name="getFirstElements">True for each matching sequence's first element; false for where each match starts.</param>
    /// <param name="valueClass">Optional: compare the stored values of this class.</param>
    /// <param name="matchClass">Optional: keep only sequences owned by a Thought of this class.</param>
    /// <returns>The matches with a confidence, best first.</returns>
    public IReadOnlyList<(SeqElement seqNode, float confidence)> FindSequencesByActivation(
        IReadOnlyList<Thought> pattern, ThoughtRef searchOptions = default,
        bool getFirstElements = true, ThoughtRef valueClass = default, ThoughtRef matchClass = default) =>
        TryResolveSearch(searchOptions, out Thought? options, valueClass, out Thought? values,
            matchClass, out Thought? matches, default, out _)
            ? SearchByActivation(pattern, options, getFirstElements, values, matches) : new();

    /// <summary>Creates a search options Thought (under SearchOption) for <see cref="FindSequencesByActivation"/>.</summary>
    /// <param name="mustMatchFirst">The match must start at a sequence's first element.</param>
    /// <param name="mustMatchLast">The match must end at a sequence's last element.</param>
    /// <param name="allowWildcard">Wildcards in the input match values of their class.</param>
    /// <param name="allowNestedSequences">Values inside nested sequences are matched.</param>
    /// <param name="allowTrailingInput">A stored sequence matches even if the input continues past its end.</param>
    public Thought CreateSearchOptions(bool mustMatchFirst = false, bool mustMatchLast = false,
        bool allowWildcard = false, bool allowNestedSequences = false, bool allowTrailingInput = false)
    {
        Thought searchOptions = GetOrAddThought("SearchOption*", "SearchOption")!;

        if (mustMatchFirst)
            searchOptions.AddLink("hasProperty", GetOrAddThought("mustMatchFirst"));
        if (mustMatchLast)
            searchOptions.AddLink("hasProperty", GetOrAddThought("mustMatchLast"));
        if (allowWildcard)
            searchOptions.AddLink("hasProperty", GetOrAddThought("allowWildcards"));
        if (allowNestedSequences)
            searchOptions.AddLink("hasProperty", GetOrAddThought("allowNestedSequences"));
        if (allowTrailingInput)
            searchOptions.AddLink("hasProperty", GetOrAddThought("allowTrailingInput", "SearchOption"));

        return searchOptions;
    }

    /// <summary>True if the Thought is a wildcard: it, or an ancestor, has a wildcard property (<see cref="CreateWildcard"/>).</summary>
    public static bool IsWildcard(Thought t) => WildcardProperties.Any(property => t.HasProperty(property));

    /// <summary>
    /// Gets or creates a wildcard: a Thought that, in a sequence pattern, matches any value of its
    /// classes (??.noun matches any noun).
    /// </summary>
    /// <param name="wildcardName">The wildcard's label.</param>
    /// <param name="parentThoughts">The classes it matches; none matches anything.</param>
    /// <param name="wildcardProperty">
    /// How many values it matches: isWildcard (one), isOptionalWildcard (zero or one), is*Wildcard
    /// (any number), is+Wildcard (one or more).
    /// </param>
    /// <exception cref="ArgumentException">The property is not one of these.</exception>
    /// <exception cref="InvalidOperationException">The wildcard already exists with another property.</exception>
    public Thought CreateWildcard(
        string wildcardName,
        IEnumerable<Thought> parentThoughts,
        string wildcardProperty = "isWildcard")
    {
        if (!WildcardProperties.Contains(wildcardProperty, StringComparer.OrdinalIgnoreCase))
            throw new ArgumentException("Unknown wildcard cardinality property.", nameof(wildcardProperty));

        Thought wildcard = GetOrAddThought(wildcardName, "Property")!;
        Thought selectedProperty = GetOrAddThought(wildcardProperty, "Property")!;
        Thought? existingProperty = wildcard.LinksTo
            .Where(x => x.LinkType == HasPropertyType && x.To is not null)
            .Select(x => x.To!)
            .FirstOrDefault(x => WildcardProperties.Select(Labeled).Contains(x));
        if (existingProperty is not null && existingProperty != selectedProperty)
            throw new InvalidOperationException(
                $"Wildcard '{wildcardName}' already has cardinality '{existingProperty.Label}'.");

        wildcard.AddProperty(selectedProperty);
        foreach (var parent in parentThoughts)
        {
            wildcard.AddParent(parent);
        }
        return wildcard;
    }

    /// <summary>
    /// Finds complete flat stored sequences and partial stream matches within an input range.
    /// Seeds once per start and extends the same activation states. last is exclusive.
    /// </summary>
    public IReadOnlyList<(SeqElement start, SeqElement end, SeqElement match)> FindSequenceSpansByActivation(
        SeqElement first, SeqElement last, Thought searchOptions)
    {
        if (searchOptions.HasProperty("allowWildcards") || searchOptions.HasProperty("allowNestedSequences"))
            throw new ArgumentException("Span search requires flat literal matching.", nameof(searchOptions));
        List<(SeqElement start, SeqElement end, SeqElement match)> matches = new();
        for (SeqElement? start = first; start is not null && start != last; start = start.NXT)
        {
            var active = InitializeSequenceSearchByActivation(start.VLU, 0, searchOptions);
            // Internal positions of stored patterns cannot become complete matches as we extend.
            for (int index = active.Count - 1; index >= 0; index--)
                if (active[index].FirstMatchElement.FRST is not null &&
                    !ReferenceEquals(active[index].FirstMatchElement.FRST, active[index].FirstMatchElement)) active.RemoveAt(index);
            int length = 0;
            for (SeqElement? end = start; end is not null && end != last && active.Count > 0; end = end.NXT)
            {
                if (length > 0) active = ActivateNextSequenceElements(active, end.VLU, length, searchOptions);
                length++;
                foreach (var state in active)
                {
                    bool stream = state.FirstMatchElement.FRST is null;
                    if ((!stream || searchOptions.HasProperty("mustMatchLast")) && state.LastMatchElement.NXT is not null) continue;
                    matches.Add((start, end, state.FirstMatchElement));
                }
            }
        }
        return matches;
    }

    /// <summary>
    /// Finds the stored patterns that match the input from a start element to their last element, each with the input
    /// element it ends at and what it took for each pattern element. At an input element the search offers the
    /// element's value, and, if the search options link spanLink to a link type and spanEndLink to another, each span
    /// recorded there: a link of the first type from the input element (its target is the span's value) on which a
    /// link of the second type points to the span's last input element. A state that takes a span continues after its
    /// last element, so states move through the input apart. The caller loops over the start elements.
    /// </summary>
    internal List<(SeqElement Pattern, SeqElement End, List<(SeqElement PatternElement, Thought Value, Thought Taken, SeqElement End)> Steps)>
        FindPatternSpansByActivation(SeqElement start, Thought searchOptions)
    {
        // Within one search (or a session: BeginSearchSession) neither the options nor the wildcards change: they are
        // read once.
        if (inSession) return SearchPatternSpans(start, searchOptions);
        BeginSearchSession(searchOptions);
        try { return SearchPatternSpans(start, searchOptions); }
        finally { EndSearchSession(); }
    }

    /// <summary>
    /// Opens a session of pattern span searches with one set of options, during which no stored pattern changes (a
    /// recognition stage reading one input): the options, the wildcards and the states a value seeds are found once.
    /// </summary>
    /// <param name="patterns">The first elements of the patterns searched, if only some are: no other is ever started.</param>
    internal void BeginSearchSession(Thought searchOptions, HashSet<SeqElement>? patterns = null)
    {
        sessionPatterns = patterns;
        optionCache = new Dictionary<string, Thought?>();
        optionCacheFor = searchOptions;
        wildcardCache = null;
        firstWildcardCache = null;
        seedCache = new Dictionary<(Thought, string), List<SequenceSearchState>>();
        inSession = true;
    }

    internal void EndSearchSession()
    {
        inSession = false;
        sessionPatterns = null;
        optionCache = null;
        optionCacheFor = null;
        wildcardCache = null;
        firstWildcardCache = null;
        seedCache = null;
    }

    private bool inSession;
    private HashSet<SeqElement>? sessionPatterns;
    private Dictionary<(Thought, string), List<SequenceSearchState>>? seedCache;

    // The states a value seeds (read with its modifiers), remembered for the session; each caller gets copies.
    private List<SequenceSearchState> Seeds(Thought value, IReadOnlyList<Thought>? modifiers, Thought searchOptions)
    {
        if (seedCache is null) return OfPatternClass(InitializeSequenceSearchByActivation(value, 0, searchOptions, null, modifiers), searchOptions);
        var key = (value, ModifiersKey(modifiers));
        if (!seedCache.TryGetValue(key, out var seeds))
            seedCache[key] = seeds = OfPatternClass(InitializeSequenceSearchByActivation(value, 0, searchOptions, null, modifiers), searchOptions);
        var copies = new List<SequenceSearchState>();
        foreach (SequenceSearchState seed in seeds) copies.Add(Copy(seed));
        return copies;
    }

    // With a pattern class (the search options' patternClass), only the states in a sequence that is a pattern of a
    // Thought of that class: not every stored sequence holding the value (the inputs kept, the input itself). A session
    // that names its patterns keeps only the states in those.
    private List<SequenceSearchState> OfPatternClass(List<SequenceSearchState> states, Thought searchOptions)
    {
        var kept = new List<SequenceSearchState>();
        if (sessionPatterns is not null)
        {
            foreach (SequenceSearchState state in states)
                if (sessionPatterns.Contains(state.FirstMatchElement.FRST ?? state.FirstMatchElement)) kept.Add(state);
            return kept;
        }
        if (OptionTarget(searchOptions, "patternClass") is not Thought patternClass) return states;
        foreach (SequenceSearchState state in states)
        {
            SeqElement head = state.FirstMatchElement.FRST ?? state.FirstMatchElement;
            foreach (Link link in head.LinksFrom)
                if (link.From is not null && link.From is not Link && link.From.HasAncestor(patternClass))
                {
                    kept.Add(state);
                    break;
                }
        }
        return kept;
    }

    // Modifiers as a key: none checked (null) differs from none present (empty).
    private static string ModifiersKey(IReadOnlyList<Thought>? modifiers)
    {
        if (ReferenceEquals(modifiers, SpanOffer)) return "span";
        if (modifiers is null) return "-";
        var parts = new List<string>();
        foreach (Thought modifier in modifiers) parts.Add(modifier.GetHashCode().ToString());
        return string.Join(",", parts);
    }

    private Dictionary<string, Thought?>? optionCache;
    private Thought? optionCacheFor;
    private HashSet<Thought>? wildcardCache;

    private List<(SeqElement Pattern, SeqElement End, List<(SeqElement PatternElement, Thought Value, Thought Taken, SeqElement End)> Steps)>
        SearchPatternSpans(SeqElement start, Thought searchOptions)
    {
        var results = new List<(SeqElement, SeqElement, List<(SeqElement, Thought, Thought, SeqElement)>)>();
        // The states waiting at each input element, in input order.
        var waiting = new Dictionary<SeqElement, List<(SequenceSearchState State, List<(SeqElement, Thought, Thought, SeqElement)> Steps)>>();
        var offersAtStart = InputOffers(start, searchOptions);
        foreach (var (value, modifiers, taken, end) in offersAtStart)
        {
            List<SequenceSearchState> seeded = Seeds(value, modifiers, searchOptions);
            foreach (SequenceSearchState state in seeded)
            {
                // Only states at a pattern's first element: the pattern starts here.
                if (state.FirstMatchElement.FRST is not null && !ReferenceEquals(state.FirstMatchElement.FRST, state.FirstMatchElement)) continue;
                if (!ReferenceEquals(state.FirstMatchElement, state.LastMatchElement)) continue;
                var steps = new List<(SeqElement, Thought, Thought, SeqElement)> { (state.LastMatchElement, value, taken, end) };
                Settle(state, steps, end, results, waiting);
            }
        }
        for (SeqElement? input = start.NXT; input is not null; input = input.NXT)
        {
            if (!waiting.Remove(input, out var states)) continue;
            var offers = InputOffers(input, searchOptions);
            foreach (var (value, modifiers, taken, end) in offers)
                foreach (var (state, steps) in states)
                {
                    var moved = AdvanceStates([Copy(state)], value, searchOptions, null, modifiers);
                    foreach (SequenceSearchState next in moved)
                    {
                        var longer = new List<(SeqElement, Thought, Thought, SeqElement)>(steps) { (next.LastMatchElement, value, taken, end) };
                        Settle(next, longer, end, results, waiting);
                    }
                }
        }
        return results;
    }

    // A state that has reached its pattern's last element is a result; one that hasn't waits after the input it took.
    private static void Settle(SequenceSearchState state, List<(SeqElement, Thought, Thought, SeqElement)> steps, SeqElement end,
        List<(SeqElement, SeqElement, List<(SeqElement, Thought, Thought, SeqElement)>)> results,
        Dictionary<SeqElement, List<(SequenceSearchState, List<(SeqElement, Thought, Thought, SeqElement)>)>> waiting)
    {
        bool finished = IsSequenceLastElement(state.LastMatchElement) && state.ReturnStack.All(IsSequenceLastElement);
        if (finished)
        {
            results.Add((state.FirstMatchElement, end, steps));
            return;
        }
        if (end.NXT is not SeqElement after) return;
        if (!waiting.TryGetValue(after, out var states)) waiting[after] = states = new();
        states.Add((state, steps));
    }

    private static SequenceSearchState Copy(SequenceSearchState state) => new()
    {
        FirstMatchElement = state.FirstMatchElement,
        LastMatchElement = state.LastMatchElement,
        CurPos = state.CurPos,
        ReturnStack = new Stack<SeqElement>(state.ReturnStack.Reverse()),
        Confidence = state.Confidence,
    };

    // What an input element offers a pattern element (each taken: the element itself, ending there): its value, and
    // what else it could be (the search options' valueLink: its other values, strongest first), each with the
    // modifiers it is read with (modifierLink, on the element for its own value, on the value's link for another);
    // then each span recorded there (its value, the span, its last element) if the search options name the span links.
    private List<(Thought Value, IReadOnlyList<Thought>? Modifiers, Thought Taken, SeqElement End)> InputOffers(SeqElement input, Thought searchOptions)
    {
        var offers = new List<(Thought, IReadOnlyList<Thought>?, Thought, SeqElement)>();
        string? valueType = OptionTarget(searchOptions, "valueLink")?.Label;
        string? modifierType = OptionTarget(searchOptions, "modifierLink")?.Label;
        var others = new List<Link>();
        if (valueType is not null)
            foreach (Link link in input.LinksTo)
                if (link.LinkType?.Label == valueType && link.To is not null) others.Add(link);
        others.Sort((a, b) => b.Weight.CompareTo(a.Weight));
        var values = new List<Thought>();
        if (input.VLU is Thought own) values.Add(own);
        foreach (Link other in others)
            if (!values.Contains(other.To!)) values.Add(other.To!);
        foreach (Thought value in values)
        {
            var modifiers = new List<Thought>();
            if (modifierType is not null)
            {
                if (ReferenceEquals(value, input.VLU) && ModifierOn(input, modifierType) is Thought ownModifier) modifiers.Add(ownModifier);
                foreach (Link other in others)
                {
                    // One value may be read with several modifiers ("hit": the past, the past participle or the plural of hits).
                    if (!ReferenceEquals(other.To, value)) continue;
                    foreach (Link modifier in other.LinksTo)
                        if (modifier.LinkType?.Label == modifierType && modifier.To is not null) modifiers.Add(modifier.To);
                }
            }
            offers.Add((value, modifiers, input, input));
        }
        string? spanType = OptionTarget(searchOptions, "spanLink")?.Label;
        string? endType = OptionTarget(searchOptions, "spanEndLink")?.Label;
        if (spanType is null || endType is null) return offers;
        string? headType = OptionTarget(searchOptions, "headLink")?.Label;
        foreach (Link span in input.LinksTo)
        {
            if (span.LinkType?.Label != spanType || span.To is null) continue;
            foreach (Link last in span.LinksTo)
            {
                if (last.LinkType?.Label != endType || last.To is not SeqElement end) continue;
                offers.Add((span.To, SpanOffer, last, end));
                if (headType is not null) AddHeadOffers(offers, last, end, headType, OptionTarget(searchOptions, "guessedValue"));
            }
        }
        return offers;
    }

    // A span whose value stands for its head (the search options' headLink, from the span to what fills its head)
    // also offers what its head is: an inner span's value, and on down, to an input element's value ("is going" offers
    // w:goes; a guess, a value of the guessedValue class, is no head: it stands for no class). Taken is still the span.
    private static void AddHeadOffers(List<(Thought, IReadOnlyList<Thought>?, Thought, SeqElement)> offers, Link span, SeqElement end,
        string headType, Thought? guessed)
    {
        var visited = new HashSet<Thought>(ReferenceEqualityComparer.Instance) { span };
        Thought? head = ModifierOn(span, headType);
        while (head is not null && visited.Add(head))
        {
            if (head is SeqElement word)
            {
                if (word.VLU is null || guessed is not null && word.VLU.HasAncestor(guessed)) return;
                // Standing for the span, it fills by its classes alone too (no modifiers checked).
                offers.Add((word.VLU, SpanOffer, span, end));
                return;
            }
            // An inner span: its value is the target of the link it hangs on.
            if (head is Link { From: Link inner } && inner.To is not null) offers.Add((inner.To, SpanOffer, span, end));
            head = ModifierOn(head, headType);
        }
    }

    // The modifiers of what a span offers: none checked (its classes alone count), and it fills no literal element.
    private static readonly IReadOnlyList<Thought> SpanOffer = new List<Thought>().AsReadOnly();

    private static Thought? ModifierOn(Thought holder, string modifierType)
    {
        foreach (Link link in holder.LinksTo)
            if (link.LinkType?.Label == modifierType && link.To is not null) return link.To;
        return null;
    }

    /// <summary>
    /// Resolves a search's options and classes in this store: empty options mean ExactSequenceSearch,
    /// an empty class means none. False if any of them names an unknown label (nothing can match).
    /// </summary>
    private bool TryResolveSearch(ThoughtRef searchOptionsRef, out Thought? searchOptions,
        ThoughtRef valueClassRef, out Thought? valueClass, ThoughtRef matchClassRef, out Thought? matchClass,
        ThoughtRef alternativeClassRef, out Thought? alternativeClass)
    {
        searchOptions = searchOptionsRef.IsEmpty ? Labeled("ExactSequenceSearch") : searchOptionsRef.Find(this);
        valueClass = valueClassRef.Find(this);
        matchClass = matchClassRef.Find(this);
        alternativeClass = alternativeClassRef.Find(this);
        return (searchOptions is not null || searchOptionsRef.IsEmpty) &&
            (valueClass is not null || valueClassRef.IsEmpty) &&
            (matchClass is not null || matchClassRef.IsEmpty) &&
            (alternativeClass is not null || alternativeClassRef.IsEmpty);
    }

    private List<(SeqElement seqNode, float confidence)> SearchByActivation(SeqElement? sequence, Thought? searchOptions,
        bool getFirstElements, SeqElement? last, Thought? valueClass, Thought? alternativeClass, Thought? matchClass)
    {
        List<(SeqElement seqNode, float confidence)> results = new();
        if (sequence is null || searchOptions is null) return results;
        if (!getFirstElements && (searchOptions.HasProperty("allowWildcards") || searchOptions.HasProperty("allowNestedSequences")))
            throw new ArgumentException("Occurrence locations require a flat, literal search.", nameof(getFirstElements));

        List<SequenceSearchState>? active = null;
        SeqElement? skipThrough = null;
        int count = 0;
        var inputElements = EnumerateSequenceElements(sequence);
        foreach (SeqElement input in inputElements)
        {
            if (skipThrough is not null)
            {
                if (ReferenceEquals(input, skipThrough)) skipThrough = null;
                continue;
            }
            Thought? value = GetElementValue(input, valueClass);
            if (value is null && IsWildcardPatternElement(input.VLU, searchOptions)) value = input.VLU;
            Thought? alternative = alternativeClass is null ? null : GetElementValue(input, alternativeClass);
            SeqElement coveredEnd = input;
            if (alternative is not null)
            {
                value = alternative;
                while (coveredEnd != last && coveredEnd.NXT is SeqElement next &&
                    ReferenceEquals(GetElementValue(next, alternativeClass), alternative)) coveredEnd = next;
                if (!ReferenceEquals(coveredEnd, input)) skipThrough = coveredEnd;
            }
            // Preserve the existing cardinality matcher for explicit wildcard input.
            if (IsWildcardPatternElement(value, searchOptions))
            {
                var wildcardPattern = new List<Thought>();
                var elements = EnumerateSequenceElements(sequence);
                foreach (SeqElement element in elements)
                {
                    Thought? selected = GetElementValue(element, valueClass);
                    if (selected is null && IsWildcardPatternElement(element.VLU, searchOptions)) selected = element.VLU;
                    wildcardPattern.Add(selected!); // a null element matches nothing
                    if (ReferenceEquals(element, last)) break;
                }
                results = SearchByActivation(wildcardPattern, searchOptions, getFirstElements, valueClass, matchClass);
                return results;
            }
            if (active is null) active = InitializeSequenceSearchByActivation(value, 0, searchOptions, valueClass);
            else active = ActivateNextSequenceElements(active, value, count, searchOptions, valueClass);
            count++;
            if (active.Count == 0 || ReferenceEquals(coveredEnd, last)) break;
        }
        results = CollectSequenceSearchResults(active, searchOptions, count, getFirstElements, matchClass);
        return results;
    }

    private List<(SeqElement seqNode, float confidence)> SearchByActivation(IReadOnlyList<Thought> pattern, Thought? searchOptions,
        bool getFirstElements, Thought? valueClass, Thought? matchClass)
    {
        List<(SeqElement seqNode, float confidence)> retVal = new();
        if (pattern is null || pattern.Count == 0) return retVal;
        if (searchOptions is null) return retVal;
        if (searchOptions.HasProperty("allowOutOfOrder"))
        {
            retVal = FindSequencesOutOfOrder(pattern, searchOptions);
            if (matchClass is not null)
                retVal.RemoveAll(match => !match.seqNode.LinksFrom.Any(link => link.From?.HasAncestor(matchClass) == true));
            return retVal;
        }
        if (!getFirstElements &&
            (searchOptions.HasProperty("allowWildcards") || searchOptions.HasProperty("allowNestedSequences")))
            throw new ArgumentException("Occurrence locations require a flat, literal search.", nameof(getFirstElements));

        if (searchOptions.HasProperty("allowWildcards") &&
            pattern.Any(x => IsWildcardPatternElement(x, searchOptions)))
        {
            retVal = FindExactWildcardMatches(pattern, valueClass);
            if (matchClass is not null)
                retVal.RemoveAll(match => !match.seqNode.LinksFrom.Any(link => link.From?.HasAncestor(matchClass) == true));
            return retVal;
        }

        int seedPatternIndex = pattern.ToList().FindIndex(p => !IsWildcardPatternElement(p, searchOptions));
        if (seedPatternIndex < 0) return retVal;

        // Step 1: seed from the first non-wildcard pattern element.
        List<SequenceSearchState> activeElements = InitializeSequenceSearchByActivation(pattern[seedPatternIndex], seedPatternIndex, searchOptions, valueClass);

        // Step 2: propagate through NXT links for each remaining pattern element.
        for (int i = seedPatternIndex + 1; i < pattern.Count; i++)
        {
            activeElements = ActivateNextSequenceElements(activeElements, pattern[i], i, searchOptions, valueClass);
            if (activeElements.Count == 0) break;
        }
        // Step 3: collect matching sequence starts and confidence values.
        retVal = CollectSequenceSearchResults(activeElements, searchOptions, pattern.Count, getFirstElements, matchClass);

        return retVal;
    }

    //This essentially keeps track of the activation of the various sequence elements as the search progresses through the pattern.
    private class SequenceSearchState
    {
        public SeqElement FirstMatchElement = null!;
        public SeqElement LastMatchElement = null!;
        public SeqElement? CurPos;
        public Stack<SeqElement> ReturnStack = new();
        public float Confidence = 1.0f;
    }

    private List<(SeqElement seqNode, float confidence)> FindExactWildcardMatches(IReadOnlyList<Thought> pattern, Thought? valueClass = null)
    {
        Thought? anchor = pattern
            .Where(x => !IsWildcard(x))
            .OrderBy(x => x.LinksFrom.Count(link => link.LinkType == VluType))
            .FirstOrDefault();
        if (anchor is null) return new List<(SeqElement seqNode, float confidence)>();

        HashSet<SeqElement> candidates = new();
        foreach (Link link in anchor.LinksFrom)
        {
            if (link.LinkType != VluType || link.From is not SeqElement element) continue;
            AddEnclosingSequenceRoots(element.FRST, candidates);
        }

        var results = new List<(SeqElement seqNode, float confidence)>();
        foreach (SeqElement candidate in candidates)
        {
            // The cardinality matcher already uses a list; select the requested VLU facet.
            var sequence = new List<Thought?>();
            var elements = EnumerateSequenceElements(candidate);
            foreach (SeqElement element in elements) sequence.Add(GetElementValue(element, valueClass));
            bool matches = ExactWildcardPatternMatches(pattern, sequence);
            if (matches) results.Add((candidate, 1.0f));
        }
        return results;
    }

    private void AddEnclosingSequenceRoots(SeqElement? sequenceRoot, HashSet<SeqElement> candidates)
    {
        if (sequenceRoot is null || !candidates.Add(sequenceRoot)) return;
        foreach (Link link in sequenceRoot.LinksFrom)
        {
            if (link.LinkType == VluType && link.From is SeqElement caller)
                AddEnclosingSequenceRoots(caller.FRST, candidates);
        }
    }

    private static bool ExactWildcardPatternMatches(IReadOnlyList<Thought> pattern, List<Thought?> sequence)
    {
        HashSet<int> activePositions = new() { 0 };
        foreach (Thought patternElement in pattern)
        {
            HashSet<int> nextPositions = new();
            foreach (int position in activePositions)
            {
                if (!IsWildcard(patternElement))
                {
                    if (position < sequence.Count && ReferenceEquals(patternElement, sequence[position]))
                        nextPositions.Add(position + 1);
                    continue;
                }

                if (patternElement.HasProperty("isOptionalWildcard"))
                {
                    nextPositions.Add(position);
                    if (position < sequence.Count && WildcardMatchesValue(patternElement, sequence[position]))
                        nextPositions.Add(position + 1);
                    continue;
                }

                bool allowZero = patternElement.HasProperty("is*Wildcard");
                bool allowMany = allowZero || patternElement.HasProperty("is+Wildcard");
                if (allowMany)
                {
                    if (allowZero) nextPositions.Add(position);
                    int current = position;
                    while (current < sequence.Count && WildcardMatchesValue(patternElement, sequence[current]))
                    {
                        current++;
                        nextPositions.Add(current);
                    }
                    continue;
                }

                if (patternElement.HasProperty("isWildcard") && position < sequence.Count &&
                    WildcardMatchesValue(patternElement, sequence[position]))
                    nextPositions.Add(position + 1);
            }

            activePositions = nextPositions;
            if (activePositions.Count == 0) return false;
        }

        return activePositions.Contains(sequence.Count);
    }

    // Whether a wildcard takes a value. Every class it names counts: ??.verb.presentParticiple takes a verb that is a
    // present participle. With a modifier class (search options: modifierClass), the classes under it are not the
    // value's but one of the modifiers it is read with: "barking" is w:barks read as a present participle.
    private static bool WildcardMatchesValue(Thought? wildcard, Thought? value, IReadOnlyList<Thought>? modifiers = null,
        Thought? modifierClass = null)
    {
        if (wildcard is null || value is null ||
            !IsWildcard(wildcard)) return false;
        List<Thought> constraints = WildcardClasses(wildcard);
        var required = new List<Thought>();
        foreach (Thought constraint in constraints)
        {
            if (modifierClass is not null && constraint.HasAncestor(modifierClass)) required.Add(constraint);
            else if (!value.HasAncestor(constraint)) return false;
        }
        // A span (SpanOffer) fills an element by its classes alone, as the recognition walk has it: "been barking"
        // stands where a past participle's phrase does.
        if (required.Count == 0 || ReferenceEquals(modifiers, SpanOffer)) return true;
        if (modifiers is null) return false;
        // One modifier carries them all (one reading of the value).
        foreach (Thought modifier in modifiers)
        {
            bool all = true;
            foreach (Thought requirement in required)
                if (!modifier.HasAncestor(requirement)) all = false;
            if (all) return true;
        }
        return false;
    }

    private List<SequenceSearchState> InitializeSequenceSearchByActivation(Thought? firstPatternElement, int patternIndex, Thought searchOptions,
        Thought? valueClass = null, IReadOnlyList<Thought>? modifiers = null)
    {
        List<SequenceSearchState> activeElements = new();
        if (firstPatternElement is null || searchOptions is null) return activeElements;

        bool mustMatchFirst = searchOptions.HasProperty("mustMatchFirst");
        bool allowNestedSequences = searchOptions.HasProperty("allowNestedSequences");

        // The value itself starts the patterns holding it; with wildcards, so does every wildcard it fills (its
        // classes, at any depth, are the wildcard's: ??.noun starts at w:dog, a countNoun).
        var startingLinks = new List<Link>(firstPatternElement.LinksFrom);
        if (searchOptions.HasProperty("allowWildcards"))
            foreach (Thought wildcard in StartingWildcards(mustMatchFirst && patternIndex == 0))
                if (SequenceElementMatches(firstPatternElement, wildcard, searchOptions, modifiers))
                    startingLinks.AddRange(wildcard.LinksFrom);

        foreach (Link link in startingLinks)
        {
            if (link.LinkType != VluType) continue;
            if (link.From is not SeqElement seqElement) continue;
            Thought? selectedValue = GetElementValue(seqElement, valueClass);
            if (selectedValue is null && IsWildcardPatternElement(seqElement.VLU, searchOptions)) selectedValue = seqElement.VLU;
            if (!SequenceElementMatches(firstPatternElement, selectedValue, searchOptions, modifiers)) continue;
            if (mustMatchFirst && patternIndex == 0 && !IsSequenceFirstElement(seqElement)) continue;
            SeqElement? patternStart = GetPatternStartElement(seqElement, seqElement, patternIndex, searchOptions);
            if (patternStart != null)
                activeElements.Add(new SequenceSearchState { CurPos = seqElement, Confidence = 1.0f, FirstMatchElement = patternStart, LastMatchElement = seqElement });
            if (allowNestedSequences)
            {
                CheckForCallersToElement(activeElements, searchOptions, seqElement, patternIndex);
            }
        }

        return activeElements;
    }

    private void CheckForCallersToElement(List<SequenceSearchState> activeElements, Thought searchOptions, SeqElement seqElement,
        int patternIndex, SeqElement? curPos = null, List<SeqElement>? prevStack = null)
    {
        var callers = seqElement.LinksFrom
            .Where(x => x.LinkType == VluType && x.From is SeqElement)
            .Select(x => (SeqElement)x.From!)
            .ToList();
        if (curPos is null) curPos = seqElement;
        foreach (SeqElement caller in callers)
        {
            SeqElement? patternStart = GetPatternStartElement(caller, seqElement, patternIndex, searchOptions);
            if (patternStart is null) continue;
            if (curPos is null) curPos = seqElement;

            SequenceSearchState newEntry = new SequenceSearchState
            {
                CurPos = curPos,
                Confidence = 1.0f,
                FirstMatchElement = patternStart,
                LastMatchElement = seqElement
            };
            if (prevStack is null) prevStack = new List<SeqElement>();
            newEntry.ReturnStack.Push(caller.FRST!);
            foreach (SeqElement t in prevStack.AsEnumerable().Reverse())
                newEntry.ReturnStack.Push(t);
            activeElements.Add(newEntry);
            CheckForCallersToElement(activeElements, searchOptions, caller, patternIndex, curPos, newEntry.ReturnStack.ToList());
        }
    }

    private SeqElement? GetPatternStartElement(SeqElement? sequenceStart, SeqElement? seedElement, int seedPatternIndex, Thought searchOptions)
    {
        SeqElement? patternStartElement = null;
        if (sequenceStart is null || seedElement is null || searchOptions is null) return null;

        if (searchOptions.HasProperty("mustMatchFirst") && !searchOptions.HasProperty("allowWildcard"))
        {
            if (seedPatternIndex != 0) //there was a leading wildcard(s)
            {
                //easy case with no callers
                SeqElement? t = sequenceStart;
                for (int i = 0; i < seedPatternIndex; i++)
                {
                    t = (SeqElement?)t?.LinksFrom.FirstOrDefault(x => x.LinkType == NxtType)?.From;
                }
                return t;
            }
            patternStartElement = GetFirstElement(sequenceStart);
            return patternStartElement;
        }

        patternStartElement = seedElement;
        return patternStartElement;
    }

    private List<SequenceSearchState> ActivateNextSequenceElements(
        List<SequenceSearchState> activeElements, Thought? nextPatternElement, int patternIndex, Thought searchOptions, Thought? valueClass = null)
    {
        if (nextPatternElement is null || searchOptions is null) return activeElements;

        if (searchOptions.HasProperty("allowWildcards"))
            AddWildcardPrefixCandidates(activeElements, nextPatternElement, patternIndex, searchOptions);
        return AdvanceStates(activeElements, nextPatternElement, searchOptions, valueClass);
    }

    // Moves each state to its pattern's next element, keeping those whose next element matches the value.
    private List<SequenceSearchState> AdvanceStates(List<SequenceSearchState> activeElements, Thought nextPatternElement,
        Thought searchOptions, Thought? valueClass, IReadOnlyList<Thought>? modifiers = null)
    {
        for (int i = 0; i < activeElements.Count; i++)
        {
            SequenceSearchState activeElement = activeElements[i];
            if (activeElement.CurPos is null) continue; //protection for unremoved activeElement

            // A finished template remains a result even if the sentence has more words.
            // A nested sequence is finished only when all its callers are also at their ends.
            if (searchOptions.HasProperty("allowTrailingInput") && IsSequenceLastElement(activeElement.CurPos) &&
                activeElement.ReturnStack.All(IsSequenceLastElement)) continue;

            //CALL [must handle multiple pushes]
            activeElement.CurPos = activeElement.CurPos.NXT;
            CheckForSubsequenceCall(searchOptions, activeElement);
            //RETURN  [Must handle multiple pops
            while (searchOptions.HasProperty("allowNestedSequences") && activeElement.CurPos is null && activeElement.ReturnStack.Count > 0)
            {
                activeElement.CurPos = activeElement.ReturnStack.Pop();
                activeElement.CurPos = activeElement.CurPos.NXT;
                CheckForSubsequenceCall(searchOptions, activeElement);
            }

            Thought? nextValue = GetElementValue(activeElement.CurPos, valueClass);
            if (nextValue is null && IsWildcardPatternElement(activeElement.CurPos?.VLU, searchOptions)) nextValue = activeElement.CurPos!.VLU;
            if (!SequenceElementMatches(nextPatternElement, nextValue, searchOptions, modifiers))
            {
                activeElements.RemoveAt(i);
                i--;
                continue;
            }

            activeElement.LastMatchElement = activeElement.CurPos!;
            // TODO: adjust confidence based on match quality (exact match vs wildcard, etc.)
        }

        return activeElements;
    }

    private void AddWildcardPrefixCandidates(List<SequenceSearchState> activeElements, Thought patternElement,
                int patternIndex, Thought searchOptions)
    {
        foreach (Link link in patternElement.LinksFrom)
        {
            if (link.LinkType != VluType) continue;
            if (link.From is not SeqElement anchorElement) continue;

            SeqElement? firstElement = anchorElement.FRST;
            if (firstElement is null) continue;

            SeqElement? current = firstElement;
            SeqElement? prevElement = null; // the caller advances CurPos before testing, so start one element back

            for (int i = 0; i < patternIndex; i++)
            {
                if (current is null || !IsWildcardPatternElement(current.VLU, searchOptions))
                {
                    current = null;
                    break;
                }
                prevElement = current;
                current = current.NXT;
            }

            if (!ReferenceEquals(current, anchorElement)) continue;

            activeElements.Add(new SequenceSearchState
            {
                CurPos = prevElement,
                FirstMatchElement = firstElement,
                LastMatchElement = anchorElement,
                Confidence = 1.0f
            });
        }
    }

    private void CheckForSubsequenceCall(Thought searchOptions, SequenceSearchState activeElement)
    {
        while (searchOptions.HasProperty("allowNestedSequences") && IsSequenceElement(activeElement.CurPos?.VLU))
        {
            activeElement.ReturnStack.Push(activeElement.CurPos!);
            activeElement.CurPos = activeElement.CurPos!.VLU as SeqElement;
        }
    }

    // Whether an input value (patternElement, read with modifiers, if any) and a stored element's value match.
    private bool SequenceElementMatches(Thought? patternElement, Thought? sequenceElementValue, Thought searchOptions,
        IReadOnlyList<Thought>? modifiers = null)
    {
        if (patternElement is null || sequenceElementValue is null || searchOptions is null) return false;
        // What a span offers (its value, or its head's) fills only a wildcard, never a literal element.
        if (ReferenceEquals(modifiers, SpanOffer) && !IsWildcard(sequenceElementValue)) return false;

        if (ReferenceEquals(patternElement, sequenceElementValue)) return true;

        if (!searchOptions.HasProperty("allowWildcards")) return false;

        if (WildcardMatchesValue(patternElement, sequenceElementValue) ||
            WildcardMatchesValue(sequenceElementValue, patternElement, modifiers, OptionTarget(searchOptions, "modifierClass"))) return true;
        // A guessed value (one the search options say is of the guessedValue class: a word not read yet) can
        // provisionally fill a wildcard whose classes are all guessableAs. This never changes the value or accepts an
        // unrelated class or literal.
        Thought? guessed = OptionTarget(searchOptions, "guessedValue");
        Thought? guessable = OptionTarget(searchOptions, "guessableAs");
        if (guessed is not null && guessable is not null)
        {
            Thought? wildcard = null;
            if (patternElement.HasAncestor(guessed)) wildcard = sequenceElementValue;
            else if (sequenceElementValue.HasAncestor(guessed)) wildcard = patternElement;
            if (HasClassConstraint(wildcard) && AllClassesAre(wildcard!, guessable, searchOptions) &&
                !AnyClassHas(wildcard!, OptionTarget(searchOptions, "closedProperty"), searchOptions) &&
                RestrictionAllows(wildcard!, modifiers, OptionTarget(searchOptions, "restrictedBy")?.Label)) return true;
        }
        // Manual template learning may propose a new member for the class
        // referenced by this particular wildcard. The value may already
        // belong to another learned class; that other observation must not
        // prevent it from acquiring an additional syntactic role.
        if (searchOptions.HasProperty("allowNewClassMembers") &&
            HasClassConstraint(sequenceElementValue))
            return true;
        return false;
    }

    // The target of a search option's link of a type (on the options or what they inherit from), if any.
    private Thought? OptionTarget(Thought searchOptions, string linkType)
    {
        if (optionCache is not null && ReferenceEquals(optionCacheFor, searchOptions))
        {
            if (!optionCache.TryGetValue(linkType, out Thought? cached))
                optionCache[linkType] = cached = ReadOptionTarget(searchOptions, linkType);
            return cached;
        }
        return ReadOptionTarget(searchOptions, linkType);
    }

    private static Thought? ReadOptionTarget(Thought searchOptions, string linkType)
    {
        foreach (Thought options in searchOptions.Ancestors.Prepend(searchOptions))
            foreach (Link link in options.LinksTo)
                if (link.LinkType?.Label == linkType && link.To is not null) return link.To;
        return null;
    }

    // Whether each class a wildcard names (its parents that are no wildcards) is of a kind.
    private bool AllClassesAre(Thought wildcard, Thought kind, Thought searchOptions)
    {
        foreach (Thought parent in wildcard.Parents)
        {
            if (IsWildcardPatternElement(parent, searchOptions) || parent == Labeled("Property")) continue;
            if (!parent.HasAncestor(kind)) return false;
        }
        return true;
    }

    // Whether a class a wildcard names has a property (closedProperty: a guess fills no closed class).
    private bool AnyClassHas(Thought wildcard, Thought? property, Thought searchOptions)
    {
        if (property is null) return false;
        foreach (Thought parent in wildcard.Parents)
        {
            if (IsWildcardPatternElement(parent, searchOptions) || parent == Labeled("Property")) continue;
            if (parent.HasProperty(property)) return true;
        }
        return false;
    }

    // Whether a guess's modifier allows the wildcard: a modifier that restricts its value to a class (the search
    // options' restrictedBy: a new noun's plural is a noun) allows only a wildcard of a class under it.
    private static bool RestrictionAllows(Thought wildcard, IReadOnlyList<Thought>? modifiers, string? restrictedBy)
    {
        if (restrictedBy is null || modifiers is null) return true;
        foreach (Thought modifier in modifiers)
        {
            Thought? restricted = ModifierOn(modifier, restrictedBy);
            if (restricted is null) continue;
            bool allowed = false;
            foreach (Thought wildcardClass in WildcardClasses(wildcard))
                if (wildcardClass.HasAncestor(restricted)) allowed = true;
            if (!allowed) return false;
        }
        return true;
    }

    private static bool HasClassConstraint(Thought? wildcard)
    {
        return wildcard is not null && IsWildcard(wildcard) && WildcardClasses(wildcard).Count > 0;
    }

    // The classes a wildcard names: its parents that are no wildcards. A dotted wildcard label has flat parents
    // (??.verb.presentParticiple.headRole: ??, verb, presentParticiple, headRole), and a role (a wildcard) names no
    // class: where roles are filed (templateRole under grammar) is not one.
    private static List<Thought> WildcardClasses(Thought wildcard)
    {
        var classes = new List<Thought>();
        foreach (Thought parent in wildcard.Parents)
        {
            if (IsWildcard(parent) || classes.Contains(parent)) continue;
            if (parent.Label is "Property" or "Thought" or "Unknown") continue;
            classes.Add(parent);
        }
        return classes;
    }

    // The wildcards a pattern can start with: with mustMatchFirst only those that are the first element of a stored
    // sequence (far fewer than all of them), else every wildcard.
    private IEnumerable<Thought> StartingWildcards(bool firstOnly)
    {
        HashSet<Thought> wildcards = Wildcards();
        if (!firstOnly) return wildcards;
        if (optionCache is not null && firstWildcardCache is not null) return firstWildcardCache;
        var first = new List<Thought>();
        foreach (Thought wildcard in wildcards)
            foreach (Link link in wildcard.LinksFrom)
                if (link.LinkType == VluType && link.From is SeqElement element && IsSequenceFirstElement(element))
                {
                    first.Add(wildcard);
                    break;
                }
        if (optionCache is not null) firstWildcardCache = first;
        return first;
    }

    private List<Thought>? firstWildcardCache;

    // Every wildcard: what holds a wildcard property, and its descendants (??.noun under ??, ??.noun.subjectRole
    // under subjectRole too). Far fewer than the children of a word's classes.
    private HashSet<Thought> Wildcards()
    {
        if (wildcardCache is not null) return wildcardCache;
        var wildcards = new HashSet<Thought>();
        Thought? hasProperty = Labeled("hasProperty");
        foreach (string name in WildcardProperties)
        {
            if (Labeled(name) is not Thought property) continue;
            foreach (Link link in property.LinksFrom)
            {
                if (link.LinkType != hasProperty || link.From is not Thought holder) continue;
                if (wildcards.Add(holder))
                    foreach (Thought descendant in holder.Descendants) wildcards.Add(descendant);
            }
        }
        if (optionCache is not null) wildcardCache = wildcards;
        return wildcards;
    }

    /// <summary>The properties marking a wildcard, one per cardinality.</summary>
    private static readonly string[] WildcardProperties = { "isWildcard", "isOptionalWildcard", "is*Wildcard", "is+Wildcard" };

    private static bool IsWildcardPatternElement(Thought? patternElement, Thought? searchOptions)
    {
        if (patternElement is null) return false;
        if (searchOptions is null) return false;
        if (!searchOptions.HasProperty("allowWildcards")) return false;

        return IsWildcard(patternElement);
    }

    private List<(SeqElement seqNode, float confidence)> CollectSequenceSearchResults(
        List<SequenceSearchState>? activeElements, Thought searchOptions, int inputLength,
        bool getFirstElements = true, Thought? matchClass = null)
    {
        List<(SeqElement seqNode, float confidence)> retVal = new();
        if (activeElements is null || searchOptions is null) return retVal;

        bool mustMatchLast = searchOptions.HasProperty("mustMatchLast");
        bool mustMatchFirst = searchOptions.HasProperty("mustMatchFirst");
        bool allowTrailingInput = searchOptions.HasProperty("allowTrailingInput");

        foreach (SequenceSearchState activeElement in activeElements)
        {
            if (mustMatchLast && !IsSequenceLastElement(activeElement.LastMatchElement)) continue;

            SeqElement firstElement = activeElement.FirstMatchElement;
            if (firstElement is null) continue;
            if (!IsSequenceFirstElement(firstElement) && mustMatchFirst) continue;

            int sequenceLength = GetSequenceLength(firstElement);
            float confidence = sequenceLength == 0 ? 0 : Math.Min(1.0f, (float)inputLength / sequenceLength);
            SeqElement result = getFirstElements ? firstElement.FRST ?? firstElement : firstElement;
            if (matchClass is not null && !result.LinksFrom.Any(link => link.From?.HasAncestor(matchClass) == true)) continue;
            retVal.Add((result, confidence));
        }

        return retVal
            .GroupBy(x => x.seqNode)
            .Select(x => x.OrderByDescending(y => y.confidence).First())
            .OrderByDescending(x => x.confidence)
            .ThenByDescending(x => allowTrailingInput ? GetSequenceLength(x.seqNode) : 0)
            .ToList();
    }
}
