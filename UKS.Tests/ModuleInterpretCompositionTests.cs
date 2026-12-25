using System.Linq;
using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Phrases that compose with every template instead of multiplying them (ModuleInterpret.Knowledge:
/// wordPhrase and its kin): a negated auxiliary, an auxiliary with its verb, "no" before a noun,
/// conjoined and stacked phrases, "to" a place. Each stands where a word of its head's class stands
/// (FitsClass), and what its other words add (a lent tense, "not", a modal) goes to the relationship
/// of the reading it is in (Lent). Contractions are read as the words they stand for.
/// </summary>
public class ModuleInterpretCompositionTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretCompositionTests(ITestOutputHelper output) => this.output = output;

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    // Each statement stores every expected fact (from|type|to).
    [Theory]
    // Negation, composed with each kind of template; contractions read as two words.
    [InlineData("Fido is not in the kitchen.", "fido|located.not|kitchen")]
    [InlineData("The cat is not chasing Fido.", "cat0|chases.ongoing.not|fido")]
    [InlineData("Fido isn't brown.", "fido|is.not|brown")]
    [InlineData("Fido wasn't brown.", "fido|was.is.not|brown")]
    [InlineData("Fido doesn't chase cats.", "fido|chases.not|cat")]
    [InlineData("Fido did not go outside.", "fido|was.goes.not|outside")]
    [InlineData("Fido can't chase the cat.", "fido|chases.can.not|cat0")]
    [InlineData("Fido cannot chase the cat.", "fido|chases.can.not|cat0")]
    [InlineData("Fido won't chase the cat.", "fido|chases.will.not|cat0")]
    // "no" before a noun negates the relationship: the same as the negated verb.
    [InlineData("No dogs chase cats.", "dog|chases.not|cat")]
    [InlineData("Dogs don't chase cats.", "dog|chases.not|cat")]
    [InlineData("No dogs can chase cats.", "dog|chases.can.not|cat")]
    [InlineData("Dogs can't chase cats.", "dog|chases.can.not|cat")]
    [InlineData("No cats are dogs.", "cat|is-a.not|dog")]
    // An auxiliary with its verb stands for the verb: tense, aspect and modals.
    [InlineData("Fido should play fetch.", "fido|plays.should|fetch")]
    [InlineData("Fido is going outside.", "fido|goes.ongoing|outside")]
    [InlineData("Fido has gone outside.", "fido|was.goes|outside")]
    [InlineData("Fido does chase cats.", "fido|chases|cat")]
    // The copula lends its tense where it supplies no relationship itself.
    [InlineData("Fido was in the yard.", "fido|was.located|yard")]
    [InlineData("Fido had a ball.", "fido|was.has|ball")]
    // Conjoined phrases: the relationship is meant of each conjunct.
    [InlineData("Fido chased the cat and the dog.", "fido|was.chases|cat0", "fido|was.chases|dog0")]
    [InlineData("Fido and the cat are in the kitchen.", "fido|located|kitchen", "cat|located|kitchen")]
    [InlineData("A dog is small and black.", "dog|is|small", "dog|is|black")]
    [InlineData("Fido and Rover are dogs.", "fido|is-a|dog", "rover|is-a|dog")]
    // Stacked adjectives describe one referent twice.
    [InlineData("Fido is a small brown dog.", "fido|is-a|dog", "fido|is|small", "fido|is|brown")]
    // "to" and a place stand where "outside" does.
    [InlineData("Fido goes to the yard.", "fido|goes|yard")]
    public void AComposedSentenceStatesItsFacts(string sentence, params string[] facts)
    {
        var (store, module) = FreshInterpreter();
        string report = module.Input(sentence, rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.StartsWith("OK.", module.Answer);
        foreach (string fact in facts)
        {
            string[] parts = fact.Split('|');
            Assert.True(store.GetLink(store.Labeled(parts[0]), store.Labeled(parts[1]), store.Labeled(parts[2])) is not null,
                $"Expected [{fact}] from \"{sentence}\".\n\n{report}");
        }
    }

    // Questions compose the same way.
    [Theory]
    [InlineData("Fido was in the yard.", "Was Fido in the yard?", "Fido was in the yard.")]
    [InlineData("Fido is not brown.", "Isn't Fido brown?", "Fido is not brown.")]
    [InlineData("Fido is not brown.", "Is Fido not brown?", "Fido is not brown.")]
    public void AComposedQuestionIsAnswered(string fact, string question, string answer)
    {
        var (_, module) = FreshInterpreter();
        module.Input(fact, rememberUnknownWords: true);
        module.Input(question, rememberUnknownWords: true);
        Assert.Equal(answer, module.Answer);
    }

    // After an auxiliary the verb must be inflected: "is chases" is not read as "is chasing".
    [Fact]
    public void AnAuxiliaryTakesOnlyAnInflectedVerb()
    {
        var (_, module) = FreshInterpreter();
        module.Input("The dog is chases the cat.", rememberUnknownWords: true);
        Assert.Equal("I don't understand. Can you say it another way?", module.Answer);
    }

    // "no dogs" says more than "dogs", so generation never uses it to say dogs.
    [Fact]
    public void GenerationDoesNotSayNoForTheNounItself()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Dogs chase cats.", rememberUnknownWords: true);
        module.Input("What do dogs do?", rememberUnknownWords: true);
        Assert.DoesNotContain("No ", module.Answer);
    }
}
