using System.Collections.Generic;
using System.Linq;
using UKS.Agents;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

// Compound relationships and history (UKS.Compound.cs, COMPOUND.md): no language, only the store.
public class UKSCompoundTests
{
    private readonly UKS store = new();

    public UKSCompoundTests()
    {
        store.CreateInitialStructure();
        foreach (var (thing, kind) in new[]
        {
            ("dog", "Object"), ("fido", "dog"), ("rover", "dog"), ("spot", "dog"), ("cat0", "Object"), ("ball", "Object"), ("leg", "Object"),
            ("condition", "Abstract"), ("hungry", "condition"), ("color", "Abstract"), ("brown", "color"),
            ("location", "Object"), ("yard", "location"), ("house", "location"),
            ("is", "LinkType"), ("located", "LinkType"), ("thinks", "LinkType"), ("thoughtBy", "LinkType"), ("chases", "Action"),
        }) store.AddStatement(thing, "is-a", kind);
        T("location").AddProperty("isExclusive");
        T("location").AddProperty(store.GetOrAddThought("recordsHistory", "Property")!);
    }

    private Thought T(string label) => store.GetOrAddThought(label)!;
    private Link L(Thought from, string type, Thought to) => new(from, T(type), to);
    private Link L(string from, string type, string to) => L(T(from), type, T(to));
    private List<string> Ask(Thought from, string type, Thought to) => Said(store.ApplyTestOrSetAction(new Link(from, T(type + ".?"), to)));
    private static List<string> Said(IEnumerable<Link> links) => links.Select(link => AuditAgents.Text(link)).ToList();

    private void FidoAndSpotThinkRoverIsHungry()
    {
        store.AddStatement(T("fido"), "thinks", L("rover", "is", "hungry"));
        store.AddStatement(T("spot"), "thinks", L("rover", "is", "hungry"));
    }

    [Fact]
    public void WhatIsThoughtIsNotSo()
    {
        FidoAndSpotThinkRoverIsHungry();
        Assert.Empty(store.GetAttributes("rover"));
        Assert.Empty(Ask(T("rover"), "is", T("hungry")));
        Assert.Empty(Ask(T("??"), "is", T("hungry")));
    }

    [Fact]
    public void ACompoundTargetIsFoundByItsParts()
    {
        FidoAndSpotThinkRoverIsHungry();
        string[] both = ["[fido→thinks→[rover→is→hungry]]", "[spot→thinks→[rover→is→hungry]]"];
        Assert.Equal(both[..1], Ask(T("fido"), "thinks", L("rover", "is", "hungry")));
        Assert.Empty(Ask(T("fido"), "thinks", L("rover", "is", "brown")));
        Assert.Equal(both, Ask(T("??"), "thinks", L("rover", "is", "hungry")));
        Assert.Equal(both, Said(store.FindLinks(new Link(store) { LinkType = T("thinks"), To = L("rover", "is", "hungry") })));
        Assert.Equal(both[..1], Ask(T("fido"), "thinks", T("??")));
        // "Who does Fido think is hungry?", "What color does Fido think Rover is?"
        Assert.Equal(both[..1], Ask(T("fido"), "thinks", L("??", "is", "hungry")));
        Assert.Equal(both[..1], Ask(T("fido"), "thinks", L("rover", "is", "??")));
        Assert.Empty(Ask(T("fido"), "thinks", L("rover", "is", "??.color")));
    }

    [Fact]
    public void ACompoundSourceIsFoundByItsParts()
    {
        store.AddStatement(store.AddStatement("fido", "chases", "cat0"), "located", "yard");
        store.AddStatement(store.AddStatement("fido", "chases", "ball"), "located", "house");
        store.AddStatement(store.AddStatement("rover", "chases", "cat0"), "located", "house");
        Assert.Equal(["[[fido→chases→cat0]→located→yard]"], Ask(L("fido", "chases", "cat0"), "located", T("??")));
        Assert.Equal(["[[fido→chases→cat0]→located→yard]"], Ask(L("fido", "chases", "??"), "located", T("yard")));
        Assert.Equal(["[[rover→chases→cat0]→located→house]"], Ask(L("??", "chases", "cat0"), "located", T("house")));
        Assert.Empty(Ask(L("rover", "chases", "cat0"), "located", T("yard")));
    }

    // As the interpreter stores a belief: held possible, in the source's place.
    [Fact]
    public void WhatIsHeldPossibleIsFoundByWhatItSays()
    {
        store.AddStatement(L("rover", "is.?", "hungry"), "thoughtBy", "fido");
        T("thinks").AddLink("inverseOf", T("thoughtBy"));
        string[] belief = ["[[rover→is.?→hungry]→thoughtBy→fido]"];
        Assert.Equal(belief, Ask(L("rover", "is", "hungry"), "thoughtBy", T("??")));
        // The other way round from how it is stored.
        Assert.Equal(belief, Ask(T("fido"), "thinks", T("??")));
        Assert.Equal(belief, Ask(T("fido"), "thinks", L("rover", "is", "hungry")));
        Assert.Empty(Ask(T("spot"), "thinks", T("??")));
    }

