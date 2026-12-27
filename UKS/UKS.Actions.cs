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

// Actions: links whose type says what to do with them. TYPE.! writes [from->TYPE->to]; TYPE.? asks
// whether it holds (or, with a wildcard, what matches). ApplyTestOrSetAction carries one out.
public partial class UKS
{
    /// <summary>
    /// Carries out an action link. With a TYPE.! type (one that has setRelationship) it writes
    /// [From → TYPE → To]; for an exclusive type the source's other links of that type are removed first.
    /// With a TYPE.? type (one that has isPossible) it asks: without wildcards, whether
    /// <see cref="GetAttributes"/> of From includes the link; with a wildcard operand, every matching link
    /// (<see cref="FindLinks"/>).
    /// </summary>
    /// <returns>The written link, the links that answer the question, or an empty list.</returns>
    public IReadOnlyList<Link> ApplyTestOrSetAction(Link action)
    {
        // TODO: compound (nested) actions are untested.
        ArgumentNullException.ThrowIfNull(action);
        List<Link> retVal = new();
        Thought? actionType = action.LinkType;
        if (actionType is null) return retVal;

        if (actionType.HasProperty("setRelationship"))
        {
            Link? result = ApplySetAction(action);
            if (result is not null) retVal.Add(result);
            return retVal;
        }

        if (actionType.HasProperty("isPossible"))
        {
            retVal = ApplyTestAction(action);
        }
        return retVal;
    }

    /// <summary>Evaluates an action whose link type inherits from ?.</summary>
    /// <returns>All ordinary links which satisfy the query action.</returns>
    private List<Link> ApplyTestAction(Link action)
    {
        ArgumentNullException.ThrowIfNull(action);
        List<Link> retVal = new();
        Thought? actionType = action.LinkType;
        if (actionType?.HasProperty("isPossible") != true) return retVal;

        Thought? relationshipType = GetPlainLinkType(actionType);
        if (relationshipType is null || action.From is null) return retVal;
        Thought? filterTarget = action.HasLink("filterBy")?.To;
        List<Link> found = Answers(action.From, relationshipType, action.To, filterTarget);
        // Asked the other way round from how it is stored: [Rover→says→??] is [??→statedBy→Rover].
        if (found.Count == 0 && action.To is not null && CheckForInverse(relationshipType) is Thought inverse)
            found = Answers(action.To, inverse, action.From, null);
        return found;
    }

    // What answers a question: the links that fit it, less those of another time (what was so doesn't answer what is) or
    // of a modality not asked about (located.should doesn't answer located); asked about the past, what is remembered of
    // it first, the newest first; and for an open target, only the innermost of values that exclude each other.
    private List<Link> Answers(Thought from, Thought type, Thought? to, Thought? filterTarget)
    {
        bool asksPast = type.HasProperty("isHistorical");
        List<Thought> modalitiesAsked = ModalitiesOf(type);
        var answers = new List<Link>();
        if (asksPast && from is not Link)
            foreach (Link past in GetHistory(from, type, to))
                if (filterTarget is null || past.To?.HasAncestor(filterTarget) == true) answers.Add(past);
        foreach (Link found in Matching(from, type, to, filterTarget))
        {
            if (!asksPast && found.LinkType?.HasProperty("isHistorical") == true) continue;
            // An action ([speaker→namedAs.!→??], part of a template's meaning) is no fact.
            if (found.LinkType?.HasProperty("setRelationship") == true) continue;
            if (ModalitiesOf(found.LinkType).Any(modality => !modalitiesAsked.Contains(modality))) continue;
            if (!answers.Any(answer => Link.SameConnection(answer, found))) answers.Add(found);
        }
        return to is not null && IsWildcard(to) && !asksPast ? Innermost(answers) : answers;
    }

    // The is-a link that follows from a chain of stored ones (null if none leads there), with the chain as its evidence.
    private Link? InheritedMembership(Thought from, Thought to)
    {
        if (from == to || !from.HasAncestor(to)) return null;
        var chain = new List<Link>();
        for (Thought? at = from; at is not null && at != to;)
        {
            Thought? next = null;
            foreach (Thought parent in at.Parents)
                if (next is null && parent.HasAncestor(to)) next = parent;
            if (next is not null && GetLink(at, IsAType, next) is Link step) chain.Add(step);
            at = next;
        }
        Link inherited = new(from, IsAType!, to);
        recordedEvidence.AddOrUpdate(inherited, chain);
        return inherited;
    }

    // The modalities qualifying a relationship type (located.should: should).
    private List<Thought> ModalitiesOf(Thought? type)
    {
        var modalities = new List<Thought>();
        if (type is null || Labeled("modality") is not Thought modality) return modalities;
        foreach (Thought ancestor in type.Ancestors)
            if (ancestor.Parents.Contains(modality)) modalities.Add(ancestor);
        return modalities;
    }

