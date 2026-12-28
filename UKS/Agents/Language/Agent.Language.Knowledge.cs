#nullable enable

using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using UKS.Helpers;

namespace UKS.Agents;

// Language knowledge: the vocabulary file and the template definitions, all ordinary UKS data.
public sealed partial class LanguageAgent
{
    #region Language knowledge

    /// <summary>
    /// Vocabulary files (full paths) imported right after BasicWords.txt. Empty normally; the
    /// ambiguity experiment adds the classes WordNet gives BasicWords' words (w:dog is also a verb).
    /// </summary>
    public static List<string> ExtraVocabularyFiles { get; } = [];

    /// <summary>
    /// A word understood: it means more than the bare concept its spelling names: a concept placed somewhere (dog
    /// is-a animal; a parent other than Unknown) or in some relationship, or a relationship type (chases.!). A
    /// word with a class and no such meaning (a vocabulary import, a word just heard) is known in form only.
    /// </summary>
    public static bool Understands(Thought word)
    {
        if (word.LinksTo.FirstOrDefault(link => link.LinkType?.Label == "means")?.To is not Thought meaning) return false;
        return meaning.Parents.Any(parent => parent.Label != "Unknown") ||
            meaning.LinksTo.Any(link => link.LinkType?.Label != "is-a") ||
            meaning.LinksFrom.Any(link => link.LinkType?.Label != "means");
    }

    /// <summary>
    /// The languages the interpreter reads and speaks, each a suffix of its content files (UKSContent): "" for
    /// English (BasicWords.txt, Inflections.txt, Templates.txt, Replies.txt), "FR" for French (BasicWordsFR.txt,
    /// ...). Everything language-specific is in those files; the code knows no language. All are loaded into
    /// one store, and what each language's files add (words, rules, templates, replies) is marked with it
    /// (inLanguage): a template takes only words of its own language or shared ones (names, digits), so the
    /// words settle the sentence's language first (OnlyLanguageOf) and only its templates are tried; where they
    /// don't, every language's are. The answer is said in the language of the reading that won. Read when the knowledge is loaded (Initialize).
    /// </summary>
    public static IReadOnlyList<string> Languages { get; set; } = ["", "FR", "ES"];

    // A content file of a language: UKSContent/{name}{suffix}.txt.
    private static string ContentFile(string name, string suffix) => Path.Combine(AppContext.BaseDirectory, "UKSContent", name + suffix + ".txt");

    // The Thought for a language ("" is English: languageEN), and the link marking what belongs to one.
    private Thought LanguageThought(string suffix) =>
        theUKS.GetOrAddThought("language" + (suffix.Length == 0 ? "EN" : suffix), theUKS.GetOrAddThought("language", "LanguageElement"))!;
    private Thought? inLanguage;

    // The language of the sentence being answered: the winning reading's, else the one its words are most in.
    private Thought? currentLanguage;

    /// <summary>
    /// The language answers are said in, as its suffix in Languages ("", "FR", "ES"); null: the input's own.
    /// </summary>
    public string? OutputLanguage { get; set; }

    // The language being said.
    private Thought? AnswerLanguage => OutputLanguage is null ? currentLanguage : LanguageThought(OutputLanguage);

    // What a language's files add, by kind: words (spelled), inflection rules (formEnding), templates (hasWords),
    // replies (writtenAs). Shared words (a class that isSharedAcrossLanguages: names, digits, punctuation) belong to none.
    private HashSet<Thought> LanguageItems()
    {
        var items = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        foreach (var (root, link) in new[] { ("word", "spelled"), ("inflectionRule", "formEnding"), ("languagePattern", "hasWords"), ("reply", "writtenAs") })
            if (theUKS.Labeled(root) is Thought rootThought && theUKS.Labeled(link) is Thought linkType)
                items.UnionWith(rootThought.Descendants.Where(item => item.GetTargetOfFirstLinkOfType(linkType) is not null));
        return items;
    }