    [Fact]
    public void WhatMentionsAThoughtIsKeptApartFromItsLinks()
    {
        FidoAndSpotThinkRoverIsHungry();
        Assert.Empty(T("rover").LinksFrom);
        Assert.Equal(["[fido→thinks→[rover→is→hungry]]", "[spot→thinks→[rover→is→hungry]]"], Said(T("rover").MentionedIn));
        Assert.Equal(2, T("hungry").MentionedIn.Count);
        T("fido").RemoveLink("thinks", store.GetLink("fido", "thinks", L("rover", "is", "hungry"))!.To!);
        Assert.Equal(["[spot→thinks→[rover→is→hungry]]"], Said(T("rover").MentionedIn));
        // An event that is stated is on its own source and target, so it is no mention.
        store.AddStatement(store.AddStatement("rover", "chases", "cat0"), "located", "yard");
        Assert.Empty(T("cat0").MentionedIn);
    }

    [Fact]
    public void WhatWasSaidOfADeletedThoughtGoesWithIt()
    {
        int before = store.LinkCount();
        T("cat1");
        int withCat = store.LinkCount();
        store.AddStatement(T("fido"), "thinks", L("cat1", "is", "hungry"));
        T("cat1").Delete();
        Assert.Empty(store.GetAttributes("fido"));
        Assert.DoesNotContain(store.AuditContent(), finding => finding.Problem == "refers to a deleted Thought");
        Assert.Empty(T("hungry").MentionedIn);
        Assert.Equal(before, store.LinkCount());
        Assert.True(withCat > before);
    }

    // The link inside is counted while something holds it, and no longer.
    [Fact]
    public void RemovingACompoundLeavesNothing()
    {
        int before = store.LinkCount();
        Link belief = store.AddStatement(T("fido"), "thinks", L("rover", "is", "hungry"))!;
        Assert.Equal(before + 2, store.LinkCount());
        T("fido").RemoveLink(belief);
        Assert.Equal(before, store.LinkCount());
    }

    [Fact]
    public void ADeletionIsUndoneWithItsMentions()
    {
        FidoAndSpotThinkRoverIsHungry();
        store.ChangeUndoably("delete", () => T("rover").Delete());
        Assert.Empty(store.GetAttributes("fido"));
        store.UndoLast();
        Assert.Equal(["[fido→thinks→[rover→is→hungry]]"], Said(store.GetAttributes("fido")));
        Assert.Equal(2, T("rover").MentionedIn.Count);
    }

    // A belief as the interpreter stores it: one possibility, on Rover, whoever holds it.
    [Fact]
    public void AHeldPossibilityIsOneThought()
    {
        int before = store.LinkCount();
        Link hungry = (Link)store.ProcessSingleLine("[fido->thinks->[rover->is.?->hungry]]")! is Link { To: Link held } ? held : null!;
        store.ProcessSingleLine("[spot->thinks->[rover->is.?->hungry]]");
        Assert.Same(hungry, Assert.Single(T("rover").LinksTo, link => link.To == T("hungry")));
        Assert.Same(hungry, T("spot").HasLink("thinks")!.To);
        Assert.True(hungry.IsHeldPossible());
        Assert.Empty(store.GetAttributes("rover"));
        Assert.Empty(Ask(T("??"), "is", T("hungry")));
        Assert.Equal(2, Ask(T("??"), "thinks", L("rover", "is", "hungry")).Count);
        store.ChangeUndoably("forget", () => { T("fido").RemoveLink(T("fido").HasLink("thinks")!); T("spot").RemoveLink(T("spot").HasLink("thinks")!); });
        Assert.Empty(T("rover").LinksTo.Where(link => link.To == T("hungry")));
        store.UndoLast();
        Assert.Same(T("fido").HasLink("thinks")!.To, T("spot").HasLink("thinks")!.To);
        Assert.Equal(["[fido→thinks→[rover→is.?→hungry]]", "[spot→thinks→[rover→is.?→hungry]]"], Ask(T("??"), "thinks", L("rover", "is", "hungry")).Order());
        // Merged into another, Rover takes what is thought of it along.
        store.AddStatement("rex", "is-a", "dog");
        store.Merge(T("rover"), T("rex"));
        Assert.Equal(["[fido→thinks→[rex→is.?→hungry]]", "[spot→thinks→[rex→is.?→hungry]]"], Ask(T("??"), "thinks", L("rex", "is", "hungry")).Order());
        T("rex").Delete();
        Assert.Empty(store.GetAttributes("fido"));
        Assert.Empty(store.GetAttributes("spot"));
    }

