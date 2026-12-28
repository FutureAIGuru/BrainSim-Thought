# Recognition: one engine for every stage

Plan and status of the recognition engine (`UKS/Agents/Agent.Recognition.cs`, `UKS.Agents.RecognitionAgents`).
Direction decided 2026-12-16; phases 0-2 done the same day.

## Objective

To be neurally plausible, recognition must be essentially code-less. Every stage of recognition is the
same act: an input sequence is matched against a set of templates, and what is recognized lands
somewhere. A stage is therefore fully described by data:

- **the input sequence** (characters, phonemes later, words, meanings),
- **the template set** (a class whose descendants have patterns),
- **where the result lands** (the next stage's input, the same stage's input again, a UKS operation,
  or output).

The engine is the only code. It knows no language: it reads structure and properties only. The
interpreter (`ModuleInterpret`) becomes a host that names the stages; sequences could later define the
stages too, but for now C# runs them in order. Relabeling (dog0 → rover) stays in C#: it is a UI feature,
since no neurons are labeled.

## Stages

| Stage | Input sequence | Template set | Result lands |
|---|---|---|---|
| 1 Words | characters, `c:sp` between words | each word's spelling (bounded by `c:sp`); later clitics (`'s`, `n't`, `'d`), inflection rules, punctuation | the elements of the word sequence, with modifiers; a rule's stem back into stage 1 |
| 2 Sentence | words (with facets) | phrases, clauses, sentence templates | the match's meanings; back into stage 2 (phrases within phrases) |
| 3 Action | the winning meanings | action templates keyed by relationship-type properties | UKS operations (write, query) |
| 4 Answer | result relationships | the same templates reversed; reply phrases | words, then stage 1 reversed, then output |

Speech replaces only stage 1's input (phonemes for characters); stress and intonation are modifiers, as a
capital letter or `?` is. Emphasis is an unavoidable modifier.

## The engine

1. **Stage as data.** A stage is a Thought: `usesTemplates` (the template class), `patternLink` (how a
   template links its pattern: `spelled` for words, `hasWords` for sentence templates), optionally
   `boundedBy` (a boundary element: `c:sp`) and `resultLink` (what a template yields: none = the template
   itself, as a word is the result of its spelling; `means` = its meanings).
2. **Matches are recorded on the input** (2026-12-23; until then Thoughts of their own, `templateMatch*`): the
   first input element `startsMatch` the template, and that link `endsAt` the last input element; the endsAt
   link is the match. The walk it was read with is `fills` links (input element or inner match to pattern
   element) tagged `inMatch` the match (`RecordWalk`). Its results are `yields` links, weighted.
3. **Candidates by activation.** In a bounded stage each run between boundaries is looked up by the UKS
   activation search (as `FindWordsBySpelling` did), never by walking every template. Unbounded stages walk
   templates (today's interpreter); activation there is later work.
4. **Elements**: a literal, a member of a class (a wildcard's non-wildcard parents, any of them), or a match
   of a class; repeated until nothing new is found. Later: optional elements, runs of any length
   (`is+Wildcard`, for stems), required modifiers, binding by role.
5. **Weighted results.** A match can have several results (`'s`: possessive marker by default, `is`,
   `has`). They travel as weighted VLU facets on the next stage's input element; a higher template selects a
   facet by the class it expects, weights break ties.
6. **Competition and feedback.** A reading's score combines its parts; the reading chosen at the top settles
   the lower readings, and those not used are dropped. Credit flows down the winning match tree; a default
   that keeps losing in one context makes a more specific template, not a global weight change.
7. **Both directions.** The same templates generate (meanings → words → characters), which also gives the
   forward check ("goed" is not read as go + past, since go forms went).

## Phases

Each phase ends with all existing tests passing (baseline 2026-12-16: headless `UKS.Tests` 702/703, the
one failure the long-standing `UKSMultiThreadTests`; WPF `Tests` 497 passed, 1 skipped).

