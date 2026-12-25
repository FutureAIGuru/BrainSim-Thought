using Xunit;
using UKS.Helpers;

namespace UKS.Tests;

public class UKSActionsTests
{
    [Fact]
    public void SetActionsReplaceOnlyExclusiveRelationships()
    {
        // English intent: setting another non-exclusive possession adds a fact;
        // setting an exclusive location replaces the previous location.
        var uks = new UKS();
        uks.CreateInitialStructure();
        Thought fido = uks.GetOrAddThought("Fido");
        Thought fur = uks.GetOrAddThought("fur");
        Thought tail = uks.GetOrAddThought("tail");
        Thought inside = uks.GetOrAddThought("inside");
        Thought outside = uks.GetOrAddThought("outside");
        Thought has = uks.GetOrAddThought("has", "LinkType");
        Thought location = uks.GetOrAddThought("location", "LinkType");
        location.AddProperty(uks.GetOrAddThought("isExclusive"));
        uks.GetOrAddThought("!", "LinkType");
        Thought setHas = uks.GetOrAddThought("!.has", "LinkType");
        Thought setLocation = uks.GetOrAddThought("!.location", "LinkType");
        Assert.Contains(location, setLocation.Parents);

        // Applying !.location must use inheritance, not its optional dotted
        // metadata link. Removing that metadata should not affect execution.
        setLocation.RemoveLinks("is");

        uks.ApplyTestOrSetAction(new Link(fido, setHas, fur));
        uks.ApplyTestOrSetAction(new Link(fido, setHas, tail));

        Assert.NotNull(uks.GetLink(fido, has, fur));
        Assert.NotNull(uks.GetLink(fido, has, tail));

        uks.ApplyTestOrSetAction(new Link(fido, setLocation, outside));
        uks.ApplyTestOrSetAction(new Link(fido, setLocation, inside));

        Assert.Null(uks.GetLink(fido, location, outside));
        Assert.NotNull(uks.GetLink(fido, location, inside));
    }

    [Fact]
    public void DottedSetActionPreservesTheCompleteRelationshipType()
    {
        // !.has.4 means to assert has.4, not to discard the numeric
        // specialization and assert the more general relationship "has".
        var uks = new UKS();
        uks.CreateInitialStructure();
        Thought dog = uks.GetOrAddThought("dog");
        Thought leg = uks.GetOrAddThought("leg");
        Thought setHasFour = uks.GetOrAddThought("!.has.4", "LinkType");

        List<Link> results = uks.ApplyTestOrSetAction(new Link(dog, setHasFour, leg)).ToList();
        Link result = Assert.Single(results);

        Assert.NotNull(result);
        Assert.Equal("has.4", result.LinkType.Label);
        Assert.NotNull(uks.GetLink(dog, uks.Labeled("has.4"), leg));
        Assert.Null(uks.GetLink(dog, uks.Labeled("has"), leg));
    }

    [Fact]
    public void IsATestActionMatchesTransitiveAncestors()
    {
        var uks = new UKS();
        uks.CreateInitialStructure();
        Thought rover = uks.GetOrAddThought("rover");
        Thought dog = uks.GetOrAddThought("dog");
        Thought mammal = uks.GetOrAddThought("mammal");
        Thought animal = uks.GetOrAddThought("animal");
        Thought plant = uks.GetOrAddThought("plant");
        uks.AddStatement(rover, "is-a", dog);
        uks.AddStatement(dog, "is-a", mammal);
        uks.AddStatement(mammal, "is-a", animal);
        Thought testIsA = uks.GetOrAddThought("is-a.?", "LinkType");

        Assert.Single(uks.ApplyTestOrSetAction(new Link(rover, testIsA, dog)));
        Assert.Single(uks.ApplyTestOrSetAction(new Link(rover, testIsA, mammal)));
        Assert.Single(uks.ApplyTestOrSetAction(new Link(rover, testIsA, animal)));
        Assert.Empty(uks.ApplyTestOrSetAction(new Link(rover, testIsA, rover)));
        Assert.Empty(uks.ApplyTestOrSetAction(new Link(rover, testIsA, plant)));
    }
}
