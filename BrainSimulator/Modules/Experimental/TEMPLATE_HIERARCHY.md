# Template hierarchy

A design for covering the grammar inventory (`GRAMMAR_INVENTORY.md`) with one composing template per part, organized in levels, built mostly from the templates we have. Designed 2026-12-24; being built the same day, recognition only (generation later, user decision).

**Tracker** (order of work, §4):

| Step | Status |
|---|---|
| 1. Lists, floating quantifiers | done: commaList, longerCommaList, listedNounPhrase (+ serial comma order), floatedQuantifier, quantifiedPredicate; a list needs "and" (user) |
| 2. Adverbials | done: class `adjunct` ("adverbial" is the -ly inflection's name), placeAdjunct, locativeAdjunct, mannerAdjunct, timeAdjunct, timeNounAdjunct, subordinateClause (meaning from the subordinator), adjunctPredicate, adjunctClause, adjunctFirstClause; 11 templates merged; "if" keeps its rule templates; engine: a clause may end before a joining match; generation: several nested elements in one template (SayNested) |
| 3. Gaps, wh-questions, relatives | done as data derived at load: `DeriveGappedTemplates` (Knowledge.cs) makes, from each predicate, copula complement, adjunct and prepositional phrase, one variant per noun phrase left out (open `gapRole`), place left out (`placeGapRole`) or part replaced by its gapped class (the gap passes up); gappedPredicate1/gappedMotion1 deleted; objectQuestion, whereMotionQuestion, relatives, topics, pseudo-cleft fill the gap role; new placeCleftTemplate (+ first order); subjectRelativePhrase takes any predicate. Not merged yet: the 11 wh-question templates into whQuestion/whAdverbialQuestion (they work; merging waits for generation) |
| 4. Reports, quotations | reports done: reportPredicate (+ "that" and "the fact that" orders) replaces 6 templates; questions come from the frames; parentheticalReport. Quotations not yet (quote marks as words) |
| 5. Passives, comparatives, noun-phrase parts | done, read only: passivePredicate, agentPassivePredicate, superlativePhrase, equativeComplement, adjectivePrepositionComplement, adjectiveInfinitiveComplement, enoughAdjective, quantifiedNounPhrase, predeterminerPhrase, partitivePhrase, numberPartitivePhrase, bothNounPhrase, eitherNounPhrase, thatClauseNounPhrase; also whichSubjectQuestion, mannerQuestion, dislocationTemplate. Dropped after a try: compoundNoun (an unknown adjective read as a noun modifier: "the hungry dog"), gerundNounPhrase (with the gaps, "Rover chasing" read as a guessed verb and its object) |
| 6. Verb frames | not started (word data; needs a decision on where frames come from) |
| 7. Commands, ellipsis, minor sentences | waiting for their meanings (the representation work), as planned |
| 8. Grid pairwise | not started |

**Grid after steps 1-5** (2026-12-24, `INTERPRET_GRID=1`, 28 min): 871 cells, ✓ 801, ✗ 69, s 1, no S or Q: every statement but one is read, and every question. What is left is answering: "Who barks?" (14), recipient past and negated and "what ... to the cat" (42), "who" with a pronoun subject and with "the N that isn't Fido" (raw answer, 6), described subjects in a few questions (6), "In the yard, the dog that chased the cat chased the cat" (s). Examples: "I'm"/"I'll" (I is no referent yet) and "Suzie, Karen, and Mary are girls" ("girl" is not in the vocabulary, so "girls" is guessed an adjective). Tests: `UKS.Tests/ModuleInterpretHierarchyTests.cs` (47 cases).

**Open after the first build** (2026-12-24):
- Read but stating nothing: "as big as Rover", "eager to play" (the adjective is no relationship type the store takes).
- Not read: "afraid of the cat" (w:of is no preposition), "some of the dogs" (w:some is an article), "That Fido barked bothered Rover" (a clause can end only before a joining word or match).
- Answers, not templates: "What does Fido hand to the cat?" (a question about a nested event), "Who barks?" (the store finds no link for an open subject and no target: [??→barks.?]), "Why is Fido hungry?" drops the reason's negation ("Because Fido ate"), "Rover said Fido is brown" then "Is Fido brown?" says yes.
- Merges not done because generation uses the templates: nounPhrase1/nounPhrase5/stackedAdjectives into modifiedNoun, the wh-question templates, the relative-clause templates, the extrapositions.

**Decisions for the rest** (user, 2026-12-24):

| # | Question | Decision |
|---|---|---|
| 1 | I and you | In input, "I" is the user and "you" the system; in the system's output they are reversed. |
| 2 | Commands | The understood subject is "you", resolved to whoever is addressed: "Fido said to the cat, go home" means the cat goes home. (Proposed, not contradicted: held as a request, not asserted.) |
| 3 | Verb frames | Both: WordNet's frames as weak starting ones, strengthened or weakened by experience. A frame only ranks readings, never forbids one, and covers only the verb's own complements: any number of adjuncts may follow any verb. |
| 4 | Ellipsis | Deferred, to be part of the pronoun antecedent system. |
| 5 | Minor sentences | A speech act kept in sentence memory, not knowledge (proposed, not contradicted). |
| 6 | Degrees | `[fido->big.equal->rover]`, `big.most` within a class; "too ... to" is the adjective plus "can't". |
| 7 | Generation | After the reading templates are finished, together with the remaining merges. |

## Lists and adjuncts first (2026-12-24)

- "In the yard, Fido, Rover and Spot chased the cat." took over 700 s and is read in under 1 s (`WordsRead` remembers inner
  readings). The place is the yard alone (`firstConjunctRole`), and each subject's event is stated and placed.
- "This afternoon, Fido and Rover ..." is no list of three (`isListedApart`).
- "Fido is a dog that barks/that is brown." is read (relative "that" is not definite; a description may have no target).
- Grid: 856 of 871 answered as expected, 15 wrong, none unread.
- Known: "Fido has gone the yard." for "went to the yard"; "Does a dog have legs?" says "No, a dog has 4 legs."; "Fido is one
  of the dogs", taught, isn't read.

**Answering, first pass** (2026-12-24):
- "Who barks?": `FindLinks` with only the type known searches the type's links and those of types entailing it (never is-a).
- A question about what is attached to an event (recipient, place, manner): the auxiliary's tense and negation go to the event (`WithLent`; `lendsToEvent` is gone), and `Execute` asks the event first, then the attachment of each one found; `AttachedRefutation`: not handing it to the cat says nothing about Rover. Also fixes "Did Fido chase the cat in the yard?".
- Saying them: `EventOf`/`WithEventType` lend a modifier to the event; `negatedDoPredicate` (saysOnly) says "does not chase", which had been a raw relationship.
- Known slow: saying a negated event with an attachment (about 12 s, for the generation phase).
- Left: "who" with an unresolved pronoun or "the N that isn't Fido"; described subjects in some questions.

**The result in numbers.** About 132 templates cover every row of the inventory: 71 of today's 118 kept (10 of them words-about-words), 47 merged into 18 general ones, and 43 new. Today's 118 cover about a third of the inventory, because many of them are the same construction written for one shape each.

**The idea.** A sentence is a combination of parts; each part is one template; a template takes the *classes* of the parts below it, never particular sentences. A taught template or idiom sits under the general one it specializes and wins by specificity (`Preferred` → `LiteralsLessThanAnother`). "He kicked the bucket over the fence" (the idiom read where the literal reading should win) is a known later problem of that ranking, not of the hierarchy.

---

## 1. Mechanisms: what makes a few templates cover many cases

Each exists already in some form; the column says what it needs.

| Mechanism | What it does | Exists as | Needs |
|---|---|---|---|
| **Heads** | A phrase stands wherever its head word's class stands ("is not" where an auxiliary stands, "the black dog" where a noun phrase stands) | `wordPhrase` + `headRole`, `FitsClass` | Nothing; used more |
| **Open roles** | A part's meaning leaves a role open (the predicate's subject, an adverbial's event); the template that contains it fills the role by reference | `meansRelationship`, `staysOpen`, `FillOpenRoles` (clauseTemplate fills a predicate's subjectRole) | Any role, at any depth (below) |
| **Gaps** | A clause with one part left out; its role stays open until something outside fills it (a question word, a relative's head, a topic) | Only `gappedPredicate1`/`gappedMotion1`: a bare verb whose complementRole is open | One general mechanism (§1.1) |
| **Lending** | Words that modify the relationship (not, can, tense, a number) go to the meaning of the reading they're in | `Lent`, `modifiesRelationship`, `lendsInflection`, `lendsMeaning` | Nothing |
| **Distribution** | A list means each member | `distributes` | Nothing |
| **Word orders** | Another order of a template, with its own words, takes its meaning | `wordOrderOf`, `ApplyWordOrders` | Nothing; used more |
| **Meaning from the word** | A general template's relationship comes from its word: a preposition, a subordinator, a reporting verb | `w:under` → located.under, `reportsAs` | Subordinators and time nouns as data |
| **Recursion** | A template's result is of a class it takes, so parts nest ("the dog in the yard in the house", two adverbials in either order) | Left nesting (`compoundTemplate`, `nounPhrase4`) | Right nesting, where needed |
| **Specific under general** | Idioms, taught templates and meta-language sit under general templates and win when they fit | `Preferred`, `LiteralWords` | Placement in the is-a tree |
| **Word data** | What a word allows: a verb's frames, an adjective's complement, agreement | Word classes, `expectsTarget`, `excludesTarget` | Verb frames (REPAIRS item 11) |

### 1.1 Gaps, the one new engine mechanism

Today a gap is a template: `gappedPredicate1` is a verb with no object, meaning `[subjectRole→verb→complementRole]`, and `objectQuestion`, `pseudoCleftTemplate`, `topicFirstTemplate`, `objectRelativePhrase` fill its open complementRole with the question word, the topic or the head. Every other gap would need another such template: a gapped recipient, a gapped place, a gapped object of a preposition.

General form: **an element of a predicate may be left out; its role stays open; a template containing the gapped part declares which role its filler fills.** "Who does Fido hand the ball to?": `recipientPredicate` with its recipient noun phrase left out (the "to" stays), so `[[subjectRole→hands→ball]→recipient→recipientRole]` is open in recipientRole, and the question word fills it. "What do you think Fido chased?": the open role passes up through the report predicate to the question.

- Binding stays by roles, never positions: the gap is the role left open, not a place in the word order.
- Which elements may be left out is data (a property of the element's class: noun phrases yes, verbs no).
- Fallback if the engine change resists: a gapped variant of each predicate pattern as data (about 12 templates), the current approach extended.

---

## 2. The levels

Columns: the template (existing name, or new in *italics*), its words, its meaning, the inventory rows it covers, and where it comes from (**keep**, **merge** of which existing ones, **new**).

### Level 1: word classes

Data in BasicWords, no templates. Additions the levels below need: `determiner` over article, demonstrative, possessive determiner, quantifier, number (so one noun-phrase template takes them all); `subordinator` members with their meanings (because → BECAUSE, if → conditionalOn, when/after/before → AFTER, although, until, unless, while, since, so that); `timeNoun` (afternoon, morning, week) and time determiners (this, last, next, every); `linkingVerb` (seems, becomes, looks, feels); `formula` (hello, thanks, sorry, ouch); `coordinator` members (or, nor, so, yet) and the phrase ", and"; semi-modals as `modalAuxiliary` phrases (have to, ought to, be able to, going to).

### Level 2: noun phrases

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| nounPhrase3 | noun | the noun | names, bare plurals, pronouns | keep |
| nounPhrase2 | determiner noun | the noun, described by the determiner | the dog, this dog, my dog, every dog, no dog, three dogs | keep; widened from article to determiner (takes in noNounPhrase's role) |
| *modifiedNoun* | adjective noun.head (wordPhrase) | noun described by adjective | the black dog, a small brown dog, black dogs | merge nounPhrase1, nounPhrase5, stackedAdjectives |
| *compoundNoun* | noun noun.head | head, modified | the dog house | new |
| nounPhrase4 | NP preposition NP | described referent | the dog in the yard, the dog without a tail | keep |
| *relativeNounPhrase* | NP relativePronoun gapped-clause | described referent | the dog that chased the cat, the cat that Fido chased, the dog that isn't Fido | merge subjectRelativePhrase, objectRelativePhrase |
| *bareRelative* | NP gapped-clause | same | the cat Fido chased | merge bareObjectRelativePhrase (wordOrderOf relativeNounPhrase) |
| participlePhrase | NP participle … | described referent | the dog chasing the cat, the cat chased by Fido | keep, widened to past participles |
| possessivePhrase | NP 's noun | owned-by | Fido's ball | keep |
| namedNounPhrase | NP named noun | namedAs | a girl named Lucy | keep |
| *appositiveNounPhrase* | NP , NP , | the same thing | Fido, a dog, … | merge appositiveClauseTemplate |
| conjoinedNounPhrase | NP coordinator NP | each (distributes) | Fido and Rover, Fido or Rover | keep, coordinator class instead of w:and |
| *commaList* | NP , NP | each (distributes) | Fido, Rover and Spot; with ", and" as a coordinator phrase | new |
| *correlativeNounPhrase* | both/either/neither NP coordinator NP | each | both Fido and Rover | new |
| *predeterminerPhrase* | all/both/half NP | the group, each | all the dogs, both the cats | new |
| *partitivePhrase* | quantifier of NP | part of the group | some of the dogs, one of the cats | new |
| *factNounPhrase* | complementNoun that clause | the proposition | the fact that Fido barked | merge nounComplementReport (its reportingVerb part becomes the predicate) |
| *thatClauseNounPhrase* | that clause | the proposition | That Fido barked bothered Rover | new |
| *gerundNounPhrase* | verb.presentParticiple … | the event | Running is fun; likes playing | new |
| *infinitiveNounPhrase* | to predicate | the event | To run is fun | new |
| *freeRelative* | wh-word gapped-clause | the thing or place the gap names | what Fido chased, where Fido is going; I know where Fido is | merge embeddedQuestion, pseudoCleftTemplate (with copula, §2.10) |
| *whetherClause* | whether/if clause | the open question | I wonder whether Fido is green | merge whetherQuestion |

### Level 3: adjective and adverb phrases

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| negatedAdjective | not adjective | not | not green | keep |
| intensifiedAdjective | degree adjective/adverb | the word | very green, very quickly | keep, widened to adverbs |
| conjoinedAdjective | adjective coordinator adjective | each | small and black | keep, coordinator class |
| comparativeComplement | adjective.comparative than NP | more | bigger than Rover | keep |
| *superlativePhrase* | the adjective.superlative | most | the biggest dog | new |
| *equativeComplement* | as adjective as NP | same degree | as big as Rover | new |
| *adjectiveComplement* | adjective PP / that clause / to predicate | the adjective's relationship to it | afraid of the cat, happy that Fido came, eager to play | new |
| *tooEnoughPhrase* | too adjective (to …) / adjective enough | degree | too big to fit | new |

### Level 4: the verb group

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| auxiliaryVerb | auxiliary verb.head | lends the auxiliary | does chase, did go, will go, should play | keep |
| progressiveVerb | be verb.presentParticiple | ongoing | is chasing | keep |
| perfectVerb | have verb.pastParticiple | past (for now) | has gone | keep |
| *passiveVerb* | be verb.pastParticiple | passive: the subject is the target | is chased, was being chased | new |
| negatedAuxiliary | auxiliary not | not | is not, can't | keep |
| modalPredicate | modal predicate | lends the modal | can bark, should be green | keep |
| negatedModalPredicate | modal not predicate | (said only) | can not read | keep |
| particleVerb | verb particle | verb.particle | ate up | keep |
| *floatingQuantifier* | auxiliary quantifier (wordPhrase, head auxiliary) | nothing added (the list already distributes) | are all green, can both bark | new |
| *quantifiedPredicate* | quantifier predicate.head | same | Dogs all bark. Fido and Rover both bark. | new |
| *middleAdverb* | adverb verb.head | the adverb's meaning | Fido often barks, has always barked | new |

Semi-modals (have to, used to, going to) and linking verbs are word data, not templates.

### Level 5: predicates (clause patterns)

All `meansRelationship` with the subject role open (as now); each checks the verb's frames once verb frames exist.

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| intransitivePredicate | verb | [S→verb] | SV | keep |
| actionPredicate | verb NP | [S→verb→O] | SVO; with freeRelative, whetherClause, gerund or fact noun phrases as O, also "knows where Fido is", "likes playing" | keep |
| copulaPredicate + attributeComplement, classComplement, placeComplement, placeAdverbComplement, negatedComplement | be complement | [S→is/is-a/located→C] | SVC, SVA | keep (copula widened to linking verbs: seems happy, became a hero) |
| motionPredicate | verb direction | [S→goes→place] | SVA motion | keep |
| possessionPredicate, quantityPredicate | have (number) NP | has / has.N | possession | keep |
| ditransitivePredicate | verb NP NP | nested recipient | SVOO | keep |
| recipientPredicate | eventPredicate to/for NP | nested recipient | SVO + to/for | keep, preposition widened |
| *complexTransitive* | verb NP complement | [O→is/is-a→C], caused by S | SVOC: made Fido happy, named the dog Rover | new |
| infinitivePredicate, raisingPredicate, causativePredicate, objectControlPredicate, subjectControlPredicate | verb (NP) (to) predicate | as now | infinitive and bare-infinitive objects | keep |
| separatedParticlePredicate | verb NP particle | verb.particle | chased the cat away | keep |
| conjoinedPredicate | predicate coordinator predicate | each | chased the cat and ate dinner | keep, coordinator class |
| *reportPredicate* | reportingVerb clause | [clause→statedBy→S] (heldPossible) | said Fido is green; with auxiliaryQuestion and subjectQuestion: Did Rover say …? Who said …? | merge reportTemplate (a clause today; a predicate it composes with every question and modal) |
| *reportThatPredicate* | reportingVerb that clause | same | said that Fido is green | merge reportThatTemplate (wordOrderOf) |
| *quotationPredicate* | reportingVerb , quote | same, words kept | Mary said, "Fido is outside." | new |

### Level 6: clauses

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| clauseTemplate | NP predicate | fills the subject | every statement | keep |
| auxiliaryQuestion | auxiliary NP predicate | the predicate, asked | yes/no questions, negative questions ("Doesn't Fido bark?" via negatedAuxiliary) | keep |
| copulaQuestion | be NP complement | asked | Is Fido green? | keep |
| (gapped clause) | a clause with one part left out | its role open | inside questions, relatives, topics, clefts | the mechanism, §1.1; replaces gappedPredicate1, gappedMotion1 |
| *commandClause* | predicate (sentence start) | the predicate, its subject the listener, as a request | Go home. Don't bark. Please sit. | new (meaning: representation) |
| *letClause* | let NP predicate | a suggestion | Let's go. Let Fido go. | new |

### Level 7: adverbials

One class `adverbial`; each member `meansRelationship` with the **event role open** (an adverbial is to a clause what a predicate is to a subject), its relationship from its word.

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| prepositionalPhrase1 | preposition NP | [E→preposition's relationship→NP] | in the yard, with a stick, for an hour | keep (now also an adverbial) |
| destinationPhrase | direction NP | located (destination) | to the yard | keep |
| (adverbs) | locativeAdverb, timeWord, mannerAdverb | their meanings | outside, yesterday, happily | word data |
| *timeNounPhrase* | timeDeterminer timeNoun | atTime | this afternoon, last week, every day | new |
| *subordinateClause* | subordinator clause | [E→subordinator's link→clause] | because …, if …, when …, after …, although …, until … | merge becauseTemplate, whenClauseTemplate, beforeClauseTemplate, afterClauseTemplate, conditionalTemplate (their second halves) |
| *purposeInfinitive* | to predicate | purpose | to get the ball | new |
| *participleClause* | participle … / having participle … | prior or simultaneous event | Having eaten, …; Barking loudly, … | merge priorEventTemplate |
| *adverbialEnd* | clause adverbial | the adverbial with its event filled by the clause | every adverbial last; two in either order by recursion ("yesterday in the yard", "in the yard yesterday") | merge placedPredicate, placedAdverbPredicate, mannerPredicate, timedClauseTemplate, and the clause+subordinator templates above |
| *adverbialFirst* | adverbial (,) clause | same (wordOrderOf adverbialEnd) | Yesterday, …; In the yard, …; This afternoon, …; Because …, …; If …, … | merge timeFirstTemplate, becauseFirstTemplate, whenFirstTemplate, conditionFirstTemplate |

A rule ("A if B") stays a rule: `Execute` writes it from conditionalOn whichever template made it. Middle position is `middleAdverb` (level 4).

### Level 8: sentence types

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| (statement) | a clause | | | clauseTemplate |
| (yes/no) | | | | auxiliaryQuestion, copulaQuestion |
| *whQuestion* | wh-phrase inverted gapped clause | the gap asked | What does Fido chase? Who does Fido hand the ball to? What does Fido hand to the cat? What is Fido? What color is Fido? Where is Fido? How many legs does a dog have? Which dog is green? Whose ball is red? | merge objectQuestion, whereMotionQuestion, frontedQuestion, wildcardClassificationQueryTemplate, wildcardAttributeQueryTemplate, wildcardActionQueryTemplate, howManyPossessionQueryTemplate |
| *whAdverbialQuestion* | wh-adverb inverted clause | the adverbial asked | Where did Fido chase the cat? When was Fido in the yard? Why is Fido wet? How did Fido run? Where was Fido before? | merge whereEventQuestion, whenQueryTemplate, whyQueryTemplate, whereBeforeQueryTemplate |
| subjectQuestion | wh-word predicate | subject asked | Who barks? Who said that …? | keep (reporterQuestion goes) |
| whereComplement, askedClassComplement | where; what noun | wh-phrases | | keep, as wh-phrase members (with which noun, whose noun, how many noun, how adjective: new data) |
| tagQuestionTemplate | clause , auxiliary pronoun | asked | …, isn't he? | keep |
| *alternativeQuestion* | yes/no question with "or" | which | Is Fido green or brown? | new |
| exclamationTemplate | what/how … gapped clause | the clause | What a big dog Fido is! How big Fido is! | keep, on the gap |
| knowQuestionTemplate, tellQuestionTemplate | Do you know …? Tell me … | the embedded question asked | | keep, specific under actionPredicate + freeRelative |

### Level 9: combining clauses

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| compoundTemplate | clause coordinator clause | conjoinedWith | and, but, or, so, yet | keep, coordinator class |
| *correlativeClause* | either clause or clause / not only … but also | each | | new |
| *comparativeClause* | … than NP auxiliary | the comparison | bigger than Rover is | new |
| (subordination) | | | | adverbials, level 7 |
| (reports) | | | | reportPredicate, level 5 |
| *quotationAfter* | quote , NP reportingVerb | statedBy | "Fido is outside," Mary said. | new |
| *quotationAfterInverted* | quote , reportingVerb NP | same | "Fido is outside," said Mary. | new (wordOrderOf quotationAfter) |
| *splitQuotation* | quote-part , NP reportingVerb , quote-part | same | "Fido," Mary said, "is outside." | new |

### Level 10: rearrangements

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| *passivePredicate* | passiveVerb (by NP) | [agent→verb→S], agent open without "by" | The cat was chased (by Fido). | new |
| cleftTemplate | it be NP that/who gapped-clause | the clause | It was Fido that chased the cat; It was the cat that Fido chased | keep, on the gap (any role) |
| *pseudoCleft* | freeRelative be NP / NP be freeRelative | the clause, the gap filled | What Fido chased was the cat. The yard is where Fido is going. | merge pseudoCleftTemplate |
| *topicFirst* | NP , gapped clause | the clause | The cat, Fido chased. | merge topicFirstTemplate, pluralTopicFirstTemplate |
| negativeInversionTemplate | negative adverb auxiliary NP predicate | not | Never does Fido bark. | keep, widened to a negative-adverb class |
| *locativeInversion* | PP/here verb NP | located | In the yard sat a dog. Here comes Fido. | new |
| *extraposition* | it be adjective that clause | the adjective's relationship (asserted, likelihood, …) | It is true / likely that … | merge assertedExtraposition, likelihoodExtraposition |
| extraposedSubjectTemplate | it verb NP that clause | | It bothered Abrams that … | keep |
| existentialTemplate, existentialPlacedTemplate, existentialMarkedTemplate | there be (marker) NP (place) | introduce | There is a cat in the yard. | keep |
| weatherTemplate | it weatherVerb | | It is raining. | keep |
| *dislocation* | NP , clause with a pronoun | the clause, pronoun = NP | Fido, he is green. | new |
| *parenthetical* | clause , NP reportingVerb / clause , I think | the clause, held by the reporter | Fido is outside, I think. | new |

### Level 11: ellipsis

All take the missing part from the previous sentence (discourse), so all need the meaning of "the previous predicate", which `lastThings`-style memory could keep.

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| *auxiliaryPredicate* | auxiliary (too / not) | the previous predicate, with the auxiliary's modifiers | Rover did too. Rover can't. Fido did. | new |
| *soNeither* | so/neither auxiliary NP | the previous predicate of NP (not) | So does Rover. Neither does Spot. | new |
| *stripping* | NP too / not NP | same | and Rover too | new |
| *gapping* | clause and NP NP | the previous verb with new arguments | Fido chased the cat and Rover the dog. | new |
| *sluicing* | … wh-word | the open question | I don't know who. | new |
| *fragmentAnswer* | any phrase, alone | fills the pending question's open role | (Where is Fido?) In the yard. | new |
| *oneSubstitution* | determiner (adjective) one | the class of the previous noun | the black one | new |

### Level 12: minor sentences and discourse

| Template | Words | Meaning | Covers | From |
|---|---|---|---|---|
| *formulaUtterance* | formula (, NP) | a speech act or feeling | Ouch! Hello, Fido. Thanks. Sorry. | new |
| *vocative* | NP , sentence / sentence , NP | the sentence, addressed to NP | Fido, sit! Sit, Fido. | new |
| *nounPhraseExclamation* | NP ! | introduces / notices | A dog! | new |
| *verblessQuestion* | what about NP / how about NP | suggestion or question | What about Rover? How about a walk? | new |
| discourseFirstTemplate, discourseFirstBareTemplate | marker (,) clause | the clause | Once upon a time, … | keep |
| replyWord | yes / no | answers the pending question | | keep (word data) |

### Words about words (meta-language)

Kept as they are, outside the hierarchy: classificationTemplate, bareClassificationQueryTemplate, wildcardClassificationPhraseQueryTemplate, inflectionOfTemplate, isInflectionOfTemplate, namingTemplate, synonymVerbTemplate, synonymNounTemplate, synonymAdjectiveTemplate, kindOfTemplate (10).

---

## 3. Does it build on the existing template set?

**Yes, mostly.** The hierarchy is today's design carried through, not a new one:

- **Kept: 71 of 118** templates (60%), unchanged or with one class widened (article → determiner, w:and → coordinator, to → to/for, copula → linking verb).
- **Merged: 47 into 18.** These are the shape-by-shape templates the grid showed as gaps' cause: 11 question templates → whQuestion and whAdverbialQuestion; 9 clause+adverbial templates and 5 adverbial-first ones → adverbialEnd, adverbialFirst and subordinateClause; 3 report questions → none (reportPredicate composes with the question templates we have); 3 relative-clause templates → 2; 3 noun-phrase-with-adjective templates → 1.
- **New: 43.** Most are rows nothing reads today (commands, minor sentences, ellipsis, passives, quotations, lists, quantifiers). Each is one template, because the mechanisms already exist.
- **Mechanisms: all but one exist.** Heads, open roles, lending, distribution, word orders, meanings from words and specificity are used as they are. The new one is gaps on any role at any depth (§1.1), which generalizes `gappedPredicate1` + `FillOpenRoles`; its fallback is data only.

The grid's failures map onto it directly:

| Grid failure | Fixed by |
|---|---|
| Lists of three (~110 cells) | commaList |
| all / both (35) | floatingQuantifier, quantifiedPredicate |
| the dog that isn't Fido (51) | relativeNounPhrase on the gap (a copula predicate gapped in its subject) |
| this afternoon (42) | timeNounPhrase |
| The yard is where … (28) | freeRelative + pseudoCleft |
| In the yard, … (14); yesterday in the yard (14) | adverbialFirst; adverbialEnd's recursion |
| Wh-questions on a recipient (20) | whQuestion on the gap |
| Who barks? (12) | subjectQuestion with intransitivePredicate (a bug, not a missing template) |
| Recipient negated / past (22); raw "who" answer (4); progressive question with a described subject (3) | answering bugs, not templates |

**What it does not do by itself:**

1. **Verb frames.** General predicates accept any verb; without frames, ambiguity grows ("found a treasure map" as a recipient). Frames are word data, learned or from WordNet's verb frames.
2. **Meanings beyond facts.** Commands, formulas, exclamations, vocatives and I/you need a representation of requests, feelings and the speaker and listener. The templates can read them; what they mean waits for the representation work.
3. **Ranking.** More general templates give more readings; choosing among them leans more on Fit and specificity. "He kicked the bucket over the fence" is the example to come back to.
4. **Generation.** Every merged template must also be said; the saysOnly templates stay until the general ones can say what they said.
5. **Performance.** More recursive templates mean more matches per sentence; the activation search has held up so far, but the grid's timing should be watched per level.

---

## 4. Order of work

Each step: the grid's cells for it first (as tests), then the templates, then the grid again; replaced templates deleted from saved networks (Knowledge.cs, as before).

1. **Level 2 lists and level 4 quantifiers** (commaList, floatingQuantifier, quantifiedPredicate): data only, ~145 grid cells.
2. **Level 7 adverbials** (adverbial class with an open event role, timeNounPhrase, subordinateClause, adverbialEnd, adverbialFirst; merging 14): ~100 cells, and the largest simplification.
3. **The gap mechanism** (§1.1), then whQuestion, whAdverbialQuestion, relativeNounPhrase, freeRelative, pseudoCleft, topicFirst on it (merging 18).
4. **Level 5 reportPredicate** (merging 5), then quotations (with quote marks as words).
5. **Passives, comparatives, remaining noun-phrase parts.**
6. **Verb frames** as word data, checked by the predicates.
7. **Commands, ellipsis, minor sentences**, when their meanings are decided with the representation.
8. **Grid from the inventory, pairwise**, as each level lands.
