#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Recognition: GetTemplates finds the templates a sentence matches; GetMeanings binds their MEANS.
public sealed partial class ModuleInterpret
{
    /// <summary>
    /// Finds every match of every template in the sentence: every reading is kept, and only whole
    /// sentence readings compete (CoveringMatches). A template element can be filled by a word of its
    /// class or by any match already recorded at that word whose template is of its class (Walks), so
    /// a wrong local reading ("in" as a bare noun phrase) no longer hides the word's other classes.
    /// Matches are only added, so repeating until nothing changes gives the same set whatever order
    /// they are found in. When nothing covers the sentence, sentence templates are also matched as its
    /// clauses (between words that join clauses), unless lookForClauses is false. The matches are
    /// recorded on the sentence's words (RecognitionAgents: each is a link from its first word to its
    /// template, ending at its last word).
    /// </summary>
    public List<Thought> GetTemplates(Thought sentenceThought, bool lookForClauses = true)
    {
        var templates = new List<Thought>(); // Diagnostic summary only, assembled from the UKS below.
        if (patternRoot is null || vlu is null)
            return templates;
        if (sentenceThought.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement first) return templates;
        guessedWords.Clear();
        if (sentenceStage is null) return templates;

        // Stage 2 (RECOGNITION.md): every template walked from every word until nothing new is found; a
        // sentence template reads the whole sentence, or, if nothing does, a clause of it (the stage's
        // passes); a lone unknown word is guessed last.
        // First the sentence's language, from its words: only that language's templates are tried.
        sentenceLanguage = OnlyLanguageOf(sentenceThought);
        Dictionary<SeqElement, Thought> read = [];
        AsRecord(() =>
        {
            theUKS.Recognize(sentenceStage, first, WalkRulesOf(), lookForClauses);
            read = ValuesRead(first);
        });
        // A guess about a word is knowledge, undone with the reading; what was read is the input's record.
        if (classifyUnknownWords) ClassifyUnknownWords(first);
        AsRecord(() => ResolveReadings(first, read));
        if (classifyUnknownWords) RefineNounClasses(first);

        for (SeqElement? start = first; start is not null; start = start.NXT)
            foreach (Thought match in MatchesAt(start))
                if (!templates.Contains(TemplateOf(match))) templates.Add(TemplateOf(match));
        return templates;
    }

    /// <summary>
    /// The templates whose matches cover a sentence word, in the order recorded (from the first word on): the
    /// report's word attachments.
    /// </summary>
    public List<Thought> TemplatesCovering(SeqElement word)
    {
        var templates = new List<Thought>();
        SeqElement? first = word.FRST ?? word;
        for (SeqElement? start = first; start is not null; start = start.NXT)
        {
            foreach (Thought match in MatchesAt(start))
            {
                Thought template = TemplateOf(match);
                if (IsOrCovers(match, word) && !templates.Contains(template)) templates.Add(template);
            }
            if (ReferenceEquals(start, word)) break;
        }
        return templates;
    }

    // One element of a walk: a template element filled by the words First..Last, either one word
    // (Child null) or the recorded match Child, a smaller phrase starting at First.
    private sealed record Step(SeqElement Element, SeqElement First, SeqElement Last, Thought? Child, Thought? Template = null);

    /// <summary>
    /// The ways a template can be walked from a sentence word, most preferred first: the engine's walk
    /// (RecognitionAgents.Walks; at each element the word itself if the element takes it, then each
    /// recorded match starting there that fills it, longest first, readings of the same words best
    /// first; a phrase also fills its head's class, headRole), with what is still the interpreter's to
    /// decide (walkRules: Accepts, Preferred). A walk ends where the template does; it never passes bound, if given.
    /// usable, if given, says which recorded matches may fill an element. Recognition and meaning walk
    /// the same way.
    /// </summary>
    private IEnumerable<List<Step>> Walks(Thought template, SeqElement start, SeqElement? bound, Func<Thought, bool>? usable) =>
        sentenceStage is null ? [] : theUKS.Walks(sentenceStage, template, start, bound, usable, WalkRulesOf()).Select(steps => steps.Select(step => new Step(step.Element, step.First, step.Last, step.Match, template)).ToList());

    private RecognitionAgents.WalkRules? walkRules;

    private RecognitionAgents.WalkRules WalkRulesOf() => walkRules ??= new RecognitionAgents.WalkRules
    {
        Accepts = Accepts,
        Prefer = ordered => Preferred(ordered),
        // A template kept for saying only (saysOnly: what nested templates now read) is not walked, nor one of another
        // language than the sentence's (OnlyLanguageOf).
        Reads = template => (sentenceLanguage is null || LanguageOf(template) is not Thought language ||
            ReferenceEquals(language, sentenceLanguage)) && !template.HasProperty("saysOnly"),
        // A match's meaning is bound when it is recognized (design review D6).
        Bind = BindAtRecord,
        // A template that fits every word but means nothing doesn't settle a sentence ("This afternoon, Fido went to the
        // yard" as a topic, "this afternoon", with no gap to fill): its clauses are still looked for.
        Settles = match => match.LinksTo.Any(link => link.LinkType == means),
    };

    /// <summary>
    /// What the interpreter still checks when a template element takes a sentence word (the engine has
    /// found the value it takes, guessing only into open classes, with the inflection it requires): a word
    /// whose inflection adds meaning (past, ongoing) only where the template uses the element's meaning
    /// ("Fido was a dog" must not be the present is-a), unless it lends it to a verb ("did go") or the element is a
    /// literal word, which lends its inflection to the meaning ("kicked the bucket": was.dies); a singular
    /// common noun not where a determiner is lacking (MayStandBare), unless a sentence nothing reads is read
    /// again with that rule relaxed (SoftFailure: "Fido is in yard").
    /// </summary>
    private bool Accepts(Thought template, SeqElement element, SeqElement input, Thought value) =>
        (AddedMeaning(InflectionOf(input, value)) is null || IsMeansOperand(template, element.VLU) || LendsInflection(input) ||
            !element.VLU.HasProperty(isWildcard)) &&
        (MayStandBare(template, element.VLU, value, ReferenceEquals(InflectionOf(input, value), plural)) || relaxDeterminers && StoodBare(value));

    // A singular common noun let stand without a determiner while the rule is relaxed: if the reading that takes it
    // is understood, the noun is learned to stand bare (SoftFailure: LearnBareNouns).
    private bool StoodBare(Thought noun)
    {
        stoodBare.Add(noun);
        return true;
    }

    /// <summary>
    /// Whether a recorded match can fill an element of a class: its template is of that class, or the
    /// template stands for its head (the element with headRole) and the head is. "is not" (a
    /// negatedAuxiliary headed by "is") fills a copula's place; "does chase" an action verb's, "has
    /// gone" a motion verb's: one phrase for every class its head can have (the sentence stage's
    /// headedBy: RecognitionAgents.FillsClass).
    /// </summary>
    private bool FitsClass(Thought match, Thought wordClass) =>
        sentenceStage is not null && theUKS.FillsClass(sentenceStage, match, wordClass, WalkRulesOf());

    // Whether a template element takes a sentence word itself (RecognitionAgents.Takes: one of its values
    // fits the element, with the inflection the element requires; a guess fits only open classes, and a new
    // noun's plural only a noun's place: StageValues).
    private bool TakesWord(Thought expected, SeqElement input, Thought? template = null) =>
        sentenceStage is not null && theUKS.Takes(sentenceStage, expected, input, template);

    // The inflection a sentence word is read with in one of its values: the word's own (inflectedAs) belongs
    // to its first value; what else it could be carries its own on the link to it ("horses": w:horse +
    // plural, or a word of its own).
    private Thought? InflectionOf(SeqElement word, Thought value) => sentenceStage is null ? InflectionOf(word) :
        theUKS.ModifierOf(sentenceStage, word, value);

