# ModuleInterpret design review (2026-12-23)

Why: coverage grows one construction at a time, and the language categories, flags and intermediate
structures have grown "in peculiar directions" (the user), a side effect of solving specific problems
instead of general ones. This document checks the code against the design and records the decisions.
Phases 1-4 below are restructuring only: every reading must come out as before.

## The model

The original picture: **language, words, sentences, templates**, with meanings in the UKS.

1. **Words**: a spelling names a word; the word is-a a class; its forms come from rules; it means a
   concept (or nothing, if it is a function word).
2. **Templates** (phrases included; one kind): a sequence of literal words and classes. A template is-a
   a class, so it stands where a word of that class does, and it has a meaning pattern.
3. **Composition**: a template's meaning is built from its parts' meanings; words filling no slot of the
   pattern modify its relationship (tense, modality, negation).
4. **Choice**: among readings, the more specific first, then the one fitting what the UKS knows
   (expectations), then the stronger (learned weight).
5. **Acting**: everything is a query (below). A noun phrase refers to a thing.
6. **Sentences**: the boss. A sentence holds its words and every reading of them, and is the recent
   history used for context and antecedents.

Everything else (meanings, rules, exclusivity) is ordinary UKS knowledge.

## Decisions

| # | Decision | By | Phase |
|---|---|---|---|
| D1 | Sentences stay (recent history, later context and antecedents) and move back up to LanguageElement | user | 1 |
| D2 | A phrase is a template. Specific beats general, so `isIdiom` goes; the idiom classes become plain phrases of their part of speech | agreed | 1 |
| D3 | The sentence is the boss. There are no `templateMatch*` Thoughts: a match is the `fills` links of one template over one span, each carrying its start and end | user | 2 |
| D4 | Keep every reading on the sentence (losing ones too); memory is cheap | user | 2 |
| D5 | Recognition is one matcher (activation search), not a separate walker beside the UKS search | user | 3 |
| D6 | Recognition and meaning are one pass: a template matches when its parts have meanings, and its meaning is built as it matches | proposed | 4 |
| D7 | Everything is a query. A statement is "can you add this?" (OK / I already know that / it conflicts). A question is true/false, or what-X: what color, where = what-location, who = what-person, when = what-time, why = what-evidence, how = what-steps, how many = what-count | user | later |
| D8 | Every noun phrase refers: "the cat" is the one in context (found, else made: cat0); "a cat" is a new one (after "is": a class); a plural or general statement is the kind | proposed | later |
| D9 | Adverbials ("after the ball", "in the garden", "while running down stairs", "in a fit of panic") are optional parts around the core clause: any number, at the front, the end or between subject and verb; each relates to the core event | user | later |
| D10 | Don't run the full headless suite routinely; use a small smoke subset | user | all |

## How a sentence is read today (InterpretOnce)

| Step | What it does | In the model? |
|---|---|---|
| 0 | the sentence runs in a transaction, undone unless a statement stored something | no: goes with journaling |
| 1 Words | characters, then words; extra readings per word (close spellings, plural guesses, new words), and words made for guesses at once | yes: the input sequence |
| 2 Recognition | `RecognizeByWalking`: every template from every word, round after round, until nothing new (then lone guesses at clause starts, then clauses, then other lone guesses); a `templateMatch*` Thought per match | yes: "match every portion, repeat" |
| 2a-2d | guess unknown words' classes; keep one reading per word, deleting words made for the others; refine guessed nouns; one phrase facet per word (display only) | 2a-2c patch over guessing in the store; 2d display only |
| 3 Meanings | `GetMeanings`: a second loop over the same matches, walking each template again; `fills`/`inMatch` links; bind patterns; corrections (lent tense, timeless is-a, `lendsToEvent`, statement to query, referent descriptors, stale meanings replaced) | yes, but a second pass; the corrections are patches |
| 4 Competition | `CoveringMatches`: whole-sentence readings ranked (guesses, then Fit, then weight); losers' meanings dropped | yes |
| 5 Act | antecedents; query or statement; `Execute` (referents, nested facts, write or ask, already follows, past) | yes |
| 6 Learning | credit down the match tree; provenance | yes |
| 7 Reply | answer, "I don't know", reasons; failed yes/no questions kept open | yes |
| 8 After | soft failure reads again with edits; the sentence record; fading | partly |

Where matching ends and meaning starts: the end of the loop in `RecognizeByWalking`
(`UKS/UKS.Agents.Recognition.cs` ~594); `ModuleInterpret.cs` ~297 then calls `GetMeanings`, which
binds a meaning for every match, losers included, before `CoveringMatches` picks the winner.

## Matches: what a `templateMatch*` holds

| Kind | Links | Needed |
|---|---|---|
| character (stage 1: letters to a word) | `startsMatch`, `endsAt`, `matchOf` (the word), `yields` (the word, or weighted alternatives: 's → 's, is, has) | only until the word sequence is built; copied to the word as `alternativeValue` |
| word (stage 2: words to templates) | `startsMatch`, `endsAt`, `matchOf`, `yields` (the template again), `means`, `matchPart` (its inner matches) | span, template, parts and meaning are needed while reading |

