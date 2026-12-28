#nullable enable

using System;
using System.Collections.Generic;
using System.Linq;
using UKS.Helpers;

namespace UKS.Agents;

// Generation: GenerateSentence runs an assertion template in reverse to state a relationship.
public sealed partial class LanguageAgent
{
    #region GenerateSentence

    /// <summary>
    /// Expresses a relationship in English by running an assertion template in reverse. A sentence
    /// template is a candidate when its MEANS pattern unifies with the fact: an operand that is one of
    /// the template's elements (a role or class wildcard) is bound to the fact's corresponding Thought,
    /// and any other operand must express the fact's Thought itself. Each template offers its word
    /// sequences in order of preference (no free choices first, then singular words, then spelling
    /// order); the first sequence that satisfies every word order constraint and agrees in number
    /// is the sentence. Answering a question, each noun the question used is said as it was there,
    /// with the same article (or none) and number: "Do dogs have tails?" "Dogs have tails."
    /// Other nouns are singular where they can be, with "a"/"an" where the noun takes an article.
    /// </summary>
    /// <param name="question">The sentence being answered, if any.</param>
    /// <returns>The sentence, or null if no template can express the relationship.</returns>
    public string? GenerateSentence(Link fact, Thought? question = null)
    {
        if (templateRoot is null || means is null || hasWords is null ||
            fact.From is null || fact.LinkType is null) return null;  // a fact with no target: "Fido can read."
        // Only ordinary relationships are stated. A query (.?) or write (.!) action is not a fact.
        if (fact.LinkType.HasProperty(setRelationship) || fact.LinkType.HasProperty("isPossible")) return null;

        fact = (Link)SaidBack(fact);
        factSaid = fact;
        isAnswer = question is not null;
        questionNouns = NounsOf(question);
        // Each language has its own use of articles: answering in another than the question's, only the number is kept.
        articlesAreFree = !ReferenceEquals(AnswerLanguage, currentLanguage);
        // "Dogs are animals", not "Dogs are an animal": what they are is said in their number.
        if (ReferenceEquals(fact.LinkType, isA) && fact.To is not null && questionNouns.TryGetValue(fact.From!, out var asked) && asked.Plural)
        {
            if (questionNouns.TryAdd(fact.To, (null, true))) articleIsFree = fact.To;
        }
        // "How many dogs" is asked in the plural, but there may be 1 dog: the number decides.
        if (fact.To is not null && fact.LinkType!.HasAncestor("number")) questionNouns.Remove(fact.To);
        clausesSaid = new();
        spelledByRule = new();
        try { return Generate(fact) ?? GenerateWithLentInflection(fact) ?? GenerateWithLentMeaning(fact) ?? GenerateWithWordPhrases(fact); }
        finally { questionNouns = null; articleIsFree = null; articlesAreFree = false; clausesSaid = null; factSaid = null; spelledByRule = null; }
    }

    // What the inflection rules have spelled for the sentence being made: the arrangements tried ask for the same forms
    // again and again, and saying a fact changes no rule.
    private Dictionary<(string, Thought, Thought?), (string Spelling, string Rule)?>? spelledByRule;

    // The fact the sentence being made says, which decides how a thing in it is described (ExpressReferent).
    private Link? factSaid;
    private bool isAnswer;

    // What was told by "I" is said back as "you", and the other way round: the one speaking and the one listening change
    // places between an input and its answer, at any depth.
    private Thought SaidBack(Thought part)
    {
        if (theUKS.Labeled("speaker") is not Thought speaker || theUKS.Labeled("listener") is not Thought listener) return part;
        if (ReferenceEquals(part, speaker)) return listener;
        if (ReferenceEquals(part, listener)) return speaker;
        if (part is not Link relationship) return part;
        Thought? from = relationship.From is null ? null : SaidBack(relationship.From);
        Thought? to = relationship.To is null ? null : SaidBack(relationship.To);
        return ReferenceEquals(from, relationship.From) && ReferenceEquals(to, relationship.To) ? part : new Link(from, relationship.LinkType, to);
    }

    // The relationship a fact's auxiliaries modify: the event something is attached to ([[fido->hands.NOT->ball]->recipient->cat]
    // is "does not hand": Recognition's WithLent in reverse), else the fact itself. A fact with a clause as its target
    // ("because the cat came") is not looked into: its words could modify either clause.
    private Link EventOf(Link fact) =>
        fact.From is Link happened && fact.To is not Link && IsAction(happened) ? EventOf(happened) : fact;

    // A fact with the type of its event (EventOf) replaced.
    private Link WithEventType(Link fact, Thought type) => ReferenceEquals(EventOf(fact), fact)
        ? new Link(fact.From, type, fact.To) : new Link(WithEventType((Link)fact.From!, type), fact.LinkType, fact.To);

    // While set, a free choice of a class that lends its meaning (a number word) must mean this; while
    // null, such a class is never a free choice (it would say a number the fact doesn't have).
    private Thought? lentMeaning;

    /// <summary>
    /// Reading in reverse what a word lends by its meaning (Recognition: Lent): "A dog has 4 legs" is
    /// has.4, but no word says has.4; the number lends the 4. So a type with a part some lending word
    /// means is said without that part, by a template whose free choice of the lending class is that
    /// word; a sentence without it doesn't count.
    /// </summary>
    private string? GenerateWithLentMeaning(Link fact)
    {
        string[] parts = EventOf(fact).LinkType!.Label.Split('.');
        if (parts.Length < 2) return null;
        foreach (string part in parts)
        {
            if (theUKS.Labeled(part) is not Thought addition || !LentBySomeWord(addition)) continue;
            string plain = string.Join(".", parts.Where(other => !other.Equals(part, StringComparison.OrdinalIgnoreCase)));
            if (theUKS.Labeled(plain) is not Thought type) continue;
            lentMeaning = addition;
            try
            {
                if (Generate(WithEventType(fact, type)) is string sentence) return sentence;
            }
            finally { lentMeaning = null; }
        }
        return null;
    }

    private bool LentBySomeWord(Thought concept) => concept.LinksFrom.Any(link => link.LinkType == means &&
        link.From is Thought word && word.HasProperty("lendsMeaning"));

    // A word sequence says the lent meaning, if one is being said.
    private bool SaysLentMeaning(List<Thought> words) => lentMeaning is null ||
        words.Any(word => word.HasProperty("lendsMeaning") && ReferenceEquals(word.GetTargetOfFirstLinkOfType(means), lentMeaning));

    // While set, a free choice of a class that lends its inflection (the copula) must be said in it.
    private Thought? lentInflection;

    /// <summary>
    /// Reading in reverse what an auxiliary lends (Recognition: Lent): "Fido was in the yard" is
    /// was.located, but no word says was.located; the copula lends the past. So a type with what
    /// an inflection adds (past) is said without it, by a template whose free choice of a lending
    /// class takes that inflection ("was"); a sentence without such a word doesn't count.
    /// </summary>
    private string? GenerateWithLentInflection(Link fact)
    {
        string[] parts = EventOf(fact).LinkType!.Label.Split('.');
        foreach (Thought inflection in inflectionRoot?.Descendants.Where(inflection => AddedMeaning(inflection) is not null).ToList() ?? [])
        {
            string added = AddedMeaning(inflection)!.Label;
            if (parts.Length < 2 || !parts.Contains(added, StringComparer.OrdinalIgnoreCase)) continue;
            string plain = string.Join(".", parts.Where(part => !part.Equals(added, StringComparison.OrdinalIgnoreCase)));
            if (theUKS.Labeled(plain) is not Thought type) continue;
            lentInflection = inflection;
            try
            {
                if (Generate(WithEventType(fact, type)) is string sentence) return sentence;
            }
            finally { lentInflection = null; }
        }
        return null;
    }

