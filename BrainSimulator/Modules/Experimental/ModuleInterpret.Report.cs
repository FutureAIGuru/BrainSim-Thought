#nullable enable

using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// The diagnostic report Interpret returns (the dialog's Details box), kept apart from the pipeline so
// Interpret reads as its stages. Tests assert on this text.
public sealed partial class ModuleInterpret
{
    private string StillLearningNote => " " + Reply("stillLearningState");

    private const string NotUnderstoodReport =
        "\n\nNot understood\nNo template covers the whole sentence, so nothing was stored or learned." +
        "\nThe next input is taken as saying it another way, unless it is a question or unrelated.";

    /// <summary>
    /// What recognition found: the sentence's words, the templates matched, each word's classes and
    /// templates, the meanings bound, and the competing whole-sentence readings if there are several.
    /// </summary>
    private string RecognitionReport(Thought sentenceThought, List<Thought> templates, List<Thought> meanings, List<Thought> readings)
    {
        SeqElement sequence = (SeqElement)sentenceThought.GetTargetOfFirstLinkOfType(hasWords)!;
        string words = string.Join("", wordsRead.Select(line => line + "\n")) + "Sentence input: " + sequence;
        string templateText = templates.Count == 0
            ? "No matching templates."
            : "Templates\n" + string.Join("\n", templates.Select(
                template => template.Label + "    " + template.GetTargetOfFirstLinkOfType(hasWords)));
        string attachments = string.Join("\n", theUKS.EnumerateSequenceElements(sequence).Select(element =>
            element.VLU.Label + " (" + string.Join(", ", WordProperties(element)) + ")" +
            "    " + string.Join(", ", TemplatesCovering(element).Select(template => template.Label))));
        string meaningText = string.Join("\n", meanings.Select(meaning => meaning.ToString()));
        string languageText = "\nLanguage: " + (sentenceLanguage is null ? "not settled by the words: every language's templates tried"
            : sentenceLanguage.Label + " (only its templates tried)");
        string report = words + languageText + "\n\nWord attachments\n" + attachments + "\n\n" + templateText +
            "\n\nMeanings\n" + meaningText;
        if (readings.Count > 1)
            report += "\n\nCompeting readings (the strongest is acted on)\n" +
                string.Join("\n", readings.Select(reading => $"{TemplateOf(reading).Label}  weight {TemplateOf(reading).Weight:0.00}"));
        return report;
    }

    /// <summary>
    /// For a sentence nothing read: how far the sentence templates got from its first word (the engine's
    /// FurthestWalk), those that read furthest, and where each stopped. Where a phrase was needed and none was
    /// recorded, the phrases of that class are tried at that word the same way, and a template's reach counts what
    /// they read (clauseTemplate reads "the ball", then copulaPredicate "is" before it stops at "mine"). Where a
    /// word was needed, the word's classes. Diagnostic only: nothing is read or recorded.
    /// </summary>
    private string WhyNotReport(Thought sentenceThought)
    {
        if (sentenceStage is null || sentenceThought.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement first) return "";
        var attempts = new Dictionary<(Thought, SeqElement), Attempt?>();
        List<Attempt> furthest = FurthestOf(SentenceTemplates(), first, 0, attempts);
        var lines = new List<string>();
        if (furthest.Count == 0)
        {
            lines.Add($"No sentence template takes the first word, {Quoted(first, first)}.");
            lines.Add("    " + WordClassesText(first));
        }
        else
        {
            lines.Add("(the sentence templates that read furthest from the first word, and where each stopped)");
            foreach (Attempt attempt in furthest.Take(MaxShown)) Describe(attempt, "", lines);
            if (furthest.Count > MaxShown) lines.Add($"(and {furthest.Count - MaxShown} more that read as far)");
        }
        return "\n\nWhy nothing read it\n" + string.Join("\n", lines);
    }

    private const int MaxShown = 6;
    private const int MaxDepth = 4;

    // A template tried at a word: its furthest walk, the furthest attempts of the phrases that could have filled the
    // element it stopped at, and the last word read by it or by them.
    private sealed record Attempt(Thought Template, RecognitionAgents.PartialWalk Walk, List<Attempt> Inner, SeqElement? Reach);

    // The sentence templates recognition walks in the language being read (not those kept for saying only).
    private IEnumerable<Thought> SentenceTemplates() => templateRoot.Children.Where(IsWalked);

    // The templates and phrases of a class recognition walks (one standing for its head's class is not included).
    private IEnumerable<Thought> PhrasesOf(List<Thought> classes) =>
        patternRoot.Descendants.Distinct().Where(template => IsWalked(template) && classes.Any(wordClass => template.HasAncestor(wordClass)));

    private bool IsWalked(Thought template) =>
        template.GetTargetOfFirstLinkOfType(hasWords) is SeqElement && !template.HasProperty("saysOnly") &&
        (LanguageOf(template) is not Thought language || ReferenceEquals(language, currentLanguage));

