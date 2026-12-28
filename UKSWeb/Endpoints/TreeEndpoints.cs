// The UKS tree (uks-tree.js), one level at a time, as the desktop UKS dialog (ModuleUKSDlg) builds it.
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using UKS.Helpers;

namespace UKSWeb;

/// <summary>A row of the tree.</summary>
/// <param name="Id">The Thought's ID (its label): pass it as <c>id</c> to read the row's own level.</param>
/// <param name="Kind"><c>thought</c>, <c>child</c> (an is-a child), <c>link</c>, <c>reverse</c> (a link to the Thought), or <c>element</c> (a sequence's value).</param>
/// <param name="Text">What the row shows: a label, or a link in bracket notation (a sequence as <c>^a b c</c>).</param>
/// <param name="Weight">The Thought's weight (for a link, the link's).</param>
/// <param name="Expandable">The row has a level of its own.</param>
/// <param name="Children">Details only: the number of is-a children.</param>
/// <param name="Links">Details only: the number of links from it.</param>
/// <param name="Refs">Details only: the number of links to it.</param>
/// <param name="IsPlastic">The Thought is still being learned: its weight can change. Absent if it isn't.</param>
/// <param name="Image">The label of its picture (<c>hasImage</c>); for a link, its target's. Absent if there is none.</param>
public record TreeRow(string Id, string Kind, string Text, float Weight, bool Expandable,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Children = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Links = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Refs = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)] bool IsPlastic = false,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Image = null);

/// <summary>A Thought and the rows under it.</summary>
/// <param name="Thought">The Thought itself, as a row.</param>
/// <param name="Rows">Its links, then (for a link to a sequence) the sequence's values, then links to it (reverse), then its is-a children.</param>
/// <param name="Truncated">More rows exist than <c>limit</c> allowed.</param>
/// <param name="Levels">With <c>depth</c> over 1: the levels below, by the ID of the row each belongs to. Otherwise absent.</param>
public record TreeLevel(TreeRow Thought, TreeRow[] Rows, bool Truncated,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] Dictionary<string, TreeLevel>? Levels = null);

public static class TreeEndpoints
{
    /// <summary>
    /// One level of the UKS tree: what is under a Thought. As in the desktop UKS dialog, is-a links show
    /// only with <paramref name="details"/> (children show as rows of their own), and conditional links
    /// (types that are possibilities or conditions, evidence) only with <paramref name="conditionals"/>.
    /// </summary>
    /// <param name="id">The Thought's label, or a link's ID. Default <c>Thought</c>.</param>
    /// <param name="details">Show is-a links, and each row's counts.</param>
    /// <param name="reverse">Also list the links that point at the Thought.</param>
    /// <param name="conditionals">Show conditional links.</param>
    /// <param name="children">List is-a children (default true).</param>
    /// <param name="linkTypes">Show only links of these types (comma-separated, exact labels): one facet of the Thought.</param>
    /// <param name="limit">The most rows (default 500, at most 2000).</param>
    /// <param name="depth">Also read the levels under the rows, down to this many levels (default 1: only this one; at most 4).</param>
    [ProducesResponseType<TreeLevel>(StatusCodes.Status200OK)]
    [ProducesResponseType<ApiError>(404)]
    internal static IResult GetLevel(string? id, bool? details, bool? reverse, bool? conditionals, bool? children,
        string? linkTypes, int? limit, int? depth, Sandbox sandbox)
    {
        var uks = sandbox.Store;
        var options = new Options(details == true, reverse == true, conditionals == true, children != false,
            string.IsNullOrWhiteSpace(linkTypes) ? null
                : linkTypes.Split(',', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries).ToHashSet(StringComparer.OrdinalIgnoreCase));
        int most = Math.Clamp(limit ?? 500, 1, 2000);
        lock (sandbox.Sync)
        {
            var label = string.IsNullOrWhiteSpace(id) ? "Thought" : id.Trim();
            if (uks.Labeled(label) is not Thought thought)
                return Results.NotFound(new ApiError($"No Thought named '{label}' was found."));

            var top = ReadLevel(uks, thought, options, most);
            int below = Math.Clamp(depth ?? 1, 1, 4) - 1;
            if (below == 0) return Results.Ok(top);

            // The levels below, each Thought's once, as long as there is room.
            var levels = new Dictionary<string, TreeLevel>();
            int read = top.Rows.Length;
            var rows = top.Rows;
            for (; below > 0 && rows.Length > 0; below--)
            {
                var next = new List<TreeRow>();
                foreach (var row in rows)
                {
                    if (!row.Expandable || row.Id == thought.Label || levels.ContainsKey(row.Id) || read >= most) continue;
                    if (uks.Labeled(row.Id) is not Thought under) continue;
                    var level = ReadLevel(uks, under, options, most);
                    levels[row.Id] = level;
                    read += level.Rows.Length;
                    next.AddRange(level.Rows);
                }
                rows = next.ToArray();
            }
            return Results.Ok(top with { Levels = levels });
        }
    }

