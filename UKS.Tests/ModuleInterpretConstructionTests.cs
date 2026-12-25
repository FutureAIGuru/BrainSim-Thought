using System.Linq;
using BrainSimulator.Modules;
using UKS.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

// Constructions batch (2026-12-23, CONSTRUCTIONS.md): word orders of one template, reorderings with the same meaning,
// reported speech, questions in disguise, exclamatives, adverbial clauses, verb complements, weather "it", noun
// phrase modifiers.
public class ModuleInterpretConstructionTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretConstructionTests(ITestOutputHelper output) => this.output = output;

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

    // Reads each sentence in order; the last one's executed relationships must hold every expected one.
    private string Read(ModuleInterpret module, params string[] sentences)
    {
        string report = "";
        foreach (string sentence in sentences) report = module.NewInput(sentence, rememberUnknownWords: true);
        string executed = Executed(report);
        output.WriteLine(module.Answer);
        output.WriteLine(executed.Length > 0 ? executed : report);
        return executed;
    }

    // Step 0: one template, several word orders.
    [Theory]
    [InlineData("If Fido is outside, Fido is cold.", "IF")]
    [InlineData("Fido is cold if Fido is outside.", "IF")]
    public void AConditionIsReadInEitherOrder(string sentence, string expected)
    {
        var (_, module) = FreshInterpreter();
        string executed = Read(module, sentence);
        Assert.Contains(expected, executed);
    }

    [Fact]
    public void AQuestionAfterAConditionAsksOnTheAssumption()
    {
        var (_, module) = FreshInterpreter();
        Read(module, "Fido is green if Fido is outside.", "If Fido is outside, is Fido green?");
        Assert.Contains("Fido is green", module.Answer);
    }

    // Step 1: reorderings that mean their plain sentence.
    [Theory]
    [InlineData("It was Fido who chased the cat.", "[fido→was.chases→cat0]")]
    [InlineData("It is Fido that chases the cat.", "[fido→chases→cat0]")]
    [InlineData("What Fido chases is the cat.", "[fido→chases→cat0]")]
    [InlineData("What Fido likes is a bone.", "[fido→likes→bone]")]
    [InlineData("The cat, Fido chases.", "[fido→chases→cat0]")]
    [InlineData("Cats, Fido dislikes.", "[fido→dislikes→cat]")]
    [InlineData("Never has Fido chased a cat.", "[fido→was.chases.NOT→cat]")]
    public void AReorderedSentenceMeansThePlainOne(string sentence, string expected)
    {
        var (_, module) = FreshInterpreter();
        string executed = Read(module, sentence);
        Assert.Equal("OK.", module.Answer);
        Assert.Contains(expected, executed);
    }

    // Step 2: what is reported is held possible, with who it comes from; "knows" states it.
    [Theory]
    [InlineData("Rover said Fido is green.", "[rover→was.says→[fido→is.?→green]]")]
    [InlineData("Rover said that Fido is green.", "[rover→was.says→[fido→is.?→green]]")]
    [InlineData("Rover said that Fido was hungry.", "[rover→was.says→[fido→was.is.?→hungry]]")]
    [InlineData("I thought that Fido was outside.", "[speaker→was.thinks→[fido→was.located.?→outside]]")]
    [InlineData("Rover imagined that Fido is green.", "[rover→was.imagines→[fido→is.?→green]]")]
    [InlineData("I suggest that Fido stay outside.", "[speaker→suggests→[")]
    public void AReportHoldsWhatIsReportedPossible(string sentence, string expected)
    {
        var (store, module) = FreshInterpreter();
        string executed = Read(module, sentence);
        Assert.Equal("OK.", module.Answer);
        Assert.Contains(expected, executed);
        // It is one of Fido's links, as a possibility only.
        Link held = Assert.Single(store.Labeled("fido")!.LinksTo, link => link.LinkType!.HasProperty("isPossible"));
        Assert.True(held.IsHeldPossible());
        Assert.DoesNotContain(store.GetAttributes("fido"), known => known.To?.Label is "green" or "hungry" or "outside");
    }

    [Fact]
    public void WhatIsReportedIsNotKnown()
    {
        var (_, module) = FreshInterpreter();
        Read(module, "Rover said that Fido is green.", "Is Fido green?");
        Assert.StartsWith("I don't know", module.Answer);
    }

    // Step 3: questions in disguise.
    [Theory]
    [InlineData("Do you know where Fido is?", "doghouse")]
    [InlineData("Tell me where Fido is.", "doghouse")]
    [InlineData("Do you know whether Fido is outside?", "doghouse")]
    public void AnEmbeddedQuestionIsAsked(string question, string expected)
    {
        var (_, module) = FreshInterpreter();
        Read(module, "Fido is in the doghouse.", question);
        Assert.Contains(expected, module.Answer);
    }

    [Theory]
    [InlineData("Fido is brown, isn't he?", "Fido is brown")]
    [InlineData("Fido is green, isn't he?", "know")]
    [InlineData("Fido isn't green, is he?", "know")]
    public void ATagQuestionAsksItsStatement(string question, string expected)
    {
        var (store, module) = FreshInterpreter();
        Read(module, question);
        Assert.Contains(expected, module.Answer);
        Assert.Empty(store.Labeled("fido")!.LinksTo.Where(link => link.To?.Label is "green"));
    }

    // Step 4: exclamatives state their plain sentence.
    [Theory]
    [InlineData("What a big dog Fido is!", "[fido→is-a→dog]|[fido→is→big]")]
    [InlineData("How big Fido is!", "[fido→is→big]")]
    public void AnExclamationStatesItsSentence(string sentence, string expected)
    {
        var (_, module) = FreshInterpreter();
        string executed = Read(module, sentence);
        Assert.Equal("OK.", module.Answer);
        foreach (string relationship in expected.Split('|')) Assert.Contains(relationship, executed);
    }

    // Step 5: adverbial clauses as statements: both clauses are stated, and linked by the core's clause types (BECAUSE,
    // AFTER; BEFORE is AFTER's inverse) or atTime.
    [Theory]
    [InlineData("Fido is hungry because Fido didn't eat.", "[[fido→is→hungry]→BECAUSE→[fido→was.eats.NOT]]", "hungry")]
    [InlineData("Because Fido didn't eat, Fido is hungry.", "[[fido→is→hungry]→BECAUSE→[fido→was.eats.NOT]]", "hungry")]
    [InlineData("Fido barked when the cat came.", "[[fido→was.barks]→atTime→[cat0→was.comes]]", "was.barks")]
    [InlineData("Fido barked before the cat came.", "[[cat0→was.comes]→AFTER→[fido→was.barks]]", "was.barks")]
    [InlineData("Fido barked after the cat came.", "[[fido→was.barks]→AFTER→[cat0→was.comes]]", "was.barks")]
    public void AnAdverbialClauseIsStated(string sentence, string expected, string stated)
    {
        var (store, module) = FreshInterpreter();
        string executed = Read(module, sentence);
        Assert.Equal("OK.", module.Answer);
        Assert.Contains(expected, executed);
        Assert.Contains(store.Labeled("fido")!.LinksTo, link => link.LinkType?.Label == stated || link.To?.Label == stated);
    }

    // Step 6: verbs taking an event.
    [Theory]
    [InlineData("Fido seems to be hungry.", "[fido→is.seems→hungry]")]
    [InlineData("I made Fido sit.", "[speaker→was.makes→[fido→sits]]|[fido→sits]")]
    [InlineData("I persuaded Rover to sit.", "[speaker→was.persuades→[rover→sits]]")]
    [InlineData("Fido promised Rover to behave.", "[[fido→was.promises→[fido→behaves]]→recipient→rover]")]
    [InlineData("Fido used to chase cats.", "[fido→was.chases→cat]")]
    [InlineData("Fido is about to eat.", "[fido→eats.will]")]
    public void AVerbTakesAnEvent(string sentence, string expected)
    {
        var (_, module) = FreshInterpreter();
        string executed = Read(module, sentence);
        Assert.Equal("OK.", module.Answer);
        foreach (string relationship in expected.Split('|')) Assert.Contains(relationship, executed);
    }

    [Fact]
    public void WhatSeemsIsNotKnown()
    {
        var (_, module) = FreshInterpreter();
        Read(module, "Fido seems to be hungry.", "Is Fido hungry?");
        Assert.StartsWith("I don't know", module.Answer);
    }

    [Fact]
    public void WhatSomeoneIsPersuadedToDoIsNotStated()
    {
        var (store, module) = FreshInterpreter();
        Read(module, "I persuaded Rover to sit.");
        Assert.DoesNotContain(store.Labeled("rover")!.LinksTo, link => link.LinkType?.Label == "sits");
    }

    // Step 7: the weather "it".
    [Theory]
    [InlineData("It is raining.", "[weather→rains.ongoing]")]
    [InlineData("It snowed.", "[weather→was.snows]")]
    public void ItIsTheWeather(string sentence, string expected)
    {
        var (_, module) = FreshInterpreter();
        string executed = Read(module, sentence);
        Assert.Equal("OK.", module.Answer);
        Assert.Contains(expected, executed);
        Assert.DoesNotContain("pronounAntecedent", executed);
    }

    // Step 8: noun phrase modifiers. A thing made for a description has it (stored with the thing, not listed).
    [Theory]
    [InlineData("The dog chasing the cat is hungry.", "dog0", "chases.ongoing", "cat0", "[dog0→is→hungry]")]
    [InlineData("The dog that chased the cat is hungry.", "dog0", "was.chases", "cat0", "[dog0→is→hungry]")]
    [InlineData("The cat Fido chased was black.", "fido", "was.chases", "cat0", "[cat0→was.is→black]")]
    [InlineData("The cat that Fido chased was black.", "fido", "was.chases", "cat0", "[cat0→was.is→black]")]
    public void ARelativeClauseDescribesItsReferent(string sentence, string source, string type, string target, string expected)
    {
        var (store, module) = FreshInterpreter();
        string executed = Read(module, sentence);
        Assert.Equal("OK.", module.Answer);
        Assert.Contains(expected, executed);
        Assert.NotNull(store.GetLink(store.Labeled(source), store.Labeled(type), store.Labeled(target)));
    }

    [Theory]
    [InlineData("Fido, my brown dog, is hungry.", "[fido→is→hungry]|[fido→is-a→dog]|[fido→is→brown]")]
    [InlineData("Fido, a small dog, chased the cat.", "[fido→was.chases→cat0]|[fido→is-a→dog]|[fido→is→small]")]
    public void AnAppositiveSaysWhatItsNounIs(string sentence, string expected)
    {
        var (_, module) = FreshInterpreter();
        string executed = Read(module, sentence);
        Assert.Equal("OK.", module.Answer);
        foreach (string relationship in expected.Split('|')) Assert.Contains(relationship, executed);
    }

    [Fact]
    public void ARelativeClauseFindsWhatItDescribes()
    {
        var (store, module) = FreshInterpreter();
        Read(module, "Fido is chasing the cat.", "The dog chasing the cat is hungry.");
        Assert.Contains(store.Labeled("fido")!.LinksTo, link => link.To?.Label == "hungry");
        Assert.Null(store.Labeled("dog0"));
    }

    // Step 9: an event before the clause.
    [Fact]
    public void AnEventBeforeTheClause()
    {
        var (store, module) = FreshInterpreter();
        string executed = Read(module, "Having eaten, Fido went to sleep.");
        Assert.Equal("OK.", module.Answer);
        Assert.Contains("[[fido→was.sleeps]→AFTER→[fido→was.eats]]", executed);
        Assert.Contains(store.Labeled("fido")!.LinksTo, link => link.LinkType?.Label == "was.sleeps");
    }

    [Fact]
    public void WhatIsKnownIsStated()
    {
        var (_, module) = FreshInterpreter();
        string executed = Read(module, "Rover knows that Fido is green.");
        Assert.Contains("[fido→is→green]", executed);
        Assert.Contains("[rover→knows→[fido→is→green]]", executed);
        Read(module, "Is Fido green?");
        Assert.Contains("Fido is green", module.Answer);
    }
}
