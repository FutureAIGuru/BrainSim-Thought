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
    public void ANewSentenceIsNeverTakenAsAnExplanation()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Fido pursued the cat.", rememberUnknownWords: true);
        string report = module.NewInput("Fido chased the cat.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Equal("OK.", module.Answer);
        Assert.False(module.WaitsForExplanation);
        Assert.True(Stored(store, "fido", "was.chases", "cat0"));

        // "pursued" was not taught to mean chased.
        module.NewInput("The dog pursued Rover.", rememberUnknownWords: true);
        Assert.False(Stored(store, "dog0", "was.chases", "rover"));
    }

    [Fact]
    public void AddedInputExplainsTheSentenceWaiting()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Fido pursued the cat.", rememberUnknownWords: true);
        Assert.True(module.WaitsForExplanation, module.Answer);
        string report = module.Add("Fido chased the cat.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.StartsWith("Thanks, I understand now.", module.Answer);

        module.NewInput("The dog pursued Rover.", rememberUnknownWords: true);
        Assert.True(Stored(store, "dog0", "was.chases", "rover"), module.Answer);
    }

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

    [Fact]
    public void AddedInputWithNothingWaitingSaysSo()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Fido is a dog.", rememberUnknownWords: true);
        module.Add("Rover is brown.", rememberUnknownWords: true);
        Assert.StartsWith("Nothing is waiting", module.Answer);
        Assert.False(Stored(store, "rover", "is", "brown"));
    }

    [Fact]
    public void RelationshipsAreAddedInput()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("[fido->is->brown]", rememberUnknownWords: true);
        Assert.StartsWith("Relationships explain or correct the last input", module.Answer);

        module.NewInput("Fido pursued the cat.", rememberUnknownWords: true);
        module.Add("[fido->was.chases->cat]", rememberUnknownWords: true);
        Assert.StartsWith("Thanks, I understand now.", module.Answer);
    }

    [Fact]
    public void AnAnswerWithAReasonTeachesThatAComparisonChains()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Spot and Rover are dogs.", rememberUnknownWords: true);
        module.NewInput("Spot is bigger than Rover.", rememberUnknownWords: true);
        module.NewInput("Rover is bigger than Fido.", rememberUnknownWords: true);
        module.NewInput("Is Spot bigger than Fido?", rememberUnknownWords: true);
        Assert.StartsWith("I don't know.", module.Answer);
        Assert.True(module.WaitsForExplanation);

        string report = module.Add("Yes, because Spot is bigger than Rover and Rover is bigger than Fido.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Equal("Thanks, I'll remember that.", module.Answer);
        Assert.False(module.WaitsForExplanation);
        Assert.Contains("[x big.more y][y big.more z] ⇒ [x big.more z]", report);
        // Not stored: it follows from what is known, so the query works it out.
        Assert.False(Stored(store, "spot", "big.more", "fido"));
        Assert.Contains("Not stored", report);
        module.NewInput("Is Spot bigger than Fido?", rememberUnknownWords: true);
        Assert.DoesNotContain("I don't know", module.Answer);
        Assert.True(store.Labeled("big.more")!.HasProperty("isTransitive"));

        // A new chain is followed: Rover is bigger than Fido, Fido than Max.
        module.NewInput("Fido is bigger than Max.", rememberUnknownWords: true);
        report = module.NewInput("Is Rover bigger than Max?", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.DoesNotContain("I don't know", module.Answer);
    }

    [Fact]
    public void AnAnswerThatDoesNotFollowIsStoredAsTold()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Spot is bigger than Rover.", rememberUnknownWords: true);
        module.NewInput("Is Rover bigger than Fido?", rememberUnknownWords: true);
        string report = module.Add("Yes.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Contains("Stored as told", report);
        Assert.True(Stored(store, "rover", "big.more", "fido"));
    }

    [Fact]
    public void ANoIsCorrected()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Fido is in the kitchen.", rememberUnknownWords: true);
        module.NewInput("Is Fido in the yard?", rememberUnknownWords: true);
        Assert.StartsWith("No", module.Answer);
        Assert.True(module.WaitsForExplanation);
        string report = module.Add("Yes, Fido is in the yard.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Equal("Thanks, I'll remember that.", module.Answer);
        module.NewInput("Where is Fido?", rememberUnknownWords: true);
        Assert.Contains("yard", module.Answer);
        Assert.DoesNotContain("kitchen", module.Answer);
    }

    [Fact]
    public void WhatCannotBeDoneAtAllCannotBeDoneToAnything()
    {
        var (_, module) = FreshInterpreter();
        module.NewInput("Fido can't read.", rememberUnknownWords: true);
        module.NewInput("Can Fido read books?", rememberUnknownWords: true);
        Assert.StartsWith("No", module.Answer);
    }

    [Fact]
    public void ANoWithAReasonIsLearnedFrom()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Can Spot read books?", rememberUnknownWords: true);
        Assert.StartsWith("I don't know.", module.Answer);
        string report = module.Add("No, because Spot can't read.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Equal("Thanks, I'll remember that.", module.Answer);
        Assert.Contains("Not stored", report);  // it follows from the reason
        module.NewInput("Can Spot read books?", rememberUnknownWords: true);
        Assert.StartsWith("No", module.Answer);

        // A plain "no" is stored as told.
        module.NewInput("Can Rover read books?", rememberUnknownWords: true);
        report = module.Add("No.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Contains("Stored as told", report);
        module.NewInput("Can Rover read books?", rememberUnknownWords: true);
        Assert.StartsWith("No", module.Answer);
    }

    [Fact]
    public void AnAnswerWithoutAReplyWordLeavesTheQuestionOpen()
    {
        var (_, module) = FreshInterpreter();
        module.NewInput("Spot is bigger than Rover.", rememberUnknownWords: true);
        module.NewInput("Is Rover bigger than Spot?", rememberUnknownWords: true);
        Assert.True(module.WaitsForExplanation);
        module.Add("Spot is brown.", rememberUnknownWords: true);  // no reply word
        Assert.StartsWith("Please answer", module.Answer);
        Assert.True(module.WaitsForExplanation);
        module.NewInput("Fido is a dog.", rememberUnknownWords: true);  // a new sentence closes it
        Assert.False(module.WaitsForExplanation);
    }

    [Fact]
    public void AnEmptyAddedInputDropsTheSentenceWaiting()
    {
        var (_, module) = FreshInterpreter();
        module.NewInput("Fido pursued the cat.", rememberUnknownWords: true);
        module.Add("", rememberUnknownWords: true);
        Assert.Equal("OK, never mind.", module.Answer);
        Assert.False(module.WaitsForExplanation);
    }

    [Fact]
    public void ContainmentIsLearnedWithoutMovingAnything()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Fido is in the doghouse.", rememberUnknownWords: true);
        module.NewInput("Is Fido in the yard?", rememberUnknownWords: true);
        Assert.StartsWith("No", module.Answer);  // one place at a time, until containment is known
        string report = module.Add("Yes, because Fido is in the doghouse and the doghouse is in the yard.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Contains("[x located y][y located z] ⇒ [x located z]", report);
        Assert.Contains("Not stored", report);
        // Fido stays in the doghouse: the yard follows, it doesn't displace it.
        Assert.True(Stored(store, "fido", "located", "doghouse"));
        Assert.False(Stored(store, "fido", "located", "yard"));

        module.NewInput("Is Fido in the yard?", rememberUnknownWords: true);
        Assert.Contains("yard", module.Answer);  // the fact said: "Fido is in the yard."
        Assert.DoesNotContain("No", module.Answer);
        Assert.DoesNotContain("I don't know", module.Answer);
        // Where: the innermost place only.
        module.NewInput("Where is Fido?", rememberUnknownWords: true);
        Assert.Contains("doghouse", module.Answer);
        Assert.DoesNotContain("yard", module.Answer);
        // Told what already follows: nothing is stored or moved.
        report = module.NewInput("Fido is in the yard.", rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Equal("I already know that.", module.Answer);
        Assert.True(Stored(store, "fido", "located", "doghouse"));
        Assert.False(Stored(store, "fido", "located", "yard"));
        // A place that doesn't follow still moves Fido.
        module.NewInput("Fido is in the kitchen.", rememberUnknownWords: true);
        Assert.True(Stored(store, "fido", "located", "kitchen"));
        Assert.False(Stored(store, "fido", "located", "doghouse"));
    }
}
