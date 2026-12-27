using BrainSimulator.Modules;
using Xunit;
using UKS.Helpers;

namespace UKS.Tests;

/// <summary>
/// Irregular forms are stored words linked from their base word ([w:foot->hasPlural->w:feet]); regular
/// plurals come from the spelling rules and are never stored (PluralsByRule).
/// Meanings belong to the base word, singular and present tense; a form carries only its spelling.
/// A sentence holds the base word, marked with the inflection the form adds.
/// </summary>
public class ModuleInterpretInflectionTests
{
    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    // A template's pattern ([??.noun.baseFormRole->hasPlural.!->...]) is not a word's inflection.
    private static List<Link> InflectionLinks(UKS store) => store.Labeled("word").Descendants
        .Where(word => !word.HasProperty("isWildcard"))
        .SelectMany(word => word.LinksTo)
        .Where(link => link.LinkType.HasAncestor(store.Labeled("hasInflection"))).ToList();

    private static List<SeqElement> SentenceElements(UKS store, ModuleInterpret module, string sentence)
    {
        Thought sentenceThought = module.GetSequenceFromText(sentence);
        return store.EnumerateSequenceElements((SeqElement)sentenceThought.GetTargetOfFirstLinkOfType("hasWords")).ToList();
    }

    [Fact]
    public void AFormCarriesOnlyItsSpellingAndItsBaseWordCarriesTheMeaning()
    {
        var (store, _) = FreshInterpreter();
        List<Link> inflections = InflectionLinks(store);
        Assert.Contains(inflections, link => link.From.Label == "w:foot" && link.To.Label == "w:feet");
        Assert.Contains(inflections, link => link.From.Label == "w:is" && link.To.Label == "w:are");

        foreach (Link inflection in inflections)
        {
            Thought form = inflection.To;
            Assert.Null(form.GetTargetOfFirstLinkOfType("means"));
            Assert.NotNull(form.GetTargetOfFirstLinkOfType("spelled"));
            Assert.False(form.HasAncestor(store.Labeled("wordType")), $"{form.Label} has a word class of its own.");
            Assert.True(inflection.From.GetTargetOfFirstLinkOfType("means") is not null, $"{inflection.From.Label} has no meaning.");
        }
    }

    [Theory]
    // Plural nouns, and verbs agreeing with a plural subject.
    [InlineData("dogs", "w:dog")]
    [InlineData("legs", "w:leg")]
    [InlineData("are", "w:is")]
    [InlineData("have", "w:has")]
    [InlineData("do", "w:does")]
    [InlineData("chase", "w:chases")]
    public void AFormIsReadAsItsBaseWordMarkedWithItsInflection(string spelling, string baseWord)
    {
        var (store, module) = FreshInterpreter();

        SeqElement element = Assert.Single(SentenceElements(store, module, spelling));

        Assert.Equal(baseWord, element.VLU.Label);
        Assert.Same(store.Labeled("plural"), element.GetTargetOfFirstLinkOfType("inflectedAs"));
    }

    [Fact]
    public void ABaseWordIsReadWithoutAnInflection()
    {
        var (store, module) = FreshInterpreter();

        SeqElement element = Assert.Single(SentenceElements(store, module, "dog"));

        Assert.Equal("w:dog", element.VLU.Label);
        Assert.Null(element.GetTargetOfFirstLinkOfType("inflectedAs"));
    }

    [Fact]
    public void TheReportShowsEachWordsClassesAndInflection()
    {
        var (_, module) = FreshInterpreter();

        string output = module.Input("The dogs are chasing cats.");

        Assert.Contains("w:the (article, isDefinite)    ", output);
        Assert.Contains("w:is (copula, plural)    ", output);
        // "chasing" is not stored: the rules read it.
        Assert.Contains("w:chases (actionVerb, presentParticiple by ingAfterVowelConsonantE)    ", output);
    }

    [Fact]
    public void GenerationSpellsARegularPluralByRule()
    {
        var (store, module) = FreshInterpreter();
        var fact = new Link(store.Labeled("cat"), store.GetOrAddThought("has.2"), store.Labeled("tail"));

        // has.2 exists once something has 2 of something (the template no longer defines it).
        // w:2 precedes a plural word: "tails" is plural through its inflection, a noun through w:tail.
        Assert.Equal("A cat has 2 tails.", module.GenerateSentence(fact));
    }

    // Regular plurals come from the spelling rules (PluralsByRule): BasicWords stores none of them.
    [Fact]
    public void BasicWordsStoresNoRegularPlural()
    {
        string vocabulary = string.Join("\n", File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "UKSContent", "BasicWords.txt"))
            .Where(line => !line.StartsWith('#')));
        Assert.DoesNotContain("w:dogs", vocabulary);
        Assert.Contains("[w:foot->hasPlural->w:feet]", vocabulary);
    }

    [Fact]
    public void WithPluralsByRuleOffOnlyStoredPluralsAreKnown()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store, PluralsByRule = false };
        module.Initialize();

        Assert.Null(store.Labeled("w:dogs"));
        // Not a known word: "dogs" is not read as dog + plural (it is close only to "does", which fits nowhere,
        // so it is a new word).
        SeqElement dogs = Assert.Single(SentenceElements(store, module, "dogs"));
        Assert.NotEqual("w:dog", dogs.VLU.Label);
        Assert.Null(dogs.GetTargetOfFirstLinkOfType("inflectedAs"));
        Assert.Equal("w:foot", Assert.Single(SentenceElements(store, module, "feet")).VLU.Label);
    }

    [Fact]
    public void InitializationRemovesTheClassesAndMeaningsAnEarlierVersionGaveAForm()
    {
        var (store, module) = FreshInterpreter();
        Thought feet = store.Labeled("w:feet");
        feet.AddParent(store.Labeled("noun"));
        feet.AddLink(store.Labeled("means"), store.Labeled("foot"));

        module.Initialize();

        Assert.False(feet.HasAncestor(store.Labeled("noun")));
        Assert.Null(feet.GetTargetOfFirstLinkOfType("means"));
        Assert.Equal("w:foot", Assert.Single(SentenceElements(store, module, "feet")).VLU.Label);
    }

    [Fact]
    public void TheReportSaysHowEachTypedWordWasRead()
    {
        var (_, module) = FreshInterpreter();

        module.Input("Horses are animals.", rememberUnknownWords: true);  // "Did you mean "houses"?"
        string report = module.Input("no", rememberUnknownWords: true);

        Assert.Contains("horses → w:horse + plural (not known: guessed the plural of a new word horse, by the rule sDefault)", report);
        Assert.Contains("are → w:is + plural (a stored form: [w:is→hasPlural→w:are])", report);
        Assert.Contains("animals → w:animal + plural (the regular plural of a known word, by the rule sDefault)\nSentence input: ^w:horse w:is w:animal", report);
        Assert.StartsWith("horses → ", report);
        report = module.Input("Fdio isn't chasing Rover.", rememberUnknownWords: true);
        // The word stage reads "isn't" as is + n't, and n't stands for not.
        Assert.Contains("fdio → w:fido (a misspelling of a known word)\nisn't → is + n't (read as the words it stands for)", report);
        Assert.Contains("n't → w:not (a known word)", report);
    }
}
