#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// ModuleInterpret is split by stage: this file holds the vocabulary fields, Input and Interpret (the
// pipeline, stage by stage), the text boundary and Execute; ModuleInterpret.Knowledge.cs the template
// definitions; .Recognition.cs GetTemplates and GetMeanings; .Generation.cs GenerateSentence;
// .Reference.cs described noun phrases; .Teaching.cs, .Learning.cs, .Spelling.cs; .Report.cs the
// diagnostic report text.
public sealed partial class ModuleInterpret : ModuleBase
{
    #region Initialization

    private Thought? hasWords;
    private Thought? templateRoot;
    private Thought? phraseRoot;
    private Thought? patternRoot;
    private Thought? vlu;
    private Thought? means;
    private Thought? templateSequenceSearch;
    private Thought? matchesTemplate;
    private Thought? isWildcard;
    private Thought? wordType;
    private Thought? unknownWordType;
    private Thought? wordRoot;
    private Thought? fills;
    private Thought? hasInflection;
    private Thought? marksInflection;
    private Thought? inflectedAs;
    private Thought? inflectionRoot;
    private Thought? addsMeaning;
    private Thought? asksQuestion;
    private Thought? article;
    private Thought? noun;
    private Thought? plural;
    private Thought? singular;
    private Thought? agreesInNumber;
    private Thought? setRelationship;
    private Thought? precedesWord;
    private Thought? precedesWordStartingWith;
    private Thought? followsWord;
    private Thought? closedClass;
    private Thought? joinsClauses;
    // The inflection rules, for contractions (Contracted).
    private ModuleInflect? inflector;
    private Thought? clause;
    private Thought? matchRoot;
    private Thought? matchOf;
    private Thought? startsMatch;
    private Thought? endsAt;
    private Thought? inMatch;
    private Thought? isA;
    private Thought? spelled;
    private Thought? wordForm;

    public override void Fire() => Init();

    public override void Initialize() => LoadLanguageKnowledge();

    public override void UKSInitializedNotification() => LoadLanguageKnowledge();

    #endregion

    /// <summary>
    /// The reply to the last Input: the English answer to a query ("I don't know." when nothing
    /// matched), "OK." when a statement was executed, or why the sentence could not be used.
    /// </summary>
    public string Answer { get; private set; } = "";

    // The last sentence that was not understood, while the system waits for it to be explained.
    private string? pendingSentence;

    // The last sentence read, and whether what it stated was kept: relationships typed next correct
    // how it was understood (ExplainWithRelationships).
    private string? lastSentence;
    private bool lastSentenceKept;

    // Off while teaching reads the sentence it is taught: a guess made then would outlive the reading
    // that made it, and beat the template being learned when the sentence is read again (Guesses).
    private bool classifyUnknownWords = true;

    // The unknown words the last sentence's reading gave a class (ClassifyUnknownWords), for the
    // record of what was guessed (RecordReading).
    private readonly List<Thought> guessedWords = [];

    /// <summary>
    /// Undoes the most recent change to the UKS (a statement here, or an edit in another dialog):
    /// what it stated, the words it taught, and any history it recorded. Earlier ones in turn.
    /// </summary>
    /// <returns>The reply, also in Answer.</returns>
    public string UndoLastInput()
    {
        string? undone = theUKS.UndoLast();
        if (undone is not null && undone == lastSentence) lastSentenceKept = false;  // it can be corrected now
        return Answer = undone is not null ? $"Undone: {undone}" : "Nothing to undo.";
    }

    /// <summary>
    /// Interprets one input. After a sentence was not understood (and the system asked to have it said
    /// another way), the input is taken as that explanation unless it says otherwise: a question, an
    /// input that is not understood itself, or one sharing nothing with the sentence is read as new.
    /// After "Did you mean...?", a lone yes or no is the answer, and the sentence is read again.
    /// An input written as relationships ([fido->is-a->dog]) explains the sentence that was not
    /// understood, in place of sentences that say it another way.
    /// A blank input drops any such question, so the next input is read as new.
    /// </summary>
    /// <returns>A diagnostic report of each stage. The reply itself is in Answer.</returns>
    public string Input(string sentence, bool rememberUnknownWords = false)
    {
        corrections.Clear();
        if (string.IsNullOrWhiteSpace(sentence) && (pendingSentence is not null || pendingCorrection is not null))
        {
            pendingSentence = null;
            pendingCorrection = null;
            Answer = "OK, never mind.";
            return "Dropped the sentence waiting to be explained.";
        }
        if (IsRelationshipText(sentence)) return ExplainWithRelationships(sentence, rememberUnknownWords);
        if (TryToAnswerCorrection(sentence, rememberUnknownWords, out string answered)) return answered;
        string report = ReadInput(sentence, rememberUnknownWords);
        Answer += CorrectionNote();
        return report;
    }

    private string ReadInput(string sentence, bool rememberUnknownWords)
    {
        string? unexplained = pendingSentence;
        pendingSentence = null;
        if (unexplained is not null && TryToLearnFromExplanation(unexplained, sentence, rememberUnknownWords, out string report))
            return report;
        // Several sentences are read one after another, each as its own input.
        List<string> sentences = SplitSentences(sentence).ToList();
        if (sentences.Count <= 1) return Interpret(sentence, rememberUnknownWords);
        var reports = new List<string>();
        var answers = new List<string>();
        foreach (string part in sentences)
        {
            reports.Add($"=== {part} ===\n" + Interpret(part, rememberUnknownWords));
            answers.Add(Answer);
        }
        Answer = string.Join(" ", answers);
        return string.Join("\n\n", reports);
    }

