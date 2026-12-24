#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

// Teaching: a sentence that was not understood, said another way in sentences that are, becomes a
// new template. The explanation's meanings are lined up with the sentence by reference: each Thought
// they mention is the meaning of a word or phrase of the sentence, which becomes an element with a
// new role. The template is captured weak and plastic, and competes like any other (Learning).
public sealed partial class ModuleInterpret
{
    private string NotUnderstood => Reply("askToRephraseState");

    // One stretch of a sentence that means one Thought: a recognized phrase ("the cat") or a word. A phrase that
    // distributes ("Spot and Kenny") means each of its conjuncts (Conjuncts), and stands for any of them.
    private sealed record Unit(SeqElement First, SeqElement Last, Thought Class, Thought? Meaning, Thought? Word,
        IReadOnlyList<Thought>? Conjuncts = null);

    // Why the last explanation was not taken, for the Added box, which never reads its input as new.
    private string? explanationProblem;

    /// <summary>
    /// Takes an input as the explanation of a sentence that was not understood. It is one only if
    /// each of its sentences is an understood statement and it shares something with the sentence;
    /// otherwise nothing changes and false is returned, so the input is read as new.
    /// </summary>
    /// <returns>True if the input was taken as the explanation (learned from, or found not to fit).</returns>
    private bool TryToLearnFromExplanation(string unexplained, string explanation, bool rememberUnknownWords, out string report,
        bool asRelationships = false)
    {
        report = "";
        // The same words again, only punctuated differently, are a correction of the input, not an
        // explanation of it ("the cat chased fido the cat chased rover", then with a period).
        if (WordsOnly(explanation) == WordsOnly(unexplained)) return false;
        // "what is yogurt", explained as "what is a yogurt": the same words with only an article put in say that the
        // noun after it may stand bare, a fact about the word (it is a massNoun too), not a sentence shape to learn.
        if (!asRelationships && BareNounsExplained(unexplained, explanation) is { Count: > 0 } nouns)
        {
            string read = Interpret(unexplained, rememberUnknownWords);
            report = $"Learned to stand without a determiner (now a massNoun): {string.Join(", ", nouns.Select(noun => noun.Label))}\n\n" + read;
            return true;
        }
        bool taken = false;
        string said = "";
        theUKS.TryChange($"{unexplained} (explained as: {explanation})", () =>
        {
            taken = LearnFromExplanation(unexplained, explanation, rememberUnknownWords, asRelationships, out said, out bool keep);
            return keep;
        });
        report = said;
        return taken;
    }

