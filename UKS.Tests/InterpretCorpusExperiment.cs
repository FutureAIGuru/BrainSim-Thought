using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using BrainSimulator.Modules;
using UKS.Agents;
using UKS.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Corpus diagnostic (not training): reads a file of sentences, one per line, through ModuleInterpret.Input and
/// reports what share is read, the words most often not known, the shapes of the sentences nothing reads, and a
/// sample of what was stored, so real text ranks what to add next. Runs only with INTERPRET_CORPUS set: to 1 for
/// Corpus/TinyStories300.txt (300 sentences of TinyStories, which is public domain), else to a file. INTERPRET_CORPUS_MODE: fresh (an interpreter per sentence: coverage), continuous (one interpreter for
/// the whole file: what it learns carries over), or both (default). INTERPRET_CORPUS_VOCABULARY: extra
/// vocabulary files (';'-separated), imported after BasicWords; "kernel" is UKSContent/KernelWords.txt. INTERPRET_CORPUS_DETAILS: a file for every
/// sentence's reading; INTERPRET_CORPUS_PROGRESS: a file each sentence is appended to before it is read (to
/// find one that hangs); INTERPRET_COMPARE_SEARCH: a file listing where the activation search's matches differ from
/// the recognition walk's (design review phase 3, step e), with a count per template. Corpus/prepare_corpus.py makes a sentence file from TinyStories, Corpus/kernel_words.py
/// a kernel word list for make_wordnet_words.py --words. A "Did you mean" question is answered no (corpus words are spelled right); a request
/// to say a sentence another way is dropped with a blank line.
/// </summary>
public class InterpretCorpusExperiment
{
    private readonly ITestOutputHelper output;
    public InterpretCorpusExperiment(ITestOutputHelper output) => this.output = output;

    private sealed class Tally
    {
        public readonly Dictionary<string, int> Outcomes = new();
        public readonly Dictionary<string, int> Unknown = new();
        public readonly Dictionary<string, int> Misread = new();
        public readonly Dictionary<string, int> Shapes = new();
        public readonly List<string> Stated = new();
        public readonly StringBuilder Details = new();
        public int Sentences;
        public long Milliseconds;
        public static void Add(Dictionary<string, int> counts, string key) => counts[key] = counts.GetValueOrDefault(key) + 1;
    }

    [Fact]
    public void ReadTheCorpus()
    {
        string? path = Environment.GetEnvironmentVariable("INTERPRET_CORPUS");
        if (string.IsNullOrEmpty(path)) return;
        string mode = Environment.GetEnvironmentVariable("INTERPRET_CORPUS_MODE") ?? "both";
        if (path == "1") path = Path.Combine(RepositoryRoot(), "UKS.Tests", "Corpus", "TinyStories300.txt");
        string[] vocabulary = (Environment.GetEnvironmentVariable("INTERPRET_CORPUS_VOCABULARY") ?? "")
            .Split(';', StringSplitOptions.RemoveEmptyEntries)
            .Select(file => file == "kernel" ? Path.Combine(RepositoryRoot(), "BrainSimulator", "UKSContent", "KernelWords.txt") : file).ToArray();
        List<string> sentences = File.ReadAllLines(path).Select(line => line.Trim()).Where(line => line.Length > 0).ToList();

        ModuleInterpret.ExtraVocabularyFiles.Clear();
        ModuleInterpret.ExtraVocabularyFiles.AddRange(vocabulary);
        ModuleInterpret.LateMeaningChanges = 0;
        ModuleInterpret.LateMeaningDetails.Clear();
        string? comparisonPath = Environment.GetEnvironmentVariable("INTERPRET_COMPARE_SEARCH");
        // Each difference once (a sentence is recognized several times: soft failure, teaching).
        var differences = new List<string>();
        var seen = new HashSet<string>();
        if (!string.IsNullOrEmpty(comparisonPath))
            RecognitionAgents.SearchComparison = line => { if (seen.Add(line)) differences.Add(line); };
        try
        {
            var (pristine, _) = Fresh();
            var report = new StringBuilder();
            report.AppendLine($"# Corpus: {Path.GetFileName(path)}, {sentences.Count} sentences" +
                (vocabulary.Length > 0 ? $"; extra vocabulary: {string.Join(", ", vocabulary.Select(Path.GetFileName))}" : ""));
            report.AppendLine(Understood(pristine, sentences));
            var details = new StringBuilder();
            if (mode is "fresh" or "both") report.AppendLine(Summary("fresh (an interpreter per sentence)", Run(sentences, pristine, continuous: false, details), pristine, null));
            if (mode is "continuous" or "both")
            {
                Tally tally = Run(sentences, pristine, continuous: true, details, out UKS learned);
                report.AppendLine(Summary("continuous (one interpreter, learning carries over)", tally, pristine, learned));
            }
            // Design review phase 4: meanings GetMeanings still changed after recognition bound them.
            report.AppendLine($"Meanings changed after recognition: {ModuleInterpret.LateMeaningChanges}");
            foreach (string late in ModuleInterpret.LateMeaningDetails) report.AppendLine("  " + late);
            output.WriteLine(report.ToString());
            if (Environment.GetEnvironmentVariable("INTERPRET_CORPUS_DETAILS") is string detailsPath && detailsPath.Length > 0)
                File.WriteAllText(detailsPath, report + "\n\n" + details);
        }
        finally
        {
            ModuleInterpret.ExtraVocabularyFiles.Clear();
            RecognitionAgents.SearchComparison = null;
            if (!string.IsNullOrEmpty(comparisonPath)) File.WriteAllText(comparisonPath, ComparisonReport(differences));
        }
    }

