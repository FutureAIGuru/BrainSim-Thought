/*
 * Brain Simulator Thought
 *
 * Copyright (c) 2026 Charles Simon
 *
 * This file is part of Brain Simulator Thought and is licensed under
 * the MIT License. You may use, copy, modify, merge, publish, distribute,
 * sublicense, and/or sell copies of this software under the terms of
 * the MIT License.
 *
 * See the LICENSE file in the project root for full license information.
 */

// The activation search (FindSequencesByActivation) matching templates whose elements are class wildcards
// (??.noun) against an input of words (design review phase 3: can one matcher by activation replace the
// recognition engine's walk?). The wildcards are in the templates, the words in the input: the search reaches
// a wildcard from a word through the word's classes (its ancestors, at any depth) and their wildcard children.
// The skipped tests are what the walk does and the search does not yet.

#nullable enable

using UKS.Agents;
using Xunit;

namespace UKS.Tests;

public class SequenceWildcardSearchTests
{
    private readonly UKS store;
    private readonly Thought options;

    public SequenceWildcardSearchTests()
    {
        store = new UKS();
        store.CreateInitialStructure();
        Thought wordClass = store.GetOrAddThought("wordClass", "Abstract")!;
        foreach (string name in new[] { "article", "noun", "adjective", "verb", "presentParticiple", "nounPhrase" })
            store.GetOrAddThought(name, wordClass);
        // An inflection is a class too, read with a word on the input (the search options' modifierClass).
        store.Labeled("presentParticiple")!.AddParent(store.GetOrAddThought("inflection", "Abstract")!);
        // A class below a class: a count noun is a noun, so ??.noun must reach w:dog through its grandparent.
        store.GetOrAddThought("countNoun", "noun");
        Word("w:the", "article");
        Word("w:black", "adjective", "noun");
        Word("w:dog", "countNoun");
        Word("w:cat", "countNoun");
        Word("w:chases", "verb");
        Word("w:chasing", "verb", "presentParticiple");

        Template("articleNoun", "??.article", "??.noun").AddParent(store.Labeled("nounPhrase")!);
        Template("articleAdjectiveNoun", "??.article", "??.adjective", "??.noun").AddParent(store.Labeled("nounPhrase")!);
        Template("theNoun", "w:the", "??.noun");
        Template("participle", "??.verb.presentParticiple");
        Template("clause", "??.nounPhrase", "??.verb", "??.nounPhrase");
        options = store.CreateSearchOptions(mustMatchFirst: true, allowWildcard: true, allowTrailingInput: true);
    }

    private void Word(string label, params string[] classes)
    {
        Thought word = store.GetOrAddThought(label)!;
        foreach (string name in classes) word.AddParent(store.Labeled(name)!);
    }

    // A template: its hasWords sequence of elements (a dotted ?? label is a wildcard whose parents are its classes).
    private Thought Template(string name, params string[] elements)
    {
        Thought template = store.GetOrAddThought(name, "testTemplate")!;
        var values = new List<Thought>();
        foreach (string element in elements) values.Add(store.GetOrAddThought(element)!);
        template.AddLink("hasWords", store.AddSequence(name + "Words", values, allowCompression: false));
        return template;
    }

    // The templates the search finds starting at the input's first word, with their confidence.
    private Dictionary<string, float> Found(params string[] words) => Found(options, words);

    private Dictionary<string, float> Found(Thought searchOptions, params string[] words)
    {
        var values = new List<Thought>();
        foreach (string word in words) values.Add(store.Labeled(word)!);
        SeqElement input = store.AddSequence("input*", values, allowCompression: false)!;
        var found = new Dictionary<string, float>();
        foreach (var (node, confidence) in store.FindSequencesByActivation(input, searchOptions))
        {
            Link? owner = null;
            foreach (Link link in node.LinksFrom)
                if (link.LinkType?.Label == "hasWords") owner = link;
            if (owner?.From?.Label is string template) found[template] = confidence;
        }
        return found;
    }

    [Fact]
    public void ClassWildcardsMatchTheWordsClasses()
    {
        Dictionary<string, float> found = Found("w:the", "w:black", "w:dog");
        Assert.Equal(1f, found["articleAdjectiveNoun"]);
    }

    [Fact]
    public void AWildcardReachesAWordThroughAClassOfItsClass()
    {
        // w:dog is a countNoun, which is a noun.
        Dictionary<string, float> found = Found("w:the", "w:dog");
        Assert.Equal(1f, found["articleNoun"]);
    }

    [Fact]
    public void AWordOfAnotherClassDoesNotFillAWildcard()
    {
        Dictionary<string, float> found = Found("w:the", "w:chases");
        Assert.False(found.ContainsKey("articleNoun"));
        Assert.False(found.ContainsKey("theNoun"));
    }

    [Fact]
    public void ALiteralWordAndAWildcardMix()
    {
        Dictionary<string, float> found = Found("w:the", "w:cat");
        Assert.Equal(1f, found["theNoun"]);
    }

    [Fact]
    public void AWordOfTwoClassesFillsEither()
    {
        // w:black is an adjective in "the black dog" and a noun in "the black".
        Dictionary<string, float> found = Found("w:the", "w:black");
        Assert.Equal(1f, found["articleNoun"]);
    }

