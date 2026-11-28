// The sequence lab: remembered word, color and music sequences, the live color input, and matching.
namespace UKSWeb;

public static class SequenceEndpoints
{
    /// <summary>
    /// Replaces the live color input (<c>{"values": [...]}</c>, up to 32 colors). The input is
    /// private, unlabeled Thoughts with VLU/NXT links, not a remembered example, so it can't match
    /// itself. Replacing it deletes only those cells, never the shared colors or remembered sequences.
    /// </summary>
    internal static IResult ReplaceInput(JsonElement input, HttpContext context, SandboxRegistry sandboxes, SandboxSettings settings)
    {
        if (input.ValueKind != JsonValueKind.Object ||
            !input.TryGetProperty("values", out var valuesJson) || valuesJson.ValueKind != JsonValueKind.Array ||
            valuesJson.GetArrayLength() > 32 || valuesJson.EnumerateArray().Any(value => value.ValueKind != JsonValueKind.String))
            return Results.BadRequest(new { error = "Choose up to 32 colors." });
        var values = valuesJson.EnumerateArray().Select(value => value.GetString()!).ToArray();
        if (values.Any(value => !SequenceVocabulary.Colors.Contains(value)))
            return Results.BadRequest(new { error = "Choose a color from the squares." });
        var sandbox = sandboxes[(string)context.Items["session"]!]; var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            var colors = values.Select(value => uks.Labeled(value)).ToArray();
            if (colors.Any(color => color is null))
                return Results.BadRequest(new { error = "This UKS does not contain that color." });
            var previous = sandbox.SequenceInput;
            // Keep handles stable when restoring a page or toggling VLU visibility.
            if (previous.Select(cell => cell.LinksTo.FirstOrDefault(link => link.LinkType == uks.Labeled("VLU"))?.To?.Label).SequenceEqual(values))
                return Results.Ok(new { startId = previous.Count == 0 ? null : GraphSnapshot.Id(previous[0]) });
            var cells = new List<Thought>();
            foreach (var color in colors)
            {
                var cell = new Thought(uks); // unlabeled: a private pattern, not stored knowledge
                cell.AddLink(uks.Labeled("VLU")!, color);
                if (cells.Count > 0) cells[^1].AddLink(uks.Labeled("NXT")!, cell);
                cells.Add(cell);
            }
            // Count the replacement (the previous input will be removed).
            if (Quota.AddedSoFar(sandbox) + cells.Count + cells.Sum(cell => cell.LinksTo.Count) > settings.ThoughtLimit)
            {
                foreach (var cell in cells) cell.Delete();
                return Results.Json(new { error = $"This demo is limited to {settings.ThoughtLimit} added Thoughts, including relationships." }, statusCode: 409);
            }
            foreach (var cell in previous) cell.Delete();
            previous.Clear(); previous.AddRange(cells);
            return Results.Ok(new { startId = cells.Count == 0 ? null : GraphSnapshot.Id(cells[0]) });
        }
    }

    /// <summary>
    /// Remembers a sequence: <c>{"kind", "label", "values", "delays"?}</c>, 1 to 32 values, delays
    /// (colors and music only) 1 to 12 quarter seconds each. Remembering the same pattern again
    /// returns the existing sequence. Color sequences, and music labeled <c>t:new</c>, get the next
    /// free name <c>o:N</c> / <c>t:N</c>.
    /// </summary>
    internal static IResult Remember(JsonElement input, HttpContext context, SandboxRegistry sandboxes, SandboxSettings settings)
    {
        if (input.ValueKind != JsonValueKind.Object) return Results.BadRequest(new { error = "Supply a sequence object." });
        string? kind = input.TryGetProperty("kind", out var kindJson) && kindJson.ValueKind == JsonValueKind.String ? kindJson.GetString() : null;
        string? label = input.TryGetProperty("label", out var labelJson) && labelJson.ValueKind == JsonValueKind.String ? labelJson.GetString()?.Trim() : null;
        if (!SequenceVocabulary.IsKind(kind) || string.IsNullOrEmpty(label) || label.Length > 80 ||
            !input.TryGetProperty("values", out var valuesJson) || valuesJson.ValueKind != JsonValueKind.Array)
            return Results.BadRequest(new { error = "Choose a sequence kind, name, and values." });
        if (valuesJson.GetArrayLength() is < 1 or > 32 || valuesJson.EnumerateArray().Any(value => value.ValueKind != JsonValueKind.String))
            return Results.BadRequest(new { error = "Use between one and 32 sequence values." });
        var values = valuesJson.EnumerateArray().Select(value => value.GetString()!).ToArray();
        if (values.Any(value => !SequenceVocabulary.IsValue(kind!, value)))
            return Results.BadRequest(new { error = "Select letters, common colors, or notes C4–C5." });
        int[] delays = Enumerable.Repeat(1, values.Length).ToArray();
        if (input.TryGetProperty("delays", out var delayJson))
        {
            if (kind is not ("colors" or "music") || delayJson.ValueKind != JsonValueKind.Array || delayJson.GetArrayLength() != values.Length ||
                delayJson.EnumerateArray().Any(value => value.ValueKind != JsonValueKind.Number || !value.TryGetInt32(out var units) || units is < 1 or > 12))
                return Results.BadRequest(new { error = "Supply one delay from 1 to 12 per element (each unit is 0.25 seconds)." });
            delays = delayJson.EnumerateArray().Select(value => value.GetInt32()).ToArray();
        }
        var sandbox = sandboxes[(string)context.Items["session"]!]; var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            // Remember is idempotent for a complete pattern, including timing facets.
            foreach (var candidate in uks.Labeled(SequenceVocabulary.Category(kind!))?.Children ?? new List<Thought>())
            {
                var start = candidate.LinksTo.FirstOrDefault(link => link.LinkType == uks.Labeled(SequenceVocabulary.LinkType(kind!)))?.To;
                if (start is null) continue;
                var cells = DemoSequences.Cells(start);
                if (!cells.Select(cell => cell.LinksTo.FirstOrDefault(link => link.LinkType == uks.Labeled("VLU") && link.To?.HasProperty("isSequenceMetadata") != true)?.To?.Label)
                    .SequenceEqual(values.Select(value => kind == "word" ? UKS.UKS.GetCharacterLabel(value[0]) : value))) continue;
                if (kind != "word" && !cells.Select(cell => cell.LinksTo.FirstOrDefault(link => link.LinkType == uks.Labeled("VLU") && link.To?.HasAncestor(uks.Labeled("duration")) == true)?.To?.Value is int units ? units : 1).SequenceEqual(delays)) continue;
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
                var link = existing.LinksTo.FirstOrDefault(link => link.LinkType == uks.Labeled(SequenceVocabulary.LinkType(kind!)));
                var expected = values.Select(value => kind == "word" ? UKS.UKS.GetCharacterLabel(value[0]) : value);
                if (link?.To is not null && DemoSequences.Cells(link.To).Select(cell => cell.LinksTo.FirstOrDefault(edge => edge.LinkType == uks.Labeled("VLU") && edge.To?.HasProperty("isSequenceMetadata") != true)?.To?.Label).SequenceEqual(expected))
                    return Results.Ok(DemoSequences.Describe(existing, kind!));
                return Results.Conflict(new { error = "That name already has different content. Choose another name." });
            }
            var preview = uks.Copy(); int previewBefore = Quota.Size(preview);
            DemoSequences.Store(preview, kind!, label, values, delays);
            if (Quota.AddedSoFar(sandbox) + Quota.Size(preview) - previewBefore > settings.ThoughtLimit)
                return Results.Json(new { error = $"This demo is limited to {settings.ThoughtLimit} added Thoughts, including relationships." }, statusCode: 409);
            var owner = DemoSequences.Store(uks, kind!, label, values, delays);
            sandbox.MarkChanged();
            return Results.Ok(DemoSequences.Describe(owner, kind!));
        }
    }

    /// <summary>The remembered sequences of a kind.</summary>
    internal static IResult ListSequences(string? kind, HttpContext context, SandboxRegistry sandboxes)
    {
        if (!SequenceVocabulary.IsKind(kind)) return Results.BadRequest(new { error = "Choose word, colors, or music." });
        var sandbox = sandboxes[(string)context.Items["session"]!]; var uks = sandbox.Store;
        lock (sandbox.Sync)
        {
            // Make the category available for an initially empty lab graph.
            uks.GetOrAddThought(SequenceVocabulary.Category(kind!), "Abstract");
            return Results.Ok(new { sequences = uks.Labeled(SequenceVocabulary.Category(kind!))?.Children
            .Where(owner => owner.LinksTo.Any(link => link.LinkType == uks.Labeled(SequenceVocabulary.LinkType(kind!)) && link.To is not null))
            .Select(owner => DemoSequences.Describe(owner, kind!)).ToArray() ?? Array.Empty<object>() });
        }
    }

    /// <summary>
    /// Remembered sequences of a kind containing <paramref name="values"/> (a JSON array), with where
    /// the match is, its confidence, and what follows it. <paramref name="matchFirst"/> /
    /// <paramref name="matchLast"/> require the match to be at the sequence's start / end.
    /// </summary>
    internal static IResult FindMatches(string? kind, string? values, bool? matchFirst, bool? matchLast, HttpContext context, SandboxRegistry sandboxes)
    {
        if (!SequenceVocabulary.IsKind(kind)) return Results.BadRequest(new { error = "Choose word, colors, or music." });
        string[] pattern;
        try { pattern = JsonSerializer.Deserialize<string[]>(values ?? "[]") ?? Array.Empty<string>(); }
        catch (JsonException) { return Results.BadRequest(new { error = "Supply a list of sequence values." }); }
        if (pattern.Length is < 1 or > 32 || pattern.Any(value => string.IsNullOrEmpty(value) || value.Length > 16))
            return Results.BadRequest(new { error = "Choose between one and 32 values." });
        if (pattern.Any(value => !SequenceVocabulary.IsValue(kind!, value)))
            return Results.BadRequest(new { error = "Use letters, common colors, or notes C4–C5." });
        var sandbox = sandboxes[(string)context.Items["session"]!]; var uks = sandbox.Store;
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
                    var first = owner.LinksTo.FirstOrDefault(link => link.LinkType == uks.Labeled(SequenceVocabulary.LinkType(kind!)))?.To;
                    if (first is null) continue;
                    var cells = DemoSequences.Cells(first);
                    foreach (var match in matches)
                    {
                        int offset = cells.FindIndex(cell => ReferenceEquals(cell, match.seqNode));
                        if (offset < 0 || offset + pattern.Length > cells.Count) continue;
                        var labels = cells.Select(cell => cell.LinksTo.First(link => link.LinkType == uks.Labeled("VLU") && link.To?.HasProperty("isSequenceMetadata") != true).To!.Label).ToArray();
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