- **0** This document and the baseline. *Done.*
- **1** Engine skeleton beside today's code: stage data, match records, bounded lookup by activation,
  unbounded walk with literal / class / match elements to a fixpoint, weighted results. Small-data tests
  (`UKS.Tests/RecognitionAgentTests.cs`). *Done.*
- **2** Word stage: the input sentence becomes a `c:` sequence (`c:sp` between words: `GetCharacterLabel`
  maps a space to `c:sp`), held by the sentence Thought (`hasCharacters`); the stage's templates are the
  words' spellings, bounded by `c:sp`; each recognized word replaces the exact-spelling lookup in
  `GetSequenceFromText`. Tokenizing, contractions, regular plurals and spelling correction remain as
  fallbacks until phases 3-4. *Done* (`UKS.Tests/ModuleInterpretWordStageTests.cs`; after it headless
  709/710, WPF 497 + 1 skipped, same running time). Still code: `Tokens` (splitting, punctuation,
  lowercasing) and `CapitalizedWithin`, which become stage-1 templates and modifiers in phases 3-4.
- **3** Weighted multiple results: a clitic template (`'s` → possessive marker, is, has) as facets; the
  sentence recognizer selects by class. Retires `Contracted` and `ModuleInflect.Contraction`. *Done*
  2026-12-16 (headless 716/717, WPF 497 + 1 skipped). As built:
  - The engine's stage data gained `alternativeLink` (BasicWords: `standsFor`; a template that stands for
    anything yields those, weighted, instead of itself) and `attachedBy` (`isBound`: a run no template
    matches whole is read as a host plus a bound template that ends it). `Pieces` gives the reading piece
    by piece.
  - BasicWords: `boundForm` (closed class, `isBound`); `w:'s` stands for itself (1), `w:is` (0.6), `w:has`
    (0.3); `w:'` (dogs') stands for `w:'s`; `w:n't` for `w:not`; the stored contractions stand for word
    sequences (`[w:can't->standsFor->^w:can w:not]`, cannot, won't).
  - The alternatives go on the sentence word as weighted `alternativeValue` links, not as extra VLU links:
    the UKS activation search starts from a value's VLU links, so a VLU facet `w:is` would make a later
    "Fido is ..." match the stored "Fido 's ..." sequence. The sentence recognizer reads a word's values in
    order (`ValuesOf`, `ValueFor`: in `Fillers`, `TakesWord`, `FilledValues`, `Lent`).
  - "Fido's outside" now means fido is outside; "Fido's collar" stays possessive. `Contracted` is gone;
    `ModuleInflect.Contraction` stays for the Inflect dialog and its tests until phase 4. Change: an unknown
    host now takes n't too ("glorpn't": glorp + not).
- **4** Rules on characters: runs of any length; a result re-entering the stage; inflection rules as word
  templates; spelling correction as approximate matching. Retires `RegularPluralOf`, `PluralGuessOf`, the
  re-read loop and ModuleInflect's matching engine. Split into steps:
  - **4a** *Done* 2026-12-16 (headless 717/718 with the known failure, WPF 497 + 1 skipped). A rewriting
    stage (`rewriteLink`, `reentersStage`; `RecognizeSpan`, `RewrittenAs`): a template's pattern is matched
    at the end of a span with its wildcards bound by reference (the run of any length is implicit: whatever
    precedes the pattern), and the rest plus the template's rewrite is looked up whole by another stage,
    without storing anything. ModuleInterpret's `inflectionStage` is Inflections.txt as data: templates
    `inflectionRule`, pattern `formEnding`, rewrite `baseEnding`, results `formsInflection` (inherited:
    results of a stage's `resultLink` are the template's UKS attributes, so `formsInflection.not`
    overrides), reentering `wordStage`. `RegularPluralOf` reads a piece through it; the forward check (the
    rules run forward from the noun give the spelling back) still calls `ModuleInflect.Forms`, which is
    generation and moves in phase 6. `ModuleInflect.Analyze` is no longer used by the interpreter (its
    dialog keeps it). Stage matches are now kept apart: `Runs`, `Pieces` and clearing look only at the
    stage's own templates.
  - **4b-4d** *Done* 2026-12-16 (headless 719/720 with the known failure, WPF 497 + 1 skipped).
    - 4b: the engine's `Rewrites(stage, start, end)` gives every way a rewriting stage reads a span,
      recognized or not, the more specific template first (a template before its ancestors, then the
      longer pattern). The interpreter's `PluralStems` keeps plural rewrites nothing recognizes that
      survive the forward check (`ModuleInflect.ApplyRules`, generation), ordered by the rules' data
      (`readsBackward` avoided last, then rule before ancestor, then longer form ending): unknown plurals
      (`PluralGuessOf`) and misspelled plurals (`CloseWords`) no longer call `ModuleInflect.Guesses`.
    - 4c: a typed word no word spells has readings (`Reading`): close words (by confidence), then a new
      noun's plural, then a word of its own. The first is the element's value, the others weighted
      `alternativeValue` links carrying their own inflection (`InflectionOf(word, value)`). A place in a
      template takes the first value that fits (`TakesValue`: a new word read with an inflection fits only
      a class the inflection `inflects`, so a new noun's plural fills only a noun's place). After
      recognition `ResolveReadings` makes the element the value the whole-sentence reading took
      (`ValuesRead`) and deletes the words made for readings not taken (`Forget`). The re-read loop
      (`notPlural`, `RefusedPluralGuesses`) is gone: "Fido glorps Rover" is read once.
    - 4d: spelling correction is the close-word readings. "Did you mean" is asked only if the reading
      taken is a doubtful correction (under 0.85, or another close word as sure), or if nothing reads
      the sentence and the closest word is doubtful; a close word no place takes is not asked about
      ("Fido is wet": went fits nowhere, so wet is a new adjective; before, it asked or read "went").
      `CorrectedSpelling` is gone; `GetSequenceFromText` alone no longer asks.
    - Left: the close words still come from `ModuleWord.FindWordsCloseTo` (the UKS approximate search, not
      a stage of the engine); a value is taken by class only, so a close word that fits a place's class but
      not its other checks (a singular count noun with no determiner) hides the new-word reading there; an
      element whose value changes keeps a stale `SequenceCache` entry; a forgotten word's spelling sequence
      stays, owned by nothing.
- **5** The sentence stage onto the engine; the language checks in `Fillers` become data, one at a time.
  - **5a-5c** *Done* 2026-12-16 (headless 721/722 with the known failure, WPF 497 + 1 skipped, same
    running time). The walk is the engine's (`Walks`, `WalkStep`): ModuleInterpret defines `sentenceStage`
    (templates `languagePattern`, pattern `hasWords`) and its recognition, meanings, classification and
    guess counting all walk through it. What the interpreter still decides is passed as `WalkRules`,
    each to become data: `TakesInput` (whether an element takes a word itself) and `Prefer` (the order of
    readings of the same words: Fit, then weight). Already data: a phrase fills its head's class (stage
    `headedBy` → `headRole`; `FillsClass`, the head recorded on the match as `hasHead`, replacing
    `FitsClass`/`Head`), and an element's inflection is a modifier it requires, not a class (stage
    `modifierClass` → `inflection`; `ClassesOf`, replacing `ElementClasses`' own filter).
  - **5d-5f** *Done* 2026-12-16 (headless 723/724 with the known failure, WPF 497 + 1 skipped). More
    stage data:
    - 5d/5e `StageValues`: an input element's other values (`valueLink` → `alternativeValue`, strongest
      first) and the modifier each is read with (`modifierLink` → `inflectedAs`, on the element for its own
      value, on the link for another); a guessed value (`guessedValue` → `unknownWordType`) fits only an
      element whose classes are all `guessableAs` (`wordType`) and none `closedProperty` (`closedClass`),
      and, if its modifier `restrictedBy` (`inflects`) names a class, only that class; required modifiers
      checked per value. Engine: `Takes`, `ValueTaken`, `ValuesOf`, `ModifierOf`; the interpreter's
      `TakesWord`/`ValueFor`/`ValuesOf`/`InflectionOf(word, value)` call them, and `TakesValue`,
      `HasRequiredInflection` are gone.
    - 5f `StagePasses`: the fixpoint loop is the engine's (`Recognize` with `WalkRules` and
      `lookForClauses`): templates directly under `spanningClass` (`template`) read the whole input; if
      nothing covers it, a second pass lets templates of a `clauseClass` (`clause`, `questionClause`) read
      clauses between elements with the `joinedBy` property (`joinsClauses`); a lone guess is deferred
      (after a joining element: before the clause pass; elsewhere: last) and dropped if a match reads it.
      `GetTemplates` now only calls it and links covered words (`matchesTemplate`) for the report; its own
      loop, `RecordMatch`, `ClauseStarts`, `IsCovered`, `IsLoneUnknownWord`, `IsReadInAMatch`, `ByWeight`
      are gone. "Covered" is now a match from first to last word (it was a template linked from every
      word, which two adjacent matches of one template also satisfied); no test changed.
  - Left as the interpreter's (`WalkRules`): `Accepts` (an inflection that adds meaning only in a `means`
    operand unless lent; a singular common noun not where no determiner is) and `Prefer` (Fit, then
    weight). Still structural: "a sentence template is a direct child of `template`" is also read by
    generation, teaching, `CoveringMatches` and `PhraseFacets`.
