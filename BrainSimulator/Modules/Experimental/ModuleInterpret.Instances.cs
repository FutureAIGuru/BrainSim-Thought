#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Instances (repairs batch, 2026-12-23): "Fido chased the cat" is about one cat, not about cats. A definite noun phrase
// with no description ("the cat") reads as its class, as before; before the winner's meanings are acted on, the class is
// replaced by an instance where one is meant (WithInstances, like WithAntecedents for pronouns):
//  - in an action ([fido->was.chases.!->cat]), the instance of the class mentioned most recently, else the only one,
//    else a new one (cat0); a question makes none and keeps the class;
//  - in any other relationship ("The cat is black"), an instance only if there is one: told nothing about one cat,
//    "the cat" is still the class;
//  - never in an is-a or a statement about words ("The cat is an animal" is about cats).
// Only things made by reading (isInstance) are candidates; a named thing is meant by its name. A place ("the yard") is
// a location concept itself, not a class of places, and is left as it is.
public sealed partial class ModuleInterpret
{
    // The instances read most recently, newest first (made, found by a description, or meant by "the").
    private readonly List<Thought> recentInstances = new();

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
        bool question = meanings.Any(IsQuery);
        var classes = new List<Thought>();
        foreach (Thought match in RecognitionAgents.MatchTree(winner))
            if (DefiniteClassOf(match) is Thought definite && !classes.Contains(definite)) classes.Add(definite);
        foreach (Thought kindOf in classes)
        {
            var uses = new List<Link>();
            foreach (Thought meaning in meanings) CollectUses(meaning, kindOf, uses);
            if (uses.Count == 0 || uses.Any(use => !MayBeInstance(use))) continue;
            bool inAction = uses.Any(IsAction);
            Thought? instance = InstanceOf(kindOf);
            if (instance is null && inAction && !question)
                instance = Described(kindOf, theUKS.GetOrAddThought("isInstance", "Property")!, []);
            if (instance is null) continue;
            RememberInstance(instance);
            note += $"\nthe {Name(kindOf)} → {instance.Label}";
            var replaced = new List<Thought>();
            foreach (Thought meaning in meanings) replaced.Add(SubstitutedOutsideDescriptors(meaning, kindOf, instance));
            meanings = replaced;
        }
        if (note != "") note = "\n\nInstances" + note;
        return meanings;
    }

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
    private Thought? DefiniteClassOf(Thought match)
    {
        Thought template = TemplateOf(match);
        Thought? nounPhrase = theUKS.Labeled("nounPhrase");
        if (nounPhrase is null || !template.HasAncestor(nounPhrase) || template.HasProperty("describesReferent") ||
            template.HasProperty("distributes") || template.HasProperty(isWildcard)) return null;
        if (!MatchStart(match)!.VLU.HasProperty("isDefinite")) return null;
        // "that Fido": a proper noun names one thing, never a class.
        if (EndOf(match).VLU.HasAncestor("properNoun")) return null;
        for (SeqElement? word = MatchStart(match)!; word is not null; word = word.NXT)
        {
            if (ReferenceEquals(InflectionOf(word), plural)) return null;
            if (ReferenceEquals(word, EndOf(match))) break;
        }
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

    // Is-a is about the class; so is a statement about words.
    private bool MayBeInstance(Link use)
    {
        Thought? type = use.LinkType is null ? null : Unmooded(use.LinkType);
        if (type is null || type.HasAncestor(isA) || ReferenceEquals(type, isA)) return false;
        return type.GetTargetOfFirstLinkOfType("expectsSource")?.HasAncestor(wordRoot) != true &&
            type.GetTargetOfFirstLinkOfType("expectsTarget")?.HasAncestor(wordRoot) != true &&
            type.GetTargetOfFirstLinkOfType("expectsSource") != wordRoot && type.GetTargetOfFirstLinkOfType("expectsTarget") != wordRoot;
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
