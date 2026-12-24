using BrainSimulator.Modules;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// A sentence that is not understood can be explained: the next input is taken as saying it another
/// way, and a template is learned from the two, starting weak and growing stronger with use.
/// </summary>
public class ModuleInterpretTeachingTests
{
    private const string Sentence = "The cat chased Fido then Rover.";
    private const string Explanation = "The cat chased Fido. The cat chased Rover.";

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    // "The cat" chasing is one cat (repairs batch: Instances), cat0, where one was made.
    private static Link Chase(UKS store, string from, string to) =>
        store.GetLink(Thing(store, from), store.Labeled("was.chases"), Thing(store, to));

    private static Thought Thing(UKS store, string label) => store.Labeled(label + "0") ?? store.Labeled(label);

    [Fact]
    public void AnExplainedSentenceTeachesATemplate()
    {
        var (store, module) = FreshInterpreter();

        module.Input(Sentence, rememberUnknownWords: true);
        Assert.Equal("I don't understand. Can you say it another way?", module.Answer);
        string report = module.Input(Explanation, rememberUnknownWords: true);

        Assert.StartsWith("Thanks, I understand now.", module.Answer);
        Assert.Contains("[learnedTemplate0->hasWords->^??.nounPhrase.learnedRole0 ??.actionVerb.learnedRole1 ??.nounPhrase.learnedRole2 w:then ??.nounPhrase.learnedRole3]", report);
        Link fido = Chase(store, "cat", "fido"), rover = Chase(store, "cat", "rover");
        Assert.NotNull(fido);
        Assert.NotNull(rover);
        // The template is captured weak and plastic; its facts record that it stated them.
        Thought template = store.Labeled("learnedTemplate0");
        Assert.Equal(0.25f, template.Weight, 3);
        Assert.True(template.IsPlastic);
        Assert.NotNull(fido.HasLink(store.Labeled("statedBy"), template));
    }

    [Fact]
    public void ABlankLineDropsTheSentenceWaitingToBeExplained()
    {
        var (store, module) = FreshInterpreter();

        module.Input(Sentence, rememberUnknownWords: true);
        module.Input("", rememberUnknownWords: true);
        Assert.Equal("OK, never mind.", module.Answer);
        // Read as a new statement, not as a (partial) explanation of the sentence.
        string report = module.Input("The cat chased Fido.", rememberUnknownWords: true);
        Assert.True(module.Answer.StartsWith("OK."), module.Answer + "\n\n" + report);
        Assert.NotNull(Chase(store, "cat", "fido"));
        Assert.Null(store.Labeled("learnedTemplate0"));
        // With nothing waiting, a blank line asks for a sentence as before.
        module.Input("   ", rememberUnknownWords: true);
        Assert.Equal("Enter a sentence.", module.Answer);
    }

    [Theory]
    [InlineData("[cat->was.chases->fido] [cat->was.chases->rover]")]
    [InlineData("[cat→was.chases.!→fido]\n[cat→was.chases.!→rover]")]
    public void ASentenceCanBeExplainedWithRelationships(string relationships)
    {
        var (store, module) = FreshInterpreter();

        module.Input(Sentence, rememberUnknownWords: true);
        string report = module.Input(relationships, rememberUnknownWords: true);

        Assert.True(module.Answer.StartsWith("Thanks, I understand now."), module.Answer + "\n\n" + report);
        Assert.Contains("[learnedTemplate0->hasWords->^??.nounPhrase.learnedRole0 ??.actionVerb.learnedRole1 ??.nounPhrase.learnedRole2 w:then ??.nounPhrase.learnedRole3]", report);
        Assert.NotNull(Chase(store, "cat", "fido"));
        Assert.NotNull(Chase(store, "cat", "rover"));
        // The learned template reads a new sentence of the same form.
        module.Input("The dog chased Fido then Rover.", rememberUnknownWords: true);
        Assert.StartsWith("OK.", module.Answer);
        Assert.NotNull(Chase(store, "dog", "rover"));
    }

