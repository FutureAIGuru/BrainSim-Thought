# Repairs batch (2026-12-23)

Asked: "batching all these repairs in whatever order you find efficient". Same rules as the constructions batch: a
headless test first (`UKS.Tests/ModuleInterpretRepairTests.cs`), data before code, the item's tests plus a smoke subset;
an item that resists a bounded effort is undone and marked deferred here; no commits.

Defaults (proposed, not contradicted): a definite noun in an event is an instance, an is-a statement in the present
is about the kind; an ambiguity nothing settles takes what was mentioned recently, else asks; learned frames and rules
are weighted and plastic.

| # | Item | Status | Notes |
|---|---|---|---|
| 1 | Teaching: a conjoined noun phrase is one unit meaning only its first conjunct ("Spot and Kenny are both dogs" explained by "Spot and Kenny are dogs" rejected); the Added box hides the reason | done | `Unit.Conjuncts`; `MeansOperand` matches any conjunct; identical learned patterns deduplicated; `explanationProblem` says why in the Added box |
| 2 | "the cat" in an event is an instance (found or made), not the class | done | `Instances.cs`: a definite singular in an action is the recent/only instance or a new `cat0`; other relationships only reuse one; never is-a or words about words; `InstanceInAction` when the class satisfied a description |
| 3 | One name, two things: a new sense for a different thing ("Felix" the horse and the cat); the same thing learned twice is a merge | done | `Senses.cs`: `CouldBeTheSame` → `Merge`; else a second thing (`felix1`) and a second `means` on the word |
| 4 | Ambiguity: senses chosen by fit (a verb's expected subject: "Felix neighed"), then recent mention, else asked | done | `WithSenses`: what the relationship expects, then what is known (`KnownFit`), then recency, then the first (a name's choice is noted) |
| 5 | Ambiguity: "Fido is in the pen", "with the telescope / collar", "It was hungry / It rolled away", "chased the cat in the yard" | done | pen by expectsTarget; with/in by `AttachmentFit` (event unless known of the class; `[with->describesAs->has]`); "it" by `BestKnownFit` among the last sentence's things |
| 6 | Learning: rule shapes from "Yes/No, because": inverse, symmetric, entailment, exclusive, general rule | done | `LearnRule`: symmetric (isCommutative), inverse (inverseOf, asked reversed), entailment (`entails` + `??.` pattern), transitive, a rule about the thing asked (IF); a "No, because" of exclusive values → isExclusive on their shared class |
| 7 | Learning: "Pursue means chase" (synonyms), "A beagle is a kind of dog" | done | `synonymVerb/Noun/AdjectiveTemplate` + `synonymAction` (`Synonyms.cs`): the word takes the other's meaning, classes (if new or guessed) and language; a learned verb's facts move. `kindOfTemplate` |
| 8 | Learning: a learned verb is placed (under action) | done | data: `[learnedRelationship->is-a->action]` |
| 9 | Learning: a rule from two told reasons of the same form | done | `KindSharingTheRule`: the same rule about another member of a class this thing is in → one rule about the class; core: a class rule's conditions hold of the member asked (`MemberCondition`, UKS.Query.cs) |
| 10 | Learning: learned templates differing in one literal word generalize | done | `GeneralizedTemplate`: two learned templates alike but for one literal word of a shared class → a third with that class's wildcard |
| 11 | Learning: verb frames (object, recipient, clause) from unambiguous readings | partial | data: `[recipient->excludesTarget->location]` (`ReachesExcluded` drops such a reading when bound): "came to the yard" is a place. Learning which verbs take a recipient/clause is deferred |
| 12 | Noun complement clauses ("the idea that ...") | done | `nounComplementReport` ("knows the fact that ...", `complementNoun`) |
| 13 | Extraposition ("It bothered Abrams that Browne barked") | done | `assertedExtraposition` (true, certain), `likelihoodExtraposition` (likely, possible: `hasLikelihood`, held possible), `extraposedSubjectTemplate` ("It bothered Abrams that Browne barked") |
| 14 | Verb-phrase coordination ("chased the cat and ate dinner") | done | data: `conjoinedPredicate` (a predicate meaning both; the clause fills the subject into each) |
| 15 | Questions about the new facts (why from a told reason, what did X say, what happened after) | done | "Why ...?" from a told BECAUSE (`ToldReason`); "What did Rover say?" (`[says->inverseOf->statedBy]`, asked untensed); `reportQuestion`, `reporterQuestion` ("Did Rover say ...?", "Who said ...?": `ReportsOf`, matched by structure). Not yet: "what happened after" |
| 16 | Saying reports, because/after clauses, negated modals | done | reports said back (`SaidReport`, reply `reportState`); negated modals (`negatedModalPredicate` saysOnly, several modifiers lent at once, `AfterAuxiliary` skips the negation). Saying because/after clauses: not yet |
| 17 | Tense through embedding | no change | an embedded clause keeps its own tense ("Rover said Fido was green": was.is.?); no sequence-of-tenses rule |
| 18 | Phrasal verbs ("give up", "picked the ball up") | done | `particle` (up, down, away, out, off, back) modifies the relationship: `particleVerb` ("ate up the dinner": eats.up), `separatedParticlePredicate` ("chased the cat away") |
| 19 | Manner adverbs ("ran quickly") | done | `DerivedFormOf`: an unknown spelling the rules read as a known adjective's adverbial is a `mannerAdverb` (closed class) meaning the adjective; `mannerPredicate` → `[[fido→was.runs]→manner→happy]` |
| 20 | Counterfactual | done | a rule whose result has `would` is written without would and without the condition's past (`counterfactualRule`) |

Dropped: the speed item (the 1.4 s a sentence measured was MRS fresh mode, a new interpreter per sentence; a sentence
reads in 110-160 ms).

Checks at the end: headless wider set 660/660; WPF ModuleInterpretTests + Sequence 312 pass / 1 skipped (one expectation now
dog0/cat0); MRS (fresh) notRead 59 → 56, stated 35 → 38: newly read "The dog arrived and barked", "It bothered Abrams that
Browne barked", "It bothered Browne that Abrams chased cats"; every "the dog"/"my cat"/"the window" in an event is now an
instance (dog0, cat0, window0, cigarette0); nothing else changed.
Side effect: w:true makes "tree" ask "Did you mean "true"?" (a soft-failure test now says "fence").