    // The body of TryToLearnFromExplanation; keep is true if something was learned and stated.
    private bool LearnFromExplanation(string unexplained, string explanation, bool rememberUnknownWords, bool asRelationships,
        out string report, out bool keep)
    {
        report = "";
        keep = false;
        // A question is explained by questions (or relationships asking, ?? standing for what is
        // asked), a statement by statements.
        // A sentence typed with no closing punctuation ("is rover outside") is a question if its
        // explanation asks: a question in English, or relationships written with .?.
        string ending = unexplained.TrimEnd();
        bool asksQuestion = ending.EndsWith('?') || !ending.EndsWith('.') && !ending.EndsWith('!') &&
            (asRelationships ? explanation.Contains(".?") : explanation.TrimEnd().EndsWith('?'));
        // Neither punctuated ("where are the horses now", then "where are the horses"): what the explanation
        // means decides, a question if it asks.
        bool punctuated(string text) => text.TrimEnd().EndsWith('?') || text.TrimEnd().EndsWith('.') || text.TrimEnd().EndsWith('!');
        bool undecided = !asRelationships && !punctuated(unexplained) && !punctuated(explanation);
        try
        {
            // The explanation: one or more statements, each understood, or typed as relationships.
            var statements = new List<Link>();
            if (asRelationships)
            {
                statements = ParseRelationships(explanation, asksQuestion, out string? notParsed);
                if (notParsed is not null)
                {
                    pendingSentence = unexplained;
                    Answer = notParsed;
                    report = $"Explaining \"{unexplained}\" as \"{explanation}\"\n\nNot learned\n{notParsed}";
                    return true;
                }
            }
            else foreach (string part in SplitSentences(explanation))
            {
                if (Read(part, rememberUnknownWords) is not Thought covering) return false;
                List<Link> said = covering.LinksTo.Where(link => link.LinkType == means)
                    .Select(link => link.To).OfType<Link>().ToList();
                if (undecided && said.Count > 0)
                {
                    asksQuestion = said.All(IsQuery);
                    undecided = false;
                }
                if (said.Count == 0 || said.Any(statement => IsQuery(statement) != asksQuestion)) return false;
                statements.AddRange(said);
            }
            if (statements.Count == 0) return false;

            // The sentence it explains, read again for its words and phrases. Not for clauses: a clause
            // ("the cat chased fido" in "...and rover") would hide the phrases the explanation names.
            // Unknown words are left unclassified: the reading that wins once the template is learned
            // classifies them.
            classifyUnknownWords = false;
            Thought? sentence;
            try { sentence = ReadSentence(unexplained, rememberUnknownWords, lookForClauses: false); }
            finally { classifyUnknownWords = true; }
            if (sentence is null) return false;
            List<Unit> units = Units(sentence, statements);
            // An input that shares nothing with the sentence is not an explanation of it.
            if (!units.Any(unit => unit.Meaning is not null && statements.Any(statement => Mentions(statement, unit.Meaning))))
                return false;

            string header = $"Explaining \"{unexplained}\" as \"{explanation}\"";
            if (Align(units, statements, out Dictionary<Unit, string> elements, out bool aboutOther) is string problem)
            {
                // A sentence naming what the waiting one doesn't ("Fido found the ball" after "Fido found a
                // bone") is a sentence of its own; only relationships typed for it are surely an explanation.
                if (aboutOther && !asRelationships) return false;
                pendingSentence = unexplained;
                Answer = Reply("rephraseAfterProblemState", ("problemPart", problem));
                report = header + "\n\nNot learned\n" + problem;
                return true;
            }

            // A verb learned from the sentence that the explanation says with a relationship already known
            // ("Fido pursued the cat": "Fido chased the cat") is another verb for it: no template is needed.
            if (Synonym(units, elements, statements) is string synonym &&
                ReadSentence(unexplained, rememberUnknownWords) is Thought readAgain && Covering(readAgain) is Thought synonymMatch)
            {
                List<Link> stated = Execute(MeaningsOf(synonymMatch));
                keep = stated.Count > 0;
                if (keep) RecordReading(readAgain, TemplateOf(synonymMatch), stated);
                Answer = keep ? Reply("nowUnderstoodState") : Reply("stillNotReadState");
                report = header + "\n\nLearned\n" + synonym + "\n\nExecuted relationships\n" + string.Join("\n", stated);
                return true;
            }

            List<string> definition = DefineLearnedTemplate(units, elements, statements, out Thought template);

            // The new template now covers the sentence: read it again and state what it says.
            if (ReadSentence(unexplained, rememberUnknownWords) is not Thought reread ||
                Covering(reread) is not Thought match || TemplateOf(match) != template)
            {
                Answer = Reply("stillNotReadState");
                report = header + "\n\nLearned template (not kept)\n" + string.Join("\n", definition);
                return true;
            }
            string learned = header + "\n\nLearned template\n" + string.Join("\n", definition) +
                $"\n\nWeight {template.Weight:0.00} (plastic); each successful use strengthens it.";
            if (asksQuestion)
            {
                // The question is answered; the template is what is kept.
                List<Link> results = Execute(MeaningsOf(match).Where(IsQuery).ToList());
                keep = true;
                Answer = Reply("nowUnderstoodState") + " " + (results.Count == 0 ? Reply("notKnownState") :
                    string.Join("\n", results.Select(result => Answered(result, reread)).Distinct()));
                report = learned + "\n\nQuery results\n" + string.Join("\n", results);
                return true;
            }
            List<Link> executed = Execute(MeaningsOf(match));
            RecordSource(executed, template);
            keep = executed.Count > 0;
            if (keep) RecordReading(reread, template, executed);
            Answer = keep ? Reply("nowUnderstoodState") + StillLearningNote : Reply("stillNotReadState");
            report = learned + "\n\nExecuted relationships\n" + string.Join("\n", executed);
            return true;
        }
        catch (FormatException)
        {
            return false;
        }
    }

