#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Pronouns: every pronoun means one stand-in, pronounAntecedent (BasicWords), which is replaced by
// what it refers to before anything is acted on. The antecedent is the first thing the sentence is
// about, found by following its meanings' sources (no counting); in a sentence about nothing else
// ("Is he cold?"), what the previous understood sentence was about. Gender and number are not checked.
public sealed partial class ModuleInterpret
{
    // What the last understood sentence was about, for a pronoun in the next one, and every thing it was about (the
    // things its statements stated, resolved: cat1 for "the cat"), its subject first.
    private Thought? lastSubject;
    private readonly List<Thought> lastThings = new();

    // After a statement is acted on: what it was about, as resolved (RememberStated).
    private void RememberStated(List<Link> executed)
    {
        var things = new List<Thought>();
        foreach (Link statement in executed) CollectThings(statement, things);
        if (things.Count == 0) return;
        lastThings.Clear();
        lastThings.AddRange(things);
        lastSubject = things[0];
    }

    private void CollectThings(Thought? part, List<Thought> things)
    {
        if (part is null) return;
        if (part is Link relationship)
        {
            CollectThings(relationship.From, things);
            CollectThings(relationship.To, things);
            return;
        }
        if (!part.HasAncestor("LinkType") && !things.Contains(part)) things.Add(part);
    }

    /// <summary>
    /// The meanings with each pronoun replaced by its antecedent, which is also returned (null when
    /// the sentence has no pronoun). Remembers what this sentence is about for the next one.
    /// </summary>
    /// <exception cref="FormatException">A pronoun has nothing to refer to.</exception>
    private List<Thought> WithAntecedents(List<Thought> meanings, out Thought? antecedent)
    {
        antecedent = null;
        // A reflexive ("The cat chased itself") is the source of its own relationship.
        if (theUKS.Labeled("reflexiveAntecedent") is Thought reflexive)
            meanings = meanings.Select(meaning => Reflexed(meaning, reflexive)).ToList();
        Thought? standIn = theUKS.Labeled("pronounAntecedent");
        Thought? subject = meanings.SelectMany(meaning => Subjects(meaning, standIn)).FirstOrDefault();
        if (standIn is not null && meanings.Any(meaning => Mentions(meaning, standIn)))
        {
            // A plain pronoun is never the source of its own relationship ("The cat chased it": not the cat).
            var own = meanings.SelectMany(meaning => SourcesOf(meaning, standIn)).ToHashSet();
            antecedent = meanings.SelectMany(meaning => Subjects(meaning, standIn))
                .FirstOrDefault(candidate => candidate is not null && !own.Contains(candidate) && CanBeReferredTo(candidate) &&
                    !Mentions(candidate, standIn));  // "His ball is red": he is not the ball
            // "Suzie has a cat. It is black.": the cat just told of, not Suzie, if the pronoun is one for things.
            if (antecedent is null && SaysThing(standIn))
                antecedent = recentInstances.FirstOrDefault(thing => lastThings.Contains(thing) && !own.Contains(thing));
            // From the sentence before: of the things it was about, the one known to do what is said here ("Fido chased the
            // ball. It rolled away.": balls roll), else its subject.
            if (antecedent is null)
            {
                var uses = new List<Link>();
                foreach (Thought meaning in meanings) CollectUses(meaning, standIn, uses);
                var candidates = lastThings.Where(thing => !own.Contains(thing) && CanBeReferredTo(thing)).ToList();
                antecedent = BestKnownFit(candidates, uses, standIn);
                if (antecedent is null && lastSubject is not null && !own.Contains(lastSubject) && CanBeReferredTo(lastSubject)) antecedent = lastSubject;
                antecedent ??= candidates.FirstOrDefault();
            }
            if (antecedent is null) throw new FormatException(Reply("noAntecedentState"));
            Thought replacement = antecedent;
            meanings = meanings.Select(meaning => Substituted(meaning, standIn, replacement)).ToList();
            if (subject is not null) subject = Substituted(subject, standIn, replacement);
        }
        if (subject is not null && !CanBeReferredTo(subject)) subject = null;
        lastSubject = subject ?? antecedent ?? lastSubject;
        return meanings;
    }

    // Whether the sentence's pronoun is one for things ("it", "its").
    private bool SaysThing(Thought standIn) => lastWordsRead.Any(word =>
        word.HasProperty("standsForThing") && ReferenceEquals(word.GetTargetOfFirstLinkOfType(means!), standIn));

    // Whether "he" or "it" can be this: not what a question asks for ("Who is in the yard?" is no one yet), nor the one
    // speaking or listening ("I like Fido. He is brown.").
    private bool CanBeReferredTo(Thought thing) => !IsOpen(thing) &&
        !ReferenceEquals(thing, theUKS.Labeled("speaker")) && !ReferenceEquals(thing, theUKS.Labeled("listener"));

    // What a meaning is about, outermost first: the source of a relationship, and of a relationship
    // nested in it ([[fido->is->cold]->IF->[he->...]] is about fido). A described referent is itself
    // a subject (it is resolved where it is used); the pronoun stand-in is not.
    private IEnumerable<Thought> Subjects(Thought? meaning, Thought? standIn)
    {
        if (meaning is null || ReferenceEquals(meaning, standIn)) yield break;
        if (meaning is not Link relationship || IsReferentDescriptor(meaning)) { yield return meaning; yield break; }
        foreach (Thought subject in Subjects(relationship.From, standIn)) yield return subject;
        if (relationship.To is Link nested && !IsReferentDescriptor(nested))
            foreach (Thought subject in Subjects(nested, standIn)) yield return subject;
    }

    // A meaning with each relationship whose target is the reflexive stand-in pointed back at its source.
    private Thought Reflexed(Thought meaning, Thought reflexive)
    {
        if (meaning is not Link relationship) return meaning;
        Thought? source = relationship.From is null ? null : Reflexed(relationship.From, reflexive);
        Thought? target = ReferenceEquals(relationship.To, reflexive) ? source : relationship.To is null ? null : Reflexed(relationship.To, reflexive);
        return ReferenceEquals(source, relationship.From) && ReferenceEquals(target, relationship.To)
            ? relationship : new Link(source, relationship.LinkType, target);
    }

    // The sources of the relationships, at any depth, whose target is the stand-in.
    private static IEnumerable<Thought> SourcesOf(Thought? meaning, Thought standIn)
    {
        if (meaning is not Link relationship) yield break;
        if (ReferenceEquals(relationship.To, standIn) && relationship.From is not null) yield return relationship.From;
        foreach (Thought source in SourcesOf(relationship.From, standIn).Concat(SourcesOf(relationship.To, standIn))) yield return source;
    }

    // A meaning with one Thought replaced, at any depth (a new Link where anything changed).
    private Thought Substituted(Thought meaning, Thought from, Thought to)
    {
        if (ReferenceEquals(meaning, from)) return to;
        if (meaning is not Link relationship) return meaning;
        Thought? source = relationship.From is null ? null : Substituted(relationship.From, from, to);
        Thought? target = relationship.To is null ? null : Substituted(relationship.To, from, to);
        return ReferenceEquals(source, relationship.From) && ReferenceEquals(target, relationship.To)
            ? relationship : new Link(source, relationship.LinkType, target);
    }

    private static string PronounReport(Thought antecedent) => $"\n\nPronoun\nrefers to {antecedent}";
}
