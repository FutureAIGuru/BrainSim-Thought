#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS.Helpers;

namespace UKS.Agents;

// LanguageAgent is split by stage: this file holds the vocabulary fields, Input and Interpret (the
// pipeline, stage by stage), the text boundary and Execute; Agent.Language.Knowledge.cs the template
// definitions; .Recognition.cs GetTemplates and GetMeanings; .Generation.cs GenerateSentence;
// .Reference.cs described noun phrases; .Teaching.cs, .Learning.cs, .Spelling.cs; .Report.cs the
// diagnostic report text.
public sealed partial class LanguageAgent
{
    #region Initialization

    private Thought? hasWords;
    private Thought? templateRoot;
    private Thought? phraseRoot;
    private Thought? patternRoot;
    private Thought? vlu;
    private Thought? means;
    private Thought? templateSequenceSearch;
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
    private Thought? clause;
    // Stage 1 of recognition (RECOGNITION.md): words recognized in the input's characters.
    private Thought? wordStage;
    private Thought? hasCharacters;
    // The inflection rules as a stage: a rule's form ending ends a word, and the rest, with its base ending,
    // is recognized again by the word stage.
    private Thought? inflectionStage;
    // The sentence stage: the words walked by the templates (RECOGNITION.md, phase 5).
    private Thought? sentenceStage;
    // The action stage: what is done with a meaning (RECOGNITION.md, phase 7).
    private Thought? actionStage;

    // The action template a meaning fits best (RecognitionAgents.MatchMeaning), by label; applyAction if none.
    private string ActionFor(Link meaning) => actionStage is not null &&
        theUKS.MatchMeaning(actionStage, meaning).FirstOrDefault() is Thought action ? action.Label : "applyAction";
    // What else a sentence word could be (weighted): 's is the possessive marker, or is, or has.
    private Thought? alternativeValue;
    private Thought? isA;
    private Thought? spelled;
    private Thought? wordForm;

    private readonly UKS theUKS;

    /// <summary>An interpreter reading into <paramref name="store"/>. Call <see cref="Initialize"/> before the first input.</summary>
    public LanguageAgent(UKS store) => theUKS = store ?? throw new ArgumentNullException(nameof(store));

    /// <summary>The store whose knowledge is read and told.</summary>
    public UKS Store => theUKS;

    /// <summary>
    /// Loads the vocabulary, rules, templates and replies (the UKSContent text files beside the program) into the
    /// store, and finds them there. Safe to call again, and on a saved network that already holds them.
    /// </summary>
    public void Initialize() => LoadLanguageKnowledge();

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
        MarkUndone(undone);
        if (undone is not null && undone == lastSentence) lastSentenceKept = false;  // it can be corrected now
        return Answer = undone is not null ? Reply("undoneState", ("sentencePart", undone)) : Reply("nothingToUndoState");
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
    /// <summary>
    /// True while a sentence not understood waits for an explanation, or a question I couldn't answer for its
    /// answer (<see cref="Add"/>).
    /// </summary>
    public bool WaitsForExplanation => pendingSentence is not null || pendingQuestion is not null;

    /// <summary>True while <see cref="Add"/> has something to add to: an explanation, an answer, or yes/no.</summary>
    public bool WaitsForAddedInput => WaitsForExplanation || pendingCorrection is not null;

    /// <summary>
    /// New input (the dialog's English input box): read as a sentence of its own, never as the explanation or
    /// correction of an earlier one; whatever was waiting for one (a sentence not understood, a "Did you mean"
    /// question) is dropped. Relationships add to the last input, so they belong in <see cref="Add"/>.
    /// </summary>
    public string NewInput(string sentence, bool rememberUnknownWords = false)
    {
        pendingSentence = null;
        pendingCorrection = null;
        pendingQuestion = null;
        if (IsRelationshipText(sentence))
        {
            Answer = Reply("relationshipsAreAddedState");
            return Answer;
        }
        return Input(sentence, rememberUnknownWords);
    }

    /// <summary>
    /// Input added to the last one (the dialog's Added box, below the answer): the explanation of a sentence
    /// not understood (sentences or relationships), relationships correcting the last sentence read, or the
    /// answer to a "Did you mean" question. Never read as a sentence of its own: input that explains or answers
    /// nothing says so, and what was waiting stays waiting. The same words as the waiting sentence, punctuated
    /// differently, correct it and are read in its place. Empty input drops what was waiting.
    /// </summary>
    public string Add(string text, bool rememberUnknownWords = false)
    {
        try { return AddToLast(text, rememberUnknownWords); }
        finally { ForgetMatchMeanings(); }
    }

    private string AddToLast(string text, bool rememberUnknownWords)
    {
        corrections.Clear();
        if (string.IsNullOrWhiteSpace(text))
        {
            bool waiting = WaitsForAddedInput;
            pendingSentence = null;
            pendingCorrection = null;
            pendingQuestion = null;
            Answer = Reply(waiting ? "neverMindState" : "nothingToAddState");
            return waiting ? "Dropped the sentence waiting to be explained." : "";
        }
        if (IsRelationshipText(text)) return ExplainWithRelationships(text, rememberUnknownWords);
        if (pendingQuestion is not null) return AnswerQuestion(text, rememberUnknownWords);
        if (answeredQuestion is not null && pendingCorrection is null && pendingSentence is null) return Disagree(text, rememberUnknownWords);
        if (pendingCorrection is var (_, _, suggestion) && pendingCorrection is var question)
        {
            if (TryToAnswerCorrection(text, rememberUnknownWords, out string answered)) return answered;
            pendingCorrection = question;  // not yes or no: the question is still open
            Answer = Reply("suggestionState", ("wordPart", Spelling(suggestion)));
            return "";
        }
        if (pendingSentence is string unexplained)
        {
            pendingSentence = null;
            if (WordsOnly(text) == WordsOnly(unexplained)) return Input(text, rememberUnknownWords);
            explanationProblem = null;
            if (TryToLearnFromExplanation(unexplained, text, rememberUnknownWords, out string report))
            {
                Answer += CorrectionNote();
                return report;
            }
            pendingSentence = unexplained;
            // The Added box never reads its input as new, so a specific reason is said (Align: "mentions kenny").
            Answer = explanationProblem is string problem ? Reply("rephraseAfterProblemState", ("problemPart", problem))
                : Reply("notAnExplanationState", ("sentencePart", unexplained));
            return $"Not taken as an explanation of \"{unexplained}\": each of its sentences must be understood, a question " +
                "exactly when the waiting sentence is one, and it must share a meaning with it.";
        }
        Answer = Reply("nothingToAddState");
        return "";
    }

    public string Input(string sentence, bool rememberUnknownWords = false)
    {
        try { return ReadOrExplain(sentence, rememberUnknownWords); }
        finally { ForgetMatchMeanings(); }
    }