    // While set, an element of a word class may also be said by a wordPhrase standing for that class
    // (WordPhrasesFor), and a word that modifies the relationship must modify the fact's type
    // (ModifiersFit); lentModifier, if set, is a modifier the sentence must say.
    private Thought? wordPhraseFactType;
    private Thought? lentModifier;
    private List<Thought>? lentModifiers;

    /// <summary>
    /// Reading in reverse what composing phrases do (Recognition: FitsClass, Lent): a wordPhrase stands
    /// where a word of its class does, so "Rover is going to the yard" says goes.ongoing with "is
    /// going" for the motion verb and "to the yard" for the place, and a word that modifies the
    /// relationship lends its modifier: chases.can is said as chases with "can" in "can chase", and
    /// located.should with "should be" for the copula. Tried only once nothing says the fact without
    /// them, so what was said before is said the same way.
    /// </summary>
    private string? GenerateWithWordPhrases(Link fact)
    {
        wordPhraseFactType = EventOf(fact).LinkType;
        try
        {
            if (Generate(fact) is string sentence) return sentence;
            string[] parts = EventOf(fact).LinkType!.Label.Split('.');
            if (parts.Length < 2) return null;
            if (GenerateWithTenseAndModifiers(fact, parts) is string past) return past;
            foreach (string part in parts)
            {
                if (theUKS.Labeled(part) is not Thought modifier || !modifier.LinksFrom.Any(link => link.LinkType?.Label == "modifiesRelationship")) continue;
                string plain = string.Join(".", parts.Where(other => !other.Equals(part, StringComparison.OrdinalIgnoreCase)));
                if (theUKS.Labeled(plain) is not Thought type) continue;
                lentModifier = modifier;
                try
                {
                    if (Generate(WithEventType(fact, type)) is string modified) return modified;
                }
                finally { lentModifier = null; }
            }
            // Several modifiers lent at once ("can not": chases.can.NOT is chases, said with both).
            var lent = new List<Thought>();
            var rest = new List<string>();
            foreach (string part in parts)
            {
                if (theUKS.Labeled(part) is Thought modifier && modifier.LinksFrom.Any(link => link.LinkType?.Label == "modifiesRelationship")) lent.Add(modifier);
                else rest.Add(part);
            }
            if (lent.Count < 2 || theUKS.Labeled(string.Join(".", rest)) is not Thought core) return null;
            lentModifiers = lent;
            try { return Generate(WithEventType(fact, core)); }
            finally { lentModifiers = null; }
        }
        finally { wordPhraseFactType = null; }
    }

    // A tense and modifiers lent together: was.eats.NOT is eats, said with "did not" (the auxiliary takes the tense, so the
    // verb is plain).
    private string? GenerateWithTenseAndModifiers(Link fact, string[] parts)
    {
        foreach (Thought inflection in inflectionRoot?.Descendants.ToList() ?? [])
        {
            // Not a participle: it needs its own auxiliary ("has eaten"), so "not" would find no place.
            if (inflection.GetTargetOfFirstLinkOfType(followsWord!) is not null) continue;
            if (AddedMeaning(inflection) is not Thought tense || !parts.Contains(tense.Label, StringComparer.OrdinalIgnoreCase)) continue;
            var lent = new List<Thought>();
            var rest = new List<string>();
            foreach (string part in parts)
            {
                if (part.Equals(tense.Label, StringComparison.OrdinalIgnoreCase)) continue;
                if (theUKS.Labeled(part) is Thought modifier && IsModifierOfRelationships(modifier)) lent.Add(modifier);
                else rest.Add(part);
            }
            if (lent.Count == 0 || theUKS.Labeled(string.Join(".", rest)) is not Thought core) continue;
            (lentInflection, lentModifiers) = (inflection, lent);
            try
            {
                if (Generate(WithEventType(fact, core)) is string sentence) return sentence;
            }
            finally { (lentInflection, lentModifiers) = (null, null); }
        }
        return null;
    }

    // Whether some word lends a relationship this ("not", "can", "up").
    private static bool IsModifierOfRelationships(Thought part) => part.LinksFrom.Any(link => link.LinkType?.Label == "modifiesRelationship");

    // What the words that modify the relationship add ("can", "not"), one each.
    private List<Thought> ModifiersOf(List<Thought> words) => words.SelectMany(word => WordClasses(word)
        .Select(wordClass => wordClass.GetTargetOfFirstLinkOfType("modifiesRelationship")).OfType<Thought>().Take(1)).ToList();

    // Each word that modifies the relationship ("can", "not") modifies the type being said, and the
    // lent modifier is among them.
    private bool ModifiersFit(List<Thought> words)
    {
        if (wordPhraseFactType is null) return true;
        List<Thought> modifiers = ModifiersOf(words);
        return modifiers.All(modifier => wordPhraseFactType.HasAncestor(modifier)) &&
            (lentModifier is null || modifiers.Any(modifier => ReferenceEquals(modifier, lentModifier))) &&
            (lentModifiers is null || lentModifiers.All(lent => modifiers.Any(modifier => ReferenceEquals(modifier, lent))));
    }

    /// <summary>
    /// The wordPhrases that can stand for a word of a class (FitsClass reversed): those that are of the
    /// class ("to the yard" is a locative adverb) or whose head is ("is going": its head is a verb).
    /// The phrase's meaning is the concept: its MEANS element is bound to it, or its fixed meaning must
    /// express it ("should be" means is). Its other elements are free choices of closed classes only
    /// ("is", "to", "should"), never an open-class word the fact doesn't say. With no concept, the phrase
    /// is a free choice itself and must have no MEANS element. Offered only for a sentence template's elements.
    /// </summary>
    private IEnumerable<List<Thought>> WordPhrasesFor(Thought wordClass, Thought? concept)
    {
        if (theUKS.Labeled("wordPhrase") is not Thought wordPhrase || theUKS.Labeled("headRole") is not Thought headRole) yield break;
        // A phrase of the class ("should be" is a copula) before one whose head is ("can are").
        foreach (Thought phrase in wordPhrase.Children.Where(phrase => InLanguage(phrase) && !phrase.HasProperty("saysOnly")).OrderBy(phrase => phrase.HasAncestor(wordClass) ? 0 : 1).ToList())
        {
            if (phrase.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement pattern) continue;
            if (phrase.LinksTo.FirstOrDefault(link => link.LinkType == means && link.To is not Link)?.To is not Thought slot) continue;
            var elements = new List<Thought>();
            for (SeqElement? element = pattern; element is not null; element = element.NXT) elements.Add(element.VLU);
            Thought? head = elements.FirstOrDefault(element => element.HasAncestor(headRole));
            if (!phrase.HasAncestor(wordClass) && !(head is not null && ElementClasses(head).Any(headClass => wordClass.HasAncestor(headClass)))) continue;
            bool slotIsElement = elements.Contains(slot);
            if (elements.Any(element => element.HasProperty(isWildcard) && !ReferenceEquals(element, slot) &&
                !ElementClasses(element).All(elementClass => elementClass.HasProperty(closedClass)))) continue;
            if (concept is null ? slotIsElement : !slotIsElement && !Expresses(slot, concept)) continue;
            Thought? Bound(Thought value) => slotIsElement && ReferenceEquals(value, slot) ? concept : null;
            // A phrase standing for the class by its head has a head of the class: "is going" is no possession verb, nor is
            // "has gone", whose "has" is the auxiliary.
            foreach (List<Thought> words in ExpressTemplate(pattern, phrase, Bound, allowChoices: true))
            {
                bool standsForClass = phrase.HasAncestor(wordClass);
                foreach (Thought word in words)
                    if (WordClasses(word) is var classes && classes.Contains(wordClass) &&
                        !elements.Any(element => !ReferenceEquals(element, head) && ElementClasses(element).Any(classes.Contains))) standsForClass = true;
                if (standsForClass) yield return words;
            }
        }
    }

