using BrainSimulator.Modules;
using Xunit;
using UKS.Helpers;

namespace UKS.Tests;

public class ModuleInterpretTests
{
    [Fact]
    public void SentenceFacetSearchConsumesARecognizedPhraseAndPreservesTheWords()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought sentence = module.GetSequenceFromText("the black dog is brown");
        SeqElement first = (SeqElement)sentence.GetTargetOfFirstLinkOfType("hasWords");
        Thought patterns = store.Labeled("languagePattern");
        Thought nounPhrase = store.Labeled("nounPhrase1");
        SeqElement dog = first.NXT.NXT;
        for (SeqElement element = first; element != dog.NXT; element = element.NXT)
        {
            element.AddLink("matchesTemplate", nounPhrase);
            element.AddLink("VLU", nounPhrase);
        }
        // The match itself, as GetTemplates records it: from its first word, of its template, to its last word.
        Thought match = store.GetOrAddThought("templateMatch*", "templateMatches");
        match.AddLink("matchOf", nounPhrase);
        match.AddLink("endsAt", dog);
        first.AddLink("startsMatch", match);
        Thought options = store.Labeled("InterpretTemplateSearch");
        // A flat sentence template of the shape the nested ones replaced (step e deleted copulaAttributeTemplate), for the search.
        store.ProcessSingleLine("[copulaAttributeTemplate->is-a->template]");
        store.ProcessSingleLine("[copulaAttributeTemplate->hasWords->^??.nounPhrase ??.copula ??.adjective]");
        store.ProcessSingleLine("[copulaAttributeTemplate->means->[??.nounPhrase->??.copula->??.adjective]]");
        SeqElement attributePattern = (SeqElement)store.Labeled("copulaAttributeTemplate").GetTargetOfFirstLinkOfType("hasWords");

        var wordsOnly = store.FindSequencesByActivation(first, options, valueClass: store.Labeled("word"), matchClass: patterns);
        var withPhrases = store.FindSequencesByActivation(first, options, alternativeClass: patterns, matchClass: patterns);
        Assert.DoesNotContain(wordsOnly, match => ReferenceEquals(match.seqNode, attributePattern));
        Assert.Contains(withPhrases, match => ReferenceEquals(match.seqNode, attributePattern));
        Assert.Same(store.Labeled("w:the"), first.VLU);
        Assert.Same(store.Labeled("w:dog"), dog.VLU);
        Assert.Same(nounPhrase, store.GetElementValue(first, patterns));

