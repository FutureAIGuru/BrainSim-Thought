#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS.Helpers;

namespace UKS.Agents;

/// <summary>
/// The inflector's bubbler: a change that many pairs of sequences show (dog, dogs) becomes a template on their
/// class. An experiment local to InflectionAgent (moved here from the UKS's SequenceAgents on 2026-12-27); it uses
/// only the public UKS API.
/// </summary>
internal static class ExampleBubbler
{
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
    public static IReadOnlyList<Link> BubbleExamples(this UKS store,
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
    /// Applies a bubbled template (<see cref="BubbleExamples"/>) to a sequence: a noun's hasPlural makes
    /// w u g into w u g s; backward, w u g s into w u g. The class's own template is used, else the one its nearest
    /// ancestor has. A Thought's own relationship (mouse, mice) is an exception the caller looks for first.
    /// </summary>
    /// <param name="store">The UKS.</param>
    /// <param name="linkType">The relationship (hasPlural).</param>
    /// <param name="kind">The class, or a member of it (noun, w:dog).</param>
    /// <param name="values">The sequence.</param>
    /// <param name="backward">True to go from the relationship's target to its source.</param>
    /// <returns>The other sequence, or null if there is no template or the sequence doesn't fit it.</returns>
    public static IReadOnlyList<Thought>? ApplyExampleTemplate(this UKS store, Thought linkType, Thought kind,
        IReadOnlyList<Thought> values, bool backward = false)
    {
        if (store.GetExampleTemplate(linkType, kind) is not Link template) return null;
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
    public static Link? GetExampleTemplate(this UKS store, Thought linkType, Thought kind)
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
}