    // Input written as relationships rather than English: brackets or arrows.
    private static bool IsRelationshipText(string? text) =>
        text is not null && (text.TrimStart().StartsWith('[') || text.Contains("->") || text.Contains('→'));

    /// <summary>
    /// The answer to "Can you say it another way?" given as relationships ([cat->was.chases->fido])
    /// instead of sentences: they are the explanation's statements, taken as they are written.
    /// </summary>
    /// <returns>The report; the reply is in Answer.</returns>
    private string ExplainWithRelationships(string relationships, bool rememberUnknownWords)
    {
        string? unexplained = pendingSentence;
        if (unexplained is null && lastSentence is string last)
        {
            // The last sentence was understood, but not as these relationships say: they correct it.
            // If it stated something, that must be undone first (the shared undo history may hold
            // later changes from elsewhere, so it isn't undone from here).
            if (lastSentenceKept)
                return Answer = Reply("undoFirstState", ("sentencePart", last));
            unexplained = last;
        }
        if (unexplained is null)
            return Answer = Reply("nothingToExplainState");
        pendingSentence = null;
        lastSentence = null;
        if (TryToLearnFromExplanation(unexplained, relationships, rememberUnknownWords, out string report, asRelationships: true))
            return report;
        pendingSentence = unexplained;
        Answer = Reply("notMentionedState", ("sentencePart", unexplained));
        return "Not learned\n" + Answer;
    }

    /// <summary>
    /// Relationships typed as in a UKS text file, [from->type->to] (or →), several in one input, an
    /// operand possibly itself a relationship. Operands name Thoughts by label. A type is taken as
    /// stated (is-a becomes is-a.!, was.chases was.chases.!), as a sentence's meaning would be, or,
    /// explaining a question, as asked (located becomes located.?; ?? is what is asked).
    /// Nothing is written: these are only the statements an explanation makes.
    /// </summary>
    private List<Link> ParseRelationships(string text, bool asksQuestion, out string? problem)
    {
        problem = null;
        string source = text.Replace("→", "->");
        var statements = new List<Link>();
        for (int at = SkipSpaces(source, 0); at < source.Length; at = SkipSpaces(source, at))
        {
            if (source[at] != '[' || ParseOperand(source, asksQuestion ? ".?" : ".!", ref at, ref problem) is not Link statement)
            {
                problem ??= $"Expected a relationship like [fido->is-a->dog] at \"{source[at..]}\".";
                return new();
            }
            statements.Add(statement);
        }
        if (statements.Count == 0) problem = "Enter relationships like [fido->is-a->dog].";
        return statements;
    }

