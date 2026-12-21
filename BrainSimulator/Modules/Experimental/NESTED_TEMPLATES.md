# Nested templates: phrases, predicates, clauses, frames (design, 2026-12-19)

Status (tracker; the aim is ~60 whole-sentence templates down to a reasonable number):
- [x] (a) copula statements, (b) question frames, (c) cleanup: built 2026-12-19/20 (22 templates replaced by 14).
- [x] (d) verb predicates and frames for reading: built 2026-12-21 (16 question templates deleted, 7 statement templates
  saysOnly; 9 new templates and phrases).
- [x] (e) generation through nested templates: built 2026-12-21 (14 saysOnly templates and verbPhrase1 deleted).
- [x] (f) small merges: built 2026-12-21 (and/but; a time and a rule's result take a statement or a question; words
  about words by the inflection's name). If first/last and time first/last stay two templates each (a pattern is one
  word order).
Templates with words: 84 before (d), 79 after (14 of them saysOnly, 65 read; 77 were read before), 65 after (e), 60
after (f), all read and said by the same templates.

## Why

`Templates.txt` has 81 templates and phrases, and about 60 of them are whole sentences: one per cell of
*sentence kind* (statement, negative, yes/no, who/what as subject, who/what as complement, where, modal
question, ongoing, perfect) × *predicate kind* (copula + adjective, + noun phrase, + prepositional phrase,
+ place adverb, action, possession, motion). Each template spells out the subject, auxiliary, verb and
complement. A cell nobody wrote fails ("Fido is not in the yard", "Was Fido in the yard?"), each new
feature multiplies the count, and anything that needs a predicate as one unit can't be read at all
(verb-phrase coordination, intransitive verbs, relative clauses).

Nesting already works where it is used: noun phrases, the composing word phrases (`auxiliaryVerb`,
`negatedAuxiliary`, ...), clauses joined by "and"/"if". Composition (2026-12-01) took coverage level 2 from
14 sentences unread to 2. What's missing is the level between the noun phrase and the sentence: the
**predicate** (verb + complement) and the **complement** (what follows the copula).

## The layers

1. **Phrases** (as today): noun phrases; word phrases standing for a word of their head's class ("is not",
   "does chase", "should be"); and, new, the **prepositional phrase** as a unit (`^??.preposition
   ??.nounPhrase`; today `locativeTemplate` and `nounPhrase4` inline the preposition).
2. **Complements and predicates**, each meaning a relationship whose subject is still open:
   - copula complements (class `copulaComplement`): an adjective, a noun phrase, a prepositional phrase,
     a place adverb. Each supplies its own relationship type: is, is-a, the preposition's type, located.
   - predicates (class `predicate`): copula + complement. Later families add verb + noun phrase,
     verb + noun phrase + prepositional phrase, motion verb + destination, verb alone.
3. **Clause**: subject noun phrase + predicate; one template.
4. **Frames**, each written once for every predicate:
   - copula question: copula + subject + complement ("Is Fido in the yard?")
   - auxiliary question: auxiliary + subject + predicate ("Can Fido be wet?"; later "Does Fido chase cats?")
   - subject question: who/what + predicate ("Who is in the yard?")
   - fronted-complement question: a question complement + copula + subject ("Where is Fido?", "What is
     Fido?", "What color is Fido?")

Frames and predicates add instead of multiplying: a new predicate works in every frame, a new frame for
every predicate.

## The one engine change: an open role, filled by reference

A predicate means a relationship with its subject left open:

```
[copulaPredicate->hasWords->^??.copula ??.copulaComplement]
[copulaPredicate->means->??.copulaComplement]
[attributeComplement->hasWords->^??.adjective]
[attributeComplement->means->[subjectRole->is.!->??.adjective]]
```

The bare role `subjectRole` (a `templateRole`, not an element of this template) is the open operand. Today
`Bind` returns nothing for a wildcard operand that names no element; it would instead leave a bare role
in place.

The template that takes the inner match as a value fills the open role **by reference**: an element of the
outer template that carries the same role supplies its value.

```
[clauseTemplate->hasWords->^??.nounPhrase.subjectRole ??.predicate]
[clauseTemplate->means->??.predicate]
```

"Fido is brown": `attributeComplement` means `[subjectRole->is.!->brown]`, `copulaPredicate` passes it
up, and `clauseTemplate`'s element `??.nounPhrase.subjectRole` carries `subjectRole`, so the clause means
`[fido->is.!->brown]`. This matches the existing rule that roles bind by reference (no positions, no
counting): a role names what fills it, wherever it is.

Rules:
- Substitution goes all the way down (an open role inside a nested relationship gets filled too).
- An open role with no element carrying it stays open and goes up to the next template.
- A sentence template's meaning that still has an open role is dropped, so "Fido chases." isn't read as
  a relationship with a hole in it.
- A match whose template means a relationship is used as a relationship (`UsableMeaning`, as a clause is
  today). Which templates count: data, `[predicate->hasProperty->meansRelationship]`, same for
  `copulaComplement`, `clause`, `questionClause`.

What already exists and keeps working on top of this:
- `Lent`/`Modified`: each template modifies the relationship it means with what its own words add.
  The predicate applies its copula's tense and "not" ("is not" fills the copula's place, as now); a frame
  applies what is lent by its auxiliary ("did", "can"). `Composed` already puts `was` first, so the order
  of the levels doesn't matter.
