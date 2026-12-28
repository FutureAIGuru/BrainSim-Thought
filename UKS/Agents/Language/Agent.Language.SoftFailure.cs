#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS.Helpers;

namespace UKS.Agents;

// Soft failure (SOFT_FAILURE.md): a sentence no template reads is read again with small edits, a word skipped
// or put in, as a misspelled word is read as a close one; a sentence that still isn't read is kept with what
// was read of it, so that a shape that repeats can be noticed; a new word in a verb's place is a verb, its
// forms made by the rules; an edit that keeps being needed is a plastic link that strengthens when needed
// again and fades otherwise.
public sealed partial class LanguageAgent
{
    private enum ReadOutcome { Other, NotRead, StatedNothing, Understood }

    // How the last InterpretOnce went, and what it read.
    private ReadOutcome lastOutcome;
    private bool lastWasQuery;
    private Thought? lastSentenceRead;
    private List<Thought> lastWordsRead = [];
    private FailureMaterial? failure;

    // While set, a singular common noun may stand without a determiner (an edit: "Fido is in yard").
    private bool relaxDeterminers;
    // The nouns a reading let stand without a determiner while the rule was relaxed (Accepts).
    private readonly HashSet<Thought> stoodBare = new(ReferenceEqualityComparer.Instance);

    // The most words a sentence may have to be read approximately (each edit is a reading of its own).
    private const int MaxApproximateWords = 10;

    // A word or class kept from a reading that is undone: the Thought if it outlives the undo, else its spelling.
    private sealed record Kept(Thought? Known, string Spelling);

    // What a sentence nothing read leaves for learning: its words, and its chunks (the longest phrases read
    // from the left, each word no phrase took as itself).
    private sealed record FailureMaterial(List<Kept> Words, List<Kept> Chunks, bool HasNewWord, bool LacksDeterminer);

    // One edit and the word it concerns (none for a relaxed rule).
    private sealed record Edit(string Kind, Thought? Word, string Spelling);

    private sealed record Variant(List<string> Tokens, List<Edit> Edits)
    {
        public bool Relaxed => Edits.Any(edit => edit.Kind == RelaxedRule);
        public string Text => string.Join(" ", Tokens).Replace(" ,", ",");
    }

    private const string ExtraWord = "extraWord", OmittedWord = "omittedWord", RelaxedRule = "relaxedRule";

    private List<Thought> SentenceWords(Thought sentenceThought) =>
        sentenceThought.GetTargetOfFirstLinkOfType(hasWords) is SeqElement first
            ? theUKS.EnumerateSequenceElements(first).Select(element => element.VLU).OfType<Thought>().ToList() : [];

    #region Approximate reading

    private bool tryingEdits;  // while ReadApproximately reads an edited sentence