    // What the question being answered said about each noun concept: its article (null for none)
    // and whether it was plural.
    private Dictionary<Thought, (Thought? Article, bool Plural)>? questionNouns;

    // The nouns whose number is settled but not their article: all of them, or the one said to be what the question's is.
    private bool articlesAreFree;
    private Thought? articleIsFree;

    private Dictionary<Thought, (Thought? Article, bool Plural)> NounsOf(Thought? sentence)
    {
        var nouns = new Dictionary<Thought, (Thought? Article, bool Plural)>(ReferenceEqualityComparer.Instance);
        if (sentence?.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement first) return nouns;
        Thought? pending = null; // The article of the noun phrase being read, if it has one.
        for (SeqElement? element = first; element is not null; element = element.NXT)
        {
            Thought word = element.VLU;
            if (word.HasAncestor(article)) pending = word.GetTargetOfFirstLinkOfType(means);
            else if (word.HasAncestor(noun))
            {
                if (word.GetTargetOfFirstLinkOfType(means) is Thought concept)
                    nouns.TryAdd(concept, (pending, ReferenceEquals(InflectionOf(element), plural)));
                pending = null;
            }
            else if (!word.HasAncestor(theUKS.Labeled("adjective"))) pending = null;
        }
        return nouns;
    }

    // The sentence stage reversed (RecognitionAgents.Express): each sentence template whose MEANS binds to the
    // fact, unfolded with the words and phrases the interpreter offers (ExpressTemplate), the first whose
    // words keep the word order constraints winning; free choices only once nothing says it without them.
    // A question template states nothing, even where its MEANS pattern binds to the fact.
    private string? Generate(Link fact)
    {
        if (sentenceStage is null || means is null || templateRoot is null) return null;
        // The most trusted first: a template learned from one example says something only if no other can ("a mouse count as
        // an animal": its fixed words don't agree).
        List<Thought> templates = templateRoot.Children.Where(template => Says(template) && !template.HasProperty("saysOnly")).ToList();
        foreach (var equallyTrusted in templates.GroupBy(template => template.Weight).OrderByDescending(group => group.Key))
        foreach (bool allowChoices in new[] { false, true })
            foreach (Thought template in equallyTrusted)
                foreach (List<Thought> words in SaySentence(template, fact, allowChoices))
                    if (FollowsWordOrder(words) && SaysLentMeaning(words) && ModifiersFit(words) &&
                        (lentInflection is null || words.Any(word => ReferenceEquals(InflectionOfForm(word), lentInflection))))
                    {
                        string sentence = Format(words);
                        lastSaidWords = words;
                        templatesSaid.Add((sentence, template));
                        return sentence;
                    }
        return null;
    }

    // A phrase generation may say with: in the language being said, not kept for reading only (readsOnly), not a question.
    private bool SaysAsPhrase(Thought phrase) =>
        InLanguage(phrase) && !phrase.HasProperty("readsOnly") && !phrase.HasProperty(asksQuestion);

    // A sentence template generation may say with: not a question, in the language being said.
    // A template kept for reading only (readsOnly: a story's discourse frame, an existential) is never said.
    private bool Says(Thought template) =>
        template.GetTargetOfFirstLinkOfType(hasWords) is SeqElement && !template.HasProperty(asksQuestion) &&
        !template.HasProperty("readsOnly") && InLanguage(template);

    /// <summary>
    /// The ways a sentence template says a fact (the sentence stage reversed, RecognitionAgents.BindMeaning): each
    /// of its meanings bound to the fact, a relationship pattern part by part, a meaning that is one of its elements
    /// ("clauseTemplate means its predicate") by giving the fact to that element (SayTemplate). A way that leaves a
    /// role open (a predicate's subject with no element to say it) is no sentence.
    /// </summary>
    private IEnumerable<List<Thought>> SaySentence(Thought template, Link fact, bool allowChoices)
    {
        foreach (Link meaning in template.LinksTo.Where(link => link.LinkType == means && link.To is not null).ToList())
            foreach (var (bindings, roles) in BindTo(template, meaning.To!, fact))
                foreach (var (words, open) in SayTemplate(template, bindings, roles, allowChoices))
                    if (open.Count == 0) yield return words;
    }

    // A template's meaning bound to a fact: the elements' values and the open roles' (none if it doesn't fit).
    private IEnumerable<(Dictionary<Thought, Thought> Bindings, Dictionary<Thought, Thought> Roles)> BindTo(Thought template, Thought meaning, Link fact)
    {
        if (sentenceStage is null || template.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement pattern) yield break;
        if (meaning is Link)
        {
            if (theUKS.BindMeaning(sentenceStage, template, meaning, fact, IsOpenRole) is not Dictionary<Thought, Thought> bound) yield break;
            var roles = new Dictionary<Thought, Thought>(ReferenceEqualityComparer.Instance);
            foreach (Thought key in bound.Keys.Where(IsOpenRole).ToList()) { roles[key] = bound[key]; bound.Remove(key); }
            yield return (bound, roles);
        }
        else if (theUKS.EnumerateSequenceElements(pattern).Any(element => ReferenceEquals(element.VLU, meaning)))
            yield return (new Dictionary<Thought, Thought>(ReferenceEqualityComparer.Instance) { [meaning] = fact },
                new Dictionary<Thought, Thought>(ReferenceEqualityComparer.Instance));
    }

    // The templates and facts being said, so a template meaning its own element ("not" + a complement) ends.
    private readonly HashSet<(Thought, Thought)> beingSaid = new();

    /// <summary>
    /// The ways a template says what its elements are bound to (Unfold), with the values its open roles took. An
    /// element bound to a relationship whose class means one (a predicate, a complement, an event predicate: data,
    /// meansRelationship) is said by a template of its class (NestedWays), and the open roles that template's
    /// meaning bound ("Fido is brown": subjectRole is fido) fill this template's element carrying the role (the
    /// clause's subject), as reading fills them (FillOpenRoles); a role no element here carries goes up.
    /// </summary>
    private IEnumerable<(List<Thought> Words, Dictionary<Thought, Thought> Roles)> SayTemplate(Thought template,
        Dictionary<Thought, Thought> bindings, Dictionary<Thought, Thought> roles, bool allowChoices)
    {
        if (sentenceStage is null || template.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement pattern) yield break;
        List<SeqElement> elements = theUKS.EnumerateSequenceElements(pattern).ToList();
        var none = new Dictionary<SeqElement, List<Thought>>(ReferenceEqualityComparer.Instance);
        foreach (var (bound, open, nestedWords) in SayNested(elements, bindings, roles, none, allowChoices))
        {
            Thought? Bound(Thought value) => bound.TryGetValue(value, out Thought? concept) ? concept : null;
            foreach (IReadOnlyList<Thought> words in theUKS.Unfold(sentenceStage, template, element =>
                nestedWords.TryGetValue(element, out List<Thought>? innerWords) ? [innerWords] : WaysToSay(element.VLU, template, Bound, allowChoices)))
                yield return (words.ToList(), open);
        }
    }

