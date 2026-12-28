# Algorithms in the UKS: plan and tracker

Moving the execution of algorithms from ModuleAlgorithm (desktop module) into the UKS as an agent.
An algorithm is made of Thoughts. There is no program counter: an instruction or context block that
fires executes itself, and what it fires executes next.

## How execution works (ModuleAlgorithm, before the move)

The interpreter listens to `UKS.ThoughtFired` and queues the executable Thoughts that fire. Each
pass (a **wave**: one engine tick, 250 ms, or one Step) executes everything queued since the last
pass, most recent first; what they fire executes in the next wave. A task ends at an empty wave.

| Fired Thought | Recognized by | Executes |
|---|---|---|
| Entry point | has a `steps` link to a SeqElement | fires its first step |
| Step | element of a sequence some Thought has as `steps` | fires its value and its next step; at the end, the `retVal` return point |
| Call | a step whose value has `steps` | sets the callee's `retVal` to the next step, fires the callee |
| Assignment | a Link whose type has `setRelationship` (`.!`) | resolves `@` paths, writes the plain link (exclusive types replace) |
| Context block | a non-Link, non-element with children that have `response` | scores each child's `has` tests, fires the best child's response |

## Decisions (2026-12-02)

- Saved XML is upgraded directly (every affected file); no upgrader program is needed.
- Off-to-the-races is controlled by the agent registering which Thoughts it listens to for firing.
- Return points: `retVal` on the callee stays (no recursion, one caller at a time). Hypothesis:
  brain algorithms are largely single-threaded within a subject area (two columns of numbers
  can't be added at once).
- Timing: every agent gets a run-once and a run-on-timer mechanism.

## Phase 0 findings

Baseline: the 34 algorithm and context tests pass. They now also run headless in UKS.Tests
(ModuleAlgorithm.cs is linked there with ModuleBaseStub; ModuleAlgorithmContextStub.cs is gone).
`Tests/ModuleAlgorithmTraceTests.cs` records every task wave by wave, with every Thought fired
during each wave, in `Tests/ModuleAlgorithm.Traces.txt` (13 runs, 615 lines; regenerate with
`UPDATE_ALGORITHM_TRACES=1`). ModuleAlgorithm gained only a `WaveExecuting` event for it.

1. **Waves.** A step fires its value and its next step together, so an assignment executes in the
   same wave as the next step. Decided (2026-12-02): this is the intended rule, not a race. At the
   start of each step the agent gathers everything that has fired; whatever fires during the step
   (the NXT included) has no effect until the next step. That is what the module's queue does now,
   so the recorded trace stays valid.
2. **Data firing.** Writing fires the source, type, target and link (`AddStatement`); creating fires
   the new Thought; sequence editing fires the values placed (`AddSequence`, `CreateFirstElement`,
   `InsertAfter`); `GetAttributes` and `RemoveLink` fire nothing. During a run this fires `p1`,
   `REF`, letters and written links (not executable, so ignored). But writing a statement *about*
   an entry point or a context block fires it, which today starts it running. Registered
   listening (decision above) fixes this.
3. **FollowSequence** walks `alphabet` A..Z (its parameter is unused) and ends with `[a1→REF→^c:Z]`
   in 103 waves; it's the Lab 6 demo 1 shape (main, context block `Responses1`, Continue/Done).
4. Phase 1 cleanup targets: the label comparison `LinkType?.Label == "has"` (context scoring), the
   dotted-label path fallback in `HandleIndirection`, the legacy WRITE/EXIST attribute types and
   legacy NOT.EXIST negation, and the plain-type search written twice (the UKS has
   `GetPlainLinkType`). `ExecuteTask`'s parameter setup uses the spelling helpers and stays in the host.

## Phases

- [x] **0. Baseline:** tests green, per-wave trace recorded, what fires during editing and writing listed.
- [x] **1. Data cleanup:** no data change was needed: Algorithm.xml is the only saved program
      (DemoSound.xml has a `response` Thought but no programs), and it uses no legacy form (no action
      type with an `is` attribute, no dotted operand, no attribute-based negation; every action type
      has its plain type as a parent). So the compatibility code was dead and is deleted: the `is`
      attribute searches in assignments, case tests and `InferCategoryFromCase`, the legacy NOT.EXIST
      negation, and the dotted-label path fallback in `HandleIndirection`. Assignments and case tests
      use the UKS's `GetPlainLinkType`; case tests are found by the `has` type's identity (`CaseTests`);
      the dialog's task completion excludes `variable` by identity. The trace is unchanged.
- [x] **2. Vocabulary:** new `UKS/Agents/Agent.Algorithms.cs` (`AlgorithmAgents`, namespace `UKS.Agents`)
      with `EnsureAlgorithmStructure()`: `Task`, `variable`, link types `steps`, `response`, `retVal`,
      `REF` (exclusive), `@`/`followPath`, `same`/`isEqual`, `Comparison`, `EQ`, `GT`. Its class
      comment describes how an algorithm is built. `CreateInitialStructure` no longer makes the
      algorithm-only Thoughts (`REF`, `@`, `followPath`, `same`, `isEqual`; nothing else used them);
      it keeps what queries use (`has`, `?`, `!`, `??`, `isNegative`, `Comparison`).
      ModuleAlgorithm's `UKSInitializedNotification` calls it instead of its own copy. In
      Algorithm.xml `variable` is now under `Thought`, not `Task`, so the task lists (algorithm and
      sequence editor dialogs, iOS) no longer exclude it by label.
- [x] **3. The agent:** `AlgorithmRunner` in `UKS/Agents/Agent.Algorithms.cs` (public API only):
      `Start(task)` (listens to it, fires its first step), `RunOnce()` (one wave: gathers what fired,
      then executes it; an empty wave ends the run), `RunToEnd(max)`, `RunOnTimer(interval)`/`StopTimer()`
      (locks the store, skips while it suppresses firing), `Stop()`, `Listen(program)`/`StopListening()`,
      `IsRunning`, `ExecutedCount`, `LastExecutedStep`, `LastLinkWritten`, `LastAction`,
      `WorkingLinkLifetime`, events `WaveExecuting` and `Finished`. Registered listening: `Listen`
      walks the program (entry points, every step of its sequences, their assignments, called Tasks,
      context blocks and their responses) and only those Thoughts are gathered when they fire, so
      data a program writes (even about another program) starts nothing. Context selection moved to
      `AlgorithmAgents` as extensions (`SelectBestContextCase`, `ScoreContextCase`,
      `FilterLinksByContext`, `InferCategoryFromCase`, `ContextCaseResult`), with `ResolvePath` as the
      default operand resolver; `ModuleAlgorithm.ContextResolver.cs` is deleted. ModuleAlgorithm already
      delegates (its execution code is gone; it keeps parameters, the `_main` fallback, pacing and its
      old public members as pass-throughs), so the trace test checks the agent: unchanged.
      `UKS.Tests/AlgorithmRunnerTests.cs` (8) covers the runner alone.
- [x] **4. Hosts:** Decided (2026-12-02): when a run ends (empty wave, abort or `Stop`) the runner
      stops listening and stops its timer, so `RunOnTimer` means "until this run ends" (start it after
      `Start`; `IsOnTimer` tells). `Listen` without `Start` stays in effect until that program's run
      ends. ModuleAlgorithm keeps parameters, the `_main` fallback, engine pacing (250 ms) and
      `LastAction` (its own message, else the runner's); `Step()` runs a wave at once (no deferred
      flag); its pass-through members are gone: hosts read `module.Runner` (`LastExecutedStep`,
      `LastLinkWritten`, `WaveExecuting`, `IsRunning`). The algorithm dialog and iOS `AlgorithmApi`
      end single-stepping on `!Runner.IsRunning` instead of matching "TASK COMPLETE";
      ModuleSequenceEditorDlg and iOS `SequenceEditorApi` read `Runner.LastExecutedStep`. UKSWeb:
      each sandbox gets an `AlgorithmRunner` (disposed when the sandbox is discarded; its timer locks
      the sandbox's `Sync`), endpoints `GET /api/runner`, `POST /api/runner/start?task=` (a Task
      without steps runs `TASK_main`), `/run-once`, `/run-on-timer?intervalMs=` (50 to 5000),
      `/stop`; `RunnerState` uses the runner's names and carries no English. A run is stopped before a
      wave once the sandbox reaches its Thought limit. Checked live: FollowSequence on a 50 ms timer
      ends with `[a1→REF→^c:Z]` after 129 executions, as in the trace. No Lab 6 page yet (waits for
      Dockview). Parameters are not offered on the web yet.
      English still set as `LastAction`: the runner (TASK COMPLETE/ABORTED/FAILED, STEP n, STEP n
      CALL, CONTEXT ... JMP) and the module ("Loading knowledge..."); the dialog and iOS also have
      their own status strings. To investigate.
- [x] **5. Docs:** CLAUDE.md (an Algorithms entry; the deleted context stub no longer mentioned), API.md
      (Layers: the runner as the one agent keeping state), ModuleAlgorithm's file comment and class
      summary; the agent's doc comments build in Doxygen without warnings. Also: the sequence editor's
      save (desktop and iOS) holds the store while firing is suppressed, as `ImportTextFile` does.
- [ ] **Open:** English set as `LastAction` (above). The runner keeps its own timer, beside the core's
      `RunPeriodically` (the existing scheduler for agents).