- `AsQuery`: a frame that `asksQuestion` turns the outer relationship into a query, as now.
- `distributes`: "Fido and Rover are brown" gives one relationship per subject, as now.
- `Fit` and `Preferred`: rank the readings, as now.

## Who and what

A who/what word as the subject or complement stands for the query variable `??`. Today the templates write
a bare `??` into their meanings and the wh-word is a literal. In the new scheme the wh-word fills the
subject role (`^??.thingQuestionWord.subjectRole ??.predicate`) and would have to bind as `??`, like a word
in `askedRole` already binds as `??.class` (in `Bind`). Data: `[thingQuestionWord->hasProperty->asksForValue]`.

Question complements (fronted-complement frame): `^w:where` means `[subjectRole->located.?->??]`,
`^w:what` means `[subjectRole->is-a.?->??]`, `^w:what ??.noun.askedRole` means
`[subjectRole->is.?->??.noun.askedRole]`.

## Prototype: the copula family

Replaced for reading (22): `copulaClassificationTemplate`, `copulaAttributeTemplate`, `locativeTemplate`,
`locativeAdverbTemplate`, `negativeAttributeTemplate`, `negativeClassificationTemplate`,
`attributeQueryTemplate`, `locativeQueryTemplate`, `locativeAdverbQueryTemplate`,
`classificationQueryTemplate`, `negativeAttributeQueryTemplate`, `negativeClassificationQueryTemplate`,
`wildcardAttributeQueryTemplate`, `subjectLocativeQueryTemplate`, `subjectLocativeAdverbQueryTemplate`,
`modalAttributeQueryTemplate`, `modalLocativeQueryTemplate`, `modalLocativeAdverbQueryTemplate`,
`modalClassificationQueryTemplate`, `whereQueryTemplate`, `wildcardClassificationQueryTemplate`,
`askedClassQueryTemplate`.

New (14): `prepositionalPhrase`; four copula complements; `copulaPredicate`; `clauseTemplate`; the four
frames; three question complements (where, what, what + noun).

Kept as they are: `classificationTemplate` ("is a" as a fixed phrase), `bareClassificationQueryTemplate`,
`namingTemplate`, `whereBeforeQueryTemplate`, the words-about-words templates, the other families.

The count goes from 22 to 14 for this family alone. The real gain is that `clauseTemplate` and the
frames are shared: the action family should then need only its predicates (transitive, with a place,
gapped for "What does Fido chase?") instead of ~15 sentence templates.

Sentences none of today's templates read, which the prototype should read:
"Fido is not in the yard", "Was Fido in the yard?", "Fido was not outside", "Is Fido not in the yard?",
"Who was outside?", "Who is not brown?", "Can Fido be in the yard?", "Fido and Rover are not brown",
"What color was Rover?".

## Generation

Generation runs each sentence template's MEANS backward (`Express`, `Unify`). It doesn't know about open
roles yet. In the prototype the replaced statement templates stay for saying and stop reading (a property
the sentence stage skips, e.g. `saysOnly`). Generation over nested predicates is a second step (unify the
outer fact with the clause, then pass the subject down as the predicate's open role, the same reference
binding backward).

## Tests

