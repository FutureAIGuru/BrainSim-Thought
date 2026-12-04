// The three kinds of sequence in the sequence lab (words, colors, music), the values each accepts,
// and where each kind is stored in the UKS.
namespace UKSWeb;

public static class SequenceVocabulary
{
    public static readonly string[] Colors = { "red", "orange", "yellow", "green", "blue", "purple", "brown", "pink", "white" };
    public static readonly string[] Notes = { "C4", "C#4", "D4", "D#4", "E4", "F4", "F#4", "G4", "G#4", "A4", "A#4", "B4", "C5" };

    /// <summary>"word", "colors" or "music".</summary>
    public static bool IsKind(string? kind) => kind is "word" or "colors" or "music";

    /// <summary>A letter for a word, one of <see cref="Colors"/>, or one of <see cref="Notes"/>.</summary>
    public static bool IsValue(string kind, string value) =>
        kind == "word" ? value.Length == 1 && char.IsAsciiLetter(value[0])
        : kind == "colors" ? Colors.Contains(value)
        : Notes.Contains(value);

    /// <summary>
    /// The class whose children own the sequences. These are ordinary knowledge categories, not
    /// groups only the demo uses.
    /// </summary>
    public static string Category(string kind) => kind == "word" ? "word" : kind == "colors" ? "color-sequence" : "melody";

    /// <summary>The link type from an owner to the first element of its sequence.</summary>
    public static string LinkType(string kind) => kind == "word" ? "spelled" : kind == "colors" ? "ordered" : "notes";
}
