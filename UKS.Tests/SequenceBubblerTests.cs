using System;
using System.Collections.Generic;
using System.Linq;
using BrainSimulator.Modules;
using UKS.Agents;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// The sequence bubbler: examples of a relationship between spelled words (w:dog hasPlural w:dogs) become a
/// template on their class. Each row is a list of examples and what is wanted of the words after "?".
/// </summary>
public class SequenceBubblerTests
{
    [Theory]
    // examples                               the template wanted (from / to)   word > form wanted ("-": none)
    [InlineData("dog dogs", "", "wug > -")]                                                          // one shows nothing
    [InlineData("dog dogs, cat cats", "??stem / ??stem s", "wug > wugs")]
    [InlineData("dog dogs, cat cats, tree trees, house houses, sister sisters", "??stem / ??stem s", "horse > horses")]
    [InlineData("dog dogs, cat cats, boy boys, mouse mice", "??stem / ??stem s", "wug > wugs")]      // an exception
    [InlineData("dog dogs, mouse mice", "", "wug > -")]                                              // no two alike
    [InlineData("dog dogs, cat cats, mouse mice, foot feet", "", "wug > -")]                         // 50%
    [InlineData("pony ponies, city cities", "??stem y / ??stem i e s", "lady > ladies, dog > -")]
    [InlineData("tie untie, do undo", "??stem / u n ??stem", "wrap > unwrap")]                       // in front
    [InlineData("ring rang, sing sang", "??stem i ??stem' / ??stem a ??stem'", "drink > drank")]     // in the middle
    [InlineData("go went, be was, dog dogs, cat cats, boy boys", "??stem / ??stem s", "wug > wugs")] // go, went share nothing
    public void ExamplesBecomeATemplate(string examples, string template, string uses)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        Thought kind = store.GetOrAddThought("kind", "Object");
        Thought relationship = store.GetOrAddThought("changesTo", "LinkType");
        foreach (string example in examples.Split(", "))
        {
            string[] pair = example.Split(' ');
            Thought from = Spelled(pair[0], kind), to = Spelled(pair[1], store.GetOrAddThought("form", "Object"));
            from.AddLink(relationship, to);
        }

        store.BubbleSharedSequences(kind);
        store.BubbleSharedSequences(kind); // again changes nothing

        Link found = store.GetBubbledSequence(relationship, kind);
        Assert.Equal(template, found is null ? "" : $"{Pattern(found.From)} / {Pattern(found.To)}");
        foreach (string use in uses.Split(", "))
        {
            string[] pair = use.Split(" > ");
            Assert.Equal(pair[1], Apply(pair[0], false));
            if (pair[1] != "-") Assert.Equal(pair[0], Apply(pair[1], true));
        }

        Thought Spelled(string word, Thought parent)
        {
            Thought made = store.GetOrAddThought("w:" + word, parent);
            store.AddSequenceAndLink(made, "spelled", Letters(word));
            return made;
        }
        List<Thought> Letters(string word) => word.Select(store.GetOrAddCharacter).ToList();
        string Pattern(Thought end) => string.Join(" ", store.FlattenSequence(store.GetSequenceLinks(end).Single().To)
            .Select(value => value.Label.StartsWith("c:") ? value.Label[2..].ToLower() : value.Label));
        string Apply(string word, bool backward) =>
            store.ApplyBubbledSequence(relationship, kind, Letters(word), backward) is IReadOnlyList<Thought> made
                ? string.Concat(made.Select(value => value.Label[2..])).ToLower() : "-";
    }

    // The inflector's experiment, step by step: "+ word form" enters an example, "- " removes the regular ones,
    // "undo" undoes, "x" forgets all, and a word alone is asked about: its form / what it is a form of.
    [Fact]
    public void TheInflectorLearnsPluralsFromExamples()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInflect { theUKS = store, KnowledgeFiles = ModuleInflect.CoreFiles };
        module.Initialize();
        int thoughts = 0;
        foreach (string line in """
            wug => no template fits / nothing
            + dog dogs
            wug => no template fits / nothing
            + cat cats
            wug => wugs  (template) / nothing
            glorps => glorpss  (template) / glorp  (template)
            + boy boys
            mouse => mouses  (template) / nothing
            + mouse mice
            mouse => mice  (stored) / nothing
            mice => mices  (template) / mouse  (stored)
            mouses => mousess  (template) / not mouse, which has "mice"
            dog => dogs  (stored) / nothing
            -
            dog => dogs  (template) / nothing
            dogs => dogss  (template) / dog  (template)
            mouse => mice  (stored) / nothing
            undo
            dog => dogs  (stored) / nothing
            -
            dog => dogs  (template) / nothing
            undo
            x
            wug => no template fits / nothing
            foot => feet  (stored) / nothing
            + dog dogs
            + cat cats
            wug => wugs  (template) / nothing
            """.Split('\n', StringSplitOptions.TrimEntries))
        {
            if (line.StartsWith('+')) module.AddExample(line.Split(' ')[1], "hasPlural", line.Split(' ')[2]);
            else if (line == "-") { thoughts = store.AtomicThoughts.Count; module.RemoveRegularExamples("hasPlural"); Assert.True(store.AtomicThoughts.Count < thoughts); }
            else if (line == "undo") store.UndoLast();
            else if (line == "x") module.ForgetExamples("hasPlural");
            else
            {
                string[] parts = line.Split(" => ");
                string[] said = module.UseExamples(parts[0], "hasPlural").Split('\n');
                Assert.Equal(line, $"{parts[0]} => {said[0].Split(" → hasPlural → ")[1]} / {said[1].Split(" → hasPlural → ")[0]}");
            }
        }
    }
}
