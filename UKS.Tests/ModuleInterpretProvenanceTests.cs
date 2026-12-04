using System.Linq;
using BrainSimulator.Modules;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// The record a kept statement leaves (ModuleInterpret.RecordReading): each fact links to the
/// sentence it was read from, the sentence to the template that read it and to each word whose
/// class was guessed. Anything not kept is undone, record and all.
/// </summary>
public class ModuleInterpretProvenanceTests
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
    public void AFactRecordsTheSentenceItWasReadFromAndWhatWasGuessed()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The cat is hungry.", rememberUnknownWords: true);

        Link fact = store.GetLink(store.Labeled("cat"), store.Labeled("is"), store.Labeled("hungry"));
        Assert.NotNull(fact);
        Thought sentence = Assert.IsAssignableFrom<Thought>(fact.GetTargetOfFirstLinkOfType("readFrom"));
        Assert.True(sentence.HasAncestor("Sentence"));
        Assert.Same(store.Labeled("copulaAttributeTemplate"), sentence.GetTargetOfFirstLinkOfType("readBy"));
        Assert.Same(store.Labeled("w:hungry"), sentence.GetTargetOfFirstLinkOfType("guessedWord"));
    }

    [Fact]
    public void AReadingOfKnownWordsGuessesNothing()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The cat is black.", rememberUnknownWords: true);

        Link fact = store.GetLink(store.Labeled("cat"), store.Labeled("is"), store.Labeled("black"));
        var sentence = (Thought)fact.GetTargetOfFirstLinkOfType("readFrom");
        Assert.Null(sentence.GetTargetOfFirstLinkOfType("guessedWord"));
    }

    [Fact]
    public void UndoRemovesTheRecordWithTheFact()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The cat is hungry.", rememberUnknownWords: true);
        module.UndoLastInput();

        Assert.Null(store.GetLink(store.Labeled("cat"), store.Labeled("is"), store.Labeled("hungry")));
        Assert.DoesNotContain(store.Labeled("Sentence")?.Descendants ?? [], sentence => sentence.GetTargetOfFirstLinkOfType("readBy") is not null);
    }
}