    /// <summary>
    /// The nested elements of a template said one at a time (SayTemplate): the open roles fill the elements carrying
    /// them, then the first element bound to a relationship its class means is said by a template of its class
    /// (NestedWays), whose open roles may in turn bind another element ("chased the cat in the yard": the adjunct leaves
    /// its event open, which the event predicate says, leaving its subject open for the clause).
    /// </summary>
    private IEnumerable<(Dictionary<Thought, Thought> Bound, Dictionary<Thought, Thought> Open, Dictionary<SeqElement, List<Thought>> NestedWords)>
        SayNested(List<SeqElement> elements, Dictionary<Thought, Thought> bindings, Dictionary<Thought, Thought> roles,
        Dictionary<SeqElement, List<Thought>> nestedWords, bool allowChoices)
    {
        var open = new Dictionary<Thought, Thought>(roles, ReferenceEqualityComparer.Instance);
        var bound = new Dictionary<Thought, Thought>(bindings, ReferenceEqualityComparer.Instance);
        foreach (SeqElement element in elements)
            foreach (Thought role in open.Keys.ToList())
                if (!bound.ContainsKey(element.VLU) && !ReferenceEquals(element.VLU, role) && element.VLU.HasAncestor(role))
                {
                    bound[element.VLU] = open[role];
                    open.Remove(role);
                }
        SeqElement? nested = null;
        foreach (SeqElement element in elements)
            if (nested is null && !nestedWords.ContainsKey(element) && bound.TryGetValue(element.VLU, out Thought? value) && value is Link &&
                MeansRelationship(element.VLU))
                nested = element;
        if (nested is null)
        {
            yield return (bound, open, nestedWords);
            yield break;
        }
        foreach (var (innerWords, innerRoles) in NestedWays(nested.VLU, (Link)bound[nested.VLU], allowChoices))
        {
            var innerOpen = new Dictionary<Thought, Thought>(open, ReferenceEqualityComparer.Instance);
            foreach (var (role, value) in innerRoles) innerOpen.TryAdd(role, value);
            var said = new Dictionary<SeqElement, List<Thought>>(nestedWords, ReferenceEqualityComparer.Instance) { [nested] = innerWords };
            foreach (var way in SayNested(elements, bound, innerOpen, said, allowChoices))
                yield return way;
        }
    }

    // Whether a pattern has an element every word of whose class modifies the relationship ("should" in modalPredicate,
    // "not" in negatedComplement): such a template says the fact with a modifier the fact must have.
    private bool SaysOnlyAModifier(SeqElement pattern)
    {
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
            if (element.VLU.HasProperty(isWildcard) && ElementClasses(element.VLU).Any(wordClass => wordClass.HasAncestor(wordType) &&
                wordClass.Children.Any(word => !word.HasProperty(isWildcard)) && wordClass.Children.All(word => word.HasProperty(isWildcard) ||
                    word.GetTargetOfFirstLinkOfType("modifiesRelationship") is not null || word.HasAncestor(wordForm!))))
                return true;
        return false;
    }

    // Whether a template element's class means a relationship (a predicate, a copula complement, ...).
    private bool MeansRelationship(Thought element) => ElementClasses(element).Any(wordClass => wordClass.HasProperty("meansRelationship"));

    /// <summary>
    /// The ways a relationship is said by a template of an element's classes that mean one: each template of the
    /// class whose meaning binds to it, with the roles it left open. A template with a word that modifies the
    /// relationship ("not", "should") only while the words may modify it (GenerateWithWordPhrases checks they do).
    /// </summary>
    private IEnumerable<(List<Thought> Words, Dictionary<Thought, Thought> Roles)> NestedWays(Thought element, Link fact, bool allowChoices)
    {
        // A way whose words can't be in the sentence (a modifier the fact doesn't have: ModifiersFit), or that says and
        // leaves open just what an earlier way did, is dropped here, before it is combined with every way to say the rest.
        var offered = new List<(List<Thought> Words, Dictionary<Thought, Thought> Roles)>();
        foreach (var way in AllNestedWays(element, fact, allowChoices))
        {
            if (wordPhraseFactType is not null && !ModifiersOf(way.Words).All(modifier => wordPhraseFactType.HasAncestor(modifier))) continue;
            if (offered.Any(earlier => SameWay(earlier, way))) continue;
            offered.Add(way);
            yield return way;
        }
    }

    // Whether two ways have the same words, in order, and leave the same roles open for the same Thoughts.
    private static bool SameWay((List<Thought> Words, Dictionary<Thought, Thought> Roles) a, (List<Thought> Words, Dictionary<Thought, Thought> Roles) b) =>
        a.Words.SequenceEqual(b.Words, ReferenceEqualityComparer.Instance) && a.Roles.Count == b.Roles.Count &&
        a.Roles.All(role => b.Roles.TryGetValue(role.Key, out Thought? value) && ReferenceEquals(value, role.Value));

    private IEnumerable<(List<Thought> Words, Dictionary<Thought, Thought> Roles)> AllNestedWays(Thought element, Link fact, bool allowChoices)
    {
        foreach (Thought wordClass in ElementClasses(element).Where(wordClass => wordClass.HasProperty("meansRelationship")))
            // While a modifier must be said, the templates with a word for one ("does not" + a predicate) come first.
            foreach (Thought template in wordClass.Descendants.Distinct().Where(Says).OrderBy(template =>
                (lentModifier is not null || lentModifiers is not null) && SaysOnlyAModifier((SeqElement)template.GetTargetOfFirstLinkOfType(hasWords)!) ? 0 : 1).ToList())
            {
                if (wordPhraseFactType is null && (ModifiesRelationship((SeqElement)template.GetTargetOfFirstLinkOfType(hasWords)!) ||
                    SaysOnlyAModifier((SeqElement)template.GetTargetOfFirstLinkOfType(hasWords)!))) continue;
                if (!beingSaid.Add((template, fact))) continue;
                try
                {
                    foreach (Link meaning in template.LinksTo.Where(link => link.LinkType == means && link.To is not null).ToList())
                        foreach (var (bindings, roles) in BindTo(template, meaning.To!, fact))
                            foreach (var way in SayTemplate(template, bindings, roles, allowChoices))
                                yield return way;
                }
                finally { beingSaid.Remove((template, fact)); }
            }
    }

    /// <summary>
    /// Offers a template's word sequences in order of preference (the engine's Unfold). A literal word
    /// is used as written; an element bound to a concept is expressed by a word or phrase of its class
    /// with that meaning; an unbound element is a free choice of its class, permitted only when allowed
    /// and when the element carries no meaning (an arbitrary filler for a MEANS operand would assert
    /// something the fact does not say). Alternatives are produced only as they are needed.
    /// </summary>
    private IEnumerable<List<Thought>> ExpressTemplate(SeqElement? pattern, Thought template, Func<Thought, Thought?> bound, bool allowChoices) =>
        pattern is null || sentenceStage is null ? [] :
        theUKS.Unfold(sentenceStage, template, element => WaysToSay(element.VLU, template, bound, allowChoices)).Select(words => words.ToList());