    [Fact]
    public void ATemplateTheInputEndsInsideIsNotFound()
    {
        // Without mustMatchLast a template longer than the input comes back, with a lower confidence.
        Assert.True(Found("w:the").ContainsKey("articleNoun"));
        // mustMatchLast: the match must reach the template's last element.
        Thought complete = store.CreateSearchOptions(mustMatchFirst: true, mustMatchLast: true, allowWildcard: true, allowTrailingInput: true);
        Assert.False(Found(complete, "w:the").ContainsKey("articleNoun"));
        Assert.Equal(1f, Found(complete, "w:the", "w:dog", "w:chases")["articleNoun"]);
    }

    [Fact]
    public void EachStartGivesItsTemplatesAndWhereTheyEnd()
    {
        // The loop over start words is the caller's, outside the search; the search starts each template at its start.
        Thought complete = store.CreateSearchOptions(mustMatchFirst: true, mustMatchLast: true, allowWildcard: true, allowTrailingInput: true);
        var words = new List<Thought> { store.Labeled("w:the")!, store.Labeled("w:black")!, store.Labeled("w:dog")! };
        SeqElement input = store.AddSequence("input*", words, allowCompression: false)!;
        var spans = new List<string>();
        for (SeqElement? start = input; start is not null; start = start.NXT)
        {
            var found = store.TemplatesAt(start, complete, store.Labeled("testTemplate"));
            foreach (var (template, end, _) in found)
                spans.Add($"{template.Label}: {start.VLU.Label}..{end.VLU.Label}");
        }
        spans.Sort();
        Assert.Equal(["articleAdjectiveNoun: w:the..w:dog", "articleNoun: w:the..w:black", "theNoun: w:the..w:black"], spans);
    }

    [Fact]
    public void AWildcardOfTwoClassesNeedsBoth()
    {
        Assert.True(Found("w:chasing").ContainsKey("participle"));
        Assert.False(Found("w:chases").ContainsKey("participle"));
    }

    [Fact]
    public void AnInflectionOnTheInputFillsAnElementsInflectionClass()
    {
        // "chasing" read as w:chases, a present participle: the inflection is on the input element, not the word.
        SeqElement chasing = store.AddSequence("input*", [store.Labeled("w:chases")!], allowCompression: false)!;
        Thought inflected = store.CreateSearchOptions(mustMatchFirst: true, mustMatchLast: true, allowWildcard: true, allowTrailingInput: true);
        inflected.AddLink("modifierLink", store.GetOrAddThought("inflectedAs"));
        inflected.AddLink("modifierClass", store.Labeled("inflection"));
        bool Found(SeqElement input) => store.TemplatesAt(input, inflected, store.Labeled("testTemplate")).Exists(entry => entry.Template.Label == "participle");

        Assert.False(Found(chasing));
        chasing.AddLink("inflectedAs", store.Labeled("presentParticiple"));
        Assert.True(Found(chasing));
        // Another reading of the input (valueLink) carries its own inflection.
        SeqElement other = store.AddSequence("input*", [store.Labeled("w:dog")!], allowCompression: false)!;
        inflected.AddLink("valueLink", store.GetOrAddThought("alternativeValue"));
        other.AddLink("alternativeValue", store.Labeled("w:chases"))!.AddLink("inflectedAs", store.Labeled("presentParticiple"));
        Assert.True(Found(other));
    }

    [Fact]
    public void AMatchedPhraseFillsAnElementOfItsClass()
    {
        // The matches recorded on the input (as the recognition engine records them): "the dog" and "the cat" are
        // nounPhrases. The search options name the links a match hangs on.
        var words = new List<Thought>();
        foreach (string label in new[] { "w:the", "w:dog", "w:chases", "w:the", "w:cat" }) words.Add(store.Labeled(label)!);
        SeqElement input = store.AddSequence("input*", words, allowCompression: false)!;
        SeqElement dog = input.NXT!, chases = dog.NXT!, secondThe = chases.NXT!, cat = secondThe.NXT!;
        Thought subject = input.AddLink("startsMatch", store.Labeled("articleNoun"))!.AddLink("endsAt", dog)!;
        Thought complement = secondThe.AddLink("startsMatch", store.Labeled("articleNoun"))!.AddLink("endsAt", cat)!;
        Thought spans = store.CreateSearchOptions(mustMatchFirst: true, mustMatchLast: true, allowWildcard: true, allowTrailingInput: true);
        spans.AddLink("spanLink", store.Labeled("startsMatch"));
        spans.AddLink("spanEndLink", store.Labeled("endsAt"));

        var found = store.TemplatesAt(input, spans, store.Labeled("testTemplate"));
        var clauses = found.FindAll(entry => entry.Template.Label == "clause");
        var (_, end, walk) = Assert.Single(clauses);
        Assert.Same(cat, end);
        var fillers = new List<Thought>();
        foreach (var (_, _, filler, _) in walk) fillers.Add(filler);
        Assert.Equal([subject, chases, complement], fillers);
        // The words are still read one by one too: "the dog" from the first word, ending at dog.
        Assert.Contains(found, entry => entry.Template.Label == "articleNoun" && entry.End == dog);
        // Without the span links nothing fills ??.nounPhrase.
        Thought wordsOnly = store.CreateSearchOptions(mustMatchFirst: true, mustMatchLast: true, allowWildcard: true, allowTrailingInput: true);
        Assert.DoesNotContain(store.TemplatesAt(input, wordsOnly, store.Labeled("testTemplate")), entry => entry.Template.Label == "clause");
    }
}
