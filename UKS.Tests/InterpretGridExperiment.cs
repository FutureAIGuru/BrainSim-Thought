using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// Experiment E: the grammar grid. Plain sentences made from known words by crossing subject kinds,
/// predicate kinds and forms (statement, negation, past, progressive, modal, quantifier, questions on
/// each role), so a hole shows as a cell rather than as a sentence someone happened to try. Each cell
/// is read by a fresh interpreter: setup, the check question asked first (a control: already answered
/// means the cell tests nothing), the statement, then the check question again.
/// Runs only with INTERPRET_GRID=1 (optional INTERPRET_GRID_SUBJECTS, INTERPRET_GRID_PREDICATES: semicolon
/// lists of names); dotnet test --filter InterpretGridExperiment --logger "console;verbosity=detailed".
/// Cell marks: ✓ answered as expected, S statement not read, s statement read but not stated,
/// Q question not read, ✗ wrong answer, k already answered before the statement, - not applicable.
/// </summary>
public class InterpretGridExperiment
{
    private readonly ITestOutputHelper output;
    public InterpretGridExperiment(ITestOutputHelper output) => this.output = output;

    // Name, as it starts a sentence, as it stands inside a question, plural, setup sentence, answer word.
    private record Subject(string Name, string Initial, string Inside, bool Plural, string Setup, string AnswerWord);

    // Statement and question: "singular||plural" (one text if the same); {S} the subject starting a
    // sentence, {s} inside one. Expect: yes, no, ~word (answer contains it), ~subject.
    private record Form(string Name, string Statement, string Question, string Expect, bool PluralOnly = false);

    private static readonly Subject[] Subjects =
    [
        new("Fido", "Fido", "Fido", false, "", "fido"),
        new("the N", "The dog", "the dog", false, "", "dog"),
        new("a N", "A dog", "a dog", false, "", "dog"),
        new("Ns", "Dogs", "dogs", true, "", "dog"),
        new("he", "He", "he", false, "Fido is a dog.", "fido"),
        new("they", "They", "they", true, "Fido and Rover are dogs.", "fido"),
        new("A and B", "Fido and Rover", "Fido and Rover", true, "", "fido"),
        new("A, B and C", "Fido, Rover and Spot", "Fido, Rover and Spot", true, "", "fido"),
        new("A, B, and C", "Fido, Rover, and Spot", "Fido, Rover, and Spot", true, "", "fido"),
        new("the black N", "The black dog", "the black dog", false, "", "dog"),
        new("the N in the yard", "The dog in the yard", "the dog in the yard", false, "", "dog"),
        new("the N without a tail", "The dog without a tail", "the dog without a tail", false, "", "dog"),
        new("the N that isn't Fido", "The dog that isn't Fido", "the dog that isn't Fido", false, "Rover is a dog.", "rover"),
        new("the N that chased the cat", "The dog that chased the cat", "the dog that chased the cat", false, "", "dog"),
    ];

