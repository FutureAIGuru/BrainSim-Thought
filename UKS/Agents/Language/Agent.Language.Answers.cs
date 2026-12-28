#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS.Helpers;

namespace UKS.Agents;

// A yes/no question I answered "I don't know" or "No" stays open for its answer, or a correction, in the Added
// box (Add): "Is Fido in the yard?" "No, Fido is in a kitchen." "Yes, Fido is in the yard." "Is Spot bigger than
// Fido?" "I don't know." "Yes, because Spot is bigger than Rover and Rover is bigger than Fido." The reason's
// facts are stated, and the reason with each thing in it a variable is a rule: [x big.more y][y big.more z] ⇒
// [x big.more z]. A rule is learned in a shape the UKS acts on (repairs batch, 2026-12-23, LearnRule): transitive
// ([big.more->hasProperty->isTransitive], which queries follow), symmetric ([x R y] ⇒ [y R x]: isCommutative, the reverse
// written with each statement), inverse ([y A x] ⇒ [x B y]: [B inverseOf A], stored one way and asked either way),
// one relationship implying another ([x A y] ⇒ [x B y]: [A entails B]), and otherwise a rule about the thing asked
// ([[fido is wet] IF [fido located outside]]). "No, because Fido is brown" to "Is Fido black?" learns that the values
// exclude each other (their class isExclusive). Each weak and plastic: one example is all there is. The answer itself is
// stored only if the UKS can't recompute it: what follows from what is known is derived each time it is asked, not saved.
public sealed partial class LanguageAgent
{
    // One relationship of an answer or its reason, by its ordinary type.
    private sealed record Fact(Thought From, Thought Type, Thought? To);

    // A yes/no question I couldn't answer: its text and what it asked, by label (the question's own
    // transaction is undone, so a Thought made while reading it is gone by the time the answer comes).
    // A question with no target ("Can Fido read?") has To null.
    private (string Text, string From, string Type, string? To)? pendingQuestion;

    // The last question answered, whatever the answer: a statement in the Added box corrects it ("What color is Fido?" "I
    // don't know." "Fido is brown."; "Fido is black." "No, Fido is brown."). It isn't waited for.
    private string? answeredQuestion;
    private readonly List<Link> answeredWith = new();
    private (string Text, string From, string Type, string? To)? answeredYesNo;

    /// <summary>The last question was answered "I don't know" and can be answered in the Added box.</summary>
    public bool TakesAnAnswer => answeredQuestion is not null && answeredWith.Count == 0;

    private void KeepCorrectable(string sentence, List<Thought> asked, List<Link> found)
    {
        if (request is not null) return;
        answeredQuestion = sentence;
        answeredWith.Clear();
        answeredWith.AddRange(found);
        var waiting = pendingQuestion;
        pendingQuestion = null;
        KeepOpen(sentence, asked.Where(IsQuery));
        answeredYesNo = pendingQuestion;
        pendingQuestion = waiting;
    }

    // "No" to an answer: what it said is not so. What was told goes; what still follows from what is known is denied.
    private void TakeBack(List<Link> answered)
    {
        theUKS.ChangeUndoably("No: " + answeredQuestion, () =>
        {
            foreach (Link fact in answered)
            {
                if (fact.From is not Thought from || fact.LinkType is not Thought type || from is Link) continue;
                if (theUKS.GetLink(from, type, fact.To) is Link told) from.RemoveLink(told);
                if (Derives(new Fact(from, type, fact.To)))
                    Execute([new Link(from, theUKS.GetOrAddThought(type.Label + ".NOT.!"), fact.To)]);
            }
        });
    }

