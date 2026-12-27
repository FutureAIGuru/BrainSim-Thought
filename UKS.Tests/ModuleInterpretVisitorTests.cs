using BrainSimulator.Modules;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// What a visitor to a language lab tries first (2026-12-25): answers that are right and said as sentences (never a raw
/// relationship), greetings, names, and requests ("Tell me about Fido", "Name some dogs").
/// </summary>
public class ModuleInterpretVisitorTests
{
    private static ModuleInterpret NewModule()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return module;
    }

    [Fact]
    public void CountingStoresNothing()
    {
        ModuleInterpret module = NewModule();
        module.NewInput("Rover is a dog.", rememberUnknownWords: true);
        int known = module.theUKS.Labeled("world")!.LinksTo.Count;
        module.NewInput("How many dogs are there?", rememberUnknownWords: true);
        Assert.Equal("There are 2 dogs.", module.Answer);
        Assert.Equal(known, module.theUKS.Labeled("world")!.LinksTo.Count);
        module.NewInput("Spot is a dog.", rememberUnknownWords: true);
        module.NewInput("How many dogs are there?", rememberUnknownWords: true);
        Assert.Equal("There are 3 dogs.", module.Answer);
    }

    [Fact]
    public void ARequestStoresNothing()
    {
        ModuleInterpret module = NewModule();
        module.NewInput("Fido is a dog.", rememberUnknownWords: true);
        Thought fido = module.theUKS.Labeled("fido")!;
        int known = fido.LinksTo.Count;
        foreach (string request in new[] { "Tell me about Fido.", "Name some dogs.", "Hello." }) module.NewInput(request, rememberUnknownWords: true);
        Assert.Equal(known, fido.LinksTo.Count);
        Assert.Null(module.theUKS.Labeled("describedBy.!"));
    }
}
