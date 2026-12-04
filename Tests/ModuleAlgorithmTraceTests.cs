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

// Characterization of ModuleAlgorithm's execution, wave by wave, for every task in Algorithm.xml.
// A wave is one pass of the interpreter: the executable Thoughts that fired since the last pass.
// The trace also lists every Thought fired while a wave executes (control flow and data alike),
// so moving execution into a UKS agent can be checked to behave the same.
// The expected trace is ModuleAlgorithm.Traces.txt; to regenerate it after an intended change,
// set UPDATE_ALGORITHM_TRACES=1 and run this test once.

using BrainSimulator.Modules;
using System.IO;
using System.Text;
using Xunit;

namespace UKS.Tests;

public class ModuleAlgorithmTraceTests : IClassFixture<AlgorithmXmlFixture>
{
    private readonly AlgorithmXmlFixture fixture;

    public ModuleAlgorithmTraceTests(AlgorithmXmlFixture fixture) => this.fixture = fixture;

    private static readonly (string task, string p1, string p2)[] runs =
    {
        ("invertBool", "TRUE", "FALSE"),
        ("invertBool", "FALSE", "TRUE"),
        ("SeqLength", "dog", "cat"),
        ("SeqLength", "dog", "puppy"),
        ("SeqLength", "puppy", "dog"),
        ("CompareLetters", "A", "A"),
        ("CompareLetters", "B", "A"),
        ("CompareLetters", "A", "B"),
        ("alphabetize", "cat", "cat"),
        ("alphabetize", "zebra", "apple"),
        ("alphabetize", "apple", "zebra"),
        ("alphabetize", "car", "cart"),
        ("FollowSequence", "dog", ""),
    };

    [Fact]
    public void ExecutionMatchesRecordedTrace()
    {
        StringBuilder actual = new();
        foreach (var (task, p1, p2) in runs)
            actual.Append(Trace(task, p1, p2));

        string expectedPath = Path.Combine(RepositoryRoot(), "Tests", "ModuleAlgorithm.Traces.txt");
        string actualText = actual.ToString().Replace("\r\n", "\n");
        if (Environment.GetEnvironmentVariable("UPDATE_ALGORITHM_TRACES") == "1")
            File.WriteAllText(expectedPath, actualText);

        Assert.True(File.Exists(expectedPath), $"No recorded trace at {expectedPath}; run once with UPDATE_ALGORITHM_TRACES=1.");
        string expectedText = File.ReadAllText(expectedPath).Replace("\r\n", "\n");
        if (expectedText != actualText)
        {
            string actualPath = Path.Combine(AppContext.BaseDirectory, "ModuleAlgorithm.Traces.actual.txt");
            File.WriteAllText(actualPath, actualText);
            Assert.Fail($"Execution differs from {expectedPath}; this run's trace is {actualPath}.");
        }
    }

    private string Trace(string task, string p1, string p2)
    {
        var (uks, module) = fixture.CreateHarness();
        StringBuilder text = new();
        text.Append($"=== {task}({p1}, {p2})\n");
        int wave = 0;
        List<string> fired = new();
        void FlushFired()
        {
            if (fired.Count > 0) text.Append($"    fires: {string.Join(" | ", fired)}\n");
            fired.Clear();
        }
        uks.ThoughtFired += t => fired.Add(Show(t));
        module.Runner.WaveExecuting += executing =>
        {
            FlushFired();
            text.Append($"  wave {++wave}: {string.Join(" | ", executing.Select(Show))}\n");
        };

        bool success = module.ExecuteTask(task, p1, p2);
        FlushFired();
        text.Append($"  result: {(success ? "ok" : "FAILED")}, {module.LastAction}\n");
        return text.ToString();
    }

    private static string Show(Thought t) => t is SeqElement element
        ? $"{element.Label}({(element.VLU is null ? "" : Show(element.VLU))})"
        : t.ToString();

    private static string RepositoryRoot()
    {
        DirectoryInfo directory = new(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "BrainSim Thought.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new DirectoryNotFoundException("Repository root not found.");
    }
}
