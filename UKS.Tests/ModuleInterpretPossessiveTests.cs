using System.Linq;
using BrainSimulator.Modules;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// A possessive is an inflection like a contraction (Inflections.txt): "Fido's" is fido and the
/// possessive marker w:'s, "dogs'" is dogs and w:'s. The possessive phrase picks out the thing owned
/// ("Fido's collar": one collar, owned by Fido, stored as [fido->owns->collar0]), made if there is
/// none, and answers say it back. "the" or a possessive with a plural picks out a group: "the dog's
/// bowls" a group of bowls owned by one dog, "the dogs' bowls" the bowls of a group of dogs.
/// Also here: a name is recognized by its capital letter, and a sentence typed without its question
/// mark is a question if its explanation asks.
/// </summary>
public class ModuleInterpretPossessiveTests
{
    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    // The thing the owner has by a relationship (owns, has): a made child of the class.
    private static Thought Owned(Thought owner, string kind, string type = "owns") =>
        owner.LinksTo.Where(link => link.LinkType == owner.Store.Labeled(type))
            .Select(link => link.To).Single(thought => thought.HasAncestor(owner.Store.Labeled(kind)));
    private static Thought Owned(UKS store, string owner, string kind, string type = "owns") => Owned(store.Labeled(owner), kind, type);

    private static bool IsGroup(Thought thought) =>
        thought.LinksTo.Any(link => link.LinkType?.Label == "hasProperty" && link.To?.Label == "isGroup");

    // The one child of a class that is a group.
    private static Thought GroupOf(UKS store, string kind) =>
        store.Labeled(kind).Children.Single(IsGroup);

    [Fact]
    public void APossessivePicksOutTheThingOwned()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido's collar is red.", rememberUnknownWords: true);
        Thought collar = Owned(store, "fido", "collar");
        Assert.NotNull(store.GetLink(collar, store.Labeled("is"), store.Labeled("red")));

        module.Input("What color is Fido's collar?", rememberUnknownWords: true);
        Assert.Equal("Fido's collar is red.", module.Answer);
    }

    [Fact]
    public void AnUnknownOwnerTakesThePossessive()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Spot's ball is red.", rememberUnknownWords: true);
        Assert.NotNull(store.GetLink(Owned(store, "spot", "ball"), store.Labeled("is"), store.Labeled("red")));
    }

    // "dogs'": the apostrophe after a plural's s is the possessive, not a quote mark. "the dogs" is a
    // group of dogs, not dogs in general.
    [Fact]
    public void APluralPossessiveIsRead()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The dogs' bowl is small.", rememberUnknownWords: true);
        Assert.StartsWith("OK.", module.Answer);
        Thought dogs = GroupOf(store, "dog");
        Assert.NotNull(store.GetLink(Owned(dogs, "bowl"), store.Labeled("is"), store.Labeled("small")));
        Assert.Null(store.GetLink(store.Labeled("dog"), store.Labeled("owns"), Owned(dogs, "bowl")));
    }

    // "The dog's cats": the one dog there is (Fido) owns a group of cats. ("bowls" would be read as a
    // new word, not as the plural of one: unknown plurals are a known gap.)
    [Fact]
    public void ASingularOwnerOfPluralThingsOwnsAGroup()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The dog's cats are small.", rememberUnknownWords: true);
        Assert.StartsWith("OK.", module.Answer);
        Thought cats = Owned(store, "fido", "cat");
        Assert.True(IsGroup(cats));
        Assert.NotNull(store.GetLink(cats, store.Labeled("is"), store.Labeled("small")));

        module.Input("Are the dog's cats small?", rememberUnknownWords: true);
        Assert.Equal("Fido's cats are small.", module.Answer);
    }

    // A dog has feet, so the dogs' feet are theirs by has, not owns; that they were cold is said of
    // the group's feet only, not of dogs' feet in general.
    [Fact]
    public void AGroupsPartsAreItsOwn()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The dogs' feet were cold.", rememberUnknownWords: true);
        Assert.StartsWith("OK.", module.Answer);
        Thought feet = Owned(GroupOf(store, "dog"), "foot", "has");
        Assert.True(IsGroup(feet));
        Assert.NotNull(store.GetLink(feet, store.Labeled("was.is"), store.Labeled("cold")));
        Assert.Null(store.GetLink(store.Labeled("foot"), store.Labeled("was.is"), store.Labeled("cold")));

        module.Input("Were the dogs' feet cold?", rememberUnknownWords: true);
        Assert.Equal("The dogs' feet were cold.", module.Answer);
    }

    // A word capitalized away from the start of the sentence is a name.
    [Fact]
    public void ACapitalizedWordWithinTheSentenceIsAName()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido chases Rover.", rememberUnknownWords: true);
        Assert.True(store.Labeled("w:rover").HasAncestor(store.Labeled("properNoun")));
        Assert.Equal("Fido chases Rover.", module.GenerateSentence(
            store.GetLink(store.Labeled("fido"), store.Labeled("chases"), store.Labeled("rover"))));
    }

    // "does fido live outside", typed without "?": the explanation asks, so it is a question.
    [Fact]
    public void AnUnpunctuatedQuestionIsAQuestionIfItsExplanationAsks()
    {
        var (_, module) = FreshInterpreter();
        module.Input("Fido is outside.", rememberUnknownWords: true);
        module.Input("does fido live outside", rememberUnknownWords: true);
        module.Input("no", rememberUnknownWords: true);  // "live" is not "like"
        module.Input("[fido->located.?->outside]", rememberUnknownWords: true);
        Assert.Equal("Thanks, I understand now. Fido is outside.", module.Answer);
    }
}