    // One Thought's rows. Call under the sandbox's lock.
    private static TreeLevel ReadLevel(UKS.UKS uks, Thought thought, Options options, int most)
    {
        var rows = new List<TreeRow>();
        foreach (var link in Shown(thought.LinksTo.Where(link => link.From == thought), options)
                     .OrderBy(link => link.LinkType?.Label, StringComparer.OrdinalIgnoreCase)
                     .ThenBy(link => Text(uks, link.To), Natural))
            rows.Add(Row(uks, link, "link", options));
        if (thought is Link relationship && uks.IsSequenceElement(relationship.To))
            foreach (var value in uks.FlattenSequence(relationship.To))
                rows.Add(Row(uks, value, "element", options));
        if (options.Reverse)
            foreach (var link in Shown(thought.LinksFrom.Where(link => link.To == thought), options)
                         .OrderBy(link => link.LinkType?.Label, StringComparer.OrdinalIgnoreCase)
                         .ThenBy(link => Text(uks, link.From), Natural))
                rows.Add(Row(uks, link, "reverse", options));
        if (options.Children)
        {
            var kids = thought.Children.Distinct().OrderBy(child => Text(uks, child), Natural).AsEnumerable();
            if (options.Details) kids = kids.OrderByDescending(child => child.Weight);
            foreach (var child in kids) rows.Add(Row(uks, child, "child", options));
        }
        return new TreeLevel(Row(uks, thought, "thought", options), rows.Take(most).ToArray(), rows.Count > most);
    }

    private sealed record Options(bool Details, bool Reverse, bool Conditionals, bool Children, HashSet<string>? LinkTypes);

    // The links a level shows: is-a only with details (children are rows of their own), conditional
    // links only on request, and with linkTypes only those types.
    private static IEnumerable<Link> Shown(IEnumerable<Link> links, Options options) => links.Where(link =>
        link.LinkType is not null &&
        (options.LinkTypes is null ? options.Details || link.LinkType.Label != "is-a" : options.LinkTypes.Contains(link.LinkType.Label)) &&
        (options.Conditionals || !IsConditional(link)));

    private static bool IsConditional(Link link) =>
        link.LinkType?.Label == "evidence" ||
        !link.IsHeldPossible() &&  // what someone thinks is shown
        (link.LinkType?.HasProperty("isPossible") == true || link.LinkType?.HasProperty("isConditional") == true ||
        link.LinksTo.Any(condition => condition.LinkType?.HasProperty("isConditional") == true));

    private static TreeRow Row(UKS.UKS uks, Thought thought, string kind, Options options)
    {
        bool expandable = Shown(thought.LinksTo.Where(link => link.From == thought), options).Any() ||
            options.Children && thought.Children.Count > 0 ||
            options.Reverse && thought.LinksFrom.Any(link => link.To == thought) ||
            thought is Link link && uks.IsSequenceElement(link.To);
        return new TreeRow(thought.Label, kind, Text(uks, thought), thought.Weight, expandable,
            options.Details ? thought.Children.Count : null,
            options.Details ? thought.LinksTo.Count : null,
            options.Details ? thought.LinksFrom.Count : null,
            thought.IsPlastic, ImageOf(thought is Link pictured ? pictured.To : thought));
    }

    // The label of a Thought's picture; a picture is its own.
    private static string? ImageOf(Thought? thought) =>
        thought is null or Link ? null
        : thought.HasAncestor("Image") ? thought.Label
        : thought.LinksTo.FirstOrDefault(link => link.LinkType?.Label == "hasImage")?.To?.Label;

    /// <summary>
    /// A Thought as the desktop dialog shows it: a link in brackets, after its name if it has one
    /// (<c>p1AtWord1 [p1→REF.!→...]</c>); a sequence as <c>^c:C A T</c> (a value's class prefix
    /// written once); an <c>@</c> path as written (<c>@.^a1 REF</c>).
    /// </summary>
    internal static string Text(UKS.UKS uks, Thought? thought) => thought switch
    {
        null => "",
        Link link => Named(link) + Bracketed(uks, link),
        _ when thought.HasProperty("followPath") => thought.Label,
        _ when uks.IsSequenceElement(thought) && uks.FlattenSequence(thought) is { Count: > 0 } values => Sequence(uks, values),
        _ => string.IsNullOrEmpty(thought.ToString()) ? "□" : thought.ToString(),
    };

    // A sequence element as a link's source (its VLU, NXT) is named by its label, not its sequence.
    private static string Bracketed(UKS.UKS uks, Link link) =>
        $"[{(uks.IsSequenceElement(link.From) ? link.From!.Label : Text(uks, link.From))}→{link.LinkType?.Label}→{Text(uks, link.To)}]";

    // A link's own name: Link.ToString() writes it before the bracket unless the UKS generated it.
    private static string Named(Link link)
    {
        var text = link.ToString();
        int bracket = text.IndexOf('[');
        return bracket > 0 ? text[..bracket] + " " : "";
    }

    private static string Sequence(UKS.UKS uks, IReadOnlyList<Thought> values)
    {
        var texts = values.Select(value => Text(uks, value)).ToList();
        // c:C c:A c:T → c:C A T, as the dialog writes a spelling.
        int colon = texts[0].IndexOf(':');
        if (colon > 0 && texts.All(text => text.StartsWith(texts[0][..(colon + 1)], StringComparison.Ordinal)))
            texts = texts.Select((text, index) => index == 0 ? text : text[(colon + 1)..]).ToList();
        return "^" + string.Join(" ", texts);
    }

    // Labels in natural order: item2 before item10.
    private static readonly IComparer<string> Natural = Comparer<string>.Create((a, b) =>
    {
        static string Key(string text) => Regex.Replace(text.ToLowerInvariant(), @"\d+", match => match.Value.PadLeft(10, '0'));
        return string.CompareOrdinal(Key(a), Key(b));
    });
}
