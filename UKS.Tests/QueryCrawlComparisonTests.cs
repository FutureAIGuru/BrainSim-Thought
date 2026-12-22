using System.Diagnostics;
using BrainSimulator.Modules;
using UKS;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Compares the crawl (UKS.Query.Crawl.cs, GetAttributes) with the previous query kept in UKS.Query.cs
/// (GetAttributesOld) on the same stores, Thought by Thought, and lists every difference. A temporary test:
/// it goes with the old query once the crawl is settled.
/// </summary>
public class QueryCrawlComparisonTests
{
    private readonly ITestOutputHelper output;
    public QueryCrawlComparisonTests(ITestOutputHelper output) => this.output = output;

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "BrainSim Thought.sln"))) return directory.FullName;
        throw new DirectoryNotFoundException("BrainSim Thought.sln not found above " + AppContext.BaseDirectory);
    }

    private static string Text(Link link) => $"{link} ({link.Weight:0.##})";

    // Every Thought's results by both queries; the differences, and the time each took.
    private int Compare(UKS store, string name)
    {
        List<Thought> thoughts;
        lock (store.AtomicThoughts) thoughts = store.AtomicThoughts.Where(t => t is not Link && t.LinksTo.Count > 0).ToList();
        var oldTime = new Stopwatch();
        var newTime = new Stopwatch();
        int differences = 0, results = 0;
        foreach (Thought thought in thoughts)
        {
            oldTime.Start();
            var before = store.GetAttributesOld(thought).Select(Text).ToList();
            oldTime.Stop();
            newTime.Start();
            var after = store.GetAttributes(thought).Select(Text).ToList();
            newTime.Stop();
            results += after.Count;
            var lost = before.Except(after).ToList();
            var gained = after.Except(before).ToList();
            if (lost.Count == 0 && gained.Count == 0) continue;
            differences++;
            if (differences > 60) continue;
            output.WriteLine($"{thought.Label}:");
            foreach (string l in lost) output.WriteLine($"   - {l}");
            foreach (string g in gained) output.WriteLine($"   + {g}");
        }
        output.WriteLine($"== {name}: {thoughts.Count} Thoughts, {results} results, {differences} differ; " +
            $"old {oldTime.ElapsedMilliseconds} ms, crawl {newTime.ElapsedMilliseconds} ms\n");
        return differences;
    }

    private static UKS Facts(params string[] lines)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        foreach (string line in lines) store.ProcessSingleLine(line);
        return store;
    }

    [Fact]
    public void HandMadeStores()
    {
        Compare(Facts(
            "[animal->has->fur]", "[dog->is-a->animal]", "[fido->is-a->dog]", "[dog->has.4->leg]",
            "[bird->is-a->animal]", "[bird->has->feather]", "[penguin->is-a->bird]", "[bird->can->fly]",
            "[penguin->can.not->fly]", "[tweety->is-a->penguin]"), "inheritance and exceptions");
        Compare(Facts(
            "[color->hasProperty->isExclusive]", "[brown->is-a->color]", "[black->is-a->color]",
            "[dog->is->brown]", "[fido->is-a->dog]", "[fido->is->black]", "[rover->is-a->dog]"), "exclusive attributes");
        Compare(Facts(
            "[mary->has.2->hand]", "[hand->has.5->finger]", "[finger->has->nail]", "[hand->is->pink]"), "counted chains");
        Compare(Facts(
            "[more->hasProperty->isTransitive]", "[spot->big.more->rover]", "[rover->big.more->fido]",
            "[fido->big.more->max]"), "transitive chain");
    }

    [Fact]
    public void SomeAnswers()
    {
        var store = Facts(
            "[animal->has->fur]", "[dog->is-a->animal]", "[fido->is-a->dog]", "[dog->has.4->leg]",
            "[bird->is-a->animal]", "[bird->can->fly]", "[penguin->is-a->bird]",
            "[penguin->can.not->fly]", "[tweety->is-a->penguin]",
            "[mary->has.2->hand]", "[hand->has.5->finger]", "[hand->is->pink]",
            "[more->hasProperty->isTransitive]", "[spot->big.more->rover]", "[rover->big.more->fido]");
        foreach (string label in new[] { "tweety", "fido", "mary", "spot" })
        {
            output.WriteLine($"{label}: old " + string.Join(", ", store.GetAttributesOld(label).Select(Text)));
            output.WriteLine($"{label}: new " + string.Join(", ", store.GetAttributes(label).Select(Text)));
            foreach (Link result in store.GetAttributes(label))
                output.WriteLine($"     evidence for {result}: " + string.Join(" ", store.GetEvidence(result)));
        }
    }

    [Fact]
    public void AnInterpreterStore()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        foreach (string sentence in new[] { "Fido is a dog.", "Rover is a dog.", "Fido is in the yard.", "Fido is black.",
            "Dogs have four legs.", "Fido is cold if Fido is outside.", "Spot is bigger than Rover." })
            module.NewInput(sentence, rememberUnknownWords: true);
        Compare(store, "interpreter (BasicWords, templates, a few facts)");
    }

    [Theory]
    [InlineData("Demo1.xml")]
    [InlineData("NatureAnimals.xml")]
    [InlineData("DemoInterpret.xml")]
    public void ASavedNetwork(string file)
    {
        var store = new UKS();
        Assert.True(store.LoadXml(Path.Combine(RepositoryRoot(), "BrainSimulator", "UKSContent", file)));
        Compare(store, file);
    }
}