    // Marks the words, rules and templates a language's files name as that language's. By what a file names,
    // not by what loading it added: a saved network already holds them all.
    private void MarkLanguage(IEnumerable<string> files, string suffix)
    {
        var named = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string file in files.Where(File.Exists))
            foreach (string line in File.ReadLines(file))
            {
                string statement = line.IndexOf('#') is int hash and >= 0 ? line[..hash] : line;
                foreach (string label in statement.Replace("->", " ").Split([' ', '\t', '[', ']', '^', '|'], StringSplitOptions.RemoveEmptyEntries))
                    named.Add(label);
            }
        foreach (Thought item in LanguageItems().Where(item => item.Label is string label && named.Contains(label)))
            MarkLanguage(item, suffix);
    }

    // Marks one word, rule, template or reply as a language's, unless it is of a class shared across languages.
    private void MarkLanguage(Thought item, string suffix)
    {
        inLanguage ??= theUKS.GetOrAddThought("inLanguage", "LinkType");
        Thought language = LanguageThought(suffix);
        if (item.HasProperty("isSharedAcrossLanguages") || ReferenceEquals(item.GetTargetOfFirstLinkOfType(inLanguage!), language)) return;
        item.RemoveLinks(inLanguage!);
        item.AddLink(inLanguage!, language);
    }

    /// <summary>
    /// The interpreter's categories have one parent each (BasicWords: lexicon, morphology, grammar, replies, working
    /// memory, ...). A saved network may hold one under the parent an earlier version gave it as well: that parent is
    /// removed. Each pair is a category and a parent it no longer has.
    /// </summary>
    private void PlaceLanguageCategories()
    {
        foreach (var (category, formerParent) in new[]
        {
            ("word", "languageElement"), ("inflection", "languageElement"), ("inflectionRule", "languageElement"),
            ("letterRole", "languageElement"), ("backwardPreference", "languageElement"), ("grammaticalGender", "languageElement"),
            ("languagePattern", "languageElement"), ("template", "languageElement"), ("phrase", "languageElement"),
            ("templateMatches", "languageElement"), ("templateMatches", "Abstract"), ("newReferentReading", "languageElement"),
            ("meaningAction", "languageElement"), ("reply", "languageElement"), ("replyState", "Abstract"), ("replyRole", "Abstract"),
            ("Sentence", "workingMemory"), ("p:is_a", "phrase"), ("contraction", "inflection"), ("w:should", "auxiliary"),
            ("can", "linkTypeModifier"), ("might", "linkTypeModifier"), ("should", "linkTypeModifier"),
            ("will", "linkTypeModifier"), ("ongoing", "linkTypeModifier"),
            ("doAuxiliary", "auxiliary"), ("modalAuxiliary", "auxiliary"), ("w:what", "questionWord"), ("w:who", "questionWord"),
        })
            if (theUKS.Labeled(category) is Thought thought && thought.Parents.Count > 1) thought.RemoveParent(formerParent);
        // Code makes some link types under LinkType itself (GetOrAddThought) and the engine its own under recognitionLink;
        // the stage itself under Abstract. Their places are the language's (BasicWords): languageLink, languageElement.
        if (theUKS.Labeled("recognitionStage") is Thought stages && stages.Parents.Count > 1) stages.RemoveParent("Abstract");
        if (theUKS.Labeled("LinkType") is Thought linkType)
            foreach (string category in new[] { "languageLink", "linkTypeModifier" })
                foreach (Thought type in theUKS.Labeled(category)?.Descendants.ToList() ?? [])
                    if (type.Parents.Count > 1 && type.Parents.Contains(linkType)) type.RemoveParent(linkType);
        if (theUKS.Labeled("recognitionLink") is Thought recognition && recognition.Parents.Count > 1 && theUKS.Labeled("LinkType") is Thought root)
            recognition.RemoveParent(root);
        // 2026-12-23: no working memory (its matches are on the sentence, the sentences and the outcomes of reading them
        // are directly under languageElement).
        if (theUKS.Labeled("workingMemory") is Thought workingMemory)
        {
            List<Thought> held = workingMemory.Children.ToList();
            foreach (Thought child in held)
            {
                if (child.Parents.Count == 1) child.AddParent(theUKS.Labeled("languageElement"));
                child.RemoveParent(workingMemory);
            }
            workingMemory.Delete();
        }
        // 2026-12-23: no idiom flag (a reading with more literal words is preferred); its classes are plain phrases.
        if (theUKS.Labeled("isIdiom") is Thought idiom)
            foreach (Link flagged in idiom.LinksFrom.ToList()) flagged.From?.RemoveLink(flagged);
        foreach (var (former, now) in new[] { ("prepositionIdiom", "multiWordPreposition"), ("verbIdiom", "multiWordVerb") })
            if (theUKS.Labeled(former) is Thought renamed && theUKS.Labeled(now) is null) renamed.Label = now;
    }

    /// <summary>
    /// Reports were stored the other way round until 2026-12-25 ([[rover->is.?->hungry]->thoughtBy->fido]). A saved
    /// network's are turned around ([fido->thinks->[rover->is.?->hungry]]) and the old relationships removed. statedBy
    /// stays: it is also which template stated a fact.
    /// </summary>
    private void TurnReportsAround()
    {
        var verbOf = new Dictionary<string, string>
        {
            ["statedBy"] = "says", ["thoughtBy"] = "thinks", ["imaginedBy"] = "imagines", ["suggestedBy"] = "suggests",
            ["believedBy"] = "believes", ["knownBy"] = "knows",
        };
        // Before anything is written: with the inverse still there, what is written would be turned back.
        foreach (var (former, verb) in verbOf)
            if (theUKS.Labeled(verb) is Thought reporting && theUKS.Labeled(former) is Thought reversed) reporting.RemoveLink("inverseOf", reversed);
        theUKS.Labeled("reportsAs")?.Delete();

        // What a report held, in the new form and stored: a report within it turned around too.
        Thought? Turned(Thought? part)
        {
            if (part is not Link { LinkType: Thought type } link) return part;
            Thought? from = Turned(link.From), to = Turned(link.To);
            string[] parts = type.Label.Split('.');
            for (int i = 0; i < parts.Length; i++)
                if (from is Link && verbOf.TryGetValue(parts[i], out string? verb))
                {
                    parts[i] = verb;
                    (from, to) = (to, from);
                }
            return from is null ? null : theUKS.AddStatement(from, theUKS.GetOrAddThought(string.Join(".", parts)), to);
        }
        foreach (string former in verbOf.Keys)
        {
            if (theUKS.Labeled(former) is not Thought type) continue;
            var reports = new List<Link>();
            foreach (Thought special in type.Descendants.Prepend(type).ToList())
                foreach (Link link in special.LinksAsType)
                    if (link.From is Link && link.From.LinksTo.Contains(link) && link.To is not null && !link.To.HasAncestor("languagePattern")) reports.Add(link);
            foreach (Link report in reports)
            {
                if (Turned(report) is not Link turned) continue;
                foreach (Link about in report.LinksTo) turned.AddLink(about.LinkType, about.To);
                report.From!.RemoveLink(report);
            }
            if (former == "statedBy") continue;
            foreach (Thought special in type.Descendants.ToList()) special.Delete();
            type.Delete();
        }
        theUKS.Labeled("reportLink")?.Delete();
    }

    // Whether a template, word or reply may be said in the answer's language: it belongs to none, or to it.
    private bool InLanguage(Thought thing) => MayBeIn(thing, AnswerLanguage);

    private bool MayBeIn(Thought thing, Thought? wanted) =>
        wanted is null || LanguageOf(thing) is not Thought language || ReferenceEquals(language, wanted);

    // The language a thing belongs to, if any.
    private Thought? LanguageOf(Thought thing) => inLanguage is null ? null : thing.GetTargetOfFirstLinkOfType(inLanguage);

    // Defines each statement of a file (Define), skipping blank lines and # comments.
    private void DefineFile(string path)
    {
        foreach (string line in File.ReadLines(path))
        {
            string statement = line.Trim();
            if (statement.Length > 0 && !statement.StartsWith('#')) Define(statement);
        }
    }

    // Sentences deleted before 2026-12-24 left their words and characters behind, with every match and meaning recorded on
    // them ([[[^w:a w:dog→startsMatch→nounPhrase2]→endsAt→...]→means→dog]): a sequence with matches that no Thought has goes.
    private void ForgetOrphanedReadings()
    {
        if (theUKS.Labeled("startsMatch") is not Thought startsMatch) return;
        var read = new HashSet<SeqElement>(ReferenceEqualityComparer.Instance);
        foreach (Link match in startsMatch.LinksAsType)
            if (match.From is SeqElement { FRST: SeqElement first }) read.Add(first);
        foreach (SeqElement first in read)
        {
            bool owned = false;
            foreach (Link reference in first.LinksFrom)
            {
                Thought? source = reference.From;
                while (source is Link inner) source = inner.From;
                if (source is not SeqElement element || !ReferenceEquals(element.FRST, first)) owned = true;
            }
            if (!owned) theUKS.DeleteSequence(first);
        }
    }

    private void LoadLanguageKnowledge()
    {
        foreach (string suffix in Languages)
        {
            List<string> files = [ContentFile("BasicWords", suffix), .. suffix.Length == 0 ? ExtraVocabularyFiles : [], ContentFile("Inflections", suffix)];
            foreach (string file in files) theUKS.ImportTextFile(file);
            MarkLanguage(files, suffix);
        }
        // The inflection rules (the inflection stage, RECOGNITION.md): regular plurals read and said
        // (PluralsByRule) and possessive spellings in generation; written forms that attach ('s, n't) are read by
        // the word stage.
        // theUKS.ImportTextFile(ContentPath("InterpretLanguage.txt"));

        hasWords = theUKS.GetOrAddThought("hasWords", "LinkType");
        means = theUKS.GetOrAddThought("means", "LinkType");
        // One selectable class for both fixed phrases and wildcard templates, separate from words.
        patternRoot = theUKS.GetOrAddThought("languagePattern", "grammar");
        templateRoot = theUKS.GetOrAddThought("template", patternRoot);
        phraseRoot = theUKS.GetOrAddThought("phrase", patternRoot);
        clause = theUKS.GetOrAddThought("clause", templateRoot);
        vlu = theUKS.Labeled("VLU");
        templateSequenceSearch = theUKS.GetOrAddThought("InterpretTemplateSearch", theUKS.Labeled("TemplateSequenceSearch"));
        // A loaded network may predate this option. Initialization must create it, not just look it up.
        templateSequenceSearch.AddLink("hasProperty", theUKS.GetOrAddThought("allowTrailingInput", "SearchOption"));
        isWildcard = theUKS.Labeled("isWildcard");
        wordType = theUKS.Labeled("wordType");
        unknownWordType = theUKS.Labeled("unknownWordType");
        // A word not read yet may fill any word class's wildcard (the core search knows no language).
        if (unknownWordType is not null && wordType is not null)
        {
            templateSequenceSearch.AddLink("guessedValue", unknownWordType);
            templateSequenceSearch.AddLink("guessableAs", wordType);
        }
        wordRoot = theUKS.Labeled("word");
        // A sentence word fills a template element: the binding a MEANS role is resolved through.
        // GetMeanings records it while confirming that a template covers its run of words.
        fills = theUKS.GetOrAddThought("fills", "LinkType");
        // Matches are recorded on the sentence's words (Recognition); a network saved by an earlier version holds
        // them as Thoughts of their own (templateMatch*, under templateMatches): they go.
        if (theUKS.Labeled("templateMatches") is Thought oldMatches)
        {
            foreach (Thought oldMatch in oldMatches.Children.ToList())
            {
                foreach (Link own in oldMatch.LinksTo.ToList()) oldMatch.RemoveLink(own);
                oldMatch.Delete();
            }
            oldMatches.Delete();
        }
        ForgetOrphanedReadings();
        // Stage 1 of recognition (RECOGNITION.md): each word's spelling is a template, matched between c:sp.
        wordRoot = theUKS.Labeled("word");
        spelled = theUKS.Labeled("spelled");
        if (wordRoot is not null && spelled is not null)
            wordStage = theUKS.DefineRecognitionStage("wordStage", wordRoot, spelled, theUKS.GetOrAddCharacter(' '),
                alternativeLink: theUKS.GetOrAddThought("standsFor", "LinkType"), attachedBy: theUKS.GetOrAddThought("isBound", "Property"));
        hasCharacters = theUKS.GetOrAddThought("hasCharacters", "LinkType");
        // The inflection rules (Inflections.txt) as a stage: a rule's form ending ends a word, and what precedes
        // it, with the rule's base ending, is looked up by the word stage; the match yields what the rule forms.
        if (wordStage is not null && theUKS.Labeled("inflectionRule") is Thought rules && theUKS.Labeled("formEnding") is Thought formEnding &&
            theUKS.Labeled("baseEnding") is Thought baseEnding && theUKS.Labeled("formsInflection") is Thought formsInflection)
            inflectionStage = theUKS.DefineRecognitionStage("inflectionStage", rules, formEnding, theUKS.GetOrAddCharacter(' '),
                resultLink: formsInflection, rewriteLink: baseEnding, reentersStage: wordStage,
                values: new RecognitionAgents.StageValues(ContextLink: theUKS.GetOrAddThought("inLanguage", "LinkType")));
        alternativeValue = theUKS.GetOrAddThought("alternativeValue", "LinkType");
        isA = theUKS.Labeled("is-a");
        spelled = theUKS.Labeled("spelled");
        wordForm = theUKS.Labeled("wordForm");
        hasInflection = theUKS.Labeled("hasInflection");
        marksInflection = theUKS.Labeled("marksInflection");
        inflectedAs = theUKS.Labeled("inflectedAs");
        inflectionRoot = theUKS.Labeled("inflection");
        addsMeaning = theUKS.Labeled("addsMeaning");
        asksQuestion = theUKS.GetOrAddThought("asksQuestion", "Property");
        article = theUKS.Labeled("article");
        noun = theUKS.Labeled("noun");
        plural = theUKS.Labeled("plural");
        singular = theUKS.Labeled("singular");
        agreesInNumber = theUKS.Labeled("agreesInNumber");
        setRelationship = theUKS.Labeled("setRelationship");
        precedesWord = theUKS.Labeled("precedesWord");
        precedesWordStartingWith = theUKS.Labeled("precedesWordStartingWith");
        followsWord = theUKS.Labeled("followsWord");
        closedClass = theUKS.Labeled("closedClass");
        joinsClauses = theUKS.Labeled("joinsClauses");

        // Repair older vocabulary entries with a redundant direct word parent.
        foreach (Thought word in wordRoot!.Children.Where(word => word.GetTargetOfFirstLinkOfType(spelled) is not null).ToList())
        {
            if (word == wordType) continue;
            if (!word.HasAncestor(wordType)) word.AddParent(unknownWordType!);
            word.RemoveParent(wordRoot);
        }

        // Older networks gave inflected forms their own classes and meanings. A form now carries only
        // its spelling; its class and meaning are its base word's.
        foreach (Link inflected in theUKS.Labeled("word")!.Descendants.SelectMany(word => word.LinksTo)
            .Where(link => link.LinkType?.HasAncestor(hasInflection) == true).ToList())
        {
            Thought form = inflected.To;
            foreach (Link meaning in form.LinksTo.Where(link => link.LinkType == means).ToList()) form.RemoveLink(meaning);
            foreach (Thought type in form.Parents.Where(parent => parent.HasAncestor(wordType) || parent == theUKS.Labeled("plural")).ToList())
                form.RemoveParent(type);
        }
        // w:is meant the plain relationship type before the copula supplied it to templates (is.!).
        if (theUKS.Labeled("is") is Thought plainIs) theUKS.Labeled("w:is")?.RemoveLink(means!, plainIs);
        // location was briefly a kind of relationship, with w:in meaning in.!. A location is a place;
        // things are located at it.
        theUKS.Labeled("location")?.RemoveParent(theUKS.Labeled("LinkType"));
        if (theUKS.Labeled("in.!") is Thought inAction) theUKS.Labeled("w:in")?.RemoveLink(means!, inAction);
        if (theUKS.Labeled("on.!") is Thought onAction) theUKS.Labeled("w:on")?.RemoveLink(means!, onAction);

        // "Once upon a time" and "One day" were times (atTime longAgo) before they were discourse markers.
        foreach (string name in new[] { "p:once_upon_a_time", "p:one_day" })
            if (theUKS.Labeled(name) is Thought marker && marker.Parents.Count > 1) marker.RemoveParent("timePhrase");
        // "my" names an owner; it was once only an article, as "the" is.
        if (theUKS.Labeled("possessiveDeterminer") is Thought owning && owning.Parents.Count > 1) owning.RemoveParent("article");
        if (theUKS.Labeled("w:once") is Thought once && once.Parents.Count > 1) once.RemoveParent("phraseWord");

        // "Rover is a small dog" had templates of its own; the complement is now a described kind,
        // which an is-a statement reads as the class plus the description (Execute).
        foreach (string name in new[] { "classificationAttributeTemplate", "copulaClassificationAttributeTemplate" })
            theUKS.Labeled(name)?.Delete();
        // "My name" and "What is your name?" were phrases of their own until a possessive determiner meant whose it is.
        foreach (string name in new[] { "p:my_name", "p:what_is_my_name", "p:what_is_your_name" })
            theUKS.Labeled(name)?.Delete();
        // Three clauses had a template of their own until a compound could contain a compound.
        theUKS.Labeled("compound3Template")?.Delete();
        // "Fido and Rover are dogs" had templates of its own until noun phrases could be conjoined
        // (conjoinedNounPhrase, which distributes: one relationship per subject).
        foreach (string name in new[] { "conjoinedClassificationTemplate", "conjoinedAttributeTemplate" })
            theUKS.Labeled(name)?.Delete();
        // Each digit had a quantity template of its own until a number word lent its meaning
        // (quantityPossession, one for every number).
        foreach (char digit in "0123456789")
            theUKS.Labeled("quantityPossession" + digit)?.Delete();
        // The copula questions had a template for each kind of question and complement until the question
        // frames (NESTED_TEMPLATES.md) asked about any copula complement or predicate.
        foreach (string name in new[] { "attributeQueryTemplate", "locativeQueryTemplate", "locativeAdverbQueryTemplate",
            "classificationQueryTemplate", "negativeAttributeQueryTemplate", "negativeClassificationQueryTemplate",
            "subjectLocativeQueryTemplate", "subjectLocativeAdverbQueryTemplate", "modalAttributeQueryTemplate",
            "modalLocativeQueryTemplate", "modalLocativeAdverbQueryTemplate", "modalClassificationQueryTemplate",
            "whereQueryTemplate", "askedClassQueryTemplate" })
            theUKS.Labeled(name)?.Delete();
        // The verbs' questions likewise, once the verbs had predicates (step d): any auxiliary fronts a predicate, and a
        // question word fills a gapped verb's complement.
        foreach (string name in new[] { "ongoingActionQueryTemplate", "actionQueryTemplate", "whereEventQueryTemplate",
            "whereMotionQueryTemplate", "wherePerfectMotionQueryTemplate", "motionQueryTemplate", "perfectMotionQueryTemplate",
            "wildcardPossessionQueryTemplate", "possessionQueryTemplate", "subjectActionQueryTemplate", "subjectPossessionQueryTemplate",
            "subjectMotionQueryTemplate", "objectActionQueryTemplate", "objectOngoingActionQueryTemplate",
            "whereOngoingMotionQueryTemplate", "whereOngoingEventQueryTemplate" })
            theUKS.Labeled(name)?.Delete();
        // Nested templates (step e, 2026-12-21): generation says statements with clauseTemplate and the predicates, so the
        // flat statement templates kept only for saying are gone (and their verbPhrase class).
        foreach (string name in new[] { "copulaClassificationTemplate", "copulaAttributeTemplate", "locativeTemplate",
            "locativeAdverbTemplate", "negativeAttributeTemplate", "negativeClassificationTemplate", "modalCopula", "sentenceTemplate",
            "verbPhrase1", "verbPhrase", "actionTemplate", "possessionTemplate", "eventLocationTemplate", "eventLocationAdverbTemplate",
            "motionTemplate", "quantityPossession",
            // Step (f): one template for clauses joined by any clauseConjunction.
            "butTemplate",
            // Step (f): a time and a rule's result take a statement or a question (clauseOrQuestion).
            "timedQueryTemplate", "hypotheticalQueryTemplate",
            // Step (f): the inflection's name says the relationship, one template per word order.
            "pluralOfTemplate", "isPluralOfTemplate", "singularOfTemplate", "isSingularOfTemplate" })
            if (theUKS.Labeled(name) is Thought flat && flat.HasAncestor(patternRoot)) flat.Delete();
        // The template hierarchy (2026-12-24, TEMPLATE_HIERARCHY.md): an adverbial is one part, attached to a predicate or a
        // clause, so the templates written for one adverbial in one position are gone.
        foreach (string name in new[] { "placedPredicate", "placedAdverbPredicate", "mannerPredicate", "timedClauseTemplate",
            "timeFirstTemplate", "becauseTemplate", "becauseFirstTemplate", "whenClauseTemplate", "whenFirstTemplate",
            "beforeClauseTemplate", "afterClauseTemplate",
            // Gapped parts are derived from the templates they leave a part out of (DeriveGappedTemplates).
            "gappedPredicate1", "gappedMotion1", "gappedMotion",
            // A report is a predicate (reportPredicate), which the clause and the question frames take.
            "reportTemplate", "reportThatTemplate", "nounComplementReport", "reportQuestion", "reportThatQuestion", "reporterQuestion" })
            if (theUKS.Labeled(name) is Thought merged && merged.HasAncestor(patternRoot)) merged.Delete();
        if (theUKS.Labeled("readsOnly") is Thought readsOnly) theUKS.Labeled("clauseTemplate")?.RemoveLink("hasProperty", readsOnly);
        // The past was an addition of its own (chases.past) until it became the UKS's history marker
        // (was.chases, as UKS.History archives a displaced value as was.located): the tenses add was,
        // and each type composed with past is relabeled under was, unless that type exists already.
        if (theUKS.Labeled("past") is Thought oldPast && theUKS.Labeled("was") is Thought pastMarker)
        {
            foreach (string name in new[] { "pastTense", "pastParticiple" })
                theUKS.Labeled(name)?.RemoveLink(addsMeaning!, oldPast);
            foreach (Thought type in oldPast.Children.ToList())
            {
                string label = "was." + string.Join(".", type.Label.Split('.').Where(part => !part.Equals("past", StringComparison.OrdinalIgnoreCase)));
                if (theUKS.Labeled(label) is not null) continue;
                type.Label = label;
                type.RemoveParent(oldPast);
                type.AddParent(pastMarker);
            }
        }

        // Gone: a verb class and word no template used.
        foreach (string obsolete in new[] { "w:fed", "fed", "ongoingVerb" })
            theUKS.Labeled(obsolete)?.Delete();

        // Move the previous experimental grouping when a saved network is reused.
        foreach (string name in new[] { "nounPhrase", "verbPhrase", "sentenceTemplate" })
            theUKS.Labeled(name)?.RemoveParent("phrase");

        // Older networks gave some MEANS operands as particular template sequence elements.
        // Templates now name those elements by role, so the element references are obsolete.
        foreach (Thought template in patternRoot.Descendants.ToList())
            foreach (Link definition in template.LinksTo.Where(link => link.LinkType == means && link.To is Link pattern &&
                (pattern.From is SeqElement || pattern.LinkType is SeqElement || pattern.To is SeqElement)).ToList())
                template.RemoveLink(definition);

        // The sentence templates and phrases of the language (Templates.txt, or TemplatesFR.txt for French): data,
        // defined line by line (Define).
        foreach (string suffix in Languages)
        {
            DefineFile(ContentFile("Templates", suffix));
            MarkLanguage([ContentFile("Templates", suffix)], suffix);
        }
        ApplyWordOrders();
        DeriveGappedTemplates();
        currentLanguage ??= Languages.Count > 0 ? LanguageThought(Languages[0]) : null;
        // Punctuation is spelled here: a text file can't spell it (BasicWords names the words).
        foreach (var (label, text) in new[] { ("w:comma", ","), ("w:period", "."), ("w:questionMark", "?"), ("w:colon", ":"),
            ("w:semicolon", ";"), ("w:openParenthesis", "("), ("w:closeParenthesis", ")"), ("w:quotationMark", "\""),
            ("w:openGuillemet", "«"), ("w:closeGuillemet", "»") })
            if (theUKS.Labeled(label) is Thought mark && mark.GetTargetOfFirstLinkOfType(spelled) is null)
                theUKS.CreateSpellingSequence(text, mark);
        // A description no known thing fits is read as something new: the weakest reading of a referent.
        if (theUKS.GetOrAddThought("newReferentReading", "grammar") is Thought newReferent) newReferent.Weight = 0.3f;
        // Replies: phrases meaning the interpreter's states (Replies).
        foreach (string suffix in Languages) LoadReplies(suffix);
        // Stage 3 (RECOGNITION.md): what is done with a meaning is chosen by the action template it fits (the
        // most specific type first; one with no pattern, applyAction, acts on anything): Execute does it.
        foreach (string definition in new[]
        {
            "[meaningAction->is-a->grammar]",
            // (The action stage's root was briefly actionTemplate, the name of a sentence template.)
            "[actsOn->is-a->LinkType]",
            // "Fido is cold if Fido is outside": a rule, stored and not stated.
            "[ruleAction->is-a->meaningAction]", "[ruleAction->actsOn->[??->conditionalOn.!->??]]",
            // "Is Fido cold if Fido is outside?": the condition is stated, then the question asked.
            "[assumingAction->is-a->meaningAction]", "[assumingAction->actsOn->[??->conditionalOn.?->??]]",
            // "The black dog is named Rover": the word comes to mean the thing.
            "[namingAction->is-a->meaningAction]", "[namingAction->actsOn->[??->namedAs.!->??]]",
            // "Rover is a small dog" joins a described kind; "The black dog is Rover" names the thing.
            "[classifyingAction->is-a->meaningAction]", "[classifyingAction->actsOn->[??->is-a.!->??]]",
            // "The plural of mouse is mice": a statement about words.
            "[wordFormAction->is-a->meaningAction]", "[wordFormAction->actsOn->[??->hasInflection.!->??]]",
            // "Pursue means chase": a word takes another's meaning (Synonyms.cs).
            "[synonymAction->is-a->meaningAction]", "[synonymAction->actsOn->[??->sameMeaningAs.!->??]]",
            // "Smaller is the opposite of bigger" (Synonyms.cs).
            "[oppositeAction->is-a->meaningAction]", "[oppositeAction->actsOn->[??->oppositeOf.!->??]]",
            // "Hello", "Tell me about Fido", "Name some dogs" (Requests.cs).
            "[respondingAction->is-a->meaningAction]", "[respondingAction->actsOn->[??->respondsTo.?->??]]",
            "[describingAction->is-a->meaningAction]", "[describingAction->actsOn->[??->describedBy.?->??]]",
            "[listingAction->is-a->meaningAction]", "[listingAction->actsOn->[??->listedBy.?->??]]",
            // "How many legs does a dog have?" (Requests.cs).
            "[countingAction->is-a->meaningAction]", "[countingAction->actsOn->[??->has.number.?->??]]",
            // Anything else is written (.!) or asked (.?).
            "[applyAction->is-a->meaningAction]",
        })
            Define(definition);
        if (theUKS.Labeled("actionTemplate") is Thought oldRoot)
            foreach (Thought action in oldRoot.Children.Where(child => child.Label.EndsWith("Action")).ToList()) action.RemoveParent(oldRoot);
        if (theUKS.Labeled("meaningAction") is Thought actions && theUKS.Labeled("actsOn") is Thought actsOn)
            actionStage = theUKS.DefineRecognitionStage("actionStage", actions, actsOn);
        // Stage 2 (RECOGNITION.md): the sentence's words, walked by the templates and phrases (languagePattern,
        // hasWords); a phrase stands where its head's class does (headRole, defined above); an element's
        // inflection is a modifier it requires, not a class (modifierClass).
        if (patternRoot is not null && hasWords is not null)
            sentenceStage = theUKS.DefineRecognitionStage("sentenceStage", patternRoot, hasWords, headRole: theUKS.Labeled("headRole"),
                modifierClass: inflectionRoot,
                // A word read another way ('s as is) and the inflection it is read with; an unknown word is a guess
                // that fits only open word classes, and a new noun's plural only a noun's place ([plural->inflects->noun]).
                values: new RecognitionAgents.StageValues(alternativeValue, inflectedAs, theUKS.Labeled("inflects"),
                    unknownWordType, wordType, closedClass, inLanguage),
                // A sentence template (directly under template) reads the whole sentence; if nothing does, a
                // clause template reads a clause of it, between words that join clauses (and, if, a comma).
                passes: new RecognitionAgents.StagePasses(templateRoot,
                    new[] { clause, theUKS.Labeled("questionClause") }.OfType<Thought>().ToList(), joinsClauses));
        // The sentences read: the recent history (context, antecedents), each with its words and readings.
        theUKS.GetOrAddThought("Sentence", "languageElement");
        // What recording a sentence uses, so that a sentence read and deleted leaves only what it stated.
        foreach (string provenance in new[] { "readBy", "readFrom", "statedBy", "guessedWord" }) LinkTypeOf(provenance);
        foreach (string reading in new[] { "hadOutcome", "wonBy" }) theUKS.GetOrAddThought(reading, "readingLink");
        Thought outcomes = theUKS.GetOrAddThought("readingOutcome", "languageElement")!;
        foreach (string outcome in new[] { "notRead", "statedNothing", "asked", "stated", "notSettled" }) theUKS.GetOrAddThought(outcome, outcomes);
        if (sentenceStage is not null) theUKS.PrepareStage(sentenceStage);
        PlaceLanguageCategories();
        TurnReportsAround();
        ForgetMatchMeanings();  // a network saved before 2026-12-25 kept them
    }

    /// <summary>
    /// Another word order of a template (Templates.txt: [conditionFirstTemplate->wordOrderOf->conditionalTemplate] and its
    /// own words, using the same elements): one meaning said in several orders ("A if B", "If B, A"). The order takes
    /// the template's classes, properties and meanings, since a meaning names elements by role, never by position, and
    /// is only read: generation says the template's own order.
    /// </summary>
    private void ApplyWordOrders()
    {
        if (theUKS.Labeled("wordOrderOf") is not Thought wordOrderOf) return;
        Thought readsOnly = theUKS.GetOrAddThought("readsOnly", "Property");
        var orders = new List<Link>();
        foreach (Thought template in patternRoot!.Descendants)
            foreach (Link link in template.LinksFrom)
                if (ReferenceEquals(link.LinkType, wordOrderOf)) orders.Add(link);
        foreach (Link order in orders)
        {
            if (order.From is not Thought variant || order.To is not Thought main) continue;
            foreach (Thought parent in variant.Parents.ToList())
                if (!main.Parents.Contains(parent)) variant.RemoveParent(parent);
            foreach (Thought parent in main.Parents) variant.AddParent(parent);
            variant.RemoveLinks(means!);
            foreach (Link meaning in main.LinksTo.Where(link => link.LinkType == means && link.To is not null).ToList())
                variant.AddLink(means, meaning.To);
            foreach (Link property in main.LinksTo.Where(link => link.LinkType?.Label == "hasProperty" && link.To is not null).ToList())
                variant.AddLink("hasProperty", property.To);
            variant.AddLink("hasProperty", readsOnly);
        }
    }

    /// <summary>
    /// Adds one template definition. A saved network keeps the definition an earlier version gave,
    /// and adding hasWords again would give the template a second sequence, so a word sequence
    /// definition replaces the template's existing words and meanings (each template's MEANS
    /// definitions follow its hasWords definition, and so are added again).
    /// </summary>
    /// <summary>
    /// Gaps (TEMPLATE_HIERARCHY.md §1.1): a predicate, copula complement, adjunct or prepositional phrase with one part left
    /// out, its role open, derived from each such template as data. A noun phrase left out leaves gapRole open, a place
    /// (a locative adverb) placeGapRole; a part that is itself a predicate, complement, adjunct or prepositional phrase may
    /// be a gapped one, the gap's role passing up. What contains a gapped part fills the open role by reference, as a
    /// clause fills a predicate's subject: a question word ("What does Fido hand to the cat?", "Who does Fido hand the ball
    /// to?"), a relative's head ("the cat that Fido chased"), a topic ("The cat, Fido chased"). Each variant is one gap,
    /// read only, in its source's language, and derived again whenever the templates are loaded.
    /// </summary>
    private void DeriveGappedTemplates()
    {
        var gappedClassOf = new Dictionary<Thought, Thought>(ReferenceEqualityComparer.Instance);
        var roots = new List<(Thought Root, Thought Gapped)>();
        foreach (var (rootLabel, gappedLabel) in new[] { ("predicate", "gappedPredicate"), ("eventPredicate", "gappedPredicate"),
            ("copulaComplement", "gappedComplement"), ("adjunct", "gappedAdjunct"), ("prepositionalPhrase", "gappedPrepositional") })
        {
            if (theUKS.Labeled(rootLabel) is not Thought root || theUKS.Labeled(gappedLabel) is not Thought gapped) continue;
            gappedClassOf[root] = gapped;
            if (rootLabel != "eventPredicate") roots.Add((root, gapped));
        }
        if (roots.Count == 0 || theUKS.Labeled("gapRole") is not Thought gapRole || theUKS.Labeled("placeGapRole") is not Thought placeGapRole ||
            theUKS.Labeled("nounPhrase") is not Thought nounPhrase || theUKS.Labeled("locativeAdverb") is not Thought locativeAdverb) return;
        Thought variantMark = theUKS.GetOrAddThought("isGapVariant", "Property")!;
        var sources = new List<(Thought Template, Thought Gapped)>();
        var seen = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        foreach (var (root, gapped) in roots)
            foreach (Thought template in root.Descendants)
            {
                if (!seen.Add(template) || template.HasProperty(variantMark) || template.HasProperty("saysOnly")) continue;
                if (template.GetTargetOfFirstLinkOfType(hasWords) is SeqElement) sources.Add((template, gapped));
            }
        foreach (var (template, gappedClass) in sources)
        {
            var elements = theUKS.EnumerateSequenceElements((SeqElement)template.GetTargetOfFirstLinkOfType(hasWords)!).ToList();
            int count = 0;
            for (int i = 0; i < elements.Count; i++)
            {
                Thought value = elements[i].VLU;
                if (!value.HasProperty(isWildcard)) continue;
                var classes = value.Parents.Where(parent => !parent.HasProperty(isWildcard) && !(inflectionRoot is not null && parent.HasAncestor(inflectionRoot))).ToList();
                // What the element becomes: left out (its operand now the open gap role), or a gapped part of its class.
                Thought? openRole = null;
                string? replacedLabel = null;
                foreach (Thought wordClass in classes)
                {
                    if (wordClass.HasAncestor(nounPhrase)) openRole = gapRole;
                    else if (wordClass.HasAncestor(locativeAdverb)) openRole = placeGapRole;
                    else if (gappedClassOf.TryGetValue(wordClass, out Thought? gappedPart))
                        replacedLabel = string.Join(".", value.Label.Split('.').Select(part => part == wordClass.Label ? gappedPart.Label : part));
                }
                if (openRole is null && replacedLabel is null) continue;
                if (openRole is not null && elements.Count == 1) continue;
                var words = new List<string>();
                for (int j = 0; j < elements.Count; j++)
                    if (j != i) words.Add(elements[j].VLU.Label);
                    else if (openRole is null) words.Add(replacedLabel!);
                string Operand(Thought? operand) =>
                    operand is null ? "" :
                    ReferenceEquals(operand, value) ? (openRole?.Label ?? replacedLabel!) :
                    operand is Link link ? "[" + Operand(link.From) + "->" + Operand(link.LinkType) + (link.To is null ? "" : "->" + Operand(link.To)) + "]" :
                    operand.Label;
                string label = $"gapped_{template.Label}_{++count}";
                Define($"[{label}->hasWords->^{string.Join(" ", words)}]");
                Thought variant = theUKS.Labeled(label)!;
                foreach (Thought parent in variant.Parents.ToList()) variant.RemoveParent(parent);
                variant.AddParent(gappedClass);
                foreach (Link meaning in template.LinksTo.Where(link => link.LinkType == means && link.To is not null).ToList())
                    theUKS.ProcessSingleLine($"[{label}->means->{Operand(meaning.To)}]");
                variant.AddLink("hasProperty", variantMark);
                variant.AddLink("hasProperty", theUKS.GetOrAddThought("readsOnly", "Property"));
                foreach (Link language in template.LinksTo.Where(link => link.LinkType?.Label == "inLanguage" && link.To is not null).ToList())
                    variant.AddLink(language.LinkType!, language.To);
            }
        }
    }

    private void Define(string definition)
    {
        string[] parts = definition.TrimStart('[').Split("->");
        if (parts.Length > 2 && parts[1] == "hasWords" && theUKS.Labeled(parts[0]) is Thought template)
        {
            template.RemoveLinks(hasWords!);
            template.RemoveLinks(means!);
        }
        if (parts.Length > 2 && parts[1] == "actsOn" && theUKS.Labeled(parts[0]) is Thought action && theUKS.Labeled("actsOn") is Thought actsOn)
            action.RemoveLinks(actsOn);
        theUKS.ProcessSingleLine(definition);
    }

    #endregion
}
