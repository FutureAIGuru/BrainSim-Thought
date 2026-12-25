# Sentence memory

Status: step 1 built 2026-12-20; steps 2-4 planned.

## Idea (user, 2026-12-20)

Each input, statement or question, is one record under `Sentence` holding everything: its characters, its
words, every reading and template match, the meanings, which reading won and what came of it. Nothing about
the record is rolled back; what is wrong fades. Later the journaling system goes entirely ("brains obviously
work without it"). An active memory of a few dozen sentences should be enough; faded ones stay, inactive.

## Decisions

- Keep the characters (RAM is plentiful).
- Every input gets sequences of its own (an input is an event; two saying the same words are not one Thought).
- Fading: implement something simple, then tune from what fails. For now decay only shows that it exists:
  nothing reads the weights, nothing is deleted.

## Step 1 (built)

- Core: `UKS.AddUnsharedSequence` (a flat sequence never shared with an identical one), and
  `UKS.ChangeOutsideUndo` (writes inside an open transaction that no undo reverses). Both in
  `PublicAPI.Unshipped.txt`. The second is a bridge until journaling goes.
- `ModuleInterpret.SentenceMemory.cs`: while the input itself is read (`recordingInput`; not soft-failure tries
  or teaching re-reads), its record is written outside the undo history (`AsRecord`): `SentenceIn*`, its own
  character and word sequences, new words (as words of no class), what each word was read as, every match
  (recorded on its words since 2026-12-23), fill and meaning. After the reading, `Remember` adds `hadOutcome` (stated, asked,
  statedNothing, notRead, notSettled), `wonBy` (the winning match), removes words made for readings no word took,
  and fades every earlier sentence (`FadeSentences`: weight x0.98 per input, active at 0.5 or more, about 35
  inputs; the report says how many are active). An undone statement's record stays, marked `undone`.
- What a reading does to knowledge stays undoable: facts, a word's guessed class, a learned verb and its forms,
  referents, and the guesses made from the text (a capitalized word a name, a word's concept:
  `GuessFromTheText`, run after the record).
- "Made while reading this input" (`MadeWhileReading`) replaces `CreatedInCurrentChange` where the question was
  that, not "will the undo remove it".
- Gone: `ForgetReading` (records' readings were deleted once kept), clearing a reused sequence, the character
  stage's `ForgetMatches`, and `RecordFailure` rebuilding a record after the undo (it now marks the input's own).

## Next

- Step 2: soft-failure edits become readings of the same record, not separate sentences (now: the record links
  `readApproximatelyAs` to the edited sentence kept).
- Step 3: fading that matters: a fact's confidence from the sentences supporting it (`readFrom`); restatement as
  evidence, mention as use (keeps a fact alive; not the copula or is-a), contradiction as a miss; losing readings
  fading faster than the winner. Counting inputs rather than time is a known weakness (ModuleSequenceSegmenter).
- Step 4: reading-made guesses fade instead of being undone; statements stop being rolled back; then journaling
  can go.
- Explanations taught through teaching leave no record of their own yet; typed text's capitals are not in the
  characters (lowercased).

2026-12-25: what a match means (`[match->means->fido]`) is not kept: the links are removed after each input and when a saved
network is initialized (`ForgetMatchMeanings`). Nothing read them again, and they hid what else points to a concept. The matches
and their walks stay, so a sentence's meanings can be bound again (`GetMeanings`); a fact has `readFrom` its sentence.
