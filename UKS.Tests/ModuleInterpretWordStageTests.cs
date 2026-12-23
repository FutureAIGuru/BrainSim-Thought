using BrainSimulator.Modules;
using UKS.Agents;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

// Stage 1 of recognition (RECOGNITION.md): the interpreter reads its words from the input's characters,
// each word's spelling a template matched between c:sp.
public class ModuleInterpretWordStageTests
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
    public void TheWordsAreRecognizedInTheSentencesCharacters()
    {
        var (store, module) = FreshInterpreter();

        Thought sentence = module.GetSequenceFromText("Fido is a dog.")!;

        var characters = (SeqElement)sentence.GetTargetOfFirstLinkOfType("hasCharacters")!;
        Assert.Equal(" fido is a dog ", string.Concat(store.EnumerateSequenceElements(characters)
            .Select(element => element.VLU.Label == "c:sp" ? " " : element.VLU.Label[2..].ToLowerInvariant())));
        var runs = store.Runs(store.Labeled("wordStage"), characters);
        Assert.Equal(["w:fido", "w:is", "w:a", "w:dog"],
            runs.Select(run => RecognitionAgents.ResultsOf(run.Matches[0])[0].Result.Label));
    }

    [Fact]
    public void ARunNoWordSpellsIsLeftToTheFallbacks()
    {
        var (store, module) = FreshInterpreter();

        // "dogs" is no stored spelling: the regular plural rule reads it (a fallback until phase 4).
        Thought sentence = module.GetSequenceFromText("Fido chases dogs.")!;

        var runs = store.Runs(store.Labeled("wordStage"), (SeqElement)sentence.GetTargetOfFirstLinkOfType("hasCharacters")!);
        Assert.Empty(runs[2].Matches);
        Assert.Equal("w:dog", store.EnumerateSequenceElements((SeqElement)sentence.GetTargetOfFirstLinkOfType("hasWords")!)
            .Last().VLU.Label);
    }

    [Fact]
    public void ApostropheSIsThePossessiveUnlessAReadingNeedsIs()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is a dog.", rememberUnknownWords: true);

        // A possessive: the collar is Fido's.
        module.Input("Fido's collar is red.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Assert.NotNull(store.GetLink(store.Labeled("fido"), store.Labeled("owns"), store.Labeled("collar0")));
        // No possessive reading covers "Fido's outside", but one with 's as is does.
        module.Input("Fido's outside.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        module.Input("Where is Fido?");
        Assert.Equal("Fido is outside.", module.Answer);
    }

    [Theory]
    [InlineData("Fido isn't brown.", "^w:fido w:is w:not w:brown")]
    [InlineData("Fido can't chase cats.", "^w:fido w:can w:not w:chases w:cat")]
    [InlineData("The dogs' feet were cold.", "^w:the w:dog w:'s w:foot w:is w:cold")]
    public void AWrittenFormThatAttachesIsAWordOfItsOwn(string sentence, string words)
    {
        var (store, module) = FreshInterpreter();

        Thought read = module.GetSequenceFromText(sentence, rememberUnknownWords: true)!;

        Assert.Equal(words, "^" + string.Join(" ", store.EnumerateSequenceElements((SeqElement)read.GetTargetOfFirstLinkOfType("hasWords")!)
            .Select(element => element.VLU.Label)));
    }

    [Fact]
    public void ACloseWordIsReadOnlyWhereItFits()
    {
        var (store, module) = FreshInterpreter();

        // "wet" is close to "went", which fits no place in the sentence: a new word, nothing asked.
        module.Input("Fido is wet.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Assert.True(store.Labeled("w:wet").HasAncestor(store.Labeled("adjective")));
        // "fdio" is clearly fido, and fido fits: read silently, with a note.
        module.Input("Fdio is black.", rememberUnknownWords: true);
        Assert.Equal("OK. (I read \"fdio\" as \"fido\".)", module.Answer);
        Assert.Null(store.Labeled("w:fdio"));
    }

    [Fact]
    public void AnUnknownPluralIsReadOnceEitherWay()
    {
        var (store, module) = FreshInterpreter();

        // "glorps": a new noun's plural fits no place here, so the verb's place takes it as a word of its own;
        // no reading is undone and read again.
        string report = module.Input("Fido glorps Rover.", rememberUnknownWords: true);
        Assert.Contains("glorps → w:glorps (not known: a new word", report);
        Assert.False(store.Labeled("w:glorp").HasAncestor("noun"));  // only the new verb's stem
    }
}