    // One operand at a position in the text: a nested [from->type->to], or the label of a known Thought.
    private Thought? ParseOperand(string source, string mood, ref int at, ref string? problem)
    {
        at = SkipSpaces(source, at);
        if (at < source.Length && source[at] == '[')
        {
            at++;
            Thought? from = ParseOperand(source, mood, ref at, ref problem);
            string? typeLabel = Expect(source, ref at, "->", ref problem) ? ReadLabel(source, ref at) : null;
            Thought? to = typeLabel is not null && Expect(source, ref at, "->", ref problem) ? ParseOperand(source, mood, ref at, ref problem) : null;
            if (from is null || string.IsNullOrEmpty(typeLabel) || to is null || !Expect(source, ref at, "]", ref problem)) return null;
            Thought type = typeLabel.EndsWith(".!") || typeLabel.EndsWith(".?")
                ? theUKS.GetOrAddThought(typeLabel) : theUKS.GetOrAddThought(typeLabel + mood);
            return new Link(from, type, to);
        }
        // A Thought not known yet ("rover", whose word the sentence would teach) is made; if it is not
        // in the sentence, lining up says so, and the transaction is undone.
        string label = ReadLabel(source, ref at);
        return label.Length == 0 ? null : theUKS.Labeled(label) ?? theUKS.GetOrAddThought(label);
    }

    private static string ReadLabel(string source, ref int at)
    {
        int start = at;
        while (at < source.Length && source[at] != '[' && source[at] != ']' &&
            !source.AsSpan(at).StartsWith("->")) at++;
        return source[start..at].Trim();
    }

    private static bool Expect(string source, ref int at, string token, ref string? problem)
    {
        at = SkipSpaces(source, at);
        if (source.AsSpan(at).StartsWith(token)) { at += token.Length; return true; }
        problem ??= $"Expected \"{token}\" at \"{source[at..]}\".";
        return false;
    }

    private static int SkipSpaces(string source, int at)
    {
        while (at < source.Length && char.IsWhiteSpace(source[at])) at++;
        return at;
    }

    // Sentences end with a period, question mark or exclamation mark.
    private static IEnumerable<string> SplitSentences(string text) =>
        Regex.Split(text ?? "", @"(?<=[.!?])\s+").Select(part => part.Trim()).Where(part => part.Length > 0);

    /// <summary>
    /// The nouns an explanation gives an article the unexplained sentence left out, if that is all it adds (the same
    /// words otherwise, in order): each, a singular common noun that needs a determiner, becomes a massNoun as well,
    /// outside the undo history (as soft failure learns it: LearnBareNouns). None if the explanation differs otherwise.
    /// </summary>
    private List<Thought> BareNounsExplained(string unexplained, string explanation)
    {
        string[] said = WordsOnly(unexplained).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        string[] meant = WordsOnly(explanation).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (meant.Length <= said.Length || theUKS.Labeled("article") is not Thought article || theUKS.Labeled("massNoun") is not Thought massNoun)
            return [];
        var nouns = new List<Thought>();
        int at = 0;
        for (int index = 0; index < meant.Length; index++)
        {
            if (at < said.Length && meant[index] == said[at]) { at++; continue; }
            if (theUKS.Labeled("w:" + meant[index])?.HasAncestor(article) != true || index + 1 >= meant.Length ||
                theUKS.Labeled("w:" + meant[index + 1]) is not Thought noun || !noun.HasProperty("needsDeterminer") || noun.HasProperty("standsBare"))
                return [];
            if (!nouns.Contains(noun)) nouns.Add(noun);
        }
        if (at < said.Length) return [];
        theUKS.ChangeOutsideUndo(() => { foreach (Thought noun in nouns) noun.AddParent(massNoun); });
        return nouns;
    }

    private static string WordsOnly(string text) =>
        string.Join(" ", Regex.Split((text ?? "").ToLowerInvariant(), @"[^\p{L}\p{N}']+").Where(word => word.Length > 0));

    // Reads a sentence (without executing it); the match of the template covering it, or null.
    private Thought? Read(string text, bool rememberUnknownWords) =>
        ReadSentence(text, rememberUnknownWords) is Thought sentence ? Covering(sentence) : null;

    private Thought? ReadSentence(string text, bool rememberUnknownWords, bool lookForClauses = true)
    {
        Thought? sentence = GetSequenceFromText(text, rememberUnknownWords);
        if (sentence is null) return null;
        GetTemplates(sentence, lookForClauses);
        GetMeanings(sentence);
        return sentence;
    }

