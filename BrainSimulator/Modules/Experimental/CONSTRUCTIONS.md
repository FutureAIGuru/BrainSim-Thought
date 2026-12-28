# Constructions batch (2026-12-23)

English constructions added as templates (data), each read only (`readsOnly`: generation keeps saying the plain
sentence). Tests: `UKS.Tests/ModuleInterpretConstructionTests.cs`. User decisions: reported speech is
`[jim->was.says->[fido->is.?->green]]` (since 2026-12-25; before, `[[fido->is.?->green]->statedBy->jim]`); "I" is the speaker, "you" the listener; tag questions ask and store nothing;
focus and emphasis are not represented (clefts, inversion, exclamatives mean their plain sentence).

| Step | Construction | Example | Status | Meaning |
|---|---|---|---|---|
| 0 | Word orders of one template (`wordOrderOf`) | "If Fido is outside, Fido is cold." | done | conditionFirst, timeFirst, isInflectionOf are word orders of conditional, timedClause, inflectionOf; a question may follow a condition ("If Fido is outside, is Fido green?") |
| 1 | Cleft | "It was Fido who chased the cat." | done | `[fido→was.chases→cat]` |
| 1 | Pseudo-cleft | "What Fido likes is a bone." | done | `[fido→likes→bone]` |
| 1 | Topic first | "The cat, Fido chases." | done | `[fido→chases→cat]` |
| 1 | Negative inversion | "Never has Fido chased a cat." | done | `[fido→was.chases.NOT→cat]` |
| 2 | Reported speech, thought | "Rover said (that) Fido was hungry." | done | `[[fido→was.is.?→hungry]→statedBy→rover]`; thinks → thoughtBy, imagines → imaginedBy, suggests → suggestedBy, believes → believedBy |
| 2 | Factive | "Rover knows that Fido is green." | done | states `[fido→is→green]` and `[[fido→is→green]→knownBy→rover]` |
| 3 | Embedded question | "Do you know where Fido is?", "Tell me where Fido is.", "Do you know whether Fido is outside?" | done | the embedded question |
| 3 | Tag question | "Fido is brown, isn't he?" | done | asks "Is Fido brown?" |
| 4 | Exclamative | "What a big dog Fido is!", "How big Fido is!" | done | `[fido→is-a→dog]`, `[fido→is→big]` (`exclamationTemplate`, complement first) |
| 5 | Adverbial clauses | "Fido is hungry because Fido didn't eat.", "Because ..., ...", "Fido barked when / before / after the cat came." | done | both clauses stated, linked by the core's BECAUSE, AFTER (BEFORE is stored as its inverse) or atTime |
| 6 | Raising | "Fido seems to be hungry." | done | `[fido→is.seems→hungry]`; seems, appears are modalities, so "Is Fido hungry?" is "I don't know" |
| 6 | Causative | "I made Fido sit." | done | `[speaker→was.makes→[fido→sits]]` and `[fido→sits]` stated (causedRole takesSubjectFrom controllerRole) |
| 6 | Object control | "I persuaded Rover to sit." | done | `[speaker→was.persuades→[rover→sits]]`, not stated (controlledRole unasserted) |
| 6 | Subject control | "Fido promised Rover to behave." | done | `[[fido→was.promises→[fido→behaves]]→recipient→rover]` |
| 6 | used to, about to | "Fido used to chase cats.", "Fido is about to eat." | done | `was.chases`, `eats.will` (fixed phrases that are modal auxiliaries; a phrase's modifiesRelationship is lent) |
| 7 | Weather it | "It is raining.", "It snowed." | done | `[weather→rains.ongoing]`, `[weather→was.snows]` |
| 8 | Relative clauses | "The dog chasing the cat is hungry.", "The dog that chased the cat ...", "The cat (that) Fido chased was black." | done | the referent described by the event; with the head as target the description is the source's ("the cat Fido chased": `[fido→was.chases→cat0]`, Reference.cs `Reversed`) |
| 8 | Appositive | "Fido, my brown dog, is hungry." | done | `[fido→is→hungry]`, `[fido→is-a→dog]`, `[fido→is→brown]` (appositiveRole describesAsKind) |
| 9 | Prior event | "Having eaten, Fido went to sleep." | done | `[[fido→was.sleeps]→AFTER→[fido→was.eats]]`, both stated; "went to sleep" is a fixed phrase meaning sleeps |
| - | Counterfactual | "If Fido had eaten, he would not be hungry." | deferred | implies Fido didn't eat and is hungry: more than a rule |

## Rules the batch added (code)

- `ApplyWordOrders` (Knowledge.cs): `[variant->wordOrderOf->main]` gives the variant the main's classes, properties and
  meanings, and makes it read only.
- `heldPossible` roles (`Possible`), reporting verbs' `reportsAs`, `assertsComplement` (Recognition.cs `Bind`).
- `takesSubjectFrom` roles (`WithSubjectFrom`): an event's open subject from another element.
- `describesAsKind` roles (`AsKind`): a described referent read as a kind.
- `Lent`: a fixed phrase's own `modifiesRelationship`.
- Reference.cs: a description may have its referent as target (`Reversed` constraints).
- Generation: a phrase kept for reading only, or a question, is never said as a phrase (`SaysAsPhrase`); a statement is
  never said by saying itself (`WordsSaying` guard: "Why whether Fido is brown" and a stack overflow before it).
- Restrictions found by the tests: a relative clause or a topic needs a head with a determiner (`determinedNounPhrase`:
  nounPhrase1, nounPhrase2, possessivePhrase) or, for a topic, a bare plural; a relative clause with no pronoun needs a
  participle ("Rover said Fido is green" is no "Rover who said Fido"); reporting verbs and relative pronouns join
  clauses; `reportingVerb` is not a closed class (a closed class takes stored forms only, so "believed" wasn't read).

## Checks (2026-12-23)

Headless: constructions 49, plus the smoke, question, clause, teaching, French, pronoun and answer tests (339 pass).
WPF interpreter and sequence tests pass (two counts updated: four new noun-phrase templates, and "the black dog is
chasing the cat" also reads as a participle relative, losing to the clause). MRS: not read 64 → 59, nothing lost;
"It rained", "Abrams knew that it rained", "The dog that Browne chased barked", "The dog barked, didn't it?" now read.

## Known gaps

- A gapped predicate doesn't know whether its verb takes an object, so a clause after a noun can be read as a relative
  clause: "Abrams liked the idea that Browne could bark" (the idea Browne could bark), "bet Browne a cigarette that it
  rained". Which verbs take an object should be learned.
- "It bothered Abrams that Browne barked" (extraposition) is not read.
- Tense in reports is kept as said ("said that Fido was hungry": was.is.?); tense of "seemed", "made" ... on the inner
  event is not composed.
- Agreement is not checked ("I suggest that Fido stay" reads like "stays").
