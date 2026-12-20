using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Nested templates (BrainSimulator/Modules/Experimental/NESTED_TEMPLATES.md): a copula complement or
/// predicate means a relationship whose subject is still open (a bare role), and the clause fills it by
/// reference from its subject (FillOpenRoles). One clause template and the copula predicate read what six
/// copula sentence templates read, and combinations none of them had.
/// </summary>
public class ModuleInterpretNestedTemplateTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretNestedTemplateTests(ITestOutputHelper output) => this.output = output;

    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    // Each statement stores every expected fact (from|type|to), read by the clause template.
    [Theory]
    [InlineData("Fido is brown.", "fido|is|brown")]
    [InlineData("Fido is a dog.", "fido|is-a|dog")]
    [InlineData("Fido is in the yard.", "fido|located|yard")]
    [InlineData("Fido is outside.", "fido|located|outside")]
    // Not read by any sentence template before: negation, tense and modals with a place.
    [InlineData("Fido was not outside.", "fido|was.located.not|outside")]
    [InlineData("The cat was under the table.", "cat|was.located.under|table")]
    [InlineData("Fido should be in the yard.", "fido|located.should|yard")]
    // Conjoined subjects and complements: one relationship each.
    [InlineData("Fido and Rover are not brown.", "fido|is.not|brown", "rover|is.not|brown")]
    [InlineData("Fido and Rover are small and black.", "fido|is|small", "rover|is|small", "fido|is|black", "rover|is|black")]
    [InlineData("No dogs are green.", "dog|is.not|green")]
    public void AClauseFillsThePredicatesSubject(string sentence, params string[] facts)
    {
        var (store, module) = FreshInterpreter();
        string report = module.Input(sentence, rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.StartsWith("OK.", module.Answer);
        Assert.Contains("clauseTemplate", report);
        foreach (string fact in facts)
        {
            string[] parts = fact.Split('|');
            Assert.True(store.GetLink(store.Labeled(parts[0]), store.Labeled(parts[1]), store.Labeled(parts[2])) is not null,
                $"Expected [{fact}] from \"{sentence}\".\n\n{report}");
        }
    }

    // The question frames: each is written once and asks about whatever predicate or complement it holds,
    // with what its own words lend ("Was", "Can"). Several of these had no template before.
    [Theory]
    [InlineData("Fido was in the yard.", "Was Fido in the yard?", "Fido was in the yard.", "copulaQuestion")]
    [InlineData("Fido is in the yard.", "Is Fido not in the yard?", "No, Fido is in a yard.", "copulaQuestion")]
    [InlineData("Fido is a dog.", "Is Fido a dog?", "Fido is a dog.", "copulaQuestion")]
    [InlineData("Fido can be in the yard.", "Can Fido be in the yard?", "Fido can be in the yard.", "auxiliaryQuestion")]
    [InlineData("Fido should be outside.", "Should Fido be outside?", "Fido should be outside.", "auxiliaryQuestion")]
    [InlineData("Fido was outside.", "Who was outside?", "Fido was outside.", "subjectQuestion")]
    [InlineData("Fido is in the yard.", "Who is in the yard?", "Fido is in the yard.", "subjectQuestion")]
    [InlineData("Rover was brown.", "What color was Rover?", "Rover was brown.", "frontedQuestion")]
    [InlineData("The cat is under the table.", "Where is the cat?", "The cat is under a table.", "frontedQuestion")]
    public void AQuestionFrameAsksAboutItsPredicate(string fact, string question, string answer, string frame)
    {
        var (_, module) = FreshInterpreter();
        module.Input(fact, rememberUnknownWords: true);
        Assert.StartsWith("OK.", module.Answer);
        string report = module.Input(question, rememberUnknownWords: true);
        output.WriteLine(report);
        Assert.Equal(answer, module.Answer);
        Assert.Contains(frame, report);
    }

    // A question word asks for a value: it fills the subject as the query variable ??.
    [Fact]
    public void AQuestionWordIsTheQueryVariable()
    {
        var (_, module) = FreshInterpreter();
        string report = module.Input("Who is in the yard?", rememberUnknownWords: true);
        Assert.Contains("[??→located.?→yard]", report);
    }

    // "be" is the copula's plain form: read as w:is, the modal modifying the predicate's relationship.
    [Fact]
    public void BeIsTheCopulasPlainForm()
    {
        var (store, module) = FreshInterpreter();
        string report = module.Input("Rover can be brown.", rememberUnknownWords: true);
        Assert.Contains("w:is (copula, plainForm)", report);
        Assert.Contains("modalPredicate", report);
        Assert.NotNull(store.GetLink(store.Labeled("rover"), store.Labeled("is.can"), store.Labeled("brown")));
    }

    // A predicate's relationship keeps its subject open; nothing with an open role is ever stored.
    [Fact]
    public void AnOpenSubjectIsNeverStored()
    {
        var (store, module) = FreshInterpreter();
        string report = module.Input("Fido is brown.", rememberUnknownWords: true);
        Assert.Contains("[subjectRole→is.!→brown]", report);
        Assert.DoesNotContain(store.Labeled("subjectRole").LinksTo, link => link.LinkType == store.Labeled("is"));
    }

    // A reading that guesses a new word loses to one of the same words that doesn't ("anaimals" is close to
    // "animals"), now that one clause match holds both inner readings.
    [Fact]
    public void AnInnerReadingThatGuessesLosesToOneThatDoesNot()
    {
        var (_, module) = FreshInterpreter();
        module.Input("Dogs are anaimals.", rememberUnknownWords: true);
        Assert.Equal("Did you mean \"animals\"?", module.Answer);
    }
}
