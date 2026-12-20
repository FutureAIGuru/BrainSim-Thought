using System;
using System.Collections.Generic;
using System.Linq;
using BrainSimulator.Modules;
using UKS.Helpers;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Experiment C: how much simple English ModuleInterpret reads, graded so the levels tell grammar
/// from vocabulary. An experiment, not a test: it runs only with INTERPRET_COVERAGE=1 and prints a
/// table (dotnet test --filter InterpretCoverageExperiment --logger "console;verbosity=detailed").
/// Each sentence is read by a fresh interpreter (BasicWords' demo facts only). An expectation is
/// a fact "from|type|to" that must be stored, or "~text" the answer must contain.
/// </summary>
public class InterpretCoverageExperiment
{
    private readonly ITestOutputHelper output;
    public InterpretCoverageExperiment(ITestOutputHelper output) => this.output = output;

    private static readonly (string Level, string[] Sentences)[] Corpus =
    [
        ("L1 known words, known shapes", [
            "The cat is black.|cat|is|black", "A cat is an animal.|cat|is-a|animal", "The dog chased the cat.|dog|was.chases|cat",
            "The cat chases the dog.|cat|chases|dog", "Fido eats dinner.|fido|eats|dinner", "The dog ate the dinner.|dog|was.eats|dinner",
            "Fido plays fetch.|fido|plays|fetch", "The cat has fur.|cat|has|fur", "Cats have tails.|cat|has|tail",
            "A dog has 4 legs.|dog|has.4|leg", "The cat has 1 tail.|cat|has.1|tail", "Fido is in the kitchen.|fido|located|kitchen",
            "The cat is under the table.|cat|located.under|table", "The ball is on the bed.|ball|located.on|bed",
            "Fido is near the doghouse.|fido|located.near|doghouse", "The cat is behind the house.|cat|located.behind|house",
            "Fido went outside.|fido|was.goes|outside", "Fido is small.|fido|is|small", "The large dog is black.",
            "The dog is chasing the cat.|dog|chases.ongoing|cat", "Fido is not black.|fido|is.not|black",
            "A cat is not a dog.|cat|is-a.not|dog", "Fido is green and the cat is black.|cat|is|black",
            "Fido is brown if Fido is outside.", "Fido played fetch in the yard.", "Dogs chase cats.|dog|chases|cat",
            "Cats eat dinner.|cat|eats|dinner", "Is Fido a dog?|~dog", "Is Fido brown?|~brown", "What is Fido?|~dog",
            "What does a dog have?|~tail", "Does a dog have a tail?|~tail", "Where did Fido go?", "Did Fido chase the cat?",
        ]),
        ("L2 known words, new shapes", [
            "The cat and the dog are black.|cat|is|black", "Fido chased the cat and the dog.|fido|was.chases|dog",
            "The black cat chased the small dog.", "Fido is a small brown dog.|fido|is|brown", "The dog in the yard is black.",
            "Fido is in the house in the yard.", "Fido and the cat are in the kitchen.|cat|located|kitchen",
            "Fido chases the cat and eats dinner.|fido|eats|dinner", "Is the cat in the kitchen?", "Is Fido not brown?",
            "Fido is not in the kitchen.", "The cat is not chasing Fido.", "Fido was in the yard.|fido|was.located|yard",
            "Fido was brown.|fido|was.is|brown", "Was Fido in the yard?", "Fido has a ball.|fido|has|ball", "Fido had a ball.",
            "The cats are black.|cat|is|black", "A dog is small and black.|dog|is|black",
            "Fido is a dog and the cat is an animal.|cat|is-a|animal", "If Fido is outside, Fido is brown.",
            "Fido eats dinner in the kitchen.", "Where does Fido eat dinner?", "Fido goes to the yard.", "Fido is going outside.",
            "Fido has gone outside.", "The dog is chasing a ball.|dog|chases.ongoing|ball", "Is the dog chasing the cat?",
            "What is chasing the cat?", "Fido should play fetch.",
        ]),
        ("L3 one unknown word, known shapes", [
            "The cat is hungry.|cat|is|hungry", "Fido chased the mouse.|fido|was.chases|mouse", "Rover is a dog.|rover|is-a|dog",
            "Fido is a puppy.|fido|is-a|puppy", "Fido has a collar.|fido|has|collar", "The cat is sleepy.|cat|is|sleepy",
            "Max chased the cat.|max|was.chases|cat", "Fido is a happy dog.|fido|is-a|dog", "Fido is in the garden.|fido|located|garden",
            "Dogs eat bones.|dog|eats|bone", "The cat eats fish.|cat|eats|fish", "A puppy is a dog.|puppy|is-a|dog",
            "Is Rover a dog?", "Where is the mouse?", "The dog is big.|dog|is|big", "Fido is wet.|fido|is|wet", "Spot is brown.|spot|is|brown",
            "The cat has whiskers.|cat|has|whisker", "Fido chased Rover.|fido|was.chases|rover", "The bird is in the yard.|bird|located|yard",
        ]),
        ("L4 unknown words, new shapes", [
            "Fido sleeps.", "The cat jumped on the table.", "Fido runs in the yard.", "The dog barked at the cat.", "Fido likes the cat.",
            "The cat sat on the mat.", "Fido is sleeping.", "The dog wagged its tail.", "Fido wants to play.", "The cat is faster than the dog.",
            "Fido and Rover play together.", "The big dog chased the little cat.", "Fido is very happy.", "Fido does not like baths.",
            "Can Fido swim?", "Why is Fido wet?", "Fido's ball is red.", "There is a cat in the house.", "Fido found a bone.",
            "The cat climbed the tree quickly.",
        ]),
        ("L5 early-reader English", [
            "I see a dog.", "The sun is hot.", "We go to school.", "My dog is brown.", "Look at the cat!", "The boy has a red ball.",
            "She likes to read books.", "They are playing in the park.", "The dog ran to the boy.", "It is a sunny day.", "Mom made a cake.",
            "The fish swims in the water.", "Can you see the bird?", "The cat is on the mat.", "He gave the dog a bone.",
            "The frog jumped into the pond.", "Where is my hat?", "The little girl is happy.", "Ten birds sat on a wire.", "Please close the door.",
        ]),
        // Known words, not grammatical or informal: what a listener understands anyway (SOFT_FAILURE.md).
        ("L6 not grammatical, known words", [
            "Fido in the yard.|fido|located|yard", "Fido is in yard.|fido|located|yard", "Cat black.|cat|is|black",
            "Dog chase cat.|dog|chases|cat", "Fido are green.|fido|is|green", "Fido chase the cat.|fido|chases|cat",
            "Fido is is green.|fido|is|green", "Fido is in the the yard.|fido|located|yard", "The cat is under table.|cat|located.under|table",
            "Fido, he is green.|fido|is|green", "Yes, Fido is green.|fido|is|green", "Fido is green, you know.|fido|is|green",
            "Fido went the yard.|fido|was.goes|yard", "Fido brown?|~brown", "Where Fido is?|~yard", "Fido is a dog is green.|fido|is|green",
        ]),
    ];

