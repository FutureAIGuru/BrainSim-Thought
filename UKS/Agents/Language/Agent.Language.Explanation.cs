#nullable enable

using System.Collections.Generic;
using System.Linq;
using UKS.Helpers;

namespace UKS.Agents;

// Explaining a yes/no answer from the rules the UKS evaluated to reach it: the conditions that held
// (UKS.Why) give "because", the ones that failed (UKS.WhyNot) say why the answer is not known. A
// failed condition is either contradicted (Fido is inside, so not outside) or simply not known.
public sealed partial class LanguageAgent
{
    // The English frames of the explanations are reply phrases (Replies): becauseState, ruleState, butState,
    // notKnownWhetherState and refutedState, with andState joining conditions.

    // What ruled out the yes/no question executed last in this sentence, when it was not answered:
    // a known fact exclusive with it (Fido is in the yard, not the doghouse) or its negation.
    private Link? refutation;

    // A rule bearing on the question just asked: its result, its condition's leaves (the clauses an
    // AND joins), which held, and for each that failed, a fact that contradicts it (or null).
    private sealed record RuleEvidence(Link Result, List<Link> Conditions, List<Link> Held, List<(Link Condition, Link? Contradiction)> Failed);

    // The evidence for the yes/no question executed last in this sentence.
    private List<RuleEvidence> evidence = new();

    /// <summary>
    /// Records why a yes/no question was answered as it was: for each rule whose result is what was
    /// asked, which of its conditions held and which failed (and what contradicts those). Must be
    /// called right after the query, while UKS.Why and WhyNot still describe it.
    /// </summary>
    private void RecordEvidence(Link query)
    {
        var held = new HashSet<Link>(theUKS.Why(), ReferenceEqualityComparer.Instance);
        var failed = new HashSet<Link>(theUKS.WhyNot(), ReferenceEqualityComparer.Instance);
        evidence = RulesFor(query).Select(rule =>
        {
            List<Link> conditions = Leaves(rule.Condition).ToList();
            return new RuleEvidence(rule.Result, conditions, conditions.Where(held.Contains).ToList(),
                conditions.Where(failed.Contains).Select(condition => (condition, Contradiction(condition))).ToList());
        }).ToList();
    }

    // The stored rules whose result is the relationship a yes/no question asks about: possibilities
    // ([fido->is.?->wet]) on the subject with an IF to their condition.
    private IEnumerable<(Link Result, Link Condition)> RulesFor(Link query)
    {
        if (query.From is null || query.To is null || theUKS.GetPlainLinkType(query.LinkType) is not Thought type ||
            theUKS.Labeled(type.Label + ".?") is not Thought possible) yield break;
        foreach (Link result in query.From.LinksTo.Where(link => link.LinkType == possible && link.To == query.To))
            foreach (Link rule in result.LinksTo.Where(link => link.LinkType?.HasProperty("isConditional") == true))
                if (rule.To is Link condition) yield return (result, condition);
    }

    // The clauses of a condition: those an AND joins, at any depth.
    private static IEnumerable<Link> Leaves(Link condition) =>
        condition.LinkType?.HasProperty("isConjunction") == true
            ? new[] { condition.From, condition.To }.OfType<Link>().SelectMany(Leaves)
            : new[] { condition };

    // What is known that rules a condition out: a value exclusive with it ("inside" for "outside"),
    // or its explicit negation (is.not).
    private Link? Contradiction(Link? condition)
    {
        if (condition is null || Asserted(condition) is not Link assumed || assumed.From is null) return null;
        // Of a compound, only its denial: "Fido does not know that Rover is hungry".
        if (assumed.From is Link || assumed.To is Link)
            return theUKS.GetOrAddThought(assumed.LinkType.Label + ".NOT.?") is Thought denied
                ? theUKS.ApplyTestOrSetAction(new Link(assumed.From, denied, assumed.To)).FirstOrDefault() : null;
        // Spot is bigger than Fido, so Fido isn't bigger than Spot (LearnOpposite).
        if (assumed.To is Thought other && assumed.LinkType.HasProperty("isAsymmetric") &&
            theUKS.ApplyTestOrSetAction(new Link(other, condition.LinkType, assumed.From)).FirstOrDefault() is Link reversed) return reversed;
        List<Link> known = theUKS.GetAttributes(assumed.From).ToList();
        Thought? negation = theUKS.Labeled(assumed.LinkType.Label + ".not");
        // The past is ruled out only by its own denial ("Fido did not eat"): he was in many places.
        bool isPast = assumed.LinkType.HasProperty("isHistorical");
        return (isPast ? null : known.FirstOrDefault(fact => theUKS.LinksAreExclusive(assumed, fact))) ??
            // A negation with no target rules out every target: Fido can't read, so Fido can't read books.
            known.FirstOrDefault(fact => negation is not null && fact.LinkType == negation && (fact.To == assumed.To || fact.To is null));
    }

