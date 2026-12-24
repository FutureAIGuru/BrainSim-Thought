using System.Linq;
using BrainSimulator.Modules;
using UKS.Agents;
using UKS.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Soft failure (BrainSimulator/Modules/Experimental/SOFT_FAILURE.md): a sentence no template reads is read with
/// small edits; one that still isn't read is kept as learning material, and shapes that repeat are found; a new
/// verb's relationship is kept as a guess; guesses are plastic links (PlasticityAgents).
/// </summary>
public class ModuleInterpretSoftFailureTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretSoftFailureTests(ITestOutputHelper output) => this.output = output;

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    // A noun read standing bare is learned to stand bare (a massNoun too): a fact about the word, not a template, so the
    // next sentence reads it as written. Only the noun the reading needed bare is learned.
    [Fact]
    public void ANounReadStandingBareIsLearnedToStandBare()
    {
        var (store, module) = FreshInterpreter();
        Thought massNoun = store.Labeled("massNoun");

        string report = module.Input("Fido is in yard.", rememberUnknownWords: true);

        Assert.Contains("Learned to stand without a determiner (now a massNoun): w:yard", report);
        Assert.True(store.Labeled("w:yard").HasAncestor(massNoun));
        Assert.False(store.Labeled("w:fido").HasAncestor(massNoun));
        module.Input("Rover is in yard.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
    }

    // A question typed with no closing punctuation may be read with edits ("what is cat" asks).
    [Fact]
    public void AnUnpunctuatedQuestionIsReadWithEdits()
    {
        var (_, module) = FreshInterpreter();

        module.Input("what is cat", rememberUnknownWords: true);

        Assert.Contains("(I read it as \"What is cat\".)", module.Answer);
        // Read as written from then on (cat now stands bare too), and said in a sentence.
        module.Input("what is cat", rememberUnknownWords: true);
        Assert.Equal("Cat is an animal.", module.Answer);
    }

    // Read with at most two edits: a word skipped, a word put in, a noun let stand without a determiner.
    [Theory]
    [InlineData("Fido is in yard.", "Fido is in yard", "fido|located|yard")]
    [InlineData("Cat black.", "Cat is black", "cat|is|black")]
    [InlineData("Dog chase cat.", "Dog chase cat", "dog|chases|cat")]
    [InlineData("Fido is is green.", "Fido is green", "fido|is|green")]
    [InlineData("Fido is in the the yard.", "Fido is in the yard", "fido|located|yard")]
    [InlineData("Yes, Fido is green.", "Fido is green", "fido|is|green")]
    [InlineData("Fido, he is green.", "Fido is green", "fido|is|green")]
    [InlineData("Fido went the yard.", "Fido went to the yard", "fido|was.goes|yard")]
    public void ASentenceNothingReadsIsReadWithEdits(string sentence, string readAs, string fact)
    {
        var (store, module) = FreshInterpreter();
        string report = module.Input(sentence, rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Equal($"OK. (I read it as \"{readAs}\".)", module.Answer);
        string[] parts = fact.Split('|');
        Assert.NotNull(store.GetLink(store.Labeled(parts[0]), store.Labeled(parts[1]), store.Labeled(parts[2])));
    }

    // A question is read as a question only if it ends with "?"; an edit never makes a statement a question.
    [Fact]
    public void AnEditedQuestionIsAQuestion()
    {
        var (_, module) = FreshInterpreter();
        module.Input("Fido brown?", rememberUnknownWords: true);
        Assert.Equal("Fido is brown. (I read it as \"Is Fido brown\".)", module.Answer);
    }

    // An edit is one uncertainty, guessing a new word's class another: a sentence with a new word isn't edited.
    // It is kept for learning instead, with the chunks that were read.
    [Fact]
    public void ASentenceWithANewWordIsKeptForLearning()
    {
        var (store, module) = FreshInterpreter();
        // ("Fido hops in the yard" is read now: a new verb with no object, intransitivePredicate.)
        string report = module.Input("Fido wants to hop.", rememberUnknownWords: true);
        Assert.Equal("I don't understand. Can you say it another way?", module.Answer);
        Assert.Contains("Kept for learning", report);
        Thought record = store.Labeled("Sentence").Children.Single(sentence => sentence.HasProperty("notUnderstood"));
        var chunks = store.FlattenSequence((SeqElement)record.GetTargetOfFirstLinkOfType("hasChunks")).Select(chunk => chunk.Label).ToList();
        Assert.Equal(["nounPhraseChunk", "w:wants", "w:to", "w:hop"], chunks);
    }

    // Sentences of one shape that aren't read are found to share it; what varies becomes a class.
    [Fact]
    public void KeptSentencesOfOneShapeShowAPattern()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido wants to hop.", rememberUnknownWords: true);
        module.Input("The cat wants to nap.", rememberUnknownWords: true);
        string report = module.Input("Fido wants to jump.", rememberUnknownWords: true);
        output.WriteLine(report);
        Thought pattern = Assert.Single(store.Labeled("discoveredPattern").Children);
        Assert.Equal(3, pattern.LinksTo.Count(link => link.LinkType?.Label == "evidence"));
        Thought verbs = Assert.Single(store.Labeled("discoveredClass").Children);
        Assert.Equal(["w:hop", "w:jump", "w:nap"], verbs.Children.Where(member => !UKS.IsWildcard(member)).Select(member => member.Label).Order());
        Assert.Contains("(3 sentences)", report);
    }

    // A new word in a template's verb place is a verb: the fact is stored as said, the relationship is its own
    // (learnedRelationship, what it is a kind of to come later), and its forms come from the rules, so other
    // forms of it say the same relationship.
    [Fact]
    public void ANewVerbIsLearnedWithItsForms()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido trusts the cat.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Link fact = store.GetLink(store.Labeled("fido"), store.Labeled("trusts"), store.Labeled("cat0"));
        Assert.NotNull(fact);
        Assert.False(fact.IsPlastic);
        Assert.True(store.Labeled("trusts").HasAncestor("learnedRelationship"));
        Thought verb = store.Labeled("w:trusts");
        Assert.True(verb.HasAncestor("actionVerb"));
        // Only the stem is stored, as BasicWords' verbs are; the rules make trusted and trusting.
        Assert.NotNull(verb.HasLink("hasPlural", "w:trust"));
        Assert.Null(store.Labeled("w:trusted"));
        Assert.Null(store.Labeled("w:trusting"));

        module.Input("Does Fido trust the cat?", rememberUnknownWords: true);
        Assert.Equal("Fido trusts the cat.", module.Answer);
        module.Input("Fido trusted the ball.", rememberUnknownWords: true);
        module.Input("Did Fido trust the ball?", rememberUnknownWords: true);
        Assert.Equal("Fido trusted the ball.", module.Answer);
    }

    // A new verb said with a relationship already known is taught as a way of saying it: the facts it stated
    // move to the known relationship, and its own goes.
    [Fact]
    public void ANewVerbExplainedAsAKnownRelationshipBecomesAWayOfSayingIt()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido pursued the cat.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        module.Input("Fido chased the cat.", rememberUnknownWords: true);
        Assert.StartsWith("Thanks, I understand now.", module.Answer);
        // "pursued" was read as the past of a new verb; it now means chases, and its fact moved, tense and all.
        Assert.NotNull(store.GetLink(store.Labeled("fido"), store.Labeled("was.chases"), store.Labeled("cat0")));
        Assert.Empty(store.Labeled("learnedRelationship").Children);
        module.Input("The dog pursued Rover.", rememberUnknownWords: true);
        Assert.NotNull(store.GetLink(store.Labeled("dog0"), store.Labeled("was.chases"), store.Labeled("rover")));
    }

    // A new verb is read by the words around it: a reading that also guesses another word's class rests on two
    // guesses and isn't taken; a noun after an article is no guess.
    [Theory]
    [InlineData("Please close the door.", false)]
    // ("tree" would now ask whether "true" was meant: the repairs batch added w:true.)
    [InlineData("The cat climbed the fence quickly.", false)]
    [InlineData("Fido found a bone.", true)]
    public void ANewVerbWithAnotherGuessIsNotTaken(string sentence, bool understood)
    {
        var (_, module) = FreshInterpreter();
        module.Input(sentence, rememberUnknownWords: true);
        Assert.Equal(understood ? "OK." : "I don't understand. Can you say it another way?", module.Answer);
    }

    // After a sentence not understood, a sentence about something else is read as itself, not as an explanation.
    [Fact]
    public void ASentenceAboutSomethingElseIsNotAnExplanation()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Mom gave Tim a cake.", rememberUnknownWords: true);
        module.Input("Fido found the ball.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Assert.NotNull(store.GetLink(store.Labeled("fido"), store.Labeled("was.finds"), store.Labeled("ball0")));
    }

    // An edit that made a sentence readable is learned (plastic), and fades where the word is read as written.
    [Fact]
    public void AnEditIsLearnedAndFades()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is is green.", rememberUnknownWords: true);
        Link learned = store.Labeled("w:is").HasLink("learnedEdit", "extraWord");
        Assert.NotNull(learned);
        Assert.Equal(0.1f, learned.Weight, 3);
        module.Input("Fido is brown.", rememberUnknownWords: true);
        Assert.Equal(0.09f, learned.Weight, 3);
    }
}

