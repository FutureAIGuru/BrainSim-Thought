using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

// The template hierarchy (2026-12-24, TEMPLATE_HIERARCHY.md): one composing template per part. Each case is a statement
// read by a fresh interpreter and a question whose answer must contain the expected words; recognition is what is tested.
public class ModuleInterpretHierarchyTests
{
    private readonly ITestOutputHelper output;
    public ModuleInterpretHierarchyTests(ITestOutputHelper output) => this.output = output;

    private string Answer(params string[] inputs)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        foreach (string input in inputs)
        {
            module.NewInput(input, rememberUnknownWords: true);
            output.WriteLine($"{input} → {module.Answer}");
        }
        return module.Answer;
    }

    // Step 1: a list needs "and"; floating quantifiers add nothing.
    [Theory]
    [InlineData("Fido, Rover and Spot are dogs.", "Is Spot a dog?", "Spot is a dog")]
    [InlineData("Fido, Rover, and Spot are green.", "Is Rover green?", "Rover is green")]
    [InlineData("Fido, Rover, Spot and Kenny are dogs.", "Is Kenny a dog?", "Kenny is a dog")]
    [InlineData("Fido and Rover are both dogs.", "Is Rover a dog?", "Rover is a dog")]
    [InlineData("Dogs are all green.", "Are dogs green?", "Dogs are green")]
    [InlineData("Fido and Rover all bark.", "Does Rover bark?", "Rover barks")]
    [InlineData("Fido and Rover can all bark.", "Can Rover bark?", "Rover can bark")]
    [InlineData("Fido and Rover are all in the yard.", "Is Rover in the yard?", "Rover is in the yard")]
    public void ListsAndFloatingQuantifiers(string statement, string question, string expected) =>
        Assert.Contains(expected, Answer(statement, question));

    // Step 2: one adjunct class, attached to a predicate, after a clause, or before it with a comma.
    [Theory]
    [InlineData("Fido is going to the yard this afternoon.", "Where is Fido going?", "yard")]
    [InlineData("This afternoon, Fido will go to the yard.", "Where will Fido go?", "yard")]
    [InlineData("Fido chased the cat yesterday in the yard.", "Did Fido chase the cat?", "Fido chased the cat")]
    [InlineData("In the yard, Fido chased the cat.", "Where did Fido chase the cat?", "in a yard")]
    [InlineData("Fido chased the cat in the yard yesterday.", "Where did Fido chase the cat?", "in a yard")]
    [InlineData("Fido was in the yard yesterday.", "When was Fido in the yard?", "yesterday")]
    [InlineData("Because Fido didn't eat, Fido is hungry.", "Is Fido hungry?", "Fido is hungry")]
    [InlineData("When the cat came, Fido barked.", "Did Fido bark?", "Fido barked")]
    [InlineData("Fido barked although Fido was happy.", "Did Fido bark?", "Fido barked")]
    [InlineData("Fido waited until the cat came.", "Did Fido wait?", "Fido waited")]
    [InlineData("Fido barks every day.", "Does Fido bark?", "Fido barks")]
    [InlineData("Last week, Fido chased the cat.", "Did Fido chase the cat?", "Fido chased the cat")]
    [InlineData("Fido plays fetch outside.", "Where does Fido play fetch?", "outside")]
    public void Adjuncts(string statement, string question, string expected) =>
        Assert.Contains(expected, Answer(statement, question));

    // A place or time before a list of subjects: the comma after it doesn't start the list, and each subject's event is stated
    // and placed.
    [Theory]
    [InlineData("In the yard, Fido, Rover and Spot chased the cat.", "Who chased the cat?", "Fido chased the cat.\nRover chased the cat.\nSpot chased the cat.")]
    [InlineData("In the yard, Fido, Rover and Spot chased the cat.", "Where did Spot chase the cat?", "Spot chased the cat in a yard.")]
    [InlineData("In the yard, Fido and Rover chased the cat.", "Did Rover chase the cat in the yard?", "Rover chased the cat in the yard.")]
    [InlineData("In the yard, the dog that chased the cat chased the cat.", "Who chased the cat?", "chased the cat")]
    [InlineData("This afternoon, Fido went to the yard.", "Where did Fido go?", "yard")]
    [InlineData("This afternoon, Fido and Rover chased the cat.", "Who chased the cat?", "Fido chased the cat.\nRover chased the cat.")]
    public void APlaceBeforeAList(string statement, string question, string expected) =>
        Assert.Contains(expected, Answer(statement, question).Replace("\r", ""));

    // "that" is definite before a noun ("that dog"), not as a relative pronoun; what it introduces may have no target.
    [Theory]
    [InlineData("Fido is a dog that barks.", "Does Fido bark?", "Fido barks.")]
    [InlineData("Rover is a big dog that barks.", "Is Rover big?", "Rover is big.")]
    [InlineData("Rover is a dog who can read.", "Can Rover read?", "Rover can read.")]
    [InlineData("Fido is a dog that is brown.", "Is Fido brown?", "Fido is brown.")]
    [InlineData("Fido is the dog that barks.", "Does Fido bark?", "Fido barks.")]
    public void AKindDescribedByAClause(string statement, string question, string expected) =>
        Assert.Contains(expected, Answer(statement, question));

    // A question about what is attached to an event: its auxiliary's tense and negation belong to the event.
    [Theory]
    [InlineData("Fido barks.", "Who barks?", "Fido barks")]
    [InlineData("Fido barks.", "Who can bark?", "Fido can bark")]
    [InlineData("Fido barked.", "Who barked?", "Fido barked")]
    [InlineData("Fido doesn't bark.", "Who barks?", "I don't know")]
    [InlineData("Fido hands the ball to the cat.", "What does Fido hand to the cat?", "Fido hands the ball to the cat")]
    [InlineData("Fido hands the ball to the cat.", "Who hands the ball to the cat?", "Fido hands the ball to the cat")]
    [InlineData("Fido hands the ball to the cat.", "Does Fido hand the ball to Rover?", "I don't know")]
    [InlineData("Fido handed the ball to the cat.", "Did Fido hand the ball to the cat?", "Fido handed the ball to the cat")]
    [InlineData("Fido handed the ball to the cat.", "What did Fido hand to the cat?", "Fido handed the ball to the cat")]
    [InlineData("Fido does not hand the ball to the cat.", "Does Fido hand the ball to the cat?", "No, Fido does not hand the ball to a cat")]
    [InlineData("Fido does not chase the cat.", "Does Fido chase the cat?", "No, Fido does not chase the cat")]
    [InlineData("Fido can not bark.", "Can Fido bark?", "No, Fido can not bark")]
    [InlineData("Fido can hand the ball to the cat.", "Can Fido hand the ball to the cat?", "Fido can hand the ball to the cat")]
    [InlineData("Fido does not hand the ball to the cat.", "Does Fido hand the ball to Rover?", "I don't know")]
    [InlineData("Fido chased the cat in the yard.", "Did Fido chase the cat in the yard?", "Fido chased the cat in the yard")]
    [InlineData("Fido ran happily.", "How did Fido run?", "Fido ran happily")]
    public void QuestionsAboutEvents(string statement, string question, string expected) =>
        Assert.Contains(expected, Answer(statement, question));

    // Step 3: gapped parts derived from every predicate, complement and adjunct; one open role filled.
    [Theory]
    [InlineData("Fido hands the ball to the cat.", "Who does Fido hand the ball to?", "cat")]
    [InlineData("The yard is where Fido is going.", "Where is Fido going?", "yard")]
    [InlineData("The cat, Fido chased.", "Did Fido chase the cat?", "Fido chased the cat")]
    [InlineData("What Fido chased was the cat.", "Did Fido chase the cat?", "Fido chased the cat")]
    [InlineData("Rover is chasing the cat.", "What is Rover chasing?", "Rover is chasing the cat")]
    public void Gaps(string statement, string question, string expected) =>
        Assert.Contains(expected, Answer(statement, question));

    [Fact]
    public void ARelativeOnACopulaPredicateIsRead() =>
        Assert.Equal("OK.", Answer("Rover is a dog.", "The dog that isn't Fido is green."));

    // Step 4: a report is a predicate, which the clause and the question frames take.
    [Theory]
    [InlineData("Rover said Fido is brown.", "Did Rover say Fido is brown?", "Rover said that Fido is brown")]
    [InlineData("Rover said that Fido is brown.", "Who said Fido is brown?", "Rover said that Fido is brown")]
    [InlineData("Fido and Spot said that Rover is green.", "Did Spot say that Rover is green?", "Spot said that Rover is green")]
    [InlineData("Rover knows the fact that Fido is brown.", "Is Fido brown?", "Fido is brown")]
    [InlineData("Fido is outside, Rover thinks.", "Does Rover think Fido is outside?", "Rover thinks that Fido is outside")]
    public void Reports(string statement, string question, string expected) =>
        Assert.Contains(expected, Answer(statement, question));

    // Step 5 and the rest read so far: passives, noun-phrase parts, more wh-questions, dislocation.
    [Theory]
    [InlineData("The cat was chased by Fido.", "Did Fido chase the cat?", "Fido chased the cat")]
    [InlineData("Both Fido and Rover are dogs.", "Is Rover a dog?", "Rover is a dog")]
    [InlineData("Every dog is an animal.", "Is a dog an animal?", "A dog is an animal")]
    [InlineData("Fido is in the yard.", "Which dog is in the yard?", "Fido is in the yard")]
    [InlineData("Fido ran happily.", "How did Fido run?", "Fido ran happily")]
    [InlineData("Fido, he is green.", "Is Fido green?", "Fido is green")]
    public void MoreParts(string statement, string question, string expected) =>
        Assert.Contains(expected, Answer(statement, question));

    [Theory]
    [InlineData("The cat was chased.")]
    [InlineData("All the dogs are green.")]
    [InlineData("One of the cats is black.")]
    [InlineData("Either Fido or Rover is green.")]
    [InlineData("Fido is big enough.")]
    [InlineData("The biggest dog is Fido.")]
    public void StatementsAreRead(string statement) => Assert.Equal("OK.", Answer(statement));
}
