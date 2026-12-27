#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Instances (2026-12-23; one rule since 2026-12-26): "the cat" is about one cat, not about cats. A noun phrase with no
// description reads as its class; before the winner's meanings are acted on, the class is replaced by what is meant
// (WithInstances, like WithAntecedents for pronouns):
//  - "the cat": the instance of the class mentioned most recently, else the only one, else a new one (cat0), whatever is
//    said of it; a question makes none and keeps the class. Not where a word is meant ("the plural of cat").
//  - "the cats": a group (groupDescribedAs, as "my cats", "the black cats" are): what is said of it is said of each known
//    member (InGroups); with fewer than two known, of an unnamed group.
//  - "a cat": a new one where something particular is told ("I have a cat", "Fido chased a cat", "A cat chased Fido");
//    else the kind ("A cat has a tail", "Fido is a cat", "Fido does not have a cat", any question).
//  - "cats": the kind.
// Only things made by reading (isInstance) are candidates; a named thing is meant by its name. A place ("the yard") is
// a location concept itself, not a class of places, and is left as it is.
public sealed partial class ModuleInterpret
{
    // The instances read most recently, newest first (made, found by a description, or meant by "the").
    private readonly List<Thought> recentInstances = new();

    // The instances the current sentence calls by their class alone ("the ball").
    private readonly List<Thought> calledByClass = new();

    private void RememberInstance(Thought thing)
    {
        recentInstances.RemoveAll(known => ReferenceEquals(known, thing));
        recentInstances.Insert(0, thing);
    }

    /// <summary>
    /// The winner's meanings with each class read from a definite noun phrase with no description ("the cat") replaced
    /// by the instance it means, where it means one (see the top of this file).
    /// </summary>
    private List<Thought> WithInstances(List<Thought> meanings, Thought winner, out string note)
    {
        note = "";
        calledByClass.Clear();
        bool question = meanings.Any(IsQuery);
        var classes = new List<Thought>();
        foreach (Thought match in RecognitionAgents.MatchTree(winner))
            if (DefiniteClassOf(match) is Thought definite && !classes.Contains(definite)) classes.Add(definite);
        foreach (Thought kindOf in classes)
        {
            var uses = new List<Link>();
            foreach (Thought meaning in meanings) CollectUses(meaning, kindOf, uses);
            if (uses.Count == 0 || uses.Any(use => !MayBeInstance(use, kindOf))) continue;
            Thought? instance = InstanceOf(kindOf);
            if (instance is null && !question)
                instance = Described(kindOf, theUKS.GetOrAddThought("isInstance", "Property")!, []);
            if (instance is null) continue;
            RememberInstance(instance);
            calledByClass.Add(instance);
            note += $"\nthe {Name(kindOf)} → {instance.Label}";
            var replaced = new List<Thought>();
            foreach (Thought meaning in meanings) replaced.Add(SubstitutedOutsideDescriptors(meaning, kindOf, instance));
            meanings = replaced;
        }
        foreach (Thought match in RecognitionAgents.MatchTree(winner))
        {
            if (NounPhraseClass(match) is not Thought kindOf) continue;
            if (IsPlural(match))
            {
                // "the dogs": in a question about no group and no dog known, dogs.
                if (!MatchStart(match)!.VLU.HasProperty("isDefinite")) continue;
                var uses = new List<Link>();
                foreach (Thought meaning in meanings) CollectUses(meaning, kindOf, uses);
                if (uses.Count == 0 || uses.Any(use => !MayBeInstance(use, kindOf))) continue;
                var group = new Link(kindOf, theUKS.GetOrAddThought("groupDescribedAs", "referentDescriptor")!, null);
                if (question && GroupMembers(group).Count == 0 && Referent(group, question: true) is null) continue;
                calledByClass.AddRange(GroupReferents(group));
                meanings = meanings.Select(meaning => SubstitutedOutsideDescriptors(meaning, kindOf, group)).ToList();
            }
            else if (!question && ReferenceEquals(MatchStart(match)!.VLU.GetTargetOfFirstLinkOfType(means), theUKS.Labeled("a")))
            {
                Thought? made = null;
                meanings = meanings.Select(meaning => WithNewThing(meaning, kindOf, ref made)).ToList();
                if (made is not null) note += $"\na {Name(kindOf)} → {made.Label}";
            }
        }
        if (note != "") note = "\n\nInstances" + note;
        return meanings;
    }