    /// <summary>
    /// Interprets one sentence as one UKS transaction. A sentence that is not understood (no template
    /// covers it from its first word to its last) changes nothing: what reading it recorded, and any
    /// word it would have taught, is undone; the system asks for it to be said another way. A question
    /// changes nothing either. A statement that stored something can be undone later (UndoLastInput).
    /// </summary>
    private string Interpret(string sentence, bool rememberUnknownWords)
    {
        string report = "";
        bool kept = false;
        notPlural.Clear();
        // An unknown plural is read as a new noun's plural ("horses": horse) only if the winning reading takes
        // it as a noun; else the sentence is read again with that word as a word of its own ("glorps").
        for (bool again = true; again;)
        {
            again = false;
            theUKS.TryChange(sentence, () =>
            {
                guessPlurals = true;
                pluralGuesses.Clear();
                try { report = InterpretOnce(sentence, rememberUnknownWords, out bool keep, out List<string> refused); kept = keep;
                    if (refused.Count > 0) { notPlural.UnionWith(refused); again = true; pendingSentence = null; return kept = false; } }
                finally { guessPlurals = false; }
                return kept;
            });
        }
        (lastSentence, lastSentenceKept) = (sentence, kept);
        return report;
    }

    // Interprets the sentence; keep is true for a statement that stored something.
    private string InterpretOnce(string sentence, bool rememberUnknownWords, out bool keep, out List<string> refusedPlurals)
    {
        keep = false;
        refusedPlurals = [];
        try
        {
            // 1. Words: the sentence as a sequence of base words (inflections marked on its elements).
            Thought? sentenceThought = GetSequenceFromText(sentence, rememberUnknownWords);
            if (sentenceThought is null) return Answer = "Enter a sentence.";

            // 2. Recognition: the templates the words match, and what each match means.
            List<Thought> templates = GetTemplates(sentenceThought);
            List<Thought> meanings = GetMeanings(sentenceThought);

            // 3. Competition: readings of the whole sentence compete; only the strongest is acted on.
            List<Thought> readings = CoveringMatches(sentenceThought);
            Thought? winner = readings.FirstOrDefault();
            if ((refusedPlurals = RefusedPluralGuesses(winner is not null)).Count > 0) return "";
            if (winner is not null) meanings = meanings.Except(LosingMeanings(readings, winner)).ToList();
            string report = RecognitionReport(sentenceThought, templates, meanings, readings);
            if (winner is null)
            {
                pendingSentence = sentence;  // the next input may explain it (Teaching)
                Answer = NotUnderstood;
                return report + NotUnderstoodReport;
            }

            // 4. Action on the winner's own meanings; its parts reach the UKS only through them (the
            //    clauses of "A and B" are stated as parts of the conjunction). A question is asked (its
            //    noun phrases describe, they do not state); a statement is stored, and a sentence that
            //    is only a noun phrase introduces its referent.
            List<Thought> said = WithAntecedents(MeaningsOf(winner), out Thought? antecedent);
            if (antecedent is not null) report += PronounReport(antecedent);
            bool isQuery = said.Any(IsQuery);
            evidence.Clear();
            rulesSaid.Clear();
            templatesSaid.Clear();
            assumption = null;
            refutation = null;
            List<Link> executed = isQuery
                ? Execute(said.Where(IsQuery).ToList())
                : [.. Execute(said), .. Introduced(winner)];
            keep = !isQuery && executed.Count > 0;

            // 5. Learning: a winning template whose reading succeeded is strengthened.
            bool stillLearning = false;
            if (executed.Count > 0) report += Reinforce(TemplateOf(winner), executed, isQuery, out stillLearning);
            if (keep) RecordReading(sentenceThought, TemplateOf(winner), executed);

            // 6. Reply.
            if (isQuery)
            {
                // No match is not proof of falsity, so an empty result is answered "no" only when a
                // known fact rules it out (exclusive with it, or its negation). Rules that bear on the
                // question explain the answer (Explanation).
                Answer = executed.Count == 0 && refutation is not null ? string.Format(NoFrame, Clause(refutation)) :
                    executed.Count == 0 ? ("I don't know. " + WhyNotKnown()).TrimEnd() : string.Join("\n",
                    executed.Select(result => Answered(result, sentenceThought)).Distinct());
                return report + QueryReport(executed, Answer) + TemplatesSaidReport() + RulesSaidReport();
            }
            // A statement that stated nothing was not understood after all: the next input may explain it.
            if (executed.Count == 0) pendingSentence = sentence;
            Answer = executed.Count == 0 ? "I don't understand." : "OK." + (stillLearning ? StillLearningNote : "");
            return report + StatementReport(executed);
        }
        catch (UncertainSpellingException question)
        {
            // Nothing is read or learned until the spelling is settled.
            pendingCorrection = (sentence, question.Typed, question.Suggestion);
            Answer = $"Did you mean \"{Spelling(question.Suggestion)}\"?";
            return UncertainSpellingReport(question);
        }
        catch (FormatException error)
        {
            return Answer = error.Message;  // unknown words
        }
    }

    // The meanings bound to one template match (its MEANS results).
    private List<Thought> MeaningsOf(Thought match) =>
        match.LinksTo.Where(link => link.LinkType == means).Select(link => link.To).ToList();

    // A meaning that asks rather than states (is.?).
    private static bool IsQuery(Thought meaning) => meaning is Link action && action.LinkType?.HasProperty("isPossible") == true;

    /// <summary>
    /// The winning template's reading succeeded (a statement stored something, a question found an
    /// answer): the template is strengthened, and records the facts it stated (provenance).
    /// </summary>
    /// <returns>A report line when the template is still below full strength.</returns>
    private string Reinforce(Thought winner, List<Link> executed, bool isQuery, out bool stillLearning)
    {
        bool wasPlastic = winner.IsPlastic;
        float before = winner.Weight;
        if (!isQuery) RecordSource(executed, winner);
        Strengthen(winner);
        stillLearning = wasPlastic && !isQuery;
        return before < 1 ? WeightReport(winner, before, wasPlastic) : "";
    }

