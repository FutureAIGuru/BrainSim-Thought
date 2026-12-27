using BrainSimulator.Modules;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// A spelling with no exact match is looked up approximately before it is taken as a new word: one
/// clear candidate (same letters, first and last in place) is read in its place; a doubtful one is
/// asked about, and yes or no decides. Nothing is learned while the question is open.
/// </summary>
public class ModuleInterpretSpellingTests
{
    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private static List<Thought> Letters(UKS store, string spelling) =>
        spelling.Select(store.GetOrAddCharacter).ToList();

    [Fact]
    public void ApproximateSearchScoresJumbledMissingAndExactSpellings()
    {
        UKS store = new();
        store.CreateInitialStructure();
        SeqElement fido = store.CreateSpellingSequence("fido", store.GetOrAddThought("w:fido"));
        Thought options = store.Labeled("ApproximateSequenceSearch");

        float Score(string spelling) => store.FindSequencesByActivation(Letters(store, spelling), options)
            .FirstOrDefault(match => ReferenceEquals(match.seqNode, fido)).confidence;

        Assert.Equal(1f, Score("fido"), 3);
        Assert.Equal(0.9f, Score("fdio"), 3);          // jumbled, first and last in place
        Assert.True(Score("odif") < Score("fdio"));    // first and last out of place
        Assert.True(Score("fio") is > 0 and < 0.9f);   // a letter missing
    }

    // The dialog shows Yes/No buttons while AsksYesOrNo: only "Did you mean ...?" is such a question.
    [Fact]
    public void AsksYesOrNoHoldsWhileADidYouMeanQuestionWaits()
    {
        var (store, module) = FreshInterpreter();

        module.Input("Dogs are anaimals.", rememberUnknownWords: true);
        Assert.True(module.AsksYesOrNo);
        module.Input("no", rememberUnknownWords: true);
        Assert.False(module.AsksYesOrNo);

        (_, module) = FreshInterpreter();
        module.Input("Dogs are anaimals.", rememberUnknownWords: true);
        Assert.True(module.AsksYesOrNo);
        module.Input("", rememberUnknownWords: true);
        Assert.False(module.AsksYesOrNo); // a blank line drops the question
    }
}