The same reading is on the sentence's words again: `fills` (word → template element, so also the
template), `inMatch` (which match), `matchesTemplate` (derivable), the phrase facet (display only),
`alternativeValue`. Redundant (D3). What only the match identity gave: rival readings during reading,
inner meanings while binding, and which copy of a template nested in itself ("the cat in the kitchen in
the house": cat fills the subject element twice). A start and end on each `fills` link settle all three.

## Phase 0 finding: the UKS activation search vs. the walker

Probed with a throwaway program (scratchpad `searchprobe`): templates `^??.article ??.noun`,
`^??.article ??.adjective ??.noun`, `^??.article ??.noun ??.verb`, `^??.verb.presentParticiple`,
`^??.nounPhrase ??.verb ??.nounPhrase`, `^??.verb ??.adverb*`; options mustMatchFirst, allowWildcards,
allowTrailingInput; searched from each word.

What works: seeding by activation. A word activates the stored elements holding it, and the class
wildcards its classes have; "the black dog" finds both `article adjective noun` and `article noun`
(black is also a noun); unknown words may fill open word classes (built in).

Gaps (all confirmed):

1. **No span.** A result is the stored sequence and a confidence, not where the match ends; one result
   per template (results are grouped by sequence), so a template matching at two ends is one result.
2. **Incomplete matches come back.** Confidence is input length / template length, capped at 1, so with
   trailing input a complete match and a partial one can't be told apart (`article noun verb` from
   "the cat" at the end: 0.67; `verb adverb*` from "chases" alone: 0.5).
3. **A wildcard's classes are OR'ed.** "chases" matches `??.verb.presentParticiple`; and an input
   word's inflection is on the sentence element, not the word, so the search can't see it anyway.
4. **No recognized phrase as a value.** `^??.nounPhrase ??.verb ??.nounPhrase` doesn't match "the dog
   chases the cat". The only mechanism (`alternativeClass`) takes one value per run of elements, not
   every overlapping reading.
5. **Any-number wildcards work only one way.** `is*Wildcard`/`is+Wildcard`/optional are handled when the
   query is the pattern (`ExactWildcardPatternMatches`), not when the stored template has them: in the
   activation path each stored element takes exactly one input element.
6. The search returns the input sequence itself (it is stored too) unless `matchClass` filters it.
7. The core names language concepts (`unknownWordType`, `wordType`) in `SequenceElementMatches`.

So the search finds which templates could start at a word; the walker does everything after that (spans,
every end, inflection, phrases as values, rules). For D5 there must be one matcher. The choice for
phase 3: extend the core search with a span mode (every (template, start, end); complete matches only;
an element's classes AND'ed and its required inflection checked from the input element; recognized
matches at a position as values that skip to their end; stored any-number wildcards), then delete the
walker, or move the walker's logic into the core search, replacing its wildcard path. Either way the
core gains a public method (PublicAPI.Unshipped.txt) and the user sees it first.

## Inventory

Marks: **keep**, **derive** (follows from the model; the flag goes), **merge** (one rule replaces
several), **remove**, **review** (decide case by case).

### Categories under languageElement