    /// <summary>
    /// The stretches of a sentence, in order: each recognized phrase (its class is the phrase's class,
    /// such as nounPhrase, and its meaning the phrase's), and each word outside one (its word class,
    /// and its meaning as inflected: "chased" means was.chases.!). At each word the longest phrase
    /// is taken that guesses no unknown word's class, or that means something the explanation
    /// mentions ("Rover" as a noun phrase): an unknown word can be guessed into almost any phrase
    /// ("fears Fido" as a fido that is fears), and such a phrase would hide the words in it.
    /// </summary>
    private List<Unit> Units(Thought sentence, List<Link> statements)
    {
        var units = new List<Unit>();
        for (SeqElement? element = sentence.GetTargetOfFirstLinkOfType(hasWords) as SeqElement; element is not null;)
        {
            static Thought? MeaningOf(Thought match, Thought means) =>
                match.LinksTo.FirstOrDefault(link => link.LinkType == means && link.To is not Link)?.To;
            // A unit names something: a predicate, complement or prepositional phrase means a relationship.
            Thought? match = MatchesAt(element).Where(match => !TemplateOf(match).Parents.Contains(templateRoot) &&
                    !TemplateOf(match).HasProperty("meansRelationship"))
                .OrderBy(EndOf, LaterFirst).ThenByDescending(match => TemplateOf(match).Weight)
                .FirstOrDefault(match => !Guesses(match) ||
                    (MeaningOf(match, means!) is Thought meaning && statements.Any(statement => Mentions(statement, meaning))));
            SeqElement last = element;
            if (match is not null)
            {
                last = EndOf(match);
                Thought phrase = TemplateOf(match);
                Thought phraseClass = phrase.Parents.FirstOrDefault(parent => parent != templateRoot && parent.HasAncestor(patternRoot)) ?? phrase;
                List<Thought>? conjuncts = null;
                if (phrase.HasProperty("distributes"))
                {
                    conjuncts = new List<Thought>();
                    foreach (Link meaningLink in match.LinksTo)
                        if (meaningLink.LinkType == means && meaningLink.To is Thought conjunct && conjunct is not Link)
                            conjuncts.Add(conjunct);
                }
                units.Add(new Unit(element, last, phraseClass, MeaningOf(match, means!), null, conjuncts));
            }
            else
            {
                Thought word = element.VLU;
                Thought wordClass = word.Parents.FirstOrDefault(parent => parent.HasAncestor(wordType)) ?? word;
                units.Add(new Unit(element, last, wordClass,
                    WithInflection(word.GetTargetOfFirstLinkOfType(means), InflectionOf(element)), word));
            }
            element = last.NXT;
        }
        return units;
    }

    // Whether a statement mentions a Thought, as source, type or target, at any depth.
    private static bool Mentions(Thought? pattern, Thought thought) => pattern is Link relationship
        ? Mentions(relationship.From, thought) || Mentions(relationship.LinkType, thought) || Mentions(relationship.To, thought)
        : ReferenceEquals(pattern, thought);

