# ModuleInterpret: what works and what doesn't

Taken stock 2026-12-21, after nested templates step (f) (60 templates). Based on the code, the docs
(CLAUDE.md, NESTED_TEMPLATES.md, SOFT_FAILURE.md, SENTENCE_MEMORY.md) and probes made this month;
nothing new was tested for this list. Update it as items move.

The system has a few hundred words in BasicWords.txt (and an optional 2,000-word KernelWords.txt).

## Works

### Reading statements
- Class, attribute, place, ownership and quantity: "Fido is a dog", "Fido is black", "Fido is in the
  yard", "A dog has four legs".
- Actions in present, past and ongoing tense; stored irregular verbs (52 action verbs).
- Indirect objects (2026-12-22): "Abrams handed Browne the cigarette" / "handed the cigarette to
  Browne" link the recipient to the event, `[[abrams→was.hands→cigarette]→recipient→browne]`. Not yet: asking
  for it ("Who did Abrams hand the cigarette to?"); saying it is untested.
- Stories (2026-12-22): discourse markers store nothing ("Once upon a time", "One day", "once", "of course",
  "all of a sudden"); "there was/were" introduces its noun phrase, with what follows it ("There was a cat in the
  doghouse": `[cat0→was.located→doghouse]`); "a girl named Lucy" makes Lucy a girl ("Once upon a time, there was a
  little girl named Lucy": `[lucy→is-a→girl]`, `[lucy→is→little]`, no girl0). Not yet: "there" as a place
  ("The cat is there"), "It is raining".
- Idioms (2026-12-22; 2026-12-23 no flag: a reading with more literal words beats one reading them through wildcards): a fixed phrase is one unit of its class and beats reading its words one by one: "in
  front of" (located.inFrontOf), "on top of", "next to", "kicked the bucket" (`was.dies`: an idiom's words lend it
  their tense, while "kicks the ball" stays literal). A start of 7; the way to add more is data (BasicWords), and later
  teaching, WordNet's multiword lemmas and corpus discovery.
- Infinitive complements (2026-12-22): "Lily wanted to play" is `[lily→was.wants→[lily→plays]]`; what is wanted is
  not stated. Any action verb takes one (so "arrived barking", read with "to" put in by soft failure, comes out as
  if arriving were wanting); which verbs take one should be learned.
- Negation and modals compose onto the relationship whatever words say them: "Dogs don't chase
  cats" = "No dogs chase cats"; "can't" = "No dogs can".
- The past tense uses the UKS history; a new place archives the old one ("Where was Fido before?").
- "and"/"but" join clauses; "yesterday" times a clause; "A if B" / "If B, A" store rules the UKS
  evaluates.
- Conjoined nouns and adjectives: "Fido and Rover are dogs", "chased the cat and the dog",
  "small brown dog".

### Questions
- Yes/no, who, what, where, when, why, how many, what color.
- Entailment answers modal questions: "Fido is chasing the cat" answers "Can Fido chase the cat?".
- "Why?" gives a reason ("Because Fido is outside."); a known fact can rule a question out
  ("No, Fido is in a yard.").
- A question with a condition: "Is Fido green if Fido is outside?".
- Answers copy the question's articles and singular/plural.

### Generation
- The same 60 templates read and say sentences.
- Tense, modals and number words in a meaning are said back.

### Referents
- "the black dog" is one thing (dog0), "a black dog" a kind, "the black dogs" a group.
- Possessives: "Fido's collar", "the dogs' feet"; 's is weighted as possessive / is / has.
- Naming relabels the thing: "The black dog is Rover" / "is named Rover" / "is called Rover".
- he/she/it refer to the sentence's subject, else the previous sentence's.

### Words
- Contractions (n't, 's, can't, won't).
- Regular plurals of known nouns read and spelled by rule; an unknown noun's plural guessed.
- ModuleInflect reads unknown inflected words by rule (washes → wash, smiled → smile).
- Regular verb forms are read and said by rule, not stored (2026-12-22: 55 removed from BasicWords):
  "barked" is the past tense or the past participle ("The dog has barked"); an unknown one
  ("glorped") is a new verb + past tense; a learned verb stores only its stem.