    private string ReadOrExplain(string sentence, bool rememberUnknownWords)
    {
        corrections.Clear();
        if (string.IsNullOrWhiteSpace(sentence) && (pendingSentence is not null || pendingCorrection is not null))
        {
            pendingSentence = null;
            pendingCorrection = null;
            Answer = Reply("neverMindState");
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
        lastWinner = null;
        answeredQuestion = null;
        pendingQuestion = null;  // a new sentence: an earlier open question is no longer the one answered
        madeWhileReading.Clear();
        theUKS.TryChange(sentence, () =>
        {
            guessPlurals = true;
            recordingInput = true;
            try { report = InterpretOnce(sentence, rememberUnknownWords, out kept); CollectReading(sentence); }
            finally { guessPlurals = false; recordingInput = false; }
            return kept;
        });
        // The input's record (SentenceMemory.cs) was written outside the undo history: it stays.
        Thought? record = lastSentenceRead;
        SentenceResult? result = resultRead;
        (ReadOutcome outcome, bool asked, Thought? winner) = (lastOutcome, lastWasQuery, lastWinner);
        // Soft failure (SoftFailure.cs): a sentence nothing reads is read again with a word skipped or put
        // in; if that fails too, what was read of it is kept as learning material.
        if (lastOutcome == ReadOutcome.NotRead && failure is FailureMaterial failed)
        {
            if (ReadApproximately(sentence, failed, rememberUnknownWords, out string approximate, ref kept))
            {
                report = approximate;
                result = resultRead is null ? result : resultRead with { Text = sentence, ReadAs = resultRead.Text };
                if (record is not null && lastSentenceRead is Thought readAs) record.AddLink(theUKS.GetOrAddThought("readApproximatelyAs", "readingLink"), readAs);
            }
            else report += RecordFailure(failed, record);
        }
        else if (lastOutcome == ReadOutcome.Understood) ForgetLearnedEdits(lastWordsRead);
        if (record is not null) report += Remember(record, sentence, outcome, asked, winner, kept);
        (lastSentence, lastSentenceKept) = (sentence, kept);
        if (collecting && result is not null) collected.Add(result with { Answer = Answer });
        return report;
    }

    // Interprets the sentence; keep is true for a statement that stored something.
    private string InterpretOnce(string sentence, bool rememberUnknownWords, out bool keep)
    {
        keep = false;
        lastOutcome = ReadOutcome.Other;
        lastSentenceRead = null;
        failure = null;
        (meaningsActedOn, resultsFound, lastAttempts, resultRead) = ([], [], [], null);
        try
        {
            // 1. Words: the sentence as a sequence of base words (inflections marked on its elements).
            Thought? sentenceThought = AsRecord(() => GetSequenceFromText(sentence, rememberUnknownWords));
            GuessFromTheText();
            if (sentenceThought is null) return Answer = Reply("noSentenceState");
            lastSentenceRead = sentenceThought;  // the input's record, even if a spelling question stops the reading

            // 2. Recognition: the templates the words match, and what each match means.
            List<Thought> templates = GetTemplates(sentenceThought);
            List<Thought> meanings = AsRecord(() => GetMeanings(sentenceThought));

            // 3. Competition: readings of the whole sentence compete; only the strongest is acted on.
            List<Thought> readings = CoveringMatches(sentenceThought);
            Thought? winner = readings.FirstOrDefault();
            // A new verb is read by the words around it; with another word's class guessed too, the reading rests
            // on two guesses and isn't taken ("Please close the door": please a noun, close a verb). NewVerbs.
            string twoGuesses = winner is not null && GuessesVerbAndMore(sentenceThought) ? TwoGuessesReport : "";
            if (twoGuesses != "") winner = null;
            lastWinner = winner;
            if (winner is not null) meanings = meanings.Except(LosingMeanings(readings, winner)).ToList();
            // The answer is said in the language of the reading that won; with none, the one the words are most in.
            currentLanguage = (winner is null ? null : LanguageOf(TemplateOf(winner))) ?? LanguageOfWords(sentenceThought) ?? currentLanguage;
            string report = RecognitionReport(sentenceThought, templates, meanings, readings) + twoGuesses;
            lastSentenceRead = sentenceThought;
            lastWordsRead = SentenceWords(sentenceThought);
            if (winner is null)
            {
                lastOutcome = ReadOutcome.NotRead;
                failure = FailureMaterialOf(sentenceThought);
                pendingSentence = sentence;  // the next input may explain it (Teaching)
                Answer = NotUnderstood;
                // An edited reading that fails is dropped, its report with it (SoftFailure).
                return report + NotUnderstoodReport + (tryingEdits ? "" : WhyNotReport(sentenceThought));
            }

            // 4. Action on the winner's own meanings; its parts reach the UKS only through them (the
            //    clauses of "A and B" are stated as parts of the conjunction). A question is asked (its
            //    noun phrases describe, they do not state); a statement is stored, and a sentence that
            //    is only a noun phrase introduces its referent.
            List<Thought> said = WithAntecedents(MeaningsOf(winner), out Thought? antecedent);
            if (antecedent is not null) report += PronounReport(antecedent);
            // "Fido chased the cat": one cat (Instances).
            said = WithInstances(said, winner, out string instancesNote);
            report += instancesNote;
            // "Felix" a cat and a horse: the one the sentence means (Senses).
            said = WithSenses(said, sentenceThought, out string sensesNote, out string senseAnswerNote);
            report += sensesNote;
            bool isQuery = said.Any(IsQuery);
            if (collecting) meaningsActedOn = RelationshipsOf(isQuery ? said.Where(IsQuery) : said);
            lastWasQuery = isQuery;
            evidence.Clear();
            rulesSaid.Clear();
            templatesSaid.Clear();
            unsayable.Clear();
            request = null;
            assumption = null;
            refutation = null;
            alreadyKnown.Clear();
            List<Link> executed = isQuery
                ? Execute(said.Where(IsQuery).ToList())
                : [.. Execute(said), .. Introduced(winner)];
            keep = !isQuery && executed.Count > 0;
            if (collecting) resultsFound = RelationshipsOf(executed);
            if (!isQuery) RememberStated(executed);
            lastOutcome = isQuery || executed.Count > 0 || alreadyKnown.Count > 0 ? ReadOutcome.Understood : ReadOutcome.StatedNothing;

            // 5. Learning: a winning template whose reading succeeded is strengthened.
            bool stillLearning = false;
            if (executed.Count > 0) report += Reinforce(winner, executed, isQuery, out stillLearning);
            if (keep) RecordReading(sentenceThought, TemplateOf(winner), executed);

            // 6. Reply.
            if (isQuery)
            {
                // No match is not proof of falsity, so an empty result is answered "no" only when a
                // known fact rules it out (exclusive with it, or its negation). Rules that bear on the
                // question explain the answer (Explanation).
                bool asksReason = TemplateOf(winner).HasProperty("asksReason");
                // A yes/no question answered "I don't know" or "No" stays open: its answer, or a correction,
                // may come in the Added box (Answers.cs).
                if (executed.Count == 0 && request is null) KeepOpen(sentence, said.Where(IsQuery));
                // Any answer can be disagreed with there.
                KeepCorrectable(sentence, said, executed);
                Answer = executed.Count == 0 && refutation is not null ? Reply("refutedState", ("clausePart", Clause(refutation))) :
                    executed.Count == 0 ? (Reply("notKnownState") + " " + WhyNotKnown()).TrimEnd() : string.Join("\n",
                    executed.Select(result => asksReason ? ReasonFor(result, sentenceThought) : Answered(result, sentenceThought)).Distinct());
                if (request is not null) Answer = RequestAnswer(executed, sentenceThought);
                Answer += senseAnswerNote;
                return report + QueryReport(executed, Answer) + UnsayableReport() + TemplatesSaidReport() + RulesSaidReport();
            }
            // A statement that stated nothing was not understood after all: the next input may explain it. So
            // may it explain one that stated only with a verb learned here ("Fido pursued the cat": pursued may
            // be a relationship already known; NewVerbs).
            // A statement that follows from what is known stored nothing, and was understood ("I already know that.").
            if (executed.Count == 0 && alreadyKnown.Count > 0)
            {
                Answer = Reply("alreadyKnownState");
                return report + "\n\nNot stored: it follows from what is known, so it is worked out when asked\n" +
                    string.Join("\n", alreadyKnown.Select(known => $"{known}  ({string.Join(", ", theUKS.GetEvidence(known))})"));
            }
            if (executed.Count == 0 || executed.All(IsNewRelationship)) pendingSentence = sentence;
            Answer = executed.Count == 0 ? Reply("notUnderstoodState") : Reply("understoodState") + (stillLearning ? StillLearningNote : "");
            Answer += senseAnswerNote;
            report += StatementReport(executed);
            return report;
        }
        catch (UncertainSpellingException question)
        {
            // Nothing is read or learned until the spelling is settled. It is asked in the language of the other words.
            if (lastSentenceRead is not null) currentLanguage = LanguageOfWords(lastSentenceRead) ?? currentLanguage;
            pendingCorrection = (sentence, question.Typed, question.Suggestion);
            Answer = Reply("suggestionState", ("wordPart", Spelling(question.Suggestion)));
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

    // The language whose templates read a sentence; null: every language's.
    private Thought? sentenceLanguage;

    /// <summary>
    /// The one language a sentence can be in, from its words before any template is tried. A template takes only words of
    /// its own language or shared ones (names, digits, new words), so a language in which some word has no reading can't
    /// read the sentence. If no language has them all (a mixed sentence), the one the words are most in; if no word belongs
    /// to a language ("Fido glorps Rover"), the one being spoken. Null, and every language is tried, if several have
    /// them all ("Fido a ...": a word of both).
    /// </summary>
    private Thought? OnlyLanguageOf(Thought sentence)
    {
        if (sentence.GetTargetOfFirstLinkOfType(hasWords!) is not SeqElement first) return null;
        var possible = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        var ruledOut = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        Thought? languages = theUKS.Labeled("language");
        if (languages is null) return null;
        bool anyMarked = false;
        foreach (SeqElement word in theUKS.EnumerateSequenceElements(first))
        {
            var wordLanguages = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
            bool isShared = false;
            foreach (Thought value in ValuesOf(word))
            {
                if (LanguageOf(value) is Thought language) wordLanguages.Add(language);
                else isShared = true;
            }
            if (wordLanguages.Count > 0) anyMarked = true;
            if (isShared) continue;
            foreach (Thought language in languages.Children)
                if (!wordLanguages.Contains(language)) ruledOut.Add(language);
        }
        if (!anyMarked) return currentLanguage;
        foreach (Thought language in languages.Children)
            if (!ruledOut.Contains(language)) possible.Add(language);
        if (possible.Count == 0) return LanguageOfWords(sentence);
        return possible.Count == 1 ? possible.First() : null;
    }

    // The language a sentence's words are most in: each word activates the languages of what it can be (its
    // word, then what else it could be, with the weight of that reading), and the most active one wins. Null if
    // no word belongs to a language (names, new words).
    private Thought? LanguageOfWords(Thought sentence)
    {
        var activation = new Dictionary<Thought, float>(ReferenceEqualityComparer.Instance);
        if (sentence.GetTargetOfFirstLinkOfType(hasWords!) is not SeqElement first) return null;
        foreach (SeqElement element in theUKS.EnumerateSequenceElements(first))
        {
            var readings = new List<(Thought? Value, float Weight)> { (element.VLU, 1) };
            readings.AddRange(element.LinksTo.Where(link => link.LinkType == alternativeValue).Select(link => (link.To, link.Weight)));
            foreach (var (value, weight) in readings)
                if (value is not null && LanguageOf(value) is Thought language)
                    activation[language] = activation.GetValueOrDefault(language) + weight;
        }
        return activation.Count == 0 ? null : activation.MaxBy(entry => entry.Value).Key;
    }

    // A meaning that asks rather than states (is.?).
    private static bool IsQuery(Thought meaning) => meaning is Link action && action.LinkType?.HasProperty("isPossible") == true;

    /// <summary>
    /// The winning reading succeeded (a statement stored something, a question found an answer): credit
    /// flows down its match tree (RecognitionAgents.Credit: the template and each phrase inside it is
    /// strengthened), and the template records the facts it stated (provenance).
    /// </summary>
    /// <returns>A report line when the template is still below full strength.</returns>
    private string Reinforce(Thought match, List<Link> executed, bool isQuery, out bool stillLearning)
    {
        Thought winner = TemplateOf(match);
        bool wasPlastic = winner.IsPlastic;
        float before = winner.Weight;
        if (!isQuery) RecordSource(executed, winner);
        RecognitionAgents.Credit(match);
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
        sentenceThought.AddLink(LinkTypeOf("readBy"), template);
        Thought guessedWord = LinkTypeOf("guessedWord");
        foreach (Thought word in guessedWords) sentenceThought.AddLink(guessedWord, word);
        Thought readFrom = LinkTypeOf("readFrom");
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
        wordsRead.Clear();
        verbStems.Clear();
        namesHeard.Clear();
        meaningsHeard.Clear();
        List<string> tokens = Tokens(sentence).ToList();
        HashSet<string> names = CapitalizedWithin(sentence);
        // Stage 1 (RECOGNITION.md): the words are recognized in the input's characters, each word's spelling
        // a template bounded by c:sp; a written form that attaches ('s, n't) is a word of its own, and what it
        // stands for is weighted ('s: the possessive marker, or is, or has). A spelling no word has is looked
        // at below (a regular plural, a misspelling, a new word).
        SeqElement? characters = Characters(tokens);
        List<Piece> pieces = Pieces(characters, tokens);
        var readingsOf = new List<List<Reading>>();  // What each word can be, in sentence order: the first is its word.
        var unsettled = new List<(int Index, string Spelling, int Line)>();  // Words whose readings the sentence decides.
        var unknown = new List<string>();

        foreach (Piece piece in pieces)
        {
            string spelling = piece.Spelling;
            // Capitalized, but not what is known as an idea ("Fido is Hungry": hungry is a condition), which is no name.
            bool isName = piece.StartsToken && names.Contains(piece.Token) &&
                !(theUKS.Labeled("Abstract") is Thought ideas && theUKS.Labeled(spelling)?.HasAncestor(ideas) == true);
            if (piece.Note is string note) wordsRead.Add(note);
            var readings = piece.Readings.Select(known => new Reading(known.Word, null, known.Weight, null, "a known word")).ToList();
            // A verb stored by its stem ("want", KernelWords) is also its plain form, as BasicWords' stems are (the verb's
            // plural form: "did want", "they want"); its other readings ("a want") keep no inflection.
            foreach (var (word, weight) in piece.Readings.Where(known => IsStemVerb(known.Word)).ToList())
                readings.Add(new Reading(word, plural, weight * 0.9f, null, "a verb stored by its stem, as its plain form"));
            // No exact match: perhaps a regular form of a known word ("tails", "bigger"), read by rule.
            // One spelling may be several forms ("barked": past tense and past participle), each a reading.
            if (readings.Count == 0)
                foreach (var (baseWord, formInflection, byRule) in RegularFormsOf(piece))
                    readings.Add(new Reading(baseWord, formInflection, readings.Count == 0 ? 1 : 0.9f, byRule,
                        $"the regular {formInflection.Label} of a known word, by the rule {byRule}"));
            // A derivation of a known word by rule ("happily": happy's adverbial) is a word of the class it derives
            // (a manner adverb) meaning what its base means: made as a word, like a new word, kept only if the sentence is.
            if (readings.Count == 0 && DerivedFormOf(piece) is var (derivedFrom, derivedClass, derivedBy))
            {
                Thought derived = NewWord(spelling);
                if (!derived.HasAncestor(derivedClass)) derived.AddParent(derivedClass);
                if (derived.GetTargetOfFirstLinkOfType(means) is null && derivedFrom.GetTargetOfFirstLinkOfType(means) is Thought baseMeaning)
                    derived.AddLink(means!, baseMeaning);
                readings.Add(new Reading(derived, null, 1, derivedBy, $"derived from {derivedFrom.Label} by the rule {derivedBy}"));
            }
            // Else what it may be: a misspelling of a known word ("fdio"), the closest first; then, remembering new
            // words, the plural of a noun not known yet either ("horses": horse), then a word of its own ("glorps").
            // Each place in a template takes the first that fits it, and the sentence word becomes the one its
            // reading took (ResolveReadings): "Did you mean" is asked only if that is a doubtful correction.
            if (readings.Count == 0)
            {
                // A name ("Browne", capitalized within the sentence) is no misspelling of a known word.
                if (!isName)
                    foreach (var (close, confidence) in CloseReadings(piece))
                        readings.Add(new Reading(close, null, confidence, null, "a misspelling of a known word", Shown: close));
                if (rememberUnknownWords && !acceptedCorrections.ContainsKey(spelling))
                {
                    // A name (capitalized within the sentence: "with Abrams") is not guessed to be a plural.
                    if (!isName && PluralGuessOf(piece) is var (stem, source))
                        readings.Add(new Reading(NewWord(stem), plural, 0.5f, source + ", guessed",
                            $"not known: guessed the plural of a new word {stem}, by the rule {source}", IsNew: true));
                    // A new verb's form ("glorped": glorp + past tense), which only a verb's place takes; nor is a name
                    // one ("named Fred" is no past of "fr").
                    if (!isName) readings.AddRange(VerbFormGuessesOf(piece));
                    Thought made = NewWord(spelling);
                    readings.Add(new Reading(made, null, 0.4f, null,
                        "not known: a new word, its class to be guessed from the templates it fits", IsNew: true));
                    // If it turns out a verb, its stem as the rules read the spelling backward ("likes": like).
                    if (piece.Start is not null && piece.End is not null && theUKS.Labeled("thirdPersonSingular") is Thought third &&
                        InflectionStems(piece.Start, piece.End, spelling, third, stemMayBeKnown: true).FirstOrDefault().stem is string verbStem)
                        verbStems[made] = verbStem;
                }
            }
            // A stored inflected form is read as its base word, marked with the inflection it adds:
            // meanings belong to the singular, present-tense base word.
            readings = InFormTaken(readings.SelectMany(BaseReadings).ToList(), readingsOf);
            for (int i = 0; i < readings.Count; i++)
            {
                Thought word = readings[i].Word;
                MarkUnknown(word);
                // A name: capitalized away from the start of the sentence ("Is Rover outside?"), and not
                // known as anything but a guessed noun. The vocabulary's own words keep their classes.
                if (isName && theUKS.Labeled("properNoun") is Thought properNoun &&
                    word.Parents.All(parent => parent == unknownWordType || parent == noun))
                {
                    namesHeard.Add(word);  // a guess about the word, made after the record (MarkNames)
                    readings[i] = readings[i] with { How = readings[i].How + "; capitalized, so a name" };
                }
                // Resolve spelling to a named concept at the text boundary. Recognition below works entirely
                // with Thoughts, including a newly heard word.
                // (A guess about the word, made after the record: GuessFromTheText.)
                if (word.GetTargetOfFirstLinkOfType(means) is null)
                    meaningsHeard.Add((word, readings[i].IsNew ? Spelling(word) : spelling));
            }
            if (readings.Count == 0) { unknown.Add(spelling); continue; }
            wordsRead.Add($"{spelling} → {Described(readings[0])}" + (readings.Count > 1 ? $"; or {string.Join(", ", readings.Skip(1).Select(other =>
                other.IsNew || other.Shown is not null ? Described(other) : $"{other.Word.Label} ({other.Weight:0.##})"))}, if a reading needs it" : ""));
            readingsOf.Add(readings);
            if (readings.Any(reading => reading.IsNew || reading.Shown is not null))
                unsettled.Add((readingsOf.Count - 1, spelling, wordsRead.Count - 1));
        }

        if (unknown.Count > 0) throw new FormatException($"Unknown words: {string.Join(", ", unknown.Distinct())}.");
        if (readingsOf.Count == 0) return null;

        theUKS.GetOrAddThought("Sentence", "languageElement");
        Thought sentenceThought = theUKS.GetOrAddThought("SentenceIn*", "Sentence");
        // Each input has a word sequence of its own, never shared with another saying the same words: the
        // readings of this input hang on it (SentenceMemory.cs).
        SeqElement sequence = theUKS.AddUnsharedSequence(sentenceThought.Label, readingsOf.Select(readings => readings[0].Word).ToList())!;
        sentenceThought.AddLink(hasWords!, sequence);
        if (characters is not null) sentenceThought.AddLink(hasCharacters!, characters);
        // Mark each sentence element with its inflection, walking the elements and the words together.
        SeqElement? element = sequence;
        var elements = new List<SeqElement>();
        foreach (List<Reading> readings in readingsOf)
        {
            elements.Add(element!);
            if (readings[0].Inflection is Thought inflection) element!.AddLink(inflectedAs!, inflection);
            // What else the word could be, weighted, with the inflection it would be read with: a template
            // expecting one of those classes reads that one.
            foreach (Reading other in readings.Skip(1))
                if (element!.AddLink(alternativeValue!, other.Word) is Link alternative)
                {
                    alternative.Weight = other.Weight;
                    if (other.Inflection is not null) alternative.AddLink(inflectedAs!, other.Inflection);
                }
            if (readings[0].Rule is string rule) rulesRead[element!] = rule; else rulesRead.Remove(element!);
            element = element!.NXT;
        }
        unsettledWords.Clear();
        foreach (var (index, spelling, line) in unsettled)
            unsettledWords[elements[index]] = (spelling, readingsOf[index], line);

        // Outside the input's own reading there is no record to keep apart: the guesses are made now.
        if (!recordingInput) GuessFromTheText();
        return sentenceThought;
    }

    // The input as characters: its words' letters with c:sp before, between and after them. Stored flat, a
    // sequence of its own (kept with the input's record: SentenceMemory.cs).
    private SeqElement? Characters(List<string> words) => words.Count == 0 ? null : theUKS.AddUnsharedSequence("characters",
        words.SelectMany(spelling => spelling.Prepend(' ')).Append(' ').Select(theUKS.GetOrAddCharacter).ToList());

    // One word as the word stage read it: its spelling, what it stands for (strongest first; none if no word
    // is spelled so), the token it is part of, whether it starts that token, and a report line for a token
    // read as more than one word.
    private sealed record Piece(string Spelling, List<(Thought Word, float Weight)> Readings, string Token, bool StartsToken, string? Note,
        SeqElement? Start = null, SeqElement? End = null);

    // The words the word stage recognized in the input's characters: a run matched whole is one word, a run
    // that is a host and an attached written form ("fido's": fido + 's; "isn't": is + n't, which stands for
    // not) two, and a reading that is a sequence (can't: ^w:can w:not) the words it holds.
    private List<Piece> Pieces(SeqElement? characters, List<string> tokens)
    {
        var pieces = new List<Piece>();
        if (characters is null) return pieces;
        if (wordStage is null) return tokens.Select(token => new Piece(token, [], token, true, null)).ToList();
        theUKS.Recognize(wordStage, characters);
        foreach (var run in theUKS.Pieces(wordStage, characters).GroupBy(piece => piece.Run))
        {
            string token = tokens[run.Key];
            var made = new List<Piece>();
            foreach (var (start, end, matches, _) in run)
            {
                var readings = matches.SelectMany(RecognitionAgents.ResultsOf).GroupBy(result => result.Result)
                    .Select(same => (Word: same.Key, Weight: same.Max(result => result.Weight)))
                    .OrderByDescending(reading => reading.Weight).ToList();
                if (readings.Count > 0 && readings[0].Word is SeqElement words)
                    foreach (Thought value in theUKS.EnumerateSequenceElements(words).Select(element => element.VLU).OfType<Thought>())
                        made.Add(new Piece(Spelling(value), [(value, 1f)], token, made.Count == 0, null));
                else made.Add(new Piece(Letters(start, end), readings, token, made.Count == 0, null, start, end));
            }
            if (made.Count > 1)
                made[0] = made[0] with { Note = $"{token} → {string.Join(" + ", made.Select(piece => piece.Spelling))} (read as the words it stands for)" };
            pieces.AddRange(made);
        }
        return pieces;
    }

    // The text of characters from one element to another.
    private static string Letters(SeqElement start, SeqElement end)
    {
        var text = new System.Text.StringBuilder();
        for (SeqElement element = start; ; element = element.NXT!)
        {
            text.Append(element.VLU.Label[UKS.CharacterPrefix.Length..].ToLowerInvariant());
            if (ReferenceEquals(element, end)) break;
        }
        return text.ToString();
    }

    // A sentence's words, lowercased and without punctuation, except that a comma is a word of its own:
    // it can join clauses ("If Fido is outside, Fido is cold").
    private static IEnumerable<string> Tokens(string? sentence)
    {
        foreach (var (word, comma) in CleanedTokens(sentence))
        {
            if (word.Length > 0) yield return word.ToLowerInvariant();
            if (comma) yield return ",";
        }
    }

    // A sentence's tokens as typed, without the punctuation around them, and whether a comma follows. An apostrophe ending a word
    // is a possessive ("the dogs'", "Felix'"), unless it closes a quote opened before.
    private static IEnumerable<(string Word, bool Comma)> CleanedTokens(string? sentence)
    {
        bool quoted = false;
        foreach (string token in (sentence ?? "").Split([' ', '\t', '\r', '\n'], StringSplitOptions.RemoveEmptyEntries))
        {
            string word = token.Trim('.', ',', ';', ':', '!', '?', '¡', '¿', '«', '»', '"', '(', ')', '[', ']', '{', '}');
            if (word.StartsWith('\'')) quoted = true;
            word = word.TrimStart('\'');
            if (quoted && word.EndsWith('\''))
            {
                word = word.TrimEnd('\'');
                quoted = false;
            }
            yield return (word, token.TrimEnd('"', '\'', ')', ']', '}').EndsWith(','));
        }
    }

    // The tokens written with a capital letter anywhere but at the start of the sentence, lowercased as
    // Tokens gives them ("Rover's": the first word read in it is a name).
    private static HashSet<string> CapitalizedWithin(string? sentence)
    {
        var names = new HashSet<string>();
        bool first = true;
        foreach (var (word, _) in CleanedTokens(sentence))
        {
            if (word.Length == 0) continue;
            if (!first && char.IsUpper(word[0])) names.Add(word.ToLowerInvariant());
            first = false;
        }
        return names;
    }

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
        Link? link = StoredFormLinksTo(form).FirstOrDefault();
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
        // A regular plural is no stored form: the rules make it (RegularPlural); nor is a verb's regular form
        // (RegularVerbForm: "barked", "barking").
        if (inflection is not null && !ReferenceEquals(inflection, plural))
            return (word.HasAncestor("verb") ? RegularVerbForm(word, inflection) : RegularOtherForm(word, inflection)) is Thought form
                ? stored.Append(form) : stored;
        return (inflection is null || ReferenceEquals(inflection, plural)) && RegularPlural(word) is Thought made ? stored.Append(made) : stored;
    }

    // BasicWords stores a verb by its third person (w:chases) and its stem as its plural form (w:chase); its
    // regular forms are spelled from the stem (transitional, until verbs are stored by their stems).
    private Thought? StemFormOf(Thought verb) =>
        plural is null || !verb.HasAncestor("verb") ? null : StoredFormsOf(verb, plural).FirstOrDefault() ?? (IsStemVerb(verb) ? verb : null);

    // A verb stored by its stem (KernelWords: w:want), not by its third person with the stem as its plural form as
    // BasicWords' are: an open-class verb, no form, storing no plural form. Its third person comes by rule ("wants").
    private bool IsStemVerb(Thought word) =>
        plural is not null && word.HasAncestor("verb") && !word.HasAncestor(wordForm!) && !word.HasProperty(closedClass) &&
        !StoredFormsOf(word, plural).Any();

    /// <summary>
    /// What a word means as a verb. A verb whose meaning is no relationship (a kernel verb means a concept, or
    /// nothing yet: w:want means want, which is also the noun's) means the relationship named by its third person,
    /// as BasicWords' verbs do (wants.!, the relationship under action). Reading makes it (make) and links the word to it
    /// (meansAsVerb), so generation goes from the relationship to its word without spelling every verb's third person.
    /// </summary>
    private Thought? VerbMeaning(Thought word, bool make)
    {
        if (word.GetTargetOfFirstLinkOfType("meansAsVerb") is Thought asVerb) return asVerb;
        Thought? meaning = word.GetTargetOfFirstLinkOfType(means);
        if (!make || meaning?.HasProperty(setRelationship) == true || !IsStemVerb(word) || theUKS.Labeled("thirdPersonSingular") is not Thought third ||
            Produced(Spelling(word), third, LanguageOf(word) ?? currentLanguage) is not var (spelling, _)) return meaning;
        if (theUKS.Labeled(spelling) is null) theUKS.GetOrAddThought(spelling, "action");
        Thought relationship = theUKS.GetOrAddThought(spelling + ".!")!;
        word.AddLink(theUKS.GetOrAddThought("meansAsVerb", "LinkType")!, relationship);
        return relationship;
    }

    // Whether a word stores a form for another inflection that adds the same meaning (past tense and past
    // participle both add was).
    private bool StoresFormAddingTheSame(Thought word, Thought inflection) =>
        AddedMeaning(inflection) is Thought added && word.LinksTo.Any(link =>
            link.LinkType?.HasAncestor(hasInflection) == true && link.LinkType.GetTargetOfFirstLinkOfType(marksInflection) is Thought marked &&
            !ReferenceEquals(marked, inflection) && ReferenceEquals(AddedMeaning(marked), added));

    // The verb whose stem a stored form is (w:bark: w:barks), if it is one.
    private Thought? VerbOfStem(Thought form) => form.LinksFrom.FirstOrDefault(link =>
        link.LinkType?.GetTargetOfFirstLinkOfType(marksInflection) is Thought marked && ReferenceEquals(marked, plural) &&
        link.From?.HasAncestor("verb") == true)?.From;

    // A verb's regular form for an inflection, made by the rules from its stem and known only to the module
    // (ruleForms), like a regular plural: none if the verb stores a form for it, or for an inflection adding
    // the same meaning (w:ate, its past tense, blocks "eated" as its past participle too), or doesn't take it.
    // Its third person is the verb itself.
    private Thought? RegularVerbForm(Thought verb, Thought inflection)
    {
        if (!PluralsByRule || inflection.Label == "thirdPersonSingular" && !IsStemVerb(verb) || verb.HasProperty(closedClass) ||
            StoredFormsOf(verb, inflection).Any() || StoresFormAddingTheSame(verb, inflection) ||
            !TakesInflection(verb, inflection) || StemFormOf(verb) is not Thought stem ||
            Produced(Spelling(stem), inflection, LanguageOf(verb) ?? currentLanguage) is not var (spelling, rule)) return null;
        if (regularVerbForms.TryGetValue((verb, inflection), out Thought? made) && ruleForms[made].Spelling == spelling) return made;
        made = new Thought(theUKS);
        regularVerbForms[(verb, inflection)] = made;
        ruleForms[made] = new RuleForm(verb, inflection, spelling, rule);
        return made;
    }

    // Any other word's regular form for an inflection adding a meaning ("bigger": w:big + comparative), known only to the
    // module as a verb's is.
    private Thought? RegularOtherForm(Thought word, Thought inflection)
    {
        if (!PluralsByRule || ruleForms.ContainsKey(word) || AddedMeaning(inflection) is null || inflection.HasAncestor("derivation") ||
            FormByRule(word, inflection) is not var (spelling, rule)) return null;
        if (regularVerbForms.TryGetValue((word, inflection), out Thought? made) && ruleForms[made].Spelling == spelling) return made;
        made = new Thought(theUKS);
        regularVerbForms[(word, inflection)] = made;
        ruleForms[made] = new RuleForm(word, inflection, spelling, rule);
        return made;
    }

    private IEnumerable<Thought> StoredFormsOf(Thought word, Thought? inflection) => word.LinksTo
        .Where(link => link.LinkType?.HasAncestor(hasInflection) == true && link.To is not null)
        .Where(link => link.LinkType.GetTargetOfFirstLinkOfType(marksInflection) is Thought marked &&
            (inflection is null ? AddedMeaning(marked) is null && !marked.HasAncestor("clitic") && !marked.HasAncestor("contraction") : ReferenceEquals(marked, inflection)))
        .Select(link => link.To);

    /// <summary>
    /// Regular plurals come from the spelling rules (InflectionAgent) and are never stored, so BasicWords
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
    private readonly Dictionary<(Thought, Thought), Thought> regularVerbForms = new();
    // How each typed word became a word of the sentence (for the report).
    private readonly List<string> wordsRead = new();
    // The sentence elements read by a rule, with the rule (for the report).
    private readonly Dictionary<SeqElement, string> rulesRead = new();
    // The forms generation spelled by rule for the current sentence's answer (for the report).
    private readonly List<RuleForm> rulesSaid = new();

    // Reading: the known word a word is a regular form of ("tails": w:tail + plural by sDefault; "bigger": w:big +
    // comparative by erDoubling), if any, by the inflection stage (RECOGNITION.md): a rule's form ending ends the
    // word's characters, and the rest with the rule's base ending spells a known word. The rules run forward from
    // that word must give the spelling back (the same stage run forward: FormByRule), so a word with a stored form,
    // a class that takes none (a proper noun, a mass noun) or a verb form ("goes") is never read so. Clitics are
    // read as bound templates, and a derivation would make a word of another class, so neither is read here.
    private IEnumerable<(Thought Base, Thought Inflection, string Rule)> RegularFormsOf(Piece piece)
    {
        if (!PluralsByRule || inflectionStage is null || piece.Start is null || piece.End is null)
            yield break;
        var found = new HashSet<(Thought, Thought)>();
        foreach (Thought match in theUKS.RecognizeSpan(inflectionStage, piece.Start, piece.End))
            foreach (var (inflection, _) in RecognitionAgents.ResultsOf(match))
                if (inflectionRoot is not null && inflection.HasAncestor(inflectionRoot) && !inflection.HasAncestor("clitic") &&
                    inflection.GetTargetOfFirstLinkOfType("derives") is null)
                    foreach (Thought word in RecognitionAgents.RewrittenAs(match))
                    {
                        if (FormByRule(word, inflection) is var (spelling, rule) && spelling == piece.Spelling && found.Add((word, inflection)))
                            yield return (word, inflection, rule);
                        // A verb's stem ("bark", stored as w:barks' plural form): the verb with the inflection.
                        else if (VerbOfStem(word) is Thought verb && RegularVerbForm(verb, inflection) is Thought form &&
                            ruleForms[form].Spelling == piece.Spelling && found.Add((verb, inflection)))
                            yield return (verb, inflection, ruleForms[form].Rule);
                    }
    }

    // Reading a derivation (repairs batch): the known word an unknown spelling derives from by rule, the class it derives
    // and the rule ("happily": w:happy, mannerAdverb, lyAfterY), if the rules run forward give the spelling back.
    private (Thought Base, Thought DerivedClass, string Rule)? DerivedFormOf(Piece piece)
    {
        if (inflectionStage is null || piece.Start is null || piece.End is null) return null;
        foreach (Thought match in theUKS.RecognizeSpan(inflectionStage, piece.Start, piece.End))
            foreach (var (inflection, _) in RecognitionAgents.ResultsOf(match))
            {
                if (inflectionRoot is null || !inflection.HasAncestor(inflectionRoot) || inflection.GetTargetOfFirstLinkOfType("derives") is not Thought derivedClass)
                    continue;
                foreach (Thought word in RecognitionAgents.RewrittenAs(match))
                    if (FormByRule(word, inflection) is var (spelling, rule) && spelling == piece.Spelling)
                        return (word, derivedClass, rule);
            }
        return null;
    }

    /// <summary>
    /// A word's form for an inflection as the rules make it (generation; RECOGNITION.md, phase 6): the
    /// inflection stage run forward on its spelling (RecognitionAgents.Produce: "dog" + plural is "dogs", by
    /// sDefault). None for a word with a stored form for it ([w:foot->hasPlural->w:feet]), a closed-class
    /// word, or one whose classes don't take the inflection (TakesInflection).
    /// </summary>
    private (string Spelling, string Rule)? FormByRule(Thought word, Thought inflection) =>
        word.HasProperty(closedClass) || StoredFormsOf(word, inflection).Any() || !TakesInflection(word, inflection) ? null :
        Produced(Spelling(word), inflection, LanguageOf(word) ?? AnswerLanguage);

    // What the inflection stage makes of a spelling for an inflection, and the rule that made it.
    private (string Spelling, string Rule)? Produced(string spelling, Thought inflection, Thought? language = null)
    {
        if (spelledByRule is null) return ProducedByRules(spelling, inflection, language);
        if (!spelledByRule.TryGetValue((spelling, inflection, language), out var made))
            spelledByRule[(spelling, inflection, language)] = made = ProducedByRules(spelling, inflection, language);
        return made;
    }

    private (string Spelling, string Rule)? ProducedByRules(string spelling, Thought inflection, Thought? language) =>
        inflectionStage is null || spelling.Length == 0 ||
        theUKS.Produce(inflectionStage, spelling.Select(theUKS.GetOrAddCharacter).ToList(), inflection, language) is not RecognitionAgents.Produced made
            ? null : (string.Concat(made.Values.Select(letter => letter.Label[UKS.CharacterPrefix.Length..].ToLowerInvariant())), made.Template.Label);

    /// <summary>
    /// Whether a word's classes take an inflection (Inflections.txt): one of them is of a class the
    /// inflection inflects ([plural->inflects->noun]) and doesn't lack it ([properNoun->lacksInflection->plural]).
    /// </summary>
    private bool TakesInflection(Thought word, Thought inflection) => word.Parents.Any(wordClass =>
        inflection.LinksTo.Any(link => link.LinkType?.Label == "inflects" && link.To is not null && wordClass.HasAncestor(link.To)) &&
        !inflection.LinksFrom.Any(link => link.LinkType?.Label == "lacksInflection" && link.From is not null && wordClass.HasAncestor(link.From)));

    // A word with no class yet is an unknown word, its class to be guessed from the templates it fits.
    private void MarkUnknown(Thought word)
    {
        if (word.Parents.Any(parent => parent != wordType && parent != unknownWordType && parent.HasAncestor(wordType))) return;
        word.AddParent(unknownWordType!);
        word.RemoveParent(wordRoot!);
        word.RemoveParent(wordType!);
    }

    // Reading a word not known in any form: the singular a plural rule gives back, if no word is spelled so
    // ("horses": horse). The inflection stage's rewrites of the word that nothing recognizes are the
    // candidates (RECOGNITION.md, phase 4b); one counts only if the rules run forward from it give the word
    // back (InflectionAgent, generation, until phase 6), credited to the rule that does. Then, as the rules'
    // data says: a preferred rule before an avoided one (readsBackward, inherited), a rule before its
    // ancestor, and of unrelated rules the longer form ending. Only while guessPlurals (Interpret).
    // The readings of an unknown spelling as a form of a new verb, as the rules read it backward ("glorped": the
    // past tense, and past participle, of glorp; "glorping": its present participle). The verb is its third
    // person ("glorps"), its stem remembered for LearnVerb; the inflection restricts it to a verb's place.
    private IEnumerable<Reading> VerbFormGuessesOf(Piece piece)
    {
        if (!guessPlurals || piece.Start is null || piece.End is null || theUKS.Labeled("thirdPersonSingular") is not Thought third) yield break;
        foreach (string label in new[] { "pastTense", "pastParticiple", "presentParticiple" })
        {
            if (theUKS.Labeled(label) is not Thought inflection) continue;
            var (stem, rule) = InflectionStems(piece.Start, piece.End, piece.Spelling, inflection).FirstOrDefault();
            if (stem is null || Produced(stem, third) is not var (thirdSpelling, _) ||
                WordSpelling.FindWordsBySpelling(theUKS, thirdSpelling).Any()) continue;
            Thought verb = NewWord(thirdSpelling);
            verbStems[verb] = stem;
            yield return new Reading(verb, inflection, 0.45f, rule.Label + ", guessed",
                $"not known: guessed the {label} of a new verb {stem}, by the rule {rule.Label}", IsNew: true);
        }
    }

    private (string Stem, string Rule)? PluralGuessOf(Piece piece)
    {
        if (!guessPlurals || piece.Start is null || piece.End is null) return null;
        var guess = PluralStems(piece.Start, piece.End, piece.Spelling).FirstOrDefault(guess => !WordSpelling.FindWordsBySpelling(theUKS, guess.stem).Any());
        return guess.stem is null ? null : (guess.stem, guess.rule.Label + (IsAvoided(guess.rule) ? ", avoided" : ""));
    }

    // The singulars a plural rule gives back for a spelling of characters, most likely first (PluralGuessOf).
    private List<(string stem, Thought rule)> PluralStems(SeqElement start, SeqElement end, string spelling) =>
        !PluralsByRule || plural is null ? [] : InflectionStems(start, end, spelling, plural);

    // The bases a rule forming an inflection gives back for a spelling of characters, most likely first: each
    // counts only if the rule run forward gives the spelling back. A stem some word is spelled by is left out
    // (a known noun's plural is read by RegularFormOf) unless stemMayBeKnown ("likes": "like" a reply's word).
    private List<(string stem, Thought rule)> InflectionStems(SeqElement start, SeqElement end, string spelling, Thought inflection, bool stemMayBeKnown = false)
    {
        var guesses = new List<(string stem, Thought rule)>();
        if (inflectionStage is null) return guesses;
        foreach (RecognitionAgents.Rewrite rewrite in theUKS.Rewrites(inflectionStage, start, end))
        {
            if (rewrite.Recognized.Count > 0 && !stemMayBeKnown || !rewrite.Results.Contains(inflection)) continue;
            string stem = string.Concat(rewrite.Values.Select(letter => letter.Label[UKS.CharacterPrefix.Length..].ToLowerInvariant()));
            if (stem == spelling || guesses.Any(other => other.stem == stem)) continue;
            if (Produced(stem, inflection) is not var (form, ruleLabel) || form != spelling || theUKS.Labeled(ruleLabel) is not Thought rule) continue;
            int before = guesses.FindIndex(other => Precedes(rule, other.rule));
            guesses.Insert(before < 0 ? guesses.Count : before, (stem, rule));
        }
        return guesses;

        bool Precedes(Thought rule, Thought other)
        {
            if (IsAvoided(rule) != IsAvoided(other)) return IsAvoided(other);
            if (rule == other || other.HasAncestor(rule)) return false;
            return rule.HasAncestor(other) || FormEndingLength(rule) > FormEndingLength(other);
        }
    }

    private bool IsAvoided(Thought rule) => theUKS.GetAttributes(rule).Any(link =>
        link.LinkType?.Label == "readsBackward" && link.To?.Label == "avoided");

    private int FormEndingLength(Thought rule) => rule.GetTargetOfFirstLinkOfType("formEnding") is SeqElement ending
        ? theUKS.EnumerateSequenceElements(ending).Count() : 0;

    /// <summary>
    /// After recognition, each word whose spelling no word has becomes the reading the sentence took there
    /// (ValuesRead: the reading of the whole sentence; if none, the first reading): a close word ("fdio":
    /// fido), the plural of a new noun ("Horses are in the barn": horse), or a word of its own ("Fido glorps
    /// Rover": a verb; a new noun's plural fits only a noun's place). The words made for the readings not
    /// taken go. A doubtful correction taken ("horses" as "houses") is asked about instead: nothing is read or
    /// learned until it is settled. A correction is clear at SureCorrection, with no other close word as sure.
    /// </summary>
    private void ResolveReadings(SeqElement first, Dictionary<SeqElement, Thought> read)
    {
        for (SeqElement? element = first; element is not null; element = element.NXT)
        {
            if (!unsettledWords.TryGetValue(element, out var entry)) continue;
            Thought value = read.TryGetValue(element, out Thought? taken) ? taken : element.VLU;
            Reading chosen = entry.Readings.FirstOrDefault(reading => ReferenceEquals(reading.Word, value)) ?? entry.Readings[0];
            if (chosen.Shown is Thought suggestion)
            {
                bool clear = acceptedCorrections.ContainsKey(entry.Spelling) || chosen.Weight >= SureCorrection &&
                    !entry.Readings.Any(other => other != chosen && other.Shown is not null && other.Weight >= SureCorrection);
                if (!clear) throw new UncertainSpellingException(entry.Spelling, suggestion);
                corrections.Add((entry.Spelling, suggestion));
            }
            foreach (Link link in element.LinksTo.Where(link => link.LinkType == alternativeValue &&
                entry.Readings.Any(reading => ReferenceEquals(reading.Word, link.To))).ToList())
                element.RemoveLink(link);
            if (!ReferenceEquals(element.VLU, chosen.Word)) element.VLU = chosen.Word;
            foreach (Link link in element.LinksTo.Where(link => link.LinkType == inflectedAs).ToList()) element.RemoveLink(link);
            if (chosen.Inflection is not null) element.AddLink(inflectedAs!, chosen.Inflection);
            if (chosen.Rule is string rule) rulesRead[element] = rule; else rulesRead.Remove(element);
            if (entry.Line >= 0 && entry.Line < wordsRead.Count) wordsRead[entry.Line] = $"{entry.Spelling} → {Described(chosen)}";
            // (Two readings may share a new word: "glorped", the past tense or past participle of glorp. One may
            // have become a form of the word taken: "trust", the stem LearnVerb gave "trusts".)
            foreach (Thought other in entry.Readings.Where(other => other.IsNew && !ReferenceEquals(other.Word, chosen.Word) &&
                         !(wordForm is not null && other.Word.HasAncestor(wordForm)))
                         .Select(other => other.Word).Distinct(ReferenceEqualityComparer.Instance).Cast<Thought>().ToList())
Forget(other);
        }
        unsettledWords.Clear();
    }

    // Removes a word made for a reading the sentence didn't use, and the concept made for it (its spelling
    // sequence stays, owned by nothing).
    private void Forget(Thought word)
    {
        guessedWords.Remove(word);
        Thought? concept = word.GetTargetOfFirstLinkOfType(means);
        word.Delete();
        if (concept is not null && MadeWhileReading(concept) && !concept.LinksFrom.Any(link => link.LinkType == means))
            concept.Delete();
    }

    // An unknown plural is guessed only while a sentence is read for itself (not while teaching reads one).
    private bool guessPlurals;
    // A new word's stem, if its spelling is a third-person form by rule ("likes": like), for LearnVerb.
    private readonly Dictionary<Thought, string> verbStems = new(ReferenceEqualityComparer.Instance);
    // The sentence words whose readings the sentence decides (ResolveReadings): the spelling typed, its
    // readings, and its line in the report.
    private readonly Dictionary<SeqElement, (string Spelling, List<Reading> Readings, int Line)> unsettledWords = new();

    // One thing a typed word can be read as: a word with the inflection it is read with, how strongly, the rule
    // that read it (if one did), how it came to be read so (the report), the word it would be corrected to
    // (a misspelling: the close word as said, perhaps a form), and whether the word was made for this reading.
    private sealed record Reading(Thought Word, Thought? Inflection, float Weight, string? Rule, string How,
        Thought? Shown = null, bool IsNew = false);

    private Thought NewWord(string spelling)
    {
        Thought word = WordSpelling.RememberSpelling(theUKS, spelling, out bool isNew);
        if (isNew && recordingInput) madeWhileReading.Add(word);
        return word;
    }

    // A stored inflected form is read as its base word, marked with the inflection it adds. A form storing several ("hit": the
    // plural and the past of hits) is read each way, the strongest link first.
    private IEnumerable<Reading> BaseReadings(Reading reading)
    {
        if (reading.Inflection is not null || BaseWordOf(reading.Word, out Thought? inflection) is not Thought baseWord)
        {
            yield return reading;
            yield break;
        }
        if (ruleForms.TryGetValue(reading.Word, out RuleForm? made))
        {
            string byRule = $"the regular plural {made.Spelling}, by the rule {made.Rule}";
            yield return reading with { Word = baseWord, Inflection = inflection, Rule = made.Rule,
                How = reading.Shown is not null ? $"a misspelling of {byRule}" : byRule };
            yield break;
        }
        float weight = reading.Weight;
        foreach (Link form in StoredFormLinksTo(reading.Word))
        {
            string stored = $"a stored form: [{form.From!.Label}→{form.LinkType!.Label}→{reading.Word.Label}]";
            yield return reading with { Word = form.From, Inflection = form.LinkType.GetTargetOfFirstLinkOfType(marksInflection!), Weight = weight,
                How = reading.Shown is not null ? $"a misspelling of {stored}" : stored };
            // What a misspelling may be is a guess already: it is not also guessed in its other forms ("is red" as "is read").
            if (reading.Shown is not null) yield break;
            weight *= 0.9f;
        }
    }

    // A word that may be several forms of one word ("hit") is read first in the form an auxiliary before it in its clause takes
    // (BasicWords: takesForm: "Can Rover hit the ball?").
    private List<Reading> InFormTaken(List<Reading> readings, List<List<Reading>> before)
    {
        Thought? taken = null;
        for (int i = before.Count - 1; i >= 0 && taken is null; i--)
        {
            Thought earlier = before[i][0].Word;
            if (earlier.HasProperty("joinsClauses")) break;
            foreach (Thought wordClass in earlier.AncestorsWithSelf())
                taken ??= wordClass.GetTargetOfFirstLinkOfType("takesForm");
        }
        if (taken is null || readings.Count < 2) return readings;
        Reading? inForm = readings.FirstOrDefault(reading => ReferenceEquals(reading.Word, readings[0].Word) && ReferenceEquals(reading.Inflection, taken));
        return inForm is null ? readings : readings.OrderBy(reading => reading != inForm).ToList();
    }

    // The links from base words to a stored form ([w:hits->hasPastTense->w:hit]), the strongest first.
    private List<Link> StoredFormLinksTo(Thought form)
    {
        var links = new List<Link>();
        foreach (Link link in form.LinksFrom)
            if (link.From is not null && link.LinkType?.HasAncestor(hasInflection!) == true) links.Add(link);
        return links.OrderByDescending(link => link.Weight).ToList();
    }

    private static string Described(Reading reading) =>
        reading.Word.Label + (reading.Inflection is null ? "" : $" + {reading.Inflection.Label}") + $" ({reading.How})";

    // Generation: a noun's regular plural as the rules spell it (w:dog: "dogs" by sDefault). None for a word
    // with a stored plural or whose classes take none.
    private Thought? RegularPlural(Thought word)
    {
        if (!PluralsByRule || plural is null || ruleForms.ContainsKey(word)) return null;
        if (word.GetTargetOfFirstLinkOfType(spelled) is null || (wordForm is not null && word.HasAncestor(wordForm)) ||
            word.HasProperty(closedClass) || StoredFormsOf(word, plural).Any()) return null;
        // Only a count noun has a plural ([plural->impliesClass->countNoun]): a noun not known to be one ("the
        // barn": only a common noun, perhaps a mass noun) is not said in the plural. Reading still takes one
        // ("barns"), which tells that it is (RefineNounClasses).
        List<Thought> implied = plural.LinksTo.Where(link => link.LinkType?.Label == "impliesClass" && link.To is not null).Select(link => link.To).ToList();
        if (implied.Count > 0 && !implied.Any(kind => word.HasAncestor(kind))) return null;
        if (FormByRule(word, plural) is not var (spelling, rule)) return null;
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
        Thought form = WordSpelling.RememberSpelling(theUKS, made.Spelling, out bool isNew);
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
            if (meaning.To is Thought concept && MadeWhileReading(concept) && concept.LinksTo.Count == 0 && concept.LinksFrom.Count == 0)
                concept.Delete();
        }
        foreach (Thought wordClass in word.Parents.Where(parent => parent.HasAncestor(wordType)).ToList()) word.RemoveParent(wordClass);
        word.AddParent(wordForm);
    }

