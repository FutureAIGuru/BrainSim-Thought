// Reading one cell of a sequence: its value, its delay and the next cell. A cell is any Thought with
// a VLU link (remembered SeqElements and the live input's plain Thoughts alike), so these follow the
// links rather than SeqElement's properties.
namespace UKSWeb;

public static class SequenceCell
{
    /// <summary>The cell's value link: its VLU, not counting metadata such as a delay. Null if it isn't a cell.</summary>
    public static Link? ValueLink(Thought cell) => cell.LinksTo.FirstOrDefault(link =>
        link.To is not null && ReferenceEquals(link.LinkType, cell.Store.Labeled("VLU")) && !link.To.HasProperty("isSequenceMetadata"));

    /// <summary>All of the cell's VLU links, metadata included.</summary>
    public static IEnumerable<Link> ValueLinks(Thought cell) => cell.LinksTo.Where(link =>
        link.To is not null && ReferenceEquals(link.LinkType, cell.Store.Labeled("VLU")));

    /// <summary>The cell's value, or null if it isn't a cell.</summary>
    public static Thought? Value(Thought cell) => ValueLink(cell)?.To;

    /// <summary>The cell's delay facet in quarter seconds (a VLU to a Thought under <c>duration</c>), 1 if it has none.</summary>
    public static int Delay(Thought cell) =>
        ValueLinks(cell).FirstOrDefault(link => link.To!.HasAncestor(cell.Store.Labeled("duration")))?.To?.Value is int units ? units : 1;

    /// <summary>The NXT link to the next cell, or null at the end.</summary>
    public static Link? NextLink(Thought cell) => cell.LinksTo.FirstOrDefault(link =>
        link.To is not null && ReferenceEquals(link.LinkType, cell.Store.Labeled("NXT")));

    /// <summary>The next cell, or null at the end.</summary>
    public static Thought? Next(Thought cell) => NextLink(cell)?.To;
}
