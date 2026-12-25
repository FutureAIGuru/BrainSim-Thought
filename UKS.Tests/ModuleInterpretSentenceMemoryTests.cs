using System.Collections.Generic;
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
    [InlineData("Fido wants to hop.", "notRead")]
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
        module.Input("Fido wants to hop.", rememberUnknownWords: true);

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

    private static readonly string[] Inputs = ["Fido is a dog.", "What is a dog?", "Fido chased the cat in the yard.",
        "In the yard, Fido, Rover and Spot barked.", "Fdio is brown.", "Fido Fido is brown.", "Wug the of glorped."];

    // The links recognition records, whatever sequence they are on.
    private static List<Link> Recorded(UKS store)
    {
        var recorded = new List<Link>();
        foreach (string type in new[] { "startsMatch", "endsAt", "fills", "inMatch", "yields", "hasHead" })
            recorded.AddRange(store.Labeled(type)?.LinksAsType ?? []);
        // Meanings of matches: a word's meaning has the word as its source.
        foreach (Link meaning in store.Labeled("means").LinksAsType)
            if (meaning.From is Link) recorded.Add(meaning);
        return recorded;
    }

    // The Thought at the bottom of a link recorded on a link.
    private static SeqElement ElementOf(Link link)
    {
        Thought source = link.From;
        while (source is Link inner) source = inner.From;
        return source as SeqElement;
    }

    // Everything recognition records is on a sentence's own words or characters: no reading leaves any elsewhere.
    [Fact]
    public void EveryMatchRecordedIsOnASentence()
    {
        var (store, module) = FreshInterpreter();
        foreach (string input in Inputs) module.Input(input, rememberUnknownWords: true);

        var sequences = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        foreach (Thought sentence in store.Labeled("Sentence").Children)
            foreach (string type in new[] { "hasWords", "hasCharacters" })
                if (sentence.GetTargetOfFirstLinkOfType(type) is Thought sequence) sequences.Add(sequence);
        var elsewhere = new List<string>();
        foreach (Link link in Recorded(store))
            if (ElementOf(link) is not SeqElement element || !sequences.Contains(element.FRST)) elsewhere.Add(link.ToString());
        Assert.Empty(elsewhere);
    }

    // Deleting a sentence takes its words, its characters and everything read on them; what it stated stays.
    [Fact]
    public void DeletingSentencesLeavesNoReadings()
    {
        var (store, module) = FreshInterpreter();
        foreach (string input in Inputs) module.Input(input, rememberUnknownWords: true);
        Assert.NotEmpty(Recorded(store));

        foreach (Thought sentence in store.Labeled("Sentence").Children.ToList()) sentence.Delete();

        Assert.Empty(Recorded(store).Select(link => link.ToString()));
        // Only words mean things now, and the templates' own words and the vocabulary's spellings are untouched.
        Assert.NotNull(store.Labeled("clauseTemplate").GetTargetOfFirstLinkOfType("hasWords"));
        Assert.NotNull(store.GetLink("fido", "is-a", "dog"));
        module.Input("Is Fido a dog?", rememberUnknownWords: true);
        Assert.Equal("Fido is a dog.", module.Answer);
    }

    // A network saved with readings of sentences deleted earlier (their words belong to nothing) loses them when opened.
    [Fact]
    public void OrphanedReadingsGoWhenANetworkIsOpened()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is a dog.", rememberUnknownWords: true);
        int kept = Recorded(store).Count;
        module.Input("Is Fido a dog?", rememberUnknownWords: true);
        Thought sentence = Newest(store);
        foreach (Link link in sentence.LinksTo) sentence.RemoveLink(link);
        sentence.Delete();
        Assert.True(Recorded(store).Count > kept);

        var reopened = new ModuleInterpret { theUKS = store };
        reopened.Initialize();

        Assert.Equal(kept, Recorded(store).Count);
    }

    // Deleting one sentence leaves another's readings alone, and undoing the deletion brings its words back.
    [Fact]
    public void DeletingASentenceCanBeUndone()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is a dog.", rememberUnknownWords: true);
        Thought first = Newest(store);
        module.Input("Is Fido a dog?", rememberUnknownWords: true);
        int before = Readings(first), other = Readings(Newest(store)), recorded = Recorded(store).Count;

        store.ChangeUndoably("delete the sentence", first.Delete);
        Assert.Equal(other, Readings(Newest(store)));
        Assert.True(Recorded(store).Count < recorded);
        store.UndoLast();

        Assert.Equal(before, Readings(first));
        Assert.Equal(recorded, Recorded(store).Count);
    }
}
