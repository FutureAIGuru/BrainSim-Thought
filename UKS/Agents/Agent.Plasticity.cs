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
/// How tentative links learn (PlasticityAgents): the weight a new one starts at, how much each confirmation
/// adds, how much each relevant miss keeps, the weight below which a link is forgotten, the most it can
/// reach, and when one link of a source and type has won (its rivals under the discard weight go).
/// </summary>
public sealed record PlasticityRules(
    float InitialWeight = 0.1f,
    float Reinforcement = 0.1f,
    float DecayFactor = 0.9f,
    float PruneThreshold = 0.05f,
    float MaximumWeight = 1f,
    float ConsolidationThreshold = 0.9f,
    float DiscardThreshold = 0.5f)
{
    /// <summary>The rules ModuleVisualInput's word meanings were tuned with.</summary>
    public static PlasticityRules Default { get; } = new();
}

/// <summary>
/// Learning by repetition, for any kind of link (generalized from ModuleVisualInput's word meanings): a guess
/// is a plastic link at a low weight; each time it is seen again it is reinforced, each time it was relevant
/// and not seen it decays, a link that decays far enough is forgotten, and once one link of a source and type
/// has won, its weak rivals go. A winner stays plastic: nothing learned is permanent. A link that is not
/// plastic (stated knowledge) is never changed. An agent uses only the public UKS API.
/// </summary>
public static class PlasticityAgents
{
    /// <summary>
    /// A guess: the link [from → linkType → to], made plastic at the initial weight if it is new, reinforced if
    /// it is a plastic link already. A link known (not plastic) is returned unchanged.
    /// </summary>
    /// <returns>The link, or null if it couldn't be made.</returns>
    public static Link? Hypothesize(this UKS store, Thought from, ThoughtRef linkType, ThoughtRef to, PlasticityRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(from);
        rules ??= PlasticityRules.Default;
        Link? link = from.HasLink(linkType, to);
        if (link is not null)
        {
            if (link.IsPlastic) Reinforce(link, rules);
            return link;
        }
        link = from.AddLink(linkType, to);
        if (link is null) return null;
        link.IsPlastic = true;
        link.MaxWeight = Math.Max(rules.MaximumWeight, 0.01f);
        link.Weight = Math.Clamp(rules.InitialWeight, 0, link.MaxWeight);
        return link;
    }

    /// <summary>
    /// One observation. Each supported plastic link is reinforced; each relevant plastic link that was not
    /// supported decays (only relevant misses count: a link is not weakened by input that has nothing to do
    /// with it); links that fall below the prune threshold are removed; and where one link of a source and type
    /// has passed the consolidation threshold, its rivals under the discard threshold are removed.
    /// </summary>
    /// <returns>The number of links whose weight changed or that were removed.</returns>
    public static int Observe(this UKS store, IEnumerable<Link> supported, IEnumerable<Link> relevant, PlasticityRules? rules = null)
    {
        rules ??= PlasticityRules.Default;
        var confirmed = new HashSet<Link>(supported ?? [], ReferenceEqualityComparer.Instance);
        var touched = new HashSet<Link>(ReferenceEqualityComparer.Instance);
        int changes = 0;
        foreach (Link link in confirmed.Where(link => link.IsPlastic))
        {
            Reinforce(link, rules);
            touched.Add(link);
            changes++;
        }
        foreach (Link link in (relevant ?? []).Where(link => link.IsPlastic && !confirmed.Contains(link)).Distinct())
        {
            link.Weight *= Math.Clamp(rules.DecayFactor, 0, 1);
            touched.Add(link);
            changes++;
        }
        foreach (Link weak in touched.Where(link => link.Weight < Math.Max(0, rules.PruneThreshold)).ToList())
        {
            weak.From?.RemoveLink(weak);
            touched.Remove(weak);
        }
        changes += Consolidate(touched, rules);
        return changes;
    }

    /// <summary>
    /// Learns what symbols stand for from what is attended while they occur (words heard while a dog is seen).
    /// Each symbol is at first linked to everything attended, tentatively. After that a link is reinforced when
    /// its symbol occurs while its target is attended, and decays when one occurs without the other, so the
    /// links that survive are the ones experience keeps confirming. Nothing here knows about language: symbols and targets
    /// are any Thoughts.
    /// </summary>
    /// <param name="store">The UKS.</param>
    /// <param name="symbols">What occurred (the words of a phrase).</param>
    /// <param name="linkType">The link from a symbol to what it stands for (means).</param>
    /// <param name="attended">What is attended: the thing itself and any classes it is recognized as.</param>
    /// <param name="vocabulary">The symbols that could have occurred: one of these that stands for something attended
    /// and did not occur is a miss. Null for every symbol; a language's own words, so that hearing French doesn't
    /// weaken English.</param>
    /// <param name="rules">How links learn.</param>
    /// <returns>The number of links made, changed or removed.</returns>
    public static int Associate(this UKS store, IEnumerable<Thought> symbols, ThoughtRef linkType, IEnumerable<Thought> attended,
        IEnumerable<Thought>? vocabulary = null, PlasticityRules? rules = null)
    {
        ArgumentNullException.ThrowIfNull(symbols);
        ArgumentNullException.ThrowIfNull(attended);
        var occurring = new HashSet<Thought>(symbols, ReferenceEqualityComparer.Instance);
        var targets = new HashSet<Thought>(attended, ReferenceEqualityComparer.Instance);
        HashSet<Thought>? possible = vocabulary is null ? null : new(vocabulary, ReferenceEqualityComparer.Instance);
        Thought? type = linkType.Find(store);
        if (type is null || occurring.Count == 0 || targets.Count == 0) return 0;

        List<Link> supported = new(), missed = new();
        int made = 0;
        foreach (Thought symbol in occurring)
        {
            // What the symbol stood for and is not here.
            foreach (Link link in symbol.LinksTo)
                if (link.LinkType == type && link.To is not null && !targets.Contains(link.To)) missed.Add(link);
            foreach (Thought target in targets)
            {
                if (symbol.HasLink(type, target) is Link known) supported.Add(known);
                else if (store.Hypothesize(symbol, type, target, rules) is not null) made++;
            }
        }
        // What is here and was not named by a symbol that stands for it.
        foreach (Thought target in targets)
            foreach (Link link in target.LinksFrom)
                if (link.LinkType == type && link.From is not null && !occurring.Contains(link.From) &&
                    possible?.Contains(link.From) != false) missed.Add(link);
        return made + store.Observe(supported, missed, rules);
    }

    private static void Reinforce(Link link, PlasticityRules rules)
    {
        link.MaxWeight = Math.Max(rules.MaximumWeight, 0.01f);
        link.Weight = Math.Clamp(link.Weight + Math.Max(0, rules.Reinforcement), 0, link.MaxWeight);
    }

    // Once a link of a source and type has won, its weak plastic rivals go.
    private static int Consolidate(IEnumerable<Link> touched, PlasticityRules rules)
    {
        int removed = 0;
        foreach (var group in touched.Where(link => link.From is not null && link.LinkType is not null)
            .GroupBy(link => (link.From!, link.LinkType!)))
        {
            var (from, type) = group.Key;
            List<Link> rivals = from.LinksTo.Where(link => link.LinkType == type && link.IsPlastic).ToList();
            if (!rivals.Any(link => link.Weight >= Math.Max(0, rules.ConsolidationThreshold))) continue;
            foreach (Link weak in rivals.Where(link => link.Weight < Math.Max(0, rules.DiscardThreshold)).ToList())
            {
                from.RemoveLink(weak);
                removed++;
            }
        }
        return removed;
    }
}