    // What a sentence word can be: its word, then what else it could be, strongest first ('s: the possessive
    // marker, then is, then has; the word stage, RECOGNITION.md).
    private IEnumerable<Thought> ValuesOf(SeqElement word) => sentenceStage is null ? [word.VLU] : theUKS.ValuesOf(sentenceStage, word);

    // The value a template element reads in a sentence word: the first the element takes (a literal: that
    // word; a wildcard: a word of one of its classes, or a guess), else the word itself.
    // In a template (given), only a value of its language (or a shared one) is taken.
    private Thought ValueFor(SeqElement word, Thought expected, Thought? template = null) =>
        (sentenceStage is null ? null : theUKS.ValueTaken(sentenceStage, expected, word, template)) ?? word.VLU;

    private Thought ValueFor(Step step) => ValueFor(step.First, step.Element.VLU, step.Template);

    /// <summary>
    /// A template that lacksDeterminer (a noun phrase with no article: "dogs", "brown dogs") takes a
    /// noun only if it may stand bare: a plural, or a noun that doesn't need a determiner (a name, a
    /// mass noun, a learned noun). "Fido is green" can't mean "Fido is a green", so a singular common
    /// noun ("Fido is dog") is not read, or said, there. BasicWords: commonNoun needsDeterminer,
    /// massNoun standsBare. Recognition and generation both ask.
    /// </summary>
    private bool MayStandBare(Thought template, Thought element, Thought baseWord, bool isPlural) =>
        isPlural || !template.HasProperty("lacksDeterminer") ||
        !ElementClasses(element).Any(wordClass => ReferenceEquals(wordClass, noun) || wordClass.HasAncestor(noun)) ||
        !baseWord.HasProperty("needsDeterminer") || baseWord.HasProperty("standsBare");

    /// <summary>
    /// An unknown word joins the class of the wildcard it fills in the reading that wins, not in every
    /// reading ("the hungry" alone would make hungry a noun in "the hungry dog ate dinner"): the
    /// strongest matches covering the whole sentence (all of them if equally strong), else, from the
    /// first word, the longest matches at each word and the word after them. Inner matches count
    /// through the walk that reads them. Recognition itself lets an unknown word fill any word class.
    /// </summary>
    private void ClassifyUnknownWords(SeqElement first)
    {
        var classified = new HashSet<Thought>();
        foreach (Step step in StepsRead(first))
        {
            Thought word = ValueFor(step);
            if (!word.HasAncestor(unknownWordType) || !step.Element.VLU.HasProperty(isWildcard)) continue;
            foreach (Thought type in step.Element.VLU.Parents.Where(parent => parent.HasAncestor(wordType)))
                word.AddLink(isA!, type);
            classified.Add(word);
        }
        foreach (Thought word in classified)
            if (word.Parents.Any(parent => parent != unknownWordType && parent.HasAncestor(wordType)))
            {
                word.RemoveParent(unknownWordType!);
                word.RemoveParent(wordRoot!);
                guessedWords.Add(word);
                if (theUKS.Labeled("verb") is Thought verb && word.HasAncestor(verb)) LearnVerb(word);
            }
    }

    // What each sentence word was read as by the reading of the whole sentence ClassifyUnknownWords goes by
    // (ValueFor: of the word's values, the one its place takes); nothing if no reading covers the sentence.
    private Dictionary<SeqElement, Thought> ValuesRead(SeqElement first)
    {
        var read = new Dictionary<SeqElement, Thought>();
        foreach (Step step in StepsRead(first, wholeOnly: true))
            read.TryAdd(step.First, ValueFor(step));
        return read;
    }

    // The word steps of the readings ClassifyUnknownWords goes by: the whole-sentence matches that guess no
    // more than another, the strongest; else the longest match at each word from the left. Inner matches
    // count through the walk that reads them.
    private IEnumerable<Step> StepsRead(SeqElement first, bool wholeOnly = false)
    {
        SeqElement end = first;
        while (end.NXT is SeqElement next) end = next;
        var readings = new List<Thought>();
        List<Thought> covering = MatchesAt(first).Where(match => ReferenceEquals(EndOf(match), end)).ToList();
        // A reading that guesses more than another loses to it (GuessesMoreThanAnother): "where does
        // ?? live", learned, keeps "live" from becoming a motion verb. Then the strongest.
        covering = covering.Where(match => !GuessesMoreThanAnother(match, covering)).ToList();
        if (covering.Count > 0)
            readings.AddRange(covering.Where(match => TemplateOf(match).Weight == covering.Max(other => TemplateOf(other).Weight)));
        else if (!wholeOnly)
            for (SeqElement? start = first; start is not null;)
            {
                List<Thought> here = MatchesAt(start).ToList();
                if (here.Count == 0) { start = start.NXT; continue; }
                SeqElement longest = here.Select(EndOf).Aggregate((a, b) => Follows(b, a) ? b : a);
                readings.AddRange(here.Where(match => ReferenceEquals(EndOf(match), longest)));
                start = longest.NXT;
            }
        var pending = new Stack<Thought>(readings);
        var visited = new HashSet<Thought>();
        while (pending.Count > 0)
        {
            Thought match = pending.Pop();
            if (!visited.Add(match) || MatchStart(match) is not SeqElement start) continue;
            List<Step>? walk = Walks(TemplateOf(match), start, EndOf(match), child => !ReferenceEquals(child, match))
                .FirstOrDefault(steps => ReferenceEquals(steps[^1].Last, EndOf(match)));
            foreach (Step step in walk ?? [])
                if (step.Child is not null) pending.Push(step.Child);
                else yield return step;
        }
    }

    /// <summary>
    /// A noun learned from a sentence is only a noun, so no article can be said with it ("the horses").
    /// How a sentence uses it tells which kind it is, by the grammar's own data read the other way: the
    /// word before it (modifiers skipped) precedesWord a kind of noun ("a barn": countNoun; "the barn":
    /// commonNoun), or its inflection impliesClass one ("horses": countNoun). A class is only ever made
    /// more specific (noun → commonNoun → countNoun), never changed to another.
    /// </summary>
    private void RefineNounClasses(SeqElement first)
    {
        if (noun is null || precedesWord is null) return;
        Thought? before = null;  // the previous word that is not a modifier
        for (SeqElement? element = first; element is not null; element = element.NXT)
        {
            Thought word = element.VLU;
            IEnumerable<Thought> evidence = (before?.AncestorsWithSelf() ?? [])
                .SelectMany(ancestor => ancestor.LinksTo.Where(link => link.LinkType == precedesWord).Select(link => link.To));
            if (InflectionOf(element) is Thought inflection)
                evidence = evidence.Concat(inflection.LinksTo.Where(link => link.LinkType?.Label == "impliesClass").Select(link => link.To));
            foreach (Thought kind in evidence.Where(kind => kind is not null && kind.HasAncestor(noun)).Distinct().ToList())
                foreach (Thought general in word.Parents.Where(parent => !ReferenceEquals(parent, kind) &&
                    parent.HasAncestor(noun) && kind.HasAncestor(parent)).ToList())
                {
                    word.AddParent(kind);
                    word.RemoveParent(general);
                }
            if (!IsModifier(word)) before = word;
        }
    }

    // The sentence word a match starts at.
    private static SeqElement? MatchStart(Thought match) => RecognitionAgents.StartOf(match);

    // A template that can be part of a sentence: a statement clause, or a yes/no question clause
    // ("Is Fido green" in "Is Fido green if Fido is outside?"). Its meaning is one relationship.
    private bool IsClause(Thought template) => template.HasAncestor(clause) || template.HasAncestor(theUKS.Labeled("questionClause"));

