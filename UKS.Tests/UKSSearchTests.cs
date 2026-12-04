using Xunit;

namespace UKS.Tests;

/// <summary>
/// SearchByAttributes, on the facts of UKSWeb Lab 2: a class ranks above what inherits from it, and
/// an exception (has.NOT fur, can.NOT bark, has.3 leg) keeps a candidate out of the results.
/// </summary>
public class UKSSearchTests
{
    private static readonly string[] Lab2Facts =
    {
        "[animal->is-a->Object]", "[dog->is-a->animal]", "[cat->is-a->animal]", "[bird->is-a->animal]",
        "[Fido->is-a->dog]", "[Tripper->is-a->dog]", "[Felix->is-a->cat]", "[Tweety->is-a->bird]",
        "[robot-dog->is-a->dog]",
        "[animal->needs->food]", "[dog->has->fur]", "[dog->has.4->leg]", "[dog->can->bark]",
        "[cat->has->fur]", "[cat->has.4->leg]", "[cat->can->meow]", "[bird->has->wing]", "[bird->has.2->leg]",
        "[Fido->is->brown]", "[Felix->is->black]",
        // The exceptions.
        "[robot-dog->needs.NOT->food]", "[robot-dog->has.NOT->fur]",
        "[Tripper->can.NOT->bark]", "[Tripper->has.3->leg]",
    };

    private static UKS Lab2Store(params string[] extraFacts)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        foreach (string fact in Lab2Facts.Concat(extraFacts)) store.ProcessSingleLine(fact);
        return store;
    }

    // Searches as UKSWeb and the desktop query dialog do: a wildcard pattern, query links weighted 0.9.
    // Returns the candidates with a positive confidence, as the callers list them.
    private static List<(string label, float conf)> Search(UKS store, string root, params (string type, string target)[] attributes)
    {
        var pattern = new Thought(store);
        pattern.AddProperty("isWildcard");
        try
        {
            foreach (var (type, target) in attributes)
                pattern.AddLink(store.Labeled(type)!, store.Labeled(target)!)!.Weight = .9f;
            return store.SearchByAttributes(pattern, root)
                .Where(item => item.conf > 0).Select(item => (item.t.Label, item.conf)).ToList();
        }
        finally { pattern.Delete(); }
    }

    private static float Conf(List<(string label, float conf)> results, string label) =>
        results.Single(item => item.label == label).conf;

    [Fact]
    public void ClassRanksAboveWhatInheritsFromIt()
    {
        var results = Search(Lab2Store(), "animal", ("has", "fur"));
        Assert.Equal(0.9f, Conf(results, "dog"), 3);
        Assert.Equal(0.9f, Conf(results, "cat"), 3);
        Assert.Equal(0.81f, Conf(results, "Fido"), 3);
        Assert.Equal(0.81f, Conf(results, "Felix"), 3);
        Assert.True(results.FindIndex(item => item.label == "dog") < results.FindIndex(item => item.label == "Fido"));
    }

    [Fact]
    public void EachHopDecays()
    {
        var results = Search(Lab2Store(), "animal", ("needs", "food"));
        Assert.Equal(0.9f, Conf(results, "animal"), 3);
        Assert.Equal(0.81f, Conf(results, "dog"), 3);
        Assert.Equal(0.729f, Conf(results, "Fido"), 3);
    }

    [Theory]
    [InlineData("has", "fur", "robot-dog")]
    [InlineData("needs", "food", "robot-dog")]
    [InlineData("can", "bark", "Tripper")]
    public void NegatedExceptionIsNotACandidate(string type, string target, string exception)
    {
        var results = Search(Lab2Store(), "animal", (type, target));
        Assert.DoesNotContain(results, item => item.label == exception);
        Assert.Contains(results, item => item.label == "Fido");
    }

    [Fact]
    public void NegatedExceptionIsNotCountedAsAMatch()
    {
        // has.NOT is under has; the exception must not raise robot-dog's score before it is penalized.
        var store = Lab2Store();
        var pattern = new Thought(store);
        pattern.AddProperty("isWildcard");
        pattern.AddLink(store.Labeled("has")!, store.Labeled("fur")!)!.Weight = .9f;
        var all = store.SearchByAttributes(pattern, "animal");
        pattern.Delete();
        Assert.True(all.Single(item => item.t.Label == "robot-dog").conf < 0);
    }

    [Fact]
    public void DifferentCountIsNotACandidate()
    {
        var results = Search(Lab2Store(), "animal", ("has.4", "leg"));
        Assert.DoesNotContain(results, item => item.label == "Tripper");
        Assert.Contains(results, item => item.label == "Fido");
        Assert.DoesNotContain(results, item => item.label == "Tweety"); // has.2 leg doesn't match has.4
    }

    [Fact]
    public void ExceptionPassesToDescendants()
    {
        var results = Search(Lab2Store("[TripperJr->is-a->Tripper]"), "animal", ("can", "bark"));
        Assert.DoesNotContain(results, item => item.label == "Tripper");
        Assert.DoesNotContain(results, item => item.label == "TripperJr");
    }

    [Fact]
    public void ConflictOnOneAttributeKeepsTheOthers()
    {
        var results = Search(Lab2Store(), "animal", ("has", "fur"), ("has.4", "leg"));
        Assert.Contains(results, item => item.label == "Tripper");
        Assert.True(Conf(results, "Tripper") < Conf(results, "Fido"));
    }

    [Fact]
    public void MoreMatchedAttributesRankHigher()
    {
        var results = Search(Lab2Store(), "animal", ("has", "fur"), ("is", "brown"));
        Assert.Equal("Fido", results[0].label);
        Assert.True(Conf(results, "Fido") > Conf(results, "Felix"));
    }

    [Fact]
    public void OnlyDescendantsOfTheRootAreCandidates()
    {
        var results = Search(Lab2Store(), "dog", ("has", "fur"));
        Assert.Contains(results, item => item.label == "Fido");
        Assert.DoesNotContain(results, item => item.label == "cat");
        Assert.DoesNotContain(results, item => item.label == "Felix");
    }

    [Fact]
    public void EmptyPatternOrUnknownRootFindsNothing()
    {
        var store = Lab2Store();
        Assert.Empty(Search(store, "animal"));
        Assert.Empty(Search(store, "no-such-root", ("has", "fur")));
    }

    [Fact]
    public void WildcardSourceConflictsOnCount_UnrelatedSourcesStillDoNot()
    {
        var store = Lab2Store();
        var tripperLegs = store.Labeled("Tripper")!.LinksTo.Single(link => link.To == store.Labeled("leg"));
        var pattern = new Thought(store);
        pattern.AddProperty("isWildcard");
        var anyFourLegs = pattern.AddLink(store.Labeled("has.4")!, store.Labeled("leg")!)!;
        Assert.True(store.LinksAreExclusive(anyFourLegs, tripperLegs));
        pattern.Delete();

        // An ordinary, unrelated source: a table with four legs says nothing about Tripper.
        store.ProcessSingleLine("[table->has.4->leg]");
        var tableLegs = store.Labeled("table")!.LinksTo.Single(link => link.To == store.Labeled("leg"));
        Assert.False(store.LinksAreExclusive(tableLegs, tripperLegs));
    }
}