    private bool IsPlural(Thought match)
    {
        for (SeqElement? word = MatchStart(match); word is not null; word = word.NXT)
        {
            if (ReferenceEquals(InflectionOf(word), plural)) return true;
            if (ReferenceEquals(word, EndOf(match))) break;
        }
        return false;
    }

    // "a cat" in what is stated of something particular: a new cat, in place of the class or of a described kind ("a black cat").
    // Only in what is stated itself, not in a rule, a report or what is wanted.
    private Thought WithNewThing(Thought meaning, Thought kindOf, ref Thought? made)
    {
        if (!IsNestedWrite(meaning) || ActionFor((Link)meaning) == "ruleAction") return meaning;
        var statement = (Link)meaning;
        Thought type = theUKS.GetPlainLinkType(statement.LinkType) ?? statement.LinkType!;
        Thought? from = statement.From is null ? null : WithNewThing(statement.From, kindOf, ref made);
        Thought? to = statement.To is null ? null : WithNewThing(statement.To, kindOf, ref made);
        if (ReferenceEquals(from, kindOf) && TellsWhatHappened(type)) from = made ??= NewOne(kindOf);
        else if (ReferenceEquals(to, kindOf) && !ReferenceEquals(from, kindOf) && IsParticular(from) && ToldOfOne(from!, type, kindOf))
            to = made ??= NewOne(kindOf);
        return ReferenceEquals(from, statement.From) && ReferenceEquals(to, statement.To) ? meaning : new Link(from, statement.LinkType, to);
    }

    private Thought NewOne(Thought kindOf)
    {
        Thought made = Described(kindOf, theUKS.GetOrAddThought("isInstance", "Property")!, []);
        RememberInstance(made);
        return made;
    }

    // A relationship with no denial or modality ("does not have", "can chase").
    private bool IsPlainlyTold(Thought type) =>
        !HasPart(type, "NOT") && !type.Label.Split('.').Any(part => theUKS.Labeled(part)?.HasAncestor("modality") == true);

    // "A cat chased Fido", "A cat is in the yard", "A cat is chasing Fido": one cat did; "A cat has a tail", "A cat chases mice": cats do.
    private bool TellsWhatHappened(Thought type) => IsPlainlyTold(type) && !type.HasAncestor(isA!) &&
        (HasPart(type, "was") || HasPart(type, "ongoing") || HasPart(type, "located") || HasPart(type, "namedAs"));

    // "I have a cat", "Fido chased a cat": one cat, unless having one is only what is known of the owner's kind ("Fido has a tail").
    private bool ToldOfOne(Thought from, Thought type, Thought kindOf)
    {
        if (!IsPlainlyTold(type)) return false;
        if (IsAction(new Link(from, type, kindOf))) return true;
        if (!type.HasAncestor("has") && !ReferenceEquals(type, theUKS.Labeled("has")) && !ReferenceEquals(type, theUKS.Labeled("owns"))) return false;
        foreach (Link known in theUKS.GetAttributes(from))
            if (ReferenceEquals(known.To, kindOf) && known.LinkType?.HasAncestor("has") == true && theUKS.GetLink(from, known.LinkType, kindOf) is null) return false;
        return true;
    }

    // One thing, not a kind: known as one, the one speaking or listening, or described as one ("my cat").
    private bool IsParticular(Thought? thing) => thing is not null && (IsReferentDescriptor(thing)
        ? ((Link)thing).LinkType!.Label is "oneDescribedAs" or "introducedAs" : thing is not Link && !IsOpen(thing) && (!CanBeReferredTo(thing) || IsOneThing(thing)));

    #region Groups

    /// <summary>
    /// The known things a group's description picks out ("my dogs", "the black dogs", "the dogs"): what is said of the group is
    /// said of each. A search each time, so a dog told of later is one of my dogs from then on, but nothing said before is true of it.
    /// </summary>
    private List<Thought> GroupMembers(Link group)
    {
        var members = new List<Thought>();
        if (Description(group, question: true, out Thought? kindOf) is not { } described || kindOf is null) return members;
        var constraints = described.Select(part => (Type: Ordinary(part.Type), part.Target, part.Reversed)).ToList();
        foreach (Thought thing in kindOf.Descendants.Distinct())
            if (IsOneThing(thing) && Satisfies(thing, kindOf, constraints)) members.Add(thing);
        return members;
    }

