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