    // Resolve each match separately (RecordMatch): it carries its MEANS results.
    public List<Thought> GetMeanings(Thought sentenceThought)
    {
        var meanings = new List<Thought>();
        if (means is null || isWildcard is null || fills is null) return meanings;
        if (sentenceThought.GetTargetOfFirstLinkOfType("hasWords") is not SeqElement first) return meanings;

        bool added;
        do
        {
            added = false;
            for (SeqElement? start = first; start is not null; start = start.NXT)
                foreach (Thought match in MatchesAt(start).ToList())
                {
                    Thought template = TemplateOf(match);
                    SeqElement last = EndOf(match);
                    if (template.GetTargetOfFirstLinkOfType(hasWords) is null) continue;
                    // The walk recognition bound it with (recorded on the sentence): bound again now that the
                    // words are settled (a guess classified, the readings resolved), and inner meanings with them.
                    List<Step>? walk = RecordedWalk(match);
                    if (walk is null) continue;
                    if (BindMatch(match, walk, meanings))
                    {
                        added = true;
                        LateMeaningChanges++;
                        var words = new List<string>();
                        for (SeqElement? word = first; word is not null; word = word.NXT) words.Add(word.VLU.Label);
                        LateMeaningDetails.Add($"{template.Label} {start.VLU.Label}..{last.VLU.Label} | {string.Join(" ", words)}");
                    }
                }
        } while (added);

        return meanings;
    }

    /// <summary>
    /// A diagnostic (design review phase 4): how often GetMeanings still changed a match's meanings after
    /// recognition bound them (BindAtRecord). Zero means binding at recognition is enough.
    /// </summary>
    public static int LateMeaningChanges;
    public static List<string> LateMeaningDetails = [];

    /// <summary>
    /// Binds a match's meaning when recognition records it (the engine's WalkRules.Bind), from the walk the
    /// recognition walk would take first among those the search found whose inner matches have meanings.
    /// </summary>
    private void BindAtRecord(Thought match, IReadOnlyList<IReadOnlyList<RecognitionAgents.WalkStep>> walks)
    {
        Thought template = TemplateOf(match);
        SeqElement last = EndOf(match);
        List<Step>? best = null, first = null;
        foreach (var walk in walks)
        {
            var steps = new List<Step>();
            bool usable = true, own = false;
            foreach (RecognitionAgents.WalkStep step in walk)
            {
                if (step.Match is Thought child && ReferenceEquals(child, match)) own = true;
                else if (step.Match is Thought inner && !HasUsableMeaning(inner)) usable = false;
                steps.Add(new Step(step.Element, step.First, step.Last, step.Match, template));
            }
            if (own) continue;
            if (first is null || ComesFirst(steps, first, match, last, usableOnly: false)) first = steps;
            if (usable && (best is null || ComesFirst(steps, best, match, last, usableOnly: true))) best = steps;
        }
        // Its head: what fills its head element (headRole) in the first walk, whatever has meanings (the engine's Head).
        if (first is not null) RecordHead(match, first);
        if (best is null) return;
        // Found again with the walk it was bound with: nothing to do.
        if (RecordedWalk(match) is List<Step> recorded && SameWalk(recorded, best) && match.LinksTo.Any(link => link.LinkType == means)) return;
        BindMatch(match, best, []);
    }

    // The walk a match was bound with, from its recorded fillers (RecognitionAgents.FillersOf), if any.
    private List<Step>? RecordedWalk(Thought match)
    {
        var fillers = RecognitionAgents.FillersOf(match);
        if (fillers.Count == 0) return null;
        Thought template = TemplateOf(match);
        var walk = new List<Step>();
        foreach (var (element, filler) in fillers)
        {
            if (filler is SeqElement word) walk.Add(new Step(element, word, word, null, template));
            else if (MatchStart(filler) is SeqElement first) walk.Add(new Step(element, first, EndOf(filler), filler, template));
        }
        return walk;
    }

    private static bool SameWalk(List<Step> one, List<Step> other)
    {
        if (one.Count != other.Count) return false;
        foreach (var (a, b) in one.Zip(other))
            if (!ReferenceEquals(a.Element, b.Element) || !ReferenceEquals(a.Child, b.Child) || !ReferenceEquals(a.First, b.First)) return false;
        return true;
    }

    // A match's head (hasHead): what fills its head element in a walk, if its template has one.
    private void RecordHead(Thought match, List<Step> walk)
    {
        if (theUKS.Labeled("headRole") is not Thought headRole) return;
        foreach (Step step in walk)
        {
            if (!step.Element.VLU.HasAncestor(headRole)) continue;
            Thought filler = step.Child ?? step.First;
            Thought hasHead = theUKS.GetOrAddThought("hasHead")!;
            foreach (Link old in match.LinksTo.Where(link => link.LinkType == hasHead && link.To != filler).ToList()) match.RemoveLink(old);
            match.AddLink(hasHead, filler);
            return;
        }
    }

    // Whether one walk comes before another in the recognition walk's order: at the first step where they differ,
    // the word itself before a match, then the matches in the order the walk tries them (WalkOrder); usableOnly:
    // among matches that have meanings.
    private bool ComesFirst(List<Step> one, List<Step> other, Thought match, SeqElement last, bool usableOnly)
    {
        foreach (var (a, b) in one.Zip(other))
        {
            if (ReferenceEquals(a.Child, b.Child) && ReferenceEquals(a.First, b.First) && ReferenceEquals(a.Last, b.Last)) continue;
            if (a.Child is null) return true;
            if (b.Child is null) return false;
            foreach (Thought rival in WalkOrder(a, match, last, usableOnly))
            {
                if (ReferenceEquals(rival, a.Child)) return true;
                if (ReferenceEquals(rival, b.Child)) return false;
            }
            return false;
        }
        return false;
    }

    // The matches the recognition walk tries for a step's element at its first word, in order: those with a meaning
    // that fill the element's class, not past the match's end, longest first, then Preferred.
    private IEnumerable<Thought> WalkOrder(Step step, Thought match, SeqElement last, bool usableOnly)
    {
        var classes = ElementClasses(step.Element.VLU).ToList();
        var candidates = new List<Thought>();
        foreach (Thought rival in MatchesAt(step.First))
        {
            if (ReferenceEquals(rival, match) || usableOnly && !HasUsableMeaning(rival)) continue;
            SeqElement end = EndOf(rival);
            if (!ReferenceEquals(end, last) && !Follows(last, end)) continue;
            if (sentenceStage is not null && !SameLanguage(rival, TemplateOf(match))) continue;
            bool fits = false;
            foreach (Thought wordClass in classes)
                if (FitsClass(rival, wordClass)) fits = true;
            if (fits) candidates.Add(rival);
        }
        var longestFirst = candidates.OrderBy(rival => EndOf(rival), Comparer<SeqElement>.Create((x, y) =>
            ReferenceEquals(x, y) ? 0 : Follows(x, y) ? -1 : 1));
        return Preferred(longestFirst);
    }

    // Whether an inner match may be read in a template: neither in a language, or both in the same one.
    private bool SameLanguage(Thought inner, Thought template)
    {
        Thought? innerLanguage = theUKS.ContextOf(sentenceStage!, TemplateOf(inner));
        Thought? templateLanguage = theUKS.ContextOf(sentenceStage!, template);
        return innerLanguage is null || templateLanguage is null || ReferenceEquals(innerLanguage, templateLanguage);
    }