    /// <summary>
    /// The record a kept statement leaves, for weighing evidence and forgetting later: each fact links
    /// to the sentence it was read from (readFrom; a fact read again gets another), the sentence to
    /// the template that read it (readBy) and to each word whose class was guessed in reading it
    /// (guessedWord: "Fido is very happy" guessed "very"). A fact is only as good as those guesses.
    /// Only kept statements are recorded: anything else is undone with its transaction (Interpret).
    /// </summary>
    private void RecordReading(Thought sentenceThought, Thought template, List<Link> facts)
    {
        sentenceThought.AddLink(theUKS.GetOrAddThought("readBy", "LinkType"), template);
        Thought guessedWord = theUKS.GetOrAddThought("guessedWord", "LinkType");
        foreach (Thought word in guessedWords) sentenceThought.AddLink(guessedWord, word);
        Thought readFrom = theUKS.GetOrAddThought("readFrom", "LinkType");
        foreach (Link fact in facts) fact.AddLink(readFrom, sentenceThought);
    }

    /// <summary>
    /// A sentence is understood when one recognized template covers it, from its first word to its
    /// last, and that template has a meaning.
    /// </summary>
    /// <returns>The winning covering match (its MEANS results attached), or null.</returns>
    private Thought? Covering(Thought sentenceThought) => CoveringMatches(sentenceThought).FirstOrDefault();

    // Every reading of the whole sentence: the matches with a meaning that start at its first word and
    // end at its last, best first: those that guess no more than another (GuessesMoreThanAnother),
    // then a sentence template's before a phrase's (a phrase spanning the input only introduces a
    // referent: "Fido and Rover are dogs" is not one conjoined noun phrase), then Preferred.
    private List<Thought> CoveringMatches(Thought sentenceThought)
    {
        if (sentenceThought.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement first) return new();
        SeqElement end = first;
        while (end.NXT is SeqElement next) end = next;
        List<Thought> readings = MatchesAt(first)
            .Where(match => ReferenceEquals(EndOf(match), end) && match.LinksTo.Any(link => link.LinkType == means)).ToList();
        return Preferred(readings.OrderBy(reading => GuessesMoreThanAnother(reading, readings))
            .ThenBy(reading => !TemplateOf(reading).Parents.Contains(templateRoot))).ToList();
    }

    #region GetSequenceFromText

    // Each successful input is retained under a new SentenceIn Thought for inspection.
    public Thought? GetSequenceFromText(string sentence, bool rememberUnknownWords = false)
    {
        var words = new List<string>();
        var contractions = new Dictionary<int, string>();  // for the report, by the index of its first word
        wordsRead.Clear();
        foreach (string token in Tokens(sentence))
        {
            List<string> parts = Contracted(token).ToList();
            if (parts.Count > 1) contractions[words.Count] = $"{token} → {string.Join(" + ", parts)} (a contraction: read as the words it stands for)";
            words.AddRange(parts);
        }
        HashSet<string> names = CapitalizedWithin(sentence);
        var wordThoughts = new List<Thought>();
        var inflections = new List<Thought?>(); // The inflection each word was read with, in sentence order.
        var rules = new List<string?>();         // The rule it was read by, if a rule read it (a regular plural).
        var unknown = new List<string>();

        foreach (var (spelling, index) in words.Select((spelling, index) => (spelling, index)))
        {
            if (contractions.TryGetValue(index, out string? contraction)) wordsRead.Add(contraction);
            Thought? word = ModuleWord.FindWordsBySpelling(theUKS, spelling).FirstOrDefault();
            Thought? inflection = null;
            string? rule = null;
            string how = word is null ? "" : "a known word";
            // No exact match: perhaps the regular plural of a known noun ("tails"), read by rule.
            if (word is null && RegularPluralOf(spelling) is ModuleInflect.Analysis analysis)
            {
                word = analysis.Base;
                inflection = plural;
                rule = analysis.Source;
                how = $"the regular plural of a known word, by the rule {rule}";
            }
            // Else perhaps a misspelling of a known word ("fdio").
            if (word is null && CorrectedSpelling(spelling) is Thought corrected)
            {
                word = corrected;
                how = "a misspelling of a known word";
            }
            // A stored inflected form is read as its base word, marked with the inflection it adds:
            // meanings belong to the singular, present-tense base word.
            if (word is not null && inflection is null && BaseWordOf(word, out inflection) is Thought baseWord)
            {
                string form = ruleForms.TryGetValue(word, out RuleForm? made)
                    ? $"the regular plural {made.Spelling}, by the rule {made.Rule}"
                    : word.LinksFrom.FirstOrDefault(link => link.LinkType?.HasAncestor(hasInflection) == true) is Link formLink
                        ? $"a stored form: [{baseWord.Label}→{formLink.LinkType.Label}→{word.Label}]"
                        : $"a form of {baseWord.Label}";
                how = how == "a misspelling of a known word" ? $"a misspelling of {form}" : form;
                if (made is not null) rule = made.Rule;
                word = baseWord;
            }
            string heard = spelling;  // the base word's spelling, for its concept
            // Still unknown: perhaps the regular plural of a noun not known yet either ("horses": horse), a
            // guess kept only if the winning reading takes the word as a noun (Interpret).
            if (word is null && rememberUnknownWords && PluralGuessOf(spelling) is ModuleInflect.Analysis guess)
            {
                word = ModuleWord.RememberSpelling(theUKS, heard = guess.Stem, out _);
                inflection = plural;
                rule = guess.Source + ", guessed";
                pluralGuesses[word] = spelling;
                how = $"not known: guessed the plural of a new word {heard}, by the rule {guess.Source}";
            }
            // Remember the spelling now. Grammatical classification is a separate action.
            if (word is null && rememberUnknownWords)
            {
                word = ModuleWord.RememberSpelling(theUKS, spelling, out _);
                how = "not known: a new word, its class to be guessed from the templates it fits";
            }

            if (word is not null && !word.Parents.Any(parent => parent != wordType &&
                parent != unknownWordType && parent.HasAncestor(wordType)))
            {
                word.AddParent(unknownWordType!);
                word.RemoveParent(wordRoot!);
                word.RemoveParent(wordType!);
            }
            // A name: capitalized away from the start of the sentence ("Is Rover outside?"), and not
            // known as anything but a guessed noun. The vocabulary's own words keep their classes.
            if (word is not null && names.Contains(spelling) && theUKS.Labeled("properNoun") is Thought properNoun &&
                word.Parents.All(parent => parent == unknownWordType || parent == noun))
            {
                word.AddParent(properNoun);
                word.RemoveParent(unknownWordType!);
                word.RemoveParent(noun!);
                how += "; capitalized, so a name";
            }
            if (word is not null)
                wordsRead.Add($"{spelling} → {word.Label}" + (inflection is null ? "" : $" + {inflection.Label}") + $" ({how})");

            if (word is null) unknown.Add(spelling);
            else
            {
                // Resolve spelling to a named concept at the text boundary. Recognition
                // below works entirely with Thoughts, including a newly heard word.1
                if (word.GetTargetOfFirstLinkOfType(means) is null)
                    word.AddLink(means!, theUKS.GetOrAddThought(heard));
                wordThoughts.Add(word);
                inflections.Add(inflection);
                rules.Add(rule);
            }
        }

        if (unknown.Count > 0) throw new FormatException($"Unknown words: {string.Join(", ", unknown.Distinct())}.");
        if (wordThoughts.Count == 0) return null;

        theUKS.GetOrAddThought("Sentence", "LanguageElement");
        Thought sentenceThought = theUKS.GetOrAddThought("SentenceIn*", "Sentence");
        SeqElement sequence = theUKS.AddSequenceAndLink(sentenceThought, hasWords, wordThoughts, allowCompression: false);
        // The UKS stores each word sequence once, so an identical sequence is shared with earlier input,
        // including input with other inflections ("Was Fido black?" and "Is Fido black?" hold the same
        // base words). Each reading starts afresh: clear what an earlier reading recorded on it.
        for (SeqElement? shared = sequence; shared is not null; shared = shared.NXT)
            foreach (Link reading in shared.LinksTo.Where(link => link.LinkType == inflectedAs || link.LinkType == matchesTemplate ||
                link.LinkType == startsMatch ||
                link.LinkType == fills || link.LinkType == vlu && link.To?.HasAncestor(patternRoot) == true).ToList())
            {
                shared.RemoveLink(reading);
                if (reading.LinkType == startsMatch) reading.To?.Delete();  // the earlier reading's match
            }
        // Mark each sentence element with its inflection, walking the elements and the words together.
        SeqElement? element = sequence;
        foreach (var (inflection, rule) in inflections.Zip(rules))
        {
            if (inflection is not null) element!.AddLink(inflectedAs!, inflection);
            if (rule is not null) rulesRead[element!] = rule; else rulesRead.Remove(element!);
            element = element!.NXT;
        }

        return sentenceThought;
    }

