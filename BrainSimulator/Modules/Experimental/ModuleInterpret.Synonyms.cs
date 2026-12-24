#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// "Pursue means chase" (repairs batch, 2026-12-23): the first word takes the second's meaning; a word new or only guessed
// takes its classes too, so "Fido pursued the cat" is read as chasing. A verb learned from a sentence (LearnVerb:
// pursues.!) gives way: its facts move to the meaning it now has.
public sealed partial class ModuleInterpret
{
    /// <summary>The word's meaning made the other word's: the link saying so, or null if the other means nothing.</summary>
    private Link? LearnSynonym(Thought word, Thought other)
    {
        Thought said = BaseWordOf(word, out _) ?? VerbOfStem(word) ?? word;
        Thought known = BaseWordOf(other, out _) ?? VerbOfStem(other) ?? other;
        bool isVerb = known.HasAncestor("verb");
        Thought? meaning = isVerb ? VerbMeaning(known, make: true) : known.GetTargetOfFirstLinkOfType(means);
        if (meaning is null || ReferenceEquals(said, known)) return null;
        // A verb learned from a sentence: its facts become facts of the meaning it now has.
        if (LearnedRelationshipOf(said) is Thought) RetireLearnedVerb(said, [new Link(null, meaning, null)]);
        foreach (Link old in said.LinksTo.Where(link => link.LinkType == means).ToList())
        {
            said.RemoveLink(old);
            if (old.To is Thought concept && concept is not Link && MadeWhileReading(concept) &&
                !concept.LinksTo.Any(link => link.LinkType != isA) && !concept.LinksFrom.Any(link => link.LinkType != means))
                concept.Delete();
        }
        // A new or guessed word takes the known word's classes (a verb it is said to mean makes it a verb).
        if (said.HasAncestor(unknownWordType) || guessedWords.Contains(said) || said.HasAncestor("phraseWord"))
        {
            foreach (Thought wordClass in said.Parents.Where(parent => parent.HasAncestor(wordType)).ToList()) said.RemoveParent(wordClass);
            foreach (Thought wordClass in known.Parents.Where(parent => parent.HasAncestor(wordType) && !parent.HasAncestor(wordForm!)))
                said.AddParent(wordClass);
        }
        // In the known word's language, so its sentences are read in that language.
        if (inLanguage is not null && known.GetTargetOfFirstLinkOfType(inLanguage) is Thought language && said.GetTargetOfFirstLinkOfType(inLanguage) is null)
            said.AddLink(inLanguage, language);
        return said.AddLink(means!, meaning);
    }
}
