using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

// Stories (2026-12-22): discourse markers and existentials that introduce a referent, fixed expressions read as idioms,
// verbs stored by their stems (KernelWords) and infinitive complements.
public class ModuleInterpretStoryTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretStoryTests(ITestOutputHelper output) => this.output = output;

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private static string Executed(string report) =>
        report.IndexOf("Executed relationships") is int i and >= 0 ? report[i..] : "";

    // "Once upon a time", "One day", "once" store nothing; "there was" introduces what follows it, and "named" names it.
    [Theory]
    [InlineData("Once upon a time, there was a little girl named Lucy.", "[lucy→is-a→girl]|[lucy→is→little]")]
    [InlineData("There was once a little girl named Sue.", "[sue→is-a→girl]|[sue→is→little]")]
    [InlineData("There was a little girl.", "[girl0→is-a→girl]|[girl0→is→little]")]
    [InlineData("Once upon a time, there was a big dog.", "[dog0→is-a→dog]|[dog0→is→big]")]
    [InlineData("There was a cat in the doghouse.", "[cat0→was.located→doghouse]")]
    [InlineData("One day, Fido chased the cat.", "[fido→was.chases→cat0]")]
    [InlineData("One day a dog barked.", "[dog→was.barks]")]
    [InlineData("A boy named Tim chased the cat.", "[tim→was.chases→cat0]")]
    [InlineData("Of course, Fido is outside.", "[fido→located→outside]")]
    [InlineData("All of a sudden, Fido barked.", "[fido→was.barks]")]
    public void AStoryOpeningIntroducesWhatFollows(string sentence, string expected)
    {
        var (_, module) = FreshInterpreter();
        string executed = Executed(module.NewInput(sentence, rememberUnknownWords: true));
        output.WriteLine(executed);
        Assert.Equal("OK.", module.Answer);
        foreach (string relationship in expected.Split('|')) Assert.Contains(relationship, executed);
        Assert.DoesNotContain("storyOpening", executed);
        Assert.DoesNotContain("sceneOpening", executed);
        Assert.DoesNotContain("there", executed);
    }

    [Fact]
    public void ANamedGirlIsKnownByHerName()
    {
        var (store, module) = FreshInterpreter();
        module.NewInput("Once upon a time, there was a little girl named Lucy.", rememberUnknownWords: true);
        Assert.Null(store.Labeled("girl0"));
        module.NewInput("What is Lucy?", rememberUnknownWords: true);
        output.WriteLine(module.Answer);
        Assert.Contains("girl", module.Answer.ToLowerInvariant());
    }

    // An idiom is one unit of a class, preferred to reading its words one by one.
    [Theory]
    [InlineData("Fido is in front of the doghouse.", "[fido→located.inFrontOf→doghouse]")]
    [InlineData("Fido sat in front of the doghouse.", "[[fido→was.sits]→located.inFrontOf→doghouse]")]
    [InlineData("The ball is on top of the box.", "[ball→located.on→box]")]
    [InlineData("Fido is next to the cat.", "[fido→located.near→cat]")]
    [InlineData("Fido kicked the bucket.", "[fido→was.dies]")]
    [InlineData("Fido kicks the ball.", "[fido→kicks→ball0]")]
    public void AnIdiomIsReadAsOneUnit(string sentence, string expected)
    {
        var (_, module) = FreshInterpreter();
        string executed = Executed(module.NewInput(sentence, rememberUnknownWords: true));
        output.WriteLine(executed);
        Assert.Equal("OK.", module.Answer);
        Assert.Contains(expected, executed);
        Assert.DoesNotContain("bucket", executed);
        Assert.DoesNotContain("front→", executed);
    }

    // What is wanted is an event the subject would do, not stated: Fido is not said to sleep.
    [Fact]
    public void AnInfinitiveComplementIsNestedAndNotStated()
    {
        var (store, module) = FreshInterpreter();
        string executed = Executed(module.NewInput("Fido likes to sleep.", rememberUnknownWords: true));
        output.WriteLine(executed);
        Assert.Contains("[fido→likes→[fido→sleeps]]", executed);
        Thought fido = store.Labeled("fido")!;
        Assert.DoesNotContain(fido.LinksTo, link => link.LinkType?.Label == "sleeps");
    }

    // A verb stored by its stem (as KernelWords stores them) means the relationship its third person names, made when
    // it is read; its forms are read and said by rule.
    [Fact]
    public void AVerbStoredByItsStemIsReadAndSaidByRule()
    {
        string vocabulary = Path.Combine(Path.GetTempPath(), $"stemVerbs{Guid.NewGuid():N}.txt");
        File.WriteAllText(vocabulary, "[w:want->is-a->countNoun]\n[w:want->is-a->actionVerb]\n[w:want->spelled->^w a n t]\n[w:want->means->want]\n");
        ModuleInterpret.ExtraVocabularyFiles.Clear();
        ModuleInterpret.ExtraVocabularyFiles.Add(vocabulary);
        try
        {
            var (store, module) = FreshInterpreter();
            string executed = Executed(module.NewInput("Fido wanted the ball.", rememberUnknownWords: true));
            output.WriteLine(executed);
            Assert.Contains("[fido→was.wants→ball0]", executed);
            Assert.Contains("[fido→wants→ball0]", Executed(module.NewInput("Fido wants the ball.", rememberUnknownWords: true)));
            module.NewInput("Did Fido want the ball?", rememberUnknownWords: true);
            Assert.Equal("Fido wanted the ball.", module.Answer);
            module.NewInput("What does Fido want?", rememberUnknownWords: true);
            output.WriteLine(module.Answer);
            Assert.Equal("Fido wants the ball.", module.Answer);
            Assert.Contains("[fido→was.wants→[fido→plays]]", Executed(module.NewInput("Fido wanted to play.", rememberUnknownWords: true)));
            Assert.Null(store.Labeled("w:wants"));
        }
        finally
        {
            ModuleInterpret.ExtraVocabularyFiles.Clear();
            File.Delete(vocabulary);
        }
    }
}