    // A correction: "No, " (or "Yes, ") may come first; what follows is read as a statement of its own.
    private string Disagree(string text, bool rememberUnknownWords)
    {
        string question = answeredQuestion!;
        string statement = WithoutReplyWord(text, out bool denied);
        List<Link> answered = denied ? answeredWith.ToList() : [];
        // "Is Fido brown?" "Fido is brown." "No."
        if (denied && statement.Length == 0 && answered.Count > 0 && answeredYesNo is not null)
        {
            TakeBack(answered);
            pendingQuestion = answeredYesNo;
            return AnswerQuestion(text, rememberUnknownWords);
        }
        if (statement.Length == 0 || statement.EndsWith('?'))
        {
            Answer = Reply("sayWhatIsTrueState", ("sentencePart", question));
            return "";
        }
        string report = ReadInput(statement, rememberUnknownWords);
        if (lastWasQuery || lastOutcome != ReadOutcome.Understood)
        {
            answeredQuestion = question;
            return $"Not a correction of the answer to \"{question}\"\n\n" + report;
        }
        // "What color is Fido?" "Fido is brown." "No, Fido is black.": unless it says the same again.
        TakeBack(answered.Where(fact => !lastThings.Contains(fact.To!)).ToList());
        if (Answer == Reply("understoodState")) Answer = Reply("rememberState");
        return $"Correcting the answer to \"{question}\"\n\n" + report;
    }

    // What follows a reply word ("No, Fido is brown."), else all of it.
    private string WithoutReplyWord(string text, out bool denied)
    {
        string trimmed = text.Trim();
        int end = trimmed.IndexOfAny([' ', ',', '.', '!']);
        string first = end < 0 ? trimmed : trimmed[..end];
        string? reply = WordSpelling.FindWordsBySpelling(theUKS, first.ToLowerInvariant()).FirstOrDefault()?
            .GetTargetOfFirstLinkOfType(means!)?.Label.ToLowerInvariant();
        denied = reply == "negative";
        return reply is "affirmative" or "negative" ? end < 0 ? "" : trimmed[end..].TrimStart(' ', ',', '.', '!') : trimmed;
    }

    // Keeps a yes/no question open for its answer or a correction (Interpret, after "I don't know" or "No").
    private void KeepOpen(string sentence, IEnumerable<Thought> asked)
    {
        // "Is Fido hungry?" asks is-a and is: the class reading is kept only if it is the one asked.
        List<Link> queries = asked.OfType<Link>().ToList();
        Link? attribute = queries.FirstOrDefault(query => query.LinkType is Thought type && Unmooded(type) != isA);
        if ((attribute ?? queries.FirstOrDefault()) is not Link query || query.From is not Thought from ||
            query.LinkType is not Thought type) return;
        // "Does Lucy have a ball?" is answered about the class ("a red ball" is not kept).
        Thought? to = IsSought(query.To) && ((Link)query.To).To is null ? ((Link)query.To).From : query.To;
        if (from is Link || to is Link || from.HasProperty("isWildcard") || to?.HasProperty("isWildcard") == true) return;
        pendingQuestion = (sentence, from.Label, (theUKS.GetPlainLinkType(type) ?? type).Label, to?.Label);
    }

