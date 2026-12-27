using System.Diagnostics;
using System.Text;
using BrainSimulator.Modules;
using Xunit;
using Xunit.Abstractions;

namespace UKS.Tests;

/// <summary>
/// The language tests: the files in UKS.Tests/Sentences list inputs and the outputs wanted (format: Sentences/README.md).
/// A conversation is a run of lines with no blank line between; each starts with a new UKS, so they run at the same time
/// and a failure in one can't cause another. One test per file; its message lists every line that is wrong.
/// </summary>
public class SentenceTests
{
    private readonly ITestOutputHelper output;
    public SentenceTests(ITestOutputHelper output) => this.output = output;

    private record Line(int Number, string Input, string Wanted, string? Today);
    private record Conversation(List<Line> Lines);

    private static string Folder => Path.Combine(AppContext.BaseDirectory, "Sentences");

    public static IEnumerable<object[]> Files() =>
        Directory.GetFiles(Folder, "*.txt").Order().Select(path => new object[] { Path.GetFileNameWithoutExtension(path) });

    [Theory]
    [MemberData(nameof(Files))]
    public void Sentences(string file)
    {
        List<Conversation> conversations = Parse(File.ReadAllLines(Path.Combine(Folder, file + ".txt")));
        var clock = Stopwatch.StartNew();
        var problems = new List<string>[conversations.Count];
        var gaps = new List<string>[conversations.Count];
        var options = new ParallelOptions { MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount * 3 / 4) };
        Parallel.For(0, conversations.Count, options, i => (problems[i], gaps[i]) = Run(conversations[i]));