    /// <summary>
    /// Binds a match's meanings from a walk of its template: records the walk (each word, or inner match, fills a
    /// template element, tagged inMatch the match: its inner matches are its part of the match tree credit flows
    /// down), substitutes what fills each role or class wildcard in each MEANS pattern, and replaces meanings an
    /// earlier binding made from an inner reading the walk no longer takes. Meanings added are added to meanings;
    /// returns whether the match's meanings changed.
    /// </summary>
    private bool BindMatch(Thought match, List<Step> walk, List<Thought> meanings)
    {
        bool added = false;
        Thought template = TemplateOf(match);
        SeqElement start = MatchStart(match)!;
        SeqElement last = EndOf(match);
        if (template.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement pattern) return false;
        RecognitionAgents.RecordWalk(match, walk.Select(step => new RecognitionAgents.WalkStep(step.Element, step.First, step.Last, step.Child)));

        // Substitute the meaning bound to each role or class wildcard in each MEANS pattern.
        var bound = new List<Thought>();
        List<Thought> lent = Lent(walk);
        bool isSentence = template.Parents.Contains(templateRoot!);
        foreach (Link definition in template.LinksTo.Where(link => link.LinkType == means))
            foreach (Thought meaning in BindPattern(definition.To, pattern, start, last, match)
                .SelectMany(value => FillOpenRoles(value, pattern, start, last, match)))
            {
                // A sentence means no relationship with a hole in it ("Fido chases.").
                if (isSentence && HasOpenRole(meaning)) continue;
                Thought? resolved = meaning;
                // What the words add (a tense lent, "not", "should") modifies the relationship. A
                // timeless one takes no tense: "Phil was a painter" can't say what Phil is (is-a),
                // so it is not read as is-a at all ("The land was big" is then an attribute).
                if (resolved is Link timeless && lent.Any(addition => addition.HasProperty("isHistorical")) && IsTimeless(timeless.LinkType))
                    continue;
                // Nor a relationship to what its type can't reach (excludesTarget: a place receives nothing, so "came to the
                // yard" is where it came, not to whom).
                if (resolved is Link reaching && ReachesExcluded(reaching)) continue;
                if (resolved is Link modified && lent.Count > 0 && !IsReferentDescriptor(modified))
                    resolved = WithLent(modified, lent);
                // A question asks about the relationship its words supply (the outer one). So does a template
                // whose source is a question ("Was Fido in the yard yesterday?": a question placed at a time;
                // "Is Fido green if Fido is outside?": a question's result on a condition).
                if (resolved is Link relationship && (template.HasProperty(asksQuestion) ||
                    relationship.From is Link asked && IsQuery(asked) && !IsQuery(relationship) && TakesAQuestion(pattern) && !HoldsPossible(pattern)))
                    resolved = AsQuery(relationship.LinkType) is Thought query ? new Link(relationship.From, query, relationship.To) : null;
                if (resolved is not null) bound.Add(resolved);
            }
        // A phrase describing its referent means that referent, not facts about its class.
        if (template.HasProperty("describesReferent")) bound = DescribedReferent(bound, match, pattern, start, last);
        // "This afternoon, Fido and Rover" is no list: a time is listed only with times.
        if (template.HasProperty("distributes") && MixesKinds(bound)) return false;
        // What an earlier round bound from an inner reading this one no longer takes is replaced, not
        // kept beside it: a better inner reading may get its meaning a round later ("chased the cat
        // to the yard": the recipient reading first, then the destination, which fits better).
        if (bound.Count > 0)
            foreach (Link stale in match.LinksTo.Where(link => link.LinkType == means && link.To is Thought old &&
                !bound.Any(meaning => SameMeaning(meaning, old))).ToList())
            {
                match.RemoveLink(stale);
                meanings.RemoveAll(meaning => ReferenceEquals(meaning, stale.To));
                added = true;
            }
        foreach (Thought resolved in bound)
        {
            int count = match.LinksTo.Count;
            Link? result = match.AddLink(means, resolved);
            if (match.LinksTo.Count > count) added = true;
            if (result?.To is Thought meaning && !meanings.Any(existing => existing == meaning))
                meanings.Add(meaning);
        }
        return added;
    }

    // Whether some conjuncts, but not all, are of a class that isListedApart (BasicWords: timePoint).
    private static bool MixesKinds(List<Thought> conjuncts)
    {
        foreach (Thought conjunct in conjuncts)
        {
            if (conjunct is Link) continue;
            foreach (Thought kind in conjunct.AncestorsWithSelf())
            {
                if (!HasOwnProperty(kind, kind.Store.Labeled("isListedApart")!)) continue;
                foreach (Thought other in conjuncts)
                    if (!other.HasAncestor(kind)) return true;
            }
        }
        return false;
    }

    // A relationship with what the words of its template add. What is attached to an event (its place, recipient, time or
    // manner) has no tense of its own: "Did Fido hand the ball to the cat?" is about a past handing,
    // [[fido->was.hands->ball]->recipient->cat].
    private Link WithLent(Link relationship, List<Thought> lent)
    {
        if (relationship.From is Link happened && IsNestedWrite(happened))
            return new Link(WithLent(happened, lent), relationship.LinkType, relationship.To);
        return Modified(relationship.LinkType, lent) is Thought type ? new Link(relationship.From, type, relationship.To) : relationship;
    }

    // Whether two meanings are the same: the same Thought, or relationships of the same parts.
    private static bool SameMeaning(Thought a, Thought b) =>
        ReferenceEquals(a, b) || a is Link x && b is Link y && ReferenceEquals(x.LinkType, y.LinkType) &&
        (x.From is null ? y.From is null : y.From is not null && SameMeaning(x.From, y.From)) &&
        (x.To is null ? y.To is null : y.To is not null && SameMeaning(x.To, y.To));

    /// <summary>
    /// The meanings that fill a template element in a match, starting at a sentence word that fills
    /// it: the word's own meaning, as modified by the inflection it was read with ("chased":
    /// was.chases.!), or the meaning of the smaller phrase covering the same words. A phrase supplies
    /// what it names (a noun, a described referent); a clause supplies its statement. A phrase that
    /// distributes ("the cat and the dog", "small and black") supplies each of its conjuncts, and the
    /// relationship is meant of each (BindPattern).
    /// </summary>
    private List<Thought> FilledValues(SeqElement word, SeqElement element, Thought match)
    {
        SeqElement end = word;
        while (end.NXT is SeqElement next && Fills(next, element, match)) end = next;
        if (ReferenceEquals(end, word) && (element.VLU.HasProperty(isWildcard) ? TakesWord(element.VLU, word, TemplateOf(match)) : ValuesOf(word).Contains(element.VLU)))
        {
            Thought value = ValueFor(word, element.VLU, TemplateOf(match));
            // In a verb's place a kernel verb means its relationship (VerbMeaning: "wanted" is was.wants.!).
            Thought? own = ElementClasses(element.VLU).Any(wordClass => wordClass.HasAncestor("verb"))
                ? VerbMeaning(value, make: true) : value.LinksTo.FirstOrDefault(link => link.LinkType == means)?.To;
            return WithInflection(own, InflectionOf(word, value)) is Thought meaning ? [meaning] : [];
        }
        var classes = ElementClasses(element.VLU).ToList();
        Thought? child = Preferred(MatchesAt(word).Where(child => !ReferenceEquals(child, match) && ReferenceEquals(EndOf(child), end) &&
            classes.Any(a => FitsClass(child, a)) && HasUsableMeaning(child))).FirstOrDefault();
        if (child is null) return [];
        // A predicate or complement supplies every relationship it means ("is small and black": two).
        if (TemplateOf(child).HasProperty("meansRelationship"))
            return child.LinksTo.Where(link => link.LinkType == means && link.To is Link && !IsReferentDescriptor(link.To)).Select(link => link.To).ToList();
        Thought usable = UsableMeaning(child)!;
        // A clause supplies every statement it means ("In the yard, Fido and Rover chased the cat": two chases, each placed).
        if (IsClause(TemplateOf(child)) && !IsIntroduction(usable))
        {
            var statements = new List<Thought>();
            foreach (Link link in child.LinksTo)
                if (link.LinkType == means && link.To is Link statement && !IsReferentDescriptor(statement)) statements.Add(statement);
            return statements;
        }
        if (!TemplateOf(child).HasProperty("distributes")) return [usable];
        return child.LinksTo.Where(link => link.LinkType == means && (link.To is not Link || IsReferentDescriptor(link.To))).Select(link => link.To).ToList();
    }

    // A recorded match's meaning as a phrase supplies it: a clause its statement, a predicate or complement
    // its relationship (its subject still open), a phrase what it names.
    private Thought? UsableMeaning(Thought match)
    {
        bool isClause = IsClause(TemplateOf(match)) || TemplateOf(match).HasProperty("meansRelationship");
        // A clause supplies its statement, or the new thing it introduces ("there was a girl": IsIntroduction).
        return match.LinksTo.FirstOrDefault(link => link.LinkType == means &&
            (isClause && IsIntroduction(link.To) || (link.To is not Link || IsReferentDescriptor(link.To)) != isClause))?.To;
    }

