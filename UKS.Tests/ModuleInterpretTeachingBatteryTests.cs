using System.Linq;
using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Teaching exchanges of many shapes: a sentence that is not understood (or is read wrongly and
/// stated nothing), its explanation in sentences or relationships, and a new sentence of the same
/// shape that the learned template must read. Each new word in the taught sentence is either
/// mentioned by the explanation or says the relationship type nothing else in the sentence says.
/// </summary>
public class ModuleInterpretTeachingBatteryTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretTeachingBatteryTests(ITestOutputHelper output) => this.output = output;

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    // A new sentence of the taught shape states the expected fact (from|type|to).
    [Theory]
    // New verbs for known relationships, taught by a sentence or by relationships.
    [InlineData("Fido pursued the cat.", "Fido chased the cat.", "The dog pursued Rover.", "dog|was.chases|rover")]
    [InlineData("Fido pursued the cat.", "[fido->was.chases->cat]", "The dog pursued Rover.", "dog|was.chases|rover")]
    [InlineData("Fido feels happy.", "Fido is happy.", "Rover feels sad.", "rover|is|sad")]
    [InlineData("Fido became hungry.", "Fido is hungry.", "The cat became sleepy.", "cat|is|sleepy")]
    // New relationship types.
    // (A new verb alone, "The cat fears Fido", needs no teaching: NewVerbsNeedNoTeaching.)
    [InlineData("Fido is taller than the cat.", "[fido->taller->cat]", "The dog is taller than Rover.", "dog|taller|rover")]
    [InlineData("Fido never chases cats.", "[fido->chases.not->cat]", "Rover never chases dogs.", "rover|chases.not|dog")]
    // Other ways of saying is-a.
    [InlineData("Fido is one of the dogs.", "Fido is a dog.", "Rover is one of the cats.", "rover|is-a|cat")]
    [InlineData("Cats are animals too.", "Cats are animals.", "Dogs are animals too.", "dog|is-a|animal")]
    // Several statements in one sentence.
    [InlineData("Fido then Rover chased the cat.", "Fido chased the cat. Rover chased the cat.", "The dog then the cat chased Fido.", "cat|was.chases|fido")]
    // "Fido gave the cat a ball." is no longer taught: indirect objects are read (ModuleInterpretRecipientTests).
    public void ATaughtStatementShapeReadsNewSentences(string sentence, string explanation, string next, string fact)
    {
        var (store, module) = FreshInterpreter();
        module.Input(sentence, rememberUnknownWords: true);
        if (module.AsksYesOrNo) module.Input("no", rememberUnknownWords: true);  // "became" is not "because"
        string report = module.Input(explanation, rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.True(module.Answer.StartsWith("Thanks, I understand now."), module.Answer + "\n\n" + report);

        report = module.Input(next, rememberUnknownWords: true);
        output.WriteLine(report);
        string[] parts = fact.Split('|');
        Assert.True(store.GetLink(Thing(store, parts[0]), store.Labeled(parts[1]), Thing(store, parts[2])) is not null,
            $"Expected [{fact}] from \"{next}\": {module.Answer}\n\n{report}");
    }

    // "The dog" doing or done to is one dog (repairs batch: Instances), dog0, where one was made.
    private static Thought Thing(UKS store, string label) => store.Labeled(label + "0") ?? store.Labeled(label);

    // A new verb in a template's verb place is a verb: understood at once, its relationship its own, and
    // the next sentence uses it (SOFT_FAILURE.md, new verbs).
    [Theory]
    [InlineData("The cat fears Fido.", "cat|fears|fido", "The dog fears the cat.", "dog|fears|cat")]
    [InlineData("Fido wants a ball.", "fido|wants|ball", "Rover wants a bone.", "rover|wants|bone")]
    public void NewVerbsNeedNoTeaching(string sentence, string fact, string next, string nextFact)
    {
        var (store, module) = FreshInterpreter();
        module.Input(sentence, rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        foreach (string expected in new[] { fact, nextFact })
        {
            if (expected == nextFact) module.Input(next, rememberUnknownWords: true);
            string[] parts = expected.Split('|');
            Assert.True(store.GetLink(Thing(store, parts[0]), store.Labeled(parts[1]), Thing(store, parts[2])) is not null, $"Expected [{expected}]: {module.Answer}");
        }
    }

    // A question shape, taught by relationships in which ?? is what is asked, answers new questions.
    // ("Who chased Fido?" is read without teaching now: ModuleInterpretQuestionTests.)
    [Theory]
    // ("Where does Fido sleep?" is read now: where the sleeping is, intransitivePredicate.)
    // ("Where does Fido like to sleep?" is read now too: an infinitive complement, infinitivePredicate.)
    [InlineData("Fido is outside.", "Where does Fido tend to be?", "[fido->located->??]", "Rover is inside.", "Where does Rover tend to be?", "inside")]
    public void ATaughtQuestionShapeAnswersNewQuestions(string fact, string question, string explanation, string newFact, string newQuestion, string answer)
    {
        var (_, module) = FreshInterpreter();
        module.Input(fact, rememberUnknownWords: true);
        module.Input(question, rememberUnknownWords: true);
        string report = module.Input(explanation, rememberUnknownWords: true);
        Assert.True(module.Answer.StartsWith("Thanks, I understand now."), module.Answer + "\n\n" + report);

        module.Input(newFact, rememberUnknownWords: true);
        module.Input(newQuestion, rememberUnknownWords: true);
        Assert.Contains(answer, module.Answer.ToLowerInvariant());
    }
}
