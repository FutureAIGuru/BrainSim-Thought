#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Names for two things, and two names for one (repairs batch, 2026-12-23). Naming a thing made from a description with
// a name some known thing already has ("The black cat is named Felix", Felix known):
//  - if the known thing could be the described one (of its class, nothing said of either excluding the other), they are
//    one: what was said of the new one moves to the known one (Merge);
//  - otherwise ("The brown horse is named Felix", Felix a cat) the word gets a second meaning, a thing of its own
//    (felix1): one word, two things.
// Reading a noun with several meanings (WithSenses), the one taken is the one the sentence fits: what its relationships
// expect ("Fido is in the pen": located expects a location, so the enclosure, not the writing pen), then what the store
// knows each one, or its class, does ("Felix neighed" if horses neigh), else the one mentioned most recently, else the
// first, and for a name the answer says which was taken.
public sealed partial class ModuleInterpret
{
    /// <summary>Whether a known thing could be the thing a description made: of its class, nothing excluding the other.</summary>
    private bool CouldBeTheSame(Thought known, Thought made)
    {
        Thought? kindOf = made.Parents.FirstOrDefault();
        if (kindOf is null || !known.HasAncestor(kindOf)) return false;
        var knownFacts = theUKS.GetAttributes(known).ToList();
        foreach (Link fact in made.LinksTo.ToList())
        {
            if (fact.LinkType == isA || fact.LinkType?.Label == "hasProperty") continue;
            foreach (Link other in knownFacts)
                if (!ReferenceEquals(other.To, fact.To) && theUKS.LinksAreExclusive(fact, other)) return false;
        }
        return true;
    }

    /// <summary>
    /// The made thing is the known one: each relationship it is in moves to the known thing (with what is said of the
    /// relationship itself), and it is deleted.
    /// </summary>
    private List<Link> Merge(Thought made, Thought known)
    {
        var moved = new List<Link>();
        Thought isInstance = theUKS.GetOrAddThought("isInstance", "Property")!;
        foreach (Link link in made.LinksTo.ToList())
        {
            if (link.LinkType == isA && known.HasAncestor(link.To!) || link.LinkType?.Label == "hasProperty" && link.To == isInstance)
                continue;
            if (theUKS.AddStatement(known, link.LinkType!, link.To!) is Link copy)
            {
                MoveAttached(link, copy);
                moved.Add(copy);
            }
        }
        foreach (Link link in made.LinksFrom.ToList())
        {
            if (link.LinkType == means || link.From is null) continue;
            if (theUKS.AddStatement(link.From, link.LinkType!, known) is Link copy)
            {
                MoveAttached(link, copy);
                moved.Add(copy);
            }
        }
        int recent = recentInstances.FindIndex(thing => ReferenceEquals(thing, made));
        if (recent >= 0) recentInstances[recent] = known;
        made.Delete();
        return moved;
    }

    // What is said of a relationship (placed somewhere, at a time) is said of its copy.
    private void MoveAttached(Link from, Link to)
    {
        foreach (Link attached in from.LinksTo.ToList())
            if (attached.LinkType is Thought type && attached.To is Thought target) theUKS.AddStatement(to, type, target);
    }

    // A label for a second thing of the same name: felix1, felix2, ...
    private string SecondName(string name)
    {
        for (int suffix = 1; ; suffix++)
            if (theUKS.Labeled(name + suffix) is null) return name + suffix;
    }

    /// <summary>
    /// The winner's meanings with each proper noun that means several things taken as the one the sentence means: the
    /// one whose known relationships (its own or its class's) include the relationship said of it, else the one
    /// mentioned most recently, else the first. Each choice is noted for the report, and for the answer if nothing
    /// but order decided it.
    /// </summary>
    private List<Thought> WithSenses(List<Thought> meanings, Thought sentence, out string note, out string answerNote)
    {
        note = "";
        answerNote = "";
        var seen = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        for (SeqElement? element = sentence.GetTargetOfFirstLinkOfType(hasWords) as SeqElement; element is not null; element = element.NXT)
        {
            Thought word = element.VLU;
            if (!seen.Add(word) || !word.HasAncestor("noun")) continue;
            var senses = new List<Thought>();
            foreach (Link link in word.LinksTo)
                if (link.LinkType == means && link.To is Thought sense && sense is not Link) senses.Add(sense);
            if (senses.Count < 2) continue;
            Thought bound = senses[0];
            var uses = new List<Link>();
            foreach (Thought meaning in meanings) CollectUses(meaning, bound, uses);
            if (uses.Count == 0) continue;

            Thought? chosen = BestExpected(senses, uses, bound);
            string how = chosen is null ? "" : "what its relationship expects";
            if (chosen is null)
            {
                chosen = BestKnownFit(senses, uses, bound);
                how = chosen is null ? "" : "what is known of it";
            }
            if (chosen is null)
                foreach (Thought recent in recentInstances)
                    if (senses.Contains(recent)) { chosen = recent; how = "mentioned last"; break; }
            if (chosen is null && !word.HasAncestor("properNoun"))
            {
                chosen = bound;
                how = "the first known";
            }
            if (chosen is null)
            {
                chosen = bound;
                how = "the first known";
                answerNote += " " + Reply("senseTakenState", ("namePart", Capitalized(Spelling(word))),
                    ("kindPart", chosen.Parents.FirstOrDefault() is Thought kindOf ? Name(kindOf) : chosen.Label));
            }
            RememberInstance(chosen);
            note += $"\n{Spelling(word)} → {chosen.Label} ({how}; also {string.Join(", ", senses.Where(sense => sense != chosen).Select(sense => sense.Label))})";
            if (ReferenceEquals(chosen, bound)) continue;
            var replaced = new List<Thought>();
            foreach (Thought meaning in meanings) replaced.Add(SubstitutedOutsideDescriptors(meaning, bound, chosen));
            meanings = replaced;
        }
        if (note != "") note = "\n\nSenses" + note;
        return meanings;
    }

