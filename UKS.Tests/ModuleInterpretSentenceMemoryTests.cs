using System.Linq;
using BrainSimulator.Modules;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// Sentence memory (BrainSimulator/Modules/Experimental/SENTENCE_MEMORY.md, step 1): every input is kept under
/// Sentence with its own characters and words, every reading found on them, the reading that won and what came
/// of it, whatever the reading did to knowledge; earlier sentences fade with each input; nothing is deleted.
/// </summary>
public class ModuleInterpretSentenceMemoryTests
{
    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private static Thought Newest(UKS store) => store.Labeled("Sentence").Children.Last();

    private static string Outcome(Thought record) => record.GetTargetOfFirstLinkOfType("hadOutcome")?.Label;

    // Readings found on the record's words: the match records starting at them.
    private static int Readings(Thought record) => record.Store.EnumerateSequenceElements((SeqElement)record.GetTargetOfFirstLinkOfType("hasWords"))
        .Sum(element => element.LinksTo.Count(link => link.LinkType?.Label == "startsMatch"));

    [Fact]
    public void EachInputHasSequencesOfItsOwn()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Is Fido brown?", rememberUnknownWords: true);
        Thought first = Newest(store);
        module.Input("Is Fido brown?", rememberUnknownWords: true);
        Thought second = Newest(store);

        Assert.NotSame(first, second);
        Assert.NotSame(first.GetTargetOfFirstLinkOfType("hasWords"), second.GetTargetOfFirstLinkOfType("hasWords"));
        Assert.NotSame(first.GetTargetOfFirstLinkOfType("hasCharacters"), second.GetTargetOfFirstLinkOfType("hasCharacters"));
    }

    [Theory]
    [InlineData("Fido is green.", "stated")]
    [InlineData("Is Fido brown?", "asked")]
    [InlineData("Fido runs in the yard.", "notRead")]
    public void EveryInputKeepsItsReadingsAndWhatCameOfIt(string sentence, string outcome)
    {
        var (store, module) = FreshInterpreter();
        module.Input(sentence, rememberUnknownWords: true);
        Thought record = Newest(store);

        Assert.Equal(outcome, Outcome(record));
        Assert.True(Readings(record) > 0);
        if (outcome != "notRead") Assert.NotNull(record.GetTargetOfFirstLinkOfType("wonBy"));
    }

    [Fact]
    public void EarlierSentencesFadeAndNoneIsDeleted()
    {
        var (store, module) = FreshInterpreter();
        string report = module.Input("Fido is green.", rememberUnknownWords: true);
        Thought first = Newest(store);
        Assert.Equal(1f, first.Weight);
        Assert.Contains("Sentence memory: 1 active of 1", report);

        module.Input("Is Fido green?", rememberUnknownWords: true);
        module.Input("Fido runs in the yard.", rememberUnknownWords: true);

        Assert.Equal(0.98f * 0.98f, first.Weight, 4);
        Assert.Equal(1f, Newest(store).Weight);
        Assert.Equal(3, store.Labeled("Sentence").Children.Count(sentence => sentence.Label.StartsWith("SentenceIn")));
    }

    [Fact]
    public void AnUndoneStatementKeepsItsRecord()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is green.", rememberUnknownWords: true);
        Thought record = Newest(store);

        module.UndoLastInput();

        Assert.True(record.HasProperty("undone"));
        Assert.Equal("stated", Outcome(record));
        Assert.True(Readings(record) > 0);
    }
}