    private static readonly (string Predicate, Form[] Forms)[] Predicates =
    [
        ("adjective", [
            new("statement", "{S} is green.||{S} are green.", "Is {s} green?||Are {s} green?", "yes"),
            new("what color", "{S} is green.||{S} are green.", "What color is {s}?||What color are {s}?", "~green"),
            new("negated", "{S} is not green.||{S} are not green.", "Is {s} green?||Are {s} green?", "no"),
            new("past", "{S} was green.||{S} were green.", "Was {s} green?||Were {s} green?", "yes"),
            new("modal", "{S} should be green.", "Should {s} be green?", "yes"),
            new("all", "{S} are all green.", "Are {s} green?", "yes", PluralOnly: true),
            new("both", "{S} are both green.", "Are {s} green?", "yes", PluralOnly: true),
        ]),
        ("class", [
            new("statement", "{S} is a cat.||{S} are cats.", "Is {s} a cat?||Are {s} cats?", "yes"),
            new("what is", "{S} is a cat.||{S} are cats.", "What is {s}?||What are {s}?", "~cat"),
            new("negated", "{S} is not a cat.||{S} are not cats.", "Is {s} a cat?||Are {s} cats?", "no"),
            new("all", "{S} are all cats.", "Are {s} cats?", "yes", PluralOnly: true),
            new("both", "{S} are both cats.", "Are {s} cats?", "yes", PluralOnly: true),
        ]),
        ("place", [
            new("statement", "{S} is in the yard.||{S} are in the yard.", "Is {s} in the yard?||Are {s} in the yard?", "yes"),
            new("where", "{S} is in the yard.||{S} are in the yard.", "Where is {s}?||Where are {s}?", "~yard"),
            new("who", "{S} is in the yard.||{S} are in the yard.", "Who is in the yard?", "~subject"),
            new("negated", "{S} is not in the yard.||{S} are not in the yard.", "Is {s} in the yard?||Are {s} in the yard?", "no"),
            new("past", "{S} was in the yard.||{S} were in the yard.", "Was {s} in the yard?||Were {s} in the yard?", "yes"),
            new("where past", "{S} was in the yard.||{S} were in the yard.", "Where was {s}?||Where were {s}?", "~yard"),
            new("modal", "{S} should be in the yard.", "Should {s} be in the yard?", "yes"),
            new("all", "{S} are all in the yard.", "Are {s} in the yard?", "yes", PluralOnly: true),
        ]),
        ("intransitive", [
            new("statement", "{S} barks.||{S} bark.", "Does {s} bark?||Do {s} bark?", "yes"),
            new("what do", "{S} barks.||{S} bark.", "What does {s} do?||What do {s} do?", "~bark"),
            new("who", "{S} barks.||{S} bark.", "Who barks?", "~subject"),
            new("negated", "{S} does not bark.||{S} do not bark.", "Does {s} bark?||Do {s} bark?", "no"),
            new("past", "{S} barked.", "Did {s} bark?", "yes"),
            new("progressive", "{S} is barking.||{S} are barking.", "Is {s} barking?||Are {s} barking?", "yes"),
            new("modal", "{S} can bark.", "Can {s} bark?", "yes"),
            new("all", "{S} all bark.", "Do {s} bark?", "yes", PluralOnly: true),
            new("can all", "{S} can all bark.", "Can {s} bark?", "yes", PluralOnly: true),
        ]),
        ("transitive", [
            new("statement", "{S} chases the cat.||{S} chase the cat.", "Does {s} chase the cat?||Do {s} chase the cat?", "yes"),
            new("what", "{S} chases the cat.||{S} chase the cat.", "What does {s} chase?||What do {s} chase?", "~cat"),
            new("who", "{S} chases the cat.||{S} chase the cat.", "Who chases the cat?", "~subject"),
            new("negated", "{S} does not chase the cat.||{S} do not chase the cat.", "Does {s} chase the cat?||Do {s} chase the cat?", "no"),
            new("past", "{S} chased the cat.", "Did {s} chase the cat?", "yes"),
            new("what past", "{S} chased the cat.", "What did {s} chase?", "~cat"),
            new("progressive", "{S} is chasing the cat.||{S} are chasing the cat.", "Is {s} chasing the cat?||Are {s} chasing the cat?", "yes"),
            new("modal", "{S} can chase the cat.", "Can {s} chase the cat?", "yes"),
            new("all", "{S} all chase the cat.", "Do {s} chase the cat?", "yes", PluralOnly: true),
        ]),
        ("recipient", [
            new("statement", "{S} hands the ball to the cat.||{S} hand the ball to the cat.", "Does {s} hand the ball to the cat?||Do {s} hand the ball to the cat?", "yes"),
            new("what", "{S} hands the ball to the cat.||{S} hand the ball to the cat.", "What does {s} hand to the cat?||What do {s} hand to the cat?", "~ball"),
            new("to whom", "{S} hands the ball to the cat.||{S} hand the ball to the cat.", "Who does {s} hand the ball to?||Who do {s} hand the ball to?", "~cat"),
            new("ditransitive", "{S} hands the cat the ball.||{S} hand the cat the ball.", "Does {s} hand the ball to the cat?||Do {s} hand the ball to the cat?", "yes"),
            new("negated", "{S} does not hand the ball to the cat.||{S} do not hand the ball to the cat.", "Does {s} hand the ball to the cat?||Do {s} hand the ball to the cat?", "no"),
            new("past", "{S} handed the ball to the cat.", "Did {s} hand the ball to the cat?", "yes"),
        ]),
        ("motion", [
            new("statement", "{S} goes to the yard.||{S} go to the yard.", "Does {s} go to the yard?||Do {s} go to the yard?", "yes"),
            new("where", "{S} goes to the yard.||{S} go to the yard.", "Where does {s} go?||Where do {s} go?", "~yard"),
            new("negated", "{S} does not go to the yard.||{S} do not go to the yard.", "Does {s} go to the yard?||Do {s} go to the yard?", "no"),
            new("past", "{S} went to the yard.", "Did {s} go to the yard?", "yes"),
            new("where past", "{S} went to the yard.", "Where did {s} go?", "~yard"),
            new("progressive", "{S} is going to the yard.||{S} are going to the yard.", "Is {s} going to the yard?||Are {s} going to the yard?", "yes"),
            new("modal", "{S} can go to the yard.", "Can {s} go to the yard?", "yes"),
        ]),
        ("possession", [
            new("statement", "{S} has a ball.||{S} have a ball.", "Does {s} have a ball?||Do {s} have a ball?", "yes"),
            new("what", "{S} has a ball.||{S} have a ball.", "What does {s} have?||What do {s} have?", "~ball"),
            new("negated", "{S} does not have a ball.||{S} do not have a ball.", "Does {s} have a ball?||Do {s} have a ball?", "no"),
            new("past", "{S} had a ball.", "Did {s} have a ball?", "yes"),
            new("all", "{S} all have a ball.", "Do {s} have a ball?", "yes", PluralOnly: true),
        ]),
        ("time and place", [
            new("going, this afternoon", "{S} is going to the yard this afternoon.||{S} are going to the yard this afternoon.", "Where is {s} going?||Where are {s} going?", "~yard"),
            new("this afternoon first", "This afternoon, {s} will go to the yard.", "Where will {s} go?", "~yard"),
            new("place is where", "The yard is where {s} is going this afternoon.||The yard is where {s} are going this afternoon.", "Where is {s} going?||Where are {s} going?", "~yard"),
            new("going, tomorrow", "{S} is going to the yard tomorrow.||{S} are going to the yard tomorrow.", "Where is {s} going?||Where are {s} going?", "~yard"),
            new("tomorrow first", "Tomorrow, {s} will go to the yard.", "Where will {s} go?", "~yard"),
            new("place is where, tomorrow", "The yard is where {s} is going tomorrow.||The yard is where {s} are going tomorrow.", "Where is {s} going?||Where are {s} going?", "~yard"),
            new("object place time", "{S} chased the cat in the yard yesterday.", "Did {s} chase the cat?", "yes"),
            new("time first", "Yesterday, {s} chased the cat in the yard.", "Did {s} chase the cat?", "yes"),
            new("place first", "In the yard, {s} chased the cat.", "Did {s} chase the cat?", "yes"),
            new("object time place", "{S} chased the cat yesterday in the yard.", "Did {s} chase the cat?", "yes"),
            new("where, with time", "{S} chased the cat in the yard yesterday.", "Where did {s} chase the cat?", "~yard"),
            new("when", "{S} was in the yard yesterday.||{S} were in the yard yesterday.", "When was {s} in the yard?||When were {s} in the yard?", "~yesterday"),
        ]),
    ];