- Verbs stored by their stems (2026-12-22: KernelWords' 1,019 verbs, now `actionVerb`s): "want" means the
  relationship its third person names (wants.!, made when first read), its forms read and said by rule ("Fido
  wanted the ball", "What does Fido want?" → "Fido wants a ball."). BasicWords still stores its verbs by the third
  person.
- "Fido pursued the cat" explained by "Fido chased the cat" makes pursue another verb for chases.
- Misspellings corrected silently or asked about ("Did you mean ...?").
- Closed classes complete, so function words are never guessed.
- A capitalized unknown word becomes a name; within a sentence it is neither corrected ("Browne")
  nor guessed a plural ("Abrams").
- "The cat chased it" doesn't refer "it" to the cat; "itself" does.

### Recovery and diagnosis
- Soft failure rereads a sentence with up to two edits ("(I read it as ...)"), accepts unpunctuated
  questions, and learns mass nouns ("what is yogurt").
- The report says why nothing read a sentence and how each typed word was read.

### Other
- French reads in parallel, sharing knowledge (told in French, asked in English).
- Every input is kept in sentence memory with all its readings.
- Headless suite: 828 of 829 pass in about 4 minutes (the multithread test fails).
- WPF suite (Tests): 497 pass, 0 fail, 1 skipped (the thousand-sentence corpus test), 1 m 41 s.

## Partly works

- Learning a new verb ("Fido glorps Rover"): its own relationship, forms by rule; an explanation can
  later make it a known relationship.
- Teaching: cumbersome and unreliable. Every word of the pending sentence must be accounted for by
  the explanation; a wrong reading can be corrected only with typed relationships.
- Template strength: weights rise on success; nothing lowers them on failure and nothing prunes.
  Sentence memory is too short for reward and decay to matter.
- Entailment: only four rules.
- Soft failure takes the first edited reading that works, which can be wrong; wrong guesses never
  fade.
- Clauses: a clause with a conjoined subject passes on only its first relationship; only left
  nesting is built ("A and (B and C)" is not).
- Words about words: "The plural of mouse is mice" works; asking for a plural doesn't.
- Undo exists and is tested, but with sentence memory it is hardly used (journaling to be dropped).

## Doesn't work

### Sentence shapes
- Expletive "it": "It is raining" (it resolves to Fido).
- Verbs with no object: "Fido sleeps", "The fish swims", "No dogs can talk" (every relationship needs
  a target).
- Verb-phrase coordination ("laughed and danced"), "A, B and C".
- Relative clauses ("the dog that chased the cat"), passives ("was chased by"). Comparatives are read
  (2026-12-22: "Spot is bigger than Rover" is `[spot→big.more→rover]`) and would chain if `more`
  were known to be transitive (queries follow transitive relationships; that is to be learned), but not said, reversed ("smaller"), denied ("Is Fido bigger than Spot?" is
  "I don't know", not "No") or made superlative.
- Manner adverbs ("ran quickly"): spelled by the rules, read by no template.
- become, feel and give need shapes of their own.

### Questions
- "What did Fido do?" (`was.chases` is not under `was.action`).
- "Whose collar is red?", "What is the black dog called?", "Who is Fido?", "How many dogs are
  there?", "What is the plural of mouse?".

### Generation
- A negated modal ("can't chase") can't be said.
- "Has Fido gone to the yard?" → "Fido has went the yard."
- The first answer after a soft-failure reading is the raw relationship.
- A comma after a fronted time is spaced ("Yesterday , Fido").

### Words
- The kernel's verbs are bare stems, so their regular forms are still not read ("wanted"); BasicWords'
  verbs (third person + stem) are.
- A stored word blocks reading its spelling by rule: "building" is the noun, so "is building" fails.
- A guessed stem can be wrong ("pursued" → pursu, by the rules' default preference).
- A sentence-initial capitalized word ending in s is still guessed a plural ("Abrams barked" → abram).
- A word's class and its meaning are not paired (word senses deferred).
- "news" is taken as a plural.
- Pronouns check neither gender nor number.
- KernelWords is not loaded at startup; WordNetWords.txt is out of date (function words get open
  classes).

### Meaning
- Concepts are labels in an is-a tree, not grounded.
- Going somewhere doesn't make the goer located there.
- Context doesn't settle which of several things is meant.
- Two things can't be merged ("I already know Fido").
- No mental model: a sleeping dog can still chase.
- Discovered sentence patterns have no meaning.

### Scale and infrastructure
- About 11% of 300 TinyStories sentences are read, with or without the kernel; with the kernel a
  sentence takes about 2 s.
- Sentence memory fades older sentences for display only; nothing is deleted, so it grows without
  limit.
- Still 60 templates; a template is one word order, so either-order pairs ("A if B" / "If B, A")
  need two.
- Saved-network migration code grows with every change.
- Fixed 2026-12-21: `SequenceCache` (`UKS/UKS.Sequence.cs`) was a plain `Dictionary` that `Undo`
  enumerated (`UKS/UKS.Journal.cs:205`) while other threads could add sequences; every use now locks
  it.
- Fixed 2026-12-21: `Thought.Delete` copied its link lists without their locks (NullReferenceException,
  "Destination array was not long enough"); it now uses the locked copies `LinksTo`/`LinksFrom`/
  `LinksAsType`.
- Not fixed: `UKSMultiThreadTests.ConcurrentWritersReadersAndTheClockLeaveTheStoreConsistent` (which
  says it documents the gaps) still fails about 2 runs in 3. Each list is locked on its own, but a
  change that spans several isn't atomic: a link can be added to a Thought another thread is
  deleting (left pointing to the deleted Thought), a label lookup can race a delete ("its label finds
  another Thought"), and `SeqElement.FRST` reads links unlocked. Fixing these needs one store-wide
  write lock (or a single writer thread): a design decision.

## Direction (discussion 2026-12-21; nothing built)

Goal: BasicWords is a bootstrap. Given its words and a corpus, the system should find the abstract
knowledge (relationship properties, general rules, grammar) on its own, and reason with it.

### The gap between language and meaning
- Language side: sentences map onto a hand-made set of relationship types through hand-written
  templates; how parts combine is code (`Lent`, `Modified`, `AsQuery`), not template data; a word has
  one meaning; new mappings need a person explaining (often in bracket notation).
- Meaning side: the UKS declares forms (`isTransitive`, `isExclusive`, `inverseOf`, `isCommutative`,
  `entails`, `expectsTarget`, `recordsHistory`, inheritance) but uses few of them in reasoning
  (`isTransitive` since 2026-12-22: queries follow transitive chains); they are assigned by hand; persistence, containment, cause and time
  order are missing.
- Example: "Fido is in the doghouse. The doghouse is in the yard. Is Fido in the yard?" answers
  "No, Fido is in a doghouse." (location is exclusive and nothing knows containment chains; even a
  specific "if" rule doesn't help).

### What can't be said in sentences today
1. Facts about relationships (transitive, symmetric, inverse, exclusive, what they connect,
   entailment): no sentence can make a relationship its subject.
2. General rules: rules are about named things only; no variables ("If something is in a place...").
3. Facts about words beyond plurals: classes, synonyms, spelling rules, word order.
4. Corrections and identity: "that's wrong", "Rover and Spot are the same dog".
5. Not representable at all: events with no object, comparison and degree, order of events, causes as
   statements, beliefs, procedures.
Rules must be built as meaning, not words: today `Execute` writes rules as UKS text and parses it back
(`RuleText` → `ProcessSingleLineWithNesting`), a text step to remove. Capitalization and punctuation are
writing conventions some languages lack; they should be optional evidence, stated per language.

### Three pieces to close it
1. Language side: composition as template data, so a template's meaning says fully how its parts
   combine and generation is its exact inverse.
2. Meaning side: the UKS acts on every form it declares; a small set of forms is written in (as in
   core knowledge and in NARS, PLN, ILP, AMIE: fix the forms, learn the content), and an agent decides
   from the facts which form fits each relationship (classification among a few dozen forms, not
   open search).
3. Middle: an alignment agent over sentence memory pairs sentence shapes with the facts they come
   with, so new shapes get meaning from the corpus instead of a person.

### One pattern search for templates and rules
A sentence template and a rule are the same kind of thing: a pattern whose roles (wildcards, variables)
are bound by reference.
- Matching: binding a rule's conditions to facts is what generation's `BindMeaning`/`Unify` already do
  with a meaning pattern and its open roles.
- Finding: `DiscoverSequenceTemplates` and `Induce` generalize by keeping what two instances share and
  making a role of what differs (anti-unification, Plotkin's least general generalization, which ILP
  uses). A rule agent does the same over groups of links: `[fido containedIn doghouse][doghouse located
  yard][fido located yard]` and `[bone containedIn bowl][bowl located kitchen][bone located kitchen]`
  give `[x containedIn y][y located z] ⇒ [x located z]` (see Located vs. contained-in below).
- Difference: a sequence orders its elements (FRST/NXT), so what to compare is given; links have no
  order, so a group needs a seed (links sharing a Thought) and a small size (2-3 links). A sequence is a
  graph of FRST/NXT links, so a graph version would cover sequences as one case: one agent for word
  templates, sentence templates and abstract rules.
- Evidence as weights (`PlasticityAgents`), not counts; negative evidence from contradictions,
  negations, and AMIE's rule: a predicted fact that is absent counts against a rule only if the subject
  has some known value for that relationship.
- Needed in the UKS: rules with variables, applied with their weight as confidence; derived facts kept
  apart from told ones (as entailment does), so the agent doesn't learn from its own guesses.

### Located vs. contained-in
English "in" is sloppy; the UKS can be precise. Today `w:in` means only `located.!` and the doghouse is
a `location`, so the sloppiness is built into BasicWords.
- Three relationships, not one: contained-in (an object inside an object: the bone in the bowl),
  located (an object at a place: Fido in the yard), part-of (a place within a place: the yard in the
  town). A doghouse is both an object and a place.
- Contained-in and part-of are transitive. Located is not transitive by itself; it is carried along by
  the others: `[x containedIn y][y located p] ⇒ [x located p]` and `[x located p][p partOf q] ⇒
  [x located q]`. So the rule form to look for is "R carries S along", `[x R y][y S z] ⇒ [x S z]`;
  transitivity is the case R = S.
- Exclusivity then belongs to located among places neither of which is part of the other (yard vs.
  kitchen), not to every pair of places (doghouse vs. yard).
- Interim (2026-12-22): "in" is still only located, and "Yes, because Fido is in the doghouse and the
  doghouse is in the yard" learns located transitive (R = S). The crawl no longer lets a result override
  one reached through it, so Fido is in both and stays in the doghouse; a told fact a chain already gives
  is not stored ("I already know that."); "Where is Fido?" gives the innermost place. Since located.near
  and located.under inherit the learned transitivity, they chain too (wrong for near): the three
  relationships above would fix that.
- "in" also means time ("in 2020"), states ("in a hurry", "in love"). Reading has to pick the
  relationship from what the target is (`expectsTarget`: located expects a place, contained-in an
  object): the word-sense gap, which this makes concrete.

### Learning from correction (probably the most common situation)
The system answers; it is told the answer is wrong and why: "Is Fido in the yard?" "No, Fido is in a
doghouse." "No, Fido is in the yard, because the doghouse is in the yard."
- Built 2026-12-22 (first step): a yes/no question answered "I don't know" or "No" stays open (a "No" can be corrected: "Yes, Fido is in the yard"); "Yes, because A and
  B" in the Added box states the answer and reason and learns a transitive rule from it
  (`ModuleInterpret.Answers.cs`). Still: a wrong answer can't be corrected. Only a misread sentence can, and only with typed relationships
  (`lastSentence`); "because" as a statement is not read (gap 5).
- It is the best evidence there is: negative evidence exactly where a rule was relevant, a labeled
  example, and a test (ask the question again) in one exchange.
- Needed:
  1. Answer provenance: what produced the answer, kept as a structure (the reading and its templates,
     the facts used, the rules and forms applied: here, location's exclusivity). Sentence memory and the
     provenance links (`readBy`, `statedBy`, `readFrom`, `guessedWord`) hold part of it; the inferences
     are not recorded.
  2. Reading the correction: a correction marker ("No,", "That's wrong", "Actually"), a statement, and
     "because" + a statement, meaning a reason link between two facts.
  3. Blame: the reason points at the culprit. Kinds: a misreading (weaken the template or word sense),
     a missing or wrong fact (add or retract it), a wrong inference (weaken the rule or form where it
     applied: exclusivity between doghouse and yard), wrong wording in the answer ("a doghouse" for "the
     doghouse": a generation correction).
  4. Learn and check: add what the reason says, give the rule agent the example (here, `[fido
     containedIn doghouse][doghouse located yard] ⇒ [fido located yard]`, one presentation, confirmed),
     ask the question again, and keep the change only if the answer is now right.
- The user can also ask "Why?" first; the system lays out its steps (Explanation.cs does this for rules
  today) and the user names the wrong one ("That's not why", "The doghouse isn't a place").

### Where corrections can come from besides a person
- The corpus read as predictions (late correction, no "because"); contradictions among its own
  inferences; question sets with answers and reasons (bAbI: supporting facts; ProofWriter/RuleTaker:
  proofs; CLUTRR: kinship composition rules; licenses to check); structured knowledge as a checker
  (WordNet, Wikidata); a simulated world; a language model as teacher (nothing private sent).
- Internal monologue: say a fact, read the sentence back, compare meanings. Run while idle, on recent or
  weak facts. Also rehearsal (what can't be said shows a missing word or template), self-questioning
  (ask and answer itself, checking against what it knows), and narrated reasoning ("Fido is in the
  doghouse. The doghouse is in the yard. So Fido is in the yard."), which is the answer record in a form
  a person can correct step by step. Limit: it catches differences between reading and saying, not
  errors both share (consistent but wrong), so a mismatch acts and agreement reinforces little.

First experiments: (a) synthetic facts only (containment chains, places within places, "near" facts,
owns/owned-by pairs): does the agent find contained-in and part-of transitive, located carried along by
them, "near" neither, and the inverse pair? (b) alignment: give discovered sentence shapes a meaning
from known facts.
