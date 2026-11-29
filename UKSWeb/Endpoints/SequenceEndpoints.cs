// The sequence lab: remembered word, color and music sequences, the live color input, and matching.
namespace UKSWeb;

/// <summary>The live color input: up to 32 color names.</summary>
public record ColorInput(string[]? Values);

/// <summary>
/// A sequence to remember: its kind (word, colors, music), a name, 1 to 32 values, and for colors
/// and music optionally one delay per value, 1 to 12 quarter seconds.
/// </summary>
public record RememberInput(string? Kind, string? Label, string[]? Values, int[]? Delays);

public static class SequenceEndpoints
{
    /// <summary>
    /// Replaces the live color input. The input is
    /// private, unlabeled Thoughts with VLU/NXT links, not a remembered example, so it can't match
    /// itself. Replacing it deletes only those cells, never the shared colors or remembered sequences.
    /// </summary>
    internal static IResult ReplaceInput(ColorInput input, Sandbox sandbox)
    {
        if (input.Values is not { Length: <= 32 } values)
            return Results.BadRequest(new { error = "Choose up to 32 colors." });
        if (values.Any(value => !SequenceVocabulary.Colors.Contains(value)))
            return Results.BadRequest(new { error = "Choose a color from the squares." });
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            var colors = values.Select(value => uks.Labeled(value)).ToArray();
            if (colors.Any(color => color is null))
                return Results.BadRequest(new { error = "This UKS does not contain that color." });
            var previous = sandbox.SequenceInput;
            // Keep handles stable when restoring a page or toggling VLU visibility.
            if (DemoSequences.Values(previous).SequenceEqual(values))
                return Results.Ok(new { startId = previous.Count == 0 ? null : GraphSnapshot.Id(previous[0]) });
            var cells = new List<Thought>();
            foreach (var color in colors)
            {
                var cell = new Thought(uks); // unlabeled: a private pattern, not stored knowledge
                cell.AddLink(uks.Labeled("VLU")!, color);
                if (cells.Count > 0) cells[^1].AddLink(uks.Labeled("NXT")!, cell);
                cells.Add(cell);
            }
            // No limit check: the input replaces the previous one and is at most 32 cells.
            foreach (var cell in previous) cell.Delete();
            previous.Clear(); previous.AddRange(cells);
            return Results.Ok(new { startId = cells.Count == 0 ? null : GraphSnapshot.Id(cells[0]) });
        }
    }

    /// <summary>
    /// Remembers a sequence (<see cref="RememberInput"/>). Remembering the same pattern again
    /// returns the existing sequence. Color sequences, and music labeled <c>t:new</c>, get the next
    /// free name <c>o:N</c> / <c>t:N</c>.
    /// </summary>
    internal static IResult Remember(RememberInput input, Sandbox sandbox, SandboxSettings settings)
    {
        string? kind = input.Kind, label = input.Label?.Trim();
        if (!SequenceVocabulary.IsKind(kind) || string.IsNullOrEmpty(label) || label.Length > 80 || input.Values is not string[] values)
            return Results.BadRequest(new { error = "Choose a sequence kind, name, and values." });
        if (values.Length is < 1 or > 32 || values.Any(value => value is null))
            return Results.BadRequest(new { error = "Use between one and 32 sequence values." });
        if (values.Any(value => !SequenceVocabulary.IsValue(kind!, value)))
            return Results.BadRequest(new { error = "Select letters, common colors, or notes C4–C5." });
        var delays = input.Delays ?? Enumerable.Repeat(1, values.Length).ToArray();
        if (input.Delays is not null &&
            (kind is not ("colors" or "music") || delays.Length != values.Length || delays.Any(units => units is < 1 or > 12)))
            return Results.BadRequest(new { error = "Supply one delay from 1 to 12 per element (each unit is 0.25 seconds)." });
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            var expected = values.Select(value => kind == "word" ? UKS.UKS.GetCharacterLabel(value[0]) : value).ToArray();
            // Remember is idempotent for a complete pattern, including timing facets.
            foreach (var candidate in uks.Labeled(SequenceVocabulary.Category(kind!))?.Children ?? new List<Thought>())
            {
                var start = DemoSequences.FirstCell(candidate, kind!);
                if (start is null) continue;
                var cells = DemoSequences.Cells(start);
                if (!DemoSequences.Values(cells).SequenceEqual(expected)) continue;
                if (kind != "word" && !cells.Select(SequenceCell.Delay).SequenceEqual(delays)) continue;
                return Results.Ok(DemoSequences.Describe(candidate, kind!));
            }
            // The server allocates order names under the sandbox lock.
            if (kind == "colors" || (kind == "music" && label == "t:new"))
            {
                var prefix = kind == "colors" ? "o:" : "t:";
                int order = 1; while (uks.Labeled(prefix + order) is not null) order++;
                label = prefix + order;
            }
            var existing = uks.Labeled(label);
            if (existing is not null)
            {
                var start = DemoSequences.FirstCell(existing, kind!);
                if (start is not null && DemoSequences.Values(DemoSequences.Cells(start)).SequenceEqual(expected))
                    return Results.Ok(DemoSequences.Describe(existing, kind!));
                return Results.Conflict(new { error = "That name already has different content. Choose another name." });
            }
            if (Quota.Reached(sandbox, settings) is IResult full) return full;
            var owner = DemoSequences.Store(uks, kind!, label, values, delays);
            sandbox.MarkChanged();
            return Results.Ok(DemoSequences.Describe(owner, kind!));
        }
    }

    /// <summary>
    /// The remembered sequences of a kind, or with <paramref name="match"/> (a JSON array of values)
    /// those containing it: see <see cref="FindMatches"/>.
    /// </summary>
    internal static IResult GetSequences(string? kind, string? match, bool? matchFirst, bool? matchLast, Sandbox sandbox)
    {
        if (!SequenceVocabulary.IsKind(kind)) return Results.BadRequest(new { error = "Choose word, colors, or music." });
        if (match is not null) return FindMatches(kind!, match, matchFirst, matchLast, sandbox);
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            // Make the category available for an initially empty lab graph.
            uks.GetOrAddThought(SequenceVocabulary.Category(kind!), "Abstract");
            return Results.Ok(new { sequences = uks.Labeled(SequenceVocabulary.Category(kind!))?.Children
            .Where(owner => DemoSequences.FirstCell(owner, kind!) is not null)
            .Select(owner => DemoSequences.Describe(owner, kind!)).ToArray() ?? Array.Empty<object>() });
        }
    }

    /// <summary>
    /// Remembered sequences of a kind containing <paramref name="values"/>, found by the UKS's
    /// <c>FindSequencesByActivation</c>, each with where the match is, its confidence, and what follows
    /// it. <paramref name="matchFirst"/> / <paramref name="matchLast"/> require the match to be at the
    /// sequence's start / end.
    /// </summary>
    private static IResult FindMatches(string kind, string values, bool? matchFirst, bool? matchLast, Sandbox sandbox)
    {
        string[] pattern;
        try { pattern = JsonSerializer.Deserialize<string[]>(values) ?? Array.Empty<string>(); }
        catch (JsonException) { return Results.BadRequest(new { error = "Supply a list of sequence values." }); }
        if (pattern.Length is < 1 or > 32 || pattern.Any(value => string.IsNullOrEmpty(value) || value.Length > 16))
            return Results.BadRequest(new { error = "Choose between one and 32 values." });
        if (pattern.Any(value => !SequenceVocabulary.IsValue(kind!, value)))
            return Results.BadRequest(new { error = "Use letters, common colors, or notes C4–C5." });
        var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            var thoughts = pattern.Select(value => uks.Labeled(kind == "word" ? UKS.UKS.GetCharacterLabel(value[0]) : value)).ToList();
            if (thoughts.Any(thought => thought is null)) return Results.Ok(new { matches = Array.Empty<object>() });
            var options = new Thought(uks);
            try
            {
                // Use the UKS's inherited search-option properties for boundary matching.
                if (matchFirst == true) options.AddLink(uks.Labeled("hasProperty")!, uks.GetOrAddThought("mustMatchFirst"));
                if (matchLast == true) options.AddLink(uks.Labeled("hasProperty")!, uks.GetOrAddThought("mustMatchLast"));
                var matches = uks.FindSequencesByActivation(thoughts!, options, getFirstElements: false);
                var owners = uks.Labeled(SequenceVocabulary.Category(kind!))?.Children ?? new List<Thought>();
                var rows = new List<object>();
                foreach (var owner in owners)
                {
                    var first = DemoSequences.FirstCell(owner, kind!);
                    if (first is null) continue;
                    var cells = DemoSequences.Cells(first);
                    foreach (var match in matches)
                    {
                        int offset = cells.FindIndex(cell => ReferenceEquals(cell, match.seqNode));
                        if (offset < 0 || offset + pattern.Length > cells.Count) continue;
                        var labels = DemoSequences.Values(cells).ToArray();
                        rows.Add(new { sequence = DemoSequences.Describe(owner, kind!), offset, matched = pattern.Length, total = cells.Count,
                            full = offset == 0 && pattern.Length == cells.Count, confidence = match.confidence,
                            continuation = labels.Skip(offset + pattern.Length).ToArray() });
                    }
                }
                return Results.Ok(new { matches = rows });
            }
            finally { options.Delete(); }
        }
    }
}
