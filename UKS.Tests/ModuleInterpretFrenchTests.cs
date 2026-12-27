using BrainSimulator.Modules;
using UKS.Helpers;
using Xunit;

namespace UKS.Tests;

// The interpreter in French: BasicWordsFR.txt, InflectionsFR.txt, TemplatesFR.txt and RepliesFR.txt, loaded
// beside the English files into one store, the same code. The words settle a sentence's language, and only
// that language's templates are tried (a template takes only its language's words, or shared ones: names,
// digits); the answer is said in it. A French word means the same concept an English one does (wf:chien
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

    [Theory]
    [InlineData("Fido is black.", "Language: languageEN")]
    [InlineData("Fido est noir.", "Language: languageFR")]
    [InlineData("Fido a une queue.", "Language: languageFR")]  // "a" is a word of both
    [InlineData("¿Es Fido un perro?", "Language: languageES")]
    [InlineData("Fido glorps Rover.", "Language: languageEN")]  // no word of any: the one being spoken
    public void TheWordsSettleTheLanguageBeforeAnyTemplateIsTried(string sentence, string expected)
    {
        var (_, module) = FrenchInterpreter();
        string report = module.Input(sentence, rememberUnknownWords: true);
        Assert.Contains(expected, report);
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