    // A sentence's words, lowercased and without punctuation, except that a comma is a word of its own:
    // it can join clauses ("If Fido is outside, Fido is cold").
    private static IEnumerable<string> Tokens(string? sentence)
    {
        foreach (string token in (sentence ?? "").Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            // An apostrophe ending a word that ends in s is a possessive (the dogs'), not a quote mark.
            string word = token.Trim('.', ',', ';', ':', '!', '?', '"', '(', ')', '[', ']', '{', '}').TrimStart('\'');
            if (!word.EndsWith("s'")) word = word.TrimEnd('\'');
            word = word.ToLowerInvariant();
            if (word.Length > 0) yield return word;
            if (token.TrimEnd('"', '\'', ')', ']', '}').EndsWith(',')) yield return ",";
        }
    }

    // The words written with a capital letter anywhere but at the start of the sentence, lowercased
    // as Tokens gives them (a contraction or possessive by its first word: "Rover's" gives rover).
    private HashSet<string> CapitalizedWithin(string? sentence)
    {
        var names = new HashSet<string>();
        bool first = true;
        foreach (string token in (sentence ?? "").Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string word = token.Trim('.', ',', ';', ':', '!', '?', '"', '\'', '(', ')', '[', ']', '{', '}');
            if (word.Length == 0) continue;
            if (!first && char.IsUpper(word[0]) && Contracted(word.ToLowerInvariant()).FirstOrDefault() is string spelling)
                names.Add(spelling);
            first = false;
        }
        return names;
    }

    // A contraction is read as the words it stands for ("isn't": is not; "can't": can not), by the
    // contraction rules and stored contractions of the inflection knowledge (ModuleInflect).
    private IEnumerable<string> Contracted(string spelling) =>
        inflector?.Contraction(spelling) is var (host, added) ? [host, Spelling(added)] : [spelling];

    #endregion

    #region Inflected forms

    /// <summary>
    /// The base word an inflected form is linked from (w:dog for w:dogs), and the inflection that link
    /// type marks ([hasPlural->marksInflection->plural]). Null for a word that is not a stored form.
    /// </summary>
    private Thought? BaseWordOf(Thought form, out Thought? inflection)
    {
        if (ruleForms.TryGetValue(form, out RuleForm? made))
        {
            inflection = made.Inflection;
            return made.BaseWord;
        }
        Link? link = form.LinksFrom.FirstOrDefault(link => link.LinkType?.HasAncestor(hasInflection) == true);
        inflection = link?.LinkType.GetTargetOfFirstLinkOfType(marksInflection);
        return link?.From;
    }

    /// <summary>
    /// The stored forms of a base word with the given inflection (w:chasing for w:chases and the
    /// present participle). With no inflection given, the forms whose inflection adds no meaning
    /// (w:dogs for w:dog): those express the base word's own meaning.
    /// </summary>
    private IEnumerable<Thought> FormsOf(Thought word, Thought? inflection = null)
    {
        IEnumerable<Thought> stored = StoredFormsOf(word, inflection);
        // A regular plural is no stored form: the rules make it (RegularPlural).
        return (inflection is null || ReferenceEquals(inflection, plural)) && RegularPlural(word) is Thought made ? stored.Append(made) : stored;
    }