    /// <summary>
    /// Lines the explanation up with the sentence. Each source or target the statements mention must
    /// be the meaning of exactly one stretch, which becomes a role element; a relationship type is
    /// one too if a stretch means it ("chased"), and otherwise is part of what the template says
    /// (is-a.!). A stretch nothing mentions stays a literal word, but only a function word (closed
    /// class): content the explanation leaves out means it does not explain the sentence, unless the
    /// explanation has a relationship type no stretch means: then a word left out may be what says it
    /// ("pursued" for chases, "live" for located), and stays in the template as written. The bare ??
    /// of a question is what is asked: it stays an open query variable.
    /// </summary>
    /// <returns>Why the explanation does not fit, or null.</returns>
    private string? Align(List<Unit> units, List<Link> statements, out Dictionary<Unit, string> elements, out bool aboutOther)
    {
        elements = new Dictionary<Unit, string>();
        var found = elements;
        bool other = false;
        string? Place(Thought? operand, bool isType)
        {
            if (operand is null) return null;
            if (operand is Link nested)
                return Place(nested.From, false) ?? Place(nested.LinkType, true) ?? Place(nested.To, false);
            if (ReferenceEquals(operand, theUKS.Labeled("??"))) return null;
            List<Unit> matching = units.Where(unit => MeansOperand(unit, operand)).ToList();
            if (matching.Count > 1) return Reply("unclearUnitState", ("wordPart", Text(matching[0])));
            if (matching.Count == 0 && !isType) other = true;
            if (matching.Count == 0)
                return isType ? null : $"Your explanation mentions {operand.Label}, which isn't in the sentence.";
            if (!found.ContainsKey(matching[0])) found[matching[0]] = RoleElement(matching[0].Class);
            return null;
        }
        aboutOther = false;
        foreach (Link statement in statements)
            if (Place(statement, false) is string problem)
            {
                aboutOther = other;
                explanationProblem = problem;
                return problem;
            }
        bool typeUnsaid = statements.SelectMany(TypesOf).Any(type => !units.Any(unit => MeansOperand(unit, type)));
        foreach (Unit unit in units.Where(unit => !found.ContainsKey(unit)))
            if (unit.Word is null || !(unit.Class.HasProperty(closedClass) || typeUnsaid))
                return $"Your explanation doesn't mention \"{Text(unit)}\".";
        return null;
    }

    // Whether a stretch means an operand of the explanation. A relationship type matches stated or
    // asked: "chased" (was.chases.!) says the type of "Who chased Fido?" (was.chases.?).
    private bool MeansOperand(Unit unit, Thought operand) =>
        ReferenceEquals(unit.Meaning, operand) || unit.Conjuncts is { } conjuncts && conjuncts.Contains(operand) || unit.Meaning is Thought meaning && IsMood(meaning) && IsMood(operand) &&
            theUKS.GetPlainLinkType(meaning) is Thought plain && ReferenceEquals(plain, theUKS.GetPlainLinkType(operand));

    private bool IsMood(Thought type) => type.HasProperty(setRelationship) || type.HasProperty("isPossible");

    // The relationship types a statement uses, at any depth.
    private static IEnumerable<Thought> TypesOf(Thought? pattern) => pattern is Link relationship
        ? TypesOf(relationship.From).Concat(TypesOf(relationship.To)).Append(relationship.LinkType).OfType<Thought>()
        : [];

    // A new role, and the template element of a class with that role: ??.nounPhrase.learnedRole3.
    private string RoleElement(Thought elementClass)
    {
        Thought role = theUKS.GetOrAddThought("learnedRole*", theUKS.Labeled("templateRole"));
        return $"??.{elementClass.Label}.{role.Label}";
    }

    private string Text(Unit unit)
    {
        var words = new List<string>();
        for (SeqElement? element = unit.First; element is not null; element = element.NXT)
        {
            words.Add(Spelling(element.VLU));
            if (ReferenceEquals(element, unit.Last)) break;
        }
        return string.Join(" ", words);
    }