    /// <summary>
    /// Reads a sentence no template reads as written, with the fewest edits that make it readable: a word that
    /// may be extra skipped ("Yes, Fido is green": a reply word, punctuation, a pronoun, or a word said twice),
    /// a word that may be left out put in ("Cat black": the copula, "to"), or a singular noun let stand without
    /// a determiner ("Fido is in yard"). At most two edits; edits learned before are tried first. Each edited
    /// sentence is read in a transaction of its own (undone unless it is understood), and the first that is
    /// understood, as a question exactly if the sentence ends with "?" (either, with no closing punctuation: "what is
    /// yogurt"), and guessing no new word's class, is taken,
    /// with a note saying how it was read.
    /// The system guesses rather than asks: wrong guesses fade (LearnEdits, ForgetLearnedEdits).
    /// </summary>
    private bool ReadApproximately(string sentence, FailureMaterial material, bool rememberUnknownWords, out string report, ref bool kept)
    {
        report = "";
        List<string> tokens = RawTokens(sentence);
        // An edited reading may not guess a new word's class, so a sentence with a new word isn't edited.
        if (tokens.Count < 2 || tokens.Count > MaxApproximateWords || material.HasNewWord) return false;
        string mark = sentence.TrimEnd() is { Length: > 0 } trimmed && ".?!".Contains(trimmed[^1]) ? trimmed[^1].ToString() : "";
        string savedAnswer = Answer;
        string? savedPending = pendingSentence;
        var savedCorrection = pendingCorrection;
        var savedCorrections = corrections.ToList();
        foreach (Variant variant in Variants(tokens, material.LacksDeterminer))
        {
            string text = variant.Text + mark;
            string read = "";
            bool variantKept = false, accepted = false;
            relaxDeterminers = variant.Relaxed;
            tryingEdits = true;
            stoodBare.Clear();
            try
            {
                theUKS.TryChange(text, () =>
                {
                    guessPlurals = true;
                    try { read = InterpretOnce(text, rememberUnknownWords, out variantKept); }
                    finally { guessPlurals = false; }
                    // An edit is one uncertainty; an edited reading that also guesses a new word's class
                    // ("Fido is runs in the yard": runs a noun), or whose meaning contradicts what its
                    // relationship expects ("Fido was to a dog": located at a dog, not a location), is two.
                    accepted = lastOutcome == ReadOutcome.Understood && guessedWords.Count == 0 &&
                        (mark == "" || lastWasQuery == (mark == "?")) &&
                        (lastWinner is null || !ContradictsExpectations(lastWinner));
                    if (accepted) CollectReading(text);
                    if (accepted && variantKept && lastSentenceRead is Thought record) RecordEdits(record, variant);
                    return accepted && variantKept;
                });
            }
            finally { relaxDeterminers = false; tryingEdits = false; }
            if (!accepted)
            {
                corrections.Clear();
                corrections.AddRange(savedCorrections);
                continue;
            }
            kept = variantKept;
            pendingSentence = null;
            pendingCorrection = savedCorrection;
            LearnEdits(variant);
            List<Thought> bare = variant.Relaxed ? LearnBareNouns(text, rememberUnknownWords) : [];
            Answer += " " + Reply("approximateReadingState", ("sentencePart", char.ToUpperInvariant(variant.Text[0]) + variant.Text[1..]));
            report = $"Read approximately (no template reads it as written): {string.Join("; ", variant.Edits.Select(Describe))}" +
                $"\nRead as: {variant.Text}\n" +
                (bare.Count > 0 ? $"Learned to stand without a determiner (now a massNoun): {string.Join(", ", bare.Select(word => word.Label))}\n" : "") +
                "\n" + read;
            return true;
        }
        Answer = savedAnswer;
        pendingSentence = savedPending;
        pendingCorrection = savedCorrection;
        corrections.Clear();
        corrections.AddRange(savedCorrections);
        return false;

        static string Describe(Edit edit) => edit.Kind switch
        {
            ExtraWord => $"skipped \"{edit.Spelling}\"",
            OmittedWord => $"put in \"{edit.Spelling}\"",
            _ => "let a singular noun stand without a determiner",
        };
    }

    // The edited sentences to try, fewest edits first; among those, edits learned before first (LearnEdits).
    private List<Variant> Variants(List<string> tokens, bool mayRelax)
    {
        var skips = new List<(int Index, Edit Edit)>();
        for (int i = 0; i < tokens.Count; i++)
            if (ExtraAt(tokens, i) is Edit skip) skips.Add((i, skip));
        var inserts = new List<(int Index, Edit Edit)>();
        foreach (Thought word in OmissibleWords())
        {
            string spelling = Spelling(word);
            for (int i = 0; i <= tokens.Count; i++)
                if ((i == 0 || !tokens[i - 1].Equals(spelling, StringComparison.OrdinalIgnoreCase)) &&
                    (i == tokens.Count || !tokens[i].Equals(spelling, StringComparison.OrdinalIgnoreCase)))
                    inserts.Add((i, new Edit(OmittedWord, word, spelling)));
        }
        var relax = new Edit(RelaxedRule, null, "");

        var one = new List<Variant>();
        if (mayRelax) one.Add(new(tokens, [relax]));
        one.AddRange(skips.Select(skip => new Variant(Without(tokens, skip.Index), [skip.Edit])));
        one.AddRange(inserts.Select(insert => new Variant(With(tokens, insert.Index, insert.Edit.Spelling), [insert.Edit])));

        var two = new List<Variant>();
        if (mayRelax)
        {
            two.AddRange(skips.Select(skip => new Variant(Without(tokens, skip.Index), [relax, skip.Edit])));
            two.AddRange(inserts.Select(insert => new Variant(With(tokens, insert.Index, insert.Edit.Spelling), [relax, insert.Edit])));
        }
        foreach (var (first, firstEdit) in skips)
            foreach (var (second, secondEdit) in skips.Where(skip => skip.Index > first))
            {
                List<string> shorter = Without(Without(tokens, second), first);
                if (shorter.Count >= 2) two.Add(new Variant(shorter, [firstEdit, secondEdit]));
            }
        return [.. one.Where(variant => variant.Tokens.Count >= 2).OrderByDescending(Learned),
            .. two.OrderByDescending(Learned)];

        float Learned(Variant variant) => variant.Edits.Sum(LearnedWeight);
        static List<string> Without(List<string> list, int index) => list.Where((_, i) => i != index).ToList();
        static List<string> With(List<string> list, int index, string word) => [.. list.Take(index), word, .. list.Skip(index)];
    }

