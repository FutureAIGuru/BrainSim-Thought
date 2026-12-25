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
    public void ThePluralChangesNoMeaningAndIsShownInTheReport()
    {
        var (store, module) = FreshInterpreter();

        string output = module.Input("Dogs have tails.");

        Assert.Contains("Sentence input: ^w:dog w:has w:tail", output);
        Assert.Contains("w:dog (countNoun, plural by sDefault)", output);
        Assert.Contains("[dog→has.!→tail]", output);
    }

    [Fact]
    public void SentencesWithTheSameBaseWordsAreEachReadWithTheirOwnInflections()
    {
        var (_, module) = FreshInterpreter();
        module.Input("Fido was black.");

        // "Was Fido black?" and "Is Fido black?" share one stored word sequence: ^w:is w:fido w:black.
        module.Input("Was Fido black?");
        Assert.Equal("Fido was black.", module.Answer);
        Assert.Contains("w:is (copula)    ", module.Input("Is Fido black?"));
        Assert.Equal("I don't know.", module.Answer);

        module.Input("The dog is chasing the cat.");
        module.Input("The dog is chases the cat.");
        Assert.Equal("I don't understand. Can you say it another way?", module.Answer);
    }

    // The classification templates say is-a whatever their copula is; the copula lends its tense
    // (lendsInflection) to the relationship it doesn't supply, so the past isn't lost.
    [Fact]
    public void TheCopulaLendsItsTenseToARelationshipItDoesNotSupply()
    {
        var (store, module) = FreshInterpreter();

        module.Input("Fido was a dog.");
        Assert.Equal("OK.", module.Answer);
        Assert.NotNull(store.GetLink(store.Labeled("fido"), store.Labeled("was.is-a"), store.Labeled("dog")));

        module.Input("Fido was in the yard.");
        Assert.NotNull(store.GetLink(store.Labeled("fido"), store.Labeled("was.located"), store.Labeled("yard")));
    }

    [Fact]
    public void TheReportShowsEachWordsClassesAndInflection()
    {
        var (_, module) = FreshInterpreter();

        string output = module.Input("The dogs are chasing cats.");

        Assert.Contains("w:the (article, isDefinite)    ", output);
        Assert.Contains("w:is (copula, plural)    ", output);
        Assert.Contains("w:chases (actionVerb, presentParticiple)    ", output);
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
    public void RegularPluralsAreReadAndSaidByRule()
    {
        var (store, module) = FreshInterpreter();

        module.Input("Fido is a dog.");
        Assert.Equal("OK.", module.Answer);
        module.Input("Dogs have tails.");
        Assert.Equal("OK.", module.Answer);
        string report = module.Input("Do dogs have tails?");
        Assert.Equal("Dogs have tails.", module.Answer);
        // The report shows the rule that read each plural, and the rule that spelled each one in the answer.
        Assert.Contains("w:dog (countNoun, plural by sDefault)", report);
        Assert.Contains("Spelled by rule\ndogs: plural of w:dog (sDefault)\ntails: plural of w:tail (sDefault)", report);
        // Neither is stored.
        Assert.Null(store.Labeled("w:dogs"));
        Assert.Null(store.Labeled("w:tails"));
        Assert.DoesNotContain(store.Labeled("w:tail").LinksTo, link => link.LinkType == store.Labeled("hasPlural"));
    }

    [Fact]
    public void ANounLearnedInTheSingularIsReadInThePluralByRule()
    {
        var (store, module) = FreshInterpreter();
        module.Input("The dog is chasing the pig.", rememberUnknownWords: true);
        Assert.True(store.Labeled("w:pig").HasAncestor(store.Labeled("noun")));

        Assert.Contains("Sentence input: ^w:pig w:is w:animal", module.Input("Pigs are animals."));
        Assert.NotNull(store.GetLink(store.Labeled("pig"), store.Labeled("is-a"), store.Labeled("animal")));
        Assert.Null(store.Labeled("w:pigs")?.GetTargetOfFirstLinkOfType("means"));
        Assert.Equal("Pigs are animals.", module.GenerateSentence(new Link(store.Labeled("pig"), store.Labeled("is-a"), store.Labeled("animal")),
            module.GetSequenceFromText("Are pigs animals?")));
    }

    [Theory]
    [InlineData("Fido goes outside.")]   // goes: a stored verb form, never a plural of "go"
    [InlineData("The dogs are chasing the cats.")]
    public void ReadingByRuleLeavesOtherWordsAlone(string sentence)
    {
        var (_, module) = FreshInterpreter();
        module.Input(sentence);
        Assert.Equal("OK.", module.Answer);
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
    public void AnUnknownPluralOfAnUnknownNounIsReadAsTheNewNounsPlural()
    {
        var (store, module) = FreshInterpreter();

        // "horse" is close to "house", so that is asked first (as for "A horse is an animal").
        module.Input("Horses are in the barn.", rememberUnknownWords: true);
        Assert.Equal("Did you mean \"houses\"?", module.Answer);
        string report = module.Input("no", rememberUnknownWords: true);

        Assert.Equal("OK.", module.Answer);
        Assert.Null(store.Labeled("w:horses"));
        Assert.True(store.Labeled("w:horse").HasAncestor(store.Labeled("noun")), report);
        Assert.Contains(store.Labeled("horse").LinksTo, link => link.LinkType.Label.StartsWith("located") && link.To.Label == "barn");
        Assert.Null(store.Labeled("horses"));
        Assert.Contains("plural by sDefault, guessed", report);

        // (Generation can't yet say a newly learned place, "the barn", so the answer is asked about the yard.)
        module.Input("Horses are in the yard.", rememberUnknownWords: true);
        module.Input("Are horses in the yard?");
        Assert.Equal("Horses are in the yard.", module.Answer);
    }

    [Fact]
    public void AnUnknownWordThatIsNoNounIsNotReadAsAPlural()
    {
        var (store, module) = FreshInterpreter();

        string report = module.Input("Fido glorps Rover.", rememberUnknownWords: true);

        // Read once: "glorps" as a new noun's plural fits no place, so the verb's place took it as a word of its own
        // (the sentence states nothing, so nothing is kept).
        Assert.Null(store.Labeled("w:glorp"));
        Assert.Null(store.Labeled("glorp"));
        Assert.Contains("glorps → w:glorps (not known: a new word, its class to be guessed", report);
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

    [Fact]
    public void ALearnedNounIsToldApartByHowTheSentenceUsesIt()
    {
        var (store, module) = FreshInterpreter();

        module.Input("Horses are in the barn.", rememberUnknownWords: true);
        module.Input("no", rememberUnknownWords: true);  // not "houses"
        Assert.Equal("OK.", module.Answer);

        // A plural: a count noun. After "the": a common noun.
        Assert.Contains(store.Labeled("countNoun"), store.Labeled("w:horse").Parents);
        Assert.Contains(store.Labeled("commonNoun"), store.Labeled("w:barn").Parents);
        Assert.DoesNotContain(store.Labeled("noun"), store.Labeled("w:barn").Parents);
        // So an article can be said with them.
        module.Input("Where are the horses?");
        Assert.Equal("The horses are in the barn.", module.Answer);
        // "a barn" tells more: a count noun.
        module.Input("A barn is a building.", rememberUnknownWords: true);
        Assert.Contains(store.Labeled("countNoun"), store.Labeled("w:barn").Parents);
    }

    [Fact]
    public void AnUnknownPluralComplementIsLearnedAsACountNounNotAnAdjective()
    {
        var (store, module) = FreshInterpreter();

        module.Input("Rover is a dog.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);

        string dogsReport = module.Input("Dogs are mammals.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Assert.Null(store.Labeled("w:mammals"));
        Assert.Contains(store.Labeled("countNoun"), store.Labeled("w:mammal").Parents);
        Assert.NotNull(store.GetLink(store.Labeled("dog"), store.Labeled("is-a"), store.Labeled("mammal")));
        Assert.Contains("plural by sDefault, guessed", dogsReport);

        module.Input("Mammals are animals.", rememberUnknownWords: true);
        Assert.Equal("OK.", module.Answer);
        Assert.NotNull(store.GetLink(store.Labeled("mammal"), store.Labeled("is-a"), store.Labeled("animal")));

        module.Input("Is Rover a mammal?");
        Assert.Equal("Rover is a mammal.", module.Answer);

        module.Input("Is Rover an animal?");
        Assert.Equal("Rover is an animal.", module.Answer);
    }
}