    [Theory]
    [InlineData("[cat->was.chases->fiddo]", "Your explanation mentions fiddo")]
    [InlineData("[cat->was.chases->fido] cat", "Expected a relationship like [fido->is-a->dog] at \"cat\".")]
    [InlineData("[cat->was.chases fido]", "Expected \"->\" at \"]\".")]
    public void UnusableRelationshipsSaySoAndTheSentenceStillWaits(string relationships, string answer)
    {
        var (store, module) = FreshInterpreter();

        module.Input(Sentence, rememberUnknownWords: true);
        module.Input(relationships, rememberUnknownWords: true);
        Assert.StartsWith(answer, module.Answer);
        Assert.Null(Chase(store, "cat", "fido"));

        // Still waiting: a correct explanation is taken next.
        module.Input("[cat->was.chases->fido] [cat->was.chases->rover]", rememberUnknownWords: true);
        Assert.StartsWith("Thanks, I understand now.", module.Answer);
    }

    [Fact]
    public void RelationshipsWithNoSentenceWaitingSaySo()
    {
        var (_, module) = FreshInterpreter();
        module.Input("[fido->is-a->dog]", rememberUnknownWords: true);
        Assert.Equal("Relationships explain a sentence I didn't understand, and none is waiting.", module.Answer);
    }

    // A rival template for the same words, meaning something else: the chase reversed.
    private static Thought DefineRival(UKS store, float weight)
    {
        Thought rival = store.GetOrAddThought("rivalTemplate", "template");
        store.ProcessSingleLine("[rivalTemplate->hasWords->^??.nounPhrase.learnedRole0 ??.actionVerb.learnedRole1 ??.nounPhrase.learnedRole2 w:then ??.nounPhrase.learnedRole3]");
        store.ProcessSingleLine("[rivalTemplate->means->[??.nounPhrase.learnedRole2->??.actionVerb.learnedRole1->??.nounPhrase.learnedRole0]]");
        rival.Weight = weight;
        return rival;
    }

    [Fact]
    public void RivalReadingsCompeteByWeightAndOnlyTheWinnerIsActedOn()
    {
        var (store, module) = FreshInterpreter();
        module.Input(Sentence, rememberUnknownWords: true);
        module.Input(Explanation, rememberUnknownWords: true);
        Thought learned = store.Labeled("learnedTemplate0");
        Thought rival = DefineRival(store, 0.5f);

        string report = module.Input("The dog chased Fido then the cat.", rememberUnknownWords: true);

        Assert.Contains("Competing readings", report);
        Assert.NotNull(Chase(store, "fido", "dog"));
        Assert.Null(Chase(store, "dog", "fido"));      // the losing reading is not acted on
        Assert.Equal(0.75f, rival.Weight, 3);          // the winner succeeded and is strengthened
        Assert.Equal(0.25f, learned.Weight, 3);        // losing costs nothing
    }

    [Fact]
    public void TheStrongerTemplateWinsWhicheverItIs()
    {
        var (store, module) = FreshInterpreter();
        module.Input(Sentence, rememberUnknownWords: true);
        module.Input(Explanation, rememberUnknownWords: true);
        Thought learned = store.Labeled("learnedTemplate0");
        DefineRival(store, 0.5f);
        learned.Weight = 0.6f;

        module.Input("The dog chased Fido then the cat.", rememberUnknownWords: true);

        Assert.NotNull(Chase(store, "dog", "fido"));
        Assert.Null(Chase(store, "fido", "dog"));
        Assert.Equal(0.8f, learned.Weight, 3);
        Assert.False(learned.IsPlastic);               // strong enough to consolidate
    }

    [Fact]
    public void SeveralSentencesInOneInputAreReadInTurn()
    {
        var (store, module) = FreshInterpreter();

        module.Input(Explanation, rememberUnknownWords: true);

        Assert.Equal("OK. OK.", module.Answer);
        Assert.NotNull(Chase(store, "cat", "fido"));
        Assert.NotNull(Chase(store, "cat", "rover"));
    }

    [Fact]
    public void TheSameWordsRepunctuatedAreReadAsNewNotAsAnExplanation()
    {
        var (store, module) = FreshInterpreter();

        module.Input("the cat chased fido the cat chased rover", rememberUnknownWords: true);
        Assert.Equal("I don't understand. Can you say it another way?", module.Answer);
        module.Input("the cat chased fido. the cat chased rover", rememberUnknownWords: true);

        Assert.Equal("OK. OK.", module.Answer);
        Assert.Null(store.Labeled("learnedTemplate0"));
        Assert.Equal(1f, Chase(store, "cat", "rover").Weight, 3);
    }

