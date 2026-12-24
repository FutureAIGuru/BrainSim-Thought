# Grammar inventory

The parts of English sentences, as complete as a core grammar can be, each with an example, what reads it now, and how well. It is the coverage map for ModuleInterpret: a hole is a missing *part*, and a part should be one composing piece (a phrase or template that every sentence can use), not one template per sentence shape.

Organized after the standard reference grammars: Quirk, Greenbaum, Leech & Svartvik, *A Comprehensive Grammar of the English Language* (1985), and Huddleston & Pullum, *The Cambridge Grammar of the English Language* (2002). Their terms are used where a plain one isn't clearer.

Started 2026-12-24 from the grammar grid (`UKS.Tests/InterpretGridExperiment.cs`, `INTERPRET_GRID=1`): 871 cells, 518 read and answered correctly.

**Status**

| Mark | Meaning |
|---|---|
| ✓ | In the grid, works for every subject kind tried |
| ◐ | Partly: some forms, positions or subjects work (said which) |
| T | A template or phrase reads it; not yet in the grid |
| ✗ | In the grid or tried, fails |
| — | Nothing reads it |

"Reader" names the template(s) in `UKSContent/Templates.txt` (or the BasicWords class) that read the part.

---

## 1. Sentence types

### 1.1 Statements (declaratives)

The default; the clause patterns (§2) and everything after apply. ✓ for the seven predicate kinds in the grid.

### 1.2 Questions (interrogatives)

