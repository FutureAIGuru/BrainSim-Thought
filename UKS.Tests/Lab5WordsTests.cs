// Lab 5, Experiment 1 (UKSWeb): learning what words mean while looking at three dogs, headless. The knowledge is
// UKSContent/DemoWords.txt and the lessons are UKSWeb/wwwroot/lab5-lessons.json, as the page uses them.
// After changing DemoWords.txt, run with UPDATE_LAB5=1 to make DemoWords.xml, which the lab loads.

#nullable enable

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Text.RegularExpressions;
using UKS.Agents;
using UKS.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

public class Lab5WordsTests(ITestOutputHelper output)
{
    private static string Content(string file) => Path.Combine(Root(), "BrainSimulator", "UKSContent", file);

    [Fact]
    public void TheXmlHoldsWhatTheTextSays()
    {
        var fromText = new UKS();
        fromText.CreateInitialStructure();
        fromText.ImportTextFile(Content("DemoWords.txt"));
        if (Environment.GetEnvironmentVariable("UPDATE_LAB5") == "1") Assert.True(fromText.SaveXml(Content("DemoWords.xml")));
        Assert.Equal(Facts(fromText), Facts(Loaded()));

        static List<string> Facts(UKS store) => new[] { "O1", "O2", "O3", "Image", "word", "language", "hasImage", "means" }
            .SelectMany(label => store.Labeled(label)!.LinksTo.Concat(store.Labeled(label)!.LinksFrom))
            .Select(link => link.ToString()).Distinct().Order(StringComparer.Ordinal).ToList();
    }

    [Theory]
    [InlineData("English", "dog", 1)]
    [InlineData("English", "dog", 3)]
    [InlineData("Spanish", "perro", 1)]
    [InlineData("Spanish", "perro", 3)]
    [InlineData("French", "chien", 1)]
    [InlineData("French", "chien", 3)]
    [InlineData("English Spanish French", "dog perro chien", 1)]
    public void WordsComeToMeanTheDogsAndTheirClass(string languages, string classWords, int times)
    {
        UKS store = Loaded();
        Thought dogs = Assert.Single(store.CreateClasses());
        Assert.Contains(dogs, store.BubbleAttributes());
        Assert.Equal(["bark", "fur", "leg"], dogs.LinksTo.Where(link => link.LinkType!.Label is "has" or "has.4" or "can").Select(link => link.To!.Label).Order());

        foreach (string language in languages.Split(' '))
            for (int time = 0; time < times; time++) Lesson(store, language);

        foreach (Thought word in store.Labeled("word")!.Children)
            output.WriteLine($"{word.Label,-10} {string.Join("  ", Meanings(word).Select(link => $"{link.To!.Label} {link.Weight:0.00}"))}");
        foreach (string word in classWords.Split(' ')) Assert.Same(dogs, Meanings(store.Labeled("w:" + word)!)[0].To);
        foreach (var (name, dog) in new[] { ("fido", "O1"), ("rover", "O2"), ("spot", "O3") })
        {
            Assert.Equal(dog, Meanings(store.Labeled("w:" + name)!)[0].To!.Label);
            Assert.Equal("w:" + name, Words(store.Labeled(dog)!)[0].From!.Label);
        }
        Assert.Contains(Words(dogs)[0].From!.Label[2..], classWords.Split(' '));
    }

    [Fact]
    public void HearingOneLanguageDoesNotWeakenAnother()
    {
        UKS store = Loaded();
        Thought dogs = store.CreateClasses()[0];
        Lesson(store, "English");
        float before = store.Labeled("w:dog")!.HasLink("means", dogs)!.Weight;
        Lesson(store, "French");
        Assert.Equal(before, store.Labeled("w:dog")!.HasLink("means", dogs)!.Weight);
    }

    private static List<Link> Meanings(Thought word) =>
        word.LinksTo.Where(link => link.LinkType!.Label == "means").OrderByDescending(link => link.Weight).ToList();
    // The words that mainly mean a thing, as the page names a picture.
    private static List<Link> Words(Thought thing) =>
        thing.LinksFrom.Where(link => link.LinkType!.Label == "means" && Meanings(link.From!)[0].To == thing)
            .OrderByDescending(link => link.Weight).ToList();

    private static UKS Loaded()
    {
        var store = new UKS();
        Assert.True(store.LoadXml(Content("DemoWords.xml")));
        return store;
    }

    // As POST /api/hear does.
    private static void Lesson(UKS store, string languageLabel)
    {
        using JsonDocument lessons = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "UKSWeb", "wwwroot", "lab5-lessons.json")));
        Thought language = store.Labeled(languageLabel)!;
        foreach (JsonElement scene in lessons.RootElement.GetProperty(languageLabel).EnumerateArray())
        {
            Thought dog = store.Labeled(scene.GetProperty("look").GetString()!)!;
            foreach (JsonElement phrase in scene.GetProperty("hear").EnumerateArray())
            {
                List<Thought> words = Regex.Matches(phrase.GetString()!.ToLowerInvariant(), @"[\p{L}\p{Nd}]+")
                    .Select(match => store.GetOrAddThought("w:" + match.Value, "word")!).Distinct().ToList();
                foreach (Thought word in words) word.AddLink("usedInLanguage", language);
                List<Thought> attended = dog.AncestorsWithSelf().Where(thought => thought.HasAncestor("Object") && thought.Label != "Object").ToList();
                store.Associate(words, "means", attended, store.Labeled("word")!.Children.Where(word => word.HasLink("usedInLanguage", language) is not null));
            }
        }
    }

    private static string Root()
    {
        string? folder = AppContext.BaseDirectory;
        while (folder is not null && !Directory.Exists(Path.Combine(folder, "UKSWeb"))) folder = Path.GetDirectoryName(folder);
        return folder ?? throw new DirectoryNotFoundException();
    }
}