    /// <summary>
    /// The answer to the open question (Add): a reply word ("yes"), then optionally a word of reason
    /// ("because", class reasonWord) and the reason, one or more statements; without "because", what follows the
    /// reply word is read the same way, the answer said again ("Yes, Fido is in the yard") counting as no
    /// reason. The reason's facts are stated, one
    /// by one, and the rule the reason gives is learned if it has a shape the UKS acts on; then the question is
    /// asked again, and the answer is stored (as told) only if that doesn't find it. One undoable change.
    /// Anything else leaves the question open.
    /// </summary>
    private string AnswerQuestion(string text, bool rememberUnknownWords)
    {
        var open = pendingQuestion!.Value;
        string header = $"Answering \"{open.Text}\" with \"{text}\"";
        string trimmed = text.Trim();
        int end = trimmed.IndexOfAny([' ', ',', '.', '!']);
        string first = end < 0 ? trimmed : trimmed[..end];
        string rest = end < 0 ? "" : trimmed[end..].TrimStart(' ', ',', '.', '!');
        string? reply = WordSpelling.FindWordsBySpelling(theUKS, first.ToLowerInvariant()).FirstOrDefault()?
            .GetTargetOfFirstLinkOfType(means)?.Label.ToLowerInvariant();
        string reason = "";
        if (rest.Length > 0)
        {
            int reasonEnd = rest.IndexOf(' ');
            string marker = reasonEnd < 0 ? rest : rest[..reasonEnd];
            reason = reasonEnd > 0 && WordSpelling.FindWordsBySpelling(theUKS, marker.ToLowerInvariant()).Any(word => word.HasAncestor("reasonWord"))
                ? rest[(reasonEnd + 1)..].Trim() : rest.Trim();
        }
        // "Fido is brown.": what is so, said without yes or no.
        if (reply != "affirmative" && reply != "negative" && answeredQuestion is not null)
        {
            string corrected = Disagree(text, rememberUnknownWords);
            if (!lastWasQuery && lastOutcome == ReadOutcome.Understood) return corrected;
            pendingQuestion = open;
        }
        if (reply != "affirmative" && reply != "negative")
        {
            Answer = Reply("answerYesOrNoState", ("sentencePart", open.Text));
            return header + "\n\nNot an answer: a reply word (yes, no), then optionally \"because\" and the reason.";
        }
        pendingQuestion = null;
        bool negative = reply == "negative";
        // The question's things, by label: one first named in the question was undone with it, so it is made
        // again (in this change), after the reason is read, which may make it first.
        Thought from = null!, type = null!, asked = null!;
        Thought? to = null;
        Fact conclusion = null!;
        void ResolveQuestion()
        {
            from = theUKS.Labeled(open.From) ?? theUKS.GetOrAddThought(open.From)!;
            asked = theUKS.Labeled(open.Type) ?? theUKS.GetOrAddThought(open.Type)!;
            to = open.To is null ? null : theUKS.Labeled(open.To) ?? theUKS.GetOrAddThought(open.To);
            // "No": what is told is the negation ("No, because Fido can't read": Fido can't read books).
            type = negative ? theUKS.GetOrAddThought(asked.Label + ".NOT")! : asked;
            conclusion = new Fact(from, type, to);
        }
        var premises = new List<Fact>();
        var stated = new List<Link>();
        string? problem = null;
        bool derived = false;
        string rule = "";
        Link? learned = null;
        theUKS.TryChange($"{open.Text} {text}", () =>
        {
            if (reason.Length > 0)
            {
                if (!".?!".Contains(reason[^1])) reason += ".";
                Thought? covering = null;
                try { covering = Read(reason, rememberUnknownWords); }
                catch (Exception error) when (error is FormatException or UncertainSpellingException) { problem = error.Message; }
                List<Thought> meanings = covering is null ? [] : MeaningsOf(covering);
                if (meanings.Count == 0 || meanings.Any(IsQuery))
                {
                    problem ??= Reply("reasonNotReadState", ("sentencePart", reason));
                    return false;
                }
                ResolveQuestion();
                // The answer said again is not a reason for itself.
                foreach (Thought meaning in meanings) premises.AddRange(FactsOf(meaning).Where(fact => fact != conclusion));
                // The facts, not the sentence's meaning: "A and B" would also store the conjunction of A and B.
                foreach (Fact premise in premises) stated.AddRange(Execute([Statement(premise)]));
            }
            if (conclusion is null) ResolveQuestion();
            if (premises.Count > 0)
            {
                rule = RuleText(premises, conclusion);
                learned = negative ? LearnExclusion(premises, conclusion, asked) : LearnRule(premises, conclusion);
            }
            ruleLearned = learned;
            derived = negative ? Refuted(from, asked, to) : Derives(conclusion);
            if (!derived) stated.AddRange(Execute([Statement(conclusion)]));
            return true;
        });
        if (problem is not null)
        {
            pendingQuestion = open;
            Answer = problem;
            return header + "\n\nNot learned\n" + problem;
        }
        Answer = Reply("rememberState");
        string report = header + "\n\nStated\n" + string.Join("\n", stated.Select(link => link.ToString()).Distinct()) +
            (derived ? $"\n\nNot stored: [{from.Label}→{type.Label}→{to?.Label}] follows from what is known, so it is worked out when asked."
                     : $"\n\nStored as told: [{from.Label}→{type.Label}→{to?.Label}] doesn't follow from what is known.");
        if (rule.Length > 0)
            report += "\n\nThe reason as a rule (each thing a variable)\n" + rule + "\n\n" + (learned is not null
                ? $"Learned\n{learned} (weight {learned.Weight:0.00}, plastic)."
                : derived ? "Nothing to learn: the question is answered from what is known."
                : "Not learned: the reason has no shape I can use yet.");
        return report;
    }