- **6** Generation onto the engine (both stages reversed).
  - **6a** *Done* 2026-12-16. The rewriting stage forward (`Produce`): from the top of the template tree,
    the template yielding the result whose rewrite ends the values (none: any), the longer of matching
    siblings, down to the deepest; its rewrite replaced by its pattern. The interpreter spells a regular
    plural (`FormByRule`: no stored form, not closed class, the class takes it, `TakesInflection` from
    `inflects`/`lacksInflection`), checks a plural it read, checks unknown-plural guesses, and joins a
    possessive to its host ("dogs'") with it. ModuleInterpret no longer has a `ModuleInflect` (`inflector`):
    it shares only Inflections.txt; ModuleInflect stays for its own dialog and tests.
  - **6b** *Done* 2026-12-16 (headless 725/726 with the known failure, WPF 497 + 1 skipped). The sentence
    stage reversed: `BindMeaning` (a template's meaning bound to a fact by reference; a fixed type agrees
    if it is the fact's or the UKS's set action of it), `Unfold` (a pattern lazily, the host giving the
    ways to fill each element), `Express` (the spanning templates in order, those allowed to say, each
    meaning that binds). `Generate` and the referent phrases use them; the interpreter's `Unify` and its
    recursive `ExpressTemplate` are gone (`WaysToSay` is one element's ways).
  - Still the interpreter's in generation: which words and phrases say a concept (`Express`, `Choose`,
    `WordsExpressing`: articles, the question's nouns, free choices only when nothing does without them,
    a phrase containing its own class or modifying the relationship never offered), the word order
    constraints (`FollowsWordOrder`, `AgreesInNumber`) and `Format`. As in recognition, these become data
    one at a time; the forward word stage (a word's spelling as its characters) is still `Spelling`.
- **7** Action templates for `Execute`'s special cases; referents as query results with "new instance" the
  low-weight default; reply strings as phrases meaning state concepts.
  - **7a** *Done* 2026-12-16. An action stage (`actionStage`: templates under `actionTemplate`, pattern
    `actsOn`, a relationship pattern) and `MatchMeaning`: the templates a meaning fits (wildcard operands
    by class, nested patterns, a type in the same mood whose ordinary type is it or under it), the most
    specific type first, the pattern-less default (`applyAction`) last. `Execute` asks it which action to
    take: `ruleAction` (conditionalOn.!), `assumingAction` (assuming.?), `namingAction` (namedAs.!),
    `classifyingAction` (is-a.!: joining a described kind, or a proper noun as a name), `wordFormAction`
    (hasInflection.!). What each action does is still the interpreter's code.
  - **7b** *Done* 2026-12-16. Replies are phrases under `reply` that `means` a state (under `replyState`),
    written as character sequences (`writtenAs`; a `capitalMark` before an uppercase letter, a role under
    `replyRole` where a sentence, word or name is put in). `Reply(state, fills)` finds the phrase by its
    meaning and writes it out; the explanation frames ("because", "if", "but", "No, ...") and the joining
    "and"/"or" are replies too. Every answer in the dialog is now data (the diagnostic report is not).
    The core's period character is `c:dot` (a dot in a label composes meaning).
  - **7c** *Done* 2026-12-16 (headless 732/733 with the known failure, WPF 497 + 1 skipped). A referent's
    readings (`ReferentReadings`): each thing a query for the description finds (`GetAttributes`, as any
    query), weight 1, and in a statement a new one at the weight of `newReferentReading` (0.3, data). The
    strongest is taken (`Referent`); a tie between found things is "I can't tell which"; the new one is
    made only when taken. Behaviour is unchanged; raising the default's weight makes every description
    new. Still code: the query itself (constraints, inverted possession, groups, the class fitting).
- **Left after 7**: what each action does (`Execute`'s branches, `WriteRules`, `Name`, `JoinKind`) is
  still code chosen by data; the referent query is not yet a UKS query with a wildcard source.
- **8** Learning on the match tree; teaching as template induction.
  - **8a** *Done* 2026-12-16 (headless 733/734 with the known failure, WPF 497 + 1 skipped). Learning is the
    engine's: `Capture` (weight `CapturedWeight` 0.25, plastic), `Strengthen` (halfway to 1; plastic cleared
    past `ConsolidationWeight` 0.8; a weight of 1 or more is left alone), `RecordParts` (the inner matches a
    match's walk took, as `matchPart` links: the interpreter records them in `GetMeanings`; since 2026-12-23
    `RecordWalk`'s fills links, the parts being the inner matches among the fillers), `MatchTree`,
    and `Credit`: a successful winning reading strengthens every template in its match tree once, the
    phrases inside it too; losers are untouched. The interpreter's own `Capture`/`Strengthen` are gone.
  - **8b** *Done* 2026-12-16. Teaching's last step is the engine's `Induce(stage, template, pattern,
    results, resultLink)`: the pattern (role elements and literal words) linked by the stage's patternLink,
    the meanings stored as the text format stores them (a link of their operands, nested first), captured.
    The interpreter still decides which words stand for which operands (`Units`, `Align`) and keeps the text
    of the definition for the report. The sentence stage names no resultLink (the interpreter binds
    meanings), so the interpreter passes `means`.
  - **8c** *Deferred* (user, 2026-12-16). A default that loses in one context makes a more specific template
    (`'s` possessive by default, `is` in "Fido's outside"). Decided: the specific template is captured on the
    first encounter and left to decay if it doesn't win again. Open: the context. One neighbouring word
    is not enough ("Putin's outside influence over the Americans": the next word is "outside", yet `'s`
    is possessive), so this waits for the feedback design (the whole reading settling the lower ones, with
    credit), and whether a general default's weight ever changes needs a larger corpus of more complex
    language to find out.
- Input sequences are stored flat (`allowCompression: false`) and, like all sequences, shared when
  identical, so a stage clears the matches an earlier reading left on its input before recognizing.
- A sentence is one transaction (`Interpret`): the character sequence and its matches are undone with an
  unread sentence or a question, and kept with a kept statement.

## Languages in parallel (2026-12-16)

A stage can name a context link (`StageValues.ContextLink`, here `inLanguage`). A template in a context takes
only values and inner matches in no context or in the same one, so all languages' templates read the same
input and normally only one language's reading covers the sentence; the others fall into "I don't
understand". A rewriting stage's rules are chosen in a context (`Produce`, `Rewrites`). The host marks what
each language's files add and answers in the winner's language, or, with no winner, the one most activated
by the words' readings (summed weights).
