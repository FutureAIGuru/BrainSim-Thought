// Storing and reading the sequence lab's remembered sequences.
namespace UKSWeb;

/// <summary>A remembered sequence as the sequence lab shows it.</summary>
/// <param name="Id">The owner's ID: the Thought that names the sequence.</param>
/// <param name="StartId">The first cell's ID.</param>
/// <param name="Kind">word, colors or music.</param>
/// <param name="Cells">The cells in order (at most 256; a cycle stops at the repeat).</param>
public record SequenceDescription(string Id, string Label, string StartId, string Kind, SequenceCellInfo[] Cells);

/// <summary>One cell of a remembered sequence.</summary>
/// <param name="Value">The value's label (a character such as <c>c:A</c>, a color or a note).</param>
/// <param name="Delay">How long it lasts, in quarter seconds (1 if not given).</param>
/// <param name="NextId">The next cell's ID, or null at the end.</param>
public record SequenceCellInfo(string Id, string Label, string? Value, int Delay, string? NextId);

public static class DemoSequences
{
    /// <summary>
    /// Stores a sequence under a new owner Thought (a child of the kind's category). A word is a
    /// spelling of characters. Colors and music get their own elements, each with a delay facet (VLU
    /// to <c>delay:N</c> under <c>duration</c>), so they stay independent of the live input cells.
    /// </summary>
    /// <param name="delays">One per value, in quarter seconds; ignored for words.</param>
    /// <returns>The owner.</returns>
    public static Thought Store(UKS.UKS store, string kind, string label, string[] values, int[] delays)
    {
        var owner = store.GetOrAddThought(label, store.GetOrAddThought(SequenceVocabulary.Category(kind), "Abstract"))!;
        var type = store.GetOrAddThought(SequenceVocabulary.LinkType(kind), "LinkType")!;
        var thoughts = values.Select(value => kind == "word" ? store.GetOrAddCharacter(value[0])
            : store.GetOrAddThought(value, kind == "music" ? store.GetOrAddThought("note", "Abstract") : null)!).ToList();
        if (kind is "colors" or "music")
        {
            // Keep remembered examples independent of the disposable live-input cells.
            // AddSequenceAndLink may reuse an exact sequence, including the live input.
            var first = store.CreateFirstElement(owner.Label, thoughts[0]);
            var previous = first;
            foreach (var value in thoughts.Skip(1)) 
                previous = store.InsertAfter(previous, value);
            owner.AddLink(type, first);
            var duration = store.GetOrAddThought("duration", "Abstract")!;
            duration.AddLink(store.Labeled("hasProperty")!, store.GetOrAddThought("isSequenceMetadata", "Property"));
            var cell = first;
            for (int index = 0; cell is not null; index++, cell = cell.NXT)
            {
                int units = delays[index];
                var delay = store.GetOrAddThought("delay:" + units, duration)!; delay.Value = units;
                cell.AddLink(store.Labeled("VLU")!, delay);
            }
        }
        else store.AddSequenceAndLink(owner, type, thoughts, allowCompression: false);
        return owner;
    }

    /// <summary>The cells from <paramref name="first"/> along NXT, stopping at a repeat or after 256.</summary>
    public static List<Thought> Cells(Thought first)
    {
        var cells = new List<Thought>(); var seen = new HashSet<Thought>(ReferenceEqualityComparer.Instance);
        for (Thought? cell = first; cell is not null && seen.Add(cell) && cells.Count < 256; cell = SequenceCell.Next(cell))
            cells.Add(cell);
        return cells;
    }

    /// <summary>The first cell of a remembered sequence of <paramref name="kind"/>, or null if <paramref name="owner"/> has none.</summary>
    public static Thought? FirstCell(Thought owner, string kind) =>
        owner.LinksTo.FirstOrDefault(link => link.LinkType == owner.Store.Labeled(SequenceVocabulary.LinkType(kind)))?.To;

    /// <summary>The cells' values (labels), for comparing a stored sequence with a request.</summary>
    public static IEnumerable<string?> Values(IEnumerable<Thought> cells) => cells.Select(cell => SequenceCell.Value(cell)?.Label);

    /// <summary>
    /// The browser's view of a stored sequence: owner, first cell, and each cell's value, delay
    /// (default 1) and next cell.
    /// </summary>
    public static SequenceDescription Describe(Thought owner, string kind)
    {
        var first = FirstCell(owner, kind)!;
        return new SequenceDescription(GraphSnapshot.Id(owner), owner.Label, GraphSnapshot.Id(first), kind,
            Cells(first).Select(cell => new SequenceCellInfo(GraphSnapshot.Id(cell), cell.Label, SequenceCell.Value(cell)?.Label,
                SequenceCell.Delay(cell), SequenceCell.Next(cell)?.Label)).ToArray());
    }
}
