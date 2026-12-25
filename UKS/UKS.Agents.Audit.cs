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
using UKS.Helpers;

namespace UKS.Agents;

/// <summary>
/// Agent: looks through a store's content for what is malformed, whatever it is about (no language). It changes
/// nothing. A finding is a kind of problem and the Thought or link that has it; content that is well formed but
/// wrong (a cat that is a plant) is for a person to find.
/// </summary>
public static class AuditAgents
{
    /// <summary>One thing found: the kind of problem, and what has it.</summary>
    public sealed record Finding(string Problem, string Where);

    /// <summary>Everything malformed in a store's content, by kind of problem.</summary>
    public static IReadOnlyList<Finding> AuditContent(this UKS store)
    {
        ArgumentNullException.ThrowIfNull(store);
        var findings = new List<Finding>();
        List<Thought> thoughts;
        lock (store.AtomicThoughts) thoughts = store.AtomicThoughts.Where(thought => thought is not Link and not SeqElement).ToList();
        var stored = new HashSet<Thought>(thoughts, ReferenceEqualityComparer.Instance);
        foreach (Thought thought in thoughts)
        {
            CheckPlace(store, thought, findings);
            CheckFacts(store, thought, stored, findings);
        }
        CheckSequences(store, findings);
        return findings;
    }

    // Where a Thought is in the is-a tree.
    private static void CheckPlace(UKS store, Thought thought, List<Finding> findings)
    {
        IReadOnlyList<Thought> parents = thought.Parents;
        if (store.Labeled("Unknown") is Thought unknown && parents.Contains(unknown)) findings.Add(new("no class (under Unknown)", thought.Label));
        // The two roots: everything known, and the program's own modules.
        bool isRoot = ReferenceEquals(thought, store.Labeled("Thought")) || ReferenceEquals(thought, store.Labeled("BrainSim"));
        if (parents.Count == 0 && !isRoot) findings.Add(new("no parent", thought.Label));
        if (thought.Ancestors.Contains(thought)) findings.Add(new("is its own ancestor", thought.Label));
    }

    // What is stated of a Thought.
    private static void CheckFacts(UKS store, Thought thought, HashSet<Thought> stored, List<Finding> findings)
    {
        var facts = new List<Link>();
        foreach (Link link in thought.LinksTo)
        {
            if (link.LinkType is not Thought type) continue;
            if (RefersToDeleted(type, stored) || RefersToDeleted(link.To, stored))
                findings.Add(new("refers to a deleted Thought", Text(link)));
            if (link.To is not null and not Link && Expected(type, "expectsTarget") is Thought target && !IsOpen(link.To) && !link.To.HasAncestor(target))
                findings.Add(new($"target is not what the relationship expects ({target.Label})", Text(link)));
            if (Expected(type, "expectsSource") is Thought source && !IsOpen(thought) && !thought.HasAncestor(source))
                findings.Add(new($"source is not what the relationship expects ({source.Label})", Text(link)));
            if (type.Label is not ("is-a" or "hasProperty") && !link.LinksTo.Any(condition => condition.LinkType?.HasProperty("isConditional") == true))
                facts.Add(link);
        }
        for (int i = 0; i < facts.Count; i++)
            for (int j = i + 1; j < facts.Count; j++)
                if (store.LinksAreExclusive(facts[i], facts[j]))
                    findings.Add(new("two facts that can't both hold", $"{Text(facts[i])} and {Text(facts[j])}"));
    }

    // Whether a Thought, or a part of a link at any depth ([fido→thinks→[rover→is→hungry]]: rover), is no longer in the store.
    private static bool RefersToDeleted(Thought? part, HashSet<Thought> stored) => part switch
    {
        null or SeqElement => false,
        Link link => RefersToDeleted(link.From, stored) || RefersToDeleted(link.LinkType, stored) || RefersToDeleted(link.To, stored),
        _ => !stored.Contains(part),
    };

    // A sequence no Thought has, left behind when its owner went.
    private static void CheckSequences(UKS store, List<Finding> findings)
    {
        if (store.Labeled("VLU") is not Thought value) return;
        var firsts = new HashSet<SeqElement>(ReferenceEqualityComparer.Instance);
        foreach (Link link in value.LinksAsType)
            if (link.From is SeqElement { FRST: SeqElement first }) firsts.Add(first);
        foreach (SeqElement first in firsts)
        {
            bool owned = false;
            foreach (Link reference in first.LinksFrom)
            {
                Thought? source = reference.From;
                while (source is Link inner) source = inner.From;
                if (source is not null && !(source is SeqElement element && ReferenceEquals(element.FRST, first))) owned = true;
            }
            if (!owned) findings.Add(new("a sequence nothing has", string.Join(" ", store.FlattenSequence(first).Select(part => part.Label))));
        }
    }

    // What a relationship type, or the nearest type it descends from, expects of its source or target, if anything.
    private static Thought? Expected(Thought type, string expectation)
    {
        foreach (Thought ancestor in type.AncestorsWithSelf())
            if (ancestor.GetTargetOfFirstLinkOfType(expectation) is Thought expected) return expected;
        return null;
    }

    private static bool IsOpen(Thought thought) => thought.HasProperty("isWildcard");

    /// <summary>A Thought or link as text, links inside links written out.</summary>
    public static string Text(Thought? thought) => thought switch
    {
        null => "",
        Link link => link.To is null ? $"[{Text(link.From)}→{link.LinkType?.Label}]" : $"[{Text(link.From)}→{link.LinkType?.Label}→{Text(link.To)}]",
        _ => thought.Label,
    };
}