- All existing ModuleInterpret tests (headless and WPF) pass unchanged, answers included.
- New tests for the sentences listed above.
- Coverage experiment levels 1–2 before and after (`INTERPRET_COVERAGE=1`).
- Recognition time: one-word complements (`^??.adjective`) match at every adjective, so the number of
  recorded matches grows; measure the suite time.

## Decisions (user, 2026-12-19)

1. A role is open because of its status: `[templateRole->hasProperty->staysOpen]`. A bare role in a
   meaning is open; a role composed into an element (`??.nounPhrase.subjectRole`) is the element.
2. Every question word runs a query with its own filter (who, what, where, when): a question word binds as
   `??`, or `??.class` when its meaning names a filter (the `askedRole` mechanism). No new filters yet.
3. `w:be` becomes a copula (the plain form) and `modalCopula` goes (step b).
4. Generation stays as it is: the replaced statement templates are kept for saying only (`saysOnly`), the
   clause is for reading only (`readsOnly`).
5. "What is black?" (subject or complement) waits for a formal store of context: keep
   `wildcardAttributeQueryTemplate` and `wildcardClassificationQueryTemplate`; no "what" question complement.
6. Order: (a), review, (b), review, (c).

## Step (a), built 2026-12-19

- Engine: `WalkRules.Reads` (a host may keep templates for saying only; recognition skips them).
- Interpreter (Recognition.cs): `Bind` leaves an open role in place; `FillOpenRoles` fills it from the
  element carrying the role, after `BindPattern`, before `Lent`/`AsQuery`; a sentence template drops a
  meaning still open; `UsableMeaning` and `FilledValues` pass a `meansRelationship` match's relationships
  up (all of them, so "is small and black" gives two); `Execute` never acts on an open meaning; teaching's
  `Units` skip relationship phrases (a unit names something).
- `Preferred` now also ranks inner readings that guess more than a rival last (as `CoveringMatches` does for
  whole sentences): one clause match holds every inner reading of its words, so "Dogs are anaimals" must
  prefer the close word "animals" inside the predicate.
- Templates: `prepositionalPhrase1` (under the class `prepositionalPhrase`; a direct child of `template` is
  a sentence template and must start the sentence), four copula complements, `copulaPredicate`,
  `clauseTemplate`; the six copula statement templates are `saysOnly`.
- Tests: headless 774/775 (the known multi-thread failure), WPF 497 + 1 skipped, suite time unchanged.
  Tests that named the old templates as readers now name the new ones; the role tests allow a bare
  open role. New: `UKS.Tests/ModuleInterpretNestedTemplateTests.cs`.
- Read now and not before: "Fido is not in the yard", "Fido was not outside", "Fido should be in the
  yard", "The cat was under the table", "Fido and Rover are not brown", "Fido and Rover are small and black".
- Seen, not caused by this: "Where was the cat?" after "The cat was under the table" doesn't find
  `was.located.under` (the meaning is the one `locativeTemplate` gave; a composed type's ancestors don't
  compose).

## Step (b), built 2026-12-19

- "be" is the copula's plain form: a stored form of `w:is` (BasicWords: `plainForm`, `hasPlainForm`,
  `[plainForm->followsWord->auxiliary]` so generation never says "Fido be brown"), read as w:is like "are".
  Its old class and meaning go in saved networks by the existing forms repair (a form carries only its spelling).
- `modalPredicate` (`^??.modalAuxiliary ??.predicate`) reads "should be outside"; `modalCopula` is `saysOnly`,
  since generation says located.should with it.
- `negatedComplement` (`^??.negationWord ??.copulaComplement`): "Is Fido not in the yard?".
- Frames: `copulaQuestion`, `auxiliaryQuestion`, `subjectQuestion`, `frontedQuestion` with the question
  complements `whereComplement` and `askedClassComplement`. The yes/no frames and the fronted one are
  question clauses (as `whereQueryTemplate` was: "Where was Fido yesterday?").
- A question word binds as `??` (`Bind`: its class `asksForValue`, `[thingQuestionWord->hasProperty->asksForValue]`).
- The 14 replaced question templates were `saysOnly` (not read; questions are never said) until deleted in (c).
  `wildcardAttributeQueryTemplate` and `wildcardClassificationQueryTemplate` stay (decision 5); "Who is not
  brown?" is read by both it and `subjectQuestion`, with the same meaning; "What is Fido?" still goes to
  `wildcardClassificationQueryTemplate`.
