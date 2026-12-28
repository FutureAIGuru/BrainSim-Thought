#nullable enable

using UKS.Helpers;

namespace UKS.Agents;

/// <summary>What an input came to, as data (<see cref="LanguageAgent.Read"/>): what the web service returns as JSON.</summary>
/// <param name="Answer">The reply, in the answer's language.</param>
/// <param name="Outcome">The last sentence's outcome (<see cref="SentenceResult.Outcome"/>).</param>
/// <param name="WaitsFor">What the next added input can supply: <c>yesOrNo</c>, <c>explanation</c>, or null.</param>
/// <param name="Learned">Rules this input taught, as relationships: <c>[more→hasProperty→isTransitive]</c>.</param>
/// <param name="Templates">Every template learned so far, the newest last.</param>
/// <param name="Sentences">Each sentence read, in order.</param>
public sealed record LanguageResult(string Answer, string Outcome, string? WaitsFor, IReadOnlyList<RelationshipResult> Learned,
    IReadOnlyList<TemplateResult> Templates,
    IReadOnlyList<SentenceResult> Sentences);

/// <summary>A template: a sequence of words and wildcards, and what it means.</summary>
/// <param name="Template">Its label.</param>
/// <param name="Sequence">Its elements, in order: a wildcard for a class (<c>??.nounPhrase.subjectRole</c>) or a fixed word (<c>w:as</c>).</param>
/// <param name="Means">What it means, with the wildcards standing for whatever fills them.</param>
/// <param name="Weight">How far it is trusted: a new one 0.25, up to 1 with use.</param>
public sealed record TemplateResult(string Template, IReadOnlyList<string> Sequence, IReadOnlyList<string> Means, float Weight);

/// <summary>A word the vocabulary holds in its base form.</summary>
/// <param name="Text">The word as written.</param>
/// <param name="Classes">Its classes: <c>countNoun</c>, <c>adjective</c>.</param>
public sealed record KnownWord(string Text, IReadOnlyList<string> Classes);

/// <summary>One sentence: from its words, through the templates that read it, to its meaning, and back to an answer.</summary>
/// <param name="Text">The sentence as given.</param>
/// <param name="ReadAs">The sentence as it was read, if a word had to be left out or put in; else null.</param>
/// <param name="Outcome"><c>stated</c>, <c>asked</c>, <c>statedNothing</c>, <c>notRead</c> or <c>notSettled</c> (a spelling is asked about).</param>
/// <param name="Language">The language it was read in: <c>EN</c>, <c>ES</c>, <c>FR</c>; null if none was settled.</param>
/// <param name="AnswerLanguage">The language of the answer.</param>
/// <param name="Words">Its words, in order.</param>
/// <param name="Reading">The reading that won, as a tree of templates; null if nothing read the sentence.</param>
/// <param name="Matches">Every template that matched some of the words, whether or not the winning reading uses it.</param>
/// <param name="Meanings">What the sentence means: the relationships it asks (a type ending in <c>.?</c>) or states (<c>.!</c>).</param>
/// <param name="Results">What was found, or what was stored.</param>
/// <param name="Said">The sentences generated for the answer, each with the template that said it.</param>
/// <param name="Answer">The reply to this sentence.</param>
/// <param name="Attempts">If nothing read it: the templates that got furthest, and where each stopped.</param>
public sealed record SentenceResult(string Text, string? ReadAs, string Outcome, string? Language, string? AnswerLanguage,
    IReadOnlyList<WordResult> Words, ReadingResult? Reading, IReadOnlyList<MatchResult> Matches,
    IReadOnlyList<RelationshipResult> Meanings, IReadOnlyList<RelationshipResult> Results,
    IReadOnlyList<SaidResult> Said, string Answer, IReadOnlyList<AttemptResult> Attempts);

