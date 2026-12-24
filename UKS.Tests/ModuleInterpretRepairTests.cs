using System.Linq;
using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

// Repairs batch (2026-12-23, REPAIRS.md): teaching, instances, names, ambiguity, learning, constructions.
public class ModuleInterpretRepairTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretRepairTests(ITestOutputHelper output) => this.output = output;

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private static bool Stored(UKS store, string from, string type, string to) =>
        store.Labeled(from) is Thought source && store.Labeled(type) is Thought linkType && store.Labeled(to) is Thought target &&
        store.GetLink(source, linkType, target) is not null;

    // A new sentence; a spelling question about a new name is answered no.
    private string Say(ModuleInterpret module, string sentence)
    {
        string report = module.NewInput(sentence, rememberUnknownWords: true);
        while (module.Answer.StartsWith("Did you mean")) report = module.Add("no", rememberUnknownWords: true);
        output.WriteLine($"{sentence} → {module.Answer}");
        return report;
    }

    private string Add(ModuleInterpret module, string text)
    {
        string report = module.Add(text, rememberUnknownWords: true);
        output.WriteLine($"  + {text} → {module.Answer}");
        return report;
    }

    // Item 1: "Spot and Kenny" is one unit meaning each conjunct; the template learned reads other pairs.
    [Fact]
    public void AConjoinedPhraseIsExplainedByAStatementAboutEach()
    {
        var (store, module) = FreshInterpreter();
        // "both" is read since the template hierarchy (floatedQuantifier), so "too" stands in for a word nothing reads.
        Say(module, "Fido and Rover are dogs too.");
        Assert.StartsWith("I don't understand", module.Answer);
        output.WriteLine(Add(module, "Fido and Rover are dogs."));
        Assert.StartsWith("Thanks", module.Answer);
        Assert.True(Stored(store, "fido", "is-a", "dog"));
        Assert.True(Stored(store, "rover", "is-a", "dog"));
        Say(module, "Fido and Kenny are animals too.");
        Assert.True(Stored(store, "kenny", "is-a", "animal"));
    }

    // Item 1: the Added box says why an explanation doesn't fit.
    [Fact]
    public void TheAddedBoxSaysWhyAnExplanationIsNotTaken()
    {
        var (_, module) = FreshInterpreter();
        Say(module, "Fido and Rover are glorpy too.");
        Add(module, "Fido and Spot are dogs");
        Assert.DoesNotContain("That doesn't explain", module.Answer);
        Assert.Contains("mentions", module.Answer);
    }

    // Item 2: "the cat" chased is one cat; what is said of "the cat" next is said of it.
    [Fact]
    public void TheCatChasedIsOneCat()
    {
        var (store, module) = FreshInterpreter();
        output.WriteLine(Say(module, "Fido chased the cat."));
        Thought cat = store.Labeled("cat")!;
        Thought? chased = store.Labeled("cat0");
        Assert.NotNull(chased);
        Assert.Contains(cat, chased!.Parents);
        Assert.False(Stored(store, "fido", "was.chases", "cat"));
        Assert.True(Stored(store, "fido", "was.chases", "cat0"));
        Say(module, "The cat is black.");
        Assert.True(Stored(store, "cat0", "is", "black"));
        Assert.False(Stored(store, "cat", "is", "black"));
        Say(module, "Did Fido chase the cat?");
        Assert.Contains("chased the black cat", module.Answer);
        Say(module, "What did Fido chase?");
        Assert.Contains("the black cat", module.Answer);
    }

    // Item 2: with no cat told of, "the cat" in a copula statement or an is-a is still about cats.
    [Fact]
    public void TheCatIsStillTheClassWhereNoCatIsMeant()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "The cat is an animal.");
        Assert.True(Stored(store, "cat", "is-a", "animal"));
        Say(module, "Fido chased the cat.");
        Say(module, "The cat is a mammal.");
        Assert.True(Stored(store, "cat", "is-a", "mammal"));
        Assert.Null(store.Labeled("cat1"));
    }

    // Item 3: a horse named Felix, with Felix a cat, is a second thing of that name; the sentence decides which is meant.
    [Fact]
    public void OneNameCanNameTwoThings()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Felix is a cat.");
        Say(module, "Horses eat hay.");
        Say(module, "The brown horse is named Felix.");
        Assert.DoesNotContain("two things one", module.Answer);
        Thought? horse = store.Labeled("felix1");
        Assert.NotNull(horse);
        Assert.True(horse!.HasAncestor(store.Labeled("horse")!));
        Assert.True(store.Labeled("felix")!.HasAncestor(store.Labeled("cat")!));
        output.WriteLine(Say(module, "Felix ate the hay."));
        Assert.Contains(store.Labeled("felix1")!.LinksTo, link => link.LinkType?.Label == "was.eats");
        Assert.DoesNotContain(store.Labeled("felix")!.LinksTo, link => link.LinkType?.Label == "was.eats");
        // Nothing known decides, so the last one mentioned is meant.
        Say(module, "Felix is hungry.");
        Assert.True(Stored(store, "felix1", "is", "hungry"));
    }

    // Item 3: the same thing learned twice is one: what was said of the black cat is said of Felix.
    [Fact]
    public void AThingNamedWithAKnownNameIsTheKnownThing()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Felix is a cat.");
        Say(module, "The black cat is hungry.");
        Say(module, "The black cat is named Felix.");
        Assert.DoesNotContain("two things one", module.Answer);
        Assert.True(Stored(store, "felix", "is", "hungry"));
        Assert.True(Stored(store, "felix", "is", "black"));
        Assert.Null(store.Labeled("cat0"));
    }

    // Item 4: what is known of each thing named Felix decides which one is meant, before which was mentioned last.
    [Fact]
    public void WhatIsKnownDecidesWhichFelixIsMeant()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Felix is a cat.");
        Say(module, "Horses eat hay.");
        Say(module, "Cats chase mice.");
        Say(module, "The brown horse is named Felix.");
        Say(module, "Felix chased the mouse.");
        Assert.Contains(store.Labeled("felix")!.LinksTo, link => link.LinkType?.Label == "was.chases");
        Assert.DoesNotContain(store.Labeled("felix1")!.LinksTo, link => link.LinkType?.Label == "was.chases");
    }

    // Item 5: "it" is the thing of the sentence before known to do what is said; the instance, not the class.
    [Fact]
    public void ItIsWhatIsKnownToDoWhatIsSaid()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Balls roll.");
        Say(module, "Fido chased the ball.");
        Say(module, "It rolled.");
        Assert.Contains(store.Labeled("ball0")!.LinksTo, link => link.LinkType?.Label == "was.roll");
        Say(module, "The cat chased the mouse.");
        Say(module, "It was hungry.");
        Assert.True(Stored(store, "cat0", "was.is", "hungry"));
        Assert.False(Stored(store, "cat", "was.is", "hungry"));
    }

    // Item 5: "with" is said of the event unless the thing is known to have it.
    [Fact]
    public void WithIsSaidOfTheEventUnlessTheThingIsKnownToHaveIt()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Cats have collars.");
        output.WriteLine(Say(module, "Fido saw the cat with the collar."));
        // The cat with the collar, one cat (cats have collars, so it needs no collar of its own).
        Assert.True(Stored(store, "fido", "was.sees", "cat0"));
        Assert.DoesNotContain(store.Labeled("fido")!.LinksTo, link => link.LinksTo.Any(placed => placed.LinkType?.Label == "with"));
        output.WriteLine(Say(module, "Fido chased the dog with the stick."));
        Assert.Contains(store.Labeled("fido")!.LinksTo, link => link.LinkType?.Label == "was.chases" &&
            link.LinksTo.Any(placed => placed.LinkType?.Label == "with"));
    }

    // Item 4: a noun with two meanings; what its relationship expects decides ("in the pen": a place).
    [Fact]
    public void WhatARelationshipExpectsDecidesWhichMeaningOfANoun()
    {
        string vocabulary = System.IO.Path.Combine(System.IO.Path.GetTempPath(), $"pens{System.Guid.NewGuid():N}.txt");
        System.IO.File.WriteAllText(vocabulary, "[w:pen->is-a->countNoun]\n[w:pen->spelled->^p e n]\n[pen->is-a->Object]\n[w:pen->means->pen]\n" +
            "[enclosure->is-a->location]\n[w:pen->means->enclosure]\n");
        ModuleInterpret.ExtraVocabularyFiles.Clear();
        ModuleInterpret.ExtraVocabularyFiles.Add(vocabulary);
        try
        {
            var (store, module) = FreshInterpreter();
            output.WriteLine(Say(module, "Fido is in the pen."));
            Assert.True(Stored(store, "fido", "located", "enclosure"));
            Say(module, "Fido ate the pen.");
            Assert.Contains(store.Labeled("fido")!.LinksTo, link => link.LinkType?.Label == "was.eats" && link.To!.HasAncestor(store.Labeled("pen")!));
        }
        finally
        {
            ModuleInterpret.ExtraVocabularyFiles.Clear();
            System.IO.File.Delete(vocabulary);
        }
    }

    // Item 6: rule shapes learned from "Yes/No, because".
    private void Teach(ModuleInterpret module, string question, string answer)
    {
        Say(module, question);
        output.WriteLine(Add(module, answer));
    }

    [Fact]
    public void ASymmetricRelationshipIsLearned()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Fido is near Rover.");
        Teach(module, "Is Rover near Fido?", "Yes, because Fido is near Rover.");
        Say(module, "Spot is near Fido.");
        Assert.StartsWith("Fido is near", Say(module, "Is Fido near Spot?") is var _ ? module.Answer : "");
    }

    [Fact]
    public void AnInverseIsLearned()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Spot is bigger than Rover.");
        Teach(module, "Is Rover smaller than Spot?", "Yes, because Spot is bigger than Rover.");
        Say(module, "Fido is bigger than Spot.");
        Say(module, "Is Spot smaller than Fido?");
        Assert.DoesNotContain("know", module.Answer);
    }

    [Fact]
    public void OneRelationshipImplyingAnotherIsLearned()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Fido chased Rover.");
        Teach(module, "Did Fido see Rover?", "Yes, because Fido chased Rover.");
        Say(module, "Spot chased Fido.");
        Say(module, "Did Spot see Fido?");
        Assert.DoesNotContain("know", module.Answer);
    }

    [Fact]
    public void ValuesThatExcludeEachOtherAreLearned()
    {
        var (store, module) = FreshInterpreter();
        Teach(module, "Is Fido black?", "No, because Fido is brown.");
        Assert.True(store.Labeled("color")!.HasProperty("isExclusive"));
        Say(module, "Rover is white.");
        Say(module, "Is Rover black?");
        Assert.StartsWith("No", module.Answer);
    }

    [Fact]
    public void AReasonAboutTheThingAskedIsARule()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Fido is inside.");
        Teach(module, "Is Fido green?", "Yes, because Fido is outside.");
        Say(module, "Fido is inside.");
        Say(module, "Is Fido green?");
        Assert.DoesNotContain("Yes", module.Answer);
        Say(module, "Fido is outside.");
        Say(module, "Is Fido green?");
        Assert.Contains("green", module.Answer);
        Assert.DoesNotContain("know", module.Answer);
    }

    // Item 7: "Pursue means chase", "A beagle is a kind of dog".
    [Fact]
    public void AWordCanBeToldToMeanAnother()
    {
        var (store, module) = FreshInterpreter();
        output.WriteLine(Say(module, "Pursue means chase."));
        Say(module, "Fido pursued Rover.");
        Assert.Equal("OK.", module.Answer);
        Assert.True(Stored(store, "fido", "was.chases", "rover"));
        Say(module, "Doggy means dog.");
        Say(module, "Spot is a doggy.");
        Assert.True(Stored(store, "spot", "is-a", "dog"));
        Say(module, "A beagle is a kind of dog.");
        Assert.True(Stored(store, "beagle", "is-a", "dog"));
    }

    // Item 8: a verb learned from a sentence is an action: "What does Fido do?" includes it.
    [Fact]
    public void ALearnedVerbIsAnAction()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Fido glorps the cat.");
        Assert.True(store.Labeled("glorps")!.HasAncestor(store.Labeled("action")!));
        Say(module, "What does Fido do?");
        Assert.Contains("glorp", module.Answer);
    }

    // Item 9: the same reason told of two dogs is a rule about dogs, which holds of another dog.
    [Fact]
    public void TheSameReasonForTwoThingsIsARuleAboutTheirKind()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Rover is a dog.");
        Teach(module, "Is Fido green?", "Yes, because Fido is outside.");
        Teach(module, "Is Rover green?", "Yes, because Rover is outside.");
        Say(module, "Spot is a dog.");
        Say(module, "Spot is outside.");
        Say(module, "Is Spot green?");
        Assert.Contains("green", module.Answer);
        Assert.DoesNotContain("know", module.Answer);
        Say(module, "Spot is inside.");
        Say(module, "Is Spot green?");
        Assert.DoesNotContain("Yes", module.Answer);
    }

    // Item 10: two learned templates differing in one word of a shared class give one for the class.
    [Fact]
    public void LearnedTemplatesDifferingInOneWordGeneralize()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Spot and Kenny are both dogs");
        output.WriteLine(Add(module, "Spot and Kenny are dogs"));
        Say(module, "Fido and Rover are all animals");
        output.WriteLine(Add(module, "Fido and Rover are animals"));
        Say(module, "Spot and Fido are each pets.");
        Assert.Equal("OK.", module.Answer.Split(" (")[0]);
        Assert.True(Stored(store, "spot", "is-a", "pet"));
    }

    // Item 11: a place receives nothing: "came to the yard" is where, "handed the ball to Rover" to whom.
    [Fact]
    public void APlaceIsNotARecipient()
    {
        var (store, module) = FreshInterpreter();
        string report = Say(module, "Fido came to the yard.");
        Assert.DoesNotContain("recipient", report.Split("Executed relationships").Last().Split("Sentence memory")[0]);
        report = Say(module, "Fido handed the ball to Rover.");
        Assert.Contains("→recipient→rover]", report);
    }

    // Item 14: two predicates of one subject.
    [Fact]
    public void TwoPredicatesShareTheirSubject()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Fido chased the cat and ate dinner.");
        Assert.True(Stored(store, "fido", "was.chases", "cat0"), module.Answer);
        Assert.True(Stored(store, "fido", "was.eats", "dinner"), module.Answer);
        Say(module, "Rover is small and chases cats.");
        Assert.True(Stored(store, "rover", "is", "small"), module.Answer);
        Assert.True(Stored(store, "rover", "chases", "cat"), module.Answer);
    }

    // Items 12 and 13: extraposition and noun complement clauses.
    [Fact]
    public void ExtraposedAndNounComplementClauses()
    {
        var (store, module) = FreshInterpreter();
        string report = Say(module, "It is true that Fido is green.");
        Assert.True(Stored(store, "fido", "is", "green"), report);
        report = Say(module, "It is likely that Rover is brown.");
        Assert.Contains("[[rover→is.?→brown]→hasLikelihood→likely]", report);
        Assert.False(Stored(store, "rover", "is", "brown"));
        report = Say(module, "Rover knows the fact that Spot is black.");
        Assert.Contains("knownBy", report);
        Assert.True(Stored(store, "spot", "is", "black"), report);
    }

    // Item 15: questions about what was told: a told reason answers "Why", a report "What did X say?".
    [Fact]
    public void AToldReasonAnswersWhy()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Fido is green because Fido is outside.");
        Say(module, "Why is Fido green?");
        Assert.Equal("Because Fido is outside.", module.Answer);
        Say(module, "Rover said Spot is brown.");
        Say(module, "What did Rover say?");
        Assert.Equal("Rover said that Spot is brown.", module.Answer);
    }

    // Item 16: a negated modal is said.
    [Fact]
    public void ANegatedModalIsSaid()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Fido can't read.");
        Say(module, "Can Fido read?");
        Assert.Equal("No, Fido can not read.", module.Answer);
    }

    // Item 15: questions about a report.
    [Fact]
    public void AReportIsAsked()
    {
        var (store, module) = FreshInterpreter();
        Say(module, "Rover said Fido is brown.");
        Say(module, "Did Rover say Fido is brown?");
        Assert.Equal("Rover said that Fido is brown.", module.Answer);
        Say(module, "Who said Fido is brown?");
        Assert.Equal("Rover said that Fido is brown.", module.Answer);
        Say(module, "Did Spot say Fido is brown?");
        Assert.Equal("I don't know.", module.Answer);
    }

    // Item 18: phrasal verbs.
    [Fact]
    public void AParticleModifiesItsVerb()
    {
        var (store, module) = FreshInterpreter();
        string report = Say(module, "Fido ate up the dinner.");
        Assert.True(Stored(store, "fido", "was.eats.up", "dinner0"), report);
        report = Say(module, "Rover chased the cat away.");
        Assert.True(Stored(store, "rover", "was.chases.away", "cat0"), report);
        report = Say(module, "Spot ran away.");
        Assert.Contains("[spot→was.runs.away]", report);
    }

    // Item 19: manner adverbs, read by rule from a known adjective.
    [Fact]
    public void AMannerAdverbSaysHowAnEventWasDone()
    {
        var (store, module) = FreshInterpreter();
        string report = Say(module, "Fido ran happily.");
        Assert.Contains("[[fido→was.runs]→manner→happy]", report);
        report = Say(module, "Rover chased the cat happily.");
        Assert.Contains("[[rover→was.chases→cat0]→manner→happy]", report);
    }

    // Item 20: a counterfactual is the rule as it holds whenever.
    [Fact]
    public void ACounterfactualIsARule()
    {
        var (store, module) = FreshInterpreter();
        string report = Say(module, "If Fido were outside, Fido would be green.");
        Assert.Contains("[[fido→is.?→green]→IF→[fido→located.?→outside]]", report);
        Say(module, "Fido is outside.");
        Say(module, "Is Fido green?");
        Assert.StartsWith("Fido is green", module.Answer);
    }
}