- Tests: headless all pass but the known multi-thread failure, WPF 497 + 1 skipped, no test changed; new
  frame tests in `ModuleInterpretNestedTemplateTests`.
- Read now and not before: "Was Fido in the yard?", "Is Fido not in the yard?", "Who was outside?",
  "Who is not brown?", "Can Fido be in the yard?", "What color was Rover?", "Was Fido a dog?".
- Generation limit (decision 4): asked of a told negative location, "Is Fido not in the yard?" answers
  `[fido→located.NOT→yard]`, since a negation other than is.not/is-a.not can't be said yet.

## Step (c), built 2026-12-20

- Deleted from Templates.txt, and from saved networks (Knowledge.cs, with the other retired templates): the 14
  question templates the frames replaced. Kept: the six copula statement templates and `modalCopula`, `saysOnly`,
  because generation says with them (decision 4); they go when generation unfolds nested templates.
- Templates with words: 80 before step (a), 81 now, of which 7 only say; 74 read (the copula family: 23 read
  before, 15 now, and every predicate works in every frame).
- Coverage experiment (`INTERPRET_COVERAGE=1`), before step (a) and after (c): L1 29/29, L2 11/12 (unread: 1, verb-
  phrase coordination), L3 17/18 → 18/18 ("Fido is wet" was read as is-a wet, now as an attribute), L4/L5 unchanged.
  The corpus mostly holds shapes the old templates already read; the sentences new to the frames are in
  `ModuleInterpretNestedTemplateTests`.
- Tests: headless all pass but the known multi-thread failure, WPF 497 + 1 skipped.
- Next family: actions (transitive predicate, the gapped one for "What does Fido chase?", with a place), which
  should need only predicates, since the clause and the frames are shared.

## Step (d), built 2026-12-21

- Predicates (`predicate`), each meaning a relationship with its subject open: `actionPredicate` (verb + object; an action
  is an `eventPredicate`, the only kind a place can be added to), `possessionPredicate`, `quantityPredicate` (has + number +
  noun: has.4), `motionPredicate` (motion verb + place adverb or destination). `placedPredicate` and `placedAdverbPredicate`
  add a place to an event predicate (`??.eventPredicate.eventRole`: the predicate's relationship is the place relationship's
  source, its own subject still open for the clause).
- Gapped verbs (`gappedPredicate`, not a predicate, so no statement takes one): `gappedPredicate1` (any `mainVerb`: a new
  BasicWords class above actionVerb, possessionVerb, motionVerb) and `gappedMotion1` (a motion verb), their complement open.
