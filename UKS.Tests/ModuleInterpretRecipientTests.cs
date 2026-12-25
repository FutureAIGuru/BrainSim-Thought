using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

// Indirect objects (2026-12-22): the recipient is linked to the event, nested like a place
// ([[abrams->was.hands->cigarette]->recipient->browne]), as UKSWeb's demos link [[fido->plays->outside]->using->frisbee].
public class ModuleInterpretRecipientTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretRecipientTests(ITestOutputHelper output) => this.output = output;

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private static string Executed(string report) =>
        report.IndexOf("Executed relationships") is int i and >= 0 ? report[i..] : "";

    [Theory]
    [InlineData("Abrams handed the cigarette to Browne.")]
    [InlineData("Abrams handed Browne the cigarette.")]
    public void TheRecipientIsLinkedToTheEvent(string sentence)
    {
        var (_, module) = FreshInterpreter();
        string executed = Executed(module.NewInput(sentence, rememberUnknownWords: true));
        output.WriteLine(executed);
        Assert.Equal("OK.", module.Answer);
        Assert.Contains("[abrams→was.hands→cigarette0]", executed);
        Assert.Contains("[[abrams→was.hands→cigarette0]→recipient→browne]", executed);
        Assert.DoesNotContain("located", executed);
    }

    [Fact]
    public void ToAPlaceIsStillADestination()
    {
        // Both readings cover the sentence; located expects a location, so the destination wins, and only it is
        // stated (an inner reading that gets its meaning a round later replaces the earlier one's).
        var (_, module) = FreshInterpreter();
        string executed = Executed(module.NewInput("Fido chased the cat to the yard.", rememberUnknownWords: true));
        output.WriteLine(executed);
        Assert.Contains("[[fido→was.chases→cat0]→located→yard]", executed);
        Assert.DoesNotContain("recipient", executed);

        executed = Executed(module.NewInput("Fido went to the yard.", rememberUnknownWords: true));
        Assert.Contains("[fido→was.goes→yard]", executed);
        Assert.DoesNotContain("recipient", executed);
    }
}