    private IEnumerable<Thought> StoredFormsOf(Thought word, Thought? inflection) => word.LinksTo
        .Where(link => link.LinkType?.HasAncestor(hasInflection) == true && link.To is not null)
        .Where(link => link.LinkType.GetTargetOfFirstLinkOfType(marksInflection) is Thought marked &&
            (inflection is null ? AddedMeaning(marked) is null && !marked.HasAncestor("clitic") && !marked.HasAncestor("contraction") : ReferenceEquals(marked, inflection)))
        .Select(link => link.To);

    /// <summary>
    /// Regular plurals come from the spelling rules (ModuleInflect) and are never stored, so BasicWords
    /// and the UKS hold only irregular ones ([w:foot->hasPlural->w:feet]). Off: only stored plurals are known.
    /// </summary>
    public bool PluralsByRule { get; set; } = true;

    // A form the rules make: its base word, inflection, spelling and the rule that spelled it.
    private sealed record RuleForm(Thought BaseWord, Thought Inflection, string Spelling, string Rule);

    // Generation works with words as Thoughts, so a regular plural stands in as an unlabeled Thought: the UKS
    // stores a Thought only once it is labeled, so it is never in the UKS. Each is known here only, by what
    // it is a form of (BaseWordOf) and how it is spelled (Spelling), one per base word.
    private readonly Dictionary<Thought, RuleForm> ruleForms = new();
    private readonly Dictionary<Thought, Thought> regularPlurals = new();
    // How each typed word became a word of the sentence (for the report).
    private readonly List<string> wordsRead = new();
    // The sentence elements read by a rule, with the rule (for the report).
    private readonly Dictionary<SeqElement, string> rulesRead = new();
    // The forms generation spelled by rule for the current sentence's answer (for the report).
    private readonly List<RuleForm> rulesSaid = new();

    // Reading: the known noun a spelling is the regular plural of ("tails": w:tail by sDefault), if any. The
    // rules run forward from the noun must give the spelling back, so a word with a stored plural, a class that
    // takes none (a proper noun, a mass noun) or a verb form ("goes") is never read so.
    private ModuleInflect.Analysis? RegularPluralOf(string spelling) => !PluralsByRule || inflector is null || plural is null ? null :
        inflector.Analyze(spelling).FirstOrDefault(analysis => analysis.Base is not null && ReferenceEquals(analysis.Inflection, plural));

    // Reading a word not known in any form: the singular the plural rules give back, if no word is spelled so
    // ("horses": horse by sDefault). Only while guessPlurals (Interpret) and not refused for this sentence.
    private ModuleInflect.Analysis? PluralGuessOf(string spelling) =>
        !guessPlurals || !PluralsByRule || inflector is null || plural is null || notPlural.Contains(spelling) ? null :
        inflector.Guesses(spelling).FirstOrDefault(guess => ReferenceEquals(guess.Inflection, plural) && guess.Stem != spelling &&
            !ModuleWord.FindWordsBySpelling(theUKS, guess.Stem).Any());

    // An unknown plural is guessed only while a sentence is read for itself (not while teaching reads one).
    private bool guessPlurals;
    // Spellings whose plural guess the sentence's reading refused (read again as words of their own).
    private readonly HashSet<string> notPlural = new();
    // The base words guessed this reading (w:horse for "horses").
    private readonly Dictionary<Thought, string> pluralGuesses = new();

    // The plurals heard whose guess the winning reading did not take as a noun ("Fido glorps Rover": glorp
    // is no noun), or all of them if nothing read the sentence.
    private List<string> RefusedPluralGuesses(bool understood) =>
        pluralGuesses.Where(guess => !understood || noun is null || !guess.Key.HasAncestor(noun)).Select(guess => guess.Value).ToList();

    // Generation: a noun's regular plural as the rules spell it (w:dog: "dogs" by sDefault). None for a word
    // with a stored plural or whose classes take none.
    private Thought? RegularPlural(Thought word)
    {
        if (!PluralsByRule || inflector is null || plural is null || ruleForms.ContainsKey(word)) return null;
        if (word.GetTargetOfFirstLinkOfType(spelled) is null || (wordForm is not null && word.HasAncestor(wordForm)) ||
            word.HasProperty(closedClass) || StoredFormsOf(word, plural).Any()) return null;
        if (!inflector.InflectionsOf(word).Contains(plural)) return null;
        // Only a count noun has a plural ([plural->impliesClass->countNoun]): a noun not known to be one ("the
        // barn": only a common noun, perhaps a mass noun) is not said in the plural. Reading still takes one
        // ("barns"), which tells that it is (RefineNounClasses).
        List<Thought> implied = plural.LinksTo.Where(link => link.LinkType?.Label == "impliesClass" && link.To is not null).Select(link => link.To).ToList();
        if (implied.Count > 0 && !implied.Any(kind => word.HasAncestor(kind))) return null;
        if (inflector.Forms(word, plural).FirstOrDefault() is not { form: string spelling, source: string rule }) return null;
        if (regularPlurals.TryGetValue(word, out Thought? made) && ruleForms[made].Spelling == spelling) return made;
        made = new Thought(theUKS);
        regularPlurals[word] = made;
        ruleForms[made] = new RuleForm(word, plural, spelling, rule);
        return made;
    }

    // A word as told: a form the rules make ("The plural of dog is dogs") is stored as a word form.
    private Thought Told(Thought word)
    {
        if (!ruleForms.TryGetValue(word, out RuleForm? made) || wordForm is null) return word;
        Thought form = ModuleWord.RememberSpelling(theUKS, made.Spelling, out bool isNew);
        if (isNew)
        {
            form.AddParent(wordForm);
            form.RemoveParent(wordRoot!);
        }
        return form;
    }