| Kind | Example | Reader | Status |
|---|---|---|---|
| Yes/no, copula | Is Fido green? Was Fido in the yard? | copulaQuestion | ✓ |
| Yes/no, auxiliary | Does Fido bark? Did Fido chase the cat? Can Fido bark? Is Fido chasing the cat? | auxiliaryQuestion | ✓ (✗ progressive with a described subject: "Is the dog in the yard chasing the cat?") |
| Yes/no, perfect | Has Fido gone outside? | auxiliaryQuestion + perfectVerb | T |
| Yes/no, negative | Isn't Fido green? Doesn't Fido bark? | — | — |
| Wh: subject | Who chases the cat? What is in the yard? | subjectQuestion | ◐ (✗ with an intransitive verb: "Who barks?" → I don't know; raw answer after a pronoun subject) |
| Wh: object | What does Fido chase? What did Fido chase? | objectQuestion + gappedPredicate1 | ✓ |
| Wh: object of a ditransitive | What does Fido hand to the cat? | — | ✗ |
| Wh: recipient / prepositional object (stranded) | Who does Fido hand the ball to? What is Fido afraid of? | — | ✗ |
| Wh: recipient, pied-piped | To whom does Fido hand the ball? | — | — |
| Wh: complement | What is Fido? What color is Fido? | wildcardClassificationQueryTemplate, frontedQuestion + askedClassComplement | ✓ |
| Wh: place | Where is Fido? Where does Fido go? Where did Fido chase the cat? | frontedQuestion + whereComplement, whereMotionQuestion, whereEventQuestion | ✓ |
| Wh: time | When was Fido in the yard? | whenQueryTemplate | ✓ |
| Wh: reason | Why is Fido wet? | whyQueryTemplate | T |
| Wh: manner | How did Fido run? | — | — |
| Wh: quantity | How many legs does a dog have? | howManyPossessionQueryTemplate | T (possession only) |
| Wh: degree | How big is Fido? How often does Fido bark? | — | — |
| Wh: choice | Which dog is green? | — | — |
| Wh: possessor | Whose ball is red? | — | — |
| Wh: action | What does Fido do? What did Fido do? | wildcardActionQueryTemplate | ✓ present; past open (was.chases not under was.action) |
| Wh in a subordinate clause | Where do you think Fido is? | — | — |
| Alternative | Is Fido green or brown? | — | — |
| Tag | Fido is green, isn't he? | tagQuestionTemplate | T |
| Declarative question | Fido is green? | (soft failure: unpunctuated) | ? |
| Echo | Fido chased what? | — | — |
| Embedded (indirect) | Do you know where Fido is? Tell me where Fido is. I wonder whether Fido is green. | knowQuestionTemplate, tellQuestionTemplate, whetherQuestion, embeddedQuestion | T |
| About a report | Did Rover say that Fido is green? Who said that? What did Rover say? | reportQuestion, reportThatQuestion, reporterQuestion | T |
| Hypothetical | Is Fido green if Fido is outside? | conditionalTemplate (clauseOrQuestion) | T |

### 1.3 Commands (imperatives): the subject is assumed to be "you"

| Kind | Example | Reader | Status |
|---|---|---|---|
| Plain | Go home. Chase the cat. Sit. | — | — |
| Negative | Don't bark. Never do that. | — | — |
| With "please" | Please close the door. Close the door, please. | — | — |
| With a stated subject | You go home. Everybody sit. | — | — |
| With a vocative | Fido, sit! Sit, Fido. | — | — |
| First person ("let") | Let's go to the yard. Let's not. | — | — |
| Third person ("let") | Let Fido go outside. | — | — |
| Emphatic | Do sit down. | — | — |
| With a tag | Sit down, will you? | — | — |
| Conditional | Touch the dog and it will bark. | — | — |

What a command *means* belongs to the representation (a request or goal, not a fact). The reading part is one piece: a predicate with no subject at the start of the sentence, its subject the listener.

### 1.4 Exclamations (exclamatives)

| Kind | Example | Reader | Status |
|---|---|---|---|
| What + noun phrase | What a big dog Fido is! What a dog! | exclamationTemplate (with the clause only) | ◐ |
| How + adjective | How big Fido is! How nice! | exclamationTemplate | ◐ |
| So / such | Fido is so big! Fido is such a good dog! | — | — |

### 1.5 Minor sentences: no subject, or no verb

These are whole utterances that are not clauses. Most are fixed or nearly fixed: one class each, read as words or phrases that mean a speech act or a feeling, not a fact.

| Kind | Example | Reader | Status |
|---|---|---|---|
| Interjection | Ouch! Wow! Oh! Oops! Hmm. | — | — |
| Greeting, leave-taking | Hello. Hi, Fido. Goodbye. Good morning. | — | — |
| Politeness formula | Thank you. Thanks. Please. Sorry. Excuse me. You're welcome. | — | — |
| Reply word | Yes. No. OK. Maybe. Sure. Of course. | replyWord (yes, no only, to a pending question) | ◐ |
| Vocative alone | Fido! Mom? | — | — |
| Noun-phrase exclamation | A dog! Fire! Look, a cat! | — | — |
| Fragment answer | (Where is Fido?) In the yard. (Who chased the cat?) Fido. / Fido did. | — | — |
| Reason fragment | (Why?) Because Fido is wet. | — | — |
| Verbless question | More milk? Why not? What about Rover? How about a walk? And Rover? | — | — |
| Label, headline | Dog bites man. Fido's ball. | — | — |
| Proverb-like, block language | The more, the merrier. No dogs allowed. | — | — |

### 1.6 Ellipsis: the missing part is recovered from what was said

| Kind | Example | Reader | Status |
|---|---|---|---|
| Shared subject (coordination) | Fido chased the cat and ate dinner. | conjoinedPredicate | T |
| Shared subject and auxiliary | Fido is green and was hungry. | conjoinedPredicate | ? |
| Predicate ellipsis | Fido barked, and Rover did too. Fido can swim but Rover can't. | — | — |
| So / neither | Fido barks, and so does Rover. Neither does Spot. | — | — |
| Stripping | Fido barked, and Rover too. Fido, not Rover. | — | — |
| Gapping | Fido chased the cat and Rover the dog. | — | — |
| Answer ellipsis | (Who chased the cat?) Fido did. | — | — |
| Sluicing | Someone barked, but I don't know who. | — | — |
| Comparative ellipsis | Fido is bigger than Rover (is). | comparativeComplement | ◐ (without "is") |
| Diary subject drop | Went to the park. Saw a dog. | — | — |
| Noun ellipsis / "one" | The black dog and the brown (one). I want the big one. | — | — |

---

## 2. Clause patterns

Every simple clause is one of seven patterns (Quirk §10.1); the verb decides which it can take (its frames, which the interpreter should learn per verb: REPAIRS item 11).

| Pattern | Example | Reader | Status |
|---|---|---|---|
| SV | Fido barks. | clauseTemplate + intransitivePredicate | ✓ |
| SVO | Fido chases the cat. | actionPredicate | ✓ |
| SVC (adjective) | Fido is green. | copulaPredicate + attributeComplement | ✓ |
| SVC (noun) | Fido is a cat. | classComplement | ✓ |
| SVC, other linking verbs | Fido seems happy. Fido became a hero. Fido looks tired. | raisingPredicate (seems to) | — (only "seem to") |
| SVA (place) | Fido is in the yard. Fido is outside. | placeComplement, placeAdverbComplement | ✓ |
| SVA (motion) | Fido goes to the yard. Fido went outside. | motionPredicate + destinationPhrase | ✓ |
| SVOO | Fido hands the cat the ball. | ditransitivePredicate | ✓ |
| SVO + to/for | Fido hands the ball to the cat. Fido bought a ball for Rover. | recipientPredicate | ✓ (to); — (for) |
| SVOC | They made Fido happy. They named the dog Rover. They elected Fido leader. | — | — |
| SVOA | Fido put the ball in the yard. | placedPredicate (as an event's place) | ? (no "put" frame) |
| Possession | Fido has a ball. A dog has 4 legs. | possessionPredicate, quantityPredicate | ✓ |
| Passive of SVO | The cat was chased by Fido. The cat was chased. | — | — |
| Passive of SVOO | The cat was handed the ball. The ball was handed to the cat. | — | — |
| Get-passive | Fido got wet. Fido got chased. | — | — |
| Comparative | Fido is bigger than Rover. | comparativeComplement | T |
| Superlative | Fido is the biggest dog. | — | — |
| Equative | Fido is as big as Rover. | — | — |

---

## 3. The verb group

A verb group is a combination of independent choices. Every combination should come from the same composing pieces (auxiliaryVerb, progressiveVerb, perfectVerb, negatedAuxiliary, modalPredicate); a split form (question inversion, negation, adverbs inside) is the same choice with its parts apart.

| Choice | Values | Example | Status |
|---|---|---|---|
| Tense | present, past | barks / barked | ✓ |
| Perfect | no, yes | has barked, had barked | T (read as past) |
| Progressive | no, yes | is barking, was barking | ✓ |
| Perfect progressive | | has been barking | — |
| Modal | can, could, may, might, must, shall, should, will, would | can bark, should be green | ✓ (can, should); T others |
| Future | will, be going to, present progressive | will go, is going to go | ◐ (will in "Tomorrow, Fido will go") |
| Semi-modals | have to, ought to, be able to, used to, be about to, need to | has to go, used to bark | ◐ (used to, about to) |
| Voice | active, passive | chases / is chased / was being chased | — passive |
| Polarity | positive, negative | does not bark, can't bark, isn't, never barks | ✓ (not, n't); ◐ never |
| Emphasis | do | Fido does bark. | T (auxiliaryVerb) |
| Mood | indicative, subjunctive | If Fido were outside… | T (counterfactual rule) |
| Question inversion | | Does Fido bark? Has Fido been barking? | ✓ simple; — perfect progressive |
| Contraction | 's, 're, 'm, 've, 'll, 'd, n't | Fido's outside, I'm going, I'll go | ◐ ('s, n't; — 'm, 'll, 're, 've, 'd) |
| Particle | up, down, away, out, off, back | ate up the dinner, chased the cat away | T |
| Adverb inside | | Fido has always barked. Fido does not often bark. | — |
| Non-finite: infinitive | | wants to play, began to bark | T (infinitivePredicate) |
| Non-finite: gerund | | likes playing, stopped barking | — |
| Non-finite: participle | | Having eaten, Fido slept. Barking loudly, Fido ran. | ◐ (having + participle) |
| Bare infinitive | | made Fido bark, saw Fido run, let Fido go | T (causativePredicate) |

---

## 4. Noun phrases (subjects, objects, complements)

### 4.1 The slots of a noun phrase

In order: predeterminer — determiner — number/quantifier — adjectives — noun modifier — **head** — prepositional phrase — relative clause — appositive. The after-head slots repeat and nest.

| Slot / kind | Example | Reader | Status |
|---|---|---|---|
| Bare name | Fido | nounPhrase3 + properNoun | ✓ |
| Article + noun | the dog, a dog | nounPhrase2 | ✓ |
| Bare plural, mass noun | dogs, milk | nounPhrase3 (lacksDeterminer) | ✓ |
| Adjective(s) | the black dog, a small brown dog | nounPhrase1, nounPhrase5, stackedAdjectives | ✓ |
| Intensified adjective | a very big dog | intensifiedAdjective | T |
| Possessive determiner | my dog, his ball, their house | possessive determiners (definite articles) | T |
| Possessive 's | Fido's ball, the dogs' feet | possessivePhrase | T |
| Demonstrative | this dog, that cat, these dogs | demonstrative | ? |
| Number | three dogs, 4 legs | numberWord | ◐ (with have) |
| Quantifier | all dogs, some dogs, every dog, each dog, no dogs, many dogs | quantifier, noNounPhrase | ◐ (no) |
| Predeterminer | all the dogs, both the dogs, half the cake | — | — |
| Partitive | some of the dogs, one of the cats, a cup of milk | p:is_one_of (taught) | — |
| Noun modifier | the dog house, a tennis ball | — | — |
| Prepositional phrase | the dog in the yard, the dog without a tail | nounPhrase4 | ✓ (◐ in progressive questions) |
| Relative clause, subject | the dog that chased the cat | subjectRelativePhrase | ✓ (✗ "What is the dog that…?") |
| Relative clause, object | the cat that Fido chased, the cat Fido chased | objectRelativePhrase, bareObjectRelativePhrase | T |
| Relative clause, copula / negated | the dog that isn't Fido, the dog that is green | — | ✗ |
| Relative: whose, where, when | the dog whose ball is red, the yard where Fido sleeps | — | — |
| Reduced relative | the dog chasing the cat, the cat chased by Fido | participlePhrase | ◐ (active only) |
| Non-restrictive | Fido, who is green, barked. | appositiveClauseTemplate (noun only) | — |
| Appositive | Fido, a dog, barked. my friend Fido | appositiveClauseTemplate | T |
| Named | a girl named Lucy | namedNounPhrase | T |
| Infinitive modifier | a ball to play with | — | — |
| Clause after a noun | the fact that Fido barked | nounComplementReport | T |

### 4.2 Other kinds of noun phrase

| Kind | Example | Reader | Status |
|---|---|---|---|
| Personal pronoun | he, she, it, they, him, her, them | pronoun → pronounAntecedent | ✓ (he, they) |
| First / second person | I, me, we, us, you | pronoun | ✗ (no speaker or listener; "I'm going…" not read) |
| Reflexive | itself, himself, themselves | reflexiveAntecedent | T |
| Possessive pronoun | mine, yours, Fido's | possessivePronoun | — |
| Indefinite pronoun | someone, something, everyone, nothing | indefinitePronoun | — |
| Demonstrative pronoun | this, that, these | demonstrative | — |
| "One" | the black one, ones | — | — |
| List of two | Fido and Rover, the cat and the dog | conjoinedNounPhrase | ✓ |
| List of three or more | Fido, Rover and Spot; Fido, Rover, and Spot | — | ✗ |
| Other coordinators | Fido or Rover; neither Fido nor Rover; both Fido and Rover; either… or | — | — |
| Floating quantifier | Dogs are all green. Fido and Rover both bark. They can all swim. | — (taught "both" template, sentence-shaped) | ✗ |
| Clause as subject | That Fido barked bothered Rover. | — (extraposed form only) | — |
| Gerund as subject | Running is fun. | — | — |
| Infinitive as subject | To run is fun. | — | — |
| Dummy "it" | It is raining. It is true that… It bothered Fido that… | weatherTemplate, assertedExtraposition, likelihoodExtraposition, extraposedSubjectTemplate | T |
| Existential "there" | There is a cat in the yard. There was once a girl. | existentialTemplate (+ placed, marked) | T |

---

## 5. Complements of the verb "be" and linking verbs

| Kind | Example | Reader | Status |
|---|---|---|---|
| Adjective | Fido is green. | attributeComplement | ✓ |
| Negated / intensified / conjoined adjective | not green, very green, small and black | negatedAdjective, intensifiedAdjective, conjoinedAdjective | T |
| Adjective with a complement | afraid of the cat, happy that Fido came, eager to play | — | — |
| Too / enough | too big to fit, big enough | — | — |
| Noun phrase | Fido is a cat. Fido is the leader. | classComplement | ✓ |
| Place | in the yard, outside, under the table | placeComplement, placeAdverbComplement | ✓ |
| Time | The party is tomorrow. | — | — |
| Clause | The problem is that Fido barks. | — | — |

---

## 6. Adverbials

An adverbial has a **meaning**, a **form** and a **position**; any meaning in any form should go in any position its form allows. The grid shows the current per-shape coverage: a time works first or last, a place only last; "tomorrow" works, "this afternoon" doesn't.

### 6.1 Meanings × forms

| Meaning | Adverb | Noun phrase | Prepositional phrase | Clause | Non-finite clause |
|---|---|---|---|---|---|
| Place | outside, here ✓ | — | in the yard ✓ | where Fido sleeps — | — |
| Direction | away, home — | — | to the yard ✓, into the house — | — | — |
| Time point | yesterday, tomorrow ✓ | this afternoon ✗, last week — | on Monday, at noon — | when Fido barked T, before / after … T | — |
| Duration | — | all day — | for an hour — | until Fido came —, since … — | — |
| Frequency | often, always, never (freeAdverb: skipped) | every day — | — | whenever … — | — |
| Manner | happily, quickly T | — | with a smile — | as if … — | — |
| Means, instrument | — | — | with a stick, by car — | — | by running — |
| Reason | — | — | because of the rain — | because Fido was wet T | — |
| Purpose | — | — | for fun — | so that … — | to get the ball — |
| Condition | — | — | — | if Fido is outside T, unless … — | — |
| Concession | — | — | despite the rain — | although … — | — |
| Result | — | — | — | so (that) … — | — |
| Comparison | — | — | like a cat — | as Rover did — | — |
| Accompaniment | together — | — | with Rover — | — | — |
| Degree | very, too, almost T | — | — | — | — |
| Viewpoint, comment (disjuncts) | luckily, probably, of course T | — | in my opinion — | — | frankly speaking — |
| Connective (conjuncts) | however, then, also, too | — | in addition — | — | — |

### 6.2 Positions

| Position | Time | Place | Others |
|---|---|---|---|
| Front, with comma | Yesterday, Fido chased the cat. ✓ / This afternoon, … ✗ | In the yard, Fido chased the cat. ✗ | Because Fido was wet, … T; If …, … T; When …, … T |
| Front, no comma | Yesterday Fido chased the cat. ? | — | — |
| Middle (after subject or auxiliary) | Fido then barked. — | — | Fido often barks. (skipped); Fido has always barked. — |
| End | …the cat yesterday. ✓ | …the cat in the yard. ✓ | …because Fido was wet. T |
| Two at the end | place then time ✓ | time then place ✗ | — |
| Pseudo-cleft | — | The yard is where Fido is going. ✗ | Yesterday was when … — |

---

## 7. Combining clauses

### 7.1 Conjunctions

| Kind | Words | Reader | Status |
|---|---|---|---|
| Coordinators | and, but | compoundTemplate (clauseConjunction) | T |
| | or, nor, so, yet | — | — |
| Correlatives | both … and, either … or, neither … nor, not only … but also | — | — |
| Subordinators: time | when, before, after | whenClauseTemplate, beforeClauseTemplate, afterClauseTemplate (+ fronted when) | T |
| | while, until, since, as soon as, once, whenever | — | — |
| Reason | because | becauseTemplate, becauseFirstTemplate | T |
| | since, as | — | — |
| Condition | if | conditionalTemplate, conditionFirstTemplate | T |
| | unless, in case, provided that | — | — |
| Concession | although, though, even though, while | — | — |
| Purpose, result | so that, so | — | — |
| Comparison, manner | as, as if, than | — | — |
| Place | where, wherever | — | — |

### 7.2 Clauses inside clauses

| Kind | Example | Reader | Status |
|---|---|---|---|
| That-clause object | Rover said (that) Fido is green. Rover knows the fact that … | reportTemplate, reportThatTemplate, nounComplementReport | T |
| Wh-clause object | I know where Fido is. | embeddedQuestion | T |
| Whether / if clause | I wonder whether Fido is green. | whetherQuestion | T |
| Infinitive object | Fido wants to play. Rover told Fido to sit. Fido promised Rover to sit. | infinitivePredicate, objectControlPredicate, subjectControlPredicate | T |
| Gerund object | Fido likes playing. | — | — |
| Bare infinitive object | Rover made Fido bark. | causativePredicate | T |
| First-person report | I think (that) Fido is outside. I said that Fido is green. I know where Fido is. | reportTemplate (thinks, says, knows) | ✗ (no speaker: "I" means nothing yet) |
| Report as a hedge | I think Fido is outside. I guess Fido is hungry. (the speaker's belief, said tentatively) | — | — |
| Parenthetical report | Fido, I think, is outside. Fido is outside, I think. Fido is outside, Mary said. | — | — |
| Quotation, reporter first | Mary said, "Fido is outside." | — | — |
| Quotation, reporter after | "Fido is outside," Mary said. | — | — |
| Quotation, reporter after, inverted | "Fido is outside," said Mary. | — | — |
| Quotation, split | "Fido," Mary said, "is outside." | — | — |
| Quoted question or command | "Is Fido outside?" Mary asked. "Sit!" Mary told Fido. | — | — |
| Quotation of several sentences | "Sit. Stay," Mary said. | — | — (the input is split into sentences at "Sit.") |
| Persons inside a quotation | "I am hungry," Mary said. (I = Mary; "you" = whom she spoke to) | — | — |
| Comparative clause | Fido is bigger than Rover is. | — | — |
| Conditional: real | If Fido is outside, Fido is green. | conditionFirstTemplate | T |
| Conditional: hypothetical / counterfactual | If Fido were outside, Fido would be green. If Fido had been … | counterfactual rules | ◐ |

---

## 8. Rearrangements (one meaning, another order)

| Kind | Example | Reader | Status |
|---|---|---|---|
| Passive | The cat was chased by Fido. | — | — |
| It-cleft | It was Fido that chased the cat. | cleftTemplate | T |
| Pseudo-cleft (thing) | What Fido chased was the cat. | pseudoCleftTemplate | T |
| Pseudo-cleft (place, time, reason) | The yard is where Fido is going. Yesterday was when… That's why… | — | ✗ |
| Topic first | The cat, Fido chased. Cats, Fido chases. | topicFirstTemplate, pluralTopicFirstTemplate | T |
| Negative inversion | Never does Fido bark. | negativeInversionTemplate | T |
| Place inversion | In the yard sat a dog. Here comes Fido. | — | — |
| Quotation inversion | "Sit," said Rover. | — | — (see §7.2 for every position of a quotation) |
| Extraposition | It is true that Fido barks. It bothered Rover that Fido barked. | assertedExtraposition, likelihoodExtraposition, extraposedSubjectTemplate | T |
| Existential | There is a cat in the yard. | existentialPlacedTemplate | T |
| Dislocation | Fido, he is green. He is green, Fido. | (soft failure skips) | ◐ |
| Heavy object last | Fido gave to Rover the biggest ball he had. | — | — |
| Particle placement | chased away the cat / chased the cat away | particleVerb, separatedParticlePredicate | T |

---

## 9. Discourse

| Kind | Example | Reader | Status |
|---|---|---|---|
| Pronoun across sentences | Fido is a dog. He is green. | WithAntecedents, lastThings | ✓ (he, they) |
| "The N" for something mentioned | A dog came. The dog barked. | WithInstances | T |
| "Another", "the other" | One dog barked; the other slept. | — | — |
| Discourse markers | Once upon a time, … One day, … Of course, … | discourseFirstTemplate | T |
| Connectives | Then Fido barked. However, Rover slept. | — | — |
| Vocative | Fido, the cat is outside. | — | — |
| Speaker and listener | I, you, here, now | — | ✗ |

---

## 10. From inventory to grid

The grid should be generated from this inventory rather than written by hand: each choice in §1–§8 is a column of values, and a run reads every **pair** of values together at least once (pairwise testing: most interactions involve two features, and every pair is covered by a few hundred sentences where the full product would be millions). Each sentence is checked as now: the question asked before (a control), the statement, the question after.

Order of work this suggests, largest holes first, one composing piece each:

1. Lists of three or more (§4.2): ~110 failed cells.
2. Floating quantifiers (§4.2): 35.
3. Relative clauses with a copula or negation (§4.1): 51.
4. Adverbials as data (meaning × form × position, §6): noun-phrase times, fronted places, two end adverbials in either order, place pseudo-clefts: ~100.
5. Wh-questions on any role, including stranded prepositions (§1.2): ~30.
6. Commands, minor sentences, ellipsis (§1.3–1.6): not in the grid yet; each needs its meaning decided (a request, a feeling, a recovered predicate), which touches the representation.
7. Speaker and listener (I, you): §4.2, §9; needed for commands and for "I'm going to the park".