    // The differences, with a count per template and kind (the walk found an end the search didn't, or the reverse).
    private static string ComparisonReport(List<string> differences)
    {
        var counts = new Dictionary<string, int>();
        foreach (string line in differences)
        {
            string template = line.Substring(0, line.IndexOf(" at ", StringComparison.Ordinal));
            if (!line.Contains("walk only []")) Tally.Add(counts, template + ": walk only");
            if (!line.Contains("search only []")) Tally.Add(counts, template + ": search only");
        }
        var report = new StringBuilder();
        report.AppendLine($"# {differences.Count} differences");
        var ranked = new List<KeyValuePair<string, int>>(counts);
        ranked.Sort((a, b) => b.Value.CompareTo(a.Value));
        foreach (var (key, count) in ranked) report.AppendLine($"{count,5}  {key}");
        report.AppendLine();
        foreach (string line in differences) report.AppendLine(line);
        return report.ToString();
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "BrainSim Thought.sln"))) return directory.FullName;
        throw new DirectoryNotFoundException("BrainSim Thought.sln not found above " + AppContext.BaseDirectory);
    }

    private static (UKS store, ModuleInterpret module) Fresh()
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        return (store, module);
    }

    private Tally Run(List<string> sentences, UKS pristine, bool continuous, StringBuilder details) =>
        Run(sentences, pristine, continuous, details, out _);

    private Tally Run(List<string> sentences, UKS pristine, bool continuous, StringBuilder details, out UKS store)
    {
        var tally = new Tally();
        var (shared, sharedModule) = continuous ? Fresh() : (null!, null!);
        store = shared;
        details.AppendLine($"\n## {(continuous ? "continuous" : "fresh")}");
        foreach (string sentence in sentences)
        {
            var (s, module) = continuous ? (shared, sharedModule) : Fresh();
            if (Environment.GetEnvironmentVariable("INTERPRET_CORPUS_PROGRESS") is string progress && progress.Length > 0)
                File.AppendAllText(progress, (continuous ? "c " : "f ") + sentence + "\n");
            var clock = Stopwatch.StartNew();
            string read = module.Input(sentence, rememberUnknownWords: true);
            string answer = module.Answer;
            if (module.AsksYesOrNo)
            {
                read += "\n(answered no)\n" + module.Input("no", rememberUnknownWords: true);
                answer = "(no) " + module.Answer;
            }
            if (module.Answer.StartsWith("I don't understand") || module.Answer.StartsWith("I still can't")) module.Input("", rememberUnknownWords: true);
            clock.Stop();
            tally.Milliseconds += clock.ElapsedMilliseconds;
            tally.Sentences++;

            Thought? record = s.Labeled("Sentence")?.Children.LastOrDefault(child => child.Label?.StartsWith("SentenceIn") == true);
            string outcome = record?.GetTargetOfFirstLinkOfType("hadOutcome")?.Label ?? "none";
            if (record?.GetTargetOfFirstLinkOfType("readApproximatelyAs") is not null || answer.Contains("(I read it as")) outcome = "read with edits";
            Tally.Add(tally.Outcomes, outcome);

            foreach (Match line in Regex.Matches(read, @"^(\S+) → (.*)$", RegexOptions.Multiline))
            {
                string token = line.Groups[1].Value, how = line.Groups[2].Value;
                if (how.Contains("not known")) Tally.Add(tally.Unknown, token);
                else if (how.Contains("misspelling")) Tally.Add(tally.Misread, token);
                else if (how.Contains("(a known word)") && ModuleWord.FindWordsBySpelling(pristine, token).ToList() is { Count: > 0 } words &&
                    words.All(word => word.HasAncestor("unknownWordType"))) Tally.Add(tally.Unknown, token);
            }
            string facts = Section(read, "Executed relationships");
            if (outcome is "stated" or "read with edits" && facts.Length > 0) tally.Stated.Add($"{sentence} → {facts}");
            if (record?.GetTargetOfFirstLinkOfType("hasChunks") is SeqElement chunks)
                Tally.Add(tally.Shapes, string.Join(" ", s.FlattenSequence(chunks).Select(chunk => Abstract(chunk, pristine))));
            details.AppendLine($"- {sentence} → {answer} [{outcome}] {facts}");
        }
        return tally;
    }

    // The lines of a report section, up to the next blank line, joined.
    private static string Section(string report, string heading)
    {
        int at = report.IndexOf(heading + "\n", StringComparison.Ordinal);
        if (at < 0) return "";
        IEnumerable<string> lines = report[(at + heading.Length + 1)..].Split('\n').TakeWhile(line => line.Trim().Length > 0);
        return string.Join(" ", lines.Select(line => line.Trim()));
    }

    // A chunk as a class: a phrase chunk as itself, a word as its class in the vocabulary (NEW if it has none).
    private static string Abstract(Thought chunk, UKS pristine)
    {
        if (chunk.Label is not string label || !label.StartsWith("w:")) return chunk.Label ?? "?";
        Thought? known = pristine.Labeled(label);
        Thought? wordClass = known?.Parents.FirstOrDefault(parent => parent.HasAncestor("wordType") && parent.Label != "unknownWordType");
        return wordClass is null ? "NEW" : wordClass.Label + "(" + label[2..] + ")";
    }

    // How many of the corpus's word tokens the vocabulary has a word for, and how many of those mean
    // something beyond the concept their spelling names (a known word "understood", ModuleInterpret.Understands).
    private static string Understood(UKS pristine, List<string> sentences)
    {
        var tokens = sentences.SelectMany(sentence => Regex.Matches(sentence.ToLowerInvariant(), "[a-z]+").Select(match => match.Value)).ToList();
        var distinct = tokens.Distinct().ToList();
        int spelled = distinct.Count(token => ModuleWord.FindWordsBySpelling(pristine, token).Any(word => !word.HasAncestor("unknownWordType")));
        int understood = distinct.Count(token => ModuleWord.FindWordsBySpelling(pristine, token).Any(ModuleInterpret.Understands));
        return $"Vocabulary for the corpus's {distinct.Count} distinct words ({tokens.Count} tokens): {spelled} have a word of a class " +
            $"(spelled as typed; regular forms read by rule are not counted), {understood} of them understood (a meaning beyond their spelling's concept).";
    }

    private static string Summary(string title, Tally tally, UKS pristine, UKS? learned)
    {
        var text = new StringBuilder($"\n## {title}\n");
        text.AppendLine($"{tally.Sentences} sentences in {tally.Milliseconds / 1000.0:0.0} s ({tally.Milliseconds / Math.Max(1, tally.Sentences)} ms each)");
        text.AppendLine("Outcomes: " + string.Join(", ", tally.Outcomes.OrderByDescending(pair => pair.Value)
            .Select(pair => $"{pair.Key} {pair.Value} ({100.0 * pair.Value / tally.Sentences:0}%)")));
        text.AppendLine("Words not known, most frequent: " + string.Join(", ", tally.Unknown.OrderByDescending(pair => pair.Value).Take(80).Select(pair => $"{pair.Key} {pair.Value}")));
        text.AppendLine("Read as misspellings of known words: " + string.Join(", ", tally.Misread.OrderByDescending(pair => pair.Value).Take(30).Select(pair => $"{pair.Key} {pair.Value}")));
        text.AppendLine($"Shapes of sentences nothing read ({tally.Shapes.Count} different, of {tally.Shapes.Values.Sum()}), most frequent:");
        foreach (var (shape, count) in tally.Shapes.OrderByDescending(pair => pair.Value).Take(25)) text.AppendLine($"  {count} × {shape}");
        if (learned is not null && learned.Labeled("discoveredPattern") is Thought patterns)
        {
            text.AppendLine($"Discovered patterns ({patterns.Children.Count}), by sentences:");
            foreach (Thought pattern in patterns.Children.OrderByDescending(Evidence).Take(20))
                text.AppendLine($"  {Evidence(pattern)} × " + string.Join(" ", learned.FlattenSequence(pattern.GetTargetOfFirstLinkOfType("hasChunks")).Select(element =>
                    UKS.IsWildcard(element) ? "{" + string.Join(", ", element.Parents.Where(parent => parent.HasAncestor("discoveredClass"))
                        .SelectMany(parent => parent.Children).Where(member => !UKS.IsWildcard(member)).Select(member => member.Label).Distinct().Take(8)) + "}" : element.Label)));
        }
        text.AppendLine("Sample of what was stored (every 8th):");
        foreach (string stated in tally.Stated.Where((_, index) => index % 8 == 0).Take(30)) text.AppendLine("  " + stated);
        return text.ToString();

        static int Evidence(Thought pattern) => pattern.LinksTo.Count(link => link.LinkType?.Label == "evidence");
    }
}
