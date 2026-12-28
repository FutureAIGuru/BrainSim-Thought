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

// Statements: storing links. AddStatement is the one way a link is written (an identical link is
// reused and strengthened; a contradicted one is weakened); GetLink finds a stored link.
public partial class UKS
{
    /// <summary>
    /// Adds the statement [source → linkType → target], e.g. <c>AddStatement("Fido", "is-a", "dog")</c>.
    /// An identical stored link is reused, strengthened and fired. A conflicting link of the source
    /// (<see cref="LinksAreExclusive"/>) is weakened, and removed when its weight reaches 0 or when it is the
    /// negation of the new one. Each operand is a Thought or a label: an unknown label creates the Thought, under LinkType
    /// for the link type and under Unknown otherwise.
    /// </summary>
    /// <param name="source">The source.</param>
    /// <param name="linkType">The link type.</param>
    /// <param name="target">The target; may be empty (<c>default</c>).</param>
    /// <param name="label">Optional label for the link.</param>
    /// <returns>The link, or null if the source or link type is empty.</returns>
    public Link? AddStatement(ThoughtRef source, ThoughtRef linkType, ThoughtRef target, string label = "")
    {
        Thought? from = source.GetOrAdd(this, "Unknown");
        Thought? type = from is null ? null : linkType.GetOrAdd(this, "LinkType", from);
        if (from is null || type is null) return null; // nothing is created for a rejected statement
        Thought? to = target.GetOrAdd(this, "Unknown");

        // What a more specific statement already says displaces nothing (a dog has 4 legs: a dog has legs).
        if (string.IsNullOrEmpty(label) && AlreadySaid(from, type, to) is Link said)
        {
            said.Fire();
            return said;
        }

        Link? labeledLink = string.IsNullOrEmpty(label) ? null : Labeled(label) as Link;
        bool isUnwiredPlaceholder = labeledLink is not null && labeledLink.From is null;
        Link? wired = labeledLink is not null && ReferenceEquals(labeledLink.From, from) &&
            ReferenceEquals(labeledLink.LinkType, type) && ReferenceEquals(labeledLink.To, to)
            ? labeledLink : GetLink(from, type, to);

        from.Fire();
        type.Fire();
        to?.Fire();

        if (wired is not null && !isUnwiredPlaceholder)
        {
            WeakenConflictingLinks(from, wired);
            wired.Fire();
            return wired;
        }

        Link lnk = isUnwiredPlaceholder ? labeledLink! : CreateTheLink(from, type, to);
        if (isUnwiredPlaceholder)
        {
            lnk.From = from;
            lnk.LinkType = type;
            lnk.To = to;
        }

        if (lnk.From?.Label == "") lnk.From.AddDefaultLabel();
        if (lnk.To?.Label == "") lnk.To.AddDefaultLabel();
        if (!string.IsNullOrEmpty(label))
            lnk.Label = label.Trim();

        WeakenConflictingLinks(from, lnk);

        WriteTheLink(lnk);
        lnk.Fire();
        ApplyDefaultTimeToLive(lnk);
        if (lnk.LinkType is not null && HasProperty(lnk.LinkType, "isCommutative"))
        {
            Link rReverse = new Link(lnk.To!, lnk.LinkType!, lnk.From!);
            WriteTheLink(rReverse);
        }

        //if this is adding a child link, remove any Unknown parent
        ClearExtraneousParents(lnk.From);
        ClearExtraneousParents(lnk.To);
        ClearExtraneousParents(lnk.LinkType);

        return lnk;
    }

    // The stored link that already says a statement which would displace it: a counted one ([dog→has.4→leg], own or
    // inherited) whose type entails the statement's.
    private Link? AlreadySaid(Thought from, Thought type, Thought? to)
    {
        if (to is null or Link || from is Link || Labeled("number") is not Thought number) return null;
        bool isCounted = false;
        foreach (Thought special in type.Children)
            if (special.HasAncestor(number)) isCounted = true;
        if (!isCounted || type.HasAncestor(number) || GetLink(from, type, to) is not null) return null;
        var stated = new Link(from, type, to);
        foreach (Link known in Query(from, null, 0, exactly: false))
            if (ReferenceEquals(known.To, to) && known.LinkType!.HasAncestor(number) && LinksAreExclusive(stated, known) &&
                EntailedType(known.LinkType, type, new EntailmentContext(EntailmentRules())) is not null)
                return GetEvidence(known).LastOrDefault() ?? known;
        return null;
    }