/// <summary>Learning by repetition for any link (UKS.Agents.PlasticityAgents).</summary>
public class PlasticityAgentTests
{
    private static UKS Store()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        return store;
    }

    [Fact]
    public void AGuessStartsLowAndStrengthensWhenSeenAgain()
    {
        UKS store = Store();
        Thought fido = store.GetOrAddThought("fido");
        Link link = store.Hypothesize(fido, "likes", "cat");
        Assert.True(link.IsPlastic);
        Assert.Equal(0.1f, link.Weight, 3);
        Assert.Same(link, store.Hypothesize(fido, "likes", "cat"));
        Assert.Equal(0.2f, link.Weight, 3);
    }

    [Fact]
    public void KnowledgeIsNeverChanged()
    {
        UKS store = Store();
        Thought fido = store.GetOrAddThought("fido");
        Link known = fido.AddLink("likes", "cat");
        store.Hypothesize(fido, "likes", "cat");
        store.Observe([], [known]);
        Assert.False(known.IsPlastic);
        Assert.Equal(1f, known.Weight);
    }

    [Fact]
    public void ARelevantMissDecaysAndAWeakGuessIsForgotten()
    {
        UKS store = Store();
        Thought fido = store.GetOrAddThought("fido");
        Link link = store.Hypothesize(fido, "likes", "cat");
        store.Observe([], [link]);
        Assert.Equal(0.09f, link.Weight, 3);
        for (int i = 0; i < 6; i++) store.Observe([], [link]);
        Assert.Null(fido.HasLink("likes", "cat"));
    }

    [Fact]
    public void OnceAGuessWinsItsWeakRivalsGo()
    {
        UKS store = Store();
        Thought word = store.GetOrAddThought("w:glorp");
        Link winner = store.Hypothesize(word, "means", "dog");
        Link rival = store.Hypothesize(word, "means", "cat");
        for (int i = 0; i < 8; i++) store.Observe([winner], [winner, rival]);
        Assert.True(winner.Weight >= 0.9f);
        Assert.Null(word.HasLink("means", "cat"));
        Assert.True(winner.IsPlastic);
    }
}
