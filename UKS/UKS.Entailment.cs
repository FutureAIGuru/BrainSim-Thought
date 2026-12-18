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

// Entailment between relationship types: knowledge, not code, that one type follows from another
// whatever the relationship is. [??.ongoing->entails->??]: what is happening happens (chases.ongoing
// gives chases). [??->entails->??.can]: what happens can happen (chases gives chases.can). The ?? of a
// rule stands for the same type parts on both sides, in the order a dotted label composes them
// (was.chases.can.NOT), so chases.can.NOT (can't chase) is not chases.NOT.can (can not-chase).
// A query (ApplyTestAction) accepts a known link whose type entails the one asked, as a new, unstored
// link of the entailed type, like an inherited one; GetEvidence gives the link it came from, then the
// rules used. Nothing entailed is stored.
public partial class UKS
{
    // How many rules one entailment may chain (was.chases.ongoing → was.chases → chases.can).
    private const int MaxEntailmentSteps = 4;

    // A result a query entailed: the known link it came from and the rules used, in order.
    private sealed record Entailment(Link Source, IReadOnlyList<Link> Rules);
    private readonly ConditionalWeakTable<Link, Entailment> entailedResults = new();

    private sealed record EntailmentRule(List<Thought> If, List<Thought> Then, Link Rule);

    // The core entailments of time and modality, in a new store and in an older saved one. ongoing (an
    // aspect: happening now) is the core's, like can and was; a host may place it in its own class.
    private void AddEntailmentKnowledge()
    {
        AddStatement("entails", "is-a", "LinkType");
        if (Labeled("ongoing") is null) AddStatement("ongoing", "is-a", "linkTypeModifier");
        AddStatement("??.ongoing", "entails", "??");
        AddStatement("??", "entails", "??.can");
        AddStatement("was.??", "entails", "??.can");
        AddStatement("??.can.NOT", "entails", "??.NOT");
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
        if (!before.Select((part, i) => ReferenceEquals(part, parts[i])).All(same => same)) return null;
        if (!after.Select((part, i) => ReferenceEquals(part, parts[parts.Count - after.Count + i])).All(same => same)) return null;
        return parts[before.Count..(parts.Count - after.Count)];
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
                foreach (EntailmentRule rule in rules)
                {
                    if (Bind(rule.If, parts) is not List<Thought> bound) continue;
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

    /// <summary>
    /// The links that known links entail for a query of a type: for each known link, the first type it
    /// entails that answers the type asked, as a new, unstored link of that type (made, if no Thought has
    /// its label yet, like a counted has.10), recorded for <see cref="GetEvidence"/>.
    /// </summary>
    private List<Link> Entailed(IEnumerable<Link> known, Thought asked)
    {
        var results = new List<Link>();
        List<EntailmentRule> rules = EntailmentRules();
        if (rules.Count == 0 || PartsOf(asked) is not List<Thought> askedParts) return results;
        foreach (Link link in known)
        {
            if (link.LinkType is not Thought type || link.From is null) continue;
            foreach (var (parts, used) in Entailments(type, rules))
            {
                if (!Answers(parts, askedParts)) continue;
                string label = TypeLabel(parts);
                Thought? entailedType = Labeled(label) ?? GetOrAddThought(label);
                if (entailedType is null) break;
                if (results.Any(result => result.From == link.From && result.LinkType == entailedType && result.To == link.To)) break;
                var result = new Link(link.From, entailedType, link.To) { Weight = link.Weight };
                entailedResults.AddOrUpdate(result, new Entailment(link, used));
                results.Add(result);
                break;
            }
        }
        return results;
    }

    // The evidence for an entailed result: the known link's, then the rules (GetEvidence).
    private List<Link>? EntailmentEvidence(Link attribute)
    {
        if (!entailedResults.TryGetValue(attribute, out Entailment? entailment)) return null;
        List<Link> evidence = GetEvidence(entailment.Source).ToList();
        if (evidence.Count == 0) evidence.Add(entailment.Source);
        evidence.AddRange(entailment.Rules);
        return evidence;
    }
}