    [Fact]
    public void StatementsMadeInOneSentenceAreConjoined()
    {
        var (store, module) = FreshInterpreter();
        module.Input(Sentence, rememberUnknownWords: true);
        module.Input(Explanation, rememberUnknownWords: true);

        Link fido = Chase(store, "cat", "fido"), rover = Chase(store, "cat", "rover");
        Thought conjoined = store.Labeled("conjoinedWith");

        Assert.NotNull(store.GetLink(fido, conjoined, rover));
        Assert.NotNull(store.GetLink(rover, conjoined, fido)); // conjoinedWith is commutative
    }

    [Fact]
    public void TheLearnedTemplateGeneralizesAndGrowsStrongerWithUse()
    {
        var (store, module) = FreshInterpreter();
        module.Input(Sentence, rememberUnknownWords: true);
        module.Input(Explanation, rememberUnknownWords: true);

        module.Input("The dog chased Fido then the cat.", rememberUnknownWords: true);
        Assert.Equal("OK. (I'm still learning sentences like this one.)", module.Answer);
        Assert.NotNull(Chase(store, "dog", "cat"));
        module.Input("Fido chased the cat then the dog.", rememberUnknownWords: true);
        Assert.Equal("OK. (I'm still learning sentences like this one.)", module.Answer);
        module.Input("The cat chased the dog then Fido.", rememberUnknownWords: true);

        Assert.Equal("OK.", module.Answer);
    }

    [Fact]
    public void AnExplanationThatLeavesSomethingOutSaysWhat()
    {
        var (store, module) = FreshInterpreter();
        module.Input(Sentence, rememberUnknownWords: true);

        module.Input("The cat chased Fido.", rememberUnknownWords: true);
        Assert.Equal("Your explanation doesn't mention \"rover\". Can you say it another way?", module.Answer);
        Assert.Null(Chase(store, "cat", "fido"));

        // Still waiting for the explanation.
        module.Input(Explanation, rememberUnknownWords: true);
        Assert.StartsWith("Thanks, I understand now.", module.Answer);
    }

    [Theory]
    // Shares nothing with the sentence: a new statement.
    [InlineData("Dogs have tails.", "OK.")]
    // A question is a question.
    [InlineData("Is Fido brown?", "Fido is brown.")]
    public void AnInputThatIsNotAnExplanationIsReadAsNew(string input, string answer)
    {
        var (store, module) = FreshInterpreter();
        module.Input(Sentence, rememberUnknownWords: true);

        module.Input(input, rememberUnknownWords: true);

        Assert.Equal(answer, module.Answer);
        Assert.Null(store.Labeled("learnedTemplate0"));
    }

    [Fact]
    public void UndoForgetsTheLearnedTemplateAndWhatItStated()
    {
        var (store, module) = FreshInterpreter();
        module.Input(Sentence, rememberUnknownWords: true);
        module.Input(Explanation, rememberUnknownWords: true);

        module.UndoLastInput();

        Assert.Null(store.Labeled("learnedTemplate0"));
        // "Rover" stays only as a word heard and not read (the sentence was kept as learning material before it
        // was explained: SOFT_FAILURE.md): no class, no meaning.
        Assert.True(store.Labeled("w:rover") is not Thought rover || rover.HasAncestor("unknownWordType") && rover.GetTargetOfFirstLinkOfType("means") is null,
            string.Join(" ", store.Labeled("w:rover")?.LinksTo.Select(link => link.LinkType?.Label + "->" + link.To?.Label) ?? []));
        Assert.Null(Chase(store, "cat", "fido"));
        module.Input(Sentence, rememberUnknownWords: true);
        Assert.Equal("I don't understand. Can you say it another way?", module.Answer);
    }

    // A question read wrongly ("live" guessed to be a motion verb, as in "Where did Fido go?") is
    // corrected by relationships typed next, in which ?? stands for what is asked. The learned
    // template asks: it answers, and states nothing. "live", which the relationships don't mention,
    // stays in the template as a word: it says "located". The guess no longer wins (Guesses).
    [Theory]
    [InlineData("[fido->located->??]")]
    [InlineData("[Fido→located.?→??]")]
    public void AQuestionReadWronglyCanBeCorrectedWithRelationships(string relationships)
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is outside.", rememberUnknownWords: true);
        module.Input("Rover is inside.", rememberUnknownWords: true);

        module.Input("Where does Fido live?", rememberUnknownWords: true);
        module.Input("no", rememberUnknownWords: true);  // "live" is not "like"
        string report = module.Input(relationships, rememberUnknownWords: true);