/// <summary>A word of the sentence.</summary>
/// <param name="Text">The word as said.</param>
/// <param name="Word">The word's Thought: its base form (<c>w:dog</c> for "dogs").</param>
/// <param name="Inflection">What the form adds (<c>plural</c>, <c>pastTense</c>), or null.</param>
/// <param name="Classes">The word's classes: <c>countNoun</c>, <c>copula</c>.</param>
/// <param name="Meaning">The Thought it means, or null.</param>
/// <param name="IsNew">It was not known before: its class is a guess, from the place it fills.</param>
public sealed record WordResult(string Text, string Word, string? Inflection, IReadOnlyList<string> Classes, string? Meaning, bool IsNew);

/// <summary>A template reading some of the words, and what fills each of its elements.</summary>
/// <param name="Template">The template's label.</param>
/// <param name="Classes">What the template is (<c>nounPhrase</c>): the places it can fill in other templates.</param>
/// <param name="First">The first word it reads (an index into <see cref="SentenceResult.Words"/>).</param>
/// <param name="Last">The last word it reads.</param>
/// <param name="Text">Those words.</param>
/// <param name="Meaning">What it means here, or null.</param>
/// <param name="Means">What the template itself means, before its places are filled: <c>[??.nounPhrase.subjectRole→is.!→??.adjective]</c>.</param>
/// <param name="Parts">Its elements, in order.</param>
public sealed record ReadingResult(string Template, IReadOnlyList<string> Classes, int First, int Last, string Text, string? Meaning,
    IReadOnlyList<string> Means, IReadOnlyList<PartResult> Parts);

/// <summary>An element of a template and what fills it: one word, or an inner reading.</summary>
/// <param name="Element">The element: a wildcard for a class (<c>??.nounPhrase.subjectRole</c>) or a fixed word (<c>w:what</c>).</param>
/// <param name="Word">The word filling it (an index), or null if an inner reading does.</param>
/// <param name="Reading">The inner reading filling it, or null if a word does.</param>
public sealed record PartResult(string Element, int? Word, ReadingResult? Reading);

/// <summary>A template that matched a run of words.</summary>
/// <param name="Used">The winning reading uses it.</param>
public sealed record MatchResult(string Template, int First, int Last, bool Used);

/// <summary>A relationship, whole and in parts. A part can itself be a relationship in brackets.</summary>
public sealed record RelationshipResult(string Text, string From, string Type, string To);

/// <summary>A generated sentence and the template that said it.</summary>
public sealed record SaidResult(string Text, string Template);

/// <summary>A template that didn't read the whole sentence.</summary>
/// <param name="Read">What filled its elements before it stopped.</param>
/// <param name="Needed">The element nothing filled, or null if the template ended before the sentence did.</param>
/// <param name="StoppedAt">The word it stopped at (an index), or null if the sentence ended first.</param>
/// <param name="Inner">The phrases tried where it stopped.</param>
public sealed record AttemptResult(string Template, IReadOnlyList<ReadPart> Read, string? Needed, int? StoppedAt, IReadOnlyList<AttemptResult> Inner);

/// <summary>Words an attempt read, and the element they filled.</summary>
public sealed record ReadPart(string Element, string Text);

// The reading as data. It is collected only for Read (collecting): the desktop's report and the tests don't pay for it.
// Each piece is copied as text while the sentence is being read, since what a question makes is undone after it and
// what matches mean is forgotten.
public sealed partial class LanguageAgent
{
    private bool collecting;
    private readonly List<SentenceResult> collected = [];
    private SentenceResult? resultRead;                  // the last InterpretOnce's result
    private List<RelationshipResult> meaningsActedOn = [];
    private List<RelationshipResult> resultsFound = [];
    private List<Attempt> lastAttempts = [];             // WhyNotReport's
    private Link? ruleLearned;                           // what an answer with a reason taught (LearnRule)