    [Fact]
    public void HowMuchEnglishIsRead()
    {
        if (Environment.GetEnvironmentVariable("INTERPRET_COVERAGE") != "1") return;
        var totals = new List<string>();
        int templates = 0;
        foreach (var (level, sentences) in Corpus)
        {
            var outcomes = new Dictionary<string, int>();
            int expected = 0, correct = 0;
            output.WriteLine($"## {level}");
            foreach (string line in sentences)
            {
                string[] parts = line.Split('|');
                string sentence = parts[0];
                var store = new UKS();
                store.CreateInitialStructure();
                var module = new ModuleInterpret { theUKS = store };
                module.Initialize();
                string report = module.Input(sentence, rememberUnknownWords: true);
                templates = store.Labeled("languagePattern")!.Descendants.Count(pattern => pattern.GetTargetOfFirstLinkOfType("hasWords") is not null);
                string answer = module.Answer.Replace('\n', ' ');
                string outcome =
                    answer.StartsWith("I don't understand. Can you say") ? "not read" :
                    answer.StartsWith("I don't understand.") ? "read, stated nothing" :
                    answer.StartsWith("OK") ? "stated" :
                    answer.StartsWith("I don't know") ? "asked, no answer" :
                    sentence.EndsWith('?') ? "answered" : "other";
                outcomes[outcome] = outcomes.GetValueOrDefault(outcome) + 1;
                string check = "";
                if (parts.Length == 4 || parts.Length == 2)
                {
                    expected++;
                    bool ok = parts.Length == 4
                        ? store.GetLink(store.Labeled(parts[1]), store.Labeled(parts[2]), store.Labeled(parts[3])) is not null
                        : answer.Contains(parts[1][1..], StringComparison.OrdinalIgnoreCase);
                    if (ok) correct++;
                    check = ok ? "  ✓" : $"  ✗ expected {string.Join("|", parts.Skip(1))}";
                }
                string winner = ReportLines(report, "Competing readings").FirstOrDefault()?.Split(' ')[0] ?? "";
                string said = string.Join(" ", ReportLines(report, "Executed relationships").Concat(ReportLines(report, "Query results")).Take(3));
                output.WriteLine($"- {sentence} → {answer} [{outcome}] {winner} {said}{check}");
            }
            string summary = $"{level}: {sentences.Length} sentences; " + string.Join(", ", outcomes.OrderByDescending(o => o.Value).Select(o => $"{o.Key} {o.Value}")) +
                (expected > 0 ? $"; correct {correct}/{expected} with expectations" : "");
            totals.Add(summary);
            output.WriteLine("");
        }
        output.WriteLine("## Summary");
        output.WriteLine($"{templates} templates and phrases (languagePattern with words)");
        foreach (string summary in totals) output.WriteLine(summary);
    }

    // The lines of a report section, up to the next blank line.
    private static IEnumerable<string> ReportLines(string report, string header) =>
        report.Split('\n').SkipWhile(line => !line.StartsWith(header)).Skip(1).TakeWhile(line => line.Trim().Length > 0);
}
