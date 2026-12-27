using System.Text.RegularExpressions;
using BrainSimulator.Modules;
using Xunit;
using UKS.Helpers;

namespace UKS.Tests;

/// <summary>
/// The trial sentences in BrainSimulator/UKSContent/InterpretTrials.txt, run headlessly through
/// ModuleInterpret.Input() exactly as the dialog does (rememberUnknownWords: true). Each case starts
/// from a fresh UKS, as the trial file instructs. Expected relationships use the file's own notation.
/// </summary>
public class ModuleInterpretTrialTests
{
    private static (UKS store, ModuleInterpret module) FreshInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    /// <summary>Finds the stored relationship written as [from->type->to] in the trial file.</summary>
    private static Link Find(UKS store, string expected)
    {
        // An event as the source: [[fido->plays->fetch]->located->outside]
        if (expected.StartsWith("[["))
        {
            int close = expected.IndexOf(']');
            Link inner = Find(store, expected[1..(close + 1)]);
            string[] outer = expected[(close + 3)..^1].Split("->");
            Thought placeType = store.Labeled(outer[0]), place = store.Labeled(outer[1]);
            return inner is null || placeType is null || place is null ? null : store.GetLink(inner, placeType, place);
        }
        string[] parts = expected.Trim('[', ']').Split("->");
        Assert.Equal(3, parts.Length);
        Thought from = store.Labeled(parts[0]), type = store.Labeled(parts[1]), to = store.Labeled(parts[2]);
        return from is null || type is null || to is null ? null : store.GetLink(from, type, to);
    }

    [Fact]
    // Only the question's record stays (SentenceMemory.cs): the sentence, its sequences and its readings.
    public void AQuestionLeavesTheUKSUnchanged()
    {
        var (store, module) = FreshInterpreter();
        var before = store.Labels.Select(entry => entry.Value).ToHashSet();
        int fidoLinks = store.Labeled("fido").LinksTo.Count;

        module.Input("Where is Fido?", rememberUnknownWords: true);
        module.Input("Is Fido brown?", rememberUnknownWords: true);

        Assert.Equal("Fido is brown.", module.Answer);
        Assert.Equal(fidoLinks, store.Labeled("fido").LinksTo.Count);
        var added = store.Labels.Select(entry => entry.Value).Where(thought => !before.Contains(thought)).ToList();
        Assert.All(added, thought => Assert.True(thought is SeqElement || thought is Link ||
            thought.HasAncestor("Sentence") || thought.HasAncestor("templateMatches") || thought.HasAncestor("readingOutcome") ||
            thought.HasAncestor("readingLink") || thought.HasAncestor("LinkType"), thought.Label));
    }

    [Fact]
    public void AnswerExplainsUnknownWordsWhenTheyAreNotRemembered()
    {
        var (_, module) = FreshInterpreter();

        module.Input("Fido is zorbly.");

        Assert.Equal("Unknown words: zorbly.", module.Answer);
    }
}