| Category | Holds | Mark |
|---|---|---|
| lexicon | word, wordType (33 classes), wordForm | keep (words) |
| morphology | inflection, inflectionRule, backwardPreference, letterClass, letterRole | keep (words' forms) |
| grammar | templates, phrases, 22 template roles | keep (templates); phrase vs template: merge (D2) |
| workingMemory | Sentence, templateMatches, readingOutcome | Sentence: move up (D1); templateMatches: remove (D3) |
| queryMeaning | how, howMany, what, when, where, who, why | merge into "what + a class" (D7) |
| answerMeaning | affirmative, negative | review with D7 |
| functionMeaning | assurance, comma, do, pronounAntecedent, reflexiveAntecedent, sceneOpening, storyOpening, suddenness, to | remove the placeholders (a function word means nothing); review the antecedent stand-ins |
| replies | reply phrases per state | review: a reply is a sentence meaning a state |
| recognitionStage | the engine's stage data | review: machinery, not language |

### Properties (hasProperty)

Facts about words — keep: `closedClass`, `isDefinite`, `needsDeterminer`/`standsBare`,
`agreesInNumber`/`agreesWithSingular`/`agreesWithPlural`, `isSharedAcrossLanguages`.

Facts about meaning (UKS knowledge) — keep: `isExclusive`, `isTransitive`, `isTimeless`,
`isCommutative`, `recordsHistory`, `isHistorical`, `setRelationship`/`isPossible`, `isWildcard`.

Switches for the code — the drift:

| Flags | What it really is | Mark |
|---|---|---|
| `isIdiom` | specific beats general | remove (phase 1) |
| `asksQuestion`, `asksReason`, `asksForValue` | the meaning is a query; what-evidence, what-X | derive (D7) |
| `describesReferent`, `introducesReferent`, `namesReferent` | a noun phrase refers; "the" finds, "a" makes | merge (D8) |
| `lendsInflection`, `lendsMeaning`, `lendsToEvent`, `carriesAgreement`, `isModifier` | words filling no slot modify the relationship; the head's inflection goes up | merge |
| `readsOnly`, `saysOnly` | a template's meaning doesn't account for all its words | derive: templates work both ways |
| `meansRelationship`, `staysOpen`, `unasserted` | nested-template machinery; "unasserted" belongs to verbs like want | review |
| `joinsClauses` | follows from the class (conjunction, subordinator, punctuation) | derive |
| `distributes` | what "and" means | derive |
| `mayBeExtra`, `mayBeOmitted` | soft-failure knobs | review: learnable? |
| `lacksDeterminer`, `isBound` | each patched one case | review |

### Link types

| Group | Types | Mark |
|---|---|---|
| wordLink | spelled, means, standsFor, inLanguage, writtenAs, hasInflection | keep |
| morphologyLink | addsMeaning, addsWord, baseEnding, derives, formEnding, formsInflection, impliesClass, inflects, lacksInflection, marksInflection, readsBackward | keep |
| grammarLink | hasWords, expectsSource, expectsTarget, precedesWord, precedesWordStartingWith, followsWord, modifiesRelationship, actsOn | keep; `modifiesRelationship` merges with the lending flags |
| meaningLink | conditionalOn, conjoinedWith, assuming, namedAs, referentDescriptor | review with D7/D8 |
| readingLink | fills, inMatch, matchesTemplate, alternativeValue, inflectedAs, hasCharacters | fills: keep, gains start/end (D3); inMatch, matchesTemplate: remove |
| matchLink (engine) | matchOf, startsMatch, endsAt, yields, matchPart, rewrittenAs, hasHead | remove with the match Thoughts (D3); what is still needed moves to `fills` |
| provenanceLink | readBy, readFrom, statedBy, guessedWord | keep |

### Code (lines)

ModuleInterpret.cs 1462, Recognition 870, Generation 789, SoftFailure 562, Teaching 491, Knowledge 408,
Reference 395, Replies 206, Answers 201, Report 179, SentenceMemory 134, Explanation 122, Spelling 91,
Pronouns 88, Learning 38: 6,036 lines, plus the engine (`UKS/UKS.Agents.Recognition.cs`).

### Templates

72 in Templates.txt (about 40 whole-sentence shapes, about 30 parts) and 11 phrases in BasicWords.txt;
19 in TemplatesFR.txt. Nine of the shapes pair one kind of modifier with one position (time, discourse,
place, recipient, condition; front or end): D9 replaces them.

## Phases

0. This document; the search probe. **Done.**
1. D1 (Sentence placement) and D2 (`isIdiom` → specific beats general; idiom classes; a literal word's
   inflection lends to the meaning). **Done** 2026-12-23: Sentence is under languageElement; `isIdiom`,
   `IdiomsLessThanAnother`, `IdiomWords`, `HasIdiomWithin` are gone; `Preferred` asks `LiteralsLessThanAnother`
   (a rival reading more of the words as literal words, by set inclusion, computed with the guessed words
   in one walk, `WordsRead`); a literal element takes any inflection (`Accepts`) and lends it (`Lent`);
   BasicWords' `prepositionIdiom`/`verbIdiom` are `multiWordPreposition`/`multiWordVerb` (renamed, and the
   flag removed, in saved networks). MRS readings unchanged.
2. D3/D4: matches on the sentence, in both stages. **Done** 2026-12-23. A match is the link
   `[[first word → startsMatch → template] → endsAt → last word]` (AddLink keeps one link per source, type
   and target, so the span hangs on the link from the first word to the template; the endsAt link is unique
   per template, start and end and holds yields and means). The walk is `fills` links from each word or
   inner match to the pattern element it fills, tagged `inMatch` the match (`RecordWalk`, `FillersOf`):
   a fills link is shared by every match its filler is in that way, one tag per match, so "start/end on the
   fills link" is the tag to the match. Parts are derived (`Parts`, `MatchTree`); `matchOf`, `matchPart`,
   `matchesTemplate`, the phrase facets and `templateMatches` are gone (old match Thoughts deleted from saved
   networks on load; `TemplatesCovering` works out a word's templates for the report). Removing a match
   removes what hangs on it first (`RemoveMatch`): deleting a link that points to a sequence's first
   element deletes the sequence (Thought.Delete), which the old `templateMatch*` deletion could trigger.
3. D5: one matcher by activation (the choice above).
4. D6: recognition and meaning in one pass.

Later, as their own design discussions: the flags marked derive/merge/review, D7, D8, D9, the recipient
over-reach, pruning the test suite.

**Checks**: a smoke subset (proposed: ModuleInterpretStoryTests, ReferenceTests, TeachingTests,
WordStageTests, RoleTests), the MRS suite as a reading comparison (same readings = pass), the WPF
suite only when the app is closed. No TinyStories, no full headless suite, no commits.