        List<string> wrong = problems.SelectMany(found => found).ToList();
        List<string> known = gaps.SelectMany(found => found).ToList();
        int lines = conversations.Sum(conversation => conversation.Lines.Count);
        output.WriteLine($"{lines} inputs in {conversations.Count} conversations, {clock.Elapsed.TotalSeconds:F1} s; " +
            $"{wrong.Count} wrong, {known.Count} known gaps");
        foreach (string gap in known) output.WriteLine(gap);
        Assert.True(wrong.Count == 0, $"{wrong.Count} of {lines} wrong in {file}.txt\n" + string.Join("\n", wrong));
    }

    private static List<Conversation> Parse(string[] text)
    {
        var conversations = new List<Conversation>();
        List<Line>? current = null;
        for (int i = 0; i < text.Length; i++)
        {
            string line = text[i].Trim();
            if (line.StartsWith('#')) continue;
            if (line.Length == 0)
            {
                current = null;
                continue;
            }
            if (current is null) conversations.Add(new Conversation(current = []));
            string? today = null;
            int at = line.IndexOf("(today:", StringComparison.Ordinal);
            if (at >= 0)
            {
                today = line[(at + "(today:".Length)..].Trim()[..^1].Trim();
                line = line[..at].Trim();
            }
            int arrow = line.IndexOf("=>", StringComparison.Ordinal);
            string input = arrow < 0 ? line : line[..arrow].Trim();
            string wanted = arrow < 0 ? "OK." : line[(arrow + 2)..].Trim();
            current.Add(new Line(i + 1, input, wanted, today));
        }
        return conversations;
    }

    private static (List<string> Wrong, List<string> Gaps) Run(Conversation conversation)
    {
        var wrong = new List<string>();
        var gaps = new List<string>();
        var store = new UKS();
        store.CreateInitialStructure();
        var module = new ModuleInterpret { theUKS = store };
        module.Initialize();
        foreach (Line line in conversation.Lines)
        {
            string got;
            bool isRight;
            try
            {
                Say(module, line.Input);
                (isRight, got) = Check(store, module.Answer, line.Wanted);
            }
            catch (Exception e)
            {
                (isRight, got) = (false, $"{e.GetType().Name}: {e.Message}");
            }
            string report = $"  line {line.Number}: {line.Input}\n      wanted: {line.Wanted}\n      got:    {got}";
            if (line.Today is null)
            {
                if (!isRight) wrong.Add(report);
            }
            else if (isRight) gaps.Add($"  line {line.Number} is right now: remove its (today: ...)   {line.Input}");
            else if (Check(store, module.Answer, line.Today).IsRight) gaps.Add(report);
            else wrong.Add(report + $"\n      today:  {line.Today}");
        }
        return (wrong, gaps);
    }

    // As in the dialog: "+ " is typed in the Added box, "undo" is the button, all else is new input. "say in ES" sets the
    // language answers are said in (EN, FR, ES; same: the input's).
    private static void Say(ModuleInterpret module, string input)
    {
        if (input == "undo") module.UndoLastInput();
        else if (input.StartsWith("say in ")) module.OutputLanguage = input[7..] switch { "same" => null, "EN" => "", var suffix => suffix };
        else if (input.StartsWith('+')) module.Add(input[1..].Trim(), rememberUnknownWords: true);
        else module.NewInput(input, rememberUnknownWords: true);
    }

    // What is said of a sentence taken as told, whatever it stored.
    private static readonly string[] Accepted = ["OK.", "Thanks", "D'accord.", "De acuerdo."];

    // What is wanted is the answer ("..." at its end: how it starts), or relationships that must be stored, or with
    // "not" before one must not be, by a sentence taken as told.
    private static (bool IsRight, string Got) Check(UKS store, string answer, string wanted)
    {
        string said = answer.Trim().Replace("\r", "").Replace("\n", " / ");
        if (!wanted.StartsWith('[') && !wanted.StartsWith("not ["))
            return (wanted.EndsWith("...") ? said.StartsWith(wanted[..^3]) : said == wanted, said);
        var problems = new List<string>();
        if (!Accepted.Any(said.StartsWith)) problems.Add("not taken as told");
        foreach (var (relationship, isWanted) in Relationships(wanted))
            if (IsStored(store, relationship) != isWanted) problems.Add($"{relationship} {(isWanted ? "not stored" : "stored")}");
        return (problems.Count == 0, problems.Count == 0 ? said : $"{said}  ({string.Join(", ", problems)})");
    }

    private static List<(string Text, bool IsWanted)> Relationships(string text)
    {
        var found = new List<(string, bool)>();
        bool isWanted = true;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == 'n') isWanted = false;
            if (text[i] != '[') continue;
            int end = EndOfRelationship(text, i);
            found.Add((text[i..(end + 1)], isWanted));
            isWanted = true;
            i = end;
        }
        return found;
    }

    private static int EndOfRelationship(string text, int start)
    {
        int depth = 0;
        for (int i = start; i < text.Length; i++)
        {
            if (text[i] == '[') depth++;
            if (text[i] == ']' && --depth == 0) return i;
        }
        throw new FormatException($"No closing bracket: {text}");
    }

    private static bool IsStored(UKS store, string relationship) => Find(store, relationship).Count > 0;

    // The links that read so: [from->type->to], [from->type], either end a relationship itself.
    private static List<Thought> Find(UKS store, string part)
    {
        if (!part.StartsWith('[')) return store.Labeled(part) is Thought thought ? [thought] : [];
        List<string> parts = Parts(part[1..^1]);
        var found = new List<Thought>();
        foreach (Thought from in Find(store, parts[0]))
            foreach (Link link in from.LinksTo)
                if (IsLabeled(link.LinkType, parts[1]) && (parts.Count < 3 ? link.To is null : Reads(link.To, parts[2]))) found.Add(link);
        return found;
    }

    private static bool Reads(Thought? thought, string text)
    {
        if (!text.StartsWith('[')) return thought is not null and not Link && IsLabeled(thought, text);
        if (thought is not Link link) return false;
        List<string> parts = Parts(text[1..^1]);
        return Reads(link.From, parts[0]) && IsLabeled(link.LinkType, parts[1]) && (parts.Count < 3 ? link.To is null : Reads(link.To, parts[2]));
    }

    private static bool IsLabeled(Thought? thought, string label) => string.Equals(thought?.Label, label, StringComparison.OrdinalIgnoreCase);

    // The parts between the arrows that are in no inner relationship.
    private static List<string> Parts(string text)
    {
        var parts = new List<string>();
        var part = new StringBuilder();
        int depth = 0;
        for (int i = 0; i < text.Length; i++)
        {
            if (text[i] == '[') depth++;
            if (text[i] == ']') depth--;
            if (depth == 0 && text[i] == '-' && i + 1 < text.Length && text[i + 1] == '>')
            {
                parts.Add(part.ToString().Trim());
                part.Clear();
                i++;
            }
            else part.Append(text[i]);
        }
        parts.Add(part.ToString().Trim());
        return parts;
    }
}