    /// <summary>
    /// "The black dog is named Rover": the name word becomes a proper noun meaning the thing (dog0),
    /// which is relabeled by it (rover), so answers say "Rover". The concept a new word was given when
    /// read goes. Only a thing made from a description can be named. A name something known has already
    /// (Senses.cs): the known thing, if it could be this one (Merge), else a second thing of that name (felix1).
    /// </summary>
    private Link Name(Thought thing, Thought word)
    {
        if (!CanBeReferredTo(thing)) return NameParticipant(thing, word);
        // "The black cat is Felix" with Felix known: one thing, or two of the same name.
        Thought? known = !word.HasAncestor("properNoun") ? null : word.LinksTo
            .Where(link => link.LinkType == means && link.To is Thought concept && concept is not Link && !ReferenceEquals(concept, thing) &&
                !MadeWhileReading(concept)).Select(link => link.To).FirstOrDefault();
        if (known is not null && HasOwnProperty(thing, theUKS.GetOrAddThought("isInstance", "Property")!) &&
            !thing.LinksFrom.Any(link => link.LinkType == means))
        {
            if (CouldBeTheSame(known, thing))
            {
                Merge(thing, known);
                return word.LinksTo.First(link => link.LinkType == means && ReferenceEquals(link.To, known));
            }
            thing.Label = SecondName(word.Label.StartsWith("w:", StringComparison.OrdinalIgnoreCase) ? word.Label[2..] : word.Label);
            return word.AddLink(means!, thing)!;
        }
        if (known is not null) throw new FormatException(Reply("nameInUseState", ("namePart", Capitalized(Spelling(word)))));
        string name = word.Label.StartsWith("w:", StringComparison.OrdinalIgnoreCase) ? word.Label[2..] : word.Label;
        if (!word.HasAncestor(wordRoot!) || word.HasAncestor(wordForm!) || word is SeqElement)
            throw new FormatException($"\"{name}\" can't be a name.");
        if (!HasOwnProperty(thing, theUKS.GetOrAddThought("isInstance", "Property")) ||
            thing.LinksFrom.Any(link => link.LinkType == means && !ReferenceEquals(link.From, word)))
            throw new FormatException(Reply("cannotNameState"));
        // What the word meant: a concept made for it while reading this sentence goes (only words and
        // this sentence's matches mean it); one known before (another Rover) stays, and the name is refused.
        foreach (Link meaning in word.LinksTo.Where(link => link.LinkType == means).ToList())
        {
            if (ReferenceEquals(meaning.To, thing)) continue;
            if (meaning.To is not Thought concept || !MadeWhileReading(concept) ||
                concept.LinksFrom.Any(link => link.LinkType != means) || concept.LinksTo.Any(link => link.LinkType != theUKS.Labeled("is-a")))
                throw new FormatException(Reply("kindNameInUseState", ("namePart", Capitalized(name))));
            word.RemoveLink(meaning);
            concept.Delete();
        }
        if (theUKS.Labeled(name) is Thought other && !ReferenceEquals(other, thing))
            throw new FormatException(Reply("kindNameInUseState", ("namePart", Capitalized(name))));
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

    // The classes constraining a template element: its parents other than wildcards, roles and inflections
    // (the sentence stage's modifierClass: RecognitionAgents.ClassesOf).
    private IEnumerable<Thought> ElementClasses(Thought element) => sentenceStage is not null ? theUKS.ClassesOf(sentenceStage, element) :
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
            // "There was a little girl named Lucy": a new thing introduced, which is all the sentence says.
            if (IsIntroduction(meaning))
            {
                if (!meanings.Any(IsQuery)) results.AddRange(Introduce((Link)meaning));
                continue;
            }
            // A described referent ("the black dog") is resolved where it is used, not on its own.
            if (meaning is not Link action || action.LinkType is null || IsReferentDescriptor(action)) continue;
            // A predicate's relationship with its subject still open is part of a reading, never an act.
            if (HasOpenRole(action)) continue;
            bool question = action.LinkType.HasProperty("isPossible");
            // "My dogs are happy": each of them (Instances).
            if (InGroups(action, question) is List<Link> ofEach)
            {
                results.AddRange(ofEach);
                continue;
            }
            // What is done is chosen by the action template the meaning fits (the action stage).
            string act = ActionFor(action);
            // "Rover is a small dog": joining a described kind is joining its class with its description.
            if (act == "classifyingAction" && IsJoiningAKind(action))
            {
                if (Resolved(action.From, question) is Thought member) results.AddRange(JoinKind(member, (Link)action.To));
                continue;
            }
            // "Fido is cold if Fido is outside": a rule, stored and not stated (Rules).
            if (act == "ruleAction")
            {
                results.AddRange(WriteRules(action));
                continue;
            }
            // "Is Fido cold if Fido is outside?": the condition is stated, then the question asked. A
            // question's changes are undone (Interpret), so the assumption does not stay.
            if (act == "assumingAction" && action.From is Link asked)
            {
                Resolved(action.To, question: false);
                assumption = action.To as Link;
                results.AddRange(Execute([asked]));
                continue;
            }
            // "When was Fido in the yard?" / "Where was Fido yesterday?": a question about what another
            // question finds ([question->atTime.?->??]). The inner question is asked first, then this one
            // of each relationship it found: the answer is the relationship placed at its time.
            // A wildcard query finds copies (FindLinks): what is known about a relationship is on the stored one.
            if (question && action.From is Link inner && IsQuery(inner))
            {
                foreach (Link answer in Execute([inner]))
                {
                    Link found = theUKS.GetLink(answer.From, answer.LinkType, answer.To) ?? answer;
                    results.AddRange(Execute([new Link(found, action.LinkType, action.To)]));
                }
                continue;
            }
            // "Did Fido hand the ball to the cat?", "What does Fido hand to the cat?": a question about what is attached to
            // an event. The event is asked first, then the attachment of each one found.
            if (question && action.From is Link happened && IsNestedWrite(happened) &&
                AsQuery(happened.LinkType) is Thought eventQuery)
            {
                foreach (Link found in Execute([new Link(happened.From, eventQuery, happened.To)]))
                    if (theUKS.GetLink(found.From, found.LinkType, found.To) is Link stored)
                        results.AddRange(Execute([new Link(stored, action.LinkType, action.To)]));
                refutation = AttachedRefutation(refutation, action);
                continue;
            }
            // A relationship with no target ("Fido can read") has none to resolve.
            Thought? from = Resolved(action.From, question);
            // "Does Lucy have a red ball?": any ball that is red (Reference).
            if (from is not null && IsSought(action.To))
            {
                results.AddRange(AnyFitting(from, action.LinkType, (Link)action.To));
                continue;
            }
            Thought? to = action.To is null ? null : Resolved(action.To, question);
            if (from is null || action.To is not null && to is null) continue;
            // "Fido saw the cat with the collar" when cats have collars: one cat seen, not cats (Instances).
            if (!question && IsAction(action))
            {
                from = InstanceInAction(action.From, from);
                to = action.To is null ? null : InstanceInAction(action.To, to);
            }
            // "Hello", "Tell me about Fido", "Name some dogs": requests (Requests.cs).
            if (question && RequestResults(act, action, from) is List<Link> requested)
            {
                results.AddRange(requested);
                continue;
            }
            // "How many legs does a dog have?", "How many dogs are there?" (Requests.cs).
            if (act == "countingAction")
            {
                results.AddRange(CountOf(from, action.LinkType, to));
                continue;
            }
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
            if (act == "synonymAction")
            {
                if (LearnSynonym(from, to!) is Link learnedMeaning) results.Add(learnedMeaning);
                continue;
            }
            if (act == "oppositeAction")
            {
                if (LearnOpposite(from, to!) is Link opposite) results.Add(opposite);
                continue;
            }
            if (act == "namingAction")
            {
                results.Add(Name(from, to));
                continue;
            }
            if (act == "classifyingAction" && NameWordOf(to) is Thought nameWord)
            {
                results.Add(Name(from, nameWord));
                continue;
            }
            bool aboutWords = act == "wordFormAction";
            if (aboutWords)
            {
                from = Told(from);
                to = Told(to);
                // "The singular of mice is mouse" ([w:mice->hasSingular.!->w:mouse]): the inverse turned around, so the
                // base word is the source and the form the target, as BecomeForm expects.
                if (theUKS.GetPlainLinkType(type)?.GetTargetOfFirstLinkOfType("inverseOf") is Thought inverse &&
                    theUKS.GetOrAddThought(inverse.Label + ".!") is Thought inverseType)
                {
                    (from, to) = (to, from);
                    type = inverseType;
                }
            }
            Link executed = ReferenceEquals(from, action.From) && ReferenceEquals(to, action.To) && ReferenceEquals(type, action.LinkType)
                ? action : new Link(from, type, to);
            // "What color is Fido?": the UKS's filterBy keeps only answers of the class asked about.
            if (question && AskedClass(to) is Thought answerClass)
            {
                executed = new Link(from, type, to);
                executed.AddLink(theUKS.GetOrAddThought("filterBy", "Property")!, answerClass);
            }
            // "Fido is in the yard" while Fido is in the doghouse and the doghouse in the yard: it follows along a
            // transitive chain, so it is not stored (what follows is worked out when asked), nor does it displace
            // the place it follows from.
            if (!question && !aboutWords && FollowsAlongAChain(executed) is Link known)
            {
                alreadyKnown.Add(known);
                continue;
            }
            // A relationship stored the other way round by its inverse ("smaller" learned as bigger's inverse) is asked that way.
            // The UKS matches compounds, turns inverses around, and leaves out other times, modalities and outer places.
            IReadOnlyList<Link> applied = theUKS.ApplyTestOrSetAction(executed);
            // "What is Rover?" when nobody has said: under Unknown is where the UKS keeps such a thing, not an answer.
            if (question && theUKS.Labeled("Unknown") is Thought unclassified && applied.Any(link => ReferenceEquals(link.To, unclassified)))
                applied = applied.Where(link => !ReferenceEquals(link.To, unclassified)).ToList();
            if (aboutWords) BecomeForm(to);
            // A yes/no question: keep what the UKS evaluated to answer it, before anything else queries.
            if (question && !IsOpen(executed.From) && !IsOpen(executed.To))
            {
                RecordEvidence(executed);
                // "Is Fido in the doghouse?" while Fido is in the yard: a known fact rules it out. A
                // question about the past is not ruled out by the present (Fido was in many places), but by its own
                // denial ("Fido did not know that Rover is hungry").
                if (!applied.Any()) refutation = Contradiction(executed) ?? Contradiction(TurnedAround(executed));
            }
            // "A dog has legs" when a dog has 4: the UKS keeps the more specific one, which already says it.
            if (!question && !aboutWords && applied.FirstOrDefault() is Link kept && ReferenceEquals(kept.To, executed.To) &&
                theUKS.GetPlainLinkType(type) is Thought told && !ReferenceEquals(kept.LinkType, told) && kept.LinkType!.HasAncestor(told))
            {
                alreadyKnown.Add(kept);
                continue;
            }
            // "Where was Fido before?": the latest remembered value is where it was just before now; a told past has no
            // place in that order, so it answers "before" only when nothing is remembered.
            if (sooner is not null && theUKS.GetHistory(executed.From, theUKS.GetPlainLinkType(type), executed.To).FirstOrDefault() is Link latest)
                applied = [latest];
            results.AddRange(applied);
        }
        return results;
    }

    // What rules out an event also rules it out with an attachment ("Fido does not hand the ball" to anyone), unless what
    // is known not to have happened has another one: not handing the ball to the cat says nothing about handing it to
    // Rover. With the attachment asked about, that is said too.
    private Link? AttachedRefutation(Link? ruledOut, Link asked)
    {
        if (ruledOut is null || theUKS.GetPlainLinkType(asked.LinkType) is not Thought attachment) return ruledOut;
        Link known = theUKS.GetLink(ruledOut.From, ruledOut.LinkType, ruledOut.To) ?? ruledOut;
        List<Link> attached = known.LinksTo.Where(link => link.LinkType == attachment).ToList();
        return attached.Count == 0 ? ruledOut : attached.FirstOrDefault(link => link.To == asked.To);
    }

    // Statements not stored because they follow along a transitive chain (Execute); reset per input.
    private readonly List<Link> alreadyKnown = new();

    // The result a query gives for a statement that isn't stored but follows along a transitive chain from what
    // is (its type isTransitive), or null.
    private Link? FollowsAlongAChain(Link statement)
    {
        if (statement.From is not Thought from || statement.To is not Thought to || from is Link || to is Link ||
            theUKS.GetPlainLinkType(statement.LinkType) is not Thought type || !type.HasProperty("isTransitive") ||
            theUKS.GetLink(from, type, to) is not null) return null;
        // Along a chain: its path goes through a link of the relationship, not only through is-a (inherited
        // facts, "Fido has a tail" while dogs have tails, are still stored when told).
        return theUKS.GetAttributes(from).FirstOrDefault(result => ReferenceEquals(result.LinkType, type) && ReferenceEquals(result.To, to) &&
            theUKS.GetEvidence(result).SkipLast(1).Any(step => step.LinkType?.HasAncestor(type) == true));
    }

    // A question the other way round, by its type's inverse ("smaller" asked as bigger), or null if it has none.
    private Link? TurnedAround(Link asked) =>
        Unmooded(asked.LinkType!).GetTargetOfFirstLinkOfType("inverseOf") is Thought inverse && asked.To is not null &&
        theUKS.GetOrAddThought(inverse.Label + ".?") is Thought inverseQuery ? new Link(asked.To, inverseQuery, asked.From) : null;

    // A link type of the vocabulary, made only if it is missing (naming a parent here would give it a second one).
    private Thought LinkTypeOf(string label) => theUKS.Labeled(label) ?? theUKS.GetOrAddThought(label, "LinkType")!;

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

    // The condition the question in this sentence assumed ("if Fido is outside"), if any.
    private Link? assumption;

    // A query variable (??), which a yes/no question does not have.
    private bool IsOpen(Thought? operand) => operand?.HasProperty(isWildcard) == true;

    #region Rules

    /// <summary>
    /// Stores a rule the way the UKS represents one: its clauses are possibilities, never stated, and
    /// a conjunction inside it is AND: [[fido->is.?->cold]->IF->[[fido->located.?->outside]->AND->...]].
    /// GetAttributes then answers from it when its conditions are met. The UKS evaluates a result that
    /// is one relationship, so "A and B if C" is two rules, A if C and B if C. The UKS text form is
    /// written with ProcessSingleLineWithNesting, which makes the operands of IF and AND into patterns.
    /// </summary>
    /// <returns>The stored IF relationships.</returns>
    private List<Link> WriteRules(Link rule)
    {
        // A counterfactual ("If Fido were outside, Fido would be green": the result would, the condition in the past form)
        // is the rule as it holds whenever: neither the result's "would" nor the condition's past is kept.
        counterfactualRule = Conjuncts(rule.From).Any(result => result is Link { LinkType: Thought type } && HasPart(type, "would"));
        try
        {
            if (RuleText(rule.To) is not string condition) return new();
            var rules = new List<Link>();
            foreach (Thought? result in Conjuncts(rule.From))
                if (RuleText(result) is string resultText && theUKS.ProcessSingleLineWithNesting($"[{resultText}->IF->{condition}]") is Link written)
                    rules.Add(written);
            return rules;
        }
        finally { counterfactualRule = false; }
    }

    private bool counterfactualRule;

    // Whether a dotted type has a part ("is.would" has would).
    private static bool HasPart(Thought type, string part) =>
        type.Label.Split('.').Any(label => label.Equals(part, StringComparison.OrdinalIgnoreCase));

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
        if (counterfactualRule && type is not null && (HasPart(type, "would") || HasPart(type, "was")))
        {
            string plain = string.Join(".", type.Label.Split('.').Where(label =>
                !label.Equals("would", StringComparison.OrdinalIgnoreCase) && !label.Equals("was", StringComparison.OrdinalIgnoreCase)));
            if (plain.Length > 0) type = theUKS.GetOrAddThought(plain);
        }
        string? typeText = ReferenceEquals(type, theUKS.Labeled("conditionalOn")) ? "IF"
            : ReferenceEquals(type, theUKS.Labeled("conjoinedWith")) ? "AND" : type?.Label;
        string? from = RuleText(relationship.From), to = RuleText(relationship.To);
        return from is null || typeText is null || to is null ? null : $"[{from}->{typeText}->{to}]";
    }

    #endregion

    /// <summary>
    /// A relationship as a proposition, not a statement: each write (TYPE.!) in it becomes its plain type, so it is
    /// never stated ("Lily wanted to play": [lily->was.wants->[lily->plays]], and Lily isn't said to play). Described
    /// referents inside it stay as they are (they are found or made when it is resolved).
    /// </summary>
    private Thought Unasserted(Thought value) =>
        value is not Link link || IsReferentDescriptor(link) ? value :
            new Link(link.From is null ? null : Unasserted(link.From),
                link.LinkType?.HasProperty(setRelationship) == true ? theUKS.GetPlainLinkType(link.LinkType) ?? link.LinkType : link.LinkType,
                link.To is null ? null : Unasserted(link.To));

    // A proposition: a nested relationship whose type is neither a write (TYPE.!) nor a question (TYPE.?).
    private bool IsProposition(Thought? operand) =>
        operand is Link { LinkType: Thought type } && !IsReferentDescriptor(operand) &&
        !type.HasProperty(setRelationship) && !type.HasProperty("isPossible");

    private bool IsNestedWrite(Thought? operand) =>
        operand is Link written && written.LinkType?.HasProperty(setRelationship) == true && !IsReferentDescriptor(operand);

    private Thought? Resolved(Thought? operand, bool question)
    {
        if (IsReferentDescriptor(operand)) return Referent((Link)operand!, question);
        // A proposition ("to play with the ball") is not stated; the things in it are resolved.
        if (IsProposition(operand) && operand is Link proposition)
        {
            Thought? source = Resolved(proposition.From, question), target = Resolved(proposition.To, question);
            if (source is null || proposition.To is not null && target is null) return null;
            return ReferenceEquals(source, proposition.From) && ReferenceEquals(target, proposition.To) ? proposition
                : new Link(source, proposition.LinkType, target);
        }
        // Asked about, what a report held possible ([fido→is.?→brown]) is the possibility stored, if it is.
        if (question && operand is Link possibility && possibility.LinkType?.HasProperty("isPossible") == true && !IsReferentDescriptor(operand))
        {
            Thought? source = Resolved(possibility.From, question), target = Resolved(possibility.To, question);
            return source is not null && theUKS.GetLink(source, possibility.LinkType, target) is Link held ? held : operand;
        }
        // Reported, it is stored as a possibility, one whoever holds it: [rover→is.?→thirsty], a link of Rover's.
        if (operand is Link { LinkType: Thought heldType } reported && heldType.HasProperty("isPossible"))
        {
            Thought? source = Resolved(reported.From, question), target = Resolved(reported.To, question);
            return source is null || reported.To is not null && target is null ? null : theUKS.AddStatement(source, heldType, target);
        }
        if (operand is not Link written || written.LinkType?.HasProperty(setRelationship) != true) return operand;
        Thought? from = Resolved(written.From, question), to = Resolved(written.To, question);
        if (from is null || written.To is not null && to is null) return null;  // "Fido runs in the yard": no target
        Link nested = ReferenceEquals(from, written.From) && ReferenceEquals(to, written.To) ? written : new Link(from, written.LinkType, to);
        if (question)
            return theUKS.GetPlainLinkType(nested.LinkType) is Thought type ? theUKS.GetLink(nested.From, type, nested.To) : null;
        return theUKS.ApplyTestOrSetAction(nested).FirstOrDefault();
    }
}
