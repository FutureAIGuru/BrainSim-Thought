using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using BrainSimulator.Modules;
using UKS.Agents;
using UKS.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Checks what the store holds, not what the language does with it: with a wrong meaning, answers are wrong even if everything
/// else is right.
/// 1. The audit: nothing malformed (UKS.Agents.AuditAgents) and every word has the kind of meaning its class needs.
///    KNOWLEDGE_AUDIT=file.xml audits a saved network instead and writes file.xml.audit.txt.
/// 2. The review: MeaningsReview.txt lists every word with its meaning, what the meaning is and what is known of it, for a
///    person to read. The test fails with what changed since; UPDATE_MEANINGS=1 writes the file again.
/// 3. Consequences: what should and should not follow, asked of the store with no language.
/// </summary>
public class KnowledgeAuditTests(ITestOutputHelper output)
{
    private static UKS Loaded()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        new ModuleInterpret { theUKS = store }.Initialize();
        return store;
    }

    private static string Folder([CallerFilePath] string here = "") => Path.GetDirectoryName(here)!;

    // 1. The audit.

    [Fact]
    public void NothingIsMalformed()
    {
        string saved = Environment.GetEnvironmentVariable("KNOWLEDGE_AUDIT");
        UKS store = Loaded();
        if (!string.IsNullOrEmpty(saved))
        {
            store = new UKS();
            Assert.True(store.LoadXml(saved));
        }
        var findings = store.AuditContent().Concat(AuditWords(store)).GroupBy(finding => finding.Problem).OrderBy(group => group.Key).ToList();
        var report = new StringBuilder();
        foreach (var group in findings)
        {
            report.AppendLine($"{group.Key}: {group.Count()}");
            foreach (string where in group.Select(finding => finding.Where).Distinct().Order()) report.AppendLine("    " + where);
        }
        output.WriteLine(report.ToString());
        if (string.IsNullOrEmpty(saved)) Assert.Equal("", report.ToString());
        else File.WriteAllText(saved + ".audit.txt", report.Length == 0 ? "Nothing found." : report.ToString());
    }

    private static List<Thought> WordsOf(UKS store)
    {
        var words = new List<Thought>();
        foreach (Thought word in store.Labeled("word")?.Descendants ?? [])
            if (word.LinksTo.Any(link => link.LinkType?.Label == "spelled")) words.Add(word);
        return words;
    }

    private static List<Thought> MeaningsOf(Thought word) =>
        word.LinksTo.Where(link => link.LinkType?.Label == "means").Select(link => link.To!).ToList();

    private static bool IsForm(Thought word) => word.HasAncestor("wordForm");

    // Each word's meaning: there is one, and it is a thing for a noun, a relationship for a verb.
    private static IEnumerable<AuditAgents.Finding> AuditWords(UKS store)
    {
        string[] meaningful = ["noun", "verb", "adjective", "adverb", "preposition", "modalAuxiliary"];
        foreach (Thought word in WordsOf(store))
        {
            List<Thought> meanings = MeaningsOf(word);
            if (IsForm(word)) continue;
            if (meanings.Count == 0 && meaningful.Any(name => word.HasAncestor(name))) yield return new("a word with no meaning", word.Label);
            foreach (Thought meaning in meanings)
            {
                bool relationship = meaning.HasAncestor("LinkType");
                if (word.HasAncestor("commonNoun") && relationship) yield return new("a noun meaning a relationship", $"{word.Label} means {meaning.Label}");
                if (word.HasAncestor("actionVerb") && !word.HasAncestor("commonNoun") && !relationship && !IsStem(word, meaning))
                    yield return new("a verb meaning no relationship", $"{word.Label} means {meaning.Label}");
            }
        }
    }

    // A verb stored by its stem means a concept of its own name, made a relationship when read.
    private static bool IsStem(Thought word, Thought meaning) => word.Label.EndsWith(":" + meaning.Label, StringComparison.OrdinalIgnoreCase);

    // 2. The review.

    [Fact]
    public void MeaningsAreAsReviewed()
    {
        string file = Path.Combine(Folder(), "MeaningsReview.txt");
        List<string> now = ReviewTable(Loaded());
        if (Environment.GetEnvironmentVariable("UPDATE_MEANINGS") == "1") File.WriteAllLines(file, now);
        List<string> reviewed = File.ReadAllLines(file).ToList();
        var changes = new List<string>();
        foreach (string line in reviewed.Except(now)) changes.Add("- " + line);
        foreach (string line in now.Except(reviewed)) changes.Add("+ " + line);
        Assert.True(changes.Count == 0, "Changed since MeaningsReview.txt (UPDATE_MEANINGS=1 to accept):\n" + string.Join("\n", changes));
    }

    private static List<string> ReviewTable(UKS store)
    {
        var table = new List<string>
        {
            "# Every word with its meaning, for a person to check (KnowledgeAuditTests; UPDATE_MEANINGS=1 writes this again).",
            "# word = meaning < what the meaning is, up to the top; then what is known of it.",
        };
        var byClass = new SortedDictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (Thought word in WordsOf(store))
        {
            if (IsForm(word)) continue;
            string classes = string.Join(", ", word.Parents.Select(parent => parent.Label).Order());
            if (!byClass.TryGetValue(classes, out List<string>? lines)) byClass[classes] = lines = [];
            List<Thought> meanings = MeaningsOf(word);
            if (meanings.Count == 0) lines.Add($"{word.Label} =");
            foreach (Thought meaning in meanings) lines.Add($"{word.Label} = {Described(store, meaning)}");
        }
        foreach (var (classes, lines) in byClass)
        {
            table.Add("");
            table.Add($"## {classes}");
            table.AddRange(lines.Order(StringComparer.OrdinalIgnoreCase));
        }
        return table;
    }

    // A meaning, its line of classes, its properties and its facts. A write (chases.!) is shown as its relationship.
    private static string Described(UKS store, Thought meaning)
    {
        Thought shown = meaning.HasProperty("setRelationship") ? store.GetPlainLinkType(meaning) ?? meaning : meaning;
        var line = new StringBuilder(AuditAgents.Text(shown));
        for (Thought child = shown; child.Parents.FirstOrDefault() is Thought parent && parent.Label != "Thought"; child = parent)
            line.Append(" < ").Append(string.Join("+", child.Parents.Select(each => each.Label)));
        var known = new List<string>();
        foreach (Link link in shown.LinksTo)
            if (link.LinkType?.Label is not ("is-a" or null)) known.Add(link.LinkType.Label == "hasProperty" ? link.To!.Label : $"{link.LinkType.Label} {AuditAgents.Text(link.To)}".Trim());
        if (known.Count > 0) line.Append("  | ").Append(string.Join("; ", known));
        return line.ToString();
    }

    // The audit sees inside a compound: a belief about something that isn't in the store.
    [Fact]
    public void ABeliefAboutNothingStoredIsFound()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        foreach (string name in new[] { "fido", "rover", "hungry" }) store.AddStatement(name, "is-a", "Object");
        foreach (string name in new[] { "thinks", "is" }) store.AddStatement(name, "is-a", "LinkType");
        store.AddStatement(store.Labeled("fido"), "thinks", new Link(store.Labeled("rover")!, store.Labeled("is")!, store.Labeled("hungry")!));
        Assert.DoesNotContain(store.AuditContent(), finding => finding.Problem == "refers to a deleted Thought");
        store.AddStatement(store.Labeled("fido"), "thinks", new Link(new Thought(store), store.Labeled("is")!, store.Labeled("hungry")!));
        Assert.Contains(store.AuditContent(), finding => finding.Problem == "refers to a deleted Thought");
    }

    // 3. Consequences.

    [Theory]
    [InlineData("dog", "has.4", "leg", true)]
    [InlineData("dog", "has", "leg", true)]
    [InlineData("fido", "has", "leg", true)]
    [InlineData("fido", "has.4", "leg", true)]
    [InlineData("fido", "has.3", "leg", false)]
    [InlineData("fido", "has", "foot", true)]
    [InlineData("fido", "has", "tail", true)]
    [InlineData("fido", "has", "fur", false)]
    [InlineData("cat", "has", "fur", true)]
    [InlineData("leg", "has", "dog", false)]
    [InlineData("fido", "is", "brown", true)]
    [InlineData("dog", "is", "brown", false)]
    public void WhatFollows(string from, string type, string to, bool follows)
    {
        UKS store = Loaded();
        var question = new Link(store.Labeled(from)!, store.GetOrAddThought(type + ".?")!, store.Labeled(to));
        Assert.Equal(follows, store.ApplyTestOrSetAction(question).Count > 0);
    }

    [Theory]
    [InlineData("fido", "animal", true)]
    [InlineData("animal", "fido", false)]
    [InlineData("cat", "dog", false)]
    [InlineData("yard", "location", true)]
    [InlineData("above", "spatialRelationship", true)]
    [InlineData("brown", "color", true)]
    [InlineData("chases", "Action", true)]
    [InlineData("could", "modality", true)]
    public void WhatIsWhat(string thing, string kind, bool isOne)
    {
        UKS store = Loaded();
        Assert.Equal(isOne, store.Labeled(thing)!.HasAncestor(store.Labeled(kind)!));
    }
}