    // A token that may be extra: one said twice, or a word whose class mayBeExtra (BasicWords).
    private Edit? ExtraAt(List<string> tokens, int index)
    {
        string spelling = tokens[index].ToLowerInvariant();
        Thought? word = WordSpelling.FindWordsBySpelling(theUKS, spelling).FirstOrDefault();
        bool repeated = index > 0 && tokens[index - 1].Equals(spelling, StringComparison.OrdinalIgnoreCase);
        bool mayBeExtra = word is not null && (BaseWordOf(word, out _) ?? word).HasProperty("mayBeExtra");
        return repeated || mayBeExtra ? new Edit(ExtraWord, word, spelling) : null;
    }

    // The base words, in the language being read, whose class mayBeOmitted (BasicWords: the copula, "to").
    private List<Thought> OmissibleWords() =>
        theUKS.Labeled("wordType")?.Descendants
            .Where(word => word.GetTargetOfFirstLinkOfType(spelled) is not null && !word.HasAncestor(wordForm) &&
                word.HasProperty("mayBeOmitted") && MayBeIn(word, currentLanguage))
            .Distinct().ToList() ?? [];

    // A sentence's tokens as typed (Tokens without lowercasing: a capital still marks a name).
    private static List<string> RawTokens(string sentence)
    {
        var tokens = new List<string>();
        foreach (var (word, comma) in CleanedTokens(sentence))
        {
            if (word.Length > 0) tokens.Add(word);
            if (comma) tokens.Add(",");
        }
        return tokens;
    }

    /// <summary>
    /// A singular common noun the understood reading let stand without a determiner ("What is yogurt?") is a noun that
    /// stands bare: a fact about the word, not a sentence shape, so the noun becomes a massNoun as well (a count noun
    /// too, "a yogurt", stays one: a word of both classes may stand either way, MayStandBare) and the next sentence
    /// reads it as written. Which noun is settled by reading: of the nouns any reading let stand bare, each that alone
    /// lets the sentence be read as written ("Milk is white": milk, not white, which a losing reading took for a noun);
    /// if none does alone, all of them. Kept outside the undo history, like the sentence's record: it is learned from
    /// how the sentence was said, statement or question, whatever comes of what it says.
    /// </summary>
    private List<Thought> LearnBareNouns(string text, bool rememberUnknownWords)
    {
        if (theUKS.Labeled("massNoun") is not Thought massNoun) return [];
        List<Thought> candidates = stoodBare.Where(noun => !noun.HasProperty("standsBare")).ToList();
        bool ReadsWith(IEnumerable<Thought> nouns)
        {
            bool reads = false;
            theUKS.TryChange("(trying a noun standing bare)", () =>
            {
                foreach (Thought noun in nouns) noun.AddParent(massNoun);
                reads = Read(text, rememberUnknownWords) is not null;
                return false;
            });
            return reads;
        }
        List<Thought> learned = candidates.Where(noun => ReadsWith([noun])).ToList();
        if (learned.Count == 0 && candidates.Count > 1 && ReadsWith(candidates)) learned = candidates;
        theUKS.ChangeOutsideUndo(() => { foreach (Thought noun in learned) noun.AddParent(massNoun); });
        return learned;
    }