    // A possibility as the plain relationship it describes ([fido->located.?->outside] → located).
    private Link? Asserted(Link possibility) =>
        theUKS.GetPlainLinkType(possibility.LinkType) is Thought type ? new Link(possibility.From, type, possibility.To) : null;

    private string Clause(Link? fact) => fact is null ? "" : SaidReport(fact)?.TrimEnd('.') ?? GenerateClause(fact) ?? Unsayable(fact);

    /// <summary>
    /// What is answered when no template says a fact: that it is known and can't be said yet, never the relationship as if
    /// it were a sentence. The report shows the relationship (Query results).
    /// </summary>
    private string Unsayable(Link fact)
    {
        unsayable.Add(fact);
        return Reply("unsayableState");
    }

    // The facts of the current answer nothing could say (for the report).
    private readonly List<Link> unsayable = new();

    private string UnsayableReport() => unsayable.Count == 0 ? "" : "\n\nNo template says\n" + string.Join("\n", unsayable);

    private string Conditions(RuleEvidence rule) => Joined("andState", rule.Conditions.Select(condition => Clause(Asserted(condition))));

    /// <summary>
    /// One answer to a question: on an assumption, said with it ("Fido is wet if Fido is outside.");
    /// otherwise with the reason a rule gives, if one does.
    /// </summary>
    private string Answered(Link result, Thought question)
    {
        if (SaidReport(result) is string report) return report;
        if (result.LinkType?.Label == "namedAs" && result.From is not null && !CanBeReferredTo(result.From) && result.To is Thought ownName)
            return Reply(ReferenceEquals(result.From, theUKS.Labeled("speaker")) ? "yourNameState" : "myNameState", ("namePart", Capitalized(Spelling(ownName))));
        if (GenerateSentence(result, question) is not string answer) return Unsayable(result);
        return assumption is not null && Asserted(assumption) is Link assumed
            ? Reply("ruleState", ("resultPart", answer.TrimEnd('.')), ("conditionPart", Clause(assumed))) + "."
            : WithReason(answer, result);
    }

    /// <summary>
    /// A report said back ("Rover said that Fido is brown."): [rover→was.says→[fido→is.?→brown]], said with the reporting
    /// verb that means the relationship, in its tense, and what was reported as a clause. Null if the result is no report.
    /// </summary>
    private string? SaidReport(Link result)
    {
        if (result.To is not Link reported || result.From is null || result.LinkType is null ||
            theUKS.Labeled(CoreType(result.LinkType).Label + ".!") is not Thought write) return null;
        Thought? verb = null;
        foreach (Link meaning in write.LinksFrom)
            if (meaning.LinkType == means && meaning.From is Thought word && word.HasAncestor("reportingVerb") && InLanguage(word)) { verb = word; break; }
        if (verb is null) return null;
        bool isPast = result.LinkType.HasProperty("isHistorical"), isDenied = result.LinkType.HasAncestor("NOT");
        // Denied, the verb is in its plain form ("Fido does not know that ..."); in the present it is the base word itself.
        Thought? said = isDenied || isPast
            ? theUKS.Labeled(isDenied ? "plural" : "pastTense") is Thought form ? FormsOf(verb, form).FirstOrDefault() : null : verb;
        if (said is null) return null;
        if (ReporterWords(SaidBack(result.From)) is not List<Thought> reporterWords) return null;
        // "You think", "I think": the plain form.
        if (!isDenied && !isPast && reporterWords[0] is Thought first && (first.HasProperty("agreesAsPlural") || first.HasProperty("takesPlainForm")))
            said = FormsOf(verb, plural).FirstOrDefault() ?? said;
        formatAsClause = true;
        string reporter = Capitalized(Format(reporterWords));
        formatAsClause = false;
        string state = !isDenied ? "reportState" : isPast ? "deniedPastReportState" : "deniedReportState";
        return Reply(state, ("reporterPart", reporter), ("verbPart", Spelling(said)), ("clausePart", Clause(Asserted(reported) ?? reported)));
    }

