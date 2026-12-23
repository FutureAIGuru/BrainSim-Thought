using BrainSimulator.Modules;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

// The interpreter in French: BasicWordsFR.txt, InflectionsFR.txt, TemplatesFR.txt and RepliesFR.txt, loaded
// beside the English files into one store, the same code. Every language's templates read a sentence; a
// template takes only its language's words (or shared ones: names, digits), so one language's reading
// survives, and the answer is said in it. A French word means the same concept an English one does (wf:chien
// means dog), so what is stored is shared.
public class ModuleInterpretFrenchTests
{
    private static (UKS store, ModuleInterpret module) FrenchInterpreter()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private static string Say(ModuleInterpret module, string sentence)
    {
        module.Input(sentence, rememberUnknownWords: true);
        return module.Answer;
    }

    private static Link? Fact(UKS store, string from, string type, string to) =>
        store.GetLink(store.Labeled(from), store.Labeled(type), store.Labeled(to));

    [Fact]
    public void AStatementIsStoredAndAQuestionAnsweredInFrench()
    {
        var (store, module) = FrenchInterpreter();

        // "Fido is black." / "Is Fido black?"
        Assert.Equal("D'accord.", Say(module, "Fido est noir."));
        Assert.NotNull(Fact(store, "fido", "is", "black"));
        Assert.Equal("Fido est noir.", Say(module, "Est-ce que Fido est noir ?"));
        // "Is Fido green?" Nothing says so.
        Assert.Equal("Je ne sais pas.", Say(module, "Est-ce que Fido est vert ?"));
    }

    [Fact]
    public void WhereIsAnsweredWithTheArticleOfTheNounsGender()
    {
        var (store, module) = FrenchInterpreter();

        // "Fido is in the yard." / "Where is Fido?" -> "Fido is in a yard." (jardin is masculine: un)
        Assert.Equal("D'accord.", Say(module, "Fido est dans le jardin."));
        Assert.NotNull(Fact(store, "fido", "located", "yard"));
        Assert.Equal("Fido est dans un jardin.", Say(module, "Où est Fido ?"));
        // "Rover is in the kitchen." (cuisine is feminine: une)
        Say(module, "Rover est dans la cuisine.");
        Assert.Equal("Rover est dans une cuisine.", Say(module, "Où est Rover ?"));
    }

    [Fact]
    public void RegularPluralsAreReadByTheFrenchRules()
    {
        var (store, module) = FrenchInterpreter();

        // "Dogs are animals." chiens: chien + s; animaux: animal, -al becomes -aux.
        Assert.Equal("D'accord.", Say(module, "Les chiens sont des animaux."));
        Assert.NotNull(Fact(store, "dog", "is-a", "animal"));
        Assert.Equal("Les chiens sont des animaux.", Say(module, "Est-ce que les chiens sont des animaux ?"));
        // "Birds are animals." oiseaux: oiseau, -eau becomes -eaux.
        Say(module, "Les oiseaux sont des animaux.");
        Assert.NotNull(Fact(store, "bird", "is-a", "animal"));
    }

    [Fact]
    public void AnAdjectiveAfterItsNounDescribesAThing()
    {
        var (store, module) = FrenchInterpreter();
        Say(module, "Fido est un chien.");
        Say(module, "Fido est noir.");

        // "The black dog is in the house.": the black dog is Fido.
        Assert.Equal("D'accord.", Say(module, "Le chien noir est dans la maison."));
        Assert.NotNull(Fact(store, "fido", "located", "house"));
        Assert.Equal("Fido est dans une maison.", Say(module, "Où est Fido ?"));
    }

    [Fact]
    public void ARuleIsKeptAndUsed()
    {
        var (_, module) = FrenchInterpreter();

        // "Fido is wet if Fido is outside." / "Fido is outside." / "Is Fido wet?"
        Assert.Equal("D'accord.", Say(module, "Fido est mouillé si Fido est dehors."));
        Assert.StartsWith("Je ne sais pas.", Say(module, "Est-ce que Fido est mouillé ?"));
        Say(module, "Fido est dehors.");
        Assert.Equal("Fido est mouillé, parce que Fido est dehors.", Say(module, "Est-ce que Fido est mouillé ?"));
    }

    [Fact]
    public void ASentenceItCannotReadIsSaidSo()
    {
        var (_, module) = FrenchInterpreter();

        // A sentence with no word of either language (a name and a new word) is answered in the language
        // the conversation is in.
        Say(module, "Fido est noir.");
        // ("Fido glorp." is read now: a new verb with no object.)
        Assert.Equal("Je ne comprends pas. Pouvez-vous le dire autrement ?", Say(module, "Fido glorp zorp."));
    }

    [Fact]
    public void EachSentenceIsAnsweredInItsOwnLanguageAndTheKnowledgeIsShared()
    {
        var (_, module) = FrenchInterpreter();

        // Told in French, asked in English, and the other way round.
        Assert.Equal("D'accord.", Say(module, "Fido est dans le jardin."));
        Assert.Equal("Fido is in a yard.", Say(module, "Where is Fido?"));
        Assert.Equal("OK.", Say(module, "Rover is black."));
        Assert.Equal("Rover est noir.", Say(module, "Est-ce que Rover est noir ?"));
        // "a" is the English article and the French "has": two words that share a spelling.
        Assert.Equal("D'accord.", Say(module, "Fido a une queue."));
        Assert.Equal("OK.", Say(module, "Fido is a dog."));
        // Not understood: said in the language the words are in.
        Assert.Equal("Je ne comprends pas. Pouvez-vous le dire autrement ?", Say(module, "Le chien glorp le."));
        Assert.Equal("I don't understand. Can you say it another way?", Say(module, "The dog glorps the."));
    }

    [Fact]
    public void AStoreLoadedAgainKnowsEachWordsLanguage()
    {
        // A network saved before its words were marked, then reopened: the knowledge files add nothing new,
        // and the languages come from what each file names.
        var (store, _) = FrenchInterpreter();
        foreach (Thought thought in store.AtomicThoughts.ToList()) thought.RemoveLinks(store.Labeled("inLanguage"));
        Assert.Null(store.Labeled("w:cat").GetTargetOfFirstLinkOfType("inLanguage"));
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();

        Assert.Equal("OK.", Say(module, "The cat is outside."));
        Assert.Equal("Le chat est dehors.", Say(module, "Où est le chat ?"));
        Assert.Equal("The cat is outside.", Say(module, "Where is the cat?"));
    }
}