    private bool HasUsableMeaning(Thought match) => UsableMeaning(match) is not null;

    /// <summary>
    /// Readings of the same words, best first: those whose relationships meet what their types
    /// expect of their targets (Fit), then the stronger template (weight). Otherwise the order is
    /// kept (stable). The whole sentence's readings (CoveringMatches), the inner reading a larger
    /// one is built from (Fillers, FilledValue) all compete this way. A reading has a Fit only once
    /// it has meanings (GetMeanings), so during recognition only weight counts.
    /// </summary>
    private IEnumerable<Thought> Preferred(IEnumerable<Thought> readings)
    {
        Thought? expectsTarget = theUKS.Labeled("expectsTarget");
        // A reading that guesses more than a rival of the same words loses to it, as whole sentences do
        // (CoveringMatches): "Dogs are anaimals" read with the close word animals beats anaimals guessed an
        // adjective, now that one clause match holds both inner readings.
        List<Thought> rivals = readings.ToList();
        if (rivals.Count < 2) return rivals;
        // Then the more specific: a reading that reads more of the words as literal words, where a rival reads them
        // through wildcards ("kicked the bucket" as one phrase, not kicks + the bucket: LiteralsLessThanAnother).
        if (readings is IOrderedEnumerable<Thought> ordered)
            return ordered.ThenBy(reading => GuessesMoreThanAnother(reading, rivals)).ThenBy(reading => LiteralsLessThanAnother(reading, rivals))
                .ThenByDescending(reading => Fit(reading, expectsTarget)).ThenByDescending(reading => TemplateOf(reading).Weight);
        return rivals.OrderBy(reading => GuessesMoreThanAnother(reading, rivals)).ThenBy(reading => LiteralsLessThanAnother(reading, rivals))
            .ThenByDescending(reading => Fit(reading, expectsTarget)).ThenByDescending(reading => TemplateOf(reading).Weight);
    }

    /// <summary>
    /// How well a reading's meanings agree with what is known: each relationship (nested ones too)
    /// whose type, or a type it inherits from, expectsTarget a class (BasicWords: located expects a
    /// location) counts +1 if its target is of that class and -1 if not; likewise expectsSource. "Fido is outside" as
    /// located.! scores 1 (outside is a location); as the attribute is.! it scores 0.
    /// </summary>
    private int Fit(Thought reading, Thought? expectsTarget) =>
        expectsTarget is null ? 0 : MeaningsOf(reading).Sum(meaning => Fit(meaning as Link, expectsTarget));

    private int Fit(Link? relationship, Thought expectsTarget)
    {
        if (relationship is null) return 0;
        if (IsReferentDescriptor(relationship)) return AttachmentFit(relationship);
        int fit = Fit(relationship.From as Link, expectsTarget) + Fit(relationship.To as Link, expectsTarget);
        if (Expected(relationship.LinkType, "expectsSource") is Thought source && relationship.From is Thought from and not Link)
            fit += IsOfClass(from, source) ? 1 : -1;
        Thought? expected = relationship.LinkType?.AncestorsWithSelf()
            .Select(type => type.GetTargetOfFirstLinkOfType(expectsTarget)).FirstOrDefault(target => target is not null);
        if (expected is null || relationship.To is null || relationship.To is Link) return fit;
        return fit + (IsOfClass(relationship.To, expected) ? 1 : -1);
    }

    /// <summary>
    /// A described thing whose description is a prepositional phrase ("the cat with the collar", "the cat in the kitchen")
    /// rivals a reading in which the phrase is said of the event ("chased the cat with the stick"): +1 for each such
    /// description the store knows things of its class to have (cats have collars), -1 for each it doesn't, so the event
    /// reading is taken unless what is known says otherwise. Other descriptions ("the black cat") count 0.
    /// </summary>
    private int AttachmentFit(Link descriptor)
    {
        Thought? prepositional = theUKS.Labeled("prepositionRelationship"), located = theUKS.Labeled("located");
        Thought? head = descriptor.From;
        while (IsReferentDescriptor(head)) head = ((Link)head!).From;
        int fit = 0;
        for (Thought? layer = descriptor; IsReferentDescriptor(layer); layer = ((Link)layer!).From)
        {
            if (((Link)layer!).To is not Link { LinkType: Thought type } description || head is null) continue;
            Thought core = CoreType(type);
            bool phrase = prepositional is not null && core.HasAncestor(prepositional) || located is not null && core.HasAncestor(located) ||
                theUKS.Labeled("with") is Thought with && ReferenceEquals(with.GetTargetOfFirstLinkOfType("describesAs"), core);
            if (!phrase) continue;
            Thought? target = description.To;
            while (IsReferentDescriptor(target)) target = ((Link)target!).From;
            fit += KnownFit(head, [new Link(head, core, target)], head) == 2 ? 1 : -1;
        }
        return fit;
    }

    /// <summary>
    /// Whether some relationship of a reading, at any depth, has a source or target its type doesn't expect
    /// ("Fido was to a dog": located at a dog, not a location). Unlike Fit, a part that fits doesn't make up
    /// for one that doesn't, and a described referent counts as its class ("to her mom's favorite").
    /// </summary>
    private bool ContradictsExpectations(Thought reading) => MeaningsOf(reading).OfType<Link>().Any(Contradicts);

    // A relationship, or one nested in it, to a thing of a class its type excludes (excludesTarget).
    private bool ReachesExcluded(Link relationship)
    {
        if (IsReferentDescriptor(relationship)) return false;
        if (relationship.From is Link from && ReachesExcluded(from)) return true;
        Thought? target = relationship.To;
        while (target is Link descriptor && IsReferentDescriptor(descriptor)) target = descriptor.From;
        if (target is Link nested) return ReachesExcluded(nested);
        return target is not null && Expected(relationship.LinkType, "excludesTarget") is Thought excluded && IsOfClass(target, excluded);
    }

    private bool Contradicts(Link relationship)
    {
        if (IsReferentDescriptor(relationship)) return false;
        if (relationship.From is Link from && Contradicts(from) || relationship.To is Link to && !IsReferentDescriptor(to) && Contradicts(to))
            return true;
        if (Expected(relationship.LinkType, "expectsSource") is Thought source && Operand(relationship.From) is Thought subject && !IsOfClass(subject, source))
            return true;
        return Expected(relationship.LinkType, "expectsTarget") is Thought target && Operand(relationship.To) is Thought value && !IsOfClass(value, target);

        // A Thought operand, or the head a describing phrase describes; a nested relationship is checked on its own.
        // (a descriptor's head may itself be a descriptor: "a small brown dog").
        Thought? Operand(Thought? operand) => operand is Link link ? (IsReferentDescriptor(link) ? Operand(link.From) : null) : operand;
    }

    /// <summary>
    /// Whether a reading guesses: puts a word whose class is unknown into a class wildcard, itself or
    /// through an inner reading. A reading of known words (a learned "where does ?? live", with "live"
    /// a word of its own) beats one that guesses ("live" as the motion verb of "where did Fido go"),
    /// whatever their weights: what the sentence was taught to mean beats a guess.
    /// </summary>
    private bool Guesses(Thought match) => GuessedWords(match).Count > 0;

    // The sentence words a reading guesses the class of (Guesses).
    private HashSet<SeqElement> GuessedWords(Thought match) => WordsRead(match).Guessed;

    // The sentence words a reading reads as literal words of a template or phrase, at any depth (LiteralsLessThanAnother).
    private HashSet<SeqElement> LiteralWords(Thought match) => WordsRead(match).Literal;

