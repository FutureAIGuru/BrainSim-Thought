using BrainSimulator.Modules;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

// Naming a thing known by a description: "The black dog is named Rover" (namingTemplate, namedAs),
// "... is called Rover", and "The black dog is Rover" (an is-a to a proper noun is a name).
public class ModuleInterpretNamingTests
{
    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    [Theory]
    [InlineData("The black dog is named Rover.")]
    [InlineData("The black dog is called Rover.")]
    [InlineData("the black dog is named rover")]
    [InlineData("The black dog is Rover.")]
    public void ANameMakesTheDescribedThingTheOneTheNameMeans(string naming)
    {
        var (store, module) = FreshInterpreter();
        module.Input("The black dog.", rememberUnknownWords: true);
        Assert.NotNull(store.Labeled("dog0"));

        module.Input(naming, rememberUnknownWords: true);

        Assert.Equal("OK.", module.Answer);
        Assert.Null(store.Labeled("dog0"));
        Thought rover = store.Labeled("rover");
        Assert.Contains(store.Labeled("dog"), rover.Parents);
        Assert.NotNull(store.GetLink(rover, store.Labeled("is"), store.Labeled("black")));
        Thought word = store.Labeled("w:rover");
        Assert.Contains(store.Labeled("properNoun"), word.Parents);
        Assert.Same(rover, word.GetTargetOfFirstLinkOfType("means"));
        // A proper noun is capitalized in answers.
        module.Input("What color is Rover?", rememberUnknownWords: true);
        Assert.Equal("Rover is black.", module.Answer);
    }

    [Fact]
    public void UndoTakesTheNameBack()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The black dog.", rememberUnknownWords: true);
        module.Input("The black dog is named Rover.", rememberUnknownWords: true);

        module.UndoLastInput();

        Assert.NotNull(store.Labeled("dog0"));
        // "Rover" stays only as a word heard (the sentence's record), naming nothing.
        Assert.True(store.Labeled("w:rover").HasAncestor("unknownWordType"));
        Assert.NotSame(store.Labeled("dog0"), store.Labeled("w:rover").GetTargetOfFirstLinkOfType("means"));
    }

    [Fact]
    public void ANameInUseOrAThingWithoutADescriptionIsNotNamed()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is a dog.", rememberUnknownWords: true);
        module.Input("The black dog.", rememberUnknownWords: true);

        // Fido is known, and nothing known keeps the black dog from being Fido (brown doesn't exclude black until that
        // is learned), so it is Fido (repairs batch: Senses.cs, Merge); a horse would be a second Felix.
        module.Input("The black dog is Fido.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Assert.Null(store.Labeled("dog0"));
        Assert.NotNull(store.GetLink(store.Labeled("fido"), store.Labeled("is"), store.Labeled("black")));

        // Fido has a name already.
        module.Input("Fido is called Spot.", rememberUnknownWords: true);
        Assert.StartsWith("I can only name something I know by a description", module.Answer);
        Assert.True(store.Labeled("w:spot") is not Thought spot || spot.HasAncestor("unknownWordType"));
    }
}