    /// <summary>
    /// A word just told to be a form of another ("mice", heard here for the first time and guessed a
    /// noun) carries only its spelling, like every form: its guessed class and the meaning it was given
    /// when read go. A word known before keeps what it has (one spelling can be a word and a form).
    /// </summary>
    private void BecomeForm(Thought word)
    {
        if (wordForm is null || word.HasAncestor(wordForm) || !(guessedWords.Contains(word) || word.HasAncestor(unknownWordType))) return;
        foreach (Link meaning in word.LinksTo.Where(link => link.LinkType == means).ToList())
        {
            word.RemoveLink(meaning);
            if (meaning.To is Thought concept && theUKS.CreatedInCurrentChange(concept) && concept.LinksTo.Count == 0 && concept.LinksFrom.Count == 0)
                concept.Delete();
        }
        foreach (Thought wordClass in word.Parents.Where(parent => parent.HasAncestor(wordType)).ToList()) word.RemoveParent(wordClass);
        word.AddParent(wordForm);
    }

    /// <summary>
    /// "The black dog is named Rover": the name word becomes a proper noun meaning the thing (dog0),
    /// which is relabeled by it (rover), so answers say "Rover". The concept a new word was given when
    /// read goes. Only a thing made from a description can be named, and only a name not in use: a
    /// second name, or a name something else has, would need two things merged (not done).
    /// </summary>
    private Link Name(Thought thing, Thought word)
    {
        // "The black dog is Fido" with Fido known: two things that are one, which would need a merge.
        if (word.LinksTo.Any(link => link.LinkType == means && link.To is Thought known && !ReferenceEquals(known, thing) &&
            !theUKS.CreatedInCurrentChange(known)) && word.HasAncestor("properNoun"))
            throw new FormatException($"I already know {Capitalized(Spelling(word))}; I can't yet make two things one.");
        string name = word.Label.StartsWith("w:", StringComparison.OrdinalIgnoreCase) ? word.Label[2..] : word.Label;
        if (!word.HasAncestor(wordRoot!) || word.HasAncestor(wordForm!) || word is SeqElement)
            throw new FormatException($"\"{name}\" can't be a name.");
        if (!HasOwnProperty(thing, theUKS.GetOrAddThought("isInstance", "Property")) ||
            thing.LinksFrom.Any(link => link.LinkType == means && !ReferenceEquals(link.From, word)))
            throw new FormatException($"I can only name something I know by a description, like \"the black dog\".");
        // What the word meant: a concept made for it while reading this sentence goes (only words and
        // this sentence's matches mean it); one known before (another Rover) stays, and the name is refused.
        foreach (Link meaning in word.LinksTo.Where(link => link.LinkType == means).ToList())
        {
            if (ReferenceEquals(meaning.To, thing)) continue;
            if (meaning.To is not Thought concept || !theUKS.CreatedInCurrentChange(concept) ||
                concept.LinksFrom.Any(link => link.LinkType != means) || concept.LinksTo.Any(link => link.LinkType != theUKS.Labeled("is-a")))
                throw new FormatException($"I already know a {Capitalized(name)}.");
            word.RemoveLink(meaning);
            concept.Delete();
        }
        if (theUKS.Labeled(name) is Thought other && !ReferenceEquals(other, thing))
            throw new FormatException($"I already know a {Capitalized(name)}.");
        foreach (Thought wordClass in word.Parents.Where(parent => parent.HasAncestor(wordType)).ToList()) word.RemoveParent(wordClass);
        if (theUKS.Labeled("properNoun") is Thought properNoun) word.AddParent(properNoun);
        thing.Label = name;
        return word.AddLink(means!, thing)!;
    }

    // The proper noun meaning a concept, if one does: what makes "Rover" in "The black dog is Rover" a name.
    private Thought? NameWordOf(Thought concept) => concept.LinksFrom
        .Where(link => link.LinkType == means && link.From is Thought word && word.HasAncestor("properNoun"))
        .Select(link => link.From).FirstOrDefault();

    private string RulesSaidReport() => rulesSaid.Count == 0 ? "" : "\n\nSpelled by rule\n" +
        string.Join("\n", rulesSaid.Select(form => $"{form.Spelling}: {form.Inflection.Label} of {form.BaseWord.Label} ({form.Rule})"));

    /// <summary>
    /// For the report: what a sentence word is known to be. Its word classes (more than one when the
    /// word is ambiguous), the properties it has, and the inflection it was read with.
    /// </summary>
    private IEnumerable<string> WordProperties(SeqElement element)
    {
        Thought word = element.VLU;
        foreach (Thought wordClass in word.Parents) yield return wordClass.Label;
        foreach (Link property in word.LinksTo.Where(link => link.LinkType?.Label == "hasProperty" && link.To is not null))
            yield return property.To.Label;
        if (InflectionOf(element) is Thought inflection)
            yield return rulesRead.TryGetValue(element, out string? rule) ? $"{inflection.Label} by {rule}" : inflection.Label;
    }

    // The inflection a sentence element was read with, if any.
    private Thought? InflectionOf(SeqElement element) => element.GetTargetOfFirstLinkOfType(inflectedAs);

    // The meaning an inflection adds to its base word's meaning (past, ongoing), if any.
    private Thought? AddedMeaning(Thought? inflection) => inflection?.GetTargetOfFirstLinkOfType(addsMeaning);

    // The inflection a template element requires (??.actionVerb.presentParticiple), if any.
    private Thought? RequiredInflection(Thought templateValue) =>
        templateValue.Parents.FirstOrDefault(parent => parent.HasAncestor(inflectionRoot));

    // A sentence word carries the inflection its template element requires; an element requiring
    // none accepts any ("ate" fills ??.actionVerb, and means was.eats.!).
    // An element requiring inflection itself takes a word with any ("does chase", "is chasing",
    // "has gone", but not "is chases").
    private bool HasRequiredInflection(SeqElement input, Thought templateValue) =>
        RequiredInflection(templateValue) is not Thought required || InflectionOf(input)?.HasAncestor(required) == true;

    // The classes constraining a template element: its parents other than wildcards, roles and inflections.
    private IEnumerable<Thought> ElementClasses(Thought element) =>
        element.Parents.Where(parent => !parent.HasProperty(isWildcard) && !parent.HasAncestor(inflectionRoot));