    // Who said or thinks something, as a noun phrase ("Rover", "the cat", "you"); null if nothing says it.
    private List<Thought>? ReporterWords(Thought reporter)
    {
        if (theUKS.Labeled("nounPhrase") is not Thought nounPhrase || theUKS.Labeled("clauseTemplate")?.GetTargetOfFirstLinkOfType(hasWords!) is not SeqElement pattern)
            return null;
        foreach (SeqElement element in theUKS.EnumerateSequenceElements(pattern))
            if (element.VLU.HasAncestor(nounPhrase))
                foreach (List<Thought> words in Express(element.VLU, reporter))
                {
                    bool fits = true;
                    for (int index = 0; index + 1 < words.Count; index++)
                        if (!MayPrecede(words[index], words[index + 1], Heads(words, index + 1))) fits = false;
                    if (fits) return words;
                }
        return null;
    }

    /// <summary>
    /// A yes answer with its reason: "Fido is wet, because Fido is outside." Unchanged when no rule
    /// with all its conditions met supports it (the fact is simply stored, or inherited).
    /// </summary>
    private string WithReason(string answer, Link result) =>
        HeldRule(result) is RuleEvidence rule ? Reply("becauseState", ("resultPart", answer.TrimEnd('.')), ("conditionPart", Conditions(rule))) : answer;

    /// <summary>
    /// The answer to "Why ...?" (a template that asksReason): the reason a rule gives ("Because Fido is
    /// outside."), else the fact and that no reason is known ("Fido is black, but I don't know why.").
    /// </summary>
    private string ReasonFor(Link result, Thought question) =>
        HeldRule(result) is RuleEvidence rule ? Reply("reasonState", ("conditionPart", Conditions(rule))) :
        ToldReason(result) is Link reason ? Reply("reasonState", ("conditionPart", Clause(reason))) :
            Reply("noReasonState", ("resultPart", (GenerateSentence(result, question) ?? Unsayable(result)).TrimEnd('.')));

    /// <summary>
    /// A reason told for the stored fact an answer is ("Fido is green because Fido is outside": the core's BECAUSE link
    /// from the fact), if one was told.
    /// </summary>
    private Link? ToldReason(Link result)
    {
        if (theUKS.GetLink(result.From, result.LinkType, result.To) is not Link stored || theUKS.Labeled("BECAUSE") is not Thought because)
            return null;
        foreach (Link reason in stored.LinksTo)
            if (ReferenceEquals(reason.LinkType, because) && reason.To is Link told) return told;
        return null;
    }

    // A rule supporting an answer: its result is the answer's, and all its conditions held.
    private RuleEvidence? HeldRule(Link result) =>
        evidence.FirstOrDefault(rule => rule.Result.To == result.To && rule.Held.Count == rule.Conditions.Count);

    /// <summary>
    /// Why an answer is not known, from each rule that could have given it: "Fido is wet if Fido is
    /// outside, but Fido is inside." or "..., but I don't know whether Fido is outside." Empty when
    /// no rule bears on the question.
    /// </summary>
    private string WhyNotKnown() => string.Join(" ", evidence.Where(rule => rule.Failed.Count > 0).Select(rule =>
        Reply("butState", ("rulePart", Reply("ruleState", ("resultPart", Clause(Asserted(rule.Result))), ("conditionPart", Conditions(rule)))),
            ("factPart", Joined("andState", rule.Failed.Select(failed => failed.Contradiction is Link known
                ? Clause(known) : Reply("notKnownWhetherState", ("clausePart", Clause(Asserted(failed.Condition))))))))));
}
