using BrainSimulator.Modules;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// No match is not proof of falsity, so a yes/no question with no answer is answered "no" only when
/// a known fact rules it out: one exclusive with it (a location, since location isExclusive) or its
/// negation. Otherwise it stays "I don't know." A question about the past is never ruled out by the
/// present.
/// </summary>
public class ModuleInterpretRefutationTests
{
    private static ModuleInterpret FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return module;
    }

    [Theory]
    [InlineData("Fido is in the yard.", "Is Fido in the yard?", "Fido is in the yard.")]
    [InlineData("Fido is in the yard.", "Is Fido in the doghouse?", "No, Fido is in a yard.")]
    [InlineData("Fido is in the yard.", "Was Fido in the doghouse?", "I don't know.")]
    [InlineData("Fido is outside.", "Is Fido outside?", "Fido is outside.")]
    [InlineData("Fido is outside.", "Is Fido inside?", "No, Fido is outside.")]
    [InlineData("Fido is not brown.", "Is Fido brown?", "No, Fido is not brown.")]
    [InlineData("Fido is not brown.", "Is Fido black?", "I don't know.")]
    public void AKnownFactRulesOutAYesNoQuestion(string fact, string question, string answer)
    {
        var module = FreshInterpreter();
        module.Input(fact, rememberUnknownWords: true);
        module.Input(question, rememberUnknownWords: true);
        Assert.Equal(answer, module.Answer);
    }
}
