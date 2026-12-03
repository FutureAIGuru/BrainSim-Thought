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

// The algorithm agent on its own (no ModuleAlgorithm): small programs built in code.

#nullable enable

using UKS.Agents;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

public class AlgorithmRunnerTests
{
    private readonly UKS store;
    private readonly AlgorithmRunner runner;
    private readonly Thought x, y, TRUE, FALSE, set, test;

    public AlgorithmRunnerTests()
    {
        store = new UKS();
        store.CreateInitialStructure();
        runner = new AlgorithmRunner(store);
        x = store.GetOrAddThought("x", "variable")!;
        y = store.GetOrAddThought("y", "variable")!;
        TRUE = store.GetOrAddThought("TRUE", "Thing")!;
        FALSE = store.GetOrAddThought("FALSE", "Thing")!;
        set = store.GetOrAddThought("REF.!")!;
        test = store.GetOrAddThought("REF.?")!;
    }

    private Link Assignment(Thought variable, Thought value) => new(variable, set, value);

    private Thought Task(string label, params Thought[] instructions)
    {
        Thought task = store.GetOrAddThought(label, "Task")!;
        store.AddSequenceAndLink(task, "steps", instructions, allowCompression: false);
        return task;
    }

    private Thought? ValueOf(Thought variable) => variable.GetTargetOfFirstLinkOfType("REF");

    [Fact]
    public void ARunWritesItsAssignmentsAndEnds()
    {
        Thought task = Task("setX", Assignment(x, TRUE));

        runner.Start(task);
        Assert.True(runner.RunToEnd());

        Assert.Same(TRUE, ValueOf(x));
        Assert.Same(x, runner.LastLinkWritten?.From);
        Assert.False(runner.IsRunning);
        Assert.StartsWith("TASK COMPLETE", runner.LastAction);
    }

    [Fact]
    public void WhatFiresDuringAWaveExecutesInTheNextWave()
    {
        Link setX = Assignment(x, TRUE), setY = Assignment(y, TRUE);
        Thought task = Task("setBoth", setX, setY);
        List<IReadOnlyList<Thought>> waves = new();
        runner.WaveExecuting += waves.Add;

        runner.Start(task);
        Assert.True(runner.RunOnce());
        Assert.True(runner.RunOnce());

        SeqElement first = (SeqElement)task.GetTargetOfFirstLinkOfType("steps")!;
        Assert.Equal(new Thought[] { first }, waves[0]);
        // The first step fired its assignment and its next step: both run in wave 2.
        Assert.Equal(new Thought[] { first.NXT!, setX }, waves[1]);
        Assert.Same(TRUE, ValueOf(x));
        Assert.Null(ValueOf(y));

        Assert.True(runner.RunToEnd());
        Assert.Same(TRUE, ValueOf(y));
    }

    [Fact]
    public void AProgramRunsOnlyWhenTheRunnerListensToIt()
    {
        Thought task = Task("setX", Assignment(x, TRUE));
        Thought firstStep = task.GetTargetOfFirstLinkOfType("steps")!;

        firstStep.Fire();
        Assert.False(runner.RunOnce());
        Assert.Null(ValueOf(x));

        runner.Listen(task);
        Assert.Contains(firstStep, runner.ListenedTo);
        // An idle wave before the program fires leaves it listened to.
        Assert.False(runner.RunOnce());
        firstStep.Fire();
        Assert.True(runner.RunToEnd());
        Assert.Same(TRUE, ValueOf(x));
    }

    [Fact]
    public void WhenARunEndsTheRunnerStopsListening()
    {
        Thought task = Task("setX", Assignment(x, TRUE));
        Thought firstStep = task.GetTargetOfFirstLinkOfType("steps")!;
        runner.Start(task);
        Assert.True(runner.RunToEnd());
        Assert.Empty(runner.ListenedTo);

        // The program firing again executes nothing.
        store.GetLink(x, "REF", TRUE)!.Delete();
        firstStep.Fire();
        Assert.False(runner.RunOnce());
        Assert.Null(ValueOf(x));
    }

