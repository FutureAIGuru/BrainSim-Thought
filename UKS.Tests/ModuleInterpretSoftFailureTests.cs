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