    // Sentences tried as written: setup, statement, question, expectation.
    private static readonly (string Setup, string Statement, string Question, string Expect)[] Examples =
    [
        ("", "I'm going to the park this afternoon.", "Where am I going?", "~park"),
        ("", "This afternoon, I'll go to the park.", "Where will I go?", "~park"),
        ("", "The park is where I'm going this afternoon.", "Where am I going?", "~park"),
        ("", "I am going to the park this afternoon.", "Where am I going?", "~park"),
        ("", "This afternoon, I will go to the park.", "Where will I go?", "~park"),
        ("", "The park is where I am going this afternoon.", "Where am I going?", "~park"),
        ("", "Suzie, Karen, and Mary are girls.", "Is Karen a girl?", "yes"),
        ("", "Suzie, Karen, and Mary are all girls.", "Is Mary a girl?", "yes"),
        ("", "Spot and Kenny are both dogs.", "Is Kenny a dog?", "yes"),
    ];

    [Fact]
    public void GrammarGrid()
    {
        if (Environment.GetEnvironmentVariable("INTERPRET_GRID") != "1") return;
        var subjects = Selected(Subjects, s => s.Name, "INTERPRET_GRID_SUBJECTS");
        var predicates = Selected(Predicates, p => p.Predicate, "INTERPRET_GRID_PREDICATES");
        var failures = new List<string>();
        var totals = new Dictionary<char, int>();
        var clock = Stopwatch.StartNew();
        int cells = 0;
        string? progress = Environment.GetEnvironmentVariable("INTERPRET_GRID_OUT");
        if (Environment.GetEnvironmentVariable("INTERPRET_GRID_EXAMPLES") == "1")
        {
            foreach (var example in Examples)
            {
                var cellClock = Stopwatch.StartNew();
                char mark = Run(example.Setup, example.Statement, example.Question, example.Expect, "", out string detail);
                if (progress is not null)
                    System.IO.File.AppendAllText(progress, $"examples\t{example.Statement}\t-\t{mark}\t{cellClock.Elapsed.TotalSeconds:F1}\t{detail}\n");
            }
        }
        output.WriteLine("| predicate | form | " + string.Join(" | ", subjects.Select(s => s.Name)) + " |");
        output.WriteLine("|---|---|" + string.Concat(subjects.Select(_ => "---|")));
        foreach (var (predicate, forms) in predicates)
        {
            foreach (Form form in forms)
            {
                var marks = new List<char>();
                foreach (Subject subject in subjects)
                {
                    var cellClock = Stopwatch.StartNew();
                    char mark = Cell(subject, form, out string detail);
                    if (progress is not null && mark != '-')
                        System.IO.File.AppendAllText(progress, $"{predicate}\t{form.Name}\t{subject.Name}\t{mark}\t{cellClock.Elapsed.TotalSeconds:F1}\t{detail}\n");
                    if (mark != '-') cells++;
                    marks.Add(mark);
                    totals[mark] = totals.GetValueOrDefault(mark) + 1;
                    if (mark is not ('✓' or '-' or 'k')) failures.Add($"{mark} {predicate}/{form.Name}/{subject.Name}: {detail}");
                }
                output.WriteLine($"| {predicate} | {form.Name} | " + string.Join(" | ", marks) + " |");
            }
        }
        output.WriteLine("");
        output.WriteLine($"{cells} cells in {clock.Elapsed.TotalSeconds:F0} s; " +
            string.Join(", ", totals.OrderByDescending(t => t.Value).Select(t => $"{t.Key} {t.Value}")));
        output.WriteLine("");
        output.WriteLine("## Failures");
        foreach (string failure in failures) output.WriteLine(failure);
    }

