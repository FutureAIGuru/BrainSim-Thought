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
}
