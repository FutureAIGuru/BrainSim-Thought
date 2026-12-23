/*
 * Brain Simulator Thought
 *
 * Copyright (c) 2026 Charles Simon
 *
 * This file is part of Brain Simulator Thought and is licensed under
 * the MIT License. You may use, copy, modify, merge, publish, distribute,
 * sublicense, and/or sell copies of this software under the terms of
 * the MIT License.
 *
 * See the LICENSE file in the project root for full license information.
 */

// The recognition engine on its own (RECOGNITION.md): stages and templates built in code.

#nullable enable

using UKS.Agents;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

public class RecognitionAgentTests
{
    private readonly UKS store;
    private readonly Thought space, word;

    public RecognitionAgentTests()
    {
        store = new UKS();
        store.CreateInitialStructure();
        space = store.GetOrAddCharacter(' ');
        word = store.GetOrAddThought("word", "Abstract")!;
    }

    private Thought Word(string spelling)
    {
        Thought w = store.GetOrAddThought("w:" + spelling, word)!;
        store.CreateSpellingSequence(spelling, w);
        return w;
    }

    // Text as characters, with a space before, between and after the words.
    private SeqElement Characters(string text) =>
        store.AddSequence("input", $" {text} ".Select(store.GetOrAddCharacter).ToList(), allowCompression: false)!;

    private Thought WordStage() =>
        store.DefineRecognitionStage("wordStage", word, store.GetOrAddThought("spelled", "LinkType")!, boundary: space);

    [Fact]
    public void ASpaceIsTheCharacterSp() => Assert.Equal("c:sp", space.Label);

    [Fact]
    public void ABoundedStageRecognizesWholeRunsOnly()
    {
        Thought the = Word("the"), cat = Word("cat");
        Word("at");
        Thought stage = WordStage();
        SeqElement input = Characters("the cat");

        store.Recognize(stage, input);
        var runs = store.Runs(stage, input);

        Assert.Equal(2, runs.Count);
        Assert.Equal(the, RecognitionAgents.ResultsOf(Assert.Single(runs[0].Matches))[0].Result);
        // "at" is inside "cat", but a word is matched only between boundaries.
        Assert.Equal(cat, RecognitionAgents.ResultsOf(Assert.Single(runs[1].Matches))[0].Result);
    }

    [Fact]
    public void ARunNoTemplateMatchesHasNoMatch()
    {
        Word("the");
        Thought stage = WordStage();
        SeqElement input = Characters("the glorp");

        store.Recognize(stage, input);
        var runs = store.Runs(stage, input);

        Assert.Single(runs[0].Matches);
        Assert.Empty(runs[1].Matches);
    }

    [Fact]
    public void AWordSpelledWithAnotherWordInsideIsFound()
    {
        // Spellings are stored compressed: "cats" may reuse "cat".
        Word("cat");
        Thought cats = Word("cats");
        Thought stage = WordStage();
        SeqElement input = Characters("cats");

        store.Recognize(stage, input);

        Assert.Equal(cats, RecognitionAgents.ResultsOf(Assert.Single(store.Runs(stage, input)[0].Matches))[0].Result);
    }

    [Fact]
    public void WalkingFillsAnElementWithAMatchOfItsClass()
    {
        foreach (string wordClass in new[] { "article", "noun", "verb" }) store.GetOrAddThought(wordClass, "Abstract");
        Thought the = store.GetOrAddThought("the", "article")!, dog = store.GetOrAddThought("dog", "noun")!;
        Thought barks = store.GetOrAddThought("barks", "verb")!;
        Thought template = store.GetOrAddThought("template", "Abstract")!;
        Thought hasWords = store.GetOrAddThought("hasWords", "LinkType")!, means = store.GetOrAddThought("means", "LinkType")!;
        Thought nounPhrase = store.GetOrAddThought("nounPhrase", template)!;
        Thought phrase = store.GetOrAddThought("nounPhrase1", nounPhrase)!;
        store.AddSequenceAndLink(phrase, hasWords, [store.GetOrAddThought("??.article")!, store.GetOrAddThought("??.noun")!]);
        phrase.AddLink(means, store.GetOrAddThought("aThing")!);
        Thought sentence = store.GetOrAddThought("barkingSentence", template)!;
        store.AddSequenceAndLink(sentence, hasWords, [store.GetOrAddThought("??.nounPhrase")!, store.GetOrAddThought("??.verb")!]);
        sentence.AddLink(means, store.GetOrAddThought("aBark")!);
        Thought stage = store.DefineRecognitionStage("sentenceStage", template, hasWords, resultLink: means);
        SeqElement input = store.AddSequence("input", [the, dog, barks], allowCompression: false)!;

        store.Recognize(stage, input);

        Thought whole = Assert.Single(RecognitionAgents.MatchesAt(input), match => RecognitionAgents.TemplateOf(match) == sentence);
        Assert.Equal(input.NXT!.NXT, RecognitionAgents.EndOf(whole));
        Assert.Equal("aBark", RecognitionAgents.ResultsOf(whole)[0].Result.Label);
        Assert.Contains(RecognitionAgents.MatchesAt(input), match => RecognitionAgents.TemplateOf(match) == phrase);
    }