        Assert.True(module.Answer.StartsWith("Thanks, I understand now."), module.Answer + "\n\n" + report);
        Assert.Contains("outside", module.Answer);
        Assert.Contains("[learnedTemplate0->hasWords->^w:where w:does ??.nounPhrase.learnedRole0 w:live]", report);
        Assert.Contains("[learnedTemplate0->means->[??.nounPhrase.learnedRole0->located.?->??]]", report);
        Assert.True(store.Labeled("learnedTemplate0").HasProperty(store.Labeled("asksQuestion")));

        module.Input("Where does Rover live?", rememberUnknownWords: true);
        Assert.Contains("inside", module.Answer);
        Assert.DoesNotContain("outside", module.Answer);
    }

    // A question not understood at all is explained by a question that is.
    [Fact]
    public void AQuestionCanBeExplainedByAQuestion()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is outside.", rememberUnknownWords: true);

        module.Input("Fido is where?", rememberUnknownWords: true);
        Assert.Equal("I don't understand. Can you say it another way?", module.Answer);
        string report = module.Input("Where is Fido?", rememberUnknownWords: true);

        Assert.True(module.Answer.StartsWith("Thanks, I understand now."), module.Answer + "\n\n" + report);
        Assert.Contains("outside", module.Answer);
        Assert.Contains("[learnedTemplate0->means->[??.nounPhrase.learnedRole0->located.?->??]]", report);
    }

    // A statement read wrongly and kept must be undone before relationships can correct it.
    [Fact]
    public void AKeptStatementIsUndoneBeforeItIsCorrected()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is green.", rememberUnknownWords: true);

        module.Input("[fido->is->brown]", rememberUnknownWords: true);
        Assert.Equal("\"Fido is green.\" stated something. Undo it first, then give the relationships again.", module.Answer);
        module.UndoLastInput();
        module.Input("[fido->is->brown]", rememberUnknownWords: true);
        Assert.StartsWith("Your explanation mentions brown", module.Answer);
    }

    [Fact]
    public void AYesNoQuestionCanBeExplainedWithRelationships()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is outside.", rememberUnknownWords: true);

        module.Input("Does Fido live outside?", rememberUnknownWords: true);
        module.Input("no", rememberUnknownWords: true);  // "live" is not "like"
        string report = module.Input("[fido->located->outside]", rememberUnknownWords: true);

        Assert.True(module.Answer.StartsWith("Thanks, I understand now."), module.Answer + "\n\n" + report);
        Assert.Contains("[learnedTemplate0->means->[??.nounPhrase.learnedRole0->located.?->??.locativeAdverb.learnedRole1]]", report);
        module.Input("Does Fido live inside?", rememberUnknownWords: true);
        Assert.Equal("No, Fido is outside.", module.Answer);
        Assert.Null(store.GetLink(store.Labeled("fido"), store.Labeled("located"), store.Labeled("inside")));
    }

    // A word the explanation doesn't mention may say what the explanation's relationship type says,
    // if no other word in the sentence does: "pursued" says chases.
    [Fact]
    public void AnUnmentionedWordCanSayTheRelationshipType()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido pursued the cat.", rememberUnknownWords: true);

        string report = module.Input("[fido->was.chases->cat]", rememberUnknownWords: true);

        Assert.True(module.Answer.StartsWith("Thanks, I understand now."), module.Answer + "\n\n" + report);
        module.Input("The dog pursued Fido.", rememberUnknownWords: true);
        Assert.StartsWith("OK.", module.Answer);
        Assert.NotNull(Chase(store, "dog", "fido"));
    }

    // Neither sentence punctuated: the explanation's meaning says the waiting sentence was a question.
    [Fact]
    public void AnUnpunctuatedQuestionIsExplainedByAnUnpunctuatedQuestion()
    {
        var (_, module) = FreshInterpreter();
        module.Input("Fido is in the yard.", rememberUnknownWords: true);
        module.Input("where is fido now", rememberUnknownWords: true);
        Assert.Equal("I don't understand. Can you say it another way?", module.Answer);

        module.Input("where is fido", rememberUnknownWords: true);
        Assert.StartsWith("Thanks, I understand now.", module.Answer);
        module.Input("where is fido now", rememberUnknownWords: true);
        Assert.Contains("yard", module.Answer);
    }
}
