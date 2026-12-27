using BrainSimulator.Modules;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// The past is the UKS's history marker: "Fido was in the yard" means was.located, the type
/// UKS.History gives a displaced location, so a told past and a remembered one are one type and a
/// present-tense question leaves both out. A question about the past also reads what is remembered
/// (the events sequence, by order only), and "before" asks for the latest of it. "What color is
/// Fido?" asks for an answer of the class the noun names (the UKS's filterBy).
/// </summary>
public class ModuleInterpretHistoryTests
{
    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    [Fact]
    public void ThePastTenseIsTheHistoryMarker()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido was in the yard.", rememberUnknownWords: true);
        Link fact = store.GetLink(store.Labeled("fido"), store.Labeled("was.located"), store.Labeled("yard"));
        Assert.NotNull(fact);
        Assert.True(fact.LinkType.HasProperty("isHistorical"));
    }

    // A saved network's chases.past becomes was.chases, and the tenses add was.
    [Fact]
    public void ASavedNetworksPastIsRelabeled()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        store.AddStatement("pastTense", "addsMeaning", "past");
        store.AddStatement("fido", "chases.past", "cat");
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();

        Link chased = store.GetLink(store.Labeled("fido"), store.Labeled("was.chases"), store.Labeled("cat"));
        Assert.NotNull(chased);
        Assert.Null(store.Labeled("chases.past"));
        Assert.Equal("Fido chased a cat.", module.GenerateSentence(chased));
    }
}