    // A fact as a statement to execute (TYPE.!).
    private Link Statement(Fact fact) => new(fact.From, theUKS.GetOrAddThought(fact.Type.Label + ".!"), fact.To);

    // Whether a query finds the fact without its being stored: inherited, along a transitive chain, by a rule, or stored
    // the other way round by its inverse.
    private bool Derives(Fact fact)
    {
        if (fact.Type.GetTargetOfFirstLinkOfType("inverseOf") is Thought inverse && fact.To is Thought target)
            return theUKS.GetAttributes(target).Any(link => ReferenceEquals(link.To, fact.From) && link.LinkType?.HasAncestor(inverse) == true);
        if (theUKS.ApplyTestOrSetAction(new Link(fact.From, theUKS.GetOrAddThought(fact.Type.Label + ".?")!, fact.To)).Any()) return true;
        return theUKS.GetAttributes(fact.From)
            .Any(link => (fact.To is null || ReferenceEquals(link.To, fact.To)) && link.LinkType?.HasAncestor(fact.Type) == true);
    }

    // Whether what is known rules the relationship out, as a question's "No" does (Contradiction): an exclusive
    // fact, or its negation, for this target or with none ("can't read" rules out reading books).
    private bool Refuted(Thought from, Thought type, Thought? to) =>
        Contradiction(new Link(from, theUKS.GetOrAddThought(type.Label + ".?")!, to)) is not null;

    // The relationships a meaning states, a conjunction ("A and B") giving each of its parts. A part that is
    // not between two things (a described referent, a nested event) is left out.
    private IEnumerable<Fact> FactsOf(Thought meaning)
    {
        if (meaning is not Link link || link.LinkType is null || link.From is null) yield break;
        Thought type = theUKS.GetPlainLinkType(link.LinkType) ?? link.LinkType;
        if (link.From is Link && link.To is Link && ReferenceEquals(type, theUKS.Labeled("conjoinedWith")))
        {
            foreach (Fact fact in FactsOf(link.From).Concat(FactsOf(link.To))) yield return fact;
        }
        else if (link.From is not Link && link.To is not Link) yield return new Fact(link.From, type, link.To);
    }

    // A reason and its conclusion with each thing a variable, named in order of appearance from the
    // conclusion's source: [spot big.more rover][rover big.more fido] ⇒ [spot big.more fido] is
    // [x big.more y][y big.more z] ⇒ [x big.more z].
    private static string RuleText(List<Fact> premises, Fact conclusion)
    {
        string[] letters = ["x", "y", "z", "u", "v", "w"];
        var names = new Dictionary<Thought, string>(ReferenceEqualityComparer.Instance);
        string Name(Thought thing)
        {
            if (!names.TryGetValue(thing, out string? name))
                names[thing] = name = names.Count < letters.Length ? letters[names.Count] : "v" + names.Count;
            return name;
        }
        Name(conclusion.From);
        string Written(Fact fact) => $"[{Name(fact.From)} {fact.Type.Label}{(fact.To is null ? "" : " " + Name(fact.To))}]";
        string reason = string.Concat(premises.Select(Written));
        return reason + " ⇒ " + Written(conclusion);
    }