    [Fact]
    public void StopEndsTheRunAndStopsListening()
    {
        Thought task = Task("setBoth", Assignment(x, TRUE), Assignment(y, TRUE));
        runner.Start(task);
        runner.RunOnce();

        runner.Stop();

        Assert.False(runner.IsRunning);
        Assert.Empty(runner.ListenedTo);
        Assert.False(runner.RunOnce());
    }

    [Fact]
    public void WritingAboutAnotherProgramDoesNotStartIt()
    {
        Thought other = Task("other", Assignment(y, TRUE));
        // Writing [x->REF->other] fires other, an entry point.
        Thought task = Task("pointAtOther", Assignment(x, other));

        runner.Start(task);
        Assert.DoesNotContain(other, runner.ListenedTo);
        Assert.True(runner.RunToEnd());

        Assert.Same(other, ValueOf(x));
        Assert.Null(ValueOf(y));
    }

    [Fact]
    public void ACallReturnsToTheStepAfterIt()
    {
        Thought callee = Task("callee", Assignment(x, TRUE));
        Thought main = Task("main", callee, Assignment(y, FALSE));

        runner.Start(main);
        Assert.Contains(callee, runner.ListenedTo);
        Assert.True(runner.RunToEnd());

        Assert.Same(TRUE, ValueOf(x));
        Assert.Same(FALSE, ValueOf(y));
        Assert.Same(y, runner.LastLinkWritten?.From);
    }

    [Fact]
    public void AContextBlockRunsTheResponseOfItsBestCase()
    {
        Thought whenTrue = Task("whenTrue", Assignment(y, TRUE));
        Thought whenFalse = Task("whenFalse", Assignment(y, FALSE));
        Thought context = store.GetOrAddThought("checkX", "Thought")!;
        Thought caseTrue = store.GetOrAddThought("caseTrue", context)!;
        Thought caseFalse = store.GetOrAddThought("caseFalse", context)!;
        caseTrue.AddLink("has", new Link(x, test, TRUE));
        caseTrue.AddLink("response", whenTrue);
        caseFalse.AddLink("has", new Link(x, test, FALSE));
        caseFalse.AddLink("response", whenFalse);
        Thought main = Task("decide", Assignment(x, FALSE), context);

        runner.Start(main);
        Assert.True(runner.RunToEnd());

        Assert.Same(FALSE, ValueOf(y));
        Assert.Same(caseFalse, store.SelectBestContextCase(context)?.Case);
    }

    [Fact]
    public void WrittenLinksLiveUntilTheRunEnds()
    {
        Thought task = Task("setTwice", Assignment(x, TRUE), Assignment(y, TRUE));
        runner.WorkingLinkLifetime = 123;

        runner.Start(task);
        runner.RunOnce();
        runner.RunOnce();
        Link written = store.GetLink(x, "REF", TRUE)!;
        Assert.Equal(Thought.Forever, written.TimeToLive);

        Assert.True(runner.RunToEnd());
        Assert.Equal(123, written.TimeToLive);
    }

    [Fact]
    public void ARunOnATimerRunsToTheEnd()
    {
        Thought task = Task("setBoth", Assignment(x, TRUE), Assignment(y, TRUE));
        using ManualResetEventSlim finished = new();
        runner.Finished += finished.Set;

        lock (store) runner.Start(task);
        runner.RunOnTimer(TimeSpan.FromMilliseconds(5));
        try
        {
            Assert.True(finished.Wait(TimeSpan.FromSeconds(10)));
        }
        finally
        {
            runner.StopTimer();
        }
        Assert.Same(TRUE, ValueOf(x));
        Assert.Same(TRUE, ValueOf(y));
        // The run's end stopped the timer.
        Assert.False(runner.IsOnTimer);
    }
}
