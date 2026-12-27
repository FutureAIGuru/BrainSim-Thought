using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// The dialog's two inputs: NewInput (the English input box) is always a sentence of its own; Add (the
/// Added box, below the answer) explains or corrects the last input and is never read as a new sentence.
/// </summary>
public class ModuleInterpretAddedInputTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretAddedInputTests(ITestOutputHelper output) => this.output = output;

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private static bool Stored(UKS store, string from, string type, string to) =>
        store.GetLink(store.Labeled(from), store.Labeled(type), store.Labeled(to)) is not null;

    [Fact]
    public void AddedInputThatExplainsNothingLeavesTheSentenceWaiting()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Fido pursued the cat.", rememberUnknownWords: true);
        string report = module.Add("Rover is brown.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Equal("That doesn't explain \"Fido pursued the cat.\". Can you say it another way?", module.Answer);
        Assert.True(module.WaitsForExplanation);
        Assert.False(Stored(store, "rover", "is", "brown"));  // not read as a statement of its own

        module.Add("Fido chased the cat.", rememberUnknownWords: true);
        Assert.StartsWith("Thanks, I understand now.", module.Answer);
    }
}