- Frames: `auxiliaryQuestion` now takes any auxiliary ("Does/Did/Can Fido chase the cat?", "Is Fido chasing the ball?",
  "Has Fido gone to the yard?"); `objectQuestion` (who/what + auxiliary + subject + gapped verb: "What does Fido chase?",
  "What is Fido chasing?", "What does Fido have?"); `whereMotionQuestion` ("Where did Fido go?", "Where is Rover going?":
  only a motion verb's complement is a place, so "Where does Fido sleep?" stays unread for teaching); `whereEventQuestion`
  ("Where does Fido play fetch?", "Where did Fido chase the cat?"; `lendsToEvent`: "did" says when the chase was, not when
  it was there). Question words who/what/where are `valueQuestionWord`s (`asksForValue` moved there); where is a
  `placeQuestionWord`.
- Deleted (and from saved networks, Knowledge.cs): ongoingActionQuery, actionQuery, whereEventQuery, whereMotionQuery,
  wherePerfectMotionQuery, motionQuery, perfectMotionQuery, wildcardPossessionQuery, possessionQuery, subjectActionQuery,
  subjectPossessionQuery, subjectMotionQuery, objectActionQuery, objectOngoingActionQuery, whereOngoingMotionQuery,
  whereOngoingEventQuery. Kept: `wildcardActionQueryTemplate` ("What do dogs do?": do is no main verb) and
  `howManyPossessionQueryTemplate`. saysOnly until (e): sentenceTemplate, actionTemplate, possessionTemplate,
  eventLocationTemplate, eventLocationAdverbTemplate, motionTemplate, quantityPossession.
- Tests: headless 826/827 (the known multi-thread failure); `ModuleInterpretRoleTests` looks for the subject in
  clauseTemplate and the complement in actionPredicate. The WPF expectations in `Tests/ModuleInterpretTests.cs` were updated
  to the new readers (clauseTemplate, template counts 9 and 8) from headless output; the WPF suite was not run.
- Seen, not changed: "Has Fido gone to the yard?" answers "Fido has went the yard." (generation of a perfect with a
  destination); "Fido went outside" doesn't make Fido located outside.

## Step (e), built 2026-12-21

Generation runs the nested templates backward, as reading runs them forward. `Generate` tries each sentence template
(not a question); `SaySentence` binds its meaning to the fact. A meaning that is one of its own elements ("clauseTemplate
means its predicate") gives the fact to that element, and an element whose class `meansRelationship` (predicate,
copula complement, event predicate) is said by a template of its class (`NestedWays`) whose meaning binds to the fact,
with its open roles as variables (`RecognitionAgents.BindMeaning(..., isOpen)`: in `[subjectRole->is.!->brown]`
subjectRole binds to fido). What an open role bound goes back up to the outer element carrying the role (`SayTemplate`),
so the clause's subject phrase says "Fido"; a role still open at the sentence is no sentence. Depth is any: clause →
copulaPredicate → negatedComplement → attributeComplement says "Fido is not brown"; clause → placedPredicate →
actionPredicate says "Fido plays fetch outside", the subject found two levels down.

Also:
- A predicate's element, like a sentence template's, may be said by a word phrase in the last pass ("is going",
  "can chase").
- A template with an element every word of whose class modifies the relationship ("should" in modalPredicate, "not"
  in negatedComplement: `SaysOnlyAModifier`) is tried only in that pass, where the fact's modifiers are checked
  (before, "A dog can has 4 legs").
- The verb after an auxiliary is its plain form or a participle (`IsPlainOrParticiple` in `AgreesInNumber`): "should
  be", not "should is" or "should are".
- Deleted (Templates.txt, and from saved networks in Knowledge.cs): copulaClassificationTemplate,
  copulaAttributeTemplate, locativeTemplate, locativeAdverbTemplate, negativeAttributeTemplate,
  negativeClassificationTemplate, modalCopula, sentenceTemplate, verbPhrase1 (and its class verbPhrase), actionTemplate,
  possessionTemplate, eventLocationTemplate, eventLocationAdverbTemplate, motionTemplate, quantityPossession.
  clauseTemplate is no longer readsOnly. readsOnly/saysOnly remain as properties no template uses.
- Answers are the same as before (the check run, old templates kept but unused, differed only in "should be"/"can be",
  fixed); the report now names clauseTemplate as the template that said them.
- French keeps its flat templates (TemplatesFR.txt).

## Step (f), built 2026-12-21

- "and"/"but": one `compoundTemplate`, `^??.clause ??.clauseConjunction ??.clause`; the conjunction means the relationship
  (BasicWords: w:and and w:but mean conjoinedWith.!; or, nor, yet, then are not clauseConjunctions). `butTemplate` deleted.
- A statement's clause or a question's (`clauseOrQuestion`, parent of `clause` and `questionClause`): a time
  (`timedClauseTemplate`) and a rule's result (`conditionalTemplate`) take either, and a meaning whose source is a question is
  a question (GetMeanings, beside asksQuestion: atTime.?, conditionalOn.?, which `assumingAction` acts on).
  `timedQueryTemplate` and `hypotheticalQueryTemplate` deleted. Generation says a statement in a clauseOrQuestion's place.
- Words about words: the inflection's name says the relationship (`inflectionName`: w:plural means hasPlural.!, w:singular
  hasSingular.!, under hasInflection and the inverse of hasPlural, never stored: Execute turns it around), so
  `inflectionOfTemplate` and `isInflectionOfTemplate` replace the four plural/singular templates; what a relationship
  expects (use vs. mention) is now read from the type bound, not only a type written in the pattern (BindPattern).
  "The past of eat is ate" needs only a w:past naming hasPastTense.
- Not merged: "A if B" / "If B, A" and "... yesterday" / "Yesterday, ...": a pattern is one word order, and a phrase for
  "if B" would add a template, not remove one.