    // A kept sentence read with edits says which (provenance, like readBy and guessedWord).
    private void RecordEdits(Thought record, Variant variant)
    {
        foreach (Edit edit in variant.Edits)
        {
            Thought? what = edit.Kind == RelaxedRule ? theUKS.Labeled("needsDeterminer") : edit.Word;
            if (what is null) continue;
            string type = edit.Kind switch { ExtraWord => "skippedWord", OmittedWord => "insertedWord", _ => "relaxedRule" };
            record.AddLink(theUKS.GetOrAddThought(type, "provenanceLink"), what);
        }
    }

    // Each edit that made a sentence readable is a guess about the language ("yes" may be extra), reinforced
    // each time it is needed again (PlasticityAgents.Hypothesize).
    private void LearnEdits(Variant variant)
    {
        Thought learnedEdit = theUKS.GetOrAddThought("learnedEdit", "readingLink");
        foreach (Edit edit in variant.Edits)
        {
            Thought? what = edit.Kind == RelaxedRule ? theUKS.Labeled("needsDeterminer") : edit.Word;
            if (what is not null) theUKS.Hypothesize(what, learnedEdit, theUKS.GetOrAddThought(edit.Kind, "grammar"));
        }
    }

    // How strongly an edit has been learned (0 if not).
    private float LearnedWeight(Edit edit)
    {
        Thought? what = edit.Kind == RelaxedRule ? theUKS.Labeled("needsDeterminer") : edit.Word;
        return what is not null && theUKS.Labeled("learnedEdit") is Thought learnedEdit && theUKS.Labeled(edit.Kind) is Thought kind
            ? what.HasLink(learnedEdit, kind)?.Weight ?? 0 : 0;
    }

    // A word read as written in a sentence that was understood was not extra or missing there: its learned
    // edits fade (a relevant miss, PlasticityAgents.Observe).
    private void ForgetLearnedEdits(List<Thought> words)
    {
        if (theUKS.Labeled("learnedEdit") is not Thought learnedEdit) return;
        List<Link> relevant = words.Distinct().SelectMany(word => word.LinksTo.Where(link => link.LinkType == learnedEdit && link.IsPlastic)).ToList();
        if (relevant.Count > 0) theUKS.Observe([], relevant);
    }

    #endregion

    #region New verbs

    /// <summary>
    /// "Fido likes the cat", "likes" never heard before: the template it fits ("^??.nounPhrase ??.actionVerb
    /// ??.nounPhrase") and the rules ("likes": like + the third person) say it is a verb, so it is one: its
    /// meaning a relationship of its own, stated as any verb's is (likes.!, so [fido->likes->cat] is stored),
    /// what it is a kind of to be learned later (learnedRelationship); its forms are made by the rules and
    /// stored as BasicWords stores a verb's (the stem as its hasPlural, the past, the present participle), so
    /// "Does Fido like the cat?" and "Fido liked the cat" say the same relationship. A word heard in another
    /// form ("Dogs like cats") gets no forms yet.
    /// </summary>
    private void LearnVerb(Thought word)
    {
        if (word.GetTargetOfFirstLinkOfType(means) is not Thought concept || concept.HasProperty(setRelationship)) return;
        Thought learned = theUKS.GetOrAddThought("learnedRelationship", "LinkType")!;
        if (!concept.HasAncestor(learned)) concept.AddParent(learned);
        foreach (Link meaning in word.LinksTo.Where(link => link.LinkType == means).ToList()) word.RemoveLink(meaning);
        word.AddLink(means!, theUKS.GetOrAddThought(concept.Label + ".!")!);
        if (!verbStems.TryGetValue(word, out string? stem)) return;
        // Only the stem is stored, as BasicWords' verbs are: the rules make the regular forms (RegularVerbForm).
        AddForm(word, "hasPlural", stem);
    }

