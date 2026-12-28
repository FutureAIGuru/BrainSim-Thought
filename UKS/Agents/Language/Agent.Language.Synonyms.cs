#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS.Helpers;

namespace UKS.Agents;

// "Pursue means chase" (repairs batch, 2026-12-23): the first word takes the second's meaning; a word new or only guessed
// takes its classes too, so "Fido pursued the cat" is read as chasing. A verb learned from a sentence (LearnVerb:
// pursues.!) gives way: its facts move to the meaning it now has.
public sealed partial class LanguageAgent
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

    /// <summary>
    /// "Smaller is the opposite of bigger": small.more is big.more turned around, so facts are kept as big.more (those told as
    /// smaller too), and neither holds both ways round (isAsymmetric), so "Is Fido bigger than Spot?" gets a No when Spot is
    /// bigger. Returns the link saying so, the one known if they already are opposites, or null if they can't be.
    /// </summary>
    private Link? LearnOpposite(Thought said, Thought other)
    {
        Thought reversed = theUKS.GetPlainLinkType(said) ?? said, kept = theUKS.GetPlainLinkType(other) ?? other;
        if (ReferenceEquals(reversed, kept)) return null;
        Thought inverseOf = theUKS.GetOrAddThought("inverseOf", "LinkType")!;
        // Told the other way round before: "bigger is the opposite of smaller".
        if (ReferenceEquals(kept.GetTargetOfFirstLinkOfType(inverseOf), reversed)) (reversed, kept) = (kept, reversed);
        Thought? known = reversed.GetTargetOfFirstLinkOfType(inverseOf);
        if (known is not null && !ReferenceEquals(known, kept)) return null;
        List<Link> facts = known is null ? theUKS.FindLinks(new Link(null, reversed, null)).ToList() : [];
        kept.AddLink("hasProperty", theUKS.GetOrAddThought("isAsymmetric", "Property")!);
        Link? learned = theUKS.GetLink(reversed, inverseOf, kept) ?? reversed.AddLink(inverseOf, kept);
        foreach (Link fact in facts)
        {
            if (!ReferenceEquals(fact.LinkType, reversed) || theUKS.GetLink(fact.From, reversed, fact.To) is not Link told || told.To is not Thought target) continue;
            target.AddLink(kept, told.From);
            told.From.RemoveLink(told);
        }
        ruleLearned = learned;
        return learned;
    }
}
