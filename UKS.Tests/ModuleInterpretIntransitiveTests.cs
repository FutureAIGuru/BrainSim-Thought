using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Relationships with no target ([fido→reads.can]): "Fido can read", "Fido sleeps" (intransitivePredicate), negated
/// and asked, and the UKS query answering a question with no target.
/// </summary>
public class ModuleInterpretIntransitiveTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretIntransitiveTests(ITestOutputHelper output) => this.output = output;

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    [Fact]
    public void AVerbWithNoObjectIsARelationshipWithNoTarget()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Fido can read.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Assert.NotNull(store.GetLink(store.Labeled("fido"), store.Labeled("reads.can"), default));
        module.NewInput("Can Fido read?", rememberUnknownWords: true);
        Assert.Equal("Fido can read.", module.Answer);

        module.NewInput("Fido sleeps.", rememberUnknownWords: true);
        module.NewInput("Does Fido sleep?", rememberUnknownWords: true);
        Assert.Equal("Fido sleeps.", module.Answer);
    }

    [Theory]
    [InlineData("Rover can't read.")]
    [InlineData("Rover cannot read.")]
    [InlineData("Rover can not read.")]
    public void AVerbWithNoObjectIsNegated(string sentence)
    {
        var (store, module) = FreshInterpreter();
        module.NewInput(sentence, rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Assert.NotNull(store.GetLink(store.Labeled("rover"), store.Labeled("reads.can.NOT"), default));
        string report = module.NewInput("Can Rover read?", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.StartsWith("No", module.Answer);
    }

    [Fact]
    public void AQuestionWithNoTargetIsAnsweredByAnyTarget()
    {
        var (_, module) = FreshInterpreter();
        module.NewInput("Fido reads books.", rememberUnknownWords: true);
        module.NewInput("Does Fido read?", rememberUnknownWords: true);
        Assert.Equal("Fido reads a book.", module.Answer);
    }

    [Fact]
    public void TheStoreAnswersAQuestionWithNoTarget()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        store.AddStatement("dog", "barks", default);
        store.AddStatement("fido", "is-a", "dog");
        // Inherited like any link.
        Assert.Contains(store.GetAttributes("fido"), link => link.LinkType?.Label == "barks" && link.To is null);
        var asked = new Link(store.Labeled("fido"), store.GetOrAddThought("barks.?"), null);
        store.Labeled("barks.?")!.AddParent(store.Labeled("barks")!);
        store.Labeled("barks.?")!.AddParent(store.Labeled("?")!);
        Assert.Single(store.ApplyTestOrSetAction(asked));
    }
}