    /// <summary>
    /// The one candidate that best meets what the relationships said of it expect of their source or target (Fit), if one
    /// does better than the others.
    /// </summary>
    private Thought? BestExpected(List<Thought> candidates, List<Link> uses, Thought bound)
    {
        Thought? expectsTarget = theUKS.Labeled("expectsTarget");
        if (expectsTarget is null) return null;
        int best = int.MinValue;
        var bestCandidates = new List<Thought>();
        foreach (Thought candidate in candidates)
        {
            int fit = 0;
            foreach (Link use in uses)
                fit += Fit(new Link(ReferenceEquals(use.From, bound) ? candidate : use.From, use.LinkType,
                    ReferenceEquals(use.To, bound) ? candidate : use.To), expectsTarget);
            if (fit > best) { best = fit; bestCandidates.Clear(); }
            if (fit == best) bestCandidates.Add(candidate);
        }
        return bestCandidates.Count == 1 ? bestCandidates[0] : null;
    }

    /// <summary>
    /// The one candidate the store knows best to do what is said of it here (the uses, in which it stands as bound):
    /// what it or its class is known to do with the same target, else with any; null if none or several fit best.
    /// </summary>
    private Thought? BestKnownFit(List<Thought> candidates, List<Link> uses, Thought bound)
    {
        int best = 0;
        var bestCandidates = new List<Thought>();
        foreach (Thought candidate in candidates)
        {
            int fit = KnownFit(candidate, uses, bound);
            if (fit > best) { best = fit; bestCandidates.Clear(); }
            if (fit == best && fit > 0) bestCandidates.Add(candidate);
        }
        return bestCandidates.Count == 1 ? bestCandidates[0] : null;
    }

    // How well the store knows a thing (or its class) to have the relationships said of it here, either way round:
    // 2 the same relationship to the same other thing, 1 the same relationship, 0 neither.
    private int KnownFit(Thought thing, List<Link> uses, Thought bound)
    {
        int fit = 0;
        foreach (Link use in uses)
        {
            if (use.LinkType is null) continue;
            Thought type = Unmooded(use.LinkType);
            if (type == isA) continue;
            Thought core = CoreType(type);
            bool asSource = ReferenceEquals(use.From, bound);
            Thought? other = asSource ? use.To : use.From;
            foreach (Thought about in thing.AncestorsWithSelf())
            {
                if (about.Label is "Thought" or "Object") break;
                IEnumerable<Link> links = asSource ? about.LinksTo : about.LinksFrom;
                foreach (Link known in links)
                {
                    if (known.LinkType is not Thought knownType || knownType == isA || !ReferenceEquals(CoreType(knownType), core)) continue;
                    Thought? knownOther = asSource ? known.To : known.From;
                    bool sameOther = other is not null && knownOther is not null &&
                        (ReferenceEquals(knownOther, other) || other.HasAncestor(knownOther));
                    fit = Math.Max(fit, sameOther ? 2 : 1);
                }
            }
        }
        return fit;
    }

    // A relationship type as stated or asked (chases.! or chases.?: chases); any other type as it is.
    private Thought Unmooded(Thought type) =>
        type.HasProperty(setRelationship) || type.HasProperty("isPossible") ? theUKS.GetPlainLinkType(type) ?? type : type;

    // A relationship type without its tense, aspect or modality (was.chases.ongoing: chases).
    private Thought CoreType(Thought type)
    {
        Thought plain = Unmooded(type);
        Thought? linkTypeModifier = theUKS.Labeled("linkTypeModifier");
        while (plain.Label.Contains('.'))
        {
            Thought? next = null;
            foreach (Thought parent in plain.Parents)
                if (!parent.HasProperty("isHistorical") && !parent.Label.Equals("was", StringComparison.OrdinalIgnoreCase) &&
                    (linkTypeModifier is null || !parent.HasAncestor(linkTypeModifier)) &&
                    plain.Label.Contains(parent.Label, StringComparison.OrdinalIgnoreCase)) { next = parent; break; }
            if (next is null || ReferenceEquals(next, plain)) break;
            plain = next;
        }
        return plain;
    }
}