    /// <summary>
    /// Reads an input and returns what came of it as data: words, templates, meaning, results and answer.
    /// </summary>
    /// <param name="text">One sentence or several.</param>
    /// <param name="answerIn">The language to answer in (<c>EN</c>, <c>ES</c>, <c>FR</c>); null: the input's.</param>
    /// <param name="add">The input adds to the last one (<see cref="Add"/>): an explanation, a correction, yes or no.</param>
    public LanguageResult Read(string text, string? answerIn = null, bool add = false)
    {
        OutputLanguage = answerIn is null ? null : answerIn == "EN" ? "" : answerIn;
        collected.Clear();
        ruleLearned = null;
        collecting = true;
        try
        {
            if (add) Add(text, rememberUnknownWords: true);
            else NewInput(text, rememberUnknownWords: true);
        }
        finally { collecting = false; }
        string? waitsFor = pendingCorrection is not null ? "yesOrNo" : pendingSentence is not null ? "explanation" : AsksYesOrNo ? "yesOrNo" : null;
        return new LanguageResult(Answer, collected.Count == 0 ? "notRead" : collected[^1].Outcome, waitsFor,
            RelationshipsOf(ruleLearned is null ? [] : [ruleLearned]), LearnedTemplates(), collected.ToList());
    }

    private List<TemplateResult> LearnedTemplates()
    {
        var learned = new List<TemplateResult>();
        if (theUKS.Labeled("isLearned") is not Thought isLearned) return learned;
        foreach (Link link in isLearned.LinksFrom)
        {
            if (link.From is not Thought template || template.GetTargetOfFirstLinkOfType(hasWords!) is not SeqElement first) continue;
            List<string> sequence = theUKS.EnumerateSequenceElements(first).Select(element => element.VLU.Label).ToList();
            learned.Add(new TemplateResult(template.Label, sequence, MeansOf(template), template.Weight));
        }
        return learned;
    }

    private List<string> MeansOf(Thought template) =>
        template.LinksTo.Where(link => link.LinkType == means && link.To is not null).Select(link => link.To!.ToString()).ToList();