    // The first group described in a relationship that is stated or asked, at any depth.
    private Link? GroupIn(Thought? part)
    {
        if (part is not Link relationship) return null;
        if (IsReferentDescriptor(relationship)) return relationship.LinkType!.Label == "groupDescribedAs" ? relationship : null;
        if (IsProposition(relationship)) return null;
        return GroupIn(relationship.From) ?? GroupIn(relationship.To);
    }

    /// <summary>
    /// What is said or asked of a group, acted on for each known member. Told of fewer than two, it is told of an unnamed group
    /// (and of the one, if it is the owner's: "my dogs"). A yes/no question is answered yes if it holds of every member, and no
    /// if it is known not to of one. Null if there is no group, or none of it is known: it is then acted on as it is.
    /// </summary>
    private List<Link>? InGroups(Link action, bool question)
    {
        if (GroupIn(action) is not Link group || ActionFor(action) is "namingAction" or "ruleAction" or "assumingAction") return null;
        List<Thought> members = GroupMembers(group);
        if (members.Count == 0) return null;
        var results = new List<Link>();
        if (!question)
        {
            bool owned = group.To is Link { LinkType: Thought type } && IsInverted(Ordinary(type));
            if (members.Count == 1 && !owned) return null;
            foreach (Thought member in members) results.AddRange(Execute([Substituted(action, group, member)]));
            if (members.Count == 1 && Resolved(group, question: false) is Thought unnamed) results.AddRange(Execute([Substituted(action, group, unnamed)]));
            return results;
        }
        // Told of the group before its members were known.
        if (GroupReferents(group) is { Count: 1 } known && Execute([Substituted(action, group, known[0])]) is { Count: > 0 } told) return told;
        refutation = null;
        bool isYesNo = !IsOpen(action.From) && !IsOpen(action.To);
        bool ofEach = true;
        foreach (Thought member in members)
        {
            List<Link> found = Execute([Substituted(action, group, member)]);
            if (isYesNo && refutation is not null) return [];
            if (found.Count == 0) ofEach = false;
            results.AddRange(found);
        }
        return isYesNo && !ofEach ? [] : results;
    }

    private List<Thought> GroupReferents(Link group)
    {
        try { return Referent(group, question: true) is Thought known ? [known] : []; }
        catch (UnclearReferentException) { return []; }
    }

    #endregion

    // In an action, a "the" descriptor (one thing) resolved to its class, because the class has the description, is a new
    // instance of it: an action is done by or to one thing.
    private Thought InstanceInAction(Thought? operand, Thought resolved)
    {
        if (!IsReferentDescriptor(operand) || ((Link)operand!).LinkType?.Label != "oneDescribedAs") return resolved;
        if (!ReferenceEquals(DescriptorHead(operand), resolved)) return resolved;
        Thought made = Described(resolved, theUKS.GetOrAddThought("isInstance", "Property")!, []);
        RememberInstance(made);
        return made;
    }

    // The class a match means if it is a definite noun phrase with no description and a singular head ("the cat").
    private Thought? DefiniteClassOf(Thought match) =>
        NounPhraseClass(match) is Thought kindOf && MatchStart(match)!.VLU.HasProperty("isDefinite") && !IsPlural(match) ? kindOf : null;

    // The class a match means if it is a noun phrase with an article and no description ("the cat", "a cat", "the cats").
    private Thought? NounPhraseClass(Thought match)
    {
        Thought template = TemplateOf(match);
        Thought? nounPhrase = theUKS.Labeled("nounPhrase");
        if (nounPhrase is null || !template.HasAncestor(nounPhrase) || template.HasProperty("describesReferent") ||
            template.HasProperty("distributes") || template.HasProperty(isWildcard)) return null;
        if (!MatchStart(match)!.VLU.HasAncestor("article")) return null;
        // "that Fido": a proper noun names one thing, never a class.
        if (EndOf(match).VLU.HasAncestor("properNoun")) return null;
        Thought? meaning = null;
        foreach (Link link in match.LinksTo)
            if (link.LinkType == means && link.To is Thought value && value is not Link) { meaning = value; break; }
        // A class with no word of its own is not a noun's meaning; a proper noun's thing is not a class.
        if (meaning is null || meaning.HasAncestor(wordRoot) || theUKS.Labeled("location") is Thought location && meaning.HasAncestor(location) || !meaning.Children.Any() && !meaning.LinksFrom.Any(link => link.LinkType == means))
            return null;
        return meaning;
    }