    /// <summary>
    /// The stored link [from → linkType → to], or null if there is none or a label is unknown. An empty
    /// <paramref name="to"/> means a link with no target. Only the link itself counts, not inheritance.
    /// </summary>
    public Link? GetLink(ThoughtRef from, ThoughtRef linkType, ThoughtRef to)
    {
        Thought? source = from.Find(this), type = linkType.Find(this), target = to.Find(this);
        if (source is null || type is null || (target is null && !to.IsEmpty)) return null;
        //create a temporary link
        Link r = new(this) { From = source, LinkType = type, To = target };
        //see if it already exists
        return GetLink(r);
    }

    // The stored link that a prototype (an unstored link with the same source, type and target) stands for.
    internal Link? GetLink(Link r)
    {
        if (r.From is null) return null;
        foreach (Link r1 in r.From.LinksTo)
        {
            if (LinksAreEqual(r, r1)) return r1;
        }
        return null;
    }

    // The same connection, optionally ignoring the sources (two query results from different
    // sources that say the same thing).
    private static bool LinksAreEqual(Link r1, Link r2, bool ignoreSource = true) =>
        ReferenceEquals(r1.LinkType, r2.LinkType) && Link.SameConnection(r1.To, r2.To) &&
        (ignoreSource || Link.SameConnection(r1.From, r2.From));

    private Link CreateTheLink(Thought source, Thought linkType, Thought? target)
    {
        Thought? inverseType1 = CheckForInverse(linkType);
        //if this link has an inverse, switcheroo so we are storing consistently in one direction
        if (inverseType1 is not null)
        {
            (source, target) = (target!, source);
            linkType = inverseType1;
        }

        Link r = new(this)
        { From = source, LinkType = linkType, To = target };
        return r;
    }

    private void WeakenConflictingLinks(Thought newSource, Link newLink)
    {
        if (newSource is null || newLink is null) return;

        List<Link> existingLinks = newSource.LinksTo.ToList();
        for (int i = 0; i < existingLinks.Count; i++)
        {
            Link existingLink = existingLinks[i];
            if (Link.SameConnection(existingLink, newLink))
            {
                newLink.Weight += (1 - newLink.Weight) / 4.0f;
                newLink.Fire();
            }
            else if (LinksAreExclusive(newLink, existingLink))
            {
                if (existingLink.LinkType is not null &&
                    newLink.LinkType?.Children.Contains(existingLink.LinkType) == true && existingLink.LinkType.HasProperty("isNegative"))
                {
                    existingLink.From?.RemoveLink(existingLink);
                }
                else if (newLink.LinkType is not null && existingLink.LinkType?.Children.Contains(newLink.LinkType) == true && newLink.LinkType.HasProperty("isNegative"))
                {
                    existingLink.From?.RemoveLink(existingLink);
                }
                else
                {

                    if (newLink.Weight == 1 && existingLink.Weight == 1)
                        existingLink.Weight = .5f;
                    else
                        existingLink.Weight = Math.Clamp(existingLink.Weight - .2f, -1, 1);
                    if (existingLink.Weight <= 0)
                        newSource.RemoveLink(existingLink);
                }
            }
        }
    }

    void ClearExtraneousParents(Thought? t)
    {
        if (t is null) return;

        bool reconnectNeeded = t.HasAncestor("Thought");
        Thought? unknown = Labeled("Unknown");
        if (t.Parents.Count > 1 && unknown is not null)
            t.RemoveParent(unknown);
        if (t.Parents.Count > 1 && !t.Parents.Contains(Labeled("ActiveThought")!) || t.Parents.Count > 2)
            t.RemoveParent("Object");
        if (reconnectNeeded && !t.HasAncestor("Thought") && unknown is not null)
            t.AddParent(unknown);
    }