    // How a reading reads its words: those it guesses the class of, and those a template names literally. Two readings
    // of the same words can each read the other inside them (a phrase standing for a word of its head's class): a
    // reading already being asked about reads nothing more inside itself, which ends the circle.
    private (HashSet<SeqElement> Guessed, HashSet<SeqElement> Literal) WordsRead(Thought match)
    {
        // Remembered until a match is added anywhere (matches are only added, so their number tells).
        int matches = RecognitionAgents.MatchVersion;
        if (matches != wordsReadKnownAt) { wordsReadKnown.Clear(); wordsReadKnownAt = matches; }
        if (wordsReadKnown.TryGetValue(match, out var known)) return known;
        (HashSet<SeqElement> Guessed, HashSet<SeqElement> Literal) read = ([], []);
        if (MatchStart(match) is not SeqElement start || !askingWordsRead.Add(match)) return read;
        try
        {
            List<Step>? walk = Walks(TemplateOf(match), start, EndOf(match), child => !ReferenceEquals(child, match) && !askingWordsRead.Contains(child))
                .FirstOrDefault(steps => ReferenceEquals(steps[^1].Last, EndOf(match)));
            foreach (Step step in walk ?? [])
                if (step.Child is not null)
                {
                    var inner = WordsRead(step.Child);
                    read.Guessed.UnionWith(inner.Guessed);
                    read.Literal.UnionWith(inner.Literal);
                }
                else if (!step.Element.VLU.HasProperty(isWildcard)) read.Literal.Add(step.First);
                else if (ValueFor(step).HasAncestor(unknownWordType)) read.Guessed.Add(step.First);
        }
        finally { askingWordsRead.Remove(match); }
        // A result cut short by the circle is not remembered: asked from outside it, it may be more. An inner reading
        // reads only words within the outer one's, so only a reading of the same words can have cut this one short.
        bool cutShort = false;
        foreach (Thought asking in askingWordsRead)
            if (ReferenceEquals(MatchStart(asking), start) && ReferenceEquals(EndOf(asking), EndOf(match))) cutShort = true;
        if (!cutShort) wordsReadKnown[match] = read;
        return read;
    }

    /// <summary>
    /// Whether a rival is more specific: it reads as literal words every word this reading does, and more (set
    /// inclusion, no counting). A fixed phrase ("in front of", "kicked the bucket") beats reading its words through
    /// wildcards one by one; a template naming a word ("there was") beats one taking it as any word of a class.
    /// </summary>
    private bool LiteralsLessThanAnother(Thought reading, IEnumerable<Thought> rivals)
    {
        HashSet<SeqElement> literal = LiteralWords(reading);
        return rivals.Any(rival => !ReferenceEquals(rival, reading) && literal.IsProperSubsetOf(LiteralWords(rival)));
    }

    private readonly Dictionary<Thought, (HashSet<SeqElement> Guessed, HashSet<SeqElement> Literal)> wordsReadKnown = new(ReferenceEqualityComparer.Instance);
    private int wordsReadKnownAt = -1;

    // The readings WordsRead is asking about now, outermost first.
    private readonly HashSet<Thought> askingWordsRead = new(ReferenceEqualityComparer.Instance);

    /// <summary>
    /// Whether a reading guesses more than one of its rivals: the rival guesses only some of the words
    /// it guesses. "Rover wants a bone" read by a learned template with "wants" as its own word
    /// guesses rover and bone; read as an action, "wants" too, so the action loses.
    /// </summary>
    private bool GuessesMoreThanAnother(Thought reading, IEnumerable<Thought> rivals)
    {
        HashSet<SeqElement> guessed = GuessedWords(reading);
        return guessed.Count > 0 && rivals.Any(rival => !ReferenceEquals(rival, reading) && GuessedWords(rival).IsProperSubsetOf(guessed));
    }

    // Sentence words, later first (for longest-first orderings).
    private static readonly IComparer<SeqElement> LaterFirst = Comparer<SeqElement>.Create((a, b) =>
        ReferenceEquals(a, b) ? 0 : Follows(a, b) ? -1 : 1);

    // Whether a sentence word comes after another, found by following NXT from the earlier one.
    private static bool Follows(SeqElement later, SeqElement earlier)
    {
        for (SeqElement? element = earlier.NXT; element is not null; element = element.NXT)
            if (ReferenceEquals(element, later)) return true;
        return false;
    }

    /// <summary>
    /// Resolves a MEANS pattern: an operand by reference (Bind), and a relationship pattern part by
    /// part, including a relationship nested as an operand ([[subject->verb->object]->located.!->place]).
    /// An operand filled by conjoined phrases gives one relationship per conjunct ("Fido chased the
    /// cat and the dog": two chases).
    /// </summary>
    /// <returns>The resolved meanings; none if any operand cannot be resolved.</returns>
    private List<Thought> BindPattern(Thought? operand, SeqElement pattern, SeqElement start, SeqElement last, Thought match)
    {
        if (operand is not Link relationship) return Bind(operand, pattern, start, last, match);
        // What the type expects is the bound type's: a type said by a word ("the plural of": w:plural means hasPlural.!)
        // expects what that type does.
        var resolved = new List<Thought>();
        foreach (Thought? type in BindPattern(relationship.LinkType, pattern, start, last, match).DefaultIfEmpty(null).ToList())
        {
            if (type is null && relationship.LinkType is not null) continue;
            Thought? said = type ?? relationship.LinkType;
            List<Thought> froms = BindOperand(relationship.From, Expected(said, "expectsSource") ?? Expected(relationship.LinkType, "expectsSource"), pattern, start, last, match);
            // A relationship with no target ("Fido can read") binds as one with none.
            List<Thought?> tos = relationship.To is null ? [null] :
                BindOperand(relationship.To, Expected(said, "expectsTarget") ?? Expected(relationship.LinkType, "expectsTarget"), pattern, start, last, match).Cast<Thought?>().ToList();
            resolved.AddRange(from source in froms from target in tos select (Thought)new Link(source, type, target));
        }
        return resolved;
    }

    // What a relationship type, or a type it inherits from, expects of its source or target (BasicWords:
    // located expectsTarget location; an inflection link expects words), if anything.
    private Thought? Expected(Thought? type, string expectation) => theUKS.Labeled(expectation) is not Thought link ? null :
        type?.AncestorsWithSelf().Select(ancestor => ancestor.GetTargetOfFirstLinkOfType(link)).FirstOrDefault(expected => expected is not null);

    /// <summary>
    /// Use or mention: a word normally stands for what it means, but where the relationship expects a
    /// word ("The plural of mouse is mice": hasPlural relates words) and what the word means isn't one,
    /// the word itself is the operand (Mentioned). Only the type decides; the template says nothing.
    /// </summary>
    private List<Thought> BindOperand(Thought? operand, Thought? expected, SeqElement pattern, SeqElement start, SeqElement last, Thought match)
    {
        List<Thought> values = BindPattern(operand, pattern, start, last, match);
        if (expected is null || operand is Link || values.Any(value => IsOfClass(value, expected))) return values;
        List<Thought> words = Mentioned(operand, pattern, start, last, match);
        return words.Count > 0 && words.All(word => IsOfClass(word, expected)) ? words : values;
    }

    // A form the rules make (never stored, no parents) is a word form.
    private bool IsOfClass(Thought value, Thought wordClass) =>
        ruleForms.ContainsKey(value) ? wordForm?.HasAncestor(wordClass) == true : value.HasAncestor(wordClass);

    /// <summary>
    /// The word filling an operand's element in this match, as it was said: the base word, or for an
    /// inflected one ("mice" read as mouse + plural) its form, stored or made by the rules. None if
    /// the element is filled by a phrase of several words.
    /// </summary>
    private List<Thought> Mentioned(Thought? operand, SeqElement pattern, SeqElement start, SeqElement last, Thought match)
    {
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
        {
            if (!ReferenceEquals(operand, element.VLU)) continue;
            for (SeqElement? word = start; word is not null && word != last.NXT; word = word.NXT)
            {
                if (!Fills(word, element, match)) continue;
                if (word.NXT is SeqElement next && Fills(next, element, match)) return [];
                if (InflectionOf(word) is not Thought inflection) return [word.VLU];
                Thought? form = FormsOf(word.VLU, inflection).FirstOrDefault();
                return form is null ? [] : [form];
            }
            return [];
        }
        return [];
    }

