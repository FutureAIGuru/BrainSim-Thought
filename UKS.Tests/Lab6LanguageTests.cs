using System.Text.Json;
using UKS.Agents;
using Xunit;

namespace UKS.Tests;

/// <summary>
/// Lab 6, Experiment 2 (UKSWeb/wwwroot/lab6-sentences.json): every sentence the page offers, with every choice for its
/// blanks, means the same in each language, and every answer can be said in each.
/// </summary>
public class Lab6LanguageTests
{
    private static readonly string[] languages = ["EN", "ES", "FR"];

    [Theory]
    [InlineData("what")]
    [InlineData("tellPlace")]
    [InlineData("askPlace")]
    [InlineData("tellColor")]
    [InlineData("askColor")]
    [InlineData("tellKind")]
    [InlineData("askKind")]
    public void ASentenceMeansTheSameInEveryLanguage(string id)
    {
        using JsonDocument data = JsonDocument.Parse(File.ReadAllText(PageFile("lab6-sentences.json")));
        JsonElement sentence = data.RootElement.GetProperty("sentences").EnumerateArray().Single(item => item.GetProperty("id").GetString() == id);
        LanguageAgent agent = NewAgent();
        // Something to find for whoever is asked about.
        foreach (string told in new[] { "Rover is in the yard.", "The cat is in the kitchen.", "Fido is in the house.", "Rover is black.", "The cat is white.",
            "Rover is a dog.", "The cat is an animal." })
            agent.Read(told);
        foreach (Dictionary<string, string> choice in Choices(sentence, data.RootElement.GetProperty("blanks")))
        {
            string? meant = null;
            foreach (string language in languages)
            {
                string text = Filled(sentence.GetProperty(language).GetString()!, choice, data.RootElement.GetProperty("blanks"), language);
                foreach (string answerIn in id.StartsWith("tell") ? [language] : languages)
                {
                    SentenceResult read = Assert.Single(agent.Read(text, answerIn).Sentences);
                    string meaning = string.Join(" ", read.Meanings.Select(relationship => relationship.Text));
                    Assert.True(read.Outcome == (id.StartsWith("tell") ? "stated" : "asked"), $"{text}: {read.Outcome}, {read.Answer}");
                    Assert.True(read.Language == language, $"{text}: read as {read.Language}");
                    Assert.True(read.ReadAs is null && meaning.Length > 0, $"{text}: read as {read.ReadAs}, meaning {meaning}");
                    meant ??= meaning;
                    Assert.True(meaning == meant, $"{text}: {meaning}, not {meant}");
                    if (read.Outcome != "asked") continue;
                    Assert.True(read.Results.Count > 0 && read.Said.Count > 0, $"{text} in {answerIn}: {read.Answer}");
                }
            }
        }
    }

    [Fact]
    public void TheResultHoldsEveryStage()
    {
        SentenceResult read = Assert.Single(NewAgent().Read("What are dogs?", "ES").Sentences);
        Assert.Equal(["w:what", "w:is", "w:dog"], read.Words.Select(word => word.Word));
        Assert.Equal("plural", read.Words[2].Inflection);
        Assert.Equal((0, 2), (read.Reading!.First, read.Reading.Last));
        Assert.Equal(new RelationshipResult("[dog→is-a.?→??]", "dog", "is-a.?", "??"), Assert.Single(read.Meanings));
        Assert.Equal("[dog→is-a→animal]", Assert.Single(read.Results).Text);
        Assert.Equal("Los perros son animales.", read.Answer);
        Assert.Contains(read.Matches, match => match.Used);
    }

    [Fact]
    public void ASentenceNothingReadSaysHowFarItGot()
    {
        LanguageResult result = NewAgent().Read("The ball is mine.");
        Assert.Equal(("notRead", "explanation"), (result.Outcome, result.WaitsFor));
        Assert.Contains(Assert.Single(result.Sentences).Attempts, attempt => attempt.StoppedAt is not null && attempt.Needed is not null);
    }

    [Fact]
    public void OldSentencesAreForgottenAndWhatTheySaidIsKept()
    {
        LanguageAgent agent = NewAgent();
        foreach (string text in new[] { "Rover is black.", "Fido is in the yard.", "Where is Fido?", "What are dogs?" }) agent.Read(text);
        agent.ForgetOldSentences(2);
        Assert.Equal(2, agent.Store.Labeled("Sentence")!.Children.Count);
        Assert.Equal("Rover is black.", agent.Read("What color is Rover?").Answer);
    }