    // The class a descriptor describes: its innermost head.
    private Thought? DescriptorHead(Thought? descriptor)
    {
        while (IsReferentDescriptor(descriptor)) descriptor = ((Link)descriptor!).From;
        return descriptor;
    }

    // The relationships in a meaning that have a Thought as source or target, including a described referent's
    // descriptions ("the dog chasing the cat"), unless the Thought is the referent's own head.
    private void CollectUses(Thought? meaning, Thought thing, List<Link> uses)
    {
        if (meaning is not Link relationship) return;
        if (IsReferentDescriptor(relationship))
        {
            if (ReferenceEquals(DescriptorHead(relationship), thing)) return;
            CollectUses(relationship.From, thing, uses);
            CollectUses(relationship.To, thing, uses);
            return;
        }
        if (ReferenceEquals(relationship.From, thing) || ReferenceEquals(relationship.To, thing)) uses.Add(relationship);
        CollectUses(relationship.From, thing, uses);
        CollectUses(relationship.To, thing, uses);
    }

    // Not where a class is meant (what something is) or a word ("the plural of the cat").
    private bool MayBeInstance(Link use, Thought kindOf)
    {
        Thought? type = use.LinkType is null ? null : Unmooded(use.LinkType);
        if (type is null) return false;
        bool isSource = ReferenceEquals(use.From, kindOf);
        if (type.HasAncestor(isA!) || ReferenceEquals(type, isA)) return isSource;
        Thought? expected = type.GetTargetOfFirstLinkOfType(isSource ? "expectsSource" : "expectsTarget");
        return expected is null || !ReferenceEquals(expected, wordRoot) && !expected.HasAncestor(wordRoot!);
    }

    // An action: a relationship type under action, or one learned from a new verb.
    private bool IsAction(Link use)
    {
        if (use.LinkType is not Thought type) return false;
        Thought? action = theUKS.Labeled("action"), learned = theUKS.Labeled("learnedRelationship");
        return action is not null && type.HasAncestor(action) || learned is not null && type.HasAncestor(learned);
    }

    // The instance of a class meant by "the": the one read most recently, else the only one, else none.
    private Thought? InstanceOf(Thought kindOf)
    {
        Thought isInstance = theUKS.GetOrAddThought("isInstance", "Property")!;
        var instances = new List<Thought>();
        foreach (Thought child in kindOf.Children)
            if (HasOwnProperty(child, isInstance)) instances.Add(child);
        if (instances.Count == 0) return null;
        foreach (Thought recent in recentInstances)
            if (instances.Contains(recent)) return recent;
        if (instances.Count == 1) return instances[0];
        throw new UnclearReferentException(Reply("unclearReferentState", ("kindPart", Name(kindOf)),
            ("listPart", Joined("orState", instances.Select(instance => instance.Label)))));
    }

    // A meaning with a Thought replaced, but not as a described referent's head (a class by design) or in its descriptions.
    private Thought SubstitutedOutsideDescriptors(Thought meaning, Thought from, Thought to)
    {
        if (ReferenceEquals(meaning, from)) return to;
        if (meaning is not Link relationship) return meaning;
        if (IsReferentDescriptor(relationship) && ReferenceEquals(DescriptorHead(relationship), from)) return meaning;
        Thought? source = relationship.From is null ? null : SubstitutedOutsideDescriptors(relationship.From, from, to);
        Thought? target = relationship.To is null ? null : SubstitutedOutsideDescriptors(relationship.To, from, to);
        return ReferenceEquals(source, relationship.From) && ReferenceEquals(target, relationship.To)
            ? relationship : new Link(source, relationship.LinkType, target);
    }
}