    /// <summary>
    /// What the words of a match add to the relationship it means: the tense an auxiliary lends
    /// (lendsInflection: "did", "was" where the copula supplies nothing itself) and what a word
    /// modifies it by (modifiesRelationship: "not", "no", "should"), from its own words and from inner
    /// phrases that mean no relationship themselves ("is not" filling the copula, "no dogs" the
    /// subject). An inner clause, or a described referent, keeps its own. Tense first, negation last.
    /// </summary>
    private List<Thought> Lent(List<Step> walk)
    {
        var lent = new List<Thought>();
        Collect(walk);
        Thought? negation = theUKS.Labeled("not");
        return lent.Distinct().OrderBy(addition => ReferenceEquals(addition, negation)).ToList();

        void Collect(List<Step> steps)
        {
            foreach (Step step in steps)
            {
                if (step.Child is Thought child)
                {
                    if (UsableMeaning(child) is Link) continue;
                    // A fixed phrase may modify the relationship itself, as a word does ("is about to": will).
                    if (TemplateOf(child).GetTargetOfFirstLinkOfType("modifiesRelationship") is Thought phraseModifier) lent.Add(phraseModifier);
                    // The walk the inner match was bound with (recorded when it was recognized).
                    if (RecordedWalk(child) is List<Step> innerWalk)
                    {
                        Collect(innerWalk);
                    }
                    continue;
                }
                // An auxiliary lends its tense ("did go"), and so does a literal word: a phrase's words lend theirs to what it
                // means ("kicked the bucket": was.dies.!).
                if ((LendsInflection(step.First) || !step.Element.VLU.HasProperty(isWildcard)) &&
                    AddedMeaning(InflectionOf(step.First)) is Thought tense) lent.Add(tense);
                // A word whose class lendsMeaning (a number) adds what it means: "has 4 legs" is has.4. Only in a
                // class's place: a word the template names ("is one of the") is how it says its relationship.
                Thought value = ValueFor(step);
                if (value.HasProperty("lendsMeaning") && step.Element.VLU.HasProperty(isWildcard) &&
                    value.GetTargetOfFirstLinkOfType(means) is Thought meant) lent.Add(meant);
                // The word's own modifier, else that of the class it fills here: "no" modifies as a
                // negativeDeterminer, not where it is read as an adjective.
                if ((value.GetTargetOfFirstLinkOfType("modifiesRelationship") ??
                    ElementClasses(step.Element.VLU).Where(wordClass => value.HasAncestor(wordClass))
                        .SelectMany(wordClass => wordClass.AncestorsWithSelf())
                        .Select(ancestor => ancestor.GetTargetOfFirstLinkOfType("modifiesRelationship"))
                        .FirstOrDefault(modifier => modifier is not null)) is Thought modifier) lent.Add(modifier);
            }
        }
    }

    // A relationship type (or one it is composed from: is-a.not.!) that holds now or not at all (isTimeless).
    private bool IsTimeless(Thought? type) =>
        type is not null && (theUKS.GetPlainLinkType(type) ?? type).AncestorsWithSelf().Any(ancestor => ancestor.HasProperty("isTimeless"));

    // A relationship type with the additions it doesn't have yet, composed as dotted labels like any
    // modified type (Composed): is.! + was + not = was.is.not.!; located.? + was = was.located.?.
    private Thought? Modified(Thought? type, List<Thought> additions)
    {
        foreach (Thought addition in additions)
        {
            if (type is null || type.HasAncestor(addition)) continue;
            string mood = type.HasProperty(setRelationship) ? "!" : type.HasProperty("isPossible") ? "?" : "";
            if (mood == "" || theUKS.GetPlainLinkType(type) is not Thought plain) continue;
            type = Composed(plain, addition, mood);
        }
        return type;
    }

    /// <summary>
    /// The query form of a relationship type, for a template that asksQuestion: is.! becomes is.?,
    /// chases.ongoing.! becomes chases.ongoing.?. A query type is returned unchanged.
    /// </summary>
    private Thought? AsQuery(Thought? type)
    {
        if (type is null || type.HasProperty("isPossible")) return type;
        Thought relationship = type.HasProperty(setRelationship) ? theUKS.GetPlainLinkType(type) ?? type : type;
        return theUKS.GetOrAddThought(relationship.Label + ".?");
    }

    /// <summary>
    /// Resolves one MEANS operand by reference. An operand that is the value of one of this
    /// template's elements (a role or class wildcard) is replaced by the meaning of the sentence
    /// word bound to that element through FILLS in this match. The bare ?? is an open query variable
    /// and any other non-wildcard operand is used as written. A role or class wildcard that names no
    /// element of this template cannot be resolved; it must never reach Execute as written.
    /// </summary>
    private List<Thought> Bind(Thought? operand, SeqElement pattern, SeqElement start, SeqElement last, Thought match)
    {
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
        {
            if (!ReferenceEquals(operand, element.VLU)) continue;
            for (SeqElement? word = start; word is not null && word != last.NXT; word = word.NXT)
                if (Fills(word, element, match))
                    // A verb in its plain form takes the tense an auxiliary lends it: "did ... go" is was.goes.
                    // A word in the asked role names the class of the answer: "What color": ??.color.
                    // A question word (its class asksForValue) is the query variable: "Who is outside?".
                    return FilledValues(word, element, match).Select(value => WithSubjectFrom(value, element, pattern, start, last, match)).Select(value =>
                        element.VLU.HasProperty("introducesReferent") ? Introduced(value, IsPluralIn(element, start, last, match)) :
                        element.VLU.HasProperty("seeksReferent") ? Sought(value) :
                        element.VLU.HasProperty("unasserted") ? Unasserted(value) :
                        element.VLU.HasProperty("heldPossible") ? (ReportAsserts(pattern, start, last, match) ? value : Possible(value)) :
                        element.VLU.HasProperty("describesAsKind") ? AsKind(value) :
                        element.VLU.HasAncestor("askedRole") ? theUKS.GetOrAddThought($"??.{value.Label}")! :
                        ElementClasses(element.VLU).Any(wordClass => wordClass.HasProperty("asksForValue")) ? theUKS.Labeled("??")! :
                        value.HasProperty(setRelationship) && AddedMeaning(InflectionOf(word)) is null
                            ? WithInflection(value, LentInflection(start, last, match))! : value).ToList();
            return [];
        }
        // A bare role naming no element here stays open, for the template this one fills (FillOpenRoles).
        if (IsOpenRole(operand)) return [operand!];
        if (operand is null || operand.HasProperty(isWildcard) && !ReferenceEquals(operand, theUKS.Labeled("??")))
            return [];
        return [operand];
    }

    /// <summary>
    /// An event whose subject is another element's ("I persuaded Rover to sit", "I made Fido sit": Rover sits, Fido
    /// sits): the element's role takesSubjectFrom another role (Templates.txt), and the open subject of what fills it
    /// is what fills the element carrying that role. Otherwise the open subject stays open, for the clause's subject
    /// ("Fido promised Rover to behave": Fido behaves).
    /// </summary>
    private Thought WithSubjectFrom(Thought value, SeqElement element, SeqElement pattern, SeqElement start, SeqElement last, Thought match)
    {
        if (theUKS.Labeled("subjectRole") is not Thought subjectRole || !HasOpenRole(value)) return value;
        Thought? source = null;
        foreach (Thought role in element.VLU.Parents)
            if (role.GetTargetOfFirstLinkOfType("takesSubjectFrom") is Thought from) source = from;
        if (source is null) return value;
        for (SeqElement? other = pattern; other is not null; other = other.NXT)
            if (!ReferenceEquals(other, element) && other.VLU.HasAncestor(source) && Bind(other.VLU, pattern, start, last, match) is { Count: > 0 } subjects)
                return Substituted(value, subjectRole, subjects[0]);  // Pronouns.cs
        return value;
    }