    // Learns the rule a reason gives, if it has the transitive shape ([x R y][y R z] ⇒ [x R z], one type R
    // throughout): R gets isTransitive, weakly and plastic, since one example is all there is. Null if the
    // shape is another, or R is already known to be transitive.
    private Link? LearnRule(List<Fact> premises, Fact conclusion)
    {
        if (premises.Count == 1 && conclusion.To is Thought target)
        {
            Fact premise = premises[0];
            // "Is Rover near Fido?" "Yes, because Fido is near Rover.": symmetric.
            if (ReferenceEquals(premise.Type, conclusion.Type) && ReferenceEquals(premise.From, target) && ReferenceEquals(premise.To, conclusion.From))
                return Weakly(conclusion.Type.HasProperty("isCommutative") ? null : conclusion.Type.AddLink("hasProperty", theUKS.GetOrAddThought("isCommutative", "Property")!));
            // "Is Rover smaller than Spot?" "Yes, because Spot is bigger than Rover.": inverse.
            if (!ReferenceEquals(premise.Type, conclusion.Type) && ReferenceEquals(premise.From, target) && ReferenceEquals(premise.To, conclusion.From))
                return Weakly(conclusion.Type.GetTargetOfFirstLinkOfType("inverseOf") is not null ? null
                    : conclusion.Type.AddLink(theUKS.GetOrAddThought("inverseOf", "LinkType")!, premise.Type));
            // "Did Fido see the cat?" "Yes, because Fido chased the cat.": one relationship implies the other.
            if (!ReferenceEquals(premise.Type, conclusion.Type) && ReferenceEquals(premise.From, conclusion.From) && ReferenceEquals(premise.To, target) &&
                CoreType(premise.Type) is Thought from && CoreType(conclusion.Type) is Thought to && !ReferenceEquals(from, to))
            {
                if (from.LinksTo.Any(link => link.LinkType?.Label == "entails" && ReferenceEquals(link.To, to))) return null;
                Thought entails = theUKS.GetOrAddThought("entails", "LinkType")!;
                // With its tense or modality too: ?? stands for the same parts on both sides (was.chases: was.sees).
                if (theUKS.GetOrAddThought("??." + from.Label) is Thought fromPattern && theUKS.GetOrAddThought("??." + to.Label) is Thought toPattern)
                    Weakly(fromPattern.AddLink(entails, toPattern));
                return Weakly(from.AddLink(entails, to));
            }
        }
        if (premises.Count == 2 && premises.All(premise => ReferenceEquals(premise.Type, conclusion.Type)) &&
            (Chains(premises[0], premises[1], conclusion) || Chains(premises[1], premises[0], conclusion)))
        {
            if (theUKS.Labeled("isTransitive") is not Thought isTransitive || conclusion.Type.HasProperty(isTransitive)) return null;
            return Weakly((PartSharingTransitivity(conclusion.Type, isTransitive) ?? conclusion.Type).AddLink("hasProperty", isTransitive));
        }
        // Any other reason about the thing asked: a rule about it ("Is Fido wet?" "Yes, because Fido is outside.").
        if (premises.Count > 0 && premises.All(premise => ReferenceEquals(premise.From, conclusion.From)))
        {
            // The same rule already learned about another thing of a class this one is in: a rule about the class, which
            // holds of each member (UKS: a class rule's conditions are its member's).
            if (KindSharingTheRule(premises, conclusion) is Thought kind)
            {
                Fact Of(Fact fact) => new(kind, fact.Type, fact.To);
                return Weakly(WriteRuleAbout(premises.Select(Of).ToList(), Of(conclusion)));
            }
            return Weakly(WriteRuleAbout(premises, conclusion));
        }
        return null;

        static Link? Weakly(Link? learned)
        {
            if (learned is null) return null;
            learned.Weight = 0.5f;
            learned.IsPlastic = true;
            return learned;
        }

        static bool Chains(Fact first, Fact second, Fact result) =>
            ReferenceEquals(first.From, result.From) && ReferenceEquals(first.To, second.From) && ReferenceEquals(second.To, result.To) &&
            !ReferenceEquals(first.To, result.From) && !ReferenceEquals(first.To, result.To);
    }

    // "Is Fido black?" "No, because Fido is brown.": the reason has the question's source and type with another target,
    // so the two targets exclude each other: the class they share becomes isExclusive (weakly). Null otherwise.
    private Link? LearnExclusion(List<Fact> premises, Fact conclusion, Thought asked)
    {
        if (conclusion.To is not Thought target || premises.Count != 1) return null;
        Fact premise = premises[0];
        if (!ReferenceEquals(premise.From, conclusion.From) || !ReferenceEquals(premise.Type, asked) || premise.To is not Thought other ||
            ReferenceEquals(other, target)) return null;
        Thought? shared = other.Parents.FirstOrDefault(parent => target.Parents.Contains(parent));
        if (shared is null || shared.HasProperty("isExclusive")) return null;
        Link? learned = shared.AddLink("hasProperty", theUKS.GetOrAddThought("isExclusive", "Property")!);
        if (learned is null) return null;
        learned.Weight = 0.5f;
        learned.IsPlastic = true;
        return learned;
    }