    // A form of a word, spelled so: a spelling no word has yet, or one only a reply uses ("like"), becomes a form.
    private void AddForm(Thought word, string linkTypeLabel, string spelling)
    {
        if (theUKS.Labeled(linkTypeLabel) is not Thought linkType || wordForm is null || word.LinksTo.Any(link => link.LinkType == linkType)) return;
        Thought form = WordSpelling.RememberSpelling(theUKS, spelling, out _);
        if (ReferenceEquals(form, word)) return;
        if (!form.Parents.Any(parent => parent != unknownWordType && parent != wordRoot && (parent.HasAncestor(wordType) || parent.HasAncestor(wordForm))))
        {
            form.AddParent(wordForm);
            form.RemoveParent(unknownWordType!);
            form.RemoveParent(wordRoot!);
            // A form carries only its spelling: a meaning it was given while read as a word of its own goes.
            foreach (Link meaning in form.LinksTo.Where(link => link.LinkType == means).ToList())
            {
                form.RemoveLink(meaning);
                if (meaning.To is Thought concept && MadeWhileReading(concept) && !concept.LinksFrom.Any(link => link.LinkType == means))
                    concept.Delete();
            }
        }
        word.AddLink(linkType, form);
    }

    // The relationship a verb learned from a sentence means (likes, of w:likes), if it is one.
    private Thought? LearnedRelationshipOf(Thought word) =>
        theUKS.Labeled("learnedRelationship") is Thought learned && word.GetTargetOfFirstLinkOfType(means) is Thought meaning &&
        Ordinary(meaning) is Thought type && type.HasAncestor(learned) && !ReferenceEquals(type, learned) ? type : null;

    // A fact stated with a relationship learned in this sentence ("Fido pursued the cat": pursued).
    // A tensed one counts by its parts ("Fido glorped the cat": was.glorps, of glorps).
    private bool IsNewRelationship(Link link) =>
        theUKS.Labeled("learnedRelationship") is Thought learned && link.LinkType is Thought type &&
        type.Parents.Prepend(type).Any(part => !ReferenceEquals(part, learned) && part.HasAncestor(learned) && MadeWhileReading(part));

    // The winning reading guessed a new verb and another word's class. A noun right after a word that precedes
    // nouns (an article, a number: "a bone") is no guess: the grammar's data says what it is.
    private bool GuessesVerbAndMore(Thought sentenceThought)
    {
        if (theUKS.Labeled("verb") is not Thought verb || !guessedWords.Any(word => word.HasAncestor(verb))) return false;
        List<Thought> words = SentenceWords(sentenceThought);
        return guessedWords.Where(word => !Anchored(word)).Skip(1).Any();

        bool Anchored(Thought word)
        {
            if (noun is null || precedesWord is null || !word.HasAncestor(noun)) return false;
            Thought? before = words.TakeWhile(other => !ReferenceEquals(other, word)).LastOrDefault(other => !IsModifier(other));
            return before is not null && before.AncestorsWithSelf().SelectMany(ancestor => ancestor.LinksTo)
                .Any(link => link.LinkType == precedesWord && link.To?.HasAncestor(noun) == true);
        }
    }

    private const string TwoGuessesReport =
        "\nNot taken: the reading guesses a new verb and another new word's class (two guesses).\n";

