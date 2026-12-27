using System.Linq;
using BrainSimulator.Modules;
using UKS.Agents;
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

    // Saved and opened again, what was thought is still only thought, the past is still past, and answers are said alike.
    [Fact]
    public void ASavedNetworkAnswersAlike()
    {
        var (store, module) = FreshInterpreter();
        foreach (string sentence in new[] { "Fido thinks Rover is hungry.", "Spot is in the yard.", "Spot is in the kitchen." }) Say(module, sentence);
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".xml");
        var loaded = new UKS();
        try
        {
            Assert.True(store.SaveXml(file));
            Assert.True(loaded.LoadXml(file));
        }
        finally { System.IO.File.Delete(file); }
        var reopened = new ModuleInterpret { theUKS = loaded };
        reopened.Initialize();
        foreach (var (question, answer) in new[]
        {
            ("Is Rover hungry?", "I don't know."), ("What does Fido think?", "Fido thinks that Rover is hungry."),
            ("Where was Spot?", "Spot was in a yard."), ("Where is Spot?", "Spot is in a kitchen."), ("Does a dog have a tail?", "A dog has a tail."),
        })
        {
            Say(reopened, question);
            Assert.Equal(answer, reopened.Answer);
        }
    }

    // A sentence read and deleted leaves only what it stated (counted as the UKS dialog counts).
    [Theory]
    [InlineData("Fido is a dog.", 1)]  // which template said it; Fido was a dog already
    [InlineData("Is Fido a dog?", 0)]
    public void ADeletedSentenceLeavesOnlyWhatItStated(string sentence, int links)
    {
        var (store, module) = FreshInterpreter();
        int before = store.LinkCount(), thoughts = store.ThoughtCount();
        Say(module, sentence);
        foreach (Thought read in store.Labeled("Sentence")!.Children.ToList()) read.Delete();
        Assert.Equal((links, 0), (store.LinkCount() - before, store.ThoughtCount() - thoughts));
    }

    // A network saved when reports were stored the other way round.
    [Fact]
    public void OldReportsAreTurnedAround()
    {
        var (store, _) = FreshInterpreter();
        foreach (string line in new[] { "[thoughtBy->is-a->LinkType]", "[knownBy->is-a->LinkType]", "[thinks->inverseOf->thoughtBy]", "[knows->inverseOf->knownBy]" })
            store.ProcessSingleLine(line);
        Thought fido = store.GetOrAddThought("fido")!, rover = store.GetOrAddThought("rover")!, spot = store.GetOrAddThought("spot")!;
        Link Hungry() => new(rover, store.GetOrAddThought("is.?"), store.GetOrAddThought("hungry"));
        store.AddStatement(Hungry(), "thoughtBy", fido);
        store.AddStatement(new Link(Hungry(), store.GetOrAddThought("thoughtBy.?"), spot), "thoughtBy", fido);
        store.AddStatement(store.AddStatement(rover, "is", "brown"), "knownBy.NOT", spot);
        new ModuleInterpret { theUKS = store }.Initialize();
        Assert.Equal(["[fido→thinks→[rover→is.?→hungry]]", "[fido→thinks→[spot→thinks.?→[rover→is.?→hungry]]]"],
            fido.LinksTo.Where(link => link.LinkType?.Label == "thinks").Select(link => AuditAgents.Text(link)));
        Assert.Contains("[spot→knows.NOT→[rover→is→brown]]", spot.LinksTo.Select(link => AuditAgents.Text(link)));
        Assert.Null(store.Labeled("thoughtBy"));
        Assert.Null(store.Labeled("knownBy.NOT"));
        Assert.Contains(rover.LinksTo, link => link.To?.Label == "brown");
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
}