    /// <summary>
    /// A base word's meaning as modified by an inflection, composed as a dotted label like every
    /// modified relationship type: chases.! read in the past tense is was.chases.!. A meaning is
    /// returned unchanged by an inflection that adds none (the plural).
    /// </summary>
    private Thought? WithInflection(Thought? meaning, Thought? inflection)
    {
        if (meaning is null || AddedMeaning(inflection) is not Thought added) return meaning;
        if (meaning.HasProperty(setRelationship) && theUKS.GetPlainLinkType(meaning) is Thought type)
            return Composed(type, added, "!");
        return Composed(meaning, added, "");
    }

    /// <summary>
    /// A type with one addition, as a dotted label: chases + not = chases.not. An addition that
    /// isHistorical (was) goes first, as UKS.History labels a displaced value (was.located), so a told
    /// past and a remembered one are the same type. mood is "!", "?" or "" for an ordinary type.
    /// </summary>
    private Thought? Composed(Thought type, Thought addition, string mood)
    {
        string label = addition.HasProperty("isHistorical") ? $"{addition.Label}.{type.Label}" : $"{type.Label}.{addition.Label}";
        return theUKS.GetOrAddThought(mood == "" ? label : $"{label}.{mood}");
    }

    #endregion

    /// <summary>
    /// Applies each Link meaning: .! writes, .? queries. A relationship nested as an operand (an event
    /// placed somewhere) is resolved first: stated when the meaning is a statement, looked up when it
    /// is a question. A present-tense question does not ask about history, so historical results
    /// (was.located) are left out unless the question itself asks about the past; a question about
    /// the past also asks what is remembered (Remembered), and "before" only the latest of that.
    /// A query variable of a class ("What color", ??.color) keeps only answers of that class.
    /// </summary>
    public List<Link> Execute(List<Thought> meanings)
    {
        var results = new List<Link>();
        foreach (Thought meaning in meanings)
        {
            // A described referent ("the black dog") is resolved where it is used, not on its own.
            if (meaning is not Link action || action.LinkType is null || IsReferentDescriptor(action)) continue;
            bool question = action.LinkType.HasProperty("isPossible");
            // "Rover is a small dog": joining a described kind is joining its class with its description.
            if (IsJoiningAKind(action))
            {
                if (Resolved(action.From, question) is Thought member) results.AddRange(JoinKind(member, (Link)action.To));
                continue;
            }
            // "Fido is cold if Fido is outside": a rule, stored and not stated (Rules).
            if (!question && IsRule(action))
            {
                results.AddRange(WriteRules(action));
                continue;
            }
            // "Is Fido cold if Fido is outside?": the condition is stated, then the question asked. A
            // question's changes are undone (Interpret), so the assumption does not stay.
            if (question && IsAssuming(action) && action.From is Link asked)
            {
                Resolved(action.To, question: false);
                assumption = action.To as Link;
                results.AddRange(Execute([asked]));
                continue;
            }
            Thought? from = Resolved(action.From, question), to = Resolved(action.To, question);
            if (from is null || to is null) continue;
            // A statement nested as an operand (a clause of "A and B", an event placed somewhere) was
            // stated by resolving it: it is among what this sentence stored.
            if (!question)
                results.AddRange(new[] { (action.From, from), (action.To, to) }
                    .Where(pair => IsNestedWrite(pair.Item1) && pair.Item2 is Link).Select(pair => (Link)pair.Item2));
            // "Where was Fido before?" asks the past (was.located.before.?) for the latest place only.
            Thought type = action.LinkType;
            Thought? sooner = question ? Without(type, theUKS.Labeled("before")) : null;
            if (sooner is not null) type = sooner;
            // "The plural of mouse is mice": a statement about words. A form the rules make is stored
            // once it is told, and the form is a form only (BecomeForm).
            // "The black dog is named Rover": the word comes to mean the thing (Name). "The black dog is
            // Rover" too: a proper noun names one thing, so an is-a to it is a name, not a class.
            if (!question && theUKS.GetPlainLinkType(type)?.HasAncestor("namedAs") == true)
            {
                results.Add(Name(from, to));
                continue;
            }
            if (!question && ReferenceEquals(theUKS.GetPlainLinkType(type), theUKS.Labeled("is-a")) && NameWordOf(to) is Thought nameWord)
            {
                results.Add(Name(from, nameWord));
                continue;
            }
            bool aboutWords = !question && theUKS.GetPlainLinkType(type)?.HasAncestor(hasInflection) == true;
            if (aboutWords)
            {
                from = Told(from);
                to = Told(to);
            }
            Link executed = ReferenceEquals(from, action.From) && ReferenceEquals(to, action.To) && ReferenceEquals(type, action.LinkType)
                ? action : new Link(from, type, to);
            // "What color is Fido?": the UKS's filterBy keeps only answers of the class asked about.
            if (question && AskedClass(to) is Thought answerClass)
            {
                executed = new Link(from, type, to);
                executed.AddLink(theUKS.GetOrAddThought("filterBy", "Property")!, answerClass);
            }
            IEnumerable<Link> applied = theUKS.ApplyTestOrSetAction(executed).ToList();
            if (aboutWords) BecomeForm(to);
            // A yes/no question: keep what the UKS evaluated to answer it, before anything else queries.
            if (question && !IsOpen(executed.From) && !IsOpen(executed.To))
            {
                RecordEvidence(executed);
                // "Is Fido in the doghouse?" while Fido is in the yard: a known fact rules it out. A
                // question about the past is not ruled out by the present (Fido was in many places).
                if (!applied.Any() && !type.HasProperty("isHistorical")) refutation = Contradiction(executed);
            }
            if (question && !type.HasProperty("isHistorical"))
                applied = applied.Where(result => result.LinkType?.HasProperty("isHistorical") != true);
            if (question && type.HasProperty("isHistorical"))
            {
                List<Link> remembered = Remembered(executed);
                // The latest remembered value is where it was just before now; a told past has no
                // place in that order, so it answers "before" only when nothing is remembered.
                applied = sooner is not null && remembered.FirstOrDefault() is Link latest ? [latest]
                    : remembered.Concat(applied.Where(told => !remembered.Any(value => value.LinkType == told.LinkType && value.To == told.To))).ToList();
            }
            results.AddRange(applied);
        }
        return results;
    }

