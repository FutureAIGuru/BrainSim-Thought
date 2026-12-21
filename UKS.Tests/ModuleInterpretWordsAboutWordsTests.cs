using BrainSimulator.Modules;
using Xunit;
using UKS.Helpers;

namespace UKS.Tests;

/// <summary>
/// Sentences about words ("The plural of mouse is mice"). An inflection link expects words (BasicWords:
/// expectsSource/expectsTarget word), so the words themselves are its operands, not what they mean
/// (use vs. mention: the relationship type decides, not the template).
/// </summary>
public class ModuleInterpretWordsAboutWordsTests
{
    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private static void AssertIsPluralOf(UKS store, string form, string baseWord)
    {
        Thought formWord = store.Labeled("w:" + form);
        Assert.NotNull(formWord);
        Assert.Contains(store.Labeled("w:" + baseWord).LinksTo, link => link.LinkType == store.Labeled("hasPlural") && link.To == formWord);
        // A form carries only its spelling.
        Assert.True(formWord.HasAncestor(store.Labeled("wordForm")));
        Assert.Null(formWord.GetTargetOfFirstLinkOfType("means"));
        Assert.False(formWord.HasAncestor(store.Labeled("wordType")));
    }

    [Theory]
    [InlineData("The plural of mouse is mice.")]
    [InlineData("Mice is the plural of mouse.")]
    [InlineData("The singular of mice is mouse.")]
    [InlineData("Mouse is the singular of mice.")]
    public void AnIrregularPluralCanBeToldInASentence(string sentence)
    {
        var (store, module) = FreshInterpreter();

        string report = module.Input(sentence, rememberUnknownWords: true);

        Assert.Equal("OK.", module.Answer);
        // "the singular of" means hasSingular, the plural's inverse, turned around when it is stored.
        Assert.Contains("[w:mouse→hasPlural→w:mice]", report);
        AssertIsPluralOf(store, "mice", "mouse");
        Assert.True(store.Labeled("w:mouse").HasAncestor(store.Labeled("noun")));
    }

    [Fact]
    public void ThePluralToldIsReadAndSaid()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The dog is chasing the mouse.", rememberUnknownWords: true);
        module.Input("The plural of mouse is mice.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);

        Assert.Contains("Sentence input: ^w:mouse w:is w:animal", module.Input("Mice are animals."));
        Assert.Equal("OK.", module.Answer);
        Assert.NotNull(store.GetLink(store.Labeled("mouse"), store.Labeled("is-a"), store.Labeled("animal")));
        module.Input("Are mice animals?");
        Assert.Equal("Mice are animals.", module.Answer);
    }

    [Fact]
    public void AStoredPluralBlocksTheRule()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The plural of goose is geese.", rememberUnknownWords: true);

        // "gooses" is no longer read as the plural by rule: only as a misspelling, asked about.
        module.Input("gooses", rememberUnknownWords: true);
        Assert.Equal("Did you mean \"goose\"?", module.Answer);
        AssertIsPluralOf(store, "geese", "goose");
    }

    [Fact]
    public void ARegularPluralToldIsStored()
    {
        var (store, module) = FreshInterpreter();
        Assert.Null(store.Labeled("w:dogs"));

        module.Input("The plural of dog is dogs.");

        Assert.Equal("OK.", module.Answer);
        AssertIsPluralOf(store, "dogs", "dog");
    }

    [Fact]
    public void OtherSentencesStillMeanWhatTheirWordsMean()
    {
        var (store, module) = FreshInterpreter();
        module.Input("Fido is a dog.");
        Assert.NotNull(store.GetLink(store.Labeled("fido"), store.Labeled("is-a"), store.Labeled("dog")));
        Assert.Null(store.GetLink(store.Labeled("w:fido"), store.Labeled("is-a"), store.Labeled("w:dog")));
    }
}