    // Writes [[x conclusion] IF [x premise] AND ...] as a rule (Rules: WriteRules), returning the first IF link.
    private Link? WriteRuleAbout(List<Fact> premises, Fact conclusion)
    {
        Thought conjoined = theUKS.GetOrAddThought("conjoinedWith.!")!;
        Thought condition = Statement(premises[0]);
        foreach (Fact premise in premises.Skip(1)) condition = new Link(condition, conjoined, Statement(premise));
        return WriteRules(new Link(Statement(conclusion), theUKS.GetOrAddThought("conditionalOn.!")!, condition)).FirstOrDefault();
    }

    // Two comparisons that chain (big.more, now old.more) have a part in common: more itself chains, so every other
    // comparison does. Only a part the type is composed of counts, not what it is a kind of (action: chasing doesn't
    // chain because following and preceding do).
    private static Thought? PartSharingTransitivity(Thought type, Thought isTransitive)
    {
        string[] parts = type.Label.Split('.');
        foreach (Thought part in type.Parents)
        {
            if (!parts.Contains(part.Label, StringComparer.OrdinalIgnoreCase)) continue;
            foreach (Thought other in part.Children)
                if (!ReferenceEquals(other, type) && other.LinksTo.Any(link => link.LinkType?.Label == "hasProperty" && ReferenceEquals(link.To, isTransitive)))
                    return part;
        }
        return null;
    }

    /// <summary>
    /// A class the thing a reason is about shares with another thing that already has the same rule (its conclusion's
    /// type and target, and conditions of the same types and targets, about itself): "Rover is green if Rover is outside"
    /// after "Fido is green if Fido is outside" gives dog. The nearest class both are in, not the roots. Null if none.
    /// </summary>
    private Thought? KindSharingTheRule(List<Fact> premises, Fact conclusion)
    {
        if (conclusion.To is not Thought target) return null;
        string possible = conclusion.Type.Label + ".?";
        string shape = string.Join("|", premises.Select(premise => $"{premise.Type.Label}>{premise.To?.Label}").OrderBy(text => text));
        // The nearest class first: another member of it with the same rule.
        foreach (Thought kind in conclusion.From.Ancestors)
        {
            if (kind.Label is "Thought" or "Object") break;
            foreach (Thought other in kind.Descendants)
            {
                if (ReferenceEquals(other, conclusion.From) || other is Link) continue;
                foreach (Link known in other.LinksTo)
                {
                    if (known.LinkType?.Label != possible || !ReferenceEquals(known.To, target)) continue;
                    var conditions = new List<string>();
                    bool aboutItself = true;
                    foreach (Link rule in known.LinksTo)
                        if (rule.LinkType?.Label == "IF" && rule.To is Link condition) CollectConditions(condition, other, conditions, ref aboutItself);
                    if (aboutItself && conditions.Count > 0 && string.Join("|", conditions.OrderBy(text => text)) == shape) return kind;
                }
            }
        }
        return null;
    }

    // A rule's conditions (through AND) as type>target, each about the given thing.
    private void CollectConditions(Link condition, Thought about, List<string> conditions, ref bool aboutItself)
    {
        if (condition.LinkType?.Label == "AND")
        {
            if (condition.From is Link left) CollectConditions(left, about, conditions, ref aboutItself);
            if (condition.To is Link right) CollectConditions(right, about, conditions, ref aboutItself);
            return;
        }
        if (!ReferenceEquals(condition.From, about)) aboutItself = false;
        Thought? type = condition.LinkType is null ? null : Unmooded(condition.LinkType);
        conditions.Add($"{type?.Label}>{condition.To?.Label}");
    }
}