    /// <summary>
    /// "Fido pursued the cat", then "Fido chased the cat": the verb learned from the first sentence says a
    /// relationship already known. It becomes a word of the taught phrase (as an unknown word kept literal
    /// does), the facts stated with it say the known relationship instead, and its own relationship goes.
    /// </summary>
    // The explanation of a sentence whose only word it doesn't account for is a verb learned from it, with its
    // forms ("pursued": w:pursus + past tense), says that verb with a relationship already known: the verb
    // means that relationship from now on, and the facts it stated move to it, tense and all (was.pursus:
    // was.chases). Returns what was learned, or null.
    private string? Synonym(List<Unit> units, Dictionary<Unit, string> elements, List<Link> statements)
    {
        if (theUKS.Labeled("learnedRelationship") is not Thought learned || theUKS.Labeled("hasPlural") is not Thought hasPluralLink) return null;
        List<Unit> learnedVerbs = units.Where(unit => !elements.ContainsKey(unit) && unit.Word is not null &&
            LearnedRelationshipOf(unit.Word) is not null && unit.Word.LinksTo.Any(link => link.LinkType == hasPluralLink)).ToList();
        if (learnedVerbs.Count != 1 || statements.Count != 1) return null;
        Thought word = learnedVerbs[0].Word!;
        Thought old = LearnedRelationshipOf(word)!;
        if (statements[0].LinkType is not Thought statedType || Ordinary(statedType) is not Thought replacement || replacement.HasAncestor(learned)) return null;
        // The facts the verb stated, and what their types add to it (was, of was.pursus).
        var facts = theUKS.Labeled("Sentence")?.Children.SelectMany(sentence => sentence.LinksFrom)
            .Where(link => link.LinkType?.Label == "readFrom" && link.From is Link fact && fact.LinkType is Thought type &&
                (type == old || type.Parents.Contains(old)))
            .Select(link => (Link)link.From).Distinct().ToList() ?? [];
        var additions = facts.SelectMany(fact => fact.LinkType!.Parents).Where(part => part != old).ToHashSet();
        Thought? relationship = additions.Count == 0 ? replacement
            : replacement.Parents.Where(part => !additions.Contains(part)).ToList() is [Thought only] ? only : null;
        if (relationship is null || relationship.HasAncestor(learned)) return null;
        foreach (Link meaning in word.LinksTo.Where(link => link.LinkType == means).ToList()) word.RemoveLink(meaning);
        word.AddLink(means!, theUKS.GetOrAddThought(relationship.Label + ".!")!);
        foreach (Link fact in facts)
        {
            string label = string.Join(".", fact.LinkType!.Label.Split('.').Select(part => part == old.Label ? relationship.Label : part));
            fact.From!.AddLink(theUKS.GetOrAddThought(label)!, fact.To);
            fact.From.RemoveLink(fact);
        }
        theUKS.Labeled(old.Label + ".!")?.Delete();
        old.RemoveParent(learned);
        return $"{word.Label} means {relationship.Label}";
    }

    private void RetireLearnedVerb(Thought word, List<Link> statements)
    {
        if (LearnedRelationshipOf(word) is not Thought old || theUKS.Labeled("learnedRelationship") is not Thought learned) return;
        Thought? replacement = statements.Select(statement => statement.LinkType).OfType<Thought>().Select(Ordinary)
            .FirstOrDefault(type => !type.HasAncestor(learned));
        if (replacement is null) return;
        Thought phraseWord = theUKS.GetOrAddThought("phraseWord", wordType)!;
        foreach (Thought wordClass in word.Parents.Where(parent => parent.HasAncestor(wordType)).ToList()) word.RemoveParent(wordClass);
        word.AddParent(phraseWord);
        foreach (Link meaning in word.LinksTo.Where(link => link.LinkType == means).ToList()) word.RemoveLink(meaning);
        word.AddLink(means!, old);
        // A learned relationship comes only from reading, so its facts are those kept sentences were read as.
        var facts = theUKS.Labeled("Sentence")?.Children.SelectMany(sentence => sentence.LinksFrom)
            .Where(link => link.LinkType?.Label == "readFrom" && link.From is Link fact && fact.LinkType == old)
            .Select(link => (Link)link.From).Distinct().ToList() ?? [];
        foreach (Link fact in facts)
        {
            fact.From.AddLink(replacement, fact.To);
            fact.From.RemoveLink(fact);
        }
        theUKS.Labeled(old.Label + ".!")?.Delete();
        old.RemoveParent(learned);
    }

    #endregion

    #region Failure records

