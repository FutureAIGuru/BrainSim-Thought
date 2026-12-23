#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// A yes/no question I answered "I don't know" or "No" stays open for its answer, or a correction, in the Added
// box (Add): "Is Fido in the yard?" "No, Fido is in a kitchen." "Yes, Fido is in the yard." "Is Spot bigger than
// Fido?" "I don't know." "Yes, because Spot is bigger than Rover and Rover is bigger than Fido." The reason's
// facts are stated, and the reason with each thing in it a variable is a rule: [x big.more y][y big.more z] ⇒
// [x big.more z]. Only a rule shape the UKS already acts on is learned yet, transitive, as
// [big.more->hasProperty->isTransitive], which queries follow (GetAttributes). The answer itself is stored only
// if the UKS can't recompute it: what follows from what is known is derived each time it is asked, not saved.
public sealed partial class ModuleInterpret
{
    // One relationship of an answer or its reason, by its ordinary type.
    private sealed record Fact(Thought From, Thought Type, Thought? To);

    // A yes/no question I couldn't answer: its text and what it asked, by label (the question's own
    // transaction is undone, so a Thought made while reading it is gone by the time the answer comes).
    // A question with no target ("Can Fido read?") has To null.
    private (string Text, string From, string Type, string? To)? pendingQuestion;

    // Keeps a yes/no question open for its answer or a correction (Interpret, after "I don't know" or "No").
    private void KeepOpen(string sentence, IEnumerable<Thought> asked)
    {
        if (asked.OfType<Link>().FirstOrDefault() is not Link query || query.From is not Thought from ||
            query.LinkType is not Thought type || from is Link || query.To is Link ||
            from.HasProperty("isWildcard") || query.To?.HasProperty("isWildcard") == true) return;
        pendingQuestion = (sentence, from.Label, (theUKS.GetPlainLinkType(type) ?? type).Label, query.To?.Label);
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
        string? reply = ModuleWord.FindWordsBySpelling(theUKS, first.ToLowerInvariant()).FirstOrDefault()?
            .GetTargetOfFirstLinkOfType(means)?.Label.ToLowerInvariant();
        string reason = "";
        if (rest.Length > 0)
        {
            int reasonEnd = rest.IndexOf(' ');
            string marker = reasonEnd < 0 ? rest : rest[..reasonEnd];
            reason = reasonEnd > 0 && ModuleWord.FindWordsBySpelling(theUKS, marker.ToLowerInvariant()).Any(word => word.HasAncestor("reasonWord"))
                ? rest[(reasonEnd + 1)..].Trim() : rest.Trim();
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
                if (!negative) learned = LearnRule(premises, conclusion);
            }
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
                ? $"Learned\n{learned} (weight {learned.Weight:0.00}, plastic): {type.Label} now chains in queries."
                : derived ? "Nothing to learn: the question is answered from what is known."
                : "Not learned: of rule shapes, only transitive ones are learned yet.");
        return report;
    }

    // A fact as a statement to execute (TYPE.!).
    private Link Statement(Fact fact) => new(fact.From, theUKS.GetOrAddThought(fact.Type.Label + ".!"), fact.To);

    // Whether a query finds the fact without its being stored: inherited, or along a transitive chain.
    private bool Derives(Fact fact) => theUKS.GetAttributes(fact.From)
        .Any(link => (fact.To is null || ReferenceEquals(link.To, fact.To)) && link.LinkType?.HasAncestor(fact.Type) == true);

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
        if (premises.Count != 2 || !premises.All(premise => ReferenceEquals(premise.Type, conclusion.Type)) ||
            !Chains(premises[0], premises[1], conclusion) && !Chains(premises[1], premises[0], conclusion)) return null;
        if (theUKS.Labeled("isTransitive") is not Thought isTransitive || conclusion.Type.HasProperty(isTransitive)) return null;
        Link? learned = conclusion.Type.AddLink("hasProperty", isTransitive);
        if (learned is null) return null;
        learned.Weight = 0.5f;
        learned.IsPlastic = true;
        return learned;

        static bool Chains(Fact first, Fact second, Fact result) =>
            ReferenceEquals(first.From, result.From) && ReferenceEquals(first.To, second.From) && ReferenceEquals(second.To, result.To) &&
            !ReferenceEquals(first.To, result.From) && !ReferenceEquals(first.To, result.To);
    }
}