    [Fact]
    public void MergingCarriesWhatMentionsTheThought()
    {
        store.AddStatement("dog1", "is-a", "dog");
        store.AddStatement(T("fido"), "thinks", L("dog1", "is", "hungry"));
        store.Merge(T("dog1"), T("rover"));
        Assert.Equal(["[fido→thinks→[rover→is→hungry]]"], Said(store.GetAttributes("fido")));
        Assert.Single(T("rover").MentionedIn);
    }

    [Fact]
    public void HistoryIsAskedLikeAnythingElse()
    {
        foreach (string place in new[] { "yard", "house", "yard", "cat0" }) store.AddStatementRecordingHistory("spot", "located", place);
        store.AddStatementRecordingHistory("rover", "located", "house");
        store.AddStatementRecordingHistory("rover", "located", "yard");
        Assert.Equal(["[spot→was.located→house]", "[spot→was.located→yard]"], Ask(T("spot"), "was.located", T("??")));
        Assert.Equal(["[spot→was.located→house]"], Ask(T("spot"), "was.located", T("house")));
        Assert.Equal(["[rover→was.located→house]", "[spot→was.located→house]"], Ask(T("??"), "was.located", T("house")).Order());
        // What was so doesn't answer what is.
        Assert.Equal(["[rover→located→yard]"], Ask(T("rover"), "located", T("??")));
        Assert.Empty(Ask(T("rover"), "located", T("house")));
    }

    [Fact]
    public void AModalityAnswersOnlyAQuestionAskingIt()
    {
        store.AddStatement("should", "is-a", store.GetOrAddThought("modality", "LinkType"));
        store.AddStatement("fido", "located.should", "yard");
        Assert.Empty(Ask(T("fido"), "located", T("??")));
        Assert.Equal(["[fido→located.should→yard]"], Ask(T("fido"), "located.should", T("??")));
    }

    [Fact]
    public void TheInnermostPlaceAnswersWhere()
    {
        T("located").AddProperty("isTransitive");
        store.AddStatement("house", "located", "yard");
        store.AddStatement("fido", "located", "house");
        Assert.Equal(["[fido→located→house]"], Ask(T("fido"), "located", T("??")));
        Assert.Equal(["[fido→located→yard]"], Ask(T("fido"), "located", T("yard")));
    }

    // "A dog has legs" says nothing new once a dog has 4 legs; having 3 is another matter.
    [Fact]
    public void AVaguerStatementDisplacesNothing()
    {
        store.AddStatement("dog", "has.4", "leg");
        store.AddStatement("dog", "has", "leg");
        store.AddStatement("fido", "has", "leg");
        Assert.Equal(["[dog→has.4→leg]"], Said(store.GetAttributes("dog")));
        Assert.Equal(["[fido→has.4→leg]"], Said(store.GetAttributes("fido")));
        store.AddStatement("rover", "has.3", "leg");
        Assert.Equal(["[rover→has.3→leg]"], Said(store.GetAttributes("rover")));
        // Said first, the vaguer one gives way to the number.
        store.AddStatement("cat0", "has", "ball");
        store.AddStatement("cat0", "has.2", "ball");
        Assert.Contains("[cat0→has.2→ball]", Said(store.GetAttributes("cat0")));
    }

    [Fact]
    public void MentionsSurviveSavingAndLoading()
    {
        FidoAndSpotThinkRoverIsHungry();
        store.AddStatement(L("cat0", "is.?", "hungry"), "thoughtBy", "fido");
        store.AddStatementRecordingHistory("spot", "located", "yard");
        store.AddStatementRecordingHistory("spot", "located", "house");
        string file = System.IO.Path.Combine(System.IO.Path.GetTempPath(), System.Guid.NewGuid() + ".xml");
        try
        {
            Assert.True(store.SaveXml(file));
            var loaded = new UKS();
            Assert.True(loaded.LoadXml(file));
            // What was only thought is still only thought.
            Assert.Empty(loaded.GetAttributes("rover"));
            Assert.Empty(loaded.GetAttributes("cat0"));
            Assert.Equal(2, loaded.Labeled("rover")!.MentionedIn.Count);
            Assert.Equal(["[[cat0→is.?→hungry]→thoughtBy→fido]"], Said(loaded.Labeled("cat0")!.MentionedIn));
            Assert.Equal(["[spot→was.located→yard]"], Said(loaded.GetHistory("spot", "was.located", default)));
            Assert.Equal(["[spot→was.located→yard]"], Said(loaded.GetHistory(default, "was.located", "yard")));
            loaded.Labeled("rover")!.Delete();
            Assert.Equal([], Said(loaded.GetAttributes("fido")));
        }
        finally { System.IO.File.Delete(file); }
    }
}