    private static List<T> Selected<T>(IEnumerable<T> all, Func<T, string> name, string variable)
    {
        string? filter = Environment.GetEnvironmentVariable(variable);
        if (string.IsNullOrEmpty(filter)) return all.ToList();
        var names = filter.Split(';').Select(n => n.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var chosen = new List<T>();
        foreach (T item in all)
            if (names.Contains(name(item))) chosen.Add(item);
        return chosen;
    }

    private static char Cell(Subject subject, Form form, out string detail)
    {
        detail = "";
        if (form.PluralOnly && !subject.Plural) return '-';
        return Run(subject.Setup, Filled(form.Statement, subject), Filled(form.Question, subject), form.Expect, subject.AnswerWord, out detail);
    }

    private static char Run(string setup, string statement, string question, string expect, string answerWord, out string detail)
    {
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        if (setup != "") module.NewInput(setup, rememberUnknownWords: true);
        module.NewInput(question, rememberUnknownWords: true);
        if (Expected(module.Answer, expect, answerWord)) { detail = $"{question} → {Flat(module.Answer)}"; return 'k'; }
        module.NewInput(statement, rememberUnknownWords: true);
        string told = Flat(module.Answer);
        if (told.StartsWith("I don't understand. Can you say")) { detail = $"{statement} → {told}"; return 'S'; }
        if (!told.StartsWith("OK") && !told.StartsWith("I already know")) { detail = $"{statement} → {told}"; return 's'; }
        module.NewInput(question, rememberUnknownWords: true);
        string answer = Flat(module.Answer);
        detail = $"{statement} → {told} / {question} → {answer}";
        if (answer.StartsWith("I don't understand")) return 'Q';
        return Expected(answer, expect, answerWord) ? '✓' : '✗';
    }

    private static string Filled(string text, Subject subject)
    {
        string[] alternatives = text.Split("||");
        string chosen = subject.Plural && alternatives.Length > 1 ? alternatives[1] : alternatives[0];
        return chosen.Replace("{S}", subject.Initial).Replace("{s}", subject.Inside);
    }

    private static bool Expected(string answer, string expect, string answerWord)
    {
        // A relationship is no sentence, and neither is knowing something there are no words for.
        if (answer.Contains('→') || answer.Contains("can't put it into words")) return false;
        if (answer.Contains(" gone a ") || answer.Contains(" gone the ")) return false;
        if (expect == "yes") return !answer.StartsWith("No") && !answer.StartsWith("I ");
        if (expect == "no") return answer.StartsWith("No");
        string word = expect == "~subject" ? answerWord : expect[1..];
        return !answer.StartsWith("I don't") && answer.Contains(word, StringComparison.OrdinalIgnoreCase);
    }

    private static string Flat(string text) => text.Replace('\n', ' ').Trim();
}
