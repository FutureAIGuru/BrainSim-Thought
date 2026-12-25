# Compound relationships and history in the UKS

Status 2026-12-25: **built, except row 7** (`UKS.Compound.cs`, `Answers` in `UKS.Actions.cs`; tests `UKS.Tests/UKSCompoundTests.cs`).
Decisions 1 and 2 were settled 2026-12-25: see the end. The findings below are as they were before.

Built differently from the plan, or found on the way:
- Saving made what was only mentioned a fact once loaded ("Fido thinks Rover is hungry": Rover is hungry), and lost a belief stored in
  the source's place. Fixed: `sThought.isMentioned`. A file saved before this still states them.
- In a text file `[fido->thinks->[rover->is->hungry]]` states that Rover is hungry; a belief is written with the possibility,
  `[fido->thinks->[rover->is.?->hungry]]`.
- `MentionedIn` (public) is what holds a link a Thought is only mentioned in; `GetHistory` (public) is the past, newest first.
- Row 7 is left: the same event told in two places is two occasions as likely as one that moved; which it is needs events of their own.
- The interpreter still asks for the event first when what is asked is attached to it, since that also finds what rules the event out.

Tested on the store alone, with no language: `[fido->thinks->[rover->is->hungry]]`, `[[fido->chases->cat0]->located->yard]`,
and Spot moved from yard to house to yard.

## What works

- Creating both kinds. Saying the same belief again gives the same link. Rover is not made hungry by being thought hungry.
- "What does Fido think?"; "Where?" and "What is in the yard?" when the event itself (the stored link) is given.
- History is recorded: the old place goes into `events` as `was.located`.

## What the UKS can't do by itself

| # | Asked of the UKS | Result | Cause |
|---|---|---|---|
| 1 | Does Fido think Rover is hungry? Who thinks so? | nothing | queries compare a compound target by identity; the one asked with is a new, equal link (`GetLink` does compare the parts) |
| 2 | Who does Fido think is hungry? What did Fido chase in the yard? | nothing | an open part (`??`) inside a compound is never matched |
| 3 | What is said about Rover? | nothing | a link inside a belief is not in `rover.LinksFrom` or `hungry.LinksFrom` |
| 4 | Rover is deleted | Fido still thinks about the deleted Rover | the same missing back reference (the audit now finds these) |
| 5 | Fido and Spot think the same thing | two separate equal links | a compound target is stored as given |
| 6 | Where was Spot? Was Spot in the house? Who was in the house? | nothing | queries never read `events`; its links are not in `house.LinksFrom` either |
| 7 | An event is moved from yard to house | in both, the old at weight 0.5, no history | history skips a source that is a link |

## What the interpreter does instead (ModuleInterpret.cs)

| Interpreter code | Does | Belongs in the UKS as |
|---|---|---|
| `ReportsOf` | tries every Thought in the store, comparing parts | 1, 3 |
| nested event questions in `Execute` | asks for the event, then for what is attached to it | 2 |
| `Remembered`, `Without` ("before") | walks `events` | 6 |
| turning inverse questions around | `believes` asked as `believedBy` | the query: `AddStatement` already turns a statement around |
| `Innermost` | the doghouse, not the yard | a query option |
| `Modalities`, no past for a present question | drops `located.should`, `was.located` | the query's own type matching |
| `FollowsAlongAChain` | what a chain already gives isn't stored | stays for now: it is about being told |
| the verb's report link (`reportsAs`) | data already | content; stays |

## Proposed steps (each with store-only tests first; the interpreter code is deleted as each step replaces it)

1. **Match by parts.** `FindLinks` and the yes/no query compare compound parts by their parts, an open part matching anything.
   Fixes 1 and 2; replaces the nested event questions.
2. **Back references and sharing.** A link used inside another is found from its parts, kept apart from facts so that nothing
   takes it as true; an equal one is reused; deleting a part deletes what was said of it. Fixes 3, 4, 5; replaces `ReportsOf`.
3. **History in queries.** A query for a type that `isHistorical` also reads `events`, newest first; events get history too.
   Fixes 6 and 7; replaces `Remembered`.
4. **Inverses, innermost, modality** in the query.

Steps 1 and 3 don't depend on the decisions below. Step 2 does.

## Decisions

1. **How a belief is stored.** Decided: `[fido->thinks->[rover->is.?->hungry]]`, so Fido's thoughts are Fido's links, and what is thought
   is a link of Rover's, a possibility (`is.?`) that no query takes as a fact. All reports are stored so (says, thinks, imagines,
   suggests, believes, knows); the `...By` relationships are gone (`TurnReportsAround` changes a saved network's). The verb keeps its
   tense: "Fido thought ..." is `was.thinks`.
2. **One shared proposition or one per believer.** Decided: one, whoever thinks it. It goes with the last link that holds it
   (`RemoveMentions`), and deleting it deletes the thinking. The trees show a held possibility (`IsHeldPossible`), not a rule's.
3. **"Fido knows Rover is hungry".** Decided: knowing is the state of Fido's mind about a fact. "Fido does not know that Rover is hungry"
   states that Rover is hungry too (it used to state that Rover is not).
4. **"A dog has legs" after "a dog has 4 legs".** The UKS takes "has" as "has 1", so the vaguer statement displaces the 4 and "How many
   legs does a dog have?" becomes "A dog has legs." Decided and built: a statement a counted one already says changes nothing (`AlreadySaid`).