    // The ways to say one element of a template, in order of preference (ExpressTemplate).
    private IEnumerable<IReadOnlyList<Thought>> WaysToSay(Thought value, Thought template, Func<Thought, Thought?> bound, bool allowChoices)
    {
        // Only a sentence template's or a predicate's own elements, and only one naming no inflection, take a wordPhrase.
        bool phrasesToo = wordPhraseFactType is not null && (template.Parents.Contains(templateRoot!) || template.HasProperty("meansRelationship")) &&
            RequiredInflection(value) is null;
        IEnumerable<List<Thought>> parts =
            !value.HasProperty(isWildcard) ? new[] { new List<Thought> { value } } :
            bound(value) is Thought concept ? Express(value, concept, phrasesToo) :
            !allowChoices || IsMeansOperand(template, value) ? Enumerable.Empty<List<Thought>>() :
            Choose(value, phrasesToo);
        foreach (List<Thought> part in parts)
            // A one-word part is the element's word: it may have to stand bare (MayStandBare).
            if (part.Count != 1 || MayStandBare(template, value, BaseWordOf(part[0], out _) ?? part[0], ReferenceEquals(InflectionOfForm(part[0]), plural)))
                yield return part;
    }

    /// <summary>
    /// Offers the words, or phrases, of the element's class that express a concept. A noun the
    /// question used keeps its number, and its noun phrase keeps its article (or has none). Another
    /// noun's phrase offers "a" first; the word order constraints let it stand only before a singular
    /// count noun, so a name, a mass noun, or a plural is said bare.
    /// </summary>
    private IEnumerable<List<Thought>> Express(Thought element, Thought concept, bool phrasesToo = false)
    {
        bool asked = questionNouns?.ContainsKey(concept) == true;
        var (askedArticle, askedPlural) = asked ? questionNouns![concept] : (null, false);
        bool asksArticle = asked && !articlesAreFree && !ReferenceEquals(articleIsFree, concept);
        foreach (Thought wordClass in ElementClasses(element))
        {
            if (wordClass.HasAncestor(wordType))
            {
                foreach (Thought word in WordsExpressing(wordClass, concept, RequiredInflection(element)))
                    if (!asked || !WordClasses(word).Contains(noun!) || ReferenceEquals(InflectionOfForm(word), askedPlural ? plural : null))
                        yield return new List<Thought> { word };
                if (phrasesToo)
                    foreach (List<Thought> words in WordPhrasesFor(wordClass, concept)) yield return words;
                continue;
            }
            // A statement in a clause's place ("Fido was in the yard" before "yesterday") is said as a sentence of its own.
            if (concept is Link statement && (ReferenceEquals(wordClass, clause) || wordClass.HasAncestor(clause) ||
                clause?.Parents.Contains(wordClass) == true && wordClass != templateRoot))
            {
                if (WordsSaying(statement) is List<Thought> clauseWords) yield return clauseWords;
                continue;
            }
            // A referent with no word of its own ("the black dog") is said by its class and description.
            if (IsMadeReferent(concept))
            {
                foreach (List<Thought> words in ExpressReferent(wordClass, concept)) yield return words;
                continue;
            }
            // A phrase class: use a phrase whose own MEANS is the element bound to the concept.
            // A phrase needing free choices is offered only if no phrase can do without them.
            // Another noun: "a" first, else bare; "the" last, for a noun that can take neither (a common
            // noun not known to be countable, "the barn").
            Thought?[] articleChoices = asksArticle ? [askedArticle] : [theUKS.Labeled("a"), theUKS.Labeled("the")];
            bool offered = false;
            foreach (bool allowChoices in new[] { false, true })
            {
                if (offered) break;
                foreach (Thought? articleChoice in articleChoices)
                    foreach (Thought phrase in wordClass.Children.Where(SaysAsPhrase))
                    {
                        if (phrase.GetTargetOfFirstLinkOfType(hasWords) is not SeqElement pattern || ContainsItsClass(pattern, wordClass) || ModifiesRelationship(pattern)) continue;
                        Thought? slot = phrase.LinksTo.FirstOrDefault(link => link.LinkType == means && link.To is not Link)?.To;
                        if (slot is null) continue;
                        // The question's noun phrase had an article, or had none: say it the same way.
                        if (asksArticle && !SaysArticle(pattern, askedArticle)) continue;
                        // A phrase without an article was offered with the first choice.
                        if (!ReferenceEquals(articleChoice, articleChoices[0]) && !HasArticleElement(pattern)) continue;
                        Thought? Bound(Thought value) => ReferenceEquals(value, slot) ? concept :
                            articleChoice is not null && IsArticleElement(value) ? articleChoice : null;
                        foreach (List<Thought> words in UnmarkedFirst(ExpressTemplate(pattern, phrase, Bound, allowChoices)))
                        {
                            offered = true;
                            yield return words;
                        }
                    }
            }
        }
    }

    // The words of the last sentence Generate said.
    private List<Thought>? lastSaidWords;

    // The words a fact is said with as a sentence of its own (GenerateSentence's passes), or null. What
    // the sentence around it is being said with (a lent tense, a modifier) is not lent to it.
    private List<Thought>? WordsSaying(Link fact)
    {
        // Each way of saying the sentence around a clause asks for the same clause again.
        if (clausesSaid is not null)
            foreach (var (said, words) in clausesSaid)
                if (SameMeaning(said, fact)) return words;
        bool outermost = statementsBeingSaid.Count == 0;
        List<Thought>? result = FindWordsSaying(fact);
        // One not said inside another may only have been refused because of the other.
        if (result is not null || outermost) clausesSaid?.Add((fact, result));
        return result;
    }

    // The clauses said within the sentence being generated, with their words (null: nothing says it).
    private List<(Link Fact, List<Thought>? Words)>? clausesSaid;

    private List<Thought>? FindWordsSaying(Link fact)
    {
        // A statement is never said by saying itself (a template meaning only its clause would recurse forever).
        if (!statementsBeingSaid.Add(fact)) return null;
        var saved = (lentMeaning, lentInflection, wordPhraseFactType, lentModifier, lentModifiers);
        (lentMeaning, lentInflection, wordPhraseFactType, lentModifier, lentModifiers) = (null, null, null, null, null);
        try
        {
            lastSaidWords = null;
            return (Generate(fact) ?? GenerateWithLentInflection(fact) ?? GenerateWithLentMeaning(fact) ?? GenerateWithWordPhrases(fact)) is null
                ? null : lastSaidWords;
        }
        finally
        {
            (lentMeaning, lentInflection, wordPhraseFactType, lentModifier, lentModifiers) = saved;
            statementsBeingSaid.Remove(fact);
        }
    }

    private readonly HashSet<Link> statementsBeingSaid = new(ReferenceEqualityComparer.Instance);

    // A phrase's word sequences with only base words first, then those with an inflected form, each in the
    // order offered: what the question didn't ask for is said in the unmarked form ("un jardin", not "des
    // jardins", though "des" may come before "un" among the words meaning "a").
    private IEnumerable<List<Thought>> UnmarkedFirst(IEnumerable<List<Thought>> sequences)
    {
        var marked = new List<List<Thought>>();
        foreach (List<Thought> words in sequences)
            if (words.Any(word => InflectionOfForm(word) is not null)) marked.Add(words);
            else yield return words;
        foreach (List<Thought> words in marked) yield return words;
    }