    // t, or the first of its descendants, that links to every one of the attributes.
    private Thought? SubclassExists(Thought t, List<Thought> thoughtAttributes, ref Thought? bestMatch, ref List<Thought> missingAttributes)
    {
        if (t is null) return null;

        bestMatch = t;
        missingAttributes = thoughtAttributes;
        if (thoughtAttributes.Count == 0) return t;

        List<Thought> attrs = new(thoughtAttributes);

        List<Thought> existingLinks = t.Descendants.ToList();
        existingLinks.Insert(0, t);
        foreach (Thought r in existingLinks)
        {
            foreach (var attr in attrs)
            {
                if (r.LinksTo.FirstOrDefault(x => x.To == attr) is null) goto NotFound;
            }
            return r;
        NotFound:
            continue;
        }
        return null;
    }

    private Thought? CreateSubclass(Thought t, List<Thought> attributes)
    {
        if (t is null) return null;

        string newLabel = t.Label;
        foreach (Thought t1 in attributes)
        {
            newLabel += ((t1.Label.StartsWith(".")) ? "" : ".") + t1.Label;
        }
        Thought retVal = AddThought(newLabel, t);
        foreach (Thought t1 in attributes)
        {
            Link r1 = new(this) { From = retVal, LinkType = Labeled("is"), To = t1 };
            WriteTheLink(r1);
        }
        return retVal;
    }

    private Thought? CheckForInverse(Thought linkType)
    {
        if (linkType is null) return null;
        return linkType.HasLink("inverseOf")?.To;
    }

    private static List<Thought> FindCommonParents(Thought t, Thought t1)
    {
        List<Thought> commonParents = new();
        foreach (Thought p in t.Parents)
            if (t1.Parents.Contains(p))
                commonParents.Add(p);
        return commonParents;
    }

    /// <summary>Gives links whose type is isEphemeral a short time to live (30 s); other links are stable.</summary>
    private void ApplyDefaultTimeToLive(Link lnk)
    {
        Thought? ephemeral = Labeled("isEphemeral");
        if (ephemeral is not null && lnk.LinkType?.HasProperty(ephemeral) == true)
            lnk.TimeToLive = 30 * CyclesPerSecond;
    }

    internal static void WriteTheLink(Link lnk)
    {
        if (lnk.From is null) return;
        if (lnk.LinkType is null) return;
        lnk.From.AddDefaultLabel();
        lnk.LinkType.AddDefaultLabel();
        lnk.To?.AddDefaultLabel();
        if (lnk.To is null)
        {
            lock (lnk.From.LinksToWriteable)
                lock (lnk.LinkType.LinksAsTypeWriteable)
                {
                    if (lnk.From.LinksToWriteable.Any(existing => Link.SameConnection(existing, lnk))) return;
                    lnk.AddDefaultLabel();
                    lnk.From.LinksToWriteable.Add(lnk);
                    if (!lnk.LinkType.LinksAsTypeWriteable.Contains(lnk))
                        lnk.LinkType.LinksAsTypeWriteable.Add(lnk);
                }
            if (lnk.From is Link) AddMentions(lnk);
            lnk.From.Store.Record(UKSTransaction.Change.LinkAdded, lnk);
        }
        else
        {
            lock (lnk.From.LinksToWriteable)
                lock (lnk.LinkType.LinksAsTypeWriteable)
                    lock (lnk.To.LinksFromWriteable)
                    {
                        if (lnk.From.LinksToWriteable.Any(existing => Link.SameConnection(existing, lnk))) return;
                        lnk.AddDefaultLabel();
                        lnk.From.LinksToWriteable.Add(lnk);
                        if (!lnk.LinkType.LinksAsTypeWriteable.Contains(lnk))
                            lnk.LinkType.LinksAsTypeWriteable.Add(lnk);
                        if (!lnk.To.LinksFromWriteable.Contains(lnk))
                            lnk.To.LinksFromWriteable.Add(lnk);
                    }
            if (lnk.From is Link || lnk.To is Link) AddMentions(lnk);
            lnk.From.Store.Record(UKSTransaction.Change.LinkAdded, lnk);
        }
    }
}
