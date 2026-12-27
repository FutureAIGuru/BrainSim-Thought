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