    // An unbound element for an article (??.article in nounPhrase2), and whether a phrase has one.
    private bool IsArticleElement(Thought value) =>
        value.HasProperty(isWildcard) && ElementClasses(value).Any(wordClass => wordClass.HasAncestor(article));

    private bool HasArticleElement(SeqElement pattern)
    {
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
            if (IsArticleElement(element.VLU)) return true;
        return false;
    }

    // Whether a phrase has what the question's noun phrase had: an article element, or that article itself ("les chiens"),
    // or no article.
    private bool SaysArticle(SeqElement pattern, Thought? asked)
    {
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
        {
            if (IsArticleElement(element.VLU)) return asked is not null;
            if (element.VLU.HasAncestor(article) && !element.VLU.HasProperty(isWildcard))
                return ReferenceEquals(element.VLU.GetTargetOfFirstLinkOfType(means), asked);
        }
        return asked is null;
    }

    /// <summary>
    /// A phrase containing an element of its own class ("the cat in the kitchen" is a noun phrase that
    /// begins with one) is not offered when expressing that class: it would offer itself without end,
    /// and the meaning of its other elements (the place) is not part of the concept being expressed.
    /// </summary>
    private bool ContainsItsClass(SeqElement pattern, Thought phraseClass)
    {
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
            if (element.VLU.HasProperty(isWildcard) && ElementClasses(element.VLU).Any(wordClass => wordClass.HasAncestor(phraseClass)))
                return true;
        return false;
    }

    // A phrase with a word that modifies the relationship around it ("no dogs") says more than the
    // concept it names, so it doesn't express that concept.
    private bool ModifiesRelationship(SeqElement pattern)
    {
        for (SeqElement? element = pattern; element is not null; element = element.NXT)
            if (element.VLU.AncestorsWithSelf().Any(ancestor => ancestor.GetTargetOfFirstLinkOfType("modifiesRelationship") is not null))
                return true;
        return false;
    }

    /// <summary>Offers the free choices for an unbound element: the words, or phrases, of its class.</summary>
    private IEnumerable<List<Thought>> Choose(Thought element, bool phrasesToo = false)
    {
        foreach (Thought wordClass in ElementClasses(element))
        {
            if (wordClass.HasAncestor(wordType))
            {
                Thought? inflection = lentInflection is not null && wordClass.HasProperty("lendsInflection") ? lentInflection : null;
                bool lendsMeaning = wordClass.HasProperty("lendsMeaning");
                if (lendsMeaning && lentMeaning is null) continue;
                foreach (Thought word in WordsOf(wordClass, word => !lendsMeaning || ReferenceEquals(word.GetTargetOfFirstLinkOfType(means), lentMeaning), inflection))
                    yield return new List<Thought> { word };
                if (phrasesToo)
                    foreach (List<Thought> words in WordPhrasesFor(wordClass, null)) yield return words;
                continue;
            }
            bool offered = false;
            foreach (bool allowChoices in new[] { false, true })
            {
                if (offered) break;
                foreach (Thought phrase in wordClass.Children.Where(SaysAsPhrase))
                    if (phrase.GetTargetOfFirstLinkOfType(hasWords) is SeqElement pattern && !ContainsItsClass(pattern, wordClass) && !ModifiesRelationship(pattern))
                        foreach (List<Thought> words in ExpressTemplate(pattern, phrase, _ => null, allowChoices))
                        {
                            offered = true;
                            yield return words;
                        }
            }
        }
    }

    /// <summary>
    /// Word order constraints are UKS knowledge (BasicWords.txt), held by a word or inherited from its
    /// class: precedesWord and precedesWordStartingWith restrict the next word, by its class or by the
    /// class of its first letter ("an" precedes a vowel); followsWord restricts the previous word
    /// (an ongoing verb follows a copula). An inflected form has its base word's classes and rules,
    /// plus its inflection (w:legs is a plural noun, so it may follow w:4).
    /// </summary>
    private bool FollowsWordOrder(List<Thought> words) =>
        words.Select((word, index) => index + 1 >= words.Count || MayPrecede(word, words[index + 1], Heads(words, index + 1))).All(ok => ok) &&
        SubjectFormsFit(words) && AgreesInNumber(words);

    // "I" stands only as a subject, right before a verb ("I like you", "you like me").
    private bool SubjectFormsFit(List<Thought> words)
    {
        for (int index = 0; index < words.Count; index++)
            if (words[index].HasProperty("standsAsSubject") &&
                (index + 1 == words.Count || !WordClasses(words[index + 1]).Any(wordClass =>
                    wordClass.HasProperty(agreesInNumber!) || wordClass.HasProperty("carriesAgreement")))) return false;
        return true;
    }

    // A word of a class that isModifier (an adjective) stands between a word and the one precedesWord
    // is about: "the" precedes a common noun in "the black dog". The heads are the words from here
    // through the first that is not a modifier: a word that can also be an adjective (w:animal, in
    // WordNet) may itself be the head ("an animal").
    private List<Thought> Heads(List<Thought> words, int from)
    {
        var heads = new List<Thought>();
        foreach (Thought word in words.Skip(from))
        {
            heads.Add(word);
            if (!IsModifier(word)) break;
        }
        return heads;
    }
    private bool IsModifier(Thought word) => WordClasses(word).Any(wordClass => wordClass.HasProperty("isModifier"));

    /// <summary>
    /// A word whose class agreesInNumber (a verb) is plural exactly when the subject, the sentence's
    /// first noun not followed by a possessive marker, is: "a dog has", "dogs have". A verb with no plural form, or in another form
    /// (a tense), has nothing to agree, unless the form has a number of its own ("was", "were").
    /// </summary>
    // Whether the word before this one, past a negation ("can not chase"), carries agreement (an auxiliary).
    private bool AfterAuxiliary(List<Thought> words, int index)
    {
        Thought? negation = theUKS.Labeled("negationWord");
        int before = index - 1;
        while (before > 0 && negation is not null && words[before].HasAncestor(negation)) before--;
        return before >= 0 && WordClasses(words[before]).Any(wordClass => wordClass.HasProperty("carriesAgreement"));
    }