    // A described referent read as the kind it describes ("Fido, my brown dog, ...": Fido is a brown dog), whatever its words.
    private Thought AsKind(Thought value)
    {
        if (!IsReferentDescriptor(value) || theUKS.Labeled("kindDescribedAs") is not Thought kind) return value;
        Link layer = (Link)value;
        return new Link(layer.From is null ? null : AsKind(layer.From), kind, layer.To);
    }

    /// <summary>
    /// What is reported ("Jim said that Fido is green"): each write in it becomes a possibility, [fido->is.?->green], so
    /// it is held, never stated, unless the verb's relationship assertsComplement ("knows"), when it is stated as it is.
    /// </summary>
    private Thought Possible(Thought value) =>
        value is not Link link || IsReferentDescriptor(link) ? value :
            new Link(link.From is null ? null : Possible(link.From),
                link.LinkType?.HasProperty(setRelationship) == true ? AsQuery(link.LinkType) ?? link.LinkType : link.LinkType,
                link.To is null ? null : Possible(link.To));

    // Whether a template has an element a question can fill (clauseOrQuestion, questionClause): only then is a relationship
    // from a question a question ("Was Fido in the yard yesterday?"), not one passed up from a report ("Rover said ...").
    private bool TakesAQuestion(SeqElement pattern)
    {
        Thought? questionClause = theUKS.Labeled("questionClause");
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
            foreach (Thought wordClass in ElementClasses(element.VLU))
                if (questionClause is not null && questionClause.HasAncestor(wordClass) || wordClass.HasAncestor(questionClause)) return true;
        return false;
    }

    // Whether a template holds what one of its elements says as a possibility (a report: heldPossible), which is no question.
    private static bool HoldsPossible(SeqElement pattern)
    {
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
            if (element.VLU.HasProperty("heldPossible")) return true;
        return false;
    }

    // Whether a report states what it reports: its verb's relationship assertsComplement ("knows").
    private bool ReportAsserts(SeqElement pattern, SeqElement start, SeqElement last, Thought match)
    {
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
        {
            if (!ElementClasses(element.VLU).Any(wordClass => wordClass.HasAncestor("reportingVerb"))) continue;
            for (SeqElement? word = start; word is not null && word != last.NXT; word = word.NXT)
                if (Fills(word, element, match))
                    return FilledValues(word, element, match).Any(relationship => CoreType(relationship).HasProperty("assertsComplement"));
        }
        return false;
    }

    /// <summary>
    /// A bare role (a templateRole, whose status staysOpen) in a meaning is a place left open: a predicate's
    /// subject, [subjectRole->is.!->brown]. Roles composed into an element (??.nounPhrase.subjectRole) are
    /// the elements themselves, never open.
    /// </summary>
    private bool IsOpenRole(Thought? operand) =>
        operand is not null and not Link && operand.HasProperty("staysOpen") && !operand.Parents.Contains(theUKS.Labeled("??")!);

    private bool HasOpenRole(Thought? meaning) =>
        meaning is Link link ? HasOpenRole(link.From) || HasOpenRole(link.LinkType) || HasOpenRole(link.To) : IsOpenRole(meaning);

    /// <summary>
    /// Fills the open roles of a meaning from this template, by reference: the element carrying the same
    /// role supplies its value ("Fido is brown": the clause's ??.nounPhrase.subjectRole fills the
    /// predicate's subjectRole). A role no element here carries stays open for the next template up. An
    /// element filled by conjoined phrases gives one relationship per conjunct.
    /// </summary>
    private List<Thought> FillOpenRoles(Thought meaning, SeqElement pattern, SeqElement start, SeqElement last, Thought match)
    {
        if (!HasOpenRole(meaning)) return [meaning];
        if (meaning is Link link)
        {
            List<Thought?> froms = link.From is null ? [null] : FillOpenRoles(link.From, pattern, start, last, match).Cast<Thought?>().ToList();
            List<Thought?> types = link.LinkType is null ? [null] : FillOpenRoles(link.LinkType, pattern, start, last, match).Cast<Thought?>().ToList();
            List<Thought?> tos = link.To is null ? [null] : FillOpenRoles(link.To, pattern, start, last, match).Cast<Thought?>().ToList();
            return (from source in froms from type in types from target in tos select (Thought)new Link(source, type, target)).ToList();
        }
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
            if (!ReferenceEquals(element.VLU, meaning) && element.VLU.HasAncestor(meaning) &&
                Bind(element.VLU, pattern, start, last, match) is { Count: > 0 } values)
                return values;
        return [meaning];
    }

    private static bool LendsInflection(SeqElement word) => word.VLU.HasProperty("lendsInflection");

    // The inflection an auxiliary in this match lends its verb ("did": past), if any.
    private Thought? LentInflection(SeqElement start, SeqElement last, Thought match)
    {
        for (SeqElement? word = start; word is not null && word != last.NXT; word = word.NXT)
            if (LendsInflection(word) && InflectionOf(word) is Thought inflection && CoversOutsideClauses(match, word))
                return inflection;
        return null;
    }

    // Whether a match covers a word other than inside a clause or relationship of its own, which keeps what its words lend:
    // in "Fido is hungry because Fido didn't eat" the "did" is the inner clause's, not the subordinator's.
    private bool CoversOutsideClauses(Thought match, SeqElement word)
    {
        foreach (var entry in RecognitionAgents.FillersOf(match))
        {
            if (ReferenceEquals(entry.Filler, word)) return true;
            if (!IsOrCovers(entry.Filler, word)) continue;
            Thought inner = TemplateOf(entry.Filler);
            if (IsClause(inner) || inner.HasProperty("meansRelationship")) continue;
            return true;
        }
        return false;
    }

    #region Matches

    // A match is recorded on the sentence (RecognitionAgents): the link [[first word → startsMatch → template]
    // → endsAt → last word]; its meanings are attached to it. Matches of one template over different words
    // stay distinct, so a template can take an earlier match of itself as an element, and the engine's loop
    // (RecognitionAgents.Recognize, which records them) can pile "(A and B) and C" on "A and B". The walk it
    // was read with: each word or inner match fills a template element (fills), tagged inMatch the match.

    // The matches that start at a sentence word.
    private static IEnumerable<Thought> MatchesAt(SeqElement word) => RecognitionAgents.MatchesAt(word);

    private static Thought TemplateOf(Thought match) => RecognitionAgents.TemplateOf(match)!;

    private static SeqElement EndOf(Thought match) => RecognitionAgents.EndOf(match)!;

    // Whether a word fills a template element in a given match: the element's filler in the match's recorded
    // walk is the word, or an inner match covering it (a word can fill elements of the same template in an
    // inner and an outer match).
    private static bool Fills(SeqElement word, SeqElement element, Thought match) =>
        RecognitionAgents.FillersOf(match).Any(entry => ReferenceEquals(entry.Element, element) && IsOrCovers(entry.Filler, word));

    // Whether a word is read in a match's recorded walk, itself or inside an inner match.
    private static bool Covers(Thought match, SeqElement word) =>
        RecognitionAgents.FillersOf(match).Any(entry => IsOrCovers(entry.Filler, word));

    // A filler is the word, or a match from a word at or before it to one at or after it.
    private static bool IsOrCovers(Thought filler, SeqElement word)
    {
        if (ReferenceEquals(filler, word)) return true;
        if (!RecognitionAgents.IsMatch(filler) || MatchStart(filler) is not SeqElement start || EndOf(filler) is not SeqElement end) return false;
        bool startsBefore = ReferenceEquals(start, word) || Follows(word, start);
        bool endsAfter = ReferenceEquals(end, word) || Follows(end, word);
        return startsBefore && endsAfter;
    }

    #endregion
}