    /// <summary>
    /// Induces the learned template (RecognitionAgents.Induce, phase 8): its words (role elements and
    /// literal words) and one MEANS per statement, the sentence's Thoughts replaced by their elements.
    /// Statements made together in one sentence are related (probably at the same time), so each is
    /// conjoinedWith the next. The template is marked learned, and captured weak. Returns its definition
    /// as text, for the report.
    /// </summary>
    private List<string> DefineLearnedTemplate(List<Unit> units, Dictionary<Unit, string> elements, List<Link> statements, out Thought template)
    {
        template = theUKS.GetOrAddThought("learnedTemplate*", templateRoot);
        string name = template.Label;
        Thought? Operand(Thought? operand)
        {
            if (operand is Link nested) return Pattern(nested);
            Unit? unit = operand is null ? null : units.FirstOrDefault(candidate => elements.ContainsKey(candidate) && MeansOperand(candidate, operand));
            return unit is not null ? theUKS.GetOrAddThought(elements[unit]) : operand;
        }
        Link Pattern(Link statement) => new(Operand(statement.From), Operand(statement.LinkType), Operand(statement.To));
        static string Text(Thought? operand) => operand is Link link ? $"[{Text(link.From)}->{Text(link.LinkType)}->{Text(link.To)}]" : operand?.Label ?? "";

        List<Thought> words = units.Select(unit => elements.TryGetValue(unit, out string? element) ? theUKS.GetOrAddThought(element)! : unit.Word!).ToList();
        // Statements that become the same pattern ("Spot is a dog", "Kenny is a dog", both said by "Spot and Kenny") are
        // one meaning: the conjoined phrase filling its role distributes it.
        var patterns = new List<Link>();
        var patternTexts = new HashSet<string>();
        foreach (Link statement in statements)
        {
            Link pattern = Pattern(statement);
            if (patternTexts.Add(Text(pattern))) patterns.Add(pattern);
        }
        List<Thought> meanings = patterns.Select(pattern => (Thought)pattern).ToList();
        Thought conjoined = theUKS.GetOrAddThought("conjoinedWith.!")!;
        meanings.AddRange(patterns.Zip(patterns.Skip(1)).Select(pair => (Thought)new Link(pair.First, conjoined, pair.Second)));
        theUKS.Induce(sentenceStage!, template, words, meanings, means);
        // A template taught in a language reads that language (the sentence it was taught with).
        if (currentLanguage is not null && inLanguage is not null) template.AddLink(inLanguage, currentLanguage);

        var definition = new List<string> { $"[{name}->hasWords->^" + string.Join(" ", words.Select(word => word.Label)) + "]" };
        definition.AddRange(meanings.Select(meaning => $"[{name}->means->{Text(meaning)}]"));

        template.AddLink(theUKS.GetOrAddThought("hasProperty", "LinkType"), theUKS.GetOrAddThought("isLearned", "Property"));
        // An unknown word kept as written is now known, as a word of this phrase: it isn't guessed again.
        Thought phraseWord = theUKS.GetOrAddThought("phraseWord", wordType);
        foreach (Unit unit in units.Where(unit => !elements.ContainsKey(unit) && unit.Word?.HasAncestor(unknownWordType) == true))
        {
            unit.Word!.AddParent(phraseWord);
            unit.Word.RemoveParent(unknownWordType!);
        }
        // So is a verb learned from the sentence that the explanation says with a relationship already known.
        foreach (Unit unit in units.Where(unit => !elements.ContainsKey(unit) && unit.Word is not null && LearnedRelationshipOf(unit.Word) is not null))
            RetireLearnedVerb(unit.Word!, statements);
        // A learned question asks (and generation doesn't say it).
        if (statements.Any(IsQuery)) template.AddLink(theUKS.GetOrAddThought("hasProperty", "LinkType"), asksQuestion!);
        // Another learned template saying the same with one other word of a class this one's shares: one for the class.
        if (GeneralizedTemplate(template) is string general) definition.Add(general);
        return definition;
    }