    // What a sentence nothing read leaves, gathered before its reading is undone: its words, and its chunks,
    // from the left the longest phrase read there that takes no word read for the first time (a new word
    // tells more as itself: "Fido runs in the yard" is a noun phrase, runs, a prepositional phrase).
    private FailureMaterial FailureMaterialOf(Thought sentenceThought)
    {
        List<Thought> read = SentenceWords(sentenceThought);
        var words = read.Select(KeptOf).ToList();
        var chunks = new List<Kept>();
        bool hasNewWord = read.Any(IsNewWord);
        bool lacksDeterminer = read.Any(word => word.HasProperty("needsDeterminer") && !word.HasProperty("standsBare"));
        if (sentenceThought.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement first) return new(words, chunks, hasNewWord, lacksDeterminer);
        for (SeqElement? element = first; element is not null;)
        {
            Thought? longest = MatchesAt(element)
                .Where(match => EndOf(match) is SeqElement && !TakesNewWord(element, EndOf(match)))
                .OrderBy(EndOf, LaterFirst).FirstOrDefault();
            if (longest is not null)
            {
                Thought chunk = ChunkClass(TemplateOf(longest));
                chunks.Add(new Kept(chunk, chunk.Label));
                element = EndOf(longest).NXT;
            }
            else
            {
                chunks.Add(KeptOf(element.VLU));
                element = element.NXT;
            }
        }
        return new(words, chunks, hasNewWord, lacksDeterminer);

        bool TakesNewWord(SeqElement start, SeqElement end)
        {
            for (SeqElement? word = start; word is not null; word = word.NXT)
            {
                if (IsNewWord(word.VLU)) return true;
                if (ReferenceEquals(word, end)) break;
            }
            return false;
        }
    }

    private bool IsNewWord(Thought word) => guessedWords.Contains(word) || word.HasAncestor(unknownWordType) || MadeWhileReading(word);

    private Kept KeptOf(Thought word) => new(theUKS.CreatedInCurrentChange(word) ? null : word, Spelling(word));

    // What a phrase is, as a chunk: the class under template it belongs to (nounPhrase2: nounPhrase), a
    // composing word phrase itself (auxiliaryVerb), a sentence template itself (clause if it is one).
    private Thought ChunkClass(Thought template)
    {
        if (templateRoot is null || !template.HasAncestor(templateRoot)) return template;
        if (template.Parents.Contains(templateRoot)) return theUKS.Labeled("clause") is Thought clause && template.HasAncestor(clause) ? clause : template;
        Thought kind = template;
        while (!kind.Parents.Contains(templateRoot) && kind.Parents.FirstOrDefault(parent => parent.HasAncestor(templateRoot)) is Thought up) kind = up;
        return kind.Label == "wordPhrase" ? template : kind;
    }

    /// <summary>
    /// Marks the record of a sentence nothing read (SentenceMemory.cs: it outlived its reading's undo, its new
    /// words as words of no class) as notUnderstood, with its chunks (a chunk Thought for each phrase class,
    /// chunkOf it). Then the shapes the sentences nothing read share are looked for (DiscoverPatterns).
    /// </summary>
    private string RecordFailure(FailureMaterial material, Thought? input)
    {
        theUKS.GetOrAddThought("Sentence", "languageElement");
        Thought record = input ?? theUKS.GetOrAddThought("SentenceIn*", "Sentence")!;
        List<Thought> chunks = material.Chunks.Select(kept => kept.Known is Thought known && known.HasAncestor(patternRoot) ? ChunkOf(known) : Restored(kept)).ToList();
        if (input is null && material.Words.Select(Restored).ToList() is { Count: > 0 } words) theUKS.AddSequenceAndLink(record, hasWords, words, allowCompression: false);
        // A sequence of the record's own, as its words are: with no phrase in it, AddSequence would find the words themselves.
        Thought hasChunks = theUKS.GetOrAddThought("hasChunks", "LinkType")!;
        foreach (Link old in record.LinksTo)
            if (old.LinkType == hasChunks) record.RemoveLink(old);
        if (theUKS.AddUnsharedSequence(record.Label + "-chunks", chunks) is SeqElement chunkSequence) record.AddLink(hasChunks, chunkSequence);
        record.AddProperty(theUKS.GetOrAddThought("notUnderstood", "Property")!);
        return $"\n\nKept for learning\n{record.Label}: {string.Join(" ", chunks.Select(chunk => chunk.Label))}" + DiscoverPatterns(record);

        Thought Restored(Kept kept)
        {
            if (kept.Known is Thought known) return known;
            if (WordSpelling.FindWordsBySpelling(theUKS, kept.Spelling).FirstOrDefault() is Thought spelled) return spelled;
            Thought made = NewWord(kept.Spelling);
            MarkUnknown(made);
            return made;
        }
    }

