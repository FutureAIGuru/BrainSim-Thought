# Soft failure: reading what the templates don't cover, and learning from it (design, 2026-12-20)

Status: steps (a)-(d) built 2026-12-20 (first versions); see the end.

## Why

The language can't be hand-coded completely, and people say plenty that isn't grammatical. Today a
sentence is read only if one template covers it exactly, word for word; otherwise the reply is "I don't
understand", the whole transaction is undone, and nothing is kept. Learning happens only when the user
explains (teaching). The goal: a sentence that is almost read is read, with lower confidence, and a
failure leaves enough behind to notice when the same kind of failure repeats, so the system can learn
from input alone.

Spelling already works this way: a misspelled word activates the close spellings
(`ApproximateSequenceSearch`), the best is taken silently above 0.85, asked about above 0.65, and a new
word is guessed otherwise. Sentences have nothing like it.

## Measurement (coverage experiment, 2026-12-20)

`UKS.Tests/InterpretCoverageExperiment.cs` (`INTERPRET_COVERAGE=1`), with a new level L6: known words,
not grammatical, each with the fact a listener would understand.

| Level | Read correctly (L4, L5 judged by hand) | Not read | Read wrongly or stated nothing |
|---|---|---|---|
| L1 known words, known shapes | 29/29 | 0 | 0 |
| L2 known words, new shapes | 11/12 | 1 | 0 |
| L3 one unknown word | 18/18 | 0 | 0 |
| L4 unknown words, new shapes (20) | ~4 | 9 | 7 |
| L5 early-reader English (20) | ~6 | 3 | 8, + 2 pronouns, 1 "Did you mean" |
| L6 not grammatical, known words (16) | 2/16 | 13 | 1 |

### The failures by kind

**A word too many** (a template would match if one word were skipped), L6: "Fido is is green", "Fido
is in the the yard", "Fido, he is green", "Yes, Fido is green", "Fido is green, you know", "Fido is a
dog is green".

**A word missing** (a template would match if a closed-class element were left out), L6: "Fido is in
yard", "The cat is under table", "Cat black", "Dog chase cat", "Fido went the yard", "Fido brown?".
Two of these fail only on a grammar constraint that is hard today: a singular common noun needs a
determiner (`needsDeterminer`/`lacksDeterminer`).

**Word order**, L6: "Where Fido is?".

**Already tolerated**: agreement isn't checked, so "Fido are green" and "Fido chase the cat" read.

**A wrong reading wins**: "Fido in the yard." is read as a described referent (`nounPhrase4`, an input
that is only a phrase introduces its referent), so a new `fido0` is made in the yard. A proper noun
named alone shouldn't make a new thing.

