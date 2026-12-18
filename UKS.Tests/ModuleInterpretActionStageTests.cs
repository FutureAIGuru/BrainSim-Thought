using BrainSimulator.Modules;
using UKS.Agents;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

// Stage 3 (RECOGNITION.md, phase 7): what is done with a meaning is chosen by the action template it fits,
// and what the interpreter says about its own state is a phrase meaning that state: both are data.
public class ModuleInterpretActionStageTests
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
    [InlineData("[fido->namedAs.!->w:rover]", "namingAction")]
    [InlineData("[fido->hasPlural.!->w:mice]", "wordFormAction")]
    [InlineData("[fido->is-a.!->dog]", "classifyingAction")]
    [InlineData("[fido->is.!->black]", "applyAction")]
    [InlineData("[fido->is-a.?->dog]", "applyAction")]
    public void AMeaningIsActedOnByTheActionItFits(string meaning, string action)
    {
        var (store, _) = FreshInterpreter();
        string[] parts = meaning.Trim('[', ']').Split("->");
        var link = new Link(store.GetOrAddThought(parts[0])!, store.GetOrAddThought(parts[1])!, store.GetOrAddThought(parts[2])!);

        Assert.Equal(action, store.MatchMeaning(store.Labeled("actionStage")!, link)[0].Label);
    }

    [Fact]
    public void AReplyIsAPhraseMeaningAState()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Is Fido purple?", rememberUnknownWords: true);
        Assert.Equal("I don't know.", module.Answer);

        // Write the phrase for "not known" another way: the same question is answered in it.
        Thought phrase = store.Labeled("notKnownReply")!, writtenAs = store.Labeled("writtenAs")!;
        phrase.RemoveLinks(writtenAs);
        // A reply is written in words: its first value the word, then marks (a capital, no space before it).
        SeqElement written = store.AddSequenceAndLink(phrase, writtenAs,
            new[] { "w:je", "w:ne", "w:sais", "w:pas", "w:period" }.Select(label => store.Labeled(label)!).ToList(), allowCompression: false)!;
        written.AddLink("VLU", store.Labeled("capitalMark")!);
        store.EnumerateSequenceElements(written).Last().AddLink("VLU", store.Labeled("joinMark")!);
        module.Input("Is Fido purple?", rememberUnknownWords: true);

        Assert.Equal("Je ne sais pas.", module.Answer);
    }

    [Fact]
    public void ANewReferentIsTheWeakestReadingOfADescription()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is a dog.", rememberUnknownWords: true);
        module.Input("Fido is black.", rememberUnknownWords: true);

        // A known thing fits "the black dog": it is the referent, and nothing new is made.
        module.Input("The black dog is hungry.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Assert.NotNull(store.GetLink(store.Labeled("fido"), store.Labeled("is"), store.Labeled("hungry")));
        Assert.Null(store.Labeled("dog0"));
        // Nothing fits "the cold dog": the default reading, a new one, is taken.
        module.Input("The cold dog is hungry.", rememberUnknownWords: true);
        Assert.NotNull(store.GetLink(store.Labeled("dog0"), store.Labeled("is"), store.Labeled("cold")));
        // The default's strength is data: stronger than a found thing, "the black dog" is a new dog too.
        store.Labeled("newReferentReading")!.Weight = 2;
        module.Input("The black dog is sleepy.", rememberUnknownWords: true);
        Assert.Null(store.GetLink(store.Labeled("fido"), store.Labeled("is"), store.Labeled("sleepy")));
    }
}