    [Fact]
    public void ResultsComeStrongestFirst()
    {
        Thought template = store.GetOrAddThought("template", "Abstract")!;
        Thought hasWords = store.GetOrAddThought("hasWords", "LinkType")!, means = store.GetOrAddThought("means", "LinkType")!;
        Thought clitic = store.GetOrAddThought("sClitic", template)!;
        Thought s = store.GetOrAddThought("s", "Abstract")!;
        store.AddSequenceAndLink(clitic, hasWords, [s]);
        clitic.AddLink(means, store.GetOrAddThought("is")!)!.Weight = 0.3f;
        clitic.AddLink(means, store.GetOrAddThought("possessive")!)!.Weight = 0.7f;
        Thought stage = store.DefineRecognitionStage("cliticStage", template, hasWords, resultLink: means);
        SeqElement input = store.AddSequence("input", [s], allowCompression: false)!;

        store.Recognize(stage, input);

        var results = RecognitionAgents.ResultsOf(Assert.Single(RecognitionAgents.MatchesAt(input)));
        Assert.Equal(["possessive", "is"], results.Select(result => result.Result.Label));
    }

    [Fact]
    public void RecognizingAgainReplacesTheEarlierMatches()
    {
        Word("cat");
        Thought stage = WordStage();
        SeqElement input = Characters("cat");
        Thought earlier = Assert.Single(store.Recognize(stage, input));

        Thought again = Assert.Single(store.Recognize(stage, input));

        Assert.NotSame(earlier, again);
        Assert.Same(again, Assert.Single(RecognitionAgents.MatchesAt(input.NXT!)));
    }

    [Fact]
    public void ARunNotMatchedWholeIsAHostAndAnAttachedTemplate()
    {
        Thought fido = Word("fido");
        Thought marker = Word("'s");
        Thought isWord = Word("is");
        Thought bound = store.GetOrAddThought("isBound", "Property")!;
        Thought standsFor = store.GetOrAddThought("standsFor", "LinkType")!;
        marker.AddProperty(bound);
        marker.AddLink(standsFor, marker)!.Weight = 1;
        marker.AddLink(standsFor, isWord)!.Weight = 0.6f;
        Thought stage = store.DefineRecognitionStage("wordStage", word, store.GetOrAddThought("spelled", "LinkType")!, space,
            alternativeLink: standsFor, attachedBy: bound);
        SeqElement input = Characters("fido's spot's");

        store.Recognize(stage, input);
        var pieces = store.Pieces(stage, input);

        Assert.Equal([0, 0, 1, 1], pieces.Select(piece => piece.Run));
        Assert.Equal(fido, RecognitionAgents.ResultsOf(Assert.Single(pieces[0].Matches))[0].Result);
        Assert.Equal([marker, isWord], RecognitionAgents.ResultsOf(Assert.Single(pieces[1].Matches)).Select(result => result.Result));
        // An unknown host still has its attached template read.
        Assert.Empty(pieces[2].Matches);
        Assert.Single(pieces[3].Matches);
    }

