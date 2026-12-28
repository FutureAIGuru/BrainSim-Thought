using System.Collections.Generic;
using System.Linq;
using Xunit;

namespace UKS.Tests;

// Entailment between relationship types (UKS.Entailment.cs): no language, only the store.
public class UKSEntailmentTests
{
    private static UKS NewStore()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        store.AddStatement("eats", "is-a", "Action");
        store.AddStatement("fido", "is-a", "dog");
        return store;
    }

    private static System.Collections.Generic.IReadOnlyList<Link> Ask(UKS store, string from, string type, string to) =>
        store.ApplyTestOrSetAction(new Link(store.GetOrAddThought(from), store.GetOrAddThought(type + ".?"), store.GetOrAddThought(to)));

    private static string Said(Link link) => $"{link.From!.Label} {link.LinkType!.Label} {link.To!.Label}";

    [Fact]
    public void WhatHappensCanHappen()
    {
        var store = NewStore();
        store.AddStatement("fido", "eats", "dogfood");

        Link result = Assert.Single(Ask(store, "fido", "eats.can", "dogfood"));
        Assert.Equal("fido eats.can dogfood", Said(result));
        // Nothing is stored: the result is new, and its evidence is the stored link and the rule.
        Assert.Null(store.GetLink(store.Labeled("fido"), store.Labeled("eats.can"), store.Labeled("dogfood")));
        Assert.Equal(["fido eats dogfood", "?? entails ??.can"], store.GetEvidence(result).Select(Said));
    }

    // What a thing is follows up the is-a tree, with the chain as its evidence, and is not stored.
    [Fact]
    public void MembershipIsInherited()
    {
        var store = NewStore();
        store.AddStatement("dog", "is-a", "animal");

        Link result = Assert.Single(Ask(store, "fido", "is-a", "animal"));
        Assert.Equal(["fido is-a dog", "dog is-a animal"], store.GetEvidence(result).Select(Said));
        Assert.Null(store.GetLink(store.Labeled("fido"), store.Labeled("is-a"), store.Labeled("animal")));
        Assert.Empty(Ask(store, "animal", "is-a", "fido"));
    }

    // Having four is having; having none is not. A number asked for is that number.
    [Theory]
    [InlineData("has.4", "has", true)]
    [InlineData("has.4", "has.can", true)]
    [InlineData("has.4", "has.3", false)]
    [InlineData("has.4", "has.NOT", false)]
    [InlineData("has.0", "has", false)]
    [InlineData("has.0", "has.NOT", true)]
    [InlineData("has", "has.4", false)]
    public void ANumberEntailsTheRelationship(string known, string asked, bool follows)
    {
        var store = NewStore();
        store.AddStatement("fido", known, "leg");
        Assert.Equal(follows, Ask(store, "fido", asked, "leg").Count > 0);
    }

    [Fact]
    public void AWildcardQueryFindsWhatAKnownLinkEntails()
    {
        var store = NewStore();
        store.AddStatement("fido", "eats", "dogfood");

        Assert.Equal(["fido eats.can dogfood"], Ask(store, "fido", "eats.can", "??").Select(Said));
        // "What can Fido do?": a type's ancestor in the place asked.
        Assert.Equal(["fido eats.can dogfood"], Ask(store, "fido", "Action.can", "??").Select(Said));
        // "Who can eat dogfood?"
        Assert.Equal(["fido eats.can dogfood"], Ask(store, "??", "eats.can", "dogfood").Select(Said));
    }

    [Fact]
    public void OnlyTheTypeKnownFindsEveryLinkOfIt()
    {
        var store = NewStore();
        store.AddStatement("barks", "is-a", "Action");
        store.AddStatement("fido", "barks", (Thought?)null);
        store.AddStatement("rover", "eats", "dogfood");
        static string Fact(Link link) => $"{link.From!.Label} {link.LinkType!.Label} {link.To?.Label}".Trim();
        List<string> Who(string type) =>
            store.ApplyTestOrSetAction(new Link(store.Labeled("??"), store.GetOrAddThought(type + ".?"), null)).Select(Fact).ToList();

        Assert.Equal(["fido barks"], Who("barks"));
        Assert.Equal(["fido barks.can"], Who("barks.can"));
        Assert.Equal(["rover eats dogfood"], Who("eats"));
        // Class memberships are not listed.
        Assert.Empty(Who("is-a"));
    }

    [Theory]
    [InlineData("eats.ongoing")]   // what is happening happens, so it can
    [InlineData("was.eats")]       // what happened can happen
    [InlineData("was.eats.ongoing")]
    public void EntailmentsChain(string stored)
    {
        var store = NewStore();
        store.AddStatement("fido", stored, "dogfood");

        Assert.Single(Ask(store, "fido", "eats.can", "dogfood"));
    }

    [Fact]
    public void AnInheritedLinkEntailsToo()
    {
        var store = NewStore();
        store.AddStatement("dog", "eats", "dogfood");

        Link result = Assert.Single(Ask(store, "fido", "eats.can", "dogfood"));
        Assert.Equal(["fido is-a dog", "dog eats dogfood", "?? entails ??.can"], store.GetEvidence(result).Select(Said));
    }

    [Fact]
    public void WhatCantHappenDoesnt()
    {
        var store = NewStore();
        store.AddStatement("fido", "eats.can.NOT", "dogfood");

        Assert.Single(Ask(store, "fido", "eats.NOT", "dogfood"));
        Assert.Empty(Ask(store, "fido", "eats.can", "dogfood"));
    }

    [Fact]
    public void NothingIsEntailedWithoutARule()
    {
        var store = NewStore();
        store.AddStatement("fido", "eats", "dogfood");
        store.AddStatement("fido", "eats.NOT", "grass");

        // What happens need not be what should, and not eating isn't being unable to eat.
        Assert.Empty(Ask(store, "fido", "eats.should", "dogfood"));
        Assert.Empty(Ask(store, "fido", "eats.can", "grass"));
        // The type asked, found, is the answer: nothing more is added.
        Assert.Equal(["fido eats dogfood"], Ask(store, "fido", "eats", "dogfood").Select(Said));
    }
}