**An unknown verb with no predicate for it**, L4/L5: intransitive verbs and verbs with a place ("Fido
sleeps", "Fido runs in the yard", "The cat sat on the mat", "The dog barked at the cat", "The frog
jumped into the pond"). This is the action family, which has no predicates yet (NESTED_TEMPLATES.md).

**An unknown verb read, stating nothing**, L4/L5: "Fido likes the cat", "Fido found a bone", "I see a
dog", "Mom made a cake", "Look at the cat", "Please close the door" all win as `possessionTemplate`
(the unknown verb fills the possession verb's place) and state nothing. The structure is found
(subject, verb, object); only the relationship type is missing.

**Wrong guesses stored**: "Fido is very happy" (is-a happy, is very), "There is a cat in the house"
(there is-a cat), "The fish swims in the water" (a swim that is a fish), "The dog wagged its tail"
(has.its).

**Shapes not covered yet**: infinitives ("wants to play"), comparatives ("faster than"), ditransitives
("gave the dog a bone"), possessive determiners ("my dog"), imperatives, pronouns without an antecedent
(I, we, you, they, "It is a sunny day"), and "Ten" (asked "Did you mean then?").

## What exists to build on

- **Weighted readings**: a word's readings (close words, guesses, plural guesses) compete inside the
  sentence reading (`Reading`, `ResolveReadings`); readings that guess more lose (`GuessesMoreThanAnother`);
  `Fit` scores a reading by what its relationship types expect.
- **Learning by credit**: templates have weights, a captured template starts plastic at 0.25,
  `Credit` strengthens the winning match tree (RECOGNITION.md phase 8). Prune isn't built.
- **Sequence discovery** (`UKS/UKS.Agents.Sequences.cs`, `SequenceAgents.DiscoverSequenceTemplates`,
  `BubbleSharedSequences`): from a population of sequences, find templates (fixed elements plus class
  wildcards, each wildcard a class of the observed fillers), keeping every member as an `evidence` link.
  Used by ModuleText's phrase templates (`Tests/ModuleTextSequenceBubbleEvaluationTests.cs`).
- **Learning by repetition** (`ModuleVisualInput.ObservePhraseMeanings`): each heard word gets a plastic
  `means` link to each meaning active at the time (weight 0.1); a link is reinforced (+0.1) each time
  both occur together, decays (×0.9) only when one occurs without the other (relevant misses only),
  is pruned below 0.05, and once one meaning passes 0.9 its rivals under 0.5 go. Its comment asks for it
  to become a general UKS process for any link, not only words.

## The mechanisms

### 1. Approximate template matching (the engine)

Walk a template with a bounded number of edits, each costing confidence, as spelling does with letters:
- **skip a sentence word** (a word too many: "is is", "Yes,", "you know");
- **leave out a template element** of a closed class that is no MEANS operand (an article, "to" in
  "went to the yard"; the copula, whose meaning the template supplies): "Fido is in yard", "Cat black";
- **a constraint as a cost, not a filter**: a singular common noun without a determiner;
- later: **two neighbors swapped** ("Where Fido is?").

An exact reading always beats an approximate one; among approximate ones, fewer edits first, then the
usual order (Fit, weight). The match records its edits (which word skipped, which element missing), so the
reading can be reported ("I read it as: Fido is in the yard.") and so a failure record knows what was off.
This belongs in the engine (`RecognitionAgents.Walks`, a `WalkRules` budget), so every stage gets it.

### 2. Partial understanding

When nothing covers the sentence even approximately, keep the largest matches from the left (as
`PhraseFacets` already picks them) as the sentence's **chunk sequence**: "Fido runs in the yard" is
`^nounPhrase w:runs prepositionalPhrase`. The reply says what was understood and what wasn't ("I know
Fido and 'in the yard', but not 'runs'"). Nothing is stated from pieces alone.

### 3. Knowledge in the ranking

`Fit` counts against readings that make nonsense or contradict what is known (a proper noun becoming a
new referent, a verb becoming a thing that "is" a fish).

### 4. Keep enough of a failure to see it repeat

Today an unread sentence is undone with its transaction, so nothing survives a failure. Instead a failure
leaves a record: the sentence's words, its chunk sequence, and its edits or unknown words. Records are
tentative: plastic, low weight, decaying, pruned. They are the population mechanism 5 reads.

### 5. Learn from repetition, without an explanation

- **Templates**: when the chunk sequences of several failures share a structure, `DiscoverSequenceTemplates`
  proposes a template over them (its members as evidence). Approximate readings that repeat the same edit
  ("Fido is in yard", "the cat is under table") propose the template with that element optional.
- **Words**: an unknown word's classes and meanings are plastic links, strengthened by each sentence that
  uses it the same way and decaying when it is used differently: `ObservePhraseMeanings` generalized.
- **Relationship types**: an unknown verb that fills a transitive place ("likes") is a new relationship
  type, stated tentatively (`[fido->likes->cat]`, plastic), instead of nothing.
- A captured template or link competes like any other; credit and decay decide; nothing is permanent.

The common core is one agent: **plastic link learning** (reinforce on co-occurrence, decay on relevant
misses, prune, consolidate), moved from ModuleVisualInput into `UKS.Agents` and used for words' meanings,
words' classes, templates and tentative facts alike.

## Decisions for the user

1. **Where failure records live.** Outside the undo history (kept after the sentence's transaction is
   undone), or as plastic Thoughts in the UKS under working memory that decay. (Earlier: "a log of unread
   sentences ... would need a store outside the undo history: not decided".)
2. **What an approximate reading does.** Act silently with a note above a threshold and ask below it,
   as spelling does ("Did you mean: Fido is in the yard?"), or always ask until the pattern is learned.
3. **Plastic link learning as a UKS agent**: generalize `ObservePhraseMeanings` now (also used by
   ModuleVisualInput), or write the interpreter's own first and merge later.
4. **An unknown transitive verb**: a new relationship type stated tentatively, or keep stating nothing.
5. **Which edits** the first prototype allows: skip a word and leave out a closed-class element
   (recommended), constraints as costs, swaps later.
6. **Missing words that carry meaning**: "Fido went the yard" lacks "to" (no meaning), "Cat black" lacks
   the copula (whose meaning is in the template). Allow leaving out only elements that are no MEANS operand.

## Proposed order

(a) Approximate matching in the engine (skip a word, leave out a closed-class element), with the reading
reported; L6 measured before and after. (b) Failure records and chunk sequences. (c) Plastic link learning
as an agent, used for guessed words and relationship types. (d) Template discovery from repeated
failures. Review after each.

## Decisions (user, 2026-12-20)

1. Keep the learning material with the sentence records, which are never decayed. (The code kept only
   statements that stored something; an unread sentence was undone. It is now kept too, outside the undo history.)
2. Guess mostly; people seldom ask for clarification, and wrong guesses should fade.
3. Plastic link learning is a new agent.
4. An unknown verb: save the verb, get its meaning later.
5. Edits: skip a word, leave out a closed-class element (fine).
6. Only elements that are no MEANS operand may be left out (OK).

## Built, 2026-12-20

**(a) Approximate reading** (`ModuleInterpret.SoftFailure.cs`, `ReadApproximately`). Built in the interpreter, not
the engine (simplest first: a walk step covers input words, and binding, `Lent` and `fills` all depend on that).
When nothing reads a sentence, edited versions of it are read, each through the whole pipeline in a transaction
of its own (undone unless understood, so a failed try leaves nothing): skip a word that is said twice or whose
class `mayBeExtra` (punctuation, reply words, pronouns), put in a base word whose class `mayBeOmitted` (copula,
"to"), relax the determiner rule (`relaxDeterminers` in `Accepts`; tried only if a word `needsDeterminer`). At most
two edits, fewest first, learned edits first. Taken: the first that is understood, a question exactly when the
sentence ends with "?", and guessing no new word's class (an edit and a guess are two uncertainties: "Fido is runs
in the yard"); so a sentence with a new word isn't edited at all. The reply adds "(I read it as "...")"; a kept
sentence records its edits (`skippedWord`, `insertedWord`, `relaxedRule`). Data: BasicWords `mayBeExtra`,
`mayBeOmitted`; reply `approximateReadingState`.

**(b) Failure records.** A sentence still not read leaves, after its transaction is undone, a `SentenceIn` with
`notUnderstood`, its words (a new word made again as a word of no class, as a reply's new word is) and its chunks
(`hasChunks`: from the left, the longest phrase that takes no new word, as a chunk Thought `nounPhraseChunk`
`chunkOf` nounPhrase, so learning never touches the template classes; else the word itself).

**(c) `PlasticityAgents`** (`UKS/UKS.Agents.Plasticity.cs`, `PlasticityRules`): `Hypothesize` (a plastic link at
0.1, or +0.1 if it exists) and `Observe` (reinforce the supported, decay the relevant unsupported ×0.9, prune under
0.05, consolidate at 0.9 by removing rivals under 0.5; a winner stays plastic; knowledge is never changed).
ModuleVisualInput is unchanged. Used for learned edits (`[w:is->learnedEdit->extraWord]`, reinforced each time an
edit is needed, decaying each time the word is read as written in an understood sentence). (A new verb's
relationship was first kept here as a plastic guess; replaced the same day, below: New verbs.)

**(d) Discovery.** After each record, `SequenceAgents.DiscoverSequenceTemplates` over the chunks of all records (2
different sentences at least) gives `discoveredPattern`s (under grammar, not templates: they mean nothing yet) with
a `discoveredClass` for what varies and each sentence as evidence. Derived, so found afresh each time: "Fido runs in
the yard", "The cat sleeps in the house", "Fido jumps in the kitchen" give `nounPhraseChunk ??discoveredClass0(w:run,
w:sleep, w:jump) prepositionalPhraseChunk (3 sentences)`.

**New verbs** (2026-12-20, user: "likes fits a template and looks like a regular verb: why any competitive
learning?"). Competition is for rival hypotheses; a new word in a verb's place has one reading. So it is a verb
(`LearnVerb`, called from `ClassifyUnknownWords`): it keeps its class, means a relationship of its own stated
as any verb's (`likes.!`, the type under `learnedRelationship`: what it is a kind of comes later), and its forms
are made by the rules from the stem they read backward ("likes": like, by sDefault's third person;
`InflectionStems`) and stored as BasicWords stores a verb's (hasPlural = the stem, hasPastTense,
hasPresentParticiple). "Does Fido like the cat?" → "Fido likes the cat."; "Did Fido like the ball?" → "Fido liked
the ball." ("like" was in the store already, a classless word of the replies; it becomes the stem form.)
`possessionVerb` is closed class, so a new verb is never read as a kind of has. A reading that guesses a new verb
and another word's class is not taken (two guesses: "Please close the door"), except a noun after a word that
precedes nouns ("a bone"; `precedesWord`). The sentence stays open to an explanation (`IsNewRelationship`): told
"Fido chased the cat" after "Fido pursued the cat", the verb becomes a phrase word of the taught template and the
facts stated with it move to was.chases (`RetireLearnedVerb`). After an unread sentence, an English sentence naming
what it lacks is read as new, not refused as an explanation (`Align`'s `aboutOther`).

**Measured.** L6 2/16 → 12/16 (left: "Fido in the yard." still a described referent fido0, "Fido is green, you know",
"Where Fido is?", "Fido is a dog is green"). L4/L5, after New verbs: [fido→likes→cat], [fido→found→bone], [dog→ran→boy] stored; the four wrong readings
([cat→climbed→quickly0], [look→at→cat], [please→close→door], [jumped0→into→pond]) and two right ones with a second
guess ("Mom made a cake", "I see a dog") not read, kept for learning. L1-L3 unchanged. Suite time unchanged; an unread sentence
of known words costs up to ~0.8 s of edited readings.

**Open.**
- A verb heard first in another form ("Dogs like cats", "Fido found a bone") gets no forms, and a past heard first
  is a present relationship (found, not was.finds). Doubling rules misfire on some verbs (visit: visitted).
- What a learned relationship is a kind of (an action? entails another?) is not learned yet.
- Discovered patterns have no meaning; one could be given by teaching, or by grounding (ModuleVisualInput).
- Discovery reruns over all records each time (pairs: quadratic in the records).
- Questions and statements that stated nothing still leave no record.
- An edit inside the engine (a walk budget) would let any stage read approximately, and be cheaper than re-reading.