    /// <summary>
    /// A learned template and another that mean the same (their meanings alike, element for element) and differ in one
    /// literal word only, of a class both words are in ("are both dogs", "are all dogs": quantifier), give a template with
    /// that class's wildcard in its place, which reads any word of the class there ("are each dogs"). Learned and weak,
    /// as they are; they stay (specific beats general). Returns its definition, or null.
    /// </summary>
    private string? GeneralizedTemplate(Thought learned)
    {
        if (learned.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement first) return null;
        List<Thought> words = ElementValues(first);
        foreach (Thought other in templateRoot.Children.ToList())
        {
            if (ReferenceEquals(other, learned) || !other.HasProperty("isLearned") || other.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement otherFirst) continue;
            List<Thought> otherWords = ElementValues(otherFirst);
            if (otherWords.Count != words.Count) continue;
            int differs = -1;
            var roles = new Dictionary<Thought, Thought>(ReferenceEqualityComparer.Instance);
            bool alike = true;
            for (int i = 0; i < words.Count && alike; i++)
            {
                Thought mine = words[i], theirs = otherWords[i];
                bool mineWild = mine.HasProperty(isWildcard), theirsWild = theirs.HasProperty(isWildcard);
                if (mineWild && theirsWild && ElementClasses(mine).SequenceEqual(ElementClasses(theirs))) roles[theirs] = mine;
                else if (!mineWild && !theirsWild && ReferenceEquals(mine, theirs)) { }
                else if (!mineWild && !theirsWild && differs < 0) differs = i;
                else alike = false;
            }
            if (!alike || differs < 0 || SharedWordClass(words[differs], otherWords[differs]) is not Thought shared) continue;
            // The same meanings, the other's roles read as this one's.
            var mineMeanings = new HashSet<string>(learned.LinksTo.Where(link => link.LinkType == means).Select(link => PatternText(link.To, null)));
            var theirMeanings = new HashSet<string>(other.LinksTo.Where(link => link.LinkType == means).Select(link => PatternText(link.To, roles)));
            if (!mineMeanings.SetEquals(theirMeanings)) continue;
            Thought general = theUKS.GetOrAddThought("learnedTemplate*", templateRoot)!;
            var generalWords = new List<Thought>(words);
            generalWords[differs] = theUKS.GetOrAddThought("??." + shared.Label)!;
            List<Thought> meanings = learned.LinksTo.Where(link => link.LinkType == means).Select(link => link.To).OfType<Thought>().ToList();
            theUKS.Induce(sentenceStage!, general, generalWords, meanings, means);
            if (learned.GetTargetOfFirstLinkOfType(inLanguage!) is Thought language) general.AddLink(inLanguage!, language);
            general.AddLink(theUKS.GetOrAddThought("hasProperty", "LinkType"), theUKS.GetOrAddThought("isLearned", "Property"));
            if (learned.HasProperty(asksQuestion!)) general.AddLink(theUKS.GetOrAddThought("hasProperty", "LinkType"), asksQuestion!);
            return $"[{general.Label}->hasWords->^" + string.Join(" ", generalWords.Select(word => word.Label)) + $"] (from {other.Label} and {learned.Label})";
        }
        return null;
    }

    private static List<Thought> ElementValues(SeqElement first)
    {
        var values = new List<Thought>();
        for (SeqElement? element = first; element is not null; element = element.NXT) values.Add(element.VLU);
        return values;
    }

    // The most specific word class both words are in (not the root word classes).
    private Thought? SharedWordClass(Thought word, Thought other)
    {
        foreach (Thought wordClass in word.Parents)
        {
            if (!wordClass.HasAncestor(wordType) || ReferenceEquals(wordClass, wordType) || wordClass.Label is "phraseWord" or "unknownWordType") continue;
            if (other.HasAncestor(wordClass)) return wordClass;
        }
        return null;
    }

    // A meaning pattern as text, its role elements renamed by a map (another template's roles as this one's).
    private static string PatternText(Thought? pattern, Dictionary<Thought, Thought>? roles) => pattern is Link link
        ? $"[{PatternText(link.From, roles)}->{PatternText(link.LinkType, roles)}->{PatternText(link.To, roles)}]"
        : pattern is null ? "" : roles is not null && roles.TryGetValue(pattern, out Thought? renamed) ? renamed.Label : pattern.Label;
}