    [Theory]  // Experiment 4's examples (lab6.html), in the page's order
    [InlineData("Dogs are animals.", "stated")]
    [InlineData("The black dog is in the yard.", "stated")]
    [InlineData("Is the black dog in the yard?", "asked")]
    [InlineData("Fido chased the small brown cat in the kitchen.", "stated")]
    [InlineData("What did Fido chase?", "asked")]
    [InlineData("The dog that chased the cat is brown.", "stated")]
    [InlineData("Fido is cold if Fido is outside.", "stated")]
    [InlineData("The dog glorps the zorp.", "stated")]
    [InlineData("El gato negro está en la casa.", "stated")]
    public void AnExampleIsReadWithEveryWordInItsTree(string text, string outcome)
    {
        SentenceResult read = Assert.Single(NewAgent().Read(text).Sentences);
        Assert.Equal(outcome, read.Outcome);
        var words = new List<int>();
        AddWords(read.Reading!, words);
        Assert.Equal(Enumerable.Range(0, read.Words.Count), words);
    }

    [Fact]
    public void ANewWordIsMarkedNew()
    {
        LanguageAgent agent = NewAgent();
        Assert.Equal(["glorps", "zorp"], Assert.Single(agent.Read("The dog glorps the zorp.").Sentences).Words.Where(word => word.IsNew).Select(word => word.Text));
        Assert.DoesNotContain(Assert.Single(agent.Read("The zorp is black.").Sentences).Words, word => word.IsNew && word.Text != "zorp");
    }

    // Experiment 5's examples (lab6-examples.json), played in the page's order as the page plays them.
    [Fact]
    public void TheExamplesTeachWhatTheySay()
    {
        LanguageAgent agent = NewAgent();
        using JsonDocument examples = JsonDocument.Parse(File.ReadAllText(PageFile("lab6-examples.json")));
        var last = new List<LanguageResult>();
        var learned = new List<string>();
        foreach (JsonElement example in examples.RootElement.EnumerateArray())
        {
            LanguageResult? result = null;
            foreach (JsonElement line in example.GetProperty("lines").EnumerateArray())
            {
                bool isAdded = line.TryGetProperty("add", out JsonElement text);
                if (isAdded) Assert.True(result!.WaitsFor is not null, $"Nothing waits for: {text}");
                else text = line.GetProperty("say");
                result = agent.Read(text.GetString()!, add: isAdded);
                learned.AddRange(result.Learned.Select(rule => rule.Text));
            }
            last.Add(result!);
        }
        Assert.Equal(["Cats are animals.", "Rover is inside.", "Rover chased the ball.\nRover chased Fido.", "Spot is bigger than Fido.",
            "No, Spot is bigger than Fido.", "Spot is happier than Fido.", "A mouse is an animal."], last.Select(result => result.Answer.ReplaceLineEndings("\n")));
        Assert.Equal(["[big.more→hasProperty→isTransitive]", "[small.more→inverseOf→big.more]", "[more→hasProperty→isTransitive]"], learned);
        Assert.Equal(3, last[^1].Templates.Count);
        Assert.Equal(["??.nounPhrase.learnedRole0", "w:count", "w:as", "??.nounPhrase.learnedRole1"], last[0].Templates[0].Sequence);
    }

    // Experiment 3's words.
    [Theory]
    [InlineData("dogs", "dog", "plural", "rule", "sDefault")]
    [InlineData("chased", "chases", "pastTense", "rule", "edAfterVowelConsonantE")]
    [InlineData("chase", "chases", "plural", "rule", "sDefault")]
    [InlineData("happier", "happy", "comparative", "rule", "erAfterConsonantY")]
    [InlineData("feet", "foot", "plural", "exception", "foots")]
    [InlineData("were", "is", "pastTense", "exception", null)]
    [InlineData("chases", "chases", null, "base", null)]
    public void AWordIsABaseAndAModifierByRuleOrException(string text, string stored, string? modifier, string how, string? ruleOrInstead)
    {
        InflectionReading reading = Inflections().Read(text).Readings[0];
        Assert.Equal((stored, modifier, how), (reading.Base, reading.Modifier, reading.How));
        if (ruleOrInstead is not null) Assert.Equal(ruleOrInstead, how == "rule" ? reading.Rules[^1].Rule : reading.ByRule);
    }

