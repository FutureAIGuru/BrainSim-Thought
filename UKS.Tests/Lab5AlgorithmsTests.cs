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

// Lab 5 (UKSWeb): the actions of its experiments and the programs of UKSWeb/wwwroot/lab5-algorithms.txt, headless.

#nullable enable

using System.IO;
using UKS.Agents;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

public class Lab5AlgorithmsTests
{
    private readonly ITestOutputHelper output;
    private readonly UKS store;
    private readonly AlgorithmRunner runner;

    public Lab5AlgorithmsTests(ITestOutputHelper output)
    {
        this.output = output;
        store = new UKS();
        store.CreateInitialStructure();
        store.EnsureAlgorithmStructure();
        store.ImportTextFile(Path.Combine(RepositoryRoot(), "UKSWeb", "wwwroot", "lab5-algorithms.txt"));
        runner = new AlgorithmRunner(store);
    }

    // What a lab button does: the action is built without being stored, then carried out.
    private IReadOnlyList<Link> Act(string action)
    {
        var link = store.ProcessSingleLineWithNesting(action, asActionPrototype: true) as Link;
        Assert.NotNull(link);
        var results = store.ApplyTestOrSetAction(link!);
        output.WriteLine($"{action}  =>  {(results.Count == 0 ? "(none)" : string.Join(", ", results))}");
        return results;
    }

    private Thought? ValueOf(string variable) => store.Labeled(variable)?.LinksTo
        .FirstOrDefault(l => l.LinkType?.Label == "REF")?.To;

    private static string Show(Thought? t) => t is SeqElement e ? $"{e.Label}({e.VLU?.Label})" : t?.Label ?? "null";

    [Fact]
    public void AskingAndTelling()
    {
        Act("[Fido->is-a.!->dog]");
        Act("[Fido->is.!->brown]");
        Assert.Contains(Act("[Fido->is-a.?->??]"), l => l.To?.Label == "dog");
        Assert.Contains(Act("[Fido->is.?->??]"), l => l.To?.Label == "brown");
        Assert.Single(Act("[Fido->is-a.?->dog]"));
        Assert.Empty(Act("[Fido->is-a.?->cat]"));
    }

    [Fact]
    public void AnActionDoesNotFollowAPath()
    {
        // Carried out as an action, the path is the value itself; only the runner follows it.
        Act("[a1->REF.!->@.^cat spelled]");
        Assert.Equal("@.^cat spelled", ValueOf("a1")?.Label);
    }

    [Fact]
    public void APointerByHand()
    {
        string[] expected = { "c:C", "c:A", "c:T", "c:T" };
        string[] instructions = { "pointAtFirstLetter", "movePointer", "movePointer", "movePointer" };
        for (int i = 0; i < instructions.Length; i++)
        {
            Assert.True(runner.ExecuteInstruction(store.Labeled(instructions[i])!));
            output.WriteLine($"{instructions[i]}: a1 REF -> {Show(ValueOf("a1"))}   ({runner.LastAction})");
            Assert.Equal(expected[i], (ValueOf("a1") as SeqElement)?.VLU?.Label);
            Assert.False(runner.IsRunning);
        }
    }

    [Fact]
    public void TheContextBlockChoosesDoneAtTheLastLetter()
    {
        Thought block = store.Labeled("FollowWord_Responses")!;
        runner.ExecuteInstruction(store.Labeled("pointAtFirstLetter")!);
        Assert.Equal("cFollowContinue", store.SelectBestContextCase(block)?.Case?.Label);
        runner.ExecuteInstruction(store.Labeled("movePointer")!);
        runner.ExecuteInstruction(store.Labeled("movePointer")!);
        Assert.Equal("cFollowDone", store.SelectBestContextCase(block)?.Case?.Label);
    }

    [Fact]
    public void FollowWordWalksCatAndStops()
    {
        int wave = 0;
        runner.WaveExecuting += executing =>
            output.WriteLine($"wave {++wave}: {string.Join(" | ", executing.Select(Show))}   a1 -> {Show(ValueOf("a1"))}");
        runner.Start(store.Labeled("FollowWord")!);
        Assert.True(runner.RunToEnd(1000));
        output.WriteLine(runner.LastAction);
        Assert.Equal("c:T", (ValueOf("a1") as SeqElement)?.VLU?.Label);
    }

    [Theory]
    [InlineData("zebra", "apple", "[zebra->GT->apple]")]
    [InlineData("apple", "zebra", "[zebra->GT->apple]")]
    [InlineData("car", "cart", "[cart->GT->car]")]
    [InlineData("cat", "cat", "[cat->EQ->cat]")]
    [InlineData("cat", "car", "[cat->GT->car]")]
    public void AlphabetizeOrdersTwoWords(string word1, string word2, string expected)
    {
        Act($"[param1->REF.!->{word1}]");
        Act($"[param2->REF.!->{word2}]");
        runner.Start(store.Labeled("Alphabetize")!);
        Assert.True(runner.RunToEnd(5000));
        output.WriteLine($"{runner.LastAction}: {runner.LastLinkWritten}  ({runner.ExecutedCount} executed)");
        Assert.Equal(expected.Replace("->", "→"), runner.LastLinkWritten?.ToString());
    }

    private static string RepositoryRoot()
    {
        DirectoryInfo? directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "BrainSim Thought.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