    // Results less those reached through another one that excludes them: in the doghouse, not also in the yard the
    // doghouse is in.
    private List<Link> Innermost(List<Link> results)
    {
        var innermost = new List<Link>();
        foreach (Link result in results)
        {
            IReadOnlyList<Link> path = GetEvidence(result);
            bool isOuter = false;
            foreach (Link other in results)
                if (!ReferenceEquals(other, result) && LinksAreExclusive(other, result) && path.Any(step => Link.SameConnection(step, other)))
                    isOuter = true;
            if (!isOuter) innermost.Add(result);
        }
        return innermost;
    }

    // The links that fit a question.
    private List<Link> Matching(Thought from, Thought relationshipType, Thought? to, Thought? filterTarget)
    {
        List<Link> retVal = new();
        // A question with no target ("Can Fido read?") is answered by a link of the type with any target, or none.
        Link query = new(from, relationshipType, to);
        bool hasWildcard = new[] { from, relationshipType, to }.Any(thought =>
            thought is not null && IsWildcard(thought));
        // A compound source or target is matched part by part (UKS.Compound.cs).
        if ((from is Link || to is Link) && !IsWildcard(relationshipType) && relationshipType != IsAType)
            return FindCompound(IsWildcard(from) ? null : from, relationshipType, to is not null && IsWildcard(to) ? null : to, filterTarget, exactly: !hasWildcard);
        if (!hasWildcard)
        {
            // is-a is not among a Thought's attributes; it is answered from the stored link, or by going up the tree:
            // Fluffy is a dog and a dog is an animal, so Fluffy is an animal.
            if (relationshipType == IsAType)
            {
                if (GetLink(query) is Link existing) retVal.Add(existing);
                else if (to is not null && InheritedMembership(from, to) is Link inherited) retVal.Add(inherited);
                return retVal;
            }
            // Answered from everything known about the subject (inheritance, conflicts, rules whose
            // conditions are met), not only a link stored on it. The type must be the one asked
            // about: was.is is not an answer to is. Else a known link whose type entails it
            // (UKS.Entailment.cs): chases answers chases.can.
            return Query(from, new Link(this) { LinkType = relationshipType, To = to }, 0, exactly: true);
        }

        if (filterTarget is not null)
        {
            Thought? filterBy = GetOrAddThought("filterBy", "Property");
            if (filterBy is not null) query.AddLink(filterBy, filterTarget);
        }
        // A known link whose type entails the one asked is found too (UKS.Entailment.cs): "What can Fido
        // do?" (Action.can) finds chases.can from chases.
        return FindLinks(query).ToList();
    }

    /// <summary>
    /// Applies an action whose link type inherits from !. The
    /// underlying link type is obtained from the action type's ancestry.
    /// </summary>
    /// <returns>The asserted or reinforced ordinary link.</returns>
    private Link? ApplySetAction(Link action)
    {
        ArgumentNullException.ThrowIfNull(action);
        Link? retVal = null;
        if (action.From is null || action.LinkType is null ||
            !action.LinkType.HasProperty("setRelationship"))
            return retVal;

        Thought? newLinkType = GetPlainLinkType(action.LinkType);
        if (newLinkType is null) return retVal;

        Link? existing = GetLink(action.From, newLinkType, action.To);
        if (existing is not null)
        {
            existing.Fire();
            retVal = existing;
        }
        else
        {
            if (newLinkType.HasProperty("isExclusive"))
                foreach (Link old in action.From.LinksTo.Where(link => link.LinkType == newLinkType))
                    action.From.RemoveLink(old);
            // A value displacing one whose history is recorded archives it first (UKS.History.cs).
            retVal = action.To is null ? AddStatement(action.From, newLinkType, action.To)
                : AddStatementRecordingHistory(action.From, newLinkType, action.To);
        }
        return retVal;
    }

    /// <summary>
    /// The ordinary link type a SET (TYPE.!) or query (TYPE.?) type stands for: its most specific parent
    /// that is neither a marker nor a root; null if it has none.
    /// </summary>
    public Thought? GetPlainLinkType(Thought? linkType)
    {
        if (linkType is null) return null;
        Thought? linkTypeRoot = Labeled("LinkType"), propertyRoot = Labeled("Property");
        List<Thought> candidates = linkType.Parents.Where(parent =>
            parent != linkTypeRoot && parent != propertyRoot &&
            !parent.HasProperty("setRelationship") && !parent.HasProperty("isPossible"))
            .ToList();
        return candidates.FirstOrDefault(parent => candidates.All(other => parent.HasAncestor(other)))
            ?? candidates.FirstOrDefault();
    }
}
