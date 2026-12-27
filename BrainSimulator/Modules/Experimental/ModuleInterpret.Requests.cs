#nullable enable

using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Requests (2026-12-25): what a visitor types first. "Hello" is answered by the reply its meaning isAnsweredBy, "Tell me
// about Fido" by everything known of Fido that a template can say, "Name some dogs" by the members known. Which request a
// sentence makes is its action template's (Knowledge.cs: respondingAction, describingAction, listingAction); the words are
// BasicWords' and the frames Templates.txt's. Requests are queries, so they store nothing.
public sealed partial class ModuleInterpret
{
    // At most this much is said in one answer.
    private const int MostFactsSaid = 8;
    private const int MostMembersSaid = 5;

    // The request the current sentence makes: its action template and what it is about; null for any other sentence.
    private (string Act, Link Asked, Thought About)? request;

    // What a request finds, or null if the meaning is no request.
    private List<Link>? RequestResults(string act, Link asked, Thought about)
    {
        if (act is not ("respondingAction" or "describingAction" or "listingAction")) return null;
        request = (act, asked, about);
        if (act == "describingAction") return KnownAbout(about);
        if (act == "listingAction") return MembersOf(about);
        return [asked];
    }

    private string RequestAnswer(List<Link> found, Thought sentence)
    {
        if (request is not var (act, asked, about)) return Reply("notKnownState");
        if (act == "listingAction") return Listed(found, asked, about, sentence);
        if (act == "describingAction") return Description(found, sentence);
        return about.GetTargetOfFirstLinkOfType("isAnsweredBy") is Thought state ? Reply(state.Label) : Reply("notUnderstoodState");
    }

    /// <summary>
    /// "How many legs does a dog have?" (has.number.?): the number told, if one was, else the count agent's. How many dogs the
    /// world has is how many are known. Nothing is kept of it: a question's changes are undone.
    /// </summary>
    private List<Link> CountOf(Thought owner, Thought type, Thought? asked)
    {
        Thought uncounted = Without(type, theUKS.Labeled("number")) ?? type;
        List<Link> had = Execute([new Link(owner, uncounted, asked)]);
        List<Link> told = had.Where(fact => fact.LinkType!.HasAncestor("number")).ToList();
        if (told.Count > 0 || AskedClass(asked) is not Thought kind) return told;
        List<Thought>? known = ReferenceEquals(owner, theUKS.Labeled("world")) ? kind.Descendants.Where(IsOneThing).ToList() : null;
        return theUKS.AddCount(owner, theUKS.GetPlainLinkType(uncounted)!, kind, known) is Link count ? [count] : had;
    }

    #region Describing

    /// <summary>
    /// What is known about a thing, the closest first: what it is, what was told of it, what was told of others about it
    /// ("Rover chased Fido", "Spot is in the yard"), then what it inherits. Whether each can be said is found out when it is said (Description).
    /// </summary>
    private List<Link> KnownAbout(Thought thing)
    {
        var known = new List<Link>();
        void Add(Link fact)
        {
            foreach (Link earlier in known)
                if (ReferenceEquals(earlier.From, fact.From) && ReferenceEquals(earlier.LinkType, fact.LinkType) && ReferenceEquals(earlier.To, fact.To)) return;
            known.Add(fact);
        }
        foreach (Link own in thing.LinksTo)
            if (ReferenceEquals(own.LinkType, isA)) Add(own);
        foreach (Link own in thing.LinksTo)
            if (IsAboutTheWorld(own)) Add(own);
        foreach (Link done in thing.LinksFrom)
            if (done.From is not null and not Link && !IsOpen(done.From) && IsAboutTheWorld(done)) Add(done);
        foreach (Link inherited in theUKS.GetAttributes(thing))
            if (IsAboutTheWorld(inherited) && inherited.LinkType!.HasProperty("isHistorical") != true)
                Add(new Link(thing, inherited.LinkType, inherited.To));
        return known;
    }

    // Whether a link says something about the world: no possibility or rule, and nothing kept about words or readings.
    private bool IsAboutTheWorld(Link fact) => fact.LinkType is Thought type && !ReferenceEquals(type, isA) &&
        !type.HasProperty("isPossible") && !type.HasProperty("isConditional") && !type.HasAncestor("languageLink") && !type.HasAncestor("hasProperty");

