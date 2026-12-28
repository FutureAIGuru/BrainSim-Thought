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

// The desktop host of the algorithm agent: the dialog's task and parameters, the pacing (one wave
// per 250 ms, or per Step in single-step mode) and status text. Execution is the UKS agent's
// (AlgorithmRunner in UKS/Agents/Agent.Algorithms.cs; UKS/ALGORITHMS.md).

using System;
using UKS;
using UKS.Agents;
using UKS.Helpers;

namespace BrainSimulator.Modules;

/// <summary>
/// Runs a task stored in the UKS with the dialog's parameters, through an <see cref="AlgorithmRunner"/>.
/// </summary>
public partial class ModuleAlgorithm : ModuleBase
{
    // Execution belongs to the UKS agent (AlgorithmRunner, read through Runner); this module supplies
    // the parameters, the pacing (one wave per 250 ms, or per Step in single-step mode) and the dialog.
    private AlgorithmRunner runner;
    private string message = "";
    private DateTime lastCycle = DateTime.Now;

    /// <summary>
    /// Controls whether execution happens one step at a time (true) or at full speed (false)
    /// </summary>
    public bool IsSingleStepMode { get; set; } = false;

    /// <summary>
    /// Runs one wave now (single-step mode).
    /// </summary>
    public void Step()
    {
        if (theUKS is null || theUKS.SuppressFiring) return;
        lock (theUKS) Runner?.RunOnce();
    }

    /// <summary>
    /// The runner executing this module's UKS, created on first use.
    /// </summary>
    public AlgorithmRunner Runner
    {
        get
        {
            if (theUKS is null) return null;
            if (!ReferenceEquals(runner?.Store, theUKS))
            {
                runner?.Dispose();
                runner = new AlgorithmRunner(theUKS);
            }
            return runner;
        }
    }

    /// <summary>
    /// What happened last: the module's own message, else the runner's.
    /// </summary>
    public string LastAction
    {
        get => !string.IsNullOrEmpty(message) ? message : runner?.LastAction ?? "";
        set => message = value ?? "";
    }

    // Fill this method in with code which will execute
    // once for each cycle of the engine
    public override void Fire()
    {
        if (theUKS is null || theUKS.SuppressFiring) return;
        lock (theUKS)
        {
            if (theUKS.SuppressFiring) return;
            Init();
            if (DateTime.Now < lastCycle + TimeSpan.FromMilliseconds(250))
                return;
            lastCycle = DateTime.Now;

            // In single-step mode the dialog's Step runs each wave.
            if (IsSingleStepMode) return;

            // Nothing is listened to until a task starts.
            if (ReferenceEquals(runner?.Store, theUKS)) runner.RunOnce();
            UpdateDialog();
        }
    }

    // Fill this method in with code which will execute once
    // when the module is added, when "initialize" is selected from the context menu,
    // or when the engine restart button is pressed
    public override void Initialize()
    {
    }

    // called whenever the UKS performs an Initialize()
    public override void UKSInitializedNotification()
    {
        // The runner's programs and pending firings may refer to Thoughts the re-initialization deleted.
        runner?.Dispose();
        runner = null;
        theUKS.EnsureAlgorithmStructure();
    }

    /// <summary>
    /// Execute a task with the given parameters
    /// </summary>
    /// <param name="taskName">Name of the task to execute</param>
    /// <param name="param1Value">First parameter value (can be any string)</param>
    /// <param name="param2Value">Second parameter value (can be any string)</param>
    /// <param name="executeImmediately">If true, executes all steps immediately (for testing). If false,
    /// lets the polling loop or single-step execute steps.</param>
    /// <returns>True if execution succeeded, false otherwise</returns>
    public bool ExecuteTask(string taskName, string param1Value = "", string param2Value = "", bool executeImmediately = true)
    {
        if (theUKS?.SuppressFiring == true)
        {
            message = "Loading knowledge; wait before executing a task.";
            return false;
        }
        if (theUKS == null) return false;
        message = "";
        theUKS.EnsureAlgorithmStructure();
        // Starting another task also releases the previous task's working links.
        AlgorithmRunner run = Runner;
        run.Stop();
        // Single-step mode gets longer lifetimes since the user is stepping through by hand.
        run.WorkingLinkLifetime = (IsSingleStepMode ? 60 : 30) * UKS.UKS.CyclesPerSecond;

        // Get or create param1 and param2 thoughts
        Thought param1Thought = theUKS.GetOrAddThought("param1", "variable");
        Thought param2Thought = theUKS.GetOrAddThought("param2", "variable");
        Thought refType = theUKS.Labeled("REF");

        // Process param1
        if (!string.IsNullOrEmpty(param1Value))
        {
            Thought param1ValueThought = GetOrCreateParameterValue(param1Value);
            // Link: param1 -> REF -> param1ValueThought
            param1Thought.RemoveLinks(refType);
            param1Thought.AddLink(refType, param1ValueThought);
        }

        // Process param2
        if (!string.IsNullOrEmpty(param2Value))
        {
            Thought param2ValueThought = GetOrCreateParameterValue(param2Value);
            // Link: param2 -> REF -> param2ValueThought
            param2Thought.RemoveLinks(refType);
            param2Thought.AddLink(refType, param2ValueThought);
        }

        // Get the task thought
        Thought taskThought = theUKS.Labeled(taskName);
        if (taskThought is null)
        {
            return false;
        }

        // A task without steps may have them in taskName_main.
        Thought start = taskThought.GetTargetOfFirstLinkOfType("steps") is SeqElement
            ? taskThought
            : theUKS.Labeled(taskName + "_main");
        if (start is not null) run.Start(start);

        // Execute immediately for tests, or let the polling loop handle it
        return executeImmediately ? run.RunToEnd() : true;
    }

    private Thought GetOrCreateParameterValue(string value)
    {
        if (value.Length == 1)
            return theUKS.GetOrAddCharacter(value[0]);

        Thought valueThought = theUKS.Labeled(value);
        if (valueThought is not null) return valueThought;

        valueThought = theUKS.GetOrAddThought(value, "Thing");
        theUKS.CreateSpellingSequence(value, valueThought);
        return valueThought;
    }
}