    // Of the templates tried at a word, those whose attempts read furthest (none if none read a word).
    private List<Attempt> FurthestOf(IEnumerable<Thought> templates, SeqElement start, int depth, Dictionary<(Thought, SeqElement), Attempt?> attempts)
    {
        List<Attempt> reading = templates.Select(template => Try(template, start, depth, attempts))
            .OfType<Attempt>().Where(attempt => attempt.Reach is not null).ToList();
        if (reading.Count == 0) return [];
        SeqElement end = reading.Select(attempt => attempt.Reach!).Aggregate((one, other) => IsAfter(other, one) ? other : one);
        List<Attempt> furthest = reading.Where(attempt => ReferenceEquals(attempt.Reach, end)).ToList();
        // One that read nothing itself only repeats the phrases it stopped for ("A and B" before its first clause).
        return furthest.Any(attempt => attempt.Walk.Steps.Count > 0) ? furthest.Where(attempt => attempt.Walk.Steps.Count > 0).ToList() : furthest;
    }

    // A template tried at a word (each once; null while being tried, so a phrase that starts with its own class ends).
    private Attempt? Try(Thought template, SeqElement start, int depth, Dictionary<(Thought, SeqElement), Attempt?> attempts)
    {
        if (attempts.TryGetValue((template, start), out Attempt? known)) return known;
        attempts[(template, start)] = null;
        RecognitionAgents.PartialWalk walk = theUKS.FurthestWalk(sentenceStage!, template, start, WalkRulesOf());
        List<Attempt> inner = walk.StoppedAt is SeqElement needed && walk.Input is SeqElement word && UKS.UKS.IsWildcard(needed.VLU) && depth < MaxDepth
            ? FurthestOf(PhrasesOf(ElementClasses(needed.VLU).ToList()), word, depth + 1, attempts) : [];
        SeqElement? reach = inner.Count > 0 ? inner[0].Reach : walk.Steps.Count > 0 ? walk.Steps[^1].Last : null;
        return attempts[(template, start)] = new Attempt(template, walk, inner, reach);
    }

    // Whether a sentence word comes after another.
    private static bool IsAfter(SeqElement later, SeqElement earlier)
    {
        for (SeqElement? word = earlier.NXT; word is not null; word = word.NXT)
            if (ReferenceEquals(word, later)) return true;
        return false;
    }

    // An attempt as a line (what filled each element, then why it stopped), then the phrases tried where it stopped,
    // or, if none read a word there, what the word there is.
    private void Describe(Attempt attempt, string indent, List<string> lines)
    {
        RecognitionAgents.PartialWalk walk = attempt.Walk;
        string read = string.Join(", ", walk.Steps.Select(step =>
            $"{Quoted(step.First, step.Last)} as {step.Element.VLU.Label}" + (step.Match is null ? "" : $" ({TemplateOf(step.Match).Label})")));
        string stop = (walk.StoppedAt, walk.Input) switch
        {
            (null, null) => "read to its end",
            (null, SeqElement rest) => "read to its end, but the sentence goes on: " + Quoted(rest, null),
            (SeqElement element, null) => $"the sentence ended before {element.VLU.Label}",
            (SeqElement element, SeqElement at) => $"nothing at {Quoted(at, null)} fills {element.VLU.Label}",
        };
        lines.Add(indent + attempt.Template.Label + ": " + (read == "" ? "" : read + "; ") + stop);
        if (walk.StoppedAt is not SeqElement needed || walk.Input is not SeqElement word) return;
        string inner = indent + "    ";
        if (!UKS.UKS.IsWildcard(needed.VLU)) { lines.Add(inner + $"it needs the word {Spelling(needed.VLU)}"); return; }
        if (attempt.Inner.Count == 0) { lines.Add(inner + WordClassesText(word)); return; }
        foreach (Attempt phrase in attempt.Inner.Take(MaxShown)) Describe(phrase, inner, lines);
        if (attempt.Inner.Count > MaxShown) lines.Add(inner + $"(and {attempt.Inner.Count - MaxShown} more that read as far)");
    }

    // What a sentence word can be read as, with each reading's classes.
    private string WordClassesText(SeqElement word) =>
        $"{Quoted(word, word)} is " + string.Join(" or ", ValuesOf(word).Select(value =>
            value.Label + " (" + string.Join(", ", value.Parents.Select(parent => parent.Label)) + ")"));

    // The words first..last (to the end of the sentence if last is null) in quotes, each as it was read: its base
    // word in the form of its inflection ("was", not "is").
    private string Quoted(SeqElement first, SeqElement? last)
    {
        var words = new List<string>();
        for (SeqElement? word = first; word is not null; word = word.NXT)
        {
            words.Add(InflectionOf(word) is Thought inflection && FormsOf(word.VLU, inflection).FirstOrDefault() is Thought form
                ? Spelling(form) : Spelling(word.VLU));
            if (ReferenceEquals(word, last)) break;
        }
        return "\"" + string.Join(" ", words) + "\"";
    }

    private static string WeightReport(Thought template, float before, bool wasPlastic) =>
        $"\n\nTemplate {template.Label}: weight {before:0.00}, now {template.Weight:0.00}" +
        (wasPlastic && !template.IsPlastic ? " (consolidated)" : template.IsPlastic ? " (plastic)" : "");

    private static string StatementReport(List<Link> executed) =>
        executed.Count == 0 ? "" : "\n\nExecuted relationships\n" + string.Join("\n", executed);

    private static string QueryReport(List<Link> results, string answer) =>
        "\n\nQuery results\n" + (results.Count == 0 ? "No matching relationships." : string.Join("\n", results)) +
        "\n\nAnswer\n" + answer;

    private string UncertainSpellingReport(UncertainSpellingException question) =>
        $"\"{question.Typed}\" is not a known word, but is close to \"{Spelling(question.Suggestion)}\"." +
        "\nAnswer yes to read it that way, or no to take it as a new word.";
}