    private bool AgreesInNumber(List<Thought> words)
    {
        if (noun is null || plural is null || agreesInNumber is null) return true;
        // An owner ("the dog's" in "the dog's bowls are") is not the subject: the thing owned is.
        Thought? marker = theUKS.Labeled("possessiveMarker");
        Thought? subject = words.Zip(words.Skip(1).Cast<Thought?>().Append(null), (word, next) => (word, next))
            .FirstOrDefault(pair => WordClasses(pair.word).Contains(noun) && (marker is null || pair.next?.HasAncestor(marker) != true)).word;
        if (subject is null) return true;
        if (subject.HasProperty("standsAsObject")) return false;
        // "you" takes a plural's verb whatever it means; "I" its plain form ("I like"), but "I was".
        bool likePlural = subject.HasProperty("agreesAsPlural");
        bool pluralSubject = likePlural || WordClasses(subject).Contains(plural);
        bool plainVerb = pluralSubject || subject.HasProperty("takesPlainForm");
        // The verb after an auxiliary is in its plain form or a participle: "can be", "can chase", "is chasing", "has gone",
        // not "can is" or "can are". The plain form is the stored one (be), else the stem (the verb's plural: chase).
        for (int index = 1; index < words.Count; index++)
            if (AfterAuxiliary(words, index) &&
                WordClasses(words[index]).Any(wordClass => wordClass.HasProperty(agreesInNumber)) && OnlyAVerb(words[index]) &&
                !IsPlainOrParticiple(words[index]))
                return false;
        // A verb after a word that carriesAgreement (an auxiliary: "can chase") is not the one that agrees.
        foreach (Thought word in words.Where((word, index) => WordClasses(word).Any(wordClass => wordClass.HasProperty(agreesInNumber)) &&
            (index == 0 || !AfterAuxiliary(words, index))))
        {
            // A tense form with a number of its own (w:were) agrees by it.
            if (word.HasProperty("agreesWithPlural") || word.HasProperty("agreesWithSingular"))
            {
                if (word.HasProperty("agreesWithPlural") != pluralSubject) return false;
                continue;
            }
            Thought baseWord = BaseWordOf(word, out Thought? inflection) ?? word;
            // A verb stored by its stem: the stem is its plain form, which agrees with a plural ("dogs want"); its third
            // person by rule with a singular ("Fido wants"); a noun's plural of the same spelling is no verb.
            if (IsStemVerb(baseWord))
            {
                if (inflection is null) { if (!plainVerb) return false; }
                else if (inflection.Label == "thirdPersonSingular") { if (plainVerb) return false; }
                else if (ReferenceEquals(inflection, plural)) return false;
                continue;
            }
            if (inflection is not null && !ReferenceEquals(inflection, plural)) continue;
            if (!FormsOf(baseWord, plural).Any()) continue;
            if (ReferenceEquals(inflection, plural) != plainVerb) return false;
        }
        return true;
    }

    // A word that can only be a verb: one that is also an adjective or a noun ("white") may be a complement after "is".
    private bool OnlyAVerb(Thought word)
    {
        Thought baseWord = BaseWordOf(word, out _) ?? word;
        return theUKS.Labeled("verb") is not Thought verb ||
            baseWord.Parents.Where(parent => parent.HasAncestor(wordType!)).All(wordClass => wordClass.HasAncestor(verb));
    }

    // A verb form an auxiliary takes: a participle, or the plain form (a stored one, else the stem).
    private bool IsPlainOrParticiple(Thought word)
    {
        if (BaseWordOf(word, out Thought? inflection) is not Thought baseWord || inflection is null) return false;
        // A stored form may be several: "hit" is the past of hits and its plural.
        var inflections = new List<Thought> { inflection };
        foreach (Link form in StoredFormLinksTo(word))
            if (form.LinkType!.GetTargetOfFirstLinkOfType(marksInflection!) is Thought marked) inflections.Add(marked);
        if (inflections.Any(marked => marked.Label is "presentParticiple" or "pastParticiple" or "plainForm")) return true;
        return inflections.Contains(plural!) && theUKS.Labeled("plainForm") is Thought plainForm && !FormsOf(baseWord, plainForm).Any();
    }

    // precedesWordStartingWith and followsWord are about the adjacent word; precedesWord about a head
    // (Heads), one meeting all of them ("a": a singular count noun).
    private bool MayPrecede(Thought left, Thought right, List<Thought> heads)
    {
        List<Thought> leftClasses = WordClasses(left), rightClasses = WordClasses(right);
        var precedes = new List<Thought>();
        foreach (Link rule in leftClasses.SelectMany(thought => thought.LinksTo))
        {
            if (rule.LinkType is null || rule.To is null) continue;
            if (ReferenceEquals(rule.LinkType, precedesWord)) precedes.Add(rule.To);
            if (ReferenceEquals(rule.LinkType, precedesWordStartingWith) && FirstLetter(right)?.HasAncestor(rule.To) != true) return false;
        }
        if (precedes.Count > 0 && !heads.Any(head => precedes.All(WordClasses(head).Contains))) return false;
        foreach (Link rule in rightClasses.SelectMany(thought => thought.LinksTo))
            if (rule.LinkType is not null && rule.To is not null &&
                ReferenceEquals(rule.LinkType, followsWord) && !leftClasses.Contains(rule.To)) return false;
        return true;
    }

    // A word with its ancestors; for an inflected form, its base word's and its inflection's as well.
    private List<Thought> WordClasses(Thought word)
    {
        var classes = word.AncestorsWithSelf().ToList();
        if (BaseWordOf(word, out Thought? inflection) is Thought baseWord)
        {
            classes.AddRange(baseWord.AncestorsWithSelf());
            if (inflection is not null) classes.AddRange(inflection.AncestorsWithSelf());
        }
        // A base word is singular; a form carries its own inflection.
        else if (singular is not null) classes.Add(singular);
        return classes;
    }

    private Thought? FirstLetter(Thought word)
    {
        if (ruleForms.TryGetValue(word, out RuleForm? made)) return theUKS.Labeled(UKS.GetCharacterLabel(made.Spelling[0]));
        // A spelling may begin with another it shares ("wet": "we", then t).
        Thought? first = word.GetTargetOfFirstLinkOfType(spelled);
        while (first is SeqElement element) first = element.VLU;
        return first;
    }

    /// <summary>
    /// A word meaning expresses a concept when it is that concept, or when it is a write action
    /// whose ordinary relationship type is that concept (w:has means has.!, which expresses has).
    /// </summary>
    private bool Expresses(Thought? meaning, Thought concept) => meaning is not null &&
        (ReferenceEquals(meaning, concept) || meaning.HasProperty(setRelationship) &&
            ReferenceEquals(theUKS.GetPlainLinkType(meaning), concept));

    // An element value is used by one of the template's MEANS patterns, at any depth.
    private bool IsMeansOperand(Thought template, Thought value) =>
        template.LinksTo.Where(link => link.LinkType == means).Any(link => Uses(link.To, value));

    private static bool Uses(Thought? pattern, Thought value) => pattern is Link relationship
        ? Uses(relationship.From, value) || Uses(relationship.LinkType, value) || Uses(relationship.To, value)
        : ReferenceEquals(pattern, value);

    /// <summary>
    /// The words of a class that express a concept: base words with that meaning and their forms that
    /// add no meaning; then forms whose inflection adds what a base word's meaning lacks. The concept
    /// chases.ongoing is chases plus ongoing, which the present participle adds, so w:chasing.
    /// An element that requires an inflection accepts only words with it.
    /// </summary>
    private IEnumerable<Thought> WordsExpressing(Thought wordClass, Thought concept, Thought? required)
    {
        // "ate" says was.eats, not was.eats.NOT: a part another word has to lend is not left unsaid.
        bool SaysAllBut(Thought added, Thought rest) => concept.Parents.All(part =>
            ReferenceEquals(part, added) || ReferenceEquals(part, rest) || !IsModifierOfRelationships(part));
        // A kernel verb says the relationship its third person names (VerbMeaning: w:want says wants.!).
        bool verbs = wordClass.HasAncestor("verb");
        Thought? MeaningOf(Thought word) => verbs ? VerbMeaning(word, make: false) : word.GetTargetOfFirstLinkOfType(means);
        // The one speaking or listening is "I" or "you", never called by name.
        bool isParticipant = ReferenceEquals(concept, theUKS.Labeled("speaker")) || ReferenceEquals(concept, theUKS.Labeled("listener"));
        IEnumerable<Thought> plain = WordsOf(wordClass, word => Expresses(MeaningOf(word), concept) && !(isParticipant && word.HasAncestor("properNoun")),
            candidates: WordsMeaning([concept]));
        // A verb stored by its stem is said in its plain form ("they want") or its third person by rule ("Fido wants").
        if (verbs && theUKS.Labeled("thirdPersonSingular") is Thought third)
            plain = plain.SelectMany(word => IsStemVerb(word) && RegularVerbForm(word, third) is Thought thirdPerson ? [word, thirdPerson] : new[] { word });
        List<Thought> sayingParts = WordsMeaning(concept.Parents);
        IEnumerable<Thought> inflected = concept.Parents.SelectMany(added => inflectionRoot!.Descendants
            .Where(inflection => AddedMeaning(inflection) is Thought meant && Expresses(meant, added))
            .SelectMany(inflection => WordsOf(wordClass, word => concept.Parents.Any(rest => !ReferenceEquals(rest, added) &&
                Expresses(MeaningOf(word), rest) && SaysAllBut(added, rest)), inflection, sayingParts)));
        // A required inflection may be a class of inflections ("??.verb.inflection": any form).
        return plain.Concat(inflected).Where(word => required is null || InflectionOfForm(word)?.HasAncestor(required) == true);
    }