    [Fact]
    public void ARuleIsTwoSequencesAndAnExceptionBlocksIt()
    {
        InflectionAgent agent = Inflections();
        InflectionReading ponies = agent.Read("ponies").Guesses[0];
        Assert.Equal(("pony", "plural"), (ponies.Base, ponies.Modifier));
        Assert.Equal(["sDefault", "sAfterConsonantY"], ponies.Rules.Select(rule => rule.Rule));
        Assert.Equal(["??.consonant", "y"], ponies.Rules[1].BaseEnding);
        Assert.Equal(["??.consonant", "i", "e", "s"], ponies.Rules[1].FormEnding);
        InflectionResult goed = agent.Read("goed");
        Assert.Empty(goed.Readings);
        Assert.Equal(("goes", "went"), (goed.Rejected[0].Base, goed.Rejected[0].ByRule));
        Assert.Equal("wug", agent.Read("wugs").Guesses[0].Base);
    }

    // The interpreter's store holds three languages' rules.
    [Fact]
    public void OtherLanguagesRulesAreLeftOut()
    {
        var agent = new InflectionAgent(NewAgent().Store) { KnowledgeFiles = [] };
        agent.Initialize();
        InflectionReading dogs = Assert.Single(agent.Read("dogs").Readings);
        Assert.Equal(("dog", "sDefault"), (dogs.Base, dogs.Rules[^1].Rule));
    }

    private static InflectionAgent Inflections()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var agent = new InflectionAgent(store);
        agent.Initialize();
        return agent;
    }

    [Fact]
    public void ASpellingIsAskedAboutInTheSentencesLanguage()
    {
        LanguageAgent agent = NewAgent();
        agent.Read("El gato negro está en la casa.");
        LanguageResult asked = agent.Read("Horses eat hay.");
        Assert.Equal(("notSettled", "yesOrNo"), (asked.Outcome, asked.WaitsFor));
        Assert.StartsWith("Did you mean", asked.Answer);
    }

    [Fact]
    public void KnownWordsAreThoseOfTheLanguage()
    {
        LanguageAgent agent = NewAgent();
        Assert.Contains(agent.KnownWords("EN"), word => word.Text == "dog" && word.Classes.Contains("countNoun"));
        Assert.Contains(agent.KnownWords("ES"), word => word.Text == "perro");
        Assert.DoesNotContain(agent.KnownWords("ES"), word => word.Text == "dog");
    }

    private static void AddWords(ReadingResult reading, List<int> words)
    {
        foreach (PartResult part in reading.Parts)
            if (part.Reading is not null) AddWords(part.Reading, words);
            else if (part.Word is int word) words.Add(word);
    }

    private static LanguageAgent NewAgent()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var agent = new LanguageAgent(store);
        agent.Initialize();
        return agent;
    }

    // Every way to fill a sentence's blanks (the English form names them).
    private static List<Dictionary<string, string>> Choices(JsonElement sentence, JsonElement blanks)
    {
        List<Dictionary<string, string>> choices = [[]];
        foreach (JsonProperty blank in blanks.EnumerateObject())
        {
            if (!sentence.GetProperty("EN").GetString()!.Contains("{" + blank.Name + "}")) continue;
            var longer = new List<Dictionary<string, string>>();
            foreach (Dictionary<string, string> choice in choices)
                foreach (JsonProperty option in blank.Value.EnumerateObject())
                    longer.Add(new Dictionary<string, string>(choice) { [blank.Name] = option.Name });
            choices = longer;
        }
        return choices;
    }

    // As the page fills it: the first letter of the sentence is a capital.
    private static string Filled(string text, Dictionary<string, string> choice, JsonElement blanks, string language)
    {
        foreach (var (blank, option) in choice)
            text = text.Replace("{" + blank + "}", blanks.GetProperty(blank).GetProperty(option).GetProperty(language).GetString());
        if (language == "EN") text = text.Replace(" a animal", " an animal");
        int letter = text.TakeWhile(character => !char.IsLetter(character)).Count();
        return text[..letter] + char.ToUpperInvariant(text[letter]) + text[(letter + 1)..];
    }

    private static string PageFile(string file)
    {
        DirectoryInfo? folder = new(AppContext.BaseDirectory);
        while (folder is not null && !Directory.Exists(Path.Combine(folder.FullName, "UKSWeb"))) folder = folder.Parent;
        return Path.Combine(folder!.FullName, "UKSWeb", "wwwroot", file);
    }
}