    // Each fact as a sentence, those a template can say: a fact placed in time or space or given a reason is said with it.
    private string Description(List<Link> facts, Thought sentence)
    {
        var said = new List<string>();
        // Not "The black dog is black": what a thing with no name is called by says that already.
        Thought about = request!.Value.About;
        List<Thought> calledBy = IsMadeReferent(about) && ReporterWords(about) is List<Thought> phrase
            ? phrase.Select(word => word.GetTargetOfFirstLinkOfType(means!)).OfType<Thought>().ToList() : [];
        foreach (Link fact in facts)
        {
            if (said.Count == MostFactsSaid) break;
            if (ReferenceEquals(fact.From, about) && fact.To is not null && calledBy.Contains(fact.To)) continue;
            string? text = null;
            foreach (Link attached in fact.LinksTo)
                if (text is null && IsAboutTheWorld(attached)) text = GenerateSentence(attached, sentence);
            text ??= SaidReport(fact) ?? GenerateSentence(fact, sentence);
            if (text is null) unsayable.Add(fact);
            else if (!said.Contains(text)) said.Add(text);
        }
        return said.Count > 0 ? string.Join(" ", said) : Reply("notKnownState");
    }

    #endregion

    #region Listing

    // The members of a class that have a word: its direct ones, else those further down.
    private List<Link> MembersOf(Thought kind)
    {
        foreach (IEnumerable<Thought> members in new[] { kind.Children, kind.Descendants })
        {
            var found = new List<Link>();
            foreach (Thought member in members)
                if (WordFor(member) is not null) found.Add(new Link(member, isA!, kind));
            if (found.Count > 0) return found;
        }
        return [];
    }

    // The word that means a thing in the language being said, if one does.
    private Thought? WordFor(Thought thing)
    {
        foreach (Link meaning in thing.LinksFrom)
            if (ReferenceEquals(meaning.LinkType, means) && meaning.From is Thought word && word.HasAncestor(wordType) && InLanguage(word)) return word;
        return null;
    }

    /// <summary>
    /// The members named: one for "a dog", as many as the number says for "3 dogs" (it lent itself to the relationship:
    /// listedBy.3), else several. Kinds are said in the plural when several are asked for ("Dogs and cats.").
    /// </summary>
    private string Listed(List<Link> found, Link asked, Thought kind, Thought sentence)
    {
        if (found.Count == 0) return Reply("noneKnownState");
        bool several = NounsOf(sentence).TryGetValue(kind, out var use) && use.Plural;
        int? number = null;
        foreach (string part in asked.LinkType!.Label.Split('.'))
            if (int.TryParse(part, out int count)) number = count;
        int wanted = number ?? (several ? MostMembersSaid : 1);
        var names = new List<string>();
        foreach (Link member in found)
        {
            if (names.Count == wanted) break;
            if (WordFor(member.From!) is not Thought word) continue;
            Thought? form = wanted > 1 && plural is not null ? FormsOf(word, plural).FirstOrDefault() : null;
            List<Thought> words = form is not null ? [form] : wanted == 1 && ReporterWords(member.From!) is List<Thought> phrase ? phrase : [word];
            formatAsClause = true;
            string name = Format(words);
            formatAsClause = false;
            // "Rover is a dog": first in its sentence, so not heard as a name; but it was never said with an article or
            // in the plural (it would be a common noun), and nothing is a rover.
            bool isLikeName = noun is not null && word.Parents.Contains(noun) && member.From!.Children.Count == 0;
            names.Add(isLikeName ? Capitalized(name) : name);
        }
        string list = names[^1];
        for (int at = names.Count - 2; at >= 0; at--)
            list = Reply(at == names.Count - 2 ? "andState" : "listState", ("firstPart", names[at]), ("restPart", list));
        return number is not null && names.Count < number ? Reply("fewerKnownState", ("listPart", list)) : Capitalized(list) + ".";
    }

    #endregion

    /// <summary>
    /// "My name is Charles", "Your name is Max": the one speaking or listening is named, so the word means them too, unless it already means something else.
    /// A new name replaces the one told before.
    /// </summary>
    private Link NameParticipant(Thought participant, Thought word)
    {
        Thought namedAs = LinkTypeOf("namedAs");
        foreach (Link former in participant.LinksTo.Where(link => ReferenceEquals(link.LinkType, namedAs)).ToList())
        {
            if (former.To is Thought formerWord) formerWord.RemoveLink(means!, participant);
            participant.RemoveLink(former);
        }
        bool meansOther = false;
        foreach (Link meaning in word.LinksTo.Where(link => link.LinkType == means).ToList())
        {
            // The concept a new word was given when it was read goes.
            if (meaning.To is Thought concept && MadeWhileReading(concept) && concept.LinksFrom.All(link => link.LinkType == means))
            {
                word.RemoveLink(meaning);
                concept.Delete();
            }
            else meansOther = true;
        }
        if (!meansOther)
        {
            foreach (Thought wordClass in word.Parents.Where(parent => parent.HasAncestor(wordType)).ToList()) word.RemoveParent(wordClass);
            word.AddParent("properNoun");
            word.AddLink(means!, participant);
        }
        return participant.AddLink(namedAs, word)!;
    }
}