    // The chunk Thought standing for a phrase class in kept sentences (not the class itself, so that what
    // learning does with chunks never touches the templates).
    private Thought ChunkOf(Thought phraseClass)
    {
        Thought chunkRoot = theUKS.GetOrAddThought("chunk", "grammar")!;
        Thought chunk = theUKS.GetOrAddThought(phraseClass.Label + "Chunk", chunkRoot)!;
        chunk.AddLink(theUKS.GetOrAddThought("chunkOf", "grammarLink"), phraseClass);
        return chunk;
    }

    /// <summary>
    /// The shapes the sentences nothing read have in common (SequenceAgents.DiscoverSequenceTemplates over their
    /// chunks, two different sentences at least): a discoveredPattern with the chunks they share and a
    /// discoveredClass for what varies (runs, sleeps), each sentence its evidence. A pattern means nothing yet:
    /// it is kept to be given a meaning later, and grows with each sentence of its shape. Patterns and classes
    /// are derived, found afresh from all kept sentences each time.
    /// </summary>
    private string DiscoverPatterns(Thought record)
    {
        if (theUKS.Labeled("Sentence") is not Thought sentences || theUKS.Labeled("hasChunks") is not Thought hasChunks ||
            theUKS.Labeled("notUnderstood") is not Thought notUnderstood) return "";
        List<Link> observations = sentences.Children.Where(sentence => sentence.HasProperty(notUnderstood))
            .Select(sentence => sentence.LinksTo.FirstOrDefault(link => link.LinkType == hasChunks)).OfType<Link>().ToList();
        if (observations.Count < 2) return "";
        Thought patterns = theUKS.GetOrAddThought("discoveredPattern", "grammar")!;
        Thought classes = theUKS.GetOrAddThought("discoveredClass", "lexicon")!;
        // Patterns are derived from the kept sentences, which are the lasting material: found afresh each time,
        // so a pattern that grows replaces the smaller one it was.
        // (A deleted Thought's children would move up to its parent: a class's members leave it first.)
        foreach (Thought old in classes.Children.ToList())
        {
            foreach (Thought member in old.Children.ToList())
                if (UKS.IsWildcard(member)) member.Delete(); else member.RemoveParent(old);
            old.Delete();
        }
        foreach (Thought old in patterns.Children.ToList()) old.Delete();
        IReadOnlyList<Thought> found = theUKS.DiscoverSequenceTemplates(observations, patterns, classes, minMembers: 2, minFixedElements: 1,
            templateLabel: "discoveredPattern*", classLabel: "discoveredClass*");
        var lines = new List<string>();
        foreach (Thought pattern in found.Where(pattern => pattern.LinksTo.Any(link => link.LinkType?.Label == "evidence" && link.To == record)))
        {
            int seen = pattern.LinksTo.Count(link => link.LinkType?.Label == "evidence");
            string shape = pattern.GetTargetOfFirstLinkOfType(hasChunks) is SeqElement chunks
                ? string.Join(" ", theUKS.FlattenSequence(chunks).Select(element => UKS.IsWildcard(element)
                    ? element.Label + "(" + string.Join(", ", element.Parents.Where(parent => parent.HasAncestor(classes)).SelectMany(parent => parent.Children).Where(member => !UKS.IsWildcard(member)).Select(member => member.Label).Distinct()) + ")"
                    : element.Label)) : "";
            lines.Add($"{pattern.Label}: {shape} ({seen} sentences)");
        }
        return lines.Count == 0 ? "" : "\nSentences of the same shape\n" + string.Join("\n", lines);
    }

    #endregion
}