    /// <summary>
    /// What is remembered of the past relationship a query asks about: the values displaced from the
    /// subject, which UKS.History keeps only in its events sequence (newest first, each a was.TYPE
    /// link), where queries don't look. Only the sequence's order is used, not its validUntil times.
    /// </summary>
    private List<Link> Remembered(Link query)
    {
        var found = new List<Link>();
        if (query.From is null || IsOpen(query.From) || theUKS.GetPlainLinkType(query.LinkType) is not Thought type) return found;
        var visited = new HashSet<SeqElement>(ReferenceEqualityComparer.Instance);
        for (var cell = query.From.GetTargetOfFirstLinkOfType("events") as SeqElement; cell is not null && visited.Add(cell); cell = cell.NXT)
            if (cell.VLU is Link { LinkType: { } archivedType } archived && archivedType.HasAncestor(type) &&
                (IsOpen(query.To) || ReferenceEquals(archived.To, query.To)) && !found.Contains(archived))
                found.Add(archived);
        return found;
    }

    // A type without one of its additions (was.located.before.? without before: was.located.?), or
    // null if it hasn't that addition.
    private Thought? Without(Thought type, Thought? addition)
    {
        if (addition is null || !type.Parents.Contains(addition)) return null;
        string[] parts = type.Label.Split('.');
        return parts.Length < 2 ? null :
            theUKS.GetOrAddThought(string.Join(".", parts.Where(part => !part.Equals(addition.Label, StringComparison.OrdinalIgnoreCase))));
    }

    // The class a query variable is of (??.color: color), if it is one; the bare ?? is of none.
    private Thought? AskedClass(Thought? operand) =>
        IsOpen(operand) && operand!.Parents.Contains(theUKS.Labeled("??")) ? operand.Parents.FirstOrDefault(parent => !parent.HasProperty(isWildcard)) : null;

    // An operand as executed: a described referent is found (or made); a nested write is stated (or,
    // in a question, the stored relationship it describes is looked up); anything else is used as it
    // is. Null when a looked-up one is not known.
    // A question asked on an assumption (assuming.?).
    private bool IsAssuming(Link action) =>
        ReferenceEquals(theUKS.GetPlainLinkType(action.LinkType), theUKS.Labeled("assuming"));

    // The condition the question in this sentence assumed ("if Fido is outside"), if any.
    private Link? assumption;

    // A query variable (??), which a yes/no question does not have.
    private bool IsOpen(Thought? operand) => operand?.HasProperty(isWildcard) == true;

    #region Rules

    // A statement that one clause holds on condition of another (conditionalOn.!).
    private bool IsRule(Link action) =>
        ReferenceEquals(theUKS.GetPlainLinkType(action.LinkType), theUKS.Labeled("conditionalOn"));

    /// <summary>
    /// Stores a rule the way the UKS represents one: its clauses are possibilities, never stated, and
    /// a conjunction inside it is AND: [[fido->is.?->cold]->IF->[[fido->located.?->outside]->AND->...]].
    /// GetAttributes then answers from it when its conditions are met. The UKS evaluates a result that
    /// is one relationship, so "A and B if C" is two rules, A if C and B if C. The UKS text form is
    /// written with ProcessSingleLineWithNesting, which makes the operands of IF and AND into patterns.
    /// </summary>
    /// <returns>The stored IF relationships.</returns>
    private List<Link> WriteRules(Link rule) => RuleText(rule.To) is not string condition ? new() :
        Conjuncts(rule.From).Select(RuleText).OfType<string>()
            .Select(result => theUKS.ProcessSingleLineWithNesting($"[{result}->IF->{condition}]")).OfType<Link>().ToList();

    // The statements a conjunction joins ("A and B": A, B), or the statement itself.
    private IEnumerable<Thought?> Conjuncts(Thought? statement) =>
        statement is Link joined && ReferenceEquals(theUKS.GetPlainLinkType(joined.LinkType), theUKS.Labeled("conjoinedWith"))
            ? Conjuncts(joined.From).Concat(Conjuncts(joined.To)) : [statement];

    // A rule's part in UKS text: a relationship by its ordinary type (conditionalOn is IF, conjoinedWith
    // AND), a described referent by the thing it picks out, anything else by its label. Null if a
    // referent is unclear.
    private string? RuleText(Thought? part)
    {
        if (IsReferentDescriptor(part)) return Referent((Link)part!, question: false)?.Label;
        if (part is not Link relationship) return part?.Label;
        Thought? type = theUKS.GetPlainLinkType(relationship.LinkType) ?? relationship.LinkType;
        string? typeText = ReferenceEquals(type, theUKS.Labeled("conditionalOn")) ? "IF"
            : ReferenceEquals(type, theUKS.Labeled("conjoinedWith")) ? "AND" : type?.Label;
        string? from = RuleText(relationship.From), to = RuleText(relationship.To);
        return from is null || typeText is null || to is null ? null : $"[{from}->{typeText}->{to}]";
    }

    #endregion

    private bool IsNestedWrite(Thought? operand) =>
        operand is Link written && written.LinkType?.HasProperty(setRelationship) == true && !IsReferentDescriptor(operand);

    private Thought? Resolved(Thought? operand, bool question)
    {
        if (IsReferentDescriptor(operand)) return Referent((Link)operand!, question);
        if (operand is not Link written || written.LinkType?.HasProperty(setRelationship) != true) return operand;
        Thought? from = Resolved(written.From, question), to = Resolved(written.To, question);
        if (from is null || to is null) return null;
        Link nested = ReferenceEquals(from, written.From) && ReferenceEquals(to, written.To) ? written : new Link(from, written.LinkType, to);
        if (question)
            return theUKS.GetPlainLinkType(nested.LinkType) is Thought type ? theUKS.GetLink(nested.From, type, nested.To) : null;
        return theUKS.ApplyTestOrSetAction(nested).FirstOrDefault();
    }
}