    [Fact]
    public void ARewritingStageRecognizesTheRestOfASpanWithTheRewrite()
    {
        // "ponies": yAfterConsonant's form ending (a consonant, then i e s) ends it; the rest "po", with its base
        // ending (the same consonant, then y), spells "pony", which the word stage recognizes.
        Thought pony = Word("pony");
        Thought consonant = store.GetOrAddThought("consonant", "Abstract")!;
        foreach (char letter in "bcdfghjklmnpqrstvwxz") store.GetOrAddCharacter(letter).AddParent(consonant);
        Thought rule = store.GetOrAddThought("inflectionRule", "Abstract")!;
        Thought plural = store.GetOrAddThought("plural", "Abstract")!;
        Thought formEnding = store.GetOrAddThought("formEnding", "LinkType")!, baseEnding = store.GetOrAddThought("baseEnding", "LinkType")!;
        Thought forms = store.GetOrAddThought("formsInflection", "LinkType")!;
        Thought sDefault = store.GetOrAddThought("sDefault", rule)!;
        store.AddSequenceAndLink(sDefault, formEnding, [store.GetOrAddCharacter('s')]);
        sDefault.AddLink(forms, plural);
        Thought yAfterConsonant = store.GetOrAddThought("yAfterConsonant", sDefault)!;
        Thought anyConsonant = store.GetOrAddThought("??.consonant")!;
        store.AddSequenceAndLink(yAfterConsonant, baseEnding, [anyConsonant, store.GetOrAddCharacter('y')]);
        store.AddSequenceAndLink(yAfterConsonant, formEnding, [anyConsonant, .. "ies".Select(store.GetOrAddCharacter)]);
        Thought words = WordStage();
        Thought rules = store.DefineRecognitionStage("inflectionStage", rule, formEnding, space,
            resultLink: forms, rewriteLink: baseEnding, reentersStage: words);
        SeqElement input = Characters("ponies");
        SeqElement first = input.NXT!, last = first;
        while (last.NXT!.VLU != space) last = last.NXT!;

        var matches = store.RecognizeSpan(rules, first, last);

        // Only the rewrite something recognizes is recorded ("ponie", by sDefault, is no word).
        Thought match = Assert.Single(matches);
        Assert.Equal(yAfterConsonant, RecognitionAgents.TemplateOf(match));
        Assert.Equal(pony, Assert.Single(RecognitionAgents.RewrittenAs(match)));
        // What the rule forms is inherited from sDefault.
        Assert.Equal(plural, Assert.Single(RecognitionAgents.ResultsOf(match)).Result);

        // Forward, the deepest rule whose rewrite ends the word: "pony" by yAfterConsonant, "ray" (a vowel
        // before y) and "dog" by sDefault.
        string Produce(string spelling)
        {
            var made = store.Produce(rules, spelling.Select(store.GetOrAddCharacter).ToList(), plural)!;
            return made.Template.Label + " " + string.Concat(made.Values.Select(letter => letter.Label[^1])).ToLowerInvariant();
        }
        Assert.Equal("yAfterConsonant ponies", Produce("pony"));
        Assert.Equal("sDefault rays", Produce("ray"));
        Assert.Equal("sDefault dogs", Produce("dog"));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void APhraseFillsTheClassOfItsHeadInAHeadedStage(bool headed)
    {
        // "is not" (headed by "is", a copula) stands where a copula does, but only where the stage names the
        // head role; the role is a wildcard, so it constrains nothing itself.
        foreach (string wordClass in new[] { "copula", "negation", "noun", "adjective" }) store.GetOrAddThought(wordClass, "Abstract");
        Thought headRole = store.GetOrAddThought("headRole", "Abstract")!;
        headRole.AddLink("hasProperty", store.GetOrAddThought("isWildcard", "Property")!);
        Thought fido = store.GetOrAddThought("fido", "noun")!, isWord = store.GetOrAddThought("is", "copula")!;
        Thought not = store.GetOrAddThought("not", "negation")!, green = store.GetOrAddThought("green", "adjective")!;
        Thought template = store.GetOrAddThought("template", "Abstract")!;
        Thought hasWords = store.GetOrAddThought("hasWords", "LinkType")!;
        Thought negated = store.GetOrAddThought("negatedCopula", template)!;
        store.AddSequenceAndLink(negated, hasWords, [store.GetOrAddThought("??.copula.headRole")!, store.GetOrAddThought("??.negation")!]);
        Thought sentence = store.GetOrAddThought("attributeSentence", template)!;
        store.AddSequenceAndLink(sentence, hasWords,
            [store.GetOrAddThought("??.noun")!, store.GetOrAddThought("??.copula")!, store.GetOrAddThought("??.adjective")!]);
        Thought stage = store.DefineRecognitionStage("sentenceStage", template, hasWords, headRole: headed ? headRole : null);
        SeqElement input = store.AddSequence("input", [fido, isWord, not, green], allowCompression: false)!;

        store.Recognize(stage, input);

        Assert.Equal(headed, RecognitionAgents.MatchesAt(input).Any(match => RecognitionAgents.TemplateOf(match) == sentence));
        Thought phrase = Assert.Single(RecognitionAgents.MatchesAt(input.NXT!));
        Assert.Equal(headed, store.FillsClass(stage, phrase, store.Labeled("copula")!));
    }

    [Fact]
    public void AGuessFillsOnlyAnOpenClassAndAModifierIsRequiredWhereNamed()
    {
        Thought wordType = store.GetOrAddThought("wordType", "Abstract")!, closed = store.GetOrAddThought("closedClass", "Property")!;
        Thought unknown = store.GetOrAddThought("unknownWord", "Abstract")!;
        Thought inflection = store.GetOrAddThought("inflection", "Abstract")!;
        Thought ongoing = store.GetOrAddThought("ongoing", inflection)!;
        Thought noun = store.GetOrAddThought("noun", wordType)!, verb = store.GetOrAddThought("verb", wordType)!;
        Thought article = store.GetOrAddThought("article", wordType)!;
        article.AddLink("hasProperty", closed);
        Thought glorp = store.GetOrAddThought("glorp", unknown)!, chase = store.GetOrAddThought("chase", verb)!;
        Thought inflectedAs = store.GetOrAddThought("inflectedAs", "LinkType")!;
        Thought template = store.GetOrAddThought("template", "Abstract")!, hasWords = store.GetOrAddThought("hasWords", "LinkType")!;
        Thought stage = store.DefineRecognitionStage("stage", template, hasWords, modifierClass: inflection,
            values: new RecognitionAgents.StageValues(ModifierLink: inflectedAs, GuessedValue: unknown, GuessableAs: wordType, ClosedProperty: closed));
        SeqElement input = store.AddSequence("input", [glorp, chase], allowCompression: false)!;

        // An unknown word may be a noun, not an article.
        Assert.True(store.Takes(stage, store.GetOrAddThought("??.noun")!, input));
        Assert.False(store.Takes(stage, store.GetOrAddThought("??.article")!, input));
        // A verb element naming "ongoing" takes "chase" only read so; ongoing is no class.
        Thought ongoingVerb = store.GetOrAddThought("??.verb.ongoing")!;
        Assert.Equal([verb], store.ClassesOf(stage, ongoingVerb));
        Assert.False(store.Takes(stage, ongoingVerb, input.NXT!));
        input.NXT!.AddLink(inflectedAs, ongoing);
        Assert.True(store.Takes(stage, ongoingVerb, input.NXT!));
    }

    [Fact]
    public void ASpanningTemplateReadsTheWholeInputOrAClauseWhenNothingDoes()
    {
        foreach (string wordClass in new[] { "noun", "verb", "joiner" }) store.GetOrAddThought(wordClass, "Abstract");
        Thought joins = store.GetOrAddThought("joinsClauses", "Property")!;
        Thought fido = store.GetOrAddThought("fido", "noun")!, rover = store.GetOrAddThought("rover", "noun")!;
        Thought runs = store.GetOrAddThought("runs", "verb")!, and = store.GetOrAddThought("and", "joiner")!;
        and.AddLink("hasProperty", joins);
        Thought template = store.GetOrAddThought("template", "Abstract")!, hasWords = store.GetOrAddThought("hasWords", "LinkType")!;
        Thought clause = store.GetOrAddThought("clause", "Abstract")!;
        Thought running = store.GetOrAddThought("runningSentence", template)!;
        running.AddParent(clause);
        store.AddSequenceAndLink(running, hasWords, [store.GetOrAddThought("??.noun")!, store.GetOrAddThought("??.verb")!]);
        Thought stage = store.DefineRecognitionStage("stage", template, hasWords,
            passes: new RecognitionAgents.StagePasses(template, [clause], joins));

        // Alone, it reads the whole input; "fido runs" inside "rover fido runs" is not read.
        SeqElement whole = store.AddSequence("input", [fido, runs], allowCompression: false)!;
        Assert.Single(store.Recognize(stage, whole));
        SeqElement inside = store.AddSequence("input", [rover, fido, runs], allowCompression: false)!;
        Assert.Empty(store.Recognize(stage, inside));
        // Nothing reads "fido runs and rover runs" whole, so each clause is read.
        SeqElement joined = store.AddSequence("input", [fido, runs, and, rover, runs], allowCompression: false)!;
        Assert.Equal(2, store.Recognize(stage, joined).Count);
        Assert.Empty(store.Recognize(stage, joined, lookForClauses: false));
    }

    [Fact]
    public void ASentenceTemplateSaysAFactItsMeaningBindsTo()
    {
        // [??.noun->is.!->??.adjective], said by "?? is ??": the elements bind to fido and green, and the fixed
        // type is.! says is (the UKS's set action of it).
        foreach (string wordClass in new[] { "noun", "adjective" }) store.GetOrAddThought(wordClass, "Abstract");
        Thought fido = store.GetOrAddThought("fido", "noun")!, green = store.GetOrAddThought("green", "adjective")!;
        Thought isWord = store.GetOrAddThought("w:is", "Abstract")!;
        Thought template = store.GetOrAddThought("template", "Abstract")!, hasWords = store.GetOrAddThought("hasWords", "LinkType")!;
        Thought means = store.GetOrAddThought("means", "LinkType")!;
        Thought attribute = store.GetOrAddThought("attributeSentence", template)!;
        Thought anyNoun = store.GetOrAddThought("??.noun")!, anyAdjective = store.GetOrAddThought("??.adjective")!;
        store.AddSequenceAndLink(attribute, hasWords, [anyNoun, isWord, anyAdjective]);
        attribute.AddLink(means, new Link(anyNoun, store.GetOrAddThought("is.!")!, anyAdjective));
        Thought stage = store.DefineRecognitionStage("sentenceStage", template, hasWords, passes: new RecognitionAgents.StagePasses(template));
        Link fact = new(fido, store.GetOrAddThought("is", "LinkType")!, green);

        var said = store.Express(stage, fact, means,
            (sentence, bound) => store.Unfold(stage, sentence, element => [[bound(element.VLU!) ?? element.VLU!]])).ToList();

        RecognitionAgents.Expression expression = Assert.Single(said);
        Assert.Equal(attribute, expression.Template);
        Assert.Equal([fido, isWord, green], expression.Values);
        // A template not allowed to say (a question) says nothing; a fact of another type binds to nothing.
        Assert.Empty(store.Express(stage, fact, means, (sentence, bound) => [], says: _ => false));
        Assert.Null(store.BindMeaning(stage, attribute, attribute.GetTargetOfFirstLinkOfType(means)!,
            new Link(fido, store.GetOrAddThought("has", "LinkType")!, green)));
    }

    [Fact]
    public void AMeaningFitsTheMostSpecificActionInItsMood()
    {
        // namedAs.! (a write of namedAs or a type under it) is named; anything else falls to the default.
        Thought actions = store.GetOrAddThought("actionTemplate", "Abstract")!, actsOn = store.GetOrAddThought("actsOn", "LinkType")!;
        Thought namedAs = store.GetOrAddThought("namedAs", "LinkType")!, nickname = store.GetOrAddThought("nicknamedAs", namedAs)!;
        Thought any = store.GetOrAddThought("??")!;
        Thought naming = store.GetOrAddThought("namingAction", actions)!;
        naming.AddLink(actsOn, new Link(any, store.GetOrAddThought("namedAs.!")!, any));
        Thought writing = store.GetOrAddThought("writingAction", actions)!;
        writing.AddLink(actsOn, new Link(any, store.GetOrAddThought("relationship.!", "LinkType")!, any));
        Thought fallback = store.GetOrAddThought("applyAction", actions)!;
        Thought stage = store.DefineRecognitionStage("actionStage", actions, actsOn);
        Thought dog = store.GetOrAddThought("dog0", "Abstract")!, rover = store.GetOrAddThought("rover", "Abstract")!;

        Assert.Equal([naming, fallback], store.MatchMeaning(stage, new Link(dog, store.GetOrAddThought("nicknamedAs.!")!, rover)));
        // A question about a name is not a naming.
        Assert.Equal([fallback], store.MatchMeaning(stage, new Link(dog, store.GetOrAddThought("namedAs.?")!, rover)));
    }

    [Fact]
    public void CreditFlowsDownTheWinningMatchTreeAndAnInducedTemplateStartsWeak()
    {
        // A sentence template and a phrase inside it, both induced from one presentation: weak and plastic.
        Thought template = store.GetOrAddThought("template", "Abstract")!, hasWords = store.GetOrAddThought("hasWords", "LinkType")!;
        Thought means = store.GetOrAddThought("means", "LinkType")!;
        Thought stage = store.DefineRecognitionStage("sentenceStage", template, hasWords);
        Thought sentence = store.GetOrAddThought("learnedSentence", template)!, phrase = store.GetOrAddThought("learnedPhrase", template)!;
        Thought rival = store.GetOrAddThought("rivalSentence", template)!;
        Thought anyNoun = store.GetOrAddThought("??.noun")!, fears = Word("fears");
        Link meaning = new(anyNoun, store.GetOrAddThought("fears.!")!, anyNoun);
        store.Induce(stage, sentence, [anyNoun, fears, anyNoun], [meaning], means);
        store.Induce(stage, phrase, [Word("the"), anyNoun], [], means);
        store.Induce(stage, rival, [anyNoun, fears, anyNoun], [], means);
        Assert.Equal(RecognitionAgents.CapturedWeight, sentence.Weight);
        Assert.True(sentence.IsPlastic);
        // Its meaning is stored as the text format stores it (a link of its operands).
        Assert.Contains(anyNoun.LinksTo, link => ReferenceEquals(link, sentence.GetTargetOfFirstLinkOfType(means)));

        // Matches by hand, recorded on an input as the engine records them (a link from the first input element to
        // the template, ending at the last): the sentence's reading took the phrase; the rival read the same words and lost.
        SeqElement first = store.AddSequence("input*", [Word("the"), Word("rover"), fears, Word("fido")], allowCompression: false)!;
        SeqElement last = first.NXT!.NXT!.NXT!;
        Thought Match(Thought of, SeqElement end) => first.AddLink("startsMatch", of)!.AddLink("endsAt", end)!;
        Thought won = Match(sentence, last), inner = Match(phrase, first.NXT!), lost = Match(rival, last);
        Assert.Same(sentence, RecognitionAgents.TemplateOf(won));
        Assert.Same(last, RecognitionAgents.EndOf(won));
        Assert.Equal([won, lost], RecognitionAgents.MatchesAt(first).Where(match => ReferenceEquals(RecognitionAgents.EndOf(match), last)));
        SeqElement pattern = (SeqElement)sentence.GetTargetOfFirstLinkOfType(hasWords)!;
        RecognitionAgents.RecordWalk(won, [new(pattern, first, first.NXT!, inner), new(pattern.NXT!, first.NXT!.NXT!, first.NXT!.NXT!, null),
            new(pattern.NXT!.NXT!, last, last, null)]);
        Assert.Equal([inner], RecognitionAgents.Parts(won));

        Assert.Equal([won, inner], RecognitionAgents.MatchTree(won));
        Assert.Equal([sentence, phrase], RecognitionAgents.Credit(won));
        Assert.Equal(0.625f, sentence.Weight, 3);
        Assert.Equal(0.625f, phrase.Weight, 3);
        // Losing costs nothing.
        Assert.Equal(RecognitionAgents.CapturedWeight, rival.Weight);
        RecognitionAgents.Credit(won);
        Assert.False(sentence.IsPlastic);
    }
}
