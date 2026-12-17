using BrainSimulator.Modules;
using Xunit;

namespace UKS.Tests;

// Questions read by templates added 2026-12-17 (Templates.txt): a modal fronting a question as do does,
// who or what as the subject or object, a modal before "be", the ongoing forms, why (the reason a rule
// gives) and how many (the number a relationship carries).
public class ModuleInterpretQuestionTests
{
    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private static string Say(ModuleInterpret module, string sentence)
    {
        module.Input(sentence, rememberUnknownWords: true);
        return module.Answer;
    }

    private static Link? Fact(UKS store, string from, string type, string to) =>
        store.GetLink(store.Labeled(from), store.Labeled(type), store.Labeled(to));

    [Fact]
    public void AModalFrontsAQuestionAsDoDoes()
    {
        var (store, module) = FreshInterpreter();

        // Nothing says Fido can: not known. Told, it is, and the answer says the modal ("can chase").
        Assert.Equal("I don't know.", Say(module, "Can Fido chase cats?"));
        Assert.Equal("OK.", Say(module, "Fido can chase cats."));
        Assert.NotNull(Fact(store, "fido", "chases.can", "cat"));
        Assert.Equal("Fido can chase cats.", Say(module, "Can Fido chase cats?"));
        // The modal carries the agreement: "dogs can chase", "Fido can chase".
        Assert.Equal("OK.", Say(module, "Dogs will chase cats."));
        Assert.Equal("Dogs will chase cats.", Say(module, "Will dogs chase cats?"));
    }

    [Theory]
    [InlineData("Fido chases cats.", "Who chases cats?", "Fido chases cats.")]
    [InlineData("Fido chases cats.", "What chases cats?", "Fido chases cats.")]
    [InlineData("Fido is in the yard.", "Who is in the yard?", "Fido is in the yard.")]
    [InlineData("Fido is outside.", "Who is outside?", "Fido is outside.")]
    [InlineData("Fido has a ball.", "Who has a ball?", "Fido has a ball.")]
    [InlineData("Fido is black.", "Who is black?", "Fido is black.")]
    [InlineData("Fido went outside.", "Who went outside?", "Fido went outside.")]
    [InlineData("Fido chases cats.", "What does Fido chase?", "Fido chases a cat.")]
    [InlineData("Rover is chasing the cat.", "Who is chasing the cat?", "Rover is chasing the cat.")]
    [InlineData("Rover is chasing the cat.", "What is Rover chasing?", "Rover is chasing a cat.")]
    public void WhoOrWhatAsksForTheSubjectOrObject(string fact, string question, string answer)
    {
        var (_, module) = FreshInterpreter();

        Assert.Equal("OK.", Say(module, fact));
        Assert.Equal(answer, Say(module, question));
    }

    [Fact]
    public void AModalBeforeBeIsStoredAndOnlyAQuestionAskingItTakesIt()
    {
        var (store, module) = FreshInterpreter();

        Assert.Equal("OK.", Say(module, "Fido is in the yard."));
        Assert.Equal("OK.", Say(module, "Fido should be outside."));
        Assert.Equal("OK.", Say(module, "Rover can be brown."));
        Assert.Equal("OK.", Say(module, "Fido will be in the kitchen."));
        Assert.NotNull(Fact(store, "fido", "located.should", "outside"));
        Assert.NotNull(Fact(store, "rover", "is.can", "brown"));
        Assert.NotNull(Fact(store, "fido", "located.will", "kitchen"));
        Assert.Equal("Fido should be outside.", Say(module, "Should Fido be outside?"));
        Assert.Equal("Rover can be brown.", Say(module, "Can Rover be brown?"));
        Assert.Equal("Fido will be in the kitchen.", Say(module, "Will Fido be in the kitchen?"));
        // Where Fido is, not where Fido should or will be.
        Assert.Equal("Fido is in a yard.", Say(module, "Where is Fido?"));
    }

    [Fact]
    public void WhereAsksWhereSomethingIsGoingOrHappening()
    {
        var (store, module) = FreshInterpreter();

        Say(module, "Rover is going to the yard.");
        Assert.NotNull(Fact(store, "rover", "goes.ongoing", "yard"));
        Assert.Equal("Rover is going to a yard.", Say(module, "Where is Rover going?"));
        Say(module, "Fido is chasing the cat in the yard.");
        Assert.Equal("Fido is chasing the cat in a yard.", Say(module, "Where is Fido chasing the cat?"));
    }

    [Fact]
    public void WhyIsAnsweredWithTheReasonARuleGives()
    {
        var (_, module) = FreshInterpreter();

        Say(module, "Fido is black.");
        Say(module, "Fido is hungry if Fido is outside.");
        Say(module, "Fido is inside.");
        Assert.Equal("I don't know. Fido is hungry if Fido is outside, but Fido is inside.", Say(module, "Why is Fido hungry?"));
        Say(module, "Fido is outside.");
        Assert.Equal("Because Fido is outside.", Say(module, "Why is Fido hungry?"));
        // A fact no rule gives is only known.
        Assert.Equal("Fido is black, but I don't know why.", Say(module, "Why is Fido black?"));
        Assert.Equal("I don't know.", Say(module, "Why is Fido green?"));
    }

    [Fact]
    public void HowManyIsAnsweredWithTheNumberTheRelationshipCarries()
    {
        var (_, module) = FreshInterpreter();

        Say(module, "Fido is a dog.");
        Say(module, "A dog has 4 legs.");
        Assert.Equal("A dog has 4 legs.", Say(module, "How many legs does a dog have?"));
        Assert.Equal("Fido has 4 legs.", Say(module, "How many legs does Fido have?"));
    }
}
