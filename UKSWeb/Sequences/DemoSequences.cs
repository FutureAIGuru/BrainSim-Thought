// Storing and reading the sequence lab's remembered sequences.
namespace UKSWeb;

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
        for (Thought? cell = first; cell is not null && seen.Add(cell) && cells.Count < 256;
            cell = cell.LinksTo.FirstOrDefault(link => link.LinkType == cell.Store.Labeled("NXT"))?.To)
            cells.Add(cell);
        return cells;
    }

    /// <summary>
    /// The browser's view of a stored sequence: owner, first cell, and each cell's value, delay
    /// (default 1) and next cell.
    /// </summary>
    public static object Describe(Thought owner, string kind)
    {
        var first = owner.LinksTo.First(link => link.LinkType == owner.Store.Labeled(SequenceVocabulary.LinkType(kind))).To!;
        return new { id = GraphSnapshot.Id(owner), label = owner.Label, startId = GraphSnapshot.Id(first), kind,
            cells = Cells(first).Select(cell => new {
                id = GraphSnapshot.Id(cell), label = cell.Label, value = cell.LinksTo.FirstOrDefault(link => link.LinkType == cell.Store.Labeled("VLU") && link.To?.HasProperty("isSequenceMetadata") != true)?.To?.Label,
                delay = cell.LinksTo.FirstOrDefault(link => link.LinkType == cell.Store.Labeled("VLU") && link.To?.HasAncestor(cell.Store.Labeled("duration")) == true)?.To?.Value is int units ? units : 1,
                nextId = cell.LinksTo.FirstOrDefault(link => link.LinkType == cell.Store.Labeled("NXT"))?.To?.Label
            }).ToArray() };
    }
}