    // The words linked to a concept, or to the write action of it (Expresses, from the concept's side), so saying it
    // never looks through the vocabulary.
    private List<Thought> WordsMeaning(IReadOnlyList<Thought> concepts)
    {
        var words = new List<Thought>();
        foreach (Thought concept in concepts)
        {
            AddWordsOf(concept);
            foreach (Thought child in concept.Children)
                if (child.HasProperty(setRelationship) && ReferenceEquals(theUKS.GetPlainLinkType(child), concept)) AddWordsOf(child);
            if (theUKS.Labeled(concept.Label + ".!") is Thought action) AddWordsOf(action);
        }
        return words;

        void AddWordsOf(Thought meaning)
        {
            foreach (Link link in meaning.LinksFrom)
                if (link.From is Thought word && (link.LinkType == means || link.LinkType?.Label == "meansAsVerb") &&
                    !words.Any(other => ReferenceEquals(other, word))) words.Add(word);
        }
    }

    private Thought? InflectionOfForm(Thought word)
    {
        BaseWordOf(word, out Thought? inflection);
        return inflection;
    }

    /// <summary>
    /// Vocabulary of a word class: its base words (those with a meaning) that pass the filter, then their
    /// forms that add no meaning, each in spelling order, so choices are repeatable and base forms are
    /// preferred. Given an inflection, only the base words' forms with that inflection. Given candidates, only
    /// those of the class.
    /// </summary>
    private IEnumerable<Thought> WordsOf(Thought wordClass, Func<Thought, bool> filter, Thought? inflection = null, List<Thought>? candidates = null)
    {
        IEnumerable<Thought> ofClass = candidates is null ? wordClass.Descendants
            : candidates.Where(word => !ReferenceEquals(word, wordClass) && word.HasAncestor(wordClass));
        var baseWords = ofClass
            .Where(word => word.GetTargetOfFirstLinkOfType(spelled) is SeqElement && word.GetTargetOfFirstLinkOfType(means) is not null)
            .Where(InLanguage)
            .Where(filter)
            .OrderBy(Spelling, StringComparer.Ordinal).ToList();
        IEnumerable<Thought> forms = baseWords.SelectMany(word => FormsOf(word, inflection))
            .Where(form => ruleForms.ContainsKey(form) || form.GetTargetOfFirstLinkOfType(spelled) is SeqElement)
            .OrderBy(Spelling, StringComparer.Ordinal);
        return inflection is null ? baseWords.Concat(forms) : forms;
    }

    // A word's text comes from its spelling sequence, not from its label.
    private string Spelling(Thought word) =>
        ruleForms.TryGetValue(word, out RuleForm? made) ? made.Spelling :
        word.GetTargetOfFirstLinkOfType(spelled) is SeqElement spelling
            ? string.Concat(theUKS.EnumerateSequenceElements(spelling).Select(letter => CharacterText(letter.VLU))).ToLowerInvariant()
            : word.Label;

    // A character Thought as written (UKS.GetCharacterLabel reversed: c:dot is a period, c:sp a space).
    private static string CharacterText(Thought character) => character.Label[UKS.CharacterPrefix.Length..] switch
    {
        string sp when sp.Equals("sp", StringComparison.OrdinalIgnoreCase) => " ",
        string dot when dot.Equals("dot", StringComparison.OrdinalIgnoreCase) => ".",
        string other => other,
    };

    // A sentence starts with a capital and ends with a period; a clause inside a sentence does neither.
    // A proper noun is capitalized anywhere ("...if Fido is outside").
    // A word a clitic adds that is written with its host ("'s": Fido's, the dogs') is joined to the
    // word before it by the clitic's rule (InflectionAgent), not written apart.
    private string Format(List<Thought> words)
    {
        var parts = new List<string>();
        Thought? previous = null;
        foreach (Thought said in words)
        {
            Thought word = previous is null ? said : FormAfter(previous, said);
            string spelling = Spelling(word);
            if (ruleForms.TryGetValue(word, out RuleForm? made) && !rulesSaid.Contains(made)) rulesSaid.Add(made);
            if (previous is not null && spelling.StartsWith('\'') && CliticAdding(word) is Thought clitic)
                parts[^1] = Written(previous, Produced(Spelling(previous), clitic, AnswerLanguage)?.Spelling ?? Spelling(previous) + spelling);
            else parts.Add(Written(word, spelling));
            previous = word;
        }
        string text = string.Join(" ", parts);
        return formatAsClause ? text : Capitalized(text) + ".";
    }

    // The form a word takes after a certain other one: "am" stands for "is" and follows only "I".
    private Thought FormAfter(Thought previous, Thought word)
    {
        if (theUKS.Labeled("standsFor") is not Thought standsFor || BaseWordOf(word, out Thought? inflection) is not Thought baseWord ||
            !ReferenceEquals(inflection, plural)) return word;
        foreach (Link follows in previous.LinksFrom)
            if (ReferenceEquals(follows.LinkType, followsWord) && follows.From is Thought special &&
                ReferenceEquals(special.GetTargetOfFirstLinkOfType(standsFor), baseWord)) return special;
        return word;
    }

    private string Written(Thought word, string spelling) =>
        word.HasAncestor(theUKS.Labeled("properNoun")) || word.HasProperty("isCapitalized") ? Capitalized(spelling) : spelling;

    // The clitic inflection that adds this word (w:'s: possessive), if any.
    private Thought? CliticAdding(Thought word) =>
        theUKS.Labeled("clitic")?.Descendants.FirstOrDefault(inflection => ReferenceEquals(inflection.GetTargetOfFirstLinkOfType("addsWord"), word));

    private static string Capitalized(string text) => text.Length == 0 ? text : char.ToUpperInvariant(text[0]) + text[1..];

    private bool formatAsClause;

    // The sentences generation said for the current input's answer, each with the template that said it (for the report).
    private readonly List<(string Sentence, Thought Template)> templatesSaid = new();

    private string TemplatesSaidReport() => templatesSaid.Count == 0 ? "" : "\n\nAnswer generated by\n" +
        string.Join("\n", templatesSaid.Distinct().Select(said =>
            $"{said.Sentence}    {said.Template.Label}    {said.Template.GetTargetOfFirstLinkOfType(hasWords)}"));

    /// <summary>A relationship said as a clause of a larger sentence ("Fido is outside"), or null.</summary>
    private string? GenerateClause(Link fact)
    {
        formatAsClause = true;
        try { return GenerateSentence(fact); }
        finally { formatAsClause = false; }
    }

    #endregion
}