        module.GetTemplates(sentence);
        Assert.Same(store.Labeled("w:the"), store.GetElementValue(first, store.Labeled("word")));
        // The phrase facet is the phrase, never the sentence template around it (teaching names phrases).
        Assert.Same(nounPhrase, store.GetElementValue(first, patterns));
        // "the black dog" means the dog it describes, not dogs: its meaning is a descriptor.
        Assert.Contains(module.GetMeanings(sentence), meaning => meaning is Link link &&
            Describes(store, link.From, "dog", "black") && link.LinkType == store.Labeled("is.!") && link.To == store.Labeled("brown"));
    }

    // A referent descriptor [head->oneDescribedAs/kindDescribedAs->[head->is.!->attribute]].
    private static bool Describes(UKS store, Thought meaning, string head, string attribute) =>
        meaning is Link descriptor && descriptor.LinkType.HasAncestor(store.Labeled("referentDescriptor")) &&
        descriptor.From == store.Labeled(head) && descriptor.To is Link description &&
        description.LinkType == store.Labeled("is.!") && description.To == store.Labeled(attribute);

    [Theory]
    [InlineData("Rover is hungry.", "rover")]
    [InlineData("Fido is hungry.", "fido")]
    [InlineData("The dog is hungry.", "dog")]
    [InlineData("The black dog is hungry.", "dog0")]
    public void NewlyRecognizedSubjectLetsTheLongerAttributeTemplateWin(string input, string subject)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();

        string output = module.Input(input, rememberUnknownWords: true);

        Assert.Same(store.Labeled("adjective"), Assert.Single(store.Labeled("w:hungry").Parents));
        Assert.Contains($"[{subject}→is→hungry]", output);
        Assert.NotNull(store.GetLink(store.Labeled(subject), store.Labeled("is"), store.Labeled("hungry")));
    }

    [Theory]
    [InlineData("fresh")]
    [InlineData("oldWildcardRoot")]
    [InlineData("genericWordType")]
    public void RoverIsADogLearnsANewSubjectAcrossExistingVocabularySetups(string setup)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        if (setup == "oldWildcardRoot")
        {
            Thought wildcard = store.Labeled("??");
            wildcard.RemoveParent("Property");
            wildcard.AddParent(store.Labeled("Unknown"));
        }
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        if (setup == "genericWordType")
        {
            Thought word = ModuleWord.RememberSpelling(store, "rover", out _);
            word.AddParent(store.Labeled("wordType"));
            word.RemoveParent("word");
        }

        string output = module.Input("Rover is a dog.", rememberUnknownWords: true);

        Assert.Contains("[rover→is-a.!→dog]", output);
        Assert.NotNull(store.GetLink(store.Labeled("rover"), store.Labeled("is-a"), store.Labeled("dog")));
        Assert.Same(store.Labeled("noun"), Assert.Single(store.Labeled("w:rover").Parents));
    }

    [Fact]
    public void InitializationCreatesTheNewPrefixOptionWhenOpeningOlderKnowledge()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        // Older saved networks contain the existing search definitions, but not this new option.
        store.Labeled("allowTrailingInput").Delete();
        var module = new ModuleInterpret { theUKS = store };

        module.Initialize();
        string output = module.Input("Fido is brown.");

        Assert.True(store.Labeled("InterpretTemplateSearch").HasProperty("allowTrailingInput"));
        Assert.Contains("[fido→is.!→brown]", output);
        Assert.Contains("Executed relationships", output);
    }

    [Fact]
    public void EqualLongestTemplatesKeepBothWordTypes()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        store.ProcessSingleLine("[alternativeNounPhrase->is-a->nounPhrase]");
        store.ProcessSingleLine("[alternativeNounPhrase->hasWords->^??.article ??.noun ??.noun]");
        Thought sentence = module.GetSequenceFromText("the hungry dog", rememberUnknownWords: true);

        module.GetTemplates(sentence);

        Thought word = store.Labeled("w:hungry");
        Assert.Contains(store.Labeled("adjective"), word.Parents);
        // A noun read after "the" is a common noun (RefineNounClasses).
        Assert.Contains(store.Labeled("commonNoun"), word.Parents);
        Assert.DoesNotContain(store.Labeled("unknownWordType"), word.Parents);
        Assert.DoesNotContain(store.Labeled("word"), word.Parents);
    }

    [Theory]
    [InlineData("the hungry dog ate dinner", "adjective", "nounPhrase1")]
    // A noun read after "the" is a common noun (RefineNounClasses).
    [InlineData("the hungry should be fed", "commonNoun", "nounPhrase2")]
    public void TheWinningReadingClassifiesHungry(string input, string expectedClass, string winner)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought sentence = module.GetSequenceFromText(input, rememberUnknownWords: true);
        SeqElement first = (SeqElement)sentence.GetTargetOfFirstLinkOfType("hasWords");

        module.GetTemplates(sentence);

        Assert.Same(store.Labeled(expectedClass), Assert.Single(store.Labeled("w:hungry").Parents));
        Assert.Contains(first.LinksTo, link => link.LinkType == store.Labeled("matchesTemplate") &&
            link.To == store.Labeled(winner));
        // Other readings are kept too ("the hungry" in the first sentence), but only the winning one
        // classifies hungry (the single parent above).
    }

    [Fact]
    public void UnknownAdjectiveLearnsFromItsNounPhraseAndReplacesItsTemporaryParent()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought sentence = module.GetSequenceFromText("the hungry dog", rememberUnknownWords: true);
        Thought word = store.Labeled("w:hungry");
        Assert.Same(store.Labeled("unknownWordType"), Assert.Single(word.Parents));

        module.GetTemplates(sentence);

        Assert.Same(store.Labeled("adjective"), Assert.Single(word.Parents));
        Assert.False(word.HasProperty("isWildcard"));
        Assert.Same(store.Labeled("hungry"), word.GetTargetOfFirstLinkOfType("means"));
        Assert.Contains("[dog→is.!→hungry]", module.Input("the hungry dog"));
    }

    [Fact]
    public void InitializationRemovesRedundantWordParentFromClassifiedVocabulary()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought word = ModuleWord.RememberSpelling(store, "pig", out _);
        word.AddParent(store.Labeled("noun"));
        Assert.Contains(store.Labeled("word"), word.Parents);

        module.Initialize();

        Assert.Same(store.Labeled("noun"), Assert.Single(word.Parents));
        Thought sentence = module.GetSequenceFromText("pig is an animal");
        Assert.NotNull(sentence);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void ClassificationCanBeReassertedAfterDeletingTheConceptOrItsParentLink(bool deleteConcept)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought oldFido = store.Labeled("fido");
        Thought word = store.Labeled("w:fido");
        if (deleteConcept)
        {
            oldFido.Delete();
            Assert.Null(word.GetTargetOfFirstLinkOfType("means"));
            Assert.True(word.HasAncestor("noun"));
        }
        else oldFido.RemoveParent("dog");

        string output = module.Input("Fido is a dog.", rememberUnknownWords: true);

        Thought fido = store.Labeled("fido");
        Assert.NotNull(fido);
        Assert.Same(fido, word.GetTargetOfFirstLinkOfType("means"));
        Assert.NotNull(store.GetLink(fido, store.Labeled("is-a"), store.Labeled("dog")));
        Assert.Contains("[fido→is-a.!→dog]", output);
        Assert.Contains("Executed relationships", output);
        if (!deleteConcept) Assert.Same(oldFido, fido);
        Assert.Single(word.LinksTo.Where(link => link.LinkType == store.Labeled("means")));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void InitializationLoadsThePhraseAndSentenceTemplates(bool useUksCallback)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        if (useUksCallback) module.UKSInitializedNotification();
        else module.Initialize();

        Assert.Null(store.Labeled("interpret:classify"));
        Thought fixedPhrase = store.Labeled("p:is_a");
        Assert.True(fixedPhrase.HasAncestor("phrase"));
        Assert.False(fixedPhrase.HasAncestor("template"));
        Assert.True(store.Labeled("nounPhrase").HasAncestor("template"));
        Assert.False(store.Labeled("nounPhrase").HasAncestor("phrase"));
        Assert.True(store.Labeled("template").HasAncestor("LanguageElement"));
        Assert.True(store.Labeled("is.!").HasProperty("setRelationship"));
        Assert.Null(store.GetLink(store.Labeled("??.noun"), store.Labeled("is"), store.Labeled("??.adjective")));
        // w:ate is a stored (irregular) form of w:eats, with no meaning of its own; a regular form (chasing) is not
        // stored: the rules spell it from the stem. The present participle adds "ongoing" to the meaning.
        Assert.Null(store.Labeled("w:ate").GetTargetOfFirstLinkOfType("means"));
        Assert.Same(store.Labeled("w:ate"), store.Labeled("w:eats").GetTargetOfFirstLinkOfType("hasPastTense"));
        Assert.Null(store.Labeled("w:chasing"));
        Assert.Same(store.Labeled("ongoing"), store.Labeled("presentParticiple").GetTargetOfFirstLinkOfType("addsMeaning"));
        // nounPhrase1-3, nounPhrase4 with a prepositional phrase, nounPhrase5 (adjective and noun),
        // conjoinedNounPhrase, noNounPhrase and possessivePhrase (English's: French has its own).
        Assert.Equal(8,store.Labeled("nounPhrase").Children.Count(child => !child.HasProperty("isWildcard") &&
            ReferenceEquals(child.GetTargetOfFirstLinkOfType("inLanguage"), store.Labeled("languageEN"))));
        foreach (string name in new[] { "nounPhrase1", "nounPhrase2", "nounPhrase3",
            "clauseTemplate", "classificationTemplate", "copulaPredicate", "actionPredicate" })
        {
            Thought template = store.Labeled(name);
            Assert.NotEmpty(template.LinksTo.Where(link => link.LinkType == store.Labeled("means")));
            SeqElement head = Assert.IsType<SeqElement>(template.GetTargetOfFirstLinkOfType("hasWords"));
            foreach (SeqElement element in store.EnumerateSequenceElements(head))
            {
                Assert.StartsWith("??.", element.VLU.Label);
                Assert.True(element.VLU.HasProperty("isWildcard"));
                Assert.DoesNotContain(":", element.VLU.Label);
            }
        }
    }

    [Theory]
    // Every reading is kept, so the shorter phrases inside the longer ones are listed too, except
    // the bare "dog" and "black dog": a singular count noun needs its article (lacksDeterminer).
    // "is chasing" is also a progressiveVerb standing for the verb, so actionPredicate reads it (and gappedPredicate1 the
    // verb alone, as does intransitivePredicate). The sentence is read by clauseTemplate (nested templates; step e deleted actionTemplate and verbPhrase1).
    // The copula complements (NESTED_TEMPLATES.md) read "black"/"brown" (attributeComplement) and the
    // object noun phrase (classComplement) on their own as well.
    [InlineData("the black dog is chasing the cat", "nounPhrase2", 9)]
    [InlineData("the black dog is chasing the brown cat", "nounPhrase1", 8)]
    public void GetTemplatesCombinesThePhraseMatchesIntoASentence(string input, string objectPhrase, int templateCount)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought sentence = module.GetSequenceFromText(input);
        SeqElement first = Assert.IsType<SeqElement>(sentence.GetTargetOfFirstLinkOfType("hasWords"));

        var templates = module.GetTemplates(sentence);
        Assert.Equal(templateCount, templates.Count);
        Thought sentenceTemplate = store.Labeled("clauseTemplate");
        Assert.Contains(sentenceTemplate, templates);
        var meanings = module.GetMeanings(sentence);
        // A described noun phrase means its referent, as a descriptor; a plain one means its class.
        Assert.Contains(meanings, meaning => Describes(store, meaning, "dog", "black"));
        bool IsCat(Thought meaning) => objectPhrase == "nounPhrase1" ? Describes(store, meaning, "cat", "brown") : meaning == store.Labeled("cat");
        Assert.Contains(meanings, IsCat);
        Assert.Contains(store.Labeled("chases.ongoing.!"), meanings);
        Assert.Contains(meanings, meaning => meaning is Link relationship &&
            Describes(store, relationship.From, "dog", "black") &&
            relationship.LinkType == store.Labeled("chases.ongoing.!") && IsCat(relationship.To));
        Assert.DoesNotContain(meanings, meaning => meaning.HasProperty("isWildcard"));
        Assert.Null(store.GetLink(store.Labeled("dog"), store.Labeled("is"), store.Labeled("black")));
        int labelCount = store.Labels.Count;
        Assert.Equal(meanings.Count, module.GetMeanings(sentence).Count);
        Assert.Equal(labelCount, store.Labels.Count);
        SeqElement element = first;
        foreach (string name in new[]
        {
            "nounPhrase1", "nounPhrase1", "nounPhrase1",
            "progressiveVerb", "progressiveVerb"
        })
        {
            var attachments = element.LinksTo.Where(link => link.LinkType == store.Labeled("matchesTemplate")).ToList();
            Assert.Contains(attachments, link => link.To == store.Labeled(name));
            Assert.Contains(attachments, link => link.To == sentenceTemplate);
            element = element.NXT;
        }
        for (; element is not null; element = element.NXT)
        {
            var attachments = element.LinksTo.Where(link => link.LinkType == store.Labeled("matchesTemplate")).ToList();
            Assert.Contains(attachments, link => link.To == store.Labeled(objectPhrase));
            Assert.Contains(attachments, link => link.To == sentenceTemplate);
        }

        // A second call preserves the same attachments.
        var before = store.EnumerateSequenceElements(first)
            .Select(position => position.LinksTo.Count(link => link.LinkType == store.Labeled("matchesTemplate"))).ToList();
        module.GetTemplates(sentence);
        Assert.Equal(before, store.EnumerateSequenceElements(first)
            .Select(position => position.LinksTo.Count(link => link.LinkType == store.Labeled("matchesTemplate"))).ToList());

        string output = module.Input(input);
        Assert.Contains("Word attachments\nw:the (article, isDefinite)    nounPhrase1, classComplement, clauseTemplate", output);
        // "chasing" (read by rule) is also read inside progressiveVerb (and so actionPredicate).
        string verbLine = output.Split('\n').Single(line => line.StartsWith("w:chases (actionVerb, presentParticiple by ingAfterVowelConsonantE)    "));
        Assert.Contains("progressiveVerb", verbLine);
        Assert.Contains("clauseTemplate", verbLine);
        // Every reading is kept, so the line also lists the shorter phrases inside the object phrase.
        string catLine = output.Split('\n').Single(line => line.StartsWith("w:cat (countNoun)    "));
        Assert.Contains(objectPhrase, catLine);
        Assert.Contains("clauseTemplate", catLine);
        // The black dog is a dog that is black (dog0, introduced here); it is the one chasing.
        Assert.Contains("[[dog→oneDescribedAs→[dog→is.!→black]]→chases.ongoing.!→", output);
        Assert.Contains("[dog0→chases.ongoing→", output);
    }

    [Fact]
    public void GetSequenceFromTextRetainsSentenceHistoryAndRejectsUnknownWords()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();

        Assert.Null(module.GetSequenceFromText(" ... "));
        Assert.Throws<FormatException>(() => module.GetSequenceFromText("the unknown dog"));
        Assert.Null(store.Labeled("SentenceIn0"));

        Thought sentence = module.GetSequenceFromText("the black dog is chasing the cat");
        Assert.Contains(store.Labeled("Sentence"), sentence.Parents);
        Assert.True(sentence.HasAncestor("LanguageElement"));
        Assert.Contains("\nSentence input: ^w:the w:black w:dog w:is w:chases w:the w:cat", module.Input("the black dog is chasing the cat"));
        Assert.Equal(2, store.Labeled("Sentence").Children.Count);

        Thought remembered = module.GetSequenceFromText("quux", rememberUnknownWords: true);
        Thought word = store.Labeled("w:quux");
        Assert.IsType<SeqElement>(word.GetTargetOfFirstLinkOfType("spelled"));
        Assert.Same(word, Assert.IsType<SeqElement>(remembered.GetTargetOfFirstLinkOfType("hasWords")).VLU);
    }

    [Theory]
    [InlineData("the black dog is chasing the pig", false)]
    [InlineData("the black dog is chasing the black pig", false)]
    [InlineData("the black dog is chasing the pig", true)]
    public void LongestTemplateLearnsTheNounAndItsMeaning(string input, bool conceptExists)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought existingConcept = conceptExists ? store.GetOrAddThought("pig") : null;
        Thought sentence = module.GetSequenceFromText(input, rememberUnknownWords: true);
        Thought pig = store.Labeled("w:pig");
        Assert.Same(store.Labeled("unknownWordType"), Assert.Single(pig.Parents));
        Assert.IsType<SeqElement>(pig.GetTargetOfFirstLinkOfType("spelled"));

        module.GetTemplates(sentence);
        Thought concept = pig.GetTargetOfFirstLinkOfType("means");
        Assert.Same(store.Labeled("pig"), concept);
        if (conceptExists) Assert.Same(existingConcept, concept);
        Assert.True(pig.HasAncestor("noun"));
        Assert.DoesNotContain(store.Labeled("word"), pig.Parents);
        Assert.DoesNotContain(store.Labeled("unknownWordType"), pig.Parents);
        Assert.Contains(store.Labeled("clauseTemplate"), module.GetTemplates(sentence));
        Assert.Contains(module.GetMeanings(sentence), meaning => meaning is Link relationship &&
            Describes(store, relationship.From, "dog", "black") && relationship.LinkType == store.Labeled("chases.ongoing.!") &&
            (relationship.To == concept || Describes(store, relationship.To, "pig", "black")));
        module.GetTemplates(sentence);
        Assert.Single(pig.LinksTo.Where(link => link.LinkType == store.Labeled("means")));
        // pig was read after "the", so it is a common noun and a singular one needs a determiner.
        Assert.Contains("[pig→is-a.!→animal]", module.Input("A pig is an animal."));
    }

    [Fact]
    public void LongestTemplateCanClassifyTwoUnknownPositions()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought sentence = module.GetSequenceFromText("the globular cluster", rememberUnknownWords: true);

        module.GetTemplates(sentence);

        Assert.Same(store.Labeled("adjective"), Assert.Single(store.Labeled("w:globular").Parents));
        // A noun read after "the" is a common noun (RefineNounClasses).
        Assert.Same(store.Labeled("commonNoun"), Assert.Single(store.Labeled("w:cluster").Parents));
    }
    [Fact]
    public void FixedIsAPhraseCombinesWithKnownNounsToProduceAClassificationDirective()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought sentence = module.GetSequenceFromText("Fido is a dog.");
        SeqElement first = (SeqElement)sentence.GetTargetOfFirstLinkOfType("hasWords");

        var matches = module.GetTemplates(sentence);
        Assert.Contains(store.Labeled("p:is_a"), matches);
        Assert.Contains(store.Labeled("classificationTemplate"), matches);
        Assert.Contains(first.NXT.LinksTo, link => link.LinkType == store.Labeled("matchesTemplate") &&
            link.To == store.Labeled("p:is_a"));
        Assert.Contains(first.NXT.NXT.LinksTo, link => link.LinkType == store.Labeled("matchesTemplate") &&
            link.To == store.Labeled("p:is_a"));

        var meanings = module.GetMeanings(sentence);
        Assert.Contains(meanings, meaning => meaning is Link action &&
            action.From == store.Labeled("fido") && action.To == store.Labeled("dog") &&
            action.LinkType == store.Labeled("is-a.!") && action.LinkType.HasProperty("setRelationship"));
        Assert.Contains("[fido→is-a.!→dog]", module.Input("Fido is a dog."));
    }

    [Theory]
    // The copula's complement chooses the meaning (NESTED_TEMPLATES.md: classComplement, attributeComplement).
    [InlineData("pigs are animals", "classComplement", "is-a.!", "animal")]
    [InlineData("pigs are brown", "attributeComplement", "is.!", "brown")]
    // pig was read after "the", so it is a common noun: a singular one needs a determiner.
    [InlineData("the pig is brown", "attributeComplement", "is.!", "brown")]
    public void CopulaTemplateUsesTheTargetClassToChooseItsMeaning(
        string input, string expectedTemplate, string relationshipType, string target)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        module.Input("the dog is chasing the pig", rememberUnknownWords: true);
        // No rule derives a plural; the form is stored, as BasicWords stores w:dogs.
        Thought pigs = ModuleWord.RememberSpelling(store, "pigs", out _);
        pigs.AddParent(store.Labeled("wordForm"));
        pigs.RemoveParent(store.Labeled("word"));
        store.Labeled("w:pig").AddLink(store.Labeled("hasPlural"), pigs);

        Thought sentence = module.GetSequenceFromText(input);
        var templates = module.GetTemplates(sentence);
        Assert.Contains(store.Labeled(expectedTemplate), templates);
        Assert.Contains(store.Labeled("clauseTemplate"), templates);
        Assert.Contains(module.GetMeanings(sentence), meaning => meaning is Link action &&
            action.From == store.Labeled("pig") && action.LinkType == store.Labeled(relationshipType) &&
            action.To == store.Labeled(target) && action.LinkType.HasProperty("setRelationship"));
        Assert.Contains($"[pig→{relationshipType}→{target}]", module.Input(input));
    }

    [Theory]
    [InlineData("pigs are animals", "is-a", "animal")]
    [InlineData("pigs are brown", "is", "brown")]
    public void FreshPluralInputIsLearnedAsTheNewNounsPluralAndExecutesTheMeaning(
        string input, string relationshipType, string target)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();

        // Neither pig nor pigs is known: the plural rules give pig back, and the reading takes it as a noun.
        string output = module.Input(input, rememberUnknownWords: true);
        Thought word = store.Labeled("w:pig");
        Assert.NotNull(word);
        Assert.True(word.HasAncestor("noun"));
        Assert.Same(store.Labeled("pig"), word.GetTargetOfFirstLinkOfType("means"));
        Assert.Null(store.Labeled("w:pigs"));
        Assert.Contains("\nSentence input: ^w:pig w:is", output);
        Assert.Contains($"[pig→{relationshipType}.!→{target}]", output);
        Link result = Assert.IsType<Link>(store.GetLink(store.Labeled("pig"),
            store.Labeled(relationshipType), store.Labeled(target)));
        Assert.Contains($"Executed relationships\n{result}", output);

        module.Input(input, rememberUnknownWords: true);
        Assert.Same(result, store.GetLink(store.Labeled("pig"),
            store.Labeled(relationshipType), store.Labeled(target)));
        Assert.Single(word.LinksTo.Where(link => link.LinkType == store.Labeled("means")));
    }

    [Fact]
    public void APluralAlreadyRememberedAsAWordIsThatWord()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        ModuleWord.RememberSpelling(store, "pigs", out _);

        string output = module.Input("pigs are animals", rememberUnknownWords: true);
        Assert.Contains("\nSentence input: ^w:pigs w:is", output);
        Assert.NotNull(store.GetLink(store.Labeled("pigs"), store.Labeled("is-a"), store.Labeled("animal")));
        Assert.Null(store.Labeled("w:pig"));
    }

    [Theory]
    [InlineData("Fido is a dog.", "fido", "is-a", "dog")]
    [InlineData("Fido is an animal.", "fido", "is-a", "animal")]
    [InlineData("Dogs are animals.", "dog", "is-a", "animal")]
    [InlineData("Cats are animals.", "cat", "is-a", "animal")]
    [InlineData("Fido is brown.", "fido", "is", "brown")]
    [InlineData("Fido is green.", "fido", "is", "green")]
    [InlineData("Fido is small.", "fido", "is", "small")]
    [InlineData("Dogs are black.", "dog", "is", "black")]
    [InlineData("Cats are large.", "cat", "is", "large")]
    [InlineData("The black dog is brown.", "dog0", "is", "brown")]
    [InlineData("A small cat is an animal.", "cat", "is-a", "animal")]
    [InlineData("Pigs are animals.", "pig", "is-a", "animal")]
    [InlineData("Pigs are brown.", "pig", "is", "brown")]
    public void CurrentSentenceExamplesProduceStoredRelationships(
        string sentence, string source, string relationshipType, string target)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();

        string output = module.Input(sentence, rememberUnknownWords: true);
        Assert.Contains("Executed relationships", output);
        Assert.NotNull(store.GetLink(store.Labeled(source), store.Labeled(relationshipType), store.Labeled(target)));
    }

    [Theory]
    [InlineData("Dogs have tails.", "dog", "has", "tail")]
    [InlineData("Fido has fur.", "fido", "has", "fur")]
    [InlineData("Fido chases cats.", "fido", "chases", "cat")]
    [InlineData("Dogs chase animals.", "dog", "chases", "animal")]
    [InlineData("The dog is chasing the cat.", "dog", "chases.ongoing", "cat")]
    [InlineData("Fido is not black.", "fido", "is.not", "black")]
    [InlineData("Cats are not large.", "cat", "is.not", "large")]
    [InlineData("Dogs are not cats.", "dog", "is-a.not", "cat")]
    [InlineData("Fido is not a cat.", "fido", "is-a.not", "cat")]
    [InlineData("Dogs have 4 legs.", "dog", "has.4", "leg")]
    [InlineData("Fido has 3 legs.", "fido", "has.3", "leg")]
    [InlineData("Cats have 2 tails.", "cat", "has.2", "tail")]
    public void ExpandedTemplatesExecuteTheirIntendedRelationships(
        string sentence, string source, string type, string target)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();

        string output = module.Input(sentence);
        Assert.Contains("Executed relationships", output);
        Assert.NotNull(store.GetLink(store.Labeled(source), store.Labeled(type), store.Labeled(target)));
        Assert.Null(store.GetLink(store.Labeled("leg"), store.Labeled("is"), store.Labeled("3")));
    }

    [Theory]
    [InlineData("Is Fido brown?", "fido", "is", "brown")]
    [InlineData("Is Fido a dog?", "fido", "is-a", "dog")]
    [InlineData("Are cats animals?", "cat", "is-a", "animal")]
    [InlineData("What is brown?", "fido", "is", "brown")]
    public void QueryTemplatesReturnExistingRelationships(string sentence, string source, string type, string target)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        Thought input = module.GetSequenceFromText(sentence);
        module.GetTemplates(input);
        var meanings = module.GetMeanings(input);

        Assert.Contains(meanings, meaning => meaning is Link query && query.LinkType.HasProperty("isPossible"));
        var results = module.Execute(meanings);
        Assert.Contains(results, link => link.From == store.Labeled(source) &&
            link.LinkType == store.Labeled(type) && link.To == store.Labeled(target));
        Assert.Contains("Query results", module.Input(sentence));
    }

    [Fact]
    public void UnmatchedQueryDoesNotAssertItsProposition()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();

        string output = module.Input("Is Fido black?");
        Assert.Contains("Query results\nNo matching relationships.", output);
        Assert.Null(store.GetLink(store.Labeled("fido"), store.Labeled("is"), store.Labeled("black")));
    }

    [Fact]
    public void GreenUsesTheAttributeTemplateAndCanBeQueriedAfterAssertion()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();

        Assert.True(store.Labeled("w:green").HasAncestor("adjective"));
        Assert.Single(ModuleWord.FindWordsBySpelling(store, "green"));
        Assert.Contains("No matching relationships.", module.Input("Is Fido green?"));

        string output = module.Input("Fido is green.", rememberUnknownWords: true);
        Assert.Contains("[fido→is.!→green]", output);
        Link assertion = store.GetLink(store.Labeled("fido"), store.Labeled("is"), store.Labeled("green"));
        Assert.NotNull(assertion);
        Assert.Null(store.GetLink(store.Labeled("fido"), store.Labeled("is-a"), store.Labeled("green")));
        Assert.Contains("Query results\n" + assertion, module.Input("Is Fido green?"));
    }
}
