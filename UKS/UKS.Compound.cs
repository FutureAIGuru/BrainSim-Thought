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

// Compound relationships (COMPOUND.md): a link whose source or target is a link, [Fido→thinks→[Rover→is→hungry]] or
// [[Fido→chases→cat]→located→yard].
// Finding: a compound is matched part by part, and an open part (??, or none) matches anything, at any depth.
// Mentions: a link inside another that is not itself stated (Rover is not said to be hungry) is on neither Rover's nor
// hungry's links. The link that holds it is instead among the Thoughts' MentionedIn: kept apart, so that no query
// takes what is only mentioned as a fact.
// Beliefs: what is held possible, [Rover→is.?→hungry], can itself be stored, among Rover's own links: no query takes a
// possibility as a fact. It is one Thought whoever thinks it ([Fido→thinks→it], [Spot→thinks→it]), and goes with the
// last link that holds it.
public partial class UKS
{
    #region Matching

    // Whether a part of a link fits the same part of a pattern.
    private bool Fits(Thought? part, Thought? pattern)
    {
        if (pattern is null || ReferenceEquals(part, pattern)) return true;
        if (part is null) return false;
        if (IsWildcard(pattern))
        {
            // ??.color takes only a color; ?? itself takes anything.
            if (!ReferenceEquals(pattern, Labeled("??")))
                foreach (Thought wildcardClass in pattern.Parents)
                    if (!IsWildcard(wildcardClass) && !part.HasAncestor(wildcardClass)) return false;
            return true;
        }
        return part is Link link && pattern is Link asked && link.LinkType is not null &&
            TypeFits(link.LinkType, asked.LinkType) && Fits(link.From, asked.From) && Fits(link.To, asked.To);
    }

    // Inside a compound a type fits itself, and what is only held possible (is.?) fits the relationship asked about (is).
    private bool TypeFits(Thought type, Thought? asked) =>
        asked is null || IsWildcard(asked) || ReferenceEquals(type, asked) || ReferenceEquals(GetAssertionLinkType(type), asked);

    // A pattern or part of one (a template's meaning), not something known.
    private static bool HasOpenPart(Thought? part) =>
        part is Link link ? HasOpenPart(link.From) || HasOpenPart(link.To) : part is not null && IsWildcard(part);

    /// <summary>
    /// The links a pattern with a compound source or target finds. With <paramref name="exactly"/> the type must be
    /// the one asked, not a descendant; in either case a link whose type entails it counts.
    /// </summary>
    private List<Link> FindCompound(Thought? from, Thought type, Thought? to, Thought? filterTarget, bool exactly)
    {
        var results = new List<Link>();
        // A source that is a Thought, or one stored link: all that is known of it, as for any query.
        Thought? known = from is Link asked ? HasOpenPart(asked) || asked.From is null || asked.LinkType is null ? null
            : GetLink(asked.From, asked.LinkType, asked.To) : from;
        if (known is not null)
            foreach (Link link in Query(known, new Link(this) { LinkType = type, To = filterTarget }, 0, exactly: false))
                if ((!exactly || ReferenceEquals(link.LinkType, type)) && Fits(link.To, to)) results.Add(link);
        if (from is not null and not Link) return results;

        // Else every link of the type whose parts fit.
        var candidates = new List<Link>(FindLinksOfType(type, filterTarget));
        if (!exactly)
            foreach (Thought special in type.Descendants)
                if (!special.HasProperty("isPossible") && !special.HasProperty("setRelationship")) candidates.AddRange(special.LinksAsType);
        foreach (Link link in candidates)
        {
            if (ReferenceEquals(link.From, known) && known is not null) continue;  // decided above
            if (HasOpenPart(link) || HasConditions(link) || !Fits(link.From, from) || !Fits(link.To, to)) continue;
            if (filterTarget is not null && link.To?.HasAncestor(filterTarget) != true) continue;
            if (!results.Contains(link)) results.Add(link);
        }
        return results;
    }

    #endregion

    #region Mentions

    /// <summary>
    /// Enters a stored link among what its parts are mentioned in: the parts of a link inside it that is not itself
    /// stated. A stated one needs none: it is on its own source and target.
    /// </summary>
    internal static void AddMentions(Link holder)
    {
        foreach (Thought? operand in new[] { holder.From, holder.To })
            if (operand is Link inner && !inner.IsStored)
                foreach (Thought part in PartsInside(inner)) part.AddMention(holder);
    }

