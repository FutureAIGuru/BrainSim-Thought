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

// Entailment between relationship types: knowledge, not code, that one type follows from another
// whatever the relationship is. [??.ongoing->entails->??]: what is happening happens (chases.ongoing
// gives chases). [??->entails->??.can]: what happens can happen (chases gives chases.can). The ?? of a
// rule stands for the same type parts on both sides, in the order a dotted label composes them
// (was.chases.can.NOT), so chases.can.NOT (can't chase) is not chases.NOT.can (can not-chase).
// A fixed part of a rule stands for its descendants too ([??.number->entails->??]: having 4 is having), except where
// another rule names the part itself ([??.0->entails->??.NOT]: having 0 is not having).
// A query that asks for a type (GetAttributes' filter, FindLinks, ApplyTestAction) accepts a known link whose
// type entails the one asked, as a new, unstored link of the entailed type, like an inherited one: the crawl
// applies the rules where it meets the link (DecideLink, UKS.Query.Crawl.cs); GetEvidence gives the path to the
// link it came from, then the rules used. Nothing entailed is stored.
public partial class UKS
{
    // How many rules one entailment may chain (was.chases.ongoing → was.chases → chases.can).
    private const int MaxEntailmentSteps = 4;

    private sealed record EntailmentRule(List<Thought> If, List<Thought> Then, Link Rule);

    // The core entailments of time, modality and number, in a new store and in an older saved one. ongoing (an
    // aspect: happening now) is the core's, like can and was; a host may place it in its own class.
    private void AddEntailmentKnowledge()
    {
        AddStatement("entails", "is-a", "LinkType");
        if (Labeled("ongoing") is null) AddStatement("ongoing", "is-a", "linkTypeModifier");
        AddStatement("??.ongoing", "entails", "??");
        AddStatement("??", "entails", "??.can");
        AddStatement("was.??", "entails", "??.can");
        AddStatement("??.can.NOT", "entails", "??.NOT");
        if (Labeled("number") is null) return;
        AddStatement("??.number", "entails", "??");
        AddStatement("??.0", "entails", "??.NOT");
        if (Labeled("none") is not null) AddStatement("??.none", "entails", "??.NOT");
    }

    // The rules: entails links between type patterns, each with one ?? (the wildcard or a compound of it).
    private List<EntailmentRule> EntailmentRules()
    {
        var rules = new List<EntailmentRule>();
        if (Labeled("entails") is not Thought entails || Labeled("??") is not Thought wildcard) return rules;
        foreach (Thought pattern in wildcard.Children.Prepend(wildcard))
            foreach (Link rule in pattern.LinksTo)
                if (ReferenceEquals(rule.LinkType, entails) && rule.To is Thought then &&
                    PartsOf(pattern) is List<Thought> ifParts && PartsOf(then) is List<Thought> thenParts &&
                    ifParts.Count(part => ReferenceEquals(part, wildcard)) == 1 &&
                    thenParts.Count(part => ReferenceEquals(part, wildcard)) == 1)
                    rules.Add(new EntailmentRule(ifParts, thenParts, rule));
        return rules;
    }

    // A type's parts in the order its label composes them; a plain type is its only part.
    private List<Thought>? PartsOf(Thought type)
    {
        string[] labels = type.Label.Split('.');
        if (labels.Length == 1) return [type];
        var parts = new List<Thought>();
        foreach (string label in labels)
        {
            if (Labeled(label) is not Thought part) return null;
            parts.Add(part);
        }
        return parts;
    }

    // What a rule's ?? stands for in a type: the parts between the pattern's fixed parts before and
    // after it (??.can in chases.can: chases). Null if the pattern doesn't fit, or ?? would be nothing.
    private List<Thought>? Bind(List<Thought> pattern, List<Thought> parts)
    {
        Thought? wildcard = Labeled("??");
        int at = pattern.FindIndex(part => ReferenceEquals(part, wildcard));
        List<Thought> before = pattern[..at], after = pattern[(at + 1)..];
        if (parts.Count <= before.Count + after.Count) return null;
        for (int i = 0; i < before.Count; i++)
            if (!parts[i].HasAncestor(before[i])) return null;
        for (int i = 0; i < after.Count; i++)
            if (!parts[parts.Count - after.Count + i].HasAncestor(after[i])) return null;
        return parts[before.Count..(parts.Count - after.Count)];
    }

    // The rules that apply to a type, with what ?? stands for in each: not one that fits only by a class of a part
    // (number, for 0) where another of the same shape names the part itself.
    private List<(EntailmentRule Rule, List<Thought> Bound)> RulesFor(List<Thought> parts, List<EntailmentRule> rules)
    {
        var fitting = new List<(EntailmentRule Rule, List<Thought> Bound)>();
        foreach (EntailmentRule rule in rules)
            if (Bind(rule.If, parts) is List<Thought> bound) fitting.Add((rule, bound));
        Thought? wildcard = Labeled("??");
        bool NamesItsParts(EntailmentRule rule) => rule.If.All(part => ReferenceEquals(part, wildcard) || parts.Contains(part));
        bool SameShape(EntailmentRule one, EntailmentRule other) => one.If.Count == other.If.Count &&
            one.If.FindIndex(part => ReferenceEquals(part, wildcard)) == other.If.FindIndex(part => ReferenceEquals(part, wildcard));
        var applying = new List<(EntailmentRule Rule, List<Thought> Bound)>();
        foreach (var candidate in fitting)
        {
            bool excepted = false;
            if (!NamesItsParts(candidate.Rule))
                foreach (var other in fitting)
                    if (NamesItsParts(other.Rule) && SameShape(candidate.Rule, other.Rule)) excepted = true;
            if (!excepted) applying.Add(candidate);
        }
        return applying;
    }

    // A pattern with its ?? replaced by what it stands for.
    private List<Thought> Substitute(List<Thought> pattern, List<Thought> bound)
    {
        Thought? wildcard = Labeled("??");
        return pattern.SelectMany(part => ReferenceEquals(part, wildcard) ? bound : [part]).ToList();
    }

    // Every type a type entails, nearest first, with the rules that lead there. A part a type already
    // has is not added again (chases.can does not entail chases.can.can).
    private IEnumerable<(List<Thought> Parts, List<Link> Rules)> Entailments(Thought type, List<EntailmentRule> rules)
    {
        if (PartsOf(type) is not List<Thought> start) yield break;
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { TypeLabel(start) };
        var frontier = new List<(List<Thought> Parts, List<Link> Rules)> { (start, []) };
        for (int step = 0; step < MaxEntailmentSteps && frontier.Count > 0; step++)
        {
            var next = new List<(List<Thought> Parts, List<Link> Rules)>();
            foreach (var (parts, used) in frontier)
                foreach (var (rule, bound) in RulesFor(parts, rules))
                {
                    List<Thought> entailed = Substitute(rule.Then, bound);
                    if (entailed.Distinct().Count() != entailed.Count || !seen.Add(TypeLabel(entailed))) continue;
                    var reached = (entailed, used.Append(rule.Rule).ToList());
                    yield return reached;
                    next.Add(reached);
                }
            frontier = next;
        }
    }

    private static string TypeLabel(List<Thought> parts) => string.Join(".", parts.Select(part => part.Label));

    // A type answers the one asked if each part is, or descends from, the asked part in its place:
    // chases.can answers Action.can.
    private static bool Answers(List<Thought> parts, List<Thought> asked) =>
        parts.Count == asked.Count && parts.Select((part, i) => part.HasAncestor(asked[i])).All(fits => fits);
}