    /// <summary>
    /// The base words of a language (<c>EN</c>, <c>ES</c>, <c>FR</c>), with those shared by all, and their classes. Forms made
    /// by rule (dogs, chased) are known too but not listed.
    /// </summary>
    public IReadOnlyList<KnownWord> KnownWords(string language)
    {
        var known = new List<KnownWord>();
        foreach (Thought word in wordRoot!.Descendants.Distinct())
        {
            if (spelled is null || word.GetTargetOfFirstLinkOfType(spelled) is null) continue;
            if (LanguageCode(LanguageOf(word)) is string own && own != language) continue;
            List<string> classes = word.Parents.Where(parent => parent != unknownWordType && parent != wordForm && parent != wordRoot)
                .Select(parent => parent.Label).ToList();
            if (classes.Count > 0) known.Add(new KnownWord(Written(word, Spelling(word)), classes));
        }
        return known.OrderBy(word => word.Text, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>
    /// Deletes the oldest sentence records, leaving the newest <paramref name="keep"/>. What the sentences stated stays.
    /// </summary>
    public void ForgetOldSentences(int keep)
    {
        if (theUKS.Labeled("Sentence") is not Thought sentences) return;
        List<Thought> records = sentences.Children.OrderByDescending(sentence => sentence.Weight).ToList();
        foreach (Thought record in records.Skip(keep)) record.Delete();
        keptRecords.RemoveAll(kept => kept.Record.Label is null);
    }

    // Called at the end of each reading, while what it made is still there.
    private void CollectReading(string text)
    {
        if (!collecting) return;
        if (lastSentenceRead?.GetTargetOfFirstLinkOfType(hasWords!) is not SeqElement first)
        {
            resultRead = new SentenceResult(text, null, "notSettled", null, LanguageCode(AnswerLanguage), [], null, [], [], [], [], Answer, []);
            return;
        }
        var places = new Dictionary<SeqElement, int>(ReferenceEqualityComparer.Instance);
        var words = new List<WordResult>();
        for (SeqElement? element = first; element is not null; element = element.NXT)
        {
            places[element] = places.Count;
            Thought word = element.VLU;
            words.Add(new WordResult(Written(word, Quoted(element, element).Trim('"')), word.Label, InflectionOf(element)?.Label,
                word.Parents.Select(parent => parent.Label).ToList(), means is null ? null : word.GetTargetOfFirstLinkOfType(means)?.ToString(), IsNewWord(word)));
        }
        var used = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        ReadingResult? reading = lastWinner is null ? null : ReadingOf(lastWinner, places, words, used);
        var matches = new List<MatchResult>();
        foreach (var (element, place) in places)
            foreach (Thought match in MatchesAt(element))
                if (places.TryGetValue(EndOf(match), out int last))
                    matches.Add(new MatchResult(TemplateOf(match).Label, place, last, used.Contains(match)));
        string outcome = lastOutcome switch
        {
            ReadOutcome.NotRead => "notRead",
            ReadOutcome.StatedNothing => "statedNothing",
            ReadOutcome.Understood => lastWasQuery ? "asked" : "stated",
            _ => "notSettled",
        };
        resultRead = new SentenceResult(text, null, outcome, LanguageCode(currentLanguage), LanguageCode(AnswerLanguage),
            words, reading, matches, meaningsActedOn, resultsFound,
            lastWinner is null ? [] : templatesSaid.Distinct().Select(said => new SaidResult(said.Sentence, said.Template.Label)).ToList(),
            Answer, lastWinner is null ? lastAttempts.Take(MaxShown).Select(attempt => AttemptOf(attempt, places)).ToList() : []);
    }

    private static string? LanguageCode(Thought? language) => language?.Label.Replace("language", "");

    private static RelationshipResult? RelationshipOf(Thought? thought) => thought is Link { From: not null, LinkType: not null } link
        ? new RelationshipResult(link.ToString(), link.From.ToString(), link.LinkType.Label, link.To?.ToString() ?? "") : null;

    private static List<RelationshipResult> RelationshipsOf(IEnumerable<Thought> thoughts) =>
        thoughts.Select(RelationshipOf).OfType<RelationshipResult>().DistinctBy(relationship => relationship.Text).ToList();

    // A match as a tree: what fills each of its template's elements (the walk it was read with), inner matches the same way.
    private ReadingResult? ReadingOf(Thought match, Dictionary<SeqElement, int> places, List<WordResult> words, HashSet<Thought> used)
    {
        if (!used.Add(match) || MatchStart(match) is not SeqElement start) return null;
        int first = places[start], last = places[EndOf(match)];
        var parts = new List<PartResult>();
        foreach (Step step in RecordedWalk(match) ?? [])
            parts.Add(step.Child is Thought inner
                ? new PartResult(step.Element.VLU.Label, null, ReadingOf(inner, places, words, used))
                : new PartResult(step.Element.VLU.Label, places[step.First], null));
        return new ReadingResult(TemplateOf(match).Label, TemplateOf(match).Parents.Select(parent => parent.Label).ToList(), first, last, string.Join(" ", words.Skip(first).Take(last - first + 1).Select(word => word.Text)),
            MeaningsOf(match).FirstOrDefault()?.ToString(), MeansOf(TemplateOf(match)), parts);
    }

    private AttemptResult AttemptOf(Attempt attempt, Dictionary<SeqElement, int> places) => new(attempt.Template.Label,
        attempt.Walk.Steps.Select(step => new ReadPart(step.Element.VLU.Label, Quoted(step.First, step.Last).Trim('"'))).ToList(),
        attempt.Walk.StoppedAt?.VLU.Label, attempt.Walk.Input is SeqElement at && places.TryGetValue(at, out int place) ? place : null,
        attempt.Inner.Take(MaxShown).Select(inner => AttemptOf(inner, places)).ToList());
}