    /// <summary>
    /// Takes a link removed from the store out of what its parts are mentioned in. A link that was only inside it goes
    /// too: its label is given back.
    /// </summary>
    internal void RemoveMentions(Link holder)
    {
        foreach (Thought? operand in new[] { holder.From, holder.To })
        {
            if (operand is not Link inner) continue;
            foreach (Thought part in PartsInside(inner)) part.RemoveMention(holder);
            // A possibility nobody holds any more. (A rule's parts are the rule's; undoing removes what it added itself.)
            if (!undoing && inner.IsStored && inner.LinkType?.HasProperty("isPossible") == true && !IsClauseLinkType(holder.LinkType) &&
                inner.LinksFrom.Count == 0 && inner.LinksTo.Count == 0)
                inner.From?.RemoveLink(inner);
            else ForgetIfUnused(inner);
        }
    }

    private void ForgetIfUnused(Link inner)
    {
        if (inner.IsStored || inner.LinksFrom.Count > 0 || inner.LinksTo.Count > 0 || inner.MentionedIn.Count > 0) return;
        if (ReferenceEquals(Labeled(inner.Label), inner)) UnindexLabel(inner.Label);
        TrackMortality(inner, forget: true);
        if (inner.From is Link source) ForgetIfUnused(source);
        if (inner.To is Link target) ForgetIfUnused(target);
    }

    // The Thoughts a link is made of, each once; a stated link inside it is one part.
    private static HashSet<Thought> PartsInside(Link link)
    {
        var parts = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        void Collect(Link inner)
        {
            foreach (Thought? part in new[] { inner.From, inner.LinkType, inner.To })
                if (part is not null && parts.Add(part) && part is Link nested && !nested.IsStored) Collect(nested);
        }
        Collect(link);
        return parts;
    }

    // Enters every stored link's mentions, once a loaded file is wired.
    private void AddAllMentions()
    {
        List<Thought> thoughts;
        lock (AtomicThoughts) thoughts = AtomicThoughts.ToList();
        var links = new HashSet<Link>(ReferenceEqualityComparer.Instance);
        void Enter(Link link)
        {
            if (!links.Add(link)) return;
            AddMentions(link);
            foreach (Link about in link.LinksTo) Enter(about);
        }
        foreach (Thought thought in thoughts)
        {
            if (thought is Link { IsStored: true } stored) Enter(stored);
            foreach (Link link in thought.LinksTo) Enter(link);
        }
    }

    // What was said of a deleted Thought goes with it. A remembered value leaves its place in the sequence ("--").
    internal void DeleteMentions(Thought deleted)
    {
        foreach (Link holder in deleted.MentionedIn)
            if (holder.LinkType == VluType && holder.To is Link remembered) ReplaceDeletedSequenceValues(remembered);
            else holder.From?.RemoveLink(holder);
    }

    // A link with a Thought replaced by another wherever it is inside it (Merge).
    private Thought? Replaced(Thought? part, Thought old, Thought replacement)
    {
        if (ReferenceEquals(part, old)) return replacement;
        if (part is not Link { IsStored: false } link) return part;
        return new Link(this)
        {
            From = Replaced(link.From, old, replacement),
            LinkType = Replaced(link.LinkType, old, replacement),
            To = Replaced(link.To, old, replacement),
            Weight = link.Weight,
        };
    }

    #endregion

    #region History

    /// <summary>
    /// The past values <see cref="AddStatementRecordingHistory"/> remembered, newest first for each source: links of
    /// the type or a descendant of it (was.located), each once. An empty source or target, or a wildcard, matches any.
    /// </summary>
    public IReadOnlyList<Link> GetHistory(ThoughtRef source, ThoughtRef linkType, ThoughtRef target)
    {
        Thought? type = linkType.Find(this), from = source.Find(this), to = target.Find(this);
        if (type is null || from is null && !source.IsEmpty || to is null && !target.IsEmpty) return new List<Link>();
        var results = new List<Link>();
        foreach (Thought subject in from is not null && !IsWildcard(from) ? [from] : RemembererOf(type, to))
        {
            var visited = new HashSet<SeqElement>(ReferenceEqualityComparer.Instance);
            for (var cell = subject.HasLink("events")?.To as SeqElement; cell is not null && visited.Add(cell); cell = cell.NXT)
                if (cell.VLU is Link { LinkType: Thought pastType } past && pastType.HasAncestor(type) && Fits(past.To, to) && !results.Contains(past))
                    results.Add(past);
        }
        return results;
    }

    // The Thoughts whose history mentions a target, or else a type.
    private List<Thought> RemembererOf(Thought type, Thought? to)
    {
        var mentions = new List<Link>();
        if (to is not null && !IsWildcard(to)) mentions.AddRange(to.MentionedIn);
        else
        {
            mentions.AddRange(type.MentionedIn);
            foreach (Thought special in type.Descendants) mentions.AddRange(special.MentionedIn);
        }
        var subjects = new List<Thought>();
        foreach (Link holder in mentions)
            if (holder.From is SeqElement && holder.To is Link { From: Thought subject } && !subjects.Contains(subject)) subjects.Add(subject);
        return subjects;
    }

    #endregion
}
