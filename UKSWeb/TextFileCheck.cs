// Checks an uploaded UKS text file before the (recursive) UKS text parser reads it.
// Linked into UKS.Tests (nullable off there), hence the directive.
#nullable enable
namespace UKSWeb;

public static class TextFileCheck
{
    public const int MaxBytes = 1024 * 1024;
    public const int MaxLineLength = 8192;
    public const int MaxDepth = 64;

    /// <summary>
    /// Rejects files that are empty, too large, have overlong lines, or nest brackets too deeply or
    /// unevenly. Brackets in quoted labels and in comments don't count. Like the UKS parser, a comment
    /// (<c>#</c> or <c>//</c>) starts only outside brackets and quotes, so <c>[x->is->C#4]</c> is a label.
    /// </summary>
    /// <returns>A message for the user, or null if the file may be parsed.</returns>
    public static string? Problem(string content)
    {
        if (string.IsNullOrWhiteSpace(content) || System.Text.Encoding.UTF8.GetByteCount(content) > MaxBytes)
            return "Choose a nonempty text file no larger than 1 MB.";
        int depth = 0; bool quoted = false, escaped = false;
        foreach (var line in content.Split('\n'))
        {
            if (line.Length > MaxLineLength) return "A text-file line is too long.";
            for (int index = 0; index < line.Length; index++)
            {
                char character = line[index];
                if (escaped) { escaped = false; continue; }
                if (quoted && character == '\\') { escaped = true; continue; }
                if (character == '"') { quoted = !quoted; continue; }
                if (quoted) continue;
                if (depth == 0 && (character == '#' ||
                    character == '/' && index + 1 < line.Length && line[index + 1] == '/')) break;
                if (character == '[' && ++depth > MaxDepth) return "The text file is nested too deeply.";
                if (character == ']' && --depth < 0) return "The text file has unmatched brackets.";
            }
        }
        if (quoted || depth != 0) return "The text file has unmatched quotes or brackets.";
        return null;
    }
}
